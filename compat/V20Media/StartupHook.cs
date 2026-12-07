using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Threading;
using HarmonyLib;
using Forge.Media;
public static class StartupHook
{
    static readonly ConditionalWeakTable<Window,object> Seen=new();
    public static void Initialize()
    {
        if(Environment.GetEnvironmentVariable("FORGE_MEDIA_DISABLED")=="1")return;
        try{AssemblyLoadContext.Default.Resolving+=Resolve;Start();}catch(Exception ex){Log("Startup: "+ex);}
    }
    static Assembly? Resolve(AssemblyLoadContext c,AssemblyName n)
    {
        if(n.Name!="0Harmony")return null;
        var p=Path.Combine(AppContext.BaseDirectory,"0Harmony.dll");return File.Exists(p)?c.LoadFromAssemblyPath(p):null;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Start()
    {
        var engine=Assembly.Load("PortIT.Engine");
        CleanExport.Install(engine);
        try{HairImport.Install(engine);}catch(Exception ex){Log("Legacy hair texture recovery unavailable: "+ex);}
        try{ModelCorrection.Install(engine);FinalPac.Install(engine);}catch(Exception ex){Log("Model correction unavailable: "+ex);}
        var t=engine.GetType("PortIT.Engine.Worker",true)!;
        MediaHook.Install(t.GetMethod("Run",BindingFlags.Public|BindingFlags.Instance,null,[typeof(JsonObject)],null)!);
        var ui=Assembly.Load("PortIT").GetType("PortIT.Core.Engine",true)!;
        var run=ui.GetMethods(BindingFlags.Static|BindingFlags.Public).Single(m=>m.Name=="Run"&&m.GetParameters().Length==4);
        var uiHarmony=new Harmony("svrforge.v23.ui");
        uiHarmony.Patch(run,prefix:new HarmonyMethod(typeof(MediaHook),nameof(MediaHook.SyncRequest)));
        var window=Assembly.Load("PortIT").GetType("PortIT.MainWindow",true)!;
        uiHarmony.Patch(window.GetMethod("PortRequest",BindingFlags.Instance|BindingFlags.NonPublic)!,postfix:new HarmonyMethod(typeof(MediaHook),nameof(MediaHook.CaptureNativePort)));
        Control.LoadedEvent.AddClassHandler<Control>((control,e)=>{
            var w=control as Window??TopLevel.GetTopLevel(control) as Window;
            if(w==null||w.GetType().FullName!="PortIT.MainWindow"||Seen.TryGetValue(w,out _))return;
            Seen.Add(w,new object());
            Dispatcher.UIThread.Post(()=>{try{new ProjectBar(w).Install();}catch(Exception ex){Log("UI: "+ex);}},DispatcherPriority.Background);
        });
        Log("Persistent media module loaded");
    }
    internal static void Log(string s)
    {
        try{var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PortIT");Directory.CreateDirectory(dir);File.AppendAllText(Path.Combine(dir,"forge-media.log"),DateTime.Now.ToString("s")+" "+s+Environment.NewLine);}catch{}
    }
}
public static class MediaHook
{
    static readonly object Gate=new();
    public sealed record Job(Scope Scope,Draft Draft);
    static Job? active;
    static bool running;
    public static event Action<string>? Changed;
    public static event Action<string,string,string>? Exported;
    public static Action? RefreshUI;
    public static void SyncRequest(Dictionary<string,object?> __1)
    {
        if(!__1.TryGetValue("command",out var command)||command?.ToString() is not ("port" or "port_project" or "save_existing_superstar"))return;
        CapturePort(__1);
    }
    public static void CaptureNativePort(object __instance,Dictionary<string,object?> __result)
    {
        const BindingFlags f=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        var native=__instance.GetType().GetField("StyleBox",f)?.GetValue(__instance)??__instance.GetType().GetProperty("StyleBox",f)?.GetValue(__instance);
        if(native is not ComboBox box||box.SelectedItem==null)throw new InvalidOperationException("Selecione um esqueleto/base válido.");
        var style=box.SelectedItem;
        if(style.GetType().GetProperty("Base",f)?.GetValue(style) is not int b||b<100||b>321)
            throw new InvalidOperationException("Base nativa inválida.");
        __result["base"]=b;
        CapturePort(__result);
    }
    public static void CapturePort(Dictionary<string,object?> __result)
    {
        if(Dispatcher.UIThread.CheckAccess())RefreshUI?.Invoke();
        if(__result.ContainsKey("forge_draft"))return;
        lock(Gate)
        {
            if(active==null)return;
            var r=System.Text.Json.JsonSerializer.SerializeToNode(__result)!.AsObject();
            if(active.Scope.Matches(r))__result["forge_draft"]=System.Text.Json.JsonSerializer.SerializeToNode(active);
        }
    }
    public static void Set(Scope? scope,Draft? draft)
    {lock(Gate){active=scope==null||draft==null?null:new Job(scope,draft);}}
    public static void Install(MethodInfo method)
    {
        ArgumentNullException.ThrowIfNull(method);
        new Harmony("svrforge.v22.persist").Patch(method,prefix:new HarmonyMethod(typeof(MediaHook),nameof(Before)),postfix:new HarmonyMethod(typeof(MediaHook),nameof(After)),finalizer:new HarmonyMethod(typeof(MediaHook),nameof(Finish)));
    }
    public static void Before(JsonObject __0,out Job? __state)
    {
        __state=null;
        lock(Gate)
        {
            Job? job=null;
            if(__0["forge_draft"] is JsonObject snapshot)
            {
                job=System.Text.Json.JsonSerializer.Deserialize<Job>(snapshot.ToJsonString());
                __0.Remove("forge_draft");
                if(job==null||!job.Scope.Matches(__0))throw new InvalidDataException("Midia vinculada a outro projeto.");
            }
            else if(active!=null&&active.Scope.Matches(__0))job=active;
            if(running||job==null)return;
            var c=job.Draft.Choice(job.Scope.ModId);
            c.Validate();DraftRequest.AddRenders(__0,job.Draft);
            running=true;__state=job;
        }
    }
    public static void After(JsonObject __0,JsonObject __result,Job? __state)
    {
        if(__state==null)
        {
            try{CleanExport.Check(__0,__result);}catch(Exception ex){__result["ok"]=false;__result["error"]=ex.Message;StartupHook.Log(ex.ToString());}
            return;
        }
        try
        {
            if(__result["ok"]?.GetValue<bool>()!=true){Changed?.Invoke("Exportação não concluída; rascunho mantido.");return;}
            var c=__state.Draft.Choice(__state.Scope.ModId);
            if(c.Any)ExportMedia.Apply(__0,__result,c);
            CleanExport.Check(__0,__result);
            if(__result["report"] is JsonArray a)a.Add("SvR Forge: mídias e render do projeto processados; rascunho mantido.");
            __result["forge_media"]="ok";
            var path=__result["svrmod"]?.ToString()??"";
            Exported?.Invoke(__state.Scope.Key,path,__result["texture_zip"]?.ToString()??"");
            Changed?.Invoke("Exportação concluída · "+Path.GetFileName(path));
        }
        catch(Exception ex)
        {
            StartupHook.Log(ex.ToString());__result["ok"]=false;__result["error"]="Falha ao gravar mídia: "+ex.Message+". Rascunho preservado.";
            Changed?.Invoke("Falha ao exportar mídia; rascunho preservado.");
        }
        finally{lock(Gate)running=false;}
    }
    public static Exception? Finish(Exception? __exception,Job? __state)
    {
        if(__state!=null&&__exception!=null){lock(Gate)running=false;Changed?.Invoke("Exportação interrompida; rascunho mantido.");}
        return __exception;
    }
}