using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Forge.Media;

public sealed record Choice(string ModId, string Song, string Movie, string Voice, string Moves, string Entrance, string Music, string Titantron, string Announcer, string Call)
{
    static readonly string[] Audio = [".mp3",".m4a",".aac",".wav",".flac",".wma",".ogg"];
    public bool Any => new[]{Song,Movie,Voice,Moves,Entrance,Music,Titantron,Announcer,Call}.Any(s=>s.Length>0);
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(ModId) || ModId.Length>150 || ModId.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || ModId.IndexOfAny(['/','\\',':'])>=0 || ModId is "." or ".." || ModId.EndsWith('.') || ModId.EndsWith(' ')) throw new InvalidDataException("Informe um ID de mod válido.");
        CheckFile(Song,Audio); CheckFile(Voice,Audio); CheckFile(Movie,[".bik",".mp4"]); CheckFile(Moves,[".txt"]);
        CheckId(Entrance,0,65535,"Entrada"); CheckId(Music,1,253,"Música nativa"); CheckId(Titantron,0,65535,"Titantron nativo"); CheckId(Call,0,83,"Apelido");
        if(Announcer.Length>0&&!Regex.IsMatch(Announcer,@"^[A-Z0-9]{1,24}$")) throw new InvalidDataException("Anunciador: use o código de 1–24 letras maiúsculas/números.");
        if(Song.Length>0&&Music.Length>0 || Movie.Length>0&&Titantron.Length>0 || Voice.Length>0&&Announcer.Length>0) throw new InvalidDataException("Escolha arquivo OU ID/código nativo para cada tipo de mídia.");
        if(Moves.Length>0)
        {
            int n=0; var seen=new HashSet<int>();
            foreach(string raw in File.ReadLines(Moves))
            {
                var line=raw.Trim();if(line.Length==0||line.StartsWith('#')||line.StartsWith(';'))continue;
                var m=Regex.Match(line,@"^0x([0-9a-fA-F]{1,3})\s*=\s*([0-9]{1,5})$");
                if(!m.Success || !int.TryParse(m.Groups[1].Value,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out int off) || off>0x1bf || off%2!=0 || !seen.Add(off) || !int.TryParse(m.Groups[2].Value,out int id) || id>65535) throw new InvalidDataException("Moveset inválido: "+line);
                n++;
            }
            if(n==0)throw new InvalidDataException("Moveset vazio.");
        }
        if(Movie.EndsWith(".bik",StringComparison.OrdinalIgnoreCase))
        {
            using var f=File.OpenRead(Movie);using var b=new BinaryReader(f);
            if(f.Length<28 || Encoding.ASCII.GetString(b.ReadBytes(3))!="BIK") throw new InvalidDataException("O filme não é Bink 1.");
            f.Position=20;if(b.ReadUInt32()!=320 || b.ReadUInt32()!=320) throw new InvalidDataException("O filme Bink deve ser 320 x 320, Titantron + Minitron.");
        }
    }
    static void CheckFile(string s,string[] ext)
    {
        if(s.Length==0)return;
        if(!File.Exists(s)||!ext.Contains(Path.GetExtension(s).ToLowerInvariant())||new FileInfo(s).Length<=0||new FileInfo(s).Length>=1_900_000_000)throw new InvalidDataException("Arquivo ausente, inválido ou muito grande: "+s);
    }
    static void CheckId(string s,int lo,int hi,string label)
    {
        if(s.Length!=0&&(!int.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out int n)||n<lo||n>hi))throw new InvalidDataException(label+": ID inválido.");
    }
}

