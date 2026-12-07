using System.Reflection;
using System.Text.Json.Nodes;
using System.IO.Compression;
using System.Buffers.Binary;
using System.Text;
using HarmonyLib;
namespace Forge.Media;

public static class CleanExport
{
    static string S(JsonObject r,string k)=>r[k]?.ToString()??"";
    static bool Fresh(string cmd)=>cmd is "port" or "port_project";
    public static void Install(Assembly engine)
    {
        var w=engine.GetType("PortIT.Engine.Worker",true)!;
        var h=new Harmony("forge.v28.cleanexport");
        var run=w.GetMethod("Run",BindingFlags.Public|BindingFlags.Instance,null,[typeof(JsonObject)],null)!;
        var port=w.GetMethod("PortCmd",BindingFlags.NonPublic|BindingFlags.Instance,null,[typeof(JsonObject)],null)!;
        var install=w.GetMethod("Install",BindingFlags.NonPublic|BindingFlags.Instance,null,[typeof(JsonObject)],null)!;
        h.Patch(run,prefix:new HarmonyMethod(typeof(CleanExport),nameof(BeforeRun)){priority=Priority.First});
        h.Patch(port,prefix:new HarmonyMethod(typeof(CleanExport),nameof(RequireTemplate)){priority=Priority.First});
        h.Patch(install,prefix:new HarmonyMethod(typeof(CleanExport),nameof(BeforeInstall)),postfix:new HarmonyMethod(typeof(CleanExport),nameof(AfterInstall)));
        StartupHook.Log("Clean export active: native UI, native body/height/hair algorithms unchanged.");
    }
    public static void BeforeRun(JsonObject __0)
    {
        if(!Fresh(S(__0,"command")))return;
        // The native engine reuses out/_work and out/mod_id. Never reuse a generated
        // workspace, even when the user ports the same source/ID more than once.
        string output=S(__0,"out");
        if(string.IsNullOrWhiteSpace(output))throw new InvalidDataException("Selecione uma pasta de saida.");
        RequireTemplate(__0);
        if(__0["extra_attires"] is JsonArray slots)
        {
            int expect=2;
            foreach(var x in slots.OrderBy(x=>x is JsonObject o&&int.TryParse(S(o,"slot"),out int i)?i:99))
            {
                if(x is not JsonObject s||!int.TryParse(S(s,"slot"),out int n)||n!=expect||n>4)
                    throw new InvalidDataException("Os trajes adicionais precisam ser consecutivos, de 2 até 4.");
                expect++;
            }
        }
        string path=Path.Combine(Path.GetFullPath(output),"Forge_"+DateTime.Now.ToString("yyyyMMdd_HHmmss")+"_"+Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(path);
        __0["out"]=path;
        StartupHook.Log("Fresh native output: "+path+"; base="+S(__0,"base")+"; height_cm="+S(__0,"height_cm")+"; weight_kg="+S(__0,"weight_kg")+"; hair="+S(__0,"moving_hair"));
    }
    public static void RequireTemplate(JsonObject __0)
    {
        if(!int.TryParse(S(__0,"base"),out int id)||id<100||id>321)throw new InvalidDataException("Selecione um esqueleto original valido (100-321).");
        string game=S(__0,"game"),template=S(__0,"template");
        if(template.Length==0)
        {
            if(game.Length==0)throw new InvalidDataException("Selecione a pasta do jogo.");
            template=Path.Combine(game,"pac","ch",$"ch{id}.pac");
        }
        if(!File.Exists(template)||new FileInfo(template).Length<0x4000)
            throw new FileNotFoundException("O PAC do esqueleto escolhido nao existe; nenhum esqueleto substituto sera usado.",template);
        using(var input=File.OpenRead(template))
        {
            int actual=ModelBase(input);
            if(actual!=id)throw new InvalidDataException($"O arquivo {template} contém o modelo {actual}, não a base {id}. Restaure o PAC original desta base; o conversor não pode fabricar outro esqueleto.");
        }
        // The native PortCmd already selects this exact path. Make the choice
        // explicit so nested ring/entrance builds cannot fall back.
        __0["template"]=template;
    }
    public static int ModelBase(Stream stream)
    {
        byte[] h=new byte[0x4000];stream.ReadExactly(h);
        if(!h.AsSpan(0,4).SequenceEqual("EPK8"u8)||!h.AsSpan(0x800,4).SequenceEqual("EMD "u8))throw new InvalidDataException("PAC EPK8/EMD invalido.");
        int words=BinaryPrimitives.ReadUInt16LittleEndian(h.AsSpan(0x804,2));
        if(words<4||words%4!=0||0x80c+words*4>h.Length)throw new InvalidDataException("Tabela EMD invalida.");
        for(int p=0x80c;p<0x80c+words*4;p+=16)
        {
            var name=Encoding.ASCII.GetString(h,p,8);
            if(name.All(char.IsAsciiDigit)&&name.EndsWith("02")&&int.TryParse(name[..6],out int b)&&BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(p+12,4))>0)return b;
        }
        throw new InvalidDataException("Modelo original de luta ausente no PAC.");
    }
    public static int Mask(Stream stream)
    {
        byte[] h=new byte[0x4000];stream.ReadExactly(h);
        if(!h.AsSpan(0,4).SequenceEqual("EPK8"u8)||!h.AsSpan(0x800,4).SequenceEqual("EMD "u8))throw new InvalidDataException("PAC EPK8/EMD invalido.");
        int words=BinaryPrimitives.ReadUInt16LittleEndian(h.AsSpan(0x804,2));
        if(words<4||words%4!=0||0x80c+words*4>h.Length)throw new InvalidDataException("Tabela EMD invalida.");
        int mask=0;
        for(int p=0x80c;p<0x80c+words*4;p+=16)
        {
            var name=Encoding.ASCII.GetString(h,p,8);
            if(name.All(char.IsAsciiDigit)&&name[6]>='0'&&name[6]<='3'&&name[7]=='2')
            {
                uint len=BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(p+12,4));
                if(len>0)mask|=1<<(name[6]-'0');
            }
        }
        return mask;
    }
    public static (int Base,int Mask) Inspect(string file)
    {
        using var z=ZipFile.OpenRead(file);
        var man=z.GetEntry("manifest.txt")??throw new InvalidDataException("Manifesto ausente.");
        using var r=new StreamReader(man.Open());
        var f=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        while(r.ReadLine() is string line){int p=line.IndexOf('=');if(p>0)f[line[..p].Trim()]=line[(p+1)..].Trim();}
        int b=int.Parse(f["base"]);
        using var pac=(z.GetEntry("ch.pac")??throw new InvalidDataException("Modelo principal ausente.")).Open();
        int mask=Mask(pac);
        for(int i=1;i<=4;i++)
        {
            if(!f.TryGetValue($"attire{i}",out var name)||name.Length==0)continue;
            using var a=(z.GetEntry(name.Replace('\\','/'))??throw new InvalidDataException($"Traje {i} sem PAC.")).Open();
            if((Mask(a)&1)==0)throw new InvalidDataException($"Traje {i} sem modelo de luta.");
            mask|=1<<(i-1);
        }
        if((mask&1)==0)throw new InvalidDataException("Traje original ausente.");
        if(mask is not(1 or 3 or 7 or 15))throw new InvalidDataException("Trajes nao contiguos.");
        foreach(var k in new[]{"song","movie"})
            if(f.TryGetValue(k,out string? v)&&v.Length>0&&(z.GetEntry(v)==null||z.GetEntry(v)!.Length==0))
                throw new InvalidDataException("Midia ausente: "+k);
        if(f.TryGetValue("movie",out var movie)&&movie.EndsWith(".mp4",StringComparison.OrdinalIgnoreCase))
        {
            var bik=z.GetEntry(Path.ChangeExtension(movie,".bik"));
            if(bik==null||bik.Length==0)throw new InvalidDataException("MP4 sem Bink de reserva.");
        }
        return(b,mask);
    }
    public static void Check(JsonObject req,JsonObject res)
    {
        if(res["ok"]?.GetValue<bool>()!=true||!Fresh(S(req,"command")))return;
        string path=S(res,"svrmod");
        if(!File.Exists(path))throw new InvalidDataException("Exportacao nao gerou SVRMOD.");
        var (b,mask)=Inspect(path);
        if(b!=int.Parse(S(req,"base")))throw new InvalidDataException("A base exportada diverge da selecionada.");
        using(var z=ZipFile.OpenRead(path))
        using(var model=z.GetEntry("ch.pac")!.Open())
            if(ModelBase(model)!=b)throw new InvalidDataException("O modelo interno do PAC não corresponde ao esqueleto selecionado.");
        int expected=1;
        if(req["extra_attires"] is JsonArray extra)foreach(var a in extra)
        {
            if(a is not JsonObject slot||!int.TryParse(S(slot,"slot"),out int n)||n<2||n>4)throw new InvalidDataException("Slot adicional invalido.");
            expected|=1<<(n-1);
        }
        if(mask!=expected)throw new InvalidDataException($"Trajes exportados divergentes: selecionados {expected:X}, PAC {mask:X}. Nao instale este arquivo.");
        StartupHook.Log($"PAC and manifest verified: base={b}, mask={mask:X}, path={path}");
    }
    public sealed record Previous(string Game,string Id,string[] History);
    public static void BeforeInstall(JsonObject __0,out Previous __state)
    {
        if(System.Diagnostics.Process.GetProcessesByName("svr2011").Length>0)throw new InvalidOperationException("Feche o jogo antes de instalar o personagem.");
        string game=S(__0,"game"),id=S(__0,"mod_id");
        __state=new(game,id,[]);
        if(id.Length==0||id is "." or ".."||Path.GetFileName(id)!=id)return;
        string dir=Path.Combine(game,"Mods","Superstars",id);
        var list=new HashSet<string>(StringComparer.Ordinal);
        void Read(string d)
        {
            string manifest=Path.Combine(d,"manifest.txt"),history=Path.Combine(d,".applied");
            if(!File.Exists(manifest)||!File.Exists(history)||new FileInfo(history).Length>100000)return;
            if(!InstallSaved.Manifest(manifest).TryGetValue("id",out var old)||!old.Equals(id,StringComparison.OrdinalIgnoreCase))return;
            foreach(var line in File.ReadLines(history))if(HistoryLine(line))list.Add(line);
        }
        Read(dir);
        string backup=Path.Combine(game,"Mods","_portit_backup");
        if(Directory.Exists(backup))foreach(var d in Directory.EnumerateDirectories(backup).Where(d=>Path.GetFileName(d).StartsWith(id+"_",StringComparison.OrdinalIgnoreCase)).OrderByDescending(d=>d).Take(20))Read(d);
        __state=new(game,id,list.ToArray());
    }
    static bool HistoryLine(string s)
    {
        int p=s.IndexOf('=');if(p<=0||s.Length>256)return false;
        string k=s[..p],v=s[(p+1)..];
        return v.Length>0&&(k=="song"?v.Length<=39:k=="cae"?v.Length<=8&&v.All(Uri.IsHexDigit):(k is "music" or "movie" or "entrance")&&int.TryParse(v,out int n)&&n>=0&&n<=65535);
    }
    public static void AfterInstall(JsonObject __result,Previous __state)
    {
        string d=S(__result,"installed");
        if(!Directory.Exists(d))return;
        string manifest=Path.Combine(d,"manifest.txt"),history=Path.Combine(d,".applied");
        if(!File.Exists(manifest))return;
        var f=InstallSaved.Manifest(manifest);
        if(!f.TryGetValue("id",out var id)||!id.Equals(__state.Id,StringComparison.OrdinalIgnoreCase))return;
        // Preserve precisely this mod's previous assignment history; do not
        // invent native IDs or alter any save.
        var all=(File.Exists(history)?File.ReadAllLines(history):[]).Concat(__state.History).Where(HistoryLine).Distinct(StringComparer.Ordinal).ToArray();
        if(all.Length>0)
        {
            string tmp=history+"."+Guid.NewGuid().ToString("N");
            try{File.WriteAllLines(tmp,all,new UTF8Encoding(false));File.Move(tmp,history,true);}finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        Invalidate(__state.Game,id);
    }
    public static int Invalidate(string game,string id)
    {
        string keys=Path.Combine(game,"Mods","Superstars","keys.txt"),overlay=Path.Combine(game,"Mods","SuperstarOverlay");
        if(!File.Exists(keys)||!Directory.Exists(overlay))return 0;
        var rows=File.ReadLines(keys).Select(s=>s.Split('\t')).Where(p=>p.Length==2&&int.TryParse(p[1],out int k)&&k>=400&&k<=999&&k!=512).ToArray();
        var match=rows.Where(p=>p[0].Equals(id,StringComparison.OrdinalIgnoreCase)).ToArray();
        if(match.Length!=1||rows.Count(p=>p[1]==match[0][1])!=1)return 0;
        int key=int.Parse(match[0][1]);
        var names=new List<string>{$"ch{key:000}.pac",$"ssf{key:000}.pac"};
        for(int i=1;i<=4;i++)names.Add($"ch{key:000}_a{i}.pac");
        // Move both stale generated PACs AND stamps. A failed rebuild must
        // not leave an old alternate model available to the loader's mask.
        var found=names.SelectMany(n=>new[]{n,n+".src"}).Select(n=>Path.Combine(overlay,n)).Where(File.Exists).ToArray();
        if(found.Length==0)return 0;
        string backup=Path.Combine(game,"Mods","_forge_overlay_backup",Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(backup);
        foreach(var p in found)File.Move(p,Path.Combine(backup,Path.GetFileName(p)));
        return found.Length;
    }
}