using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Reflection;
namespace Forge.Media;

public static class InstallSaved
{
    public static string Hash(string path){using var f=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(f));}
    public static Dictionary<string,string> Manifest(string path)
    {
        var d=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var line in File.ReadLines(path))
        {
            int i=line.IndexOf('=');if(i<=0)continue;
            string k=line[..i].Trim();if(!k.StartsWith('#')&&!k.StartsWith(';'))d[k]=line[(i+1)..].Trim();
        }
        return d;
    }
    static string SafePath(string root,string name)
    {
        var n=name.Replace('\\','/');
        if(n.StartsWith('/')||n.Contains(':')||n.Split('/').Any(p=>p==".."||p=="."||p.Contains('\0')))throw new InvalidDataException("Caminho inválido no pacote: "+name);
        var f=Path.GetFullPath(Path.Combine(root,n));
        if(!f.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root))+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Caminho fora do pacote.");
        return f;
    }
    public static void ExtractVerified(string archive,string stage)
    {
        Directory.CreateDirectory(stage);
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var z=ZipFile.OpenRead(archive);
        foreach(var e in z.Entries)
        {
            string name=e.FullName.Replace('\\','/');
            if(name.EndsWith('/'))continue;
            var dest=SafePath(stage,name);
            if(!seen.Add(dest))throw new InvalidDataException("Arquivo duplicado: "+name);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            using var a=e.Open();using var b=File.Create(dest);a.CopyTo(b);
        }
        Validate(stage);
    }
    public static void Validate(string folder)
    {
        string manifest=Path.Combine(folder,"manifest.txt");
        if(!File.Exists(manifest)||!File.Exists(Path.Combine(folder,"ch.pac")))throw new InvalidDataException("SVRMOD sem manifesto ou modelo.");
        var m=Manifest(manifest);
        if(!m.TryGetValue("type",out var t)||t!="superstar")throw new InvalidDataException("Selecione um SVRMOD de lutador.");
        if(!m.TryGetValue("base",out var baseId)||!int.TryParse(baseId,out int b)||b<100||b>321)throw new InvalidDataException("Lutador-base inválido.");
        foreach(var k in new[]{"song","movie","voice","moves","attire1","attire2","attire3","attire4"})
            if(m.TryGetValue(k,out var f)&&f.Length>0&&!File.Exists(SafePath(folder,f)))throw new InvalidDataException("O manifesto referencia um arquivo ausente: "+k+"="+f);
        foreach(var (name,size) in new[]{("render.dds",512),("render_full.dds",512),("render_small.dds",256)})
        {
            string f=Path.Combine(folder,name);if(!File.Exists(f))continue;
            using var r=new BinaryReader(File.OpenRead(f));
            if(r.BaseStream.Length<128||r.ReadUInt32()!=0x20534444)throw new InvalidDataException("Render DDS inválido: "+name);
            r.BaseStream.Position=12;int h=r.ReadInt32(),w=r.ReadInt32();r.BaseStream.Position=84;
            if(w!=size||h!=size||r.ReadUInt32()!=0x35545844)throw new InvalidDataException("Render deve ser DXT5 "+size+" x "+size+": "+name);
        }
    }
    public static string Run(string archive,string game,string? hdZip=null)
    {
        if(!File.Exists(Path.Combine(game,"svr2011.exe")))throw new InvalidDataException("Selecione a pasta do WWE SvR 2011.");
        if(System.Diagnostics.Process.GetProcessesByName("svr2011").Length>0)throw new InvalidOperationException("Feche o jogo antes de instalar.");
        string temp=Path.Combine(Path.GetTempPath(),"ForgeInstall_"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            string stage=Path.Combine(temp,"mod");
            ExtractVerified(archive,stage);
            var fields=Manifest(Path.Combine(stage,"manifest.txt"));
            if(!fields.TryGetValue("id",out string? id)||string.IsNullOrWhiteSpace(id))throw new InvalidDataException("ID ausente.");
            new Choice(id,"","","","","","","","","").Validate();
            string target=Path.Combine(game,"Mods","Superstars",id);
            // The loader tracks which themes it assigned in .applied. Preserve this
            // history so updating a mod does not lose the previous assignments.
            string oldApplied=Path.Combine(target,".applied");
            if(File.Exists(oldApplied))File.Copy(oldApplied,Path.Combine(stage,".applied"),true);
            if(!string.IsNullOrWhiteSpace(hdZip)&&File.Exists(hdZip))
            {
                string textures=Path.Combine(stage,"texture_pack");Directory.CreateDirectory(textures);
                using var hd=ZipFile.OpenRead(hdZip);
                foreach(var e in hd.Entries)
                {
                    if(!e.Name.EndsWith(".dds",StringComparison.OrdinalIgnoreCase))continue;
                    string f=SafePath(textures,e.Name);
                    if(File.Exists(f))throw new InvalidDataException("Textura duplicada: "+e.Name);
                    e.ExtractToFile(f);
                }
            }
            var worker=Assembly.Load("PortIT.Engine").GetType("PortIT.Engine.Worker",true)!;
            var instance=Activator.CreateInstance(worker,[new Action<string>(s=>StartupHook.Log(s)),CancellationToken.None])!;
            var req=new JsonObject{["command"]="install",["mod_dir"]=stage,["game"]=game,["mod_id"]=id};
            var result=(JsonObject)worker.GetMethod("Run")!.Invoke(instance,[req])!;
            if(result["ok"]?.GetValue<bool>()!=true)throw new InvalidOperationException(result["error"]?.ToString()??"Falha na instalação.");
            string dest=result["installed"]?.ToString()??throw new InvalidDataException("Motor não devolveu a pasta instalada.");
            Validate(dest);
            foreach(var f in Directory.EnumerateFiles(stage,"*",SearchOption.AllDirectories))
            {
                string relative=Path.GetRelativePath(stage,f);
                if(relative.StartsWith("texture_pack"+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||relative==".applied")continue;
                string installed=Path.Combine(dest,relative);
                if(!File.Exists(installed)||Hash(f)!=Hash(installed))throw new InvalidDataException("Instalação divergente: "+relative);
            }
            return dest;
        }
        finally{try{Directory.Delete(temp,true);}catch{}}
    }
}