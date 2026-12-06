using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.LogicalTree;
using System.Reflection;
using System.Runtime.Loader;
using System.Collections;
class Probe
{
    const BindingFlags F=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
    static object? Field(object o,string n)=>o.GetType().GetField(n,F)?.GetValue(o)??o.GetType().GetProperty(n,F)?.GetValue(o);
    static void Setup<T>() where T:Application,new()=>AppBuilder.Configure<T>().UseHeadless(new AvaloniaHeadlessPlatformOptions()).WithInterFont().SetupWithoutStarting();
    static void Main(string[] args)
    {
        string folder=Path.GetFullPath(args[0]);
        AssemblyLoadContext.Default.Resolving+=(context,name)=>{
            string p=Path.Combine(folder,name.Name+".dll");
            return File.Exists(p)?context.LoadFromAssemblyPath(p):null;
        };
        var ui=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder,"PortIT.dll"));
        var app=ui.GetType("PortIT.App",true)!;
        typeof(Probe).GetMethod("Setup",BindingFlags.Static|BindingFlags.NonPublic)!.MakeGenericMethod(app).Invoke(null,null);
        var w=(Window)Activator.CreateInstance(ui.GetType("PortIT.MainWindow",true)!)!;
        w.Width=1366;w.Height=768;
        var all=w.GetType().GetFields(F).Where(f=>typeof(Control).IsAssignableFrom(f.FieldType)).ToDictionary(f=>f.Name,f=>(Control?)f.GetValue(w));
        Console.WriteLine("BASE ORIGINAL CONTROLS "+all.Count);
        var module=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder,"Forge.Media.dll"));
        var hook=module.GetType("StartupHook",true)!;hook.GetMethod("Initialize")!.Invoke(null,null);
        w.Show();Dispatcher.UIThread.RunJobs();
        var root=(Grid)w.Content!;
        if(root.RowDefinitions.Count!=4)throw new Exception("Media bar did not attach.");
        if(all.Any(x=>!ReferenceEquals(x.Value,Field(w,x.Key))))throw new Exception("Native control replaced.");
        var text=w.GetLogicalDescendants().OfType<TextBlock>().Select(x=>x.Text).ToList();
        foreach(string label in new[]{"MÍDIAS E RENDER","Música de entrada","Vídeo de entrada","Foto de render"})if(!text.Contains(label))throw new Exception("Missing visible label "+label);
        Console.WriteLine("PASS actual compiled V20.6 window, all "+all.Count+" original controls retained, all three media labels present.");
        foreach(var c in w.GetLogicalDescendants().OfType<TextBlock>().Where(x=>new[]{"MÍDIAS E RENDER","Música de entrada","Vídeo de entrada","Foto de render"}.Contains(x.Text)))Console.WriteLine(c.Text+" bounds="+c.Bounds+" visible="+c.IsEffectivelyVisible);
        w.Close();
    }
}