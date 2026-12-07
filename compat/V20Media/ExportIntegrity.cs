using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.IO.Compression;
using System.Buffers.Binary;
using System.Text;
using HarmonyLib;
namespace Forge.Media;

// Enforce the selected rig and hair options at both the UI request and every
// native ring/entrance build. No change to the base profile of an existing save.
public static class ExportIntegrity
{
    public sealed record Settings(int Base,string Template,bool Hair,string Feel);
    static readonly AsyncLocal<Settings?> Current=new();
    public static Settings? Active=>Current.Value;
    public static bool Enabled{get;private set;}
    public static void Install(Assembly engine)
    {
        var worker=engine.GetType("PortIT.Engine.Worker",true)!;
        var run=worker.GetMethod("Run",BindingFlags.Instance|BindingFlags.Public,null,[typeof(JsonObject)],null)!;
        var h=new Harmony("svrforge.v31.integrity");
        h.Patch(run,prefix:new HarmonyMethod(typeof(ExportIntegrity),nameof(BeforeRun)){priority=Priority.First},postfix:new HarmonyMethod(typeof(ExportIntegrity),nameof(AuditExport)){priority=Priority.Last},finalizer:new HarmonyMethod(typeof(ExportIntegrity),nameof(AfterRun)));
        var direct=worker.GetMethod("Port",BindingFlags.Instance|BindingFlags.NonPublic,null,[typeof(JsonObject)],null);
        if(direct!=null)h.Patch(direct,prefix:new HarmonyMethod(typeof(ExportIntegrity),nameof(BeforePort)));
        var p=engine.GetType("PortIT.Engine.Port.Port2k",true)!;
        foreach(var m in p.GetMethods(BindingFlags.Instance|BindingFlags.Public).Where(m=>m.Name=="Build"&&m.GetParameters().Any(p=>p.Name=="template")))
            h.Patch(m,prefix:new HarmonyMethod(typeof(ExportIntegrity),nameof(BeforeBuild)));
        var install=worker.GetMethod("Install",BindingFlags.Instance|BindingFlags.NonPublic,null,[typeof(JsonObject)],null)!;
        h.Patch(install,prefix:new HarmonyMethod(typeof(ExportIntegrity),nameof(BeforeInstall)),postfix:new HarmonyMethod(typeof(ExportIntegrity),nameof(AfterInstall)));
        Enabled=true;
        StartupHook.Log("V31 native rig, moving hair, and media history hooks installed");
    }
    static string S(JsonObject o,string k)=>o[k]?.ToString()??"";
    static bool On(JsonObject o,string k)=>o[k] is JsonObject||S(o,k).Equals("true",StringComparison.OrdinalIgnoreCase)||S(o,k)=="1";
    public static Settings? Prepare(JsonObject req)
    {
        string cmd=S(req,"command");
        if(cmd is not ("port" or "port_project" or "save_existing_superstar"))return null;
        if(int.TryParse(S(req,"base"),out int normalized))req["base"]=JsonNode.Parse(normalized.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if(cmd=="save_existing_superstar"&&!On(req,"rebuild_main"))
        {
            string input=S(req,"input_svrmod");
            if(File.Exists(input)&&int.TryParse(S(req,"base"),out int asked))
            {
                var old=DraftStore.Existing(input);
                if(old.TryGetValue("base",out var b0)&&int.TryParse(b0,out int prev)&&prev!=asked)
                    throw new InvalidDataException("Para trocar o esqueleto, selecione o modelo original e marque Refazer 3D do Attire 1. Trocar apenas base= não reconstrói o rig.");
            }
            return null;
        }
        if(!int.TryParse(S(req,"base"),out int b)||b<100||b>321)return null;
        string game=S(req,"game");if(game.Length==0)return null;
        string template=Path.Combine(game,"pac","ch",$"ch{b:000}.pac");
        if(!File.Exists(template))throw new FileNotFoundException($"Esqueleto selecionado ch{b:000}.pac não encontrado. O programa não usará outro automaticamente.",template);
        // Keep numeric values consistent with the native JsonNode reader.
        req["base"]=JsonNode.Parse(b.ToString(System.Globalization.CultureInfo.InvariantCulture));req["template"]=template;
        return new(b,template,On(req,"moving_hair"),S(req,"hair_feel"));
    }
    public static void BeforeRun(JsonObject __0,out Settings? __state)
    {
        __state=Current.Value;
        if(__state!=null&&S(__0,"command")=="port")BeforePort(__0);
        var policy=Prepare(__0);
        if(policy!=null)Current.Value=policy;
    }
    public static Exception? AfterRun(Exception? __exception,Settings? __state)
    {Current.Value=__state;return __exception;}
    public static void AuditExport(JsonObject __0,JsonObject __result)
    {
        if(__result["forge_attires"]!=null||__result["ok"]?.GetValue<bool>()!=true||S(__0,"command") is not ("port" or "port_project" or "save_existing_superstar"))return;
        string path=S(__result,"svrmod");if(!File.Exists(path))return;
        try
        {
            int? b=int.TryParse(S(__0,"base"),out int n)?n:null;
            int count=VerifyArchive(path,b);
            if(S(__0,"command") is "port" or "port_project")
            {
                int want=1+((__0["extra_attires"] as JsonArray)?.Count??0);
                if(count!=want)throw new InvalidDataException($"Exportação contém {count} trajes, mas foram solicitados {want}. Não instale este pacote.");
            }
            __result["forge_attires"]=count;
            if(__result["report"] is JsonArray a)a.Add($"SvR Forge: {count} traje(s) real(is); base={b?.ToString()??"original"}.");
        }
        catch(Exception ex){StartupHook.Log("Export verification: "+ex);__result["ok"]=false;__result["error"]=ex.Message;}
    }
    public static void BeforePort(JsonObject __0)
    {
        var s=Current.Value;if(s==null)return;
        __0["base"]=JsonNode.Parse(s.Base.ToString(System.Globalization.CultureInfo.InvariantCulture));__0["template"]=s.Template;__0["moving_hair"]=s.Hair;
    }
    public static void BeforeBuild(object __instance,MethodBase __originalMethod,object[] __args)
    {
        var s=Current.Value;if(s==null)return;
        var pars=__originalMethod.GetParameters();
        int i=Array.FindIndex(pars,x=>x.Name=="template");if(i>=0)__args[i]=s.Template;
        var f=__instance.GetType().GetField("MovingHair",BindingFlags.Public|BindingFlags.Instance);
        if(f?.FieldType==typeof(bool))f.SetValue(__instance,s.Hair);
        StartupHook.Log($"V31 native Build: ch{s.Base:000}, moving_hair={s.Hair}, feel={s.Feel}");
    }
    public static void BeforeInstall(JsonObject __0,out string[] __state)
    {
        __state=[];
        string game=S(__0,"game"),id=S(__0,"mod_id");
        new Choice(id,"","","","","","","","","").Validate();
        __state=History(game,id);
    }
    public static void AfterInstall(JsonObject __result,string[] __state)
    {
        if(__state.Length==0)return;
        string dest=S(__result,"installed");if(dest.Length==0||!Directory.Exists(dest))return;
        string path=Path.Combine(dest,".applied");
        var old=File.Exists(path)?File.ReadAllLines(path):[];
        var lines=old.Concat(__state).Where(ValidHistory).Distinct(StringComparer.Ordinal).ToArray();
        if(lines.Length==0)return;
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllLines(tmp,lines,new UTF8Encoding(false));File.Move(tmp,path,true);}
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    static bool ValidHistory(string s)
    {
        int i=s.IndexOf('=');if(i<=0||s.Length>250)return false;
        string key=s[..i],v=s[(i+1)..];
        return v.Length>0&&(key=="song"?v.Length<=39&&v.All(c=>c>=32&&c<=126):
            key=="cae"?v.Length<=8&&v.All(Uri.IsHexDigit):
            (key is "music" or "movie" or "entrance")&&int.TryParse(v,out int n)&&n>=0&&n<=65535);
    }
    public static string[] History(string game,string id)
    {
        var dirs=new List<string>{Path.Combine(game,"Mods","Superstars",id)};
        string back=Path.Combine(game,"Mods","_portit_backup");
        if(Directory.Exists(back))dirs.AddRange(Directory.EnumerateDirectories(back).Where(d=>Path.GetFileName(d).StartsWith(id+"_",StringComparison.OrdinalIgnoreCase)).OrderByDescending(x=>x).Take(40));
        var lines=new HashSet<string>(StringComparer.Ordinal);
        foreach(var d in dirs)
        {
            string m=Path.Combine(d,"manifest.txt"),p=Path.Combine(d,".applied");
            if(!File.Exists(m)||!File.Exists(p)||new FileInfo(p).Length>100_000)continue;
            if(!InstallSaved.Manifest(m).TryGetValue("id",out var actual)||!actual.Equals(id,StringComparison.OrdinalIgnoreCase))continue;
            foreach(var l in File.ReadLines(p))if(ValidHistory(l))lines.Add(l);
        }
        return lines.ToArray();
    }
    // Read the game's actual EMD attire digits, not labels or the base's number.
    public static int Mask(Stream file)
    {
        byte[] d=new byte[0x4000];file.ReadExactly(d);
        if(!d.AsSpan(0,4).SequenceEqual("EPK8"u8))throw new InvalidDataException("Modelo não é EPK8.");
        int mask=0;
        for(int p=0x800;p+12<=d.Length;)
        {
            if(d.AsSpan(p,4).SequenceEqual(new byte[4]))break;
            bool emd=d.AsSpan(p,4).SequenceEqual("EMD "u8);
            int words=BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p+4,2));
            if(words%4!=0||p+12+words*4>d.Length)throw new InvalidDataException("Tabela EPK8 inválida.");
            p+=12;
            for(int n=0;n<words/4;n++,p+=16)
                if(emd&&d[p+6]>=(byte)'0'&&d[p+6]<=(byte)'3'&&d[p+7]==(byte)'2')mask|=1<<(d[p+6]-'0');
        }
        return mask;
    }
    public static int VerifyArchive(string path,int? expectedBase=null)
    {
        using var z=ZipFile.OpenRead(path);
        var manifest=z.GetEntry("manifest.txt")??throw new InvalidDataException("Manifesto ausente.");
        using var reader=new StreamReader(manifest.Open());
        var fields=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        while(reader.ReadLine() is string line){int i=line.IndexOf('=');if(i>0)fields[line[..i].Trim()]=line[(i+1)..].Trim();}
        if(expectedBase!=null&&(!fields.TryGetValue("base",out var b)||b!=expectedBase.Value.ToString()))throw new InvalidDataException("O esqueleto selecionado não corresponde ao base= exportado.");
        var main=z.GetEntry("ch.pac")??throw new InvalidDataException("ch.pac ausente.");
        using var pac=main.Open();int mask=Mask(pac);
        for(int i=1;i<=4;i++)
        {
            if(!fields.TryGetValue($"attire{i}",out var value)||value.Length==0)continue;
            var e=z.GetEntry(value)??throw new InvalidDataException($"Attire {i} anunciado sem arquivo.");
            using var f=e.Open();if((Mask(f)&1)==0)throw new InvalidDataException($"Attire {i} sem modelo de luta.");
            mask|=1<<(i-1);
        }
        if((mask&1)==0)throw new InvalidDataException("Attire 1 não possui modelo de luta.");
        int count=1;while(count<4&&(mask&(1<<count))!=0)count++;
        if(mask!=(1<<count)-1)throw new InvalidDataException("Há lacunas nos trajes exportados. Não instale um traje invisível.");
        foreach(string k in new[]{"song","movie"})
        {
            if(fields.TryGetValue(k,out var v)&&v.Length>0&&(z.GetEntry(v)==null||z.GetEntry(v)!.Length==0))throw new InvalidDataException("Mídia ausente: "+k);
        }
        StartupHook.Log($"V31 archive verified: {count} real attires; base={fields.GetValueOrDefault("base")}");
        return count;
    }
}