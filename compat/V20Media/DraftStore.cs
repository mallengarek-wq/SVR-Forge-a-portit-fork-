using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Forge.Media;
public sealed record Draft(string Song="",string Movie="",string Voice="",string Moves="",string Entrance="",string Music="",string Titantron="",string Announcer="",string Call="",string Render="",string Full="",string Small="")
{
    public Choice Choice(string id)=>new(id,Song,Movie,Voice,Moves,Entrance,Music,Titantron,Announcer,Call);
    public bool HasRender=>Render.Length+Full.Length+Small.Length>0;
}
public sealed record Scope(string Key,string ModId,string SourceId,string Input)
{
    static bool Eq(string a,string b)=>StringComparer.OrdinalIgnoreCase.Equals(a,b);
    public bool Matches(JsonObject req)
    {
        string S(string k)=>req[k]?.ToString()??"";
        if(!Eq(S("mod_id"),ModId))return false;
        if(Input.Length>0)return S("command")=="save_existing_superstar"&&Eq(Path.GetFullPath(S("input_svrmod")),Path.GetFullPath(Input));
        return S("command") is "port" or "port_project"&&SourceId.Length>0&&Eq(S("id"),SourceId);
    }
}
public sealed class DraftStore(string root)
{
    public static string DefaultRoot=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PortIT","ForgeDrafts");
    string Folder(string key)=>Path.Combine(root,Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key.ToUpperInvariant()))));
    public Draft Load(string key)
    {
        string f=Path.Combine(Folder(key),"draft.json");
        if(!File.Exists(f))return new();
        return JsonSerializer.Deserialize<Draft>(File.ReadAllText(f))??new();
    }
    public void Save(string key,Draft d)
    {
        var dir=Folder(key);Directory.CreateDirectory(dir);
        var f=Path.Combine(dir,"draft.json");var tmp=f+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(tmp,JsonSerializer.Serialize(d,new JsonSerializerOptions{WriteIndented=true}));File.Move(tmp,f,true);}
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    public string Capture(string key,string path)
    {
        using var s=File.OpenRead(path);
        if(s.Length==0||s.Length>=1_900_000_000)throw new InvalidDataException("Arquivo vazio ou acima do limite de 1,9 GB.");
        var hash=Convert.ToHexString(SHA256.HashData(s));s.Position=0;
        var dir=Path.Combine(Folder(key),"assets",hash);Directory.CreateDirectory(dir);
        string dest=Path.Combine(dir,Path.GetFileName(path));
        if(!File.Exists(dest))
        {
            string tmp=dest+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{using(var to=File.Create(tmp))s.CopyTo(to);File.Move(tmp,dest);}
            finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        return dest;
    }
    public static Dictionary<string,string> Existing(string path)
    {
        var values=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        if(!File.Exists(path))return values;
        using var z=ZipFile.OpenRead(path);
        var e=z.GetEntry("manifest.txt");if(e==null||e.Length>2_000_000)return values;
        using var reader=new StreamReader(e.Open());
        while(reader.ReadLine() is string line)
        {
            int pos=line.IndexOf('=');if(pos>0)values[line[..pos].Trim()]=line[(pos+1)..].Trim();
        }
        foreach(var name in new[]{"render.dds","render_full.dds","render_small.dds"})if(z.GetEntry(name)!=null)values[name]=name;
        return values;
    }
}
public static class DraftRequest
{
    public static void AddRenders(JsonObject req,Draft d)
    {
        void Set(string key,string path)
        {
            if(path.Length==0)return;
            if(!File.Exists(path))throw new FileNotFoundException("Render do rascunho ausente",path);
            req[key]=path;
        }
        if(req["command"]?.ToString()=="save_existing_superstar")
        {
            Set("portrait_path",d.Render);Set("render_full_path",d.Full);Set("render_small_path",d.Small);
        }
        else if(d.Render.Length>0)
        {
            Set("portrait_path",d.Render);
            if(req["command"]?.ToString()=="port"){req["command"]="port_project";if(req["extra_attires"]==null)req["extra_attires"]=new JsonArray();}
        }
    }
}
