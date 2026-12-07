using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json.Nodes;
using System.IO.Compression;
using System.Security.Cryptography;
public static class PortReal
{
    public static void Run(string[] args)
    {
        string folder=Path.GetFullPath(args[0]),source=Path.GetFullPath(args[1]),game=Path.GetFullPath(args[2]),outdir=Path.GetFullPath(args[3]);
        AssemblyLoadContext.Default.Resolving+=(ctx,n)=>{string f=Path.Combine(folder,n.Name+".dll");return File.Exists(f)?ctx.LoadFromAssemblyPath(f):null;};
        var engine=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder,"PortIT.Engine.dll"));
        var module=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder,"Forge.Media.dll"));
        var workerType=engine.GetType("PortIT.Engine.Worker",true)!;
        var worker=Activator.CreateInstance(workerType,[new Action<string>(Console.WriteLine),CancellationToken.None])!;
        var run=workerType.GetMethod("Run")!;
        var r=new JsonObject{["command"]="port",["source"]="2k26",["id"]=source,["path"]=source,["attire"]=Path.Combine(source,"Attire"),["game"]=game,["out"]=outdir,["base"]=160,["height"]=1.12,["height_cm"]=195.0,["weight_kg"]=112.0,["moving_hair"]=true,["hair_feel"]="natural",["budget"]=190,["hd_size"]=2048,["mod_id"]="forge-test",["mod_name"]="Forge test",["face"]=false,["female"]=false};
        if(args.Length>4)
        {
            r["command"]="port_project";r["extra_attires"]=new JsonArray();r["attire1_name"]="Original";
            var scope=Activator.CreateInstance(module.GetType("Forge.Media.Scope",true)!,["test","forge-test",source,""])!;
            var draft=Activator.CreateInstance(module.GetType("Forge.Media.Draft",true)!,[args[4],args[5],"","","","","","","","","",""])!;
            module.GetType("MediaHook",true)!.GetMethod("Set")!.Invoke(null,[scope,draft]);
            module.GetType("MediaHook",true)!.GetMethod("Install")!.Invoke(null,[run]);
        }
        var result=(JsonObject)run.Invoke(worker,[JsonNode.Parse(r.ToJsonString())!.AsObject()])!;
        Console.WriteLine(result.ToJsonString());if(result["ok"]?.GetValue<bool>()!=true)Environment.ExitCode=1;
    }
}