using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.IO.Compression;
using System.Security.Cryptography;
public static class IntegrityProbe
{
    public static void Run(string[] args)
    {
        string folder=Path.GetFullPath(args[0]),input=Path.GetFullPath(args[1]),work=Path.GetFullPath(args[2]),bik=Path.GetFullPath(args[3]);
        AssemblyLoadContext.Default.Resolving+=(ctx,n)=>{string f=Path.Combine(folder,n.Name+".dll");return File.Exists(f)?ctx.LoadFromAssemblyPath(f):null;};
        Directory.CreateDirectory(work);
        var engine=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder,"PortIT.Engine.dll"));
        var mod=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder,"Forge.Media.dll"));
        var integrity=mod.GetType("Forge.Media.ExportIntegrity",true)!;
        integrity.GetMethod("Install")!.Invoke(null,[engine]);
        var wt=engine.GetType("PortIT.Engine.Worker",true)!;
        mod.GetType("MediaHook",true)!.GetMethod("Install")!.Invoke(null,[wt.GetMethod("Run")]);
        var worker=Activator.CreateInstance(wt,[new Action<string>(Console.WriteLine),CancellationToken.None])!;
        var run=wt.GetMethod("Run")!;
        var fields=new Dictionary<string,string>();
        string song=Path.Combine(work,"theme.mp3");
        using(var z=ZipFile.OpenRead(input))
        {
            using var reader=new StreamReader(z.GetEntry("manifest.txt")!.Open());
            while(reader.ReadLine() is string l){int i=l.IndexOf('=');if(i>0)fields[l[..i]]=l[(i+1)..];}
            z.GetEntry(fields["song"])!.ExtractToFile(song,true);
        }
        string id=fields["id"],game=Path.Combine(work,"game");
        var d=Activator.CreateInstance(mod.GetType("Forge.Media.Draft",true)!,[song,bik,"","","","","","","","","",""])!;
        var scope=Activator.CreateInstance(mod.GetType("Forge.Media.Scope",true)!,["actual:"+input,id,"",input])!;
        var job=Activator.CreateInstance(mod.GetType("MediaHook+Job",true)!,[scope,d])!;
        var req=new JsonObject{["command"]="save_existing_superstar",["input_svrmod"]=input,["out"]=work,["mod_id"]=id,["mod_name"]=fields["name"],["base"]=double.Parse(fields["base"]),["forge_draft"]=JsonSerializer.SerializeToNode(job)};
        var res=(JsonObject)run.Invoke(worker,[req])!;Console.WriteLine(res.ToJsonString());
        if(res["ok"]?.GetValue<bool>()!=true||res["forge_media"]?.ToString()!="ok"||res["forge_attires"]?.GetValue<int>()!=1)throw new Exception("Actual save/export did not pass");
        var archive=res["svrmod"]!.ToString();
        Directory.CreateDirectory(game);File.WriteAllText(Path.Combine(game,"svr2011.exe"),"test only");
        string installed=Path.Combine(game,"Mods","Superstars",id);
        Directory.CreateDirectory(installed);
        File.WriteAllText(Path.Combine(installed,"manifest.txt"),"type=superstar\nid="+id+"\n");
        File.WriteAllText(Path.Combine(installed,".applied"),"song=Old Theme\nmovie=800\n");
        string stage=Path.Combine(work,"stage");
        mod.GetType("Forge.Media.InstallSaved",true)!.GetMethod("ExtractVerified")!.Invoke(null,[archive,stage]);
        var result=(JsonObject)run.Invoke(worker,[new JsonObject{["command"]="install",["game"]=game,["mod_id"]=id,["mod_dir"]=stage}])!;
        Console.WriteLine(result.ToJsonString());
        if(result["ok"]?.GetValue<bool>()!=true||!File.ReadAllText(Path.Combine(installed,".applied")).Contains("movie=800"))throw new Exception("Native install lost history");
        using var z2=ZipFile.OpenRead(archive);using var z1=ZipFile.OpenRead(input);
        using var f1=z1.GetEntry("ch.pac")!.Open();using var f2=z2.GetEntry("ch.pac")!.Open();
        if(!SHA256.HashData(f1).SequenceEqual(SHA256.HashData(f2)))throw new Exception("Existing PAC modified");
        foreach(var f in Directory.EnumerateFiles(stage))
        {
            if(!SHA256.HashData(File.ReadAllBytes(f)).SequenceEqual(SHA256.HashData(File.ReadAllBytes(Path.Combine(installed,Path.GetFileName(f))))))throw new Exception("Installed bytes differ "+f);
        }
        Console.WriteLine("PASS real native imported save, Bink and audio export, one attire, preserved original model, native install with old media history");
    }
}