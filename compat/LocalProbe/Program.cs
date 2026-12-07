using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.LogicalTree;
using System.Reflection;
using System.Runtime.Loader;
using System.Collections;
using System.Text.Json.Nodes;
using System.IO.Compression;
using System.Security.Cryptography;
class Probe
{
    const BindingFlags F=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
    static object? Field(object o,string n)=>o.GetType().GetField(n,F)?.GetValue(o)??o.GetType().GetProperty(n,F)?.GetValue(o);
    static void Setup<T>() where T:Application,new()=>AppBuilder.Configure<T>().UseHeadless(new AvaloniaHeadlessPlatformOptions()).WithInterFont().SetupWithoutStarting();
    static void Main(string[] args)
    {
        if(args[0]=="--integrity")
        {
            IntegrityProbe.Run(args.Skip(1).ToArray());return;
        }
        if(args[0]=="--garment")
        {
            var a=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[1]));
            var type=a.GetType("Forge.Media.GarmentClearance",true)!;
            foreach(var path in args.Skip(2))
            {
                var meshes=JsonNode.Parse(File.ReadAllText(path))!.AsArray();
                var count=type.GetMethod("Apply")!.Invoke(null,[meshes,new Action<string>(Console.WriteLine)]);
                Console.WriteLine("REAL SOURCE GEOMETRY "+path+": changed="+count);
                File.WriteAllText(path+".fixed",meshes.ToJsonString());
            }
            return;
        }
        if(args[0]=="--hair")
        {
            string hairFolder=Path.GetFullPath(args[1]),cache=Path.GetFullPath(args[2]);
            AssemblyLoadContext.Default.Resolving+=(ctx,n)=>{string f=Path.Combine(hairFolder,n.Name+".dll");return File.Exists(f)?ctx.LoadFromAssemblyPath(f):null;};
            var engine=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(hairFolder,"PortIT.Engine.dll"));
            var hairModule=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(hairFolder,"Forge.Media.dll"));
            var hair=hairModule.GetType("Forge.Media.HairImport",true)!;
            var yukes=engine.GetType("PortIT.Engine.Readers.YukesPack",true)!;
            hair.GetMethod("Install")!.Invoke(null,[engine]);
            foreach(string file in args.Skip(3))
            {
                var chr=(string)yukes.GetMethod("Extract")!.Invoke(null,[file,null,new Action<string>(Console.WriteLine),cache])!;
                var hashes=Directory.EnumerateFiles(chr,"*_color.dds",SearchOption.AllDirectories).ToDictionary(f=>f,f=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))));
                Console.WriteLine("REAL IMPORT "+chr);
                foreach(var f in hashes.Keys.Where(f=>Path.GetFileName(f)=="hair_color.dds"||Path.GetFileName(f)=="combinations_color.dds"))
                {
                    var d=File.ReadAllBytes(f);var n=File.ReadAllBytes(f[..^10]+"_nrm.dds");
                    if(!Enumerable.Range(0,1000).All(i=>d.AsSpan(128+i*16,8).SequenceEqual(n.AsSpan(128+i*16,8))))throw new Exception("Hair alpha not restored "+f);
                    Console.WriteLine("PASS native import "+f);
                }
                yukes.GetMethod("Extract")!.Invoke(null,[file,null,new Action<string>(Console.WriteLine),cache]);
                foreach(var p in hashes)if(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p.Key)))!=p.Value)throw new Exception("Repeated import changed "+p.Key);
                Console.WriteLine("PASS cached import idempotent");
            }
            return;
        }
        if(args[0]=="--media-bik")
        {
            var asm=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[1]));
            var type=asm.GetType("Forge.Media.Choice",true)!;
            var choice=Activator.CreateInstance(type,["mods_ch93304","",args[4],"","","","","","",""])!;
            var req=new JsonObject{["command"]="save_existing_superstar",["mod_id"]="mods_ch93304",["input_svrmod"]=args[2]};
            var res=new JsonObject{["ok"]=true,["svrmod"]=args[3]};
            asm.GetType("Forge.Media.ExportMedia",true)!.GetMethod("Apply")!.Invoke(null,[req,res,choice]);
            Console.WriteLine("Imported SVRMOD Bink export completed");
            return;
        }
        if(args[0]=="--final-pac"){var asm=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[1]));var type=asm.GetType("Forge.Media.FinalPac",true)!;var count=type.GetMethod("Apply")!.Invoke(null,[args[2],args[3],args[4]]);Console.WriteLine("Final PAC vertices: "+count);return;}
        if(args[0]=="--model"){ModelProbe.Run(args[1],args[2]);return;}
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
        var hook=module.GetType("StartupHook",true)!;
        object? bar=null;
        if(args.Length==1)hook.GetMethod("Initialize")!.Invoke(null,null);
        else{
            var worker=Assembly.Load("PortIT.Engine").GetType("PortIT.Engine.Worker",true)!;
            module.GetType("MediaHook",true)!.GetMethod("Install")!.Invoke(null,[worker.GetMethod("Run")]);
            bar=Activator.CreateInstance(module.GetType("ProjectBar",true)!,[w,Path.Combine(args[2],"drafts")]);
            bar!.GetType().GetMethod("Install")!.Invoke(bar,null);
        }
        w.Show();Dispatcher.UIThread.RunJobs();
        var root=(Grid)w.Content!;
        if(root.RowDefinitions.Count!=4)throw new Exception("Media bar did not attach.");
        if(all.Any(x=>!ReferenceEquals(x.Value,Field(w,x.Key))))throw new Exception("Native control replaced.");
        var text=w.GetLogicalDescendants().OfType<TextBlock>().Select(x=>x.Text).ToList();
        foreach(string label in new[]{"MÍDIAS E RENDER","Música de entrada","Vídeo de entrada","Foto de render"})if(!text.Contains(label))throw new Exception("Missing visible label "+label);
        Console.WriteLine("PASS actual compiled V20.6 window, all "+all.Count+" original controls retained, all three media labels present.");
        foreach(var c in w.GetLogicalDescendants().OfType<TextBlock>().Where(x=>new[]{"MÍDIAS E RENDER","Música de entrada","Vídeo de entrada","Foto de render"}.Contains(x.Text)))Console.WriteLine(c.Text+" bounds="+c.Bounds+" visible="+c.IsEffectivelyVisible);
        if(args.Length>1)
        {
            string input=Path.GetFullPath(args[1]),output=Path.GetFullPath(args[2]),picture=Path.GetFullPath(args[3]);
            Directory.CreateDirectory(output);
            var method=w.GetType().GetMethod("LoadExistingSvrmodWithoutWork",F)!;
            var task=(Task)method.Invoke(w,[input,CancellationToken.None])!;
            var until=DateTime.UtcNow.AddSeconds(90);
            while(!task.IsCompleted&&DateTime.UtcNow<until){Dispatcher.UIThread.RunJobs();Thread.Sleep(10);}
            task.GetAwaiter().GetResult();Dispatcher.UIThread.RunJobs();
            bar!.GetType().GetMethod("Refresh")!.Invoke(bar,null);
            var scope=Field(bar,"scope")??throw new Exception("Imported UI scope missing");
            Console.WriteLine("PASS actual UI imported scope "+scope);
            var buttons=(IEnumerable)Field(bar,"controls")!;
            if(buttons.Cast<Button>().Take(7).Any(b=>!b.IsEnabled))throw new Exception("Media controls disabled on imported project.");
            using(var z=ZipFile.OpenRead(input)){
                z.GetEntry("entrance_theme.mp3")!.ExtractToFile(Path.Combine(output,"new-theme.mp3"),true);
                z.GetEntry("entrance_movie.mp4")!.ExtractToFile(Path.Combine(output,"new-movie.mp4"),true);
            }
            var draft=Activator.CreateInstance(module.GetType("Forge.Media.Draft",true)!,[Path.Combine(output,"new-theme.mp3"),Path.Combine(output,"new-movie.mp4"),"","","","","","","",picture,picture,picture])!;
            bar.GetType().GetMethod("Save")!.Invoke(bar,[draft]);
            Console.WriteLine("PASS actual UI media draft saved");
            var id=Field(scope,"ModId")?.ToString()??throw new Exception("Mod ID absent");
            var req=new JsonObject{["command"]="save_existing_superstar",["input_svrmod"]=input,["out"]=output,["mod_id"]=id,["mod_name"]="Laredo Kid Teste",["base"]=265};
            var wt=Assembly.Load("PortIT.Engine").GetType("PortIT.Engine.Worker",true)!;
            var worker=Activator.CreateInstance(wt,[new Action<string>(Console.WriteLine),CancellationToken.None])!;
            var result=(JsonObject)wt.GetMethod("Run")!.Invoke(worker,[req])!;
            Console.WriteLine(result.ToJsonString());
            if(result["ok"]?.GetValue<bool>()!=true||result["forge_media"]?.ToString()!="ok")throw new Exception("Actual engine export failed");
            string mod=result["svrmod"]!.ToString();
            using var original=ZipFile.OpenRead(input);using var exported=ZipFile.OpenRead(mod);
            string Read(ZipArchiveEntry e){using var reader=new StreamReader(e.Open());return reader.ReadToEnd();}
            string manifest=Read(exported.GetEntry("manifest.txt")!);
            string Key(string k)=>manifest.Split('\n').First(x=>x.TrimStart().StartsWith(k+"=",StringComparison.OrdinalIgnoreCase)).Split('=',2)[1].Trim();
            void Same(ZipArchiveEntry a,ZipArchiveEntry b){using var x=a.Open();using var y=b.Open();if(!SHA256.HashData(x).SequenceEqual(SHA256.HashData(y)))throw new Exception("Changed "+a.FullName);}
            Same(original.GetEntry("ch.pac")!,exported.GetEntry("ch.pac")!);
            Same(original.GetEntry("entrance_theme.mp3")!,exported.GetEntry(Key("song"))!);
            Same(original.GetEntry("entrance_movie.mp4")!,exported.GetEntry(Key("movie"))!);
            foreach(var name in new[]{"render.dds","render_full.dds","render_small.dds"}){
                using var x=exported.GetEntry(name)!.Open();using var br=new BinaryReader(x);if(br.ReadUInt32()!=0x20534444)throw new Exception("Invalid DDS "+name);
                br.ReadUInt32();br.ReadUInt32();var height=br.ReadUInt32();var width=br.ReadUInt32();Console.WriteLine("PASS "+name+" "+width+"x"+height);
            }
            Console.WriteLine("PASS actual engine exported song/movie/render and preserved ch.pac; output "+mod);
            string game=Path.Combine(output,"game");Directory.CreateDirectory(game);File.WriteAllText(Path.Combine(game,"svr2011.exe"),"test-only");
            string old=Path.Combine(game,"Mods","Superstars",id);Directory.CreateDirectory(old);
            File.WriteAllText(Path.Combine(old,".applied"),"song=previous-theme\n");
            var installer=module.GetType("Forge.Media.InstallSaved",true)!;
            var dest=(string)installer.GetMethod("Run")!.Invoke(null,[mod,game,null])!;
            if(File.ReadAllText(Path.Combine(dest,".applied"))!="song=previous-theme\n")throw new Exception("Applied history not preserved");
            foreach(string name in new[]{"ch.pac","render.dds","render_full.dds","render_small.dds",Key("song"),Key("movie")})
            {
                using var a=exported.GetEntry(name)!.Open();using var b=File.OpenRead(Path.Combine(dest,name));
                if(!SHA256.HashData(a).SequenceEqual(SHA256.HashData(b)))throw new Exception("Installed file mismatch "+name);
            }
            Console.WriteLine("PASS actual engine install copied exact media and DDS plus .applied history into isolated game tree; no real game files modified.");
        }
        w.Close();
    }
}