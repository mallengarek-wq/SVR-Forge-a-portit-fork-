using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using PortIT.Engine.Formats;
using PortIT.Engine.Imaging;
using PortIT.Engine.Port;

namespace PortIT.Engine;

// Native project composition. No reflection, binary patches, startup hooks or shared UI state.
public static class ForgeProject
{
    public static string S(JsonObject o,string k)=>o[k]?.ToString()??"";
    public static string NewJob(string root)
    {
        if(string.IsNullOrWhiteSpace(root))throw new InvalidDataException("Escolha a pasta de saída.");
        string job=Path.Combine(Path.GetFullPath(root),"Forge_"+DateTime.Now.ToString("yyyyMMdd_HHmmss")+"_"+Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(job);return job;
    }
    public static string Id(string id)
    {
        if(string.IsNullOrWhiteSpace(id)||id.Length>120||id is "." or ".."||id.EndsWith('.')||id.EndsWith(' ')||id.IndexOfAny(Path.GetInvalidFileNameChars())>=0||id.Any(c=>char.IsControl(c)||c=='/'||c=='\\'||c==':'||c=='='))throw new InvalidDataException("ID de mod inválido.");
        return id;
    }
    public static string Safe(string dir,string file)
    {
        if(string.IsNullOrWhiteSpace(file)||file.Contains(':')||file.Replace('\\','/').Split('/').Any(p=>p is ".." or "." or ""))throw new InvalidDataException("Caminho inválido: "+file);
        string path=Path.GetFullPath(Path.Combine(dir,file));
        if(!path.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir))+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Caminho fora do projeto.");
        return path;
    }
    public static Dictionary<string,string> Manifest(string dir)
    {
        var d=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(string line in File.ReadLines(Path.Combine(dir,"manifest.txt")))
        {
            int i=line.IndexOf('=');if(i<=0)continue;
            string k=line[..i].Trim().TrimStart('\uFEFF');if(k.StartsWith('#')||k.StartsWith(';'))continue;
            if(!d.TryAdd(k,line[(i+1)..].Trim()))throw new InvalidDataException("Chave duplicada: "+k);
        }
        if(!d.TryGetValue("type",out var t)||t!="superstar")throw new InvalidDataException("O arquivo não é um mod de superstar.");
        Id(d["id"]);return d;
    }
    static void Write(string dir,Dictionary<string,string> fields)
    {
        foreach(var (k,v) in fields)if(k.Any(char.IsControl)||v.Any(char.IsControl))throw new InvalidDataException("Manifesto com caracteres de controle.");
        File.WriteAllLines(Path.Combine(dir,"manifest.txt"),fields.Select(x=>x.Key+"="+x.Value),new UTF8Encoding(false));
    }
    public sealed record Model(int Base,int Mask,List<(byte[] Name,byte[] Data)> Entries,byte[] Bytes);
    public static Model ReadModel(string path)
    {
        byte[] d=File.ReadAllBytes(path);
        if(d.Length<0x4000||!d.AsSpan(0,4).SequenceEqual("EPK8"u8))throw new InvalidDataException("PAC EPK8 inválido: "+path);
        int b=0,mask=0;var entries=new List<(byte[],byte[])>();var seen=new HashSet<string>();
        for(int p=0x800;p+12<=0x4000;)
        {
            if(d.AsSpan(p,4).SequenceEqual(new byte[4]))break;
            bool emd=d.AsSpan(p,4).SequenceEqual("EMD "u8);
            int words=BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p+4,2));p+=12;
            if(words%4!=0||p+words*4>0x4000)throw new InvalidDataException("Tabela EPK8 inválida.");
            for(int n=0;n<words/4;n++,p+=16)
            {
                if(!emd)continue;
                string name=Encoding.ASCII.GetString(d,p,8);
                if(!name.All(char.IsAsciiDigit)||name[6]<'0'||name[6]>'3')continue;
                long off=0x4000L+BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(p+8,4))*0x800L;
                long len=BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(p+12,4))*0x100L;
                if(len<=0||off+len>d.Length||!seen.Add(name))throw new InvalidDataException("Entrada EMD ausente, truncada ou repetida: "+name);
                int id=int.Parse(name[..6]);if(b!=0&&b!=id)throw new InvalidDataException("Bases EMD diferentes.");b=id;
                if(name[7]=='2')mask|=1<<(name[6]-'0');
                entries.Add((d.AsSpan(p,8).ToArray(),d.AsSpan((int)off,(int)len).ToArray()));
            }
        }
        if((mask&1)==0)throw new InvalidDataException("Modelo principal de luta ausente.");
        return new(b,mask,entries,d);
    }
    public static string Template(string game,int id)
    {
        if(id<100||id>321)throw new InvalidDataException("Escolha uma base do jogo.");
        string p=Path.Combine(game,"pac","ch",$"ch{id}.pac");
        if(!File.Exists(p))throw new FileNotFoundException("O PAC do esqueleto selecionado não existe. Não será usado outro.",p);
        if(ReadModel(p).Base!=id)throw new InvalidDataException("O PAC selecionado não contém a base pedida.");
        return p;
    }
    static void First(Model m,string path,int slot=0)
    {
        var entries=m.Entries.Where(e=>e.Name[6]=='0'+slot).Select(e=>{byte[] name=(byte[])e.Name.Clone();name[6]=(byte)'0';return(name,e.Data);}).ToList();
        if(!entries.Any(e=>e.name[7]=='2'))throw new InvalidDataException("Traje sem modelo de luta.");
        File.WriteAllBytes(path,Epk8.Write(m.Bytes,entries));
    }
    public static int Validate(string dir,int? expectedBase=null,int? expectedCount=null)
    {
        var m=Manifest(dir);int b=int.Parse(m["base"]);
        if(b<100||b>321||expectedBase.HasValue&&b!=expectedBase)throw new InvalidDataException("Base do manifesto incorreta.");
        var main=ReadModel(Path.Combine(dir,"ch.pac"));
        if(main.Base!=b)throw new InvalidDataException($"O modelo usa a base {main.Base}, mas o manifesto pede {b}.");
        int mask=main.Mask;
        for(int n=2;n<=4;n++)
            if(m.TryGetValue($"attire{n}",out var file)&&file.Length>0)
            {
                var alt=ReadModel(Safe(dir,file));if(alt.Base!=b||alt.Mask!=1)throw new InvalidDataException("Traje adicional precisa conter um único modelo da mesma base.");
                mask|=1<<(n-1);
            }
        int count=1;while(count<4&&(mask&(1<<count))!=0)count++;
        if(mask!=(1<<count)-1||expectedCount.HasValue&&count!=expectedCount)throw new InvalidDataException("Quantidade de trajes inválida; nenhum slot fantasma será exportado.");
        foreach(string key in new[]{"song","movie","moves","voice"})
            if(m.TryGetValue(key,out var f)&&f.Length>0&&(!File.Exists(Safe(dir,f))||new FileInfo(Safe(dir,f)).Length==0))throw new InvalidDataException("Arquivo ausente: "+key);
        if(m.TryGetValue("movie",out var v)&&v.EndsWith(".mp4",StringComparison.OrdinalIgnoreCase)&&!File.Exists(Safe(dir,Path.ChangeExtension(v,".bik"))))throw new InvalidDataException("MP4 sem Bink de reserva.");
        return count;
    }
    public static void Extract(string archive,string dest)
    {
        Directory.CreateDirectory(dest);
        using var z=ZipFile.OpenRead(archive);var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);long total=0;
        foreach(var e in z.Entries)
        {
            if(e.FullName.EndsWith('/'))continue;
            total=checked(total+e.Length);if(total>2_147_000_000L)throw new InvalidDataException("Pacote maior que 2 GB.");
            string f=Safe(dest,e.FullName);if(!seen.Add(f))throw new InvalidDataException("Entrada duplicada.");
            Directory.CreateDirectory(Path.GetDirectoryName(f)!);e.ExtractToFile(f);
        }
    }
    static void CopyTextures(string from,string to)
    {
        string src=Path.Combine(from,"texture_pack");if(!Directory.Exists(src))return;
        string dst=Path.Combine(to,"texture_pack");Directory.CreateDirectory(dst);
        foreach(var f in Directory.EnumerateFiles(src))
        {
            string t=Path.Combine(dst,Path.GetFileName(f));if(File.Exists(t))
            {if(!SHA256.HashData(File.ReadAllBytes(f)).SequenceEqual(SHA256.HashData(File.ReadAllBytes(t))))throw new InvalidDataException("Colisão de textura HD: "+Path.GetFileName(f));}
            else File.Copy(f,t);
        }
    }
    public static void AddHd(string zip,string dir)
    {
        if(zip.Length==0)return;
        using var z=ZipFile.OpenRead(zip);string dst=Path.Combine(dir,"texture_pack");Directory.CreateDirectory(dst);
        foreach(var e in z.Entries.Where(e=>e.Name.EndsWith(".dds",StringComparison.OrdinalIgnoreCase)))
        {
            string f=Safe(dst,e.Name);if(File.Exists(f))throw new InvalidDataException("Textura HD repetida: "+e.Name);e.ExtractToFile(f);
        }
    }
    public static void AddAttire(string dir,int slot,string source,string name,string hd)
    {
        if(slot<2||slot>4)throw new InvalidDataException("Slot inválido.");
        var m=Manifest(dir);int b=int.Parse(m["base"]);
        string temp=Path.Combine(Path.GetDirectoryName(dir)!,"attire_input_"+Guid.NewGuid().ToString("N"));
        try
        {
            string pac=source;
            if(Directory.Exists(source)){pac=Path.Combine(source,"ch.pac");CopyTextures(source,dir);}
            else if(source.EndsWith(".svrmod",StringComparison.OrdinalIgnoreCase))
            {Extract(source,temp);pac=Path.Combine(temp,"ch.pac");AddHd(hd,temp);CopyTextures(temp,dir);}
            else if(hd.Length>0){Directory.CreateDirectory(temp);AddHd(hd,temp);CopyTextures(temp,dir);}
            var a=ReadModel(pac);if(a.Base!=b)throw new InvalidDataException($"Traje {slot}: base {a.Base}, esperada {b}. Converta o traje usando a mesma base.");
            string dst=$"attire{slot}.pac";First(a,Path.Combine(dir,dst));m[$"attire{slot}"]=dst;
            m[$"attire{slot}_name"]=string.IsNullOrWhiteSpace(name)?$"ATTIRE {slot}":name.Trim()[..Math.Min(31,name.Trim().Length)];
            Write(dir,m);
        }
        finally{if(Directory.Exists(temp))Directory.Delete(temp,true);}
    }
    public static void ResetAttires(string dir)
    {
        var m=Manifest(dir);var main=ReadModel(Path.Combine(dir,"ch.pac"));
        if(main.Mask!=1)First(main,Path.Combine(dir,"ch.pac"));
        for(int i=2;i<=4;i++){m.Remove($"attire{i}");m.Remove($"attire{i}_name");m.Remove($"attire{i}_entrance");}
        Write(dir,m);
    }
    public static void Apply(string dir,JsonObject options,Action<string> log,CancellationToken cancel)
    {
        var m=Manifest(dir);
        if(options["replace_attires"]?.GetValue<bool>()==true)ResetAttires(dir);
        if(options["attires"] is JsonArray extra)
        {
            int slot=2;foreach(var e in extra)
            {
                cancel.ThrowIfCancellationRequested();var x=e!.AsObject();if(S(x,"path").Length==0)throw new InvalidDataException("Traje adicional sem arquivo.");
                AddAttire(dir,slot++,S(x,"path"),S(x,"name"),S(x,"hd"));
            }
        }
        m=Manifest(dir);
        void Remove(string k,string native){m.Remove(k);m.Remove(native);}
        if(options["clear_song"]?.GetValue<bool>()==true)Remove("song","music");
        if(options["clear_movie"]?.GetValue<bool>()==true)Remove("movie","titantron");
        if(options["clear_entrance"]?.GetValue<bool>()==true)m.Remove("entrance");
        string song=S(options,"song"),movie=S(options,"movie"),render=S(options,"render"),full=S(options,"render_full"),small=S(options,"render_small");
        if(song.Length>0){Media.Audio(song,Path.Combine(dir,"forge_theme.mp3"),cancel);Remove("song","music");m["song"]="forge_theme.mp3";m.Remove("theme_gain");m.Remove("theme_gain_auto");}
        if(movie.Length>0){string file=Media.Video(movie,dir,cancel);Remove("movie","titantron");m["movie"]=file;}
        if(S(options,"entrance").Length>0)
        {if(!int.TryParse(S(options,"entrance"),out int id)||id<1||id>65535)throw new InvalidDataException("ID de entrada inválido.");m["entrance"]=id.ToString();}
        if(S(options,"music").Length>0)
        {if(song.Length>0||!int.TryParse(S(options,"music"),out int n)||n<1||n>253)throw new InvalidDataException("ID de música inválido.");Remove("song","music");m["music"]=n.ToString();}
        if(S(options,"titantron").Length>0)
        {if(movie.Length>0||!int.TryParse(S(options,"titantron"),out int n)||n<0||n>65535)throw new InvalidDataException("ID de vídeo inválido.");Remove("movie","titantron");m["titantron"]=n.ToString();}
        void Render(string path,string name,int size)
        {
            if(path.Length==0)return;
            var im=ImageIO.Load(path).ToRgba();var bgra=(byte[])im.Px.Clone();
            for(int i=0;i<bgra.Length;i+=4)(bgra[i],bgra[i+2])=(bgra[i+2],bgra[i]);
            var px=SelectRender.Fit(bgra,im.W,im.H,size,size);for(int i=0;i<px.Length;i+=4)(px[i],px[i+2])=(px[i+2],px[i]);
            File.WriteAllBytes(Path.Combine(dir,name),DdsWriter.Encode(new Img(size,size,4,px),"DXT5"));
        }
        if(render.Length>0){Render(render,"render.dds",512);Render(render,"render_full.dds",512);Render(render,"render_small.dds",256);}
        Render(full,"render_full.dds",512);Render(small,"render_small.dds",256);
        Write(dir,m);log("Projeto: "+Validate(dir)+" traje(s) real(is).");
    }
    public static JsonObject Edit(JsonObject req,Action<string> log,CancellationToken cancel)
    {
        string job=NewJob(S(req,"out")),stage=Path.Combine(job,"import");
        Extract(S(req,"input_svrmod"),stage);AddHd(S(req,"hd_zip"),stage);
        var m=Manifest(stage);string id=Id(m["id"]);string dir=Path.Combine(job,id);Directory.Move(stage,dir);
        Apply(dir,req["project"] as JsonObject??new(),log,cancel);int count=Validate(dir);
        var result=Worker.ExportSvrmod(dir,job);result["out"]=dir;result["attires"]=count;
        result["base"]=int.Parse(m["base"]);return result;
    }
    public static void Invalidate(string game,string id)
    {
        string keys=Path.Combine(game,"Mods","Superstars","keys.txt"),overlay=Path.Combine(game,"Mods","SuperstarOverlay");
        if(!File.Exists(keys)||!Directory.Exists(overlay))return;
        var rows=File.ReadLines(keys).Select(l=>l.Split('\t')).Where(x=>x.Length==2&&int.TryParse(x[1],out int k)&&k>=400&&k<=999&&k!=512).ToArray();
        var match=rows.Where(x=>x[0].Equals(id,StringComparison.OrdinalIgnoreCase)).ToArray();
        if(match.Length!=1||rows.Count(x=>x[1]==match[0][1])!=1)return;
        int key=int.Parse(match[0][1]);var names=new List<string>{$"ch{key:000}.pac",$"ssf{key:000}.pac"};for(int i=1;i<=4;i++)names.Add($"ch{key:000}_a{i}.pac");
        string backup=Path.Combine(game,"Mods","_forge_overlay_backup",Guid.NewGuid().ToString("N"));
        foreach(var f in names.SelectMany(n=>new[]{n,n+".src"}).Select(n=>Path.Combine(overlay,n)).Where(File.Exists)){Directory.CreateDirectory(backup);File.Move(f,Path.Combine(backup,Path.GetFileName(f)));}
    }
}
public static class Media
{
    static string Ffmpeg=>Path.Combine(AppContext.BaseDirectory,"Video","ffmpeg.exe");
    static void Run(string exe,CancellationToken cancel,params string[] args)
    {
        if(!File.Exists(exe))throw new FileNotFoundException("Componente de mídia ausente: extraia o pacote completo.",exe);
        var p=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(var a in args)p.ArgumentList.Add(a);
        using var proc=Process.Start(p)??throw new InvalidOperationException("Falha ao iniciar conversor.");
        var stdout=proc.StandardOutput.ReadToEndAsync();var stderr=proc.StandardError.ReadToEndAsync();
        using var reg=cancel.Register(()=>{try{proc.Kill(true);}catch{}});
        if(!proc.WaitForExit(600000)){proc.Kill(true);throw new TimeoutException("Conversão excedeu o limite.");}
        cancel.ThrowIfCancellationRequested();
        if(proc.ExitCode!=0)throw new InvalidDataException("Falha na conversão de mídia: "+stderr.GetAwaiter().GetResult());
        stdout.GetAwaiter().GetResult();
    }
    public static void Audio(string source,string target,CancellationToken cancel)
    {
        if(!File.Exists(source))throw new FileNotFoundException("Música ausente.",source);
        string tmp=target+"."+Guid.NewGuid().ToString("N")+".mp3";
        try{Run(Ffmpeg,cancel,"-hide_banner","-loglevel","error","-nostdin","-y","-i",source,"-map","0:a:0","-vn","-ar","44100","-ac","2","-c:a","libmp3lame","-b:a","192k",tmp);if(new FileInfo(tmp).Length<128)throw new InvalidDataException("Áudio vazio.");File.Move(tmp,target,true);}
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    public static string Video(string source,string dir,CancellationToken cancel)
    {
        if(!File.Exists(source))throw new FileNotFoundException("Vídeo ausente.",source);
        string bik=Path.Combine(dir,"forge_movie.bik"),mp4=Path.Combine(dir,"forge_movie.mp4");
        if(source.EndsWith(".bik",StringComparison.OrdinalIgnoreCase))
        {
            using(var f=File.OpenRead(source))using(var r=new BinaryReader(f))
            {if(f.Length<48||Encoding.ASCII.GetString(r.ReadBytes(3))!="BIK")throw new InvalidDataException("Bink inválido.");f.Position=20;if(r.ReadUInt32()!=320||r.ReadUInt32()!=320)throw new InvalidDataException("Bink precisa ser 320 x 320.");}
            Run(Ffmpeg,cancel,"-hide_banner","-loglevel","error","-xerror","-nostdin","-i",source,"-map","0:v:0","-f","null","NUL");File.Copy(source,bik,true);return "forge_movie.bik";
        }
        string filter="[0:v:0]fps=30,setsar=1,split=2[t][b];[t]crop=iw:'if(eq(iw,ih),ih*220/320,ih)':0:0,scale=320:220:force_original_aspect_ratio=decrease:force_divisible_by=2,pad=320:220:(ow-iw)/2:(oh-ih)/2:black[top];[b]crop=iw:'if(eq(iw,ih),ih*100/320,ih)':0:'if(eq(iw,ih),ih*220/320,0)',scale=320:100:force_original_aspect_ratio=increase:force_divisible_by=2,crop=320:100[bottom];[top][bottom]vstack=inputs=2[out]";
        Run(Ffmpeg,cancel,"-hide_banner","-loglevel","error","-nostdin","-y","-i",source,"-filter_complex_threads","1","-filter_complex",filter,"-map","[out]","-an","-t","600","-c:v","libopenh264","-b:v","1800k","-pix_fmt","yuv420p","-movflags","+faststart",mp4);
        Run(Path.Combine(AppContext.BaseDirectory,"Forge.Video.exe"),cancel,mp4,bik);
        if(new FileInfo(bik).Length<48||new FileInfo(mp4).Length<128)throw new InvalidDataException("Vídeo vazio.");
        return "forge_movie.mp4";
    }
}
