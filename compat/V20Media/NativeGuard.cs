using System.Reflection;
using System.Text.Json.Nodes;
using System.IO.Compression;
using System.Buffers.Binary;
using System.Text;
using HarmonyLib;
namespace Forge.Media;

// Native editor options are never replaced by Forge. The guard works on the
// real PortCmd method of the shipped editor and the completed package.
public static class NativeGuard
{
    public static bool Enabled{get;private set;}
    static string S(JsonObject o,string k)=>o[k]?.ToString()??"";
    public static void Install(Assembly engine)
    {
        var t=engine.GetType("PortIT.Engine.Worker",true)!;
        var h=new Harmony("svrforge.native.recovery");
        var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var port=t.GetMethod("PortCmd",flags,null,[typeof(JsonObject)],null)??throw new MissingMethodException("PortCmd");
        h.Patch(port,prefix:new HarmonyMethod(typeof(NativeGuard),nameof(BeforePort)));
        var inst=t.GetMethod("Install",flags,null,[typeof(JsonObject)],null)??throw new MissingMethodException("Install");
        h.Patch(inst,prefix:new HarmonyMethod(typeof(NativeGuard),nameof(BeforeInstall)),postfix:new HarmonyMethod(typeof(NativeGuard),nameof(AfterInstall)));
        var run=t.GetMethod("Run",BindingFlags.Instance|BindingFlags.Public,null,[typeof(JsonObject)],null)!;
        h.Patch(run,postfix:new HarmonyMethod(typeof(NativeGuard),nameof(CheckResult)){priority=Priority.Last});
        Enabled=true;StartupHook.Log("Native export/install guard active (no setting overrides)");
    }
    public static void BeforePort(JsonObject __0)
    {
        string game=S(__0,"game"),output=S(__0,"out");
        if(int.TryParse(S(__0,"base"),out int b)&&b>=100&&b<=321)
        {
            string template=S(__0,"template");
            if(template.Length==0)template=Path.Combine(game,"pac","ch",$"ch{b:000}.pac");
            if(!File.Exists(template))throw new FileNotFoundException("O esqueleto escolhido não foi encontrado. Não será usado outro automaticamente.",template);
            StartupHook.Log($"Native request: base={b}; height_cm={S(__0,"height_cm")}; weight_kg={S(__0,"weight_kg")}; moving_hair={S(__0,"moving_hair")}; hair_feel={S(__0,"hair_feel")}");
        }
        if(output.Length==0)return;
        // Native RockFbx writes texture PNGs only if absent. A previous _work
        // directory can therefore reuse another character's maps. Preserve it
        // under a separate name, then let the native converter regenerate it.
        string work=Path.Combine(Path.GetFullPath(output),"_work");
        if(Directory.Exists(work)&&Directory.EnumerateFileSystemEntries(work).Any())
        {
            // Only rotate a converter-owned workspace, never an arbitrary folder.
            if(File.Exists(Path.Combine(work,"model.json"))||File.Exists(Path.Combine(work,"ch.pac")))
            {
                string backup=Path.Combine(Path.GetFullPath(output),"_forge_work_backup");
                Directory.CreateDirectory(backup);
                string to=Path.Combine(backup,DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff")+"_"+Guid.NewGuid().ToString("N")[..8]);
                Directory.Move(work,to);StartupHook.Log("Previous generated workspace preserved: "+to);
            }
        }
    }
    public sealed record InstallState(string Game,string Id,string[] History);
    public static void BeforeInstall(JsonObject __0,out InstallState __state)
    {
        string game=S(__0,"game"),id=S(__0,"mod_id");
        __state=new(game,id,[]);
        if(game.Length==0||id.Length==0||Path.GetFileName(id)!=id||id is "." or "..")return;
        var dirs=new List<string>{Path.Combine(game,"Mods","Superstars",id)};
        string backup=Path.Combine(game,"Mods","_portit_backup");
        if(Directory.Exists(backup))dirs.AddRange(Directory.EnumerateDirectories(backup).Where(x=>Path.GetFileName(x).StartsWith(id+"_",StringComparison.OrdinalIgnoreCase)).OrderByDescending(x=>x).Take(30));
        var history=new HashSet<string>(StringComparer.Ordinal);
        foreach(var d in dirs)
        {
            string manifest=Path.Combine(d,"manifest.txt"),applied=Path.Combine(d,".applied");
            if(!File.Exists(manifest)||!File.Exists(applied)||new FileInfo(applied).Length>100000)continue;
            if(!InstallSaved.Manifest(manifest).TryGetValue("id",out var found)||!found.Equals(id,StringComparison.OrdinalIgnoreCase))continue;
            foreach(var line in File.ReadLines(applied))if(HistoryLine(line))history.Add(line);
        }
        __state=new(game,id,history.ToArray());
    }
    static bool HistoryLine(string l)
    {
        int i=l.IndexOf('=');if(i<=0||l.Length>250)return false;
        string k=l[..i],v=l[(i+1)..];
        return v.Length>0&&(k=="song"?v.Length<=39&&v.All(c=>c>=32&&c<=126):k=="cae"?v.Length<=8&&v.All(Uri.IsHexDigit):
            (k is "movie" or "music" or "entrance")&&int.TryParse(v,out int n)&&n>=0&&n<=65535);
    }
    public static void AfterInstall(JsonObject __result,InstallState __state)
    {
        string dest=S(__result,"installed");if(dest.Length==0||!Directory.Exists(dest))return;
        string path=Path.Combine(dest,".applied"),manifest=Path.Combine(dest,"manifest.txt");
        if(!File.Exists(manifest))return;
        var m=InstallSaved.Manifest(manifest);
        var all=(File.Exists(path)?File.ReadAllLines(path):[]).Concat(__state.History).Where(HistoryLine).ToHashSet(StringComparer.Ordinal);
        // The loader leaves existing saved choices alone unless the value was
        // previously assigned by this mod, or was the base's. For a requested
        // custom theme/movie, repair only the explicit missing-media values.
        if(m.TryGetValue("song",out var song)&&song.Length>0&&File.Exists(Path.Combine(dest,song))){all.Add("music=0");all.Add("music=255");}
        if(m.TryGetValue("movie",out var movie)&&movie.Length>0&&File.Exists(Path.Combine(dest,movie))){all.Add("movie=0");all.Add("movie=65535");}
        if(all.Count>0)
        {
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{File.WriteAllLines(temp,all,new UTF8Encoding(false));File.Move(temp,path,true);}finally{if(File.Exists(temp))File.Delete(temp);}
        }
        InvalidateOverlay(__state.Game,__state.Id);
    }
    public static int InvalidateOverlay(string game,string id)
    {
        // Only the loader-generated .src stamps of this mod, identified by
        // the actual keys.txt mapping. Preserve roster IDs, PACs and saves.
        string keys=Path.Combine(game,"Mods","Superstars","keys.txt"),overlay=Path.Combine(game,"Mods","SuperstarOverlay");
        if(!File.Exists(keys)||!Directory.Exists(overlay))return 0;
        var map=File.ReadLines(keys).Select(l=>l.Split('\t')).Where(p=>p.Length==2&&int.TryParse(p[1],out int k)&&k>=400&&k<=999&&k!=512).ToArray();
        var row=map.Where(p=>p[0].Equals(id,StringComparison.OrdinalIgnoreCase)).ToArray();
        if(row.Length!=1||map.Count(p=>p[1]==row[0][1])!=1)return 0;
        int key=int.Parse(row[0][1]);
        var names=new List<string>{$"ch{key:000}.pac.src",$"ssf{key:000}.pac.src"};
        for(int i=1;i<=4;i++)names.Add($"ch{key:000}_a{i}.pac.src");
        var found=names.Select(n=>Path.Combine(overlay,n)).Where(File.Exists).ToArray();
        if(found.Length==0)return 0;
        string backup=Path.Combine(game,"Mods","_forge_overlay_backup",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(backup);
        foreach(var f in found)File.Move(f,Path.Combine(backup,Path.GetFileName(f)));
        StartupHook.Log("Invalidated only this superstar's generated overlay stamps: "+id);
        return found.Length;
    }
    public static (int Base,int Mask) RingEntries(Stream stream)
    {
        byte[] d=new byte[0x4000];stream.ReadExactly(d);
        if(!d.AsSpan(0,4).SequenceEqual("EPK8"u8))throw new InvalidDataException("PAC de personagem inválido.");
        int baseId=0,mask=0;
        for(int p=0x800;p+12<=d.Length;)
        {
            if(d.AsSpan(p,4).SequenceEqual(new byte[4]))break;
            bool emd=d.AsSpan(p,4).SequenceEqual("EMD "u8);
            int words=BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p+4,2));
            if(words%4!=0||p+12+words*4>d.Length)throw new InvalidDataException("Tabela PAC inválida.");
            p+=12;
            for(int n=0;n<words/4;n++,p+=16)
            {
                if(!emd||d[p+6]<(byte)'0'||d[p+6]>(byte)'3'||d[p+7]!=(byte)'2')continue;
                if(!int.TryParse(Encoding.ASCII.GetString(d,p,6),out int b))continue;
                if(baseId!=0&&baseId!=b)throw new InvalidDataException("Bases diferentes no mesmo PAC.");
                baseId=b;mask|=1<<(d[p+6]-'0');
            }
        }
        return(baseId,mask);
    }
    public static (int Base,int Attires) Inspect(string archive,bool requireRig)
    {
        using var z=ZipFile.OpenRead(archive);
        var e=z.GetEntry("manifest.txt")??throw new InvalidDataException("Manifesto ausente.");
        using var r=new StreamReader(e.Open());
        var m=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        while(r.ReadLine() is string l){int i=l.IndexOf('=');if(i>0)m[l[..i].Trim()]=l[(i+1)..].Trim();}
        int b=int.Parse(m["base"]);
        using var f=(z.GetEntry("ch.pac")??throw new InvalidDataException("ch.pac ausente.")).Open();
        var (model,mask)=RingEntries(f);
        if((mask&1)==0)throw new InvalidDataException("Attire principal ausente.");
        if(requireRig&&model!=b)throw new InvalidDataException($"O PAC foi criado com a base {model}, mas a selecionada foi {b}.");
        for(int i=1;i<=4;i++)
        {
            if(!m.TryGetValue($"attire{i}",out var name)||name.Length==0)continue;
            using var alt=(z.GetEntry(name)??throw new InvalidDataException($"Traje {i} sem arquivo.")).Open();
            if((RingEntries(alt).Mask&1)==0)throw new InvalidDataException($"Traje {i} sem modelo.");
            mask|=1<<(i-1);
        }
        int count=1;while(count<4&&(mask&(1<<count))!=0)count++;
        if(mask!=(1<<count)-1)throw new InvalidDataException("Trajes não contíguos.");
        foreach(string k in new[]{"song","movie"})
            if(m.TryGetValue(k,out string? v)&&v.Length>0&&(z.GetEntry(v)==null||z.GetEntry(v)!.Length==0))throw new InvalidDataException("Mídia sem arquivo: "+k);
        return(b,count);
    }
    public static void CheckResult(JsonObject __0,JsonObject __result)
    {
        if(__result["forge_native_checked"]!=null||__result["ok"]?.GetValue<bool>()!=true)return;
        string cmd=S(__0,"command"),path=S(__result,"svrmod");
        if(cmd is not ("port" or "port_project" or "save_existing_superstar")||!File.Exists(path))return;
        try
        {
            bool fresh=cmd is "port" or "port_project";
            var (b,count)=Inspect(path,fresh||__0["rebuild_main"] is JsonObject);
            if(int.TryParse(S(__0,"base"),out int expected)&&expected!=b)throw new InvalidDataException($"Base escolhida {expected}, exportada {b}.");
            if(fresh)
            {
                int want=1+((__0["extra_attires"] as JsonArray)?.Count??0);
                if(count!=want)throw new InvalidDataException($"Foram escolhidos {want} trajes, mas exportados {count}.");
            }
            __result["forge_native_checked"]=true;
            if(__result["report"] is JsonArray a)a.Add($"SvR Forge: base {b}, {count} traje(s) reais no arquivo.");
            StartupHook.Log($"Archive confirmed: base {b}; {count} attire(s)");
        }
        catch(Exception ex){__result["ok"]=false;__result["error"]=ex.Message;StartupHook.Log("Export audit rejected: "+ex);}
    }
}