public static class ExportMedia
{
    sealed record Asset(string Key,string Source,string Name);
    sealed record Stage(string Target,string Temp);
    static readonly UTF8Encoding Utf8=new(false,true);
    static string Str(JsonObject o,string k)=>o[k]?.ToString()??"";
    public static bool IsTarget(JsonObject req,Choice c)=>new[]{"port","port_project","save_existing_superstar"}.Contains(Str(req,"command"))&&StringComparer.OrdinalIgnoreCase.Equals(Str(req,"mod_id"),c.ModId);
    static string Normal(string s)=>s.Replace('\\','/');
    static string Hash(string path){using var f=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(f)).ToLowerInvariant();}
    static string NewTemp(string target)=>target+".forge-"+Guid.NewGuid().ToString("N")+".tmp";
    static List<Asset> Assets(Choice c)
    {
        var a=new List<Asset>();
        foreach(var (key,source) in new[]{("song",c.Song),("movie",c.Movie),("voice",c.Voice),("moves",c.Moves)})
        {
            if(source.Length==0)continue;
            if(key=="movie"&&source.EndsWith(".mp4",StringComparison.OrdinalIgnoreCase))
            {
                var (mp4,bik)=VideoNative.PreparePair(source);
                string name="forge_movie_"+Hash(mp4)[..16];
                a.Add(new(key,mp4,name+".mp4"));
                a.Add(new("",bik,name+".bik"));
            }
            else a.Add(new(key,source,"forge_"+key+"_"+Hash(source)[..16]+Path.GetExtension(source).ToLowerInvariant()));
        }
        return a;
    }
    static Dictionary<string,string> Fields(string manifest)
    {
        var d=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var l in manifest.Split('\n'))
        {
            int p=l.IndexOf('=');if(p<=0)continue;
            var k=l[..p].Trim().TrimStart('\uFEFF');
            if(k.StartsWith('#')||k.StartsWith(';'))continue;
            d[k]=l[(p+1)..].Trim();
        }
        return d;
    }
    static string UpdateManifest(string manifest,Choice c,List<Asset> assets)
    {
        var before=Fields(manifest);
        if(!before.TryGetValue("type",out var type)||!type.Equals("superstar",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Manifesto não é de superstar.");
        if(!before.TryGetValue("id",out var id)||!id.Equals(c.ModId,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("ID do manifesto diferente do projeto armado: "+id);
        var set=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var a in assets)if(a.Key.Length>0)set[a.Key]=a.Name;
        foreach(var (k,v) in new[]{("entrance",c.Entrance),("music",c.Music),("titantron",c.Titantron),("announcer",c.Announcer),("call",c.Call)})if(v.Length>0)set[k]=v;
        var remove=new HashSet<string>(set.Keys,StringComparer.OrdinalIgnoreCase);
        void Exclusive(string a,string b){if(set.ContainsKey(a))remove.Add(b);if(set.ContainsKey(b))remove.Add(a);}
        Exclusive("song","music");Exclusive("movie","titantron");Exclusive("voice","announcer");
        if(set.ContainsKey("song")){remove.Add("theme_gain");remove.Add("theme_gain_auto");}
        var lines=manifest.Replace("\r\n","\n").Split('\n').Where(l=>{
            int p=l.IndexOf('=');return p<=0||!remove.Contains(l[..p].Trim().TrimStart('\uFEFF'));
        }).ToList();
        while(lines.Count>0&&lines[^1].Length==0)lines.RemoveAt(lines.Count-1);
        lines.AddRange(set.Select(x=>x.Key+"="+x.Value));
        return string.Join("\r\n",lines)+"\r\n";
    }
    static void CopyEntry(ZipArchive dst,ZipArchiveEntry src,Stream? replacement=null)
    {
        var e=dst.CreateEntry(src.FullName,CompressionLevel.NoCompression);
        e.LastWriteTime=src.LastWriteTime;e.ExternalAttributes=src.ExternalAttributes;
        using var to=e.Open();
        if(replacement!=null)replacement.CopyTo(to);else{using var f=src.Open();f.CopyTo(to);}
    }
    static string ReadText(ZipArchiveEntry entry)
    {
        if(entry.Length>2_000_000)throw new InvalidDataException("Manifesto grande demais.");
        using var r=new StreamReader(entry.Open(),Utf8,true);return r.ReadToEnd();
    }
    static void ValidateNames(ZipArchive z)
    {
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var e in z.Entries)
        {
            var n=Normal(e.FullName);if(!seen.Add(n)||n.StartsWith('/')||n.Contains(':')||n.Split('/').Contains(".."))throw new InvalidDataException("ZIP contém nome inválido ou duplicado: "+n);
        }
    }
    static string BuildMod(string source,string temp,Choice c,List<Asset> assets)
    {
        using var zin=ZipFile.OpenRead(source);ValidateNames(zin);
        var entries=zin.Entries.ToDictionary(x=>Normal(x.FullName),StringComparer.OrdinalIgnoreCase);
        if(!entries.TryGetValue("manifest.txt",out var man)||!entries.ContainsKey("ch.pac"))throw new InvalidDataException("SVRMOD sem manifesto ou modelo principal.");
        var manifest=UpdateManifest(ReadText(man),c,assets);
        using(var zo=ZipFile.Open(temp,ZipArchiveMode.Create))
        {
            foreach(var e in zin.Entries)
            {
                if(ReferenceEquals(e,man)){using var ms=new MemoryStream(Utf8.GetBytes(manifest));CopyEntry(zo,e,ms);}
                else if(!assets.Any(a=>a.Name.Equals(Normal(e.FullName),StringComparison.OrdinalIgnoreCase)))CopyEntry(zo,e);
                else
                {
                    var a=assets.Single(a=>a.Name.Equals(Normal(e.FullName),StringComparison.OrdinalIgnoreCase));
                    using var s=e.Open();using var f=File.OpenRead(a.Source);
                    if(!SHA256.HashData(s).SequenceEqual(SHA256.HashData(f)))throw new InvalidDataException("Colisão de nome de mídia.");
                    CopyEntry(zo,e);
                }
            }
            foreach(var a in assets)if(!entries.ContainsKey(a.Name))zo.CreateEntryFromFile(a.Source,a.Name,CompressionLevel.NoCompression);
        }
        using(var check=ZipFile.OpenRead(temp))
        {
            ValidateNames(check);var m=check.GetEntry(man.FullName)??throw new InvalidDataException("Manifesto ausente após exportação.");
            if(ReadText(m)!=manifest)throw new InvalidDataException("Manifesto não gravado.");
            foreach(var a in assets){using var f=(check.GetEntry(a.Name)??throw new InvalidDataException("Mídia ausente.")).Open();if(Convert.ToHexString(SHA256.HashData(f)).ToLowerInvariant()!=Hash(a.Source))throw new InvalidDataException("Mídia diferente.");}
            foreach(var e in zin.Entries)
            {
                if(ReferenceEquals(e,man))continue;
                var dest=check.GetEntry(e.FullName)??throw new InvalidDataException("Entrada original perdida: "+e.FullName);
                if(dest.Length!=e.Length)throw new InvalidDataException("Entrada original alterada: "+e.FullName);
            }
        }
        if(new FileInfo(temp).Length>=2_147_000_000)throw new InvalidDataException("SVRMOD excede o limite de 2 GB.");
        return manifest;
    }
    static void BuildShare(string source,string temp,string modPath,string newMod)
    {
        using var zin=ZipFile.OpenRead(source);ValidateNames(zin);
        var name=Path.GetFileName(modPath);
        var matches=zin.Entries.Where(e=>Path.GetFileName(Normal(e.FullName)).Equals(name,StringComparison.OrdinalIgnoreCase)).ToList();
        if(matches.Count!=1)throw new InvalidDataException("Pacote HD não contém exatamente um SVRMOD correspondente.");
        using(var zo=ZipFile.Open(temp,ZipArchiveMode.Create))
            foreach(var e in zin.Entries){if(ReferenceEquals(e,matches[0])){using var f=File.OpenRead(newMod);CopyEntry(zo,e,f);}else CopyEntry(zo,e);}
        using var ck=ZipFile.OpenRead(temp);ValidateNames(ck);
        using var packed=(ck.GetEntry(matches[0].FullName)??throw new InvalidDataException("SVRMOD ausente no pacote HD.")).Open();
        using var orig=File.OpenRead(newMod);
        if(!SHA256.HashData(packed).SequenceEqual(SHA256.HashData(orig)))throw new InvalidDataException("Pacote HD divergente.");
    }
    public static void Apply(JsonObject request,JsonObject result,Choice c)
    {
        c.Validate();if(!c.Any||!IsTarget(request,c))return;
        if(c.Movie.EndsWith(".bik",StringComparison.OrdinalIgnoreCase)&&!VideoNative.Valid(c.Movie))throw new InvalidDataException("Bink inválido.");
        string mod=Path.GetFullPath(Str(result,"svrmod"));
        if(!mod.EndsWith(".svrmod",StringComparison.OrdinalIgnoreCase)||!File.Exists(mod))throw new InvalidDataException("Exportador não devolveu SVRMOD válido.");
        var input=Str(request,"input_svrmod");
        if(input.Length>0&&Path.GetFullPath(input).Equals(mod,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("O original jamais será sobrescrito.");
        var assets=Assets(c);var stages=new List<Stage>();var committed=new List<(string Target,string? Backup)>();
        void StageFile(string target,Action<string> build)
        {
            var temp=NewTemp(target);stages.Add(new(target,temp));build(temp);
        }
        try
        {
            string newManifest="";
            StageFile(mod,t=>newManifest=BuildMod(mod,t,c,assets));
            string share=Str(result,"share_zip");
            if(share.Length>0){if(!File.Exists(share))throw new InvalidDataException("Pacote compartilhável não encontrado.");StageFile(share,t=>BuildShare(share,t,mod,stages[0].Temp));}
            // Only update the converter's own generated mod folder, not the game or the input archive.
            if(Str(request,"command")!="save_existing_superstar")
            {
                string dir=Path.GetFullPath(Str(result,"out"));string man=Path.Combine(dir,"manifest.txt");
                if(!File.Exists(man)||!File.Exists(Path.Combine(dir,"ch.pac")))throw new InvalidDataException("Pasta de saída original não encontrada.");
                string updated=UpdateManifest(File.ReadAllText(man,Utf8),c,assets);
                foreach(var a in assets)
                {
                    string dst=Path.Combine(dir,a.Name);
                    if(File.Exists(dst)){if(Hash(dst)!=Hash(a.Source))throw new InvalidDataException("Colisão de mídia na pasta.");}
                    else StageFile(dst,t=>File.Copy(a.Source,t));
                }
                StageFile(man,t=>File.WriteAllText(t,updated,Utf8));
            }
            foreach(var s in stages)
            {
                if(File.Exists(s.Target)){string bak=NewTemp(s.Target);File.Replace(s.Temp,s.Target,bak);committed.Add((s.Target,bak));}
                else{File.Move(s.Temp,s.Target);committed.Add((s.Target,null));}
            }
            foreach(var x in committed)if(x.Backup!=null)try{File.Delete(x.Backup);}catch{}
        }
        catch
        {
            foreach(var x in committed.AsEnumerable().Reverse())
                try{if(x.Backup!=null)File.Replace(x.Backup,x.Target,null);else File.Delete(x.Target);}catch{}
            throw;
        }
        finally{foreach(var s in stages)try{File.Delete(s.Temp);}catch{}}
    }
}
