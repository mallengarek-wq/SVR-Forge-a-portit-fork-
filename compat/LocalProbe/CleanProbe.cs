using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json.Nodes;
using System.IO.Compression;
using System.Security.Cryptography;
public static class CleanProbe
{
    public static void Run(string[] a)
    {
        string folder=Path.GetFullPath(a[0]);
        AssemblyLoadContext.Default.Resolving+=(ctx,n)=>{string p=Path.Combine(folder,n.Name+".dll");return File.Exists(p)?ctx.LoadFromAssemblyPath(p):null;};
        var eng=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder,"PortIT.Engine.dll"));
        var mod=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder,"Forge.Media.dll"));
        var t=eng.GetType("PortIT.Engine.Worker",true)!;
        var worker=Activator.CreateInstance(t,[new Action<string>(Console.WriteLine),CancellationToken.None])!;
        var run=t.GetMethod("Run")!;
        var guard=mod.GetType("Forge.Media.CleanExport",true)!;
        guard.GetMethod("Install")!.Invoke(null,[eng]);
        var mh=mod.GetType("MediaHook",true)!;
        mh.GetMethod("Install")!.Invoke(null,[run]);
        JsonObject Call(JsonObject req)
        {
            var result=(JsonObject)run.Invoke(worker,[JsonNode.Parse(req.ToJsonString())!.AsObject()])!;
            Console.WriteLine(result.ToJsonString());
            if(result["ok"]?.GetValue<bool>()!=true)throw new Exception(result["error"]?.ToString());
            return result;
        }
        void Set(string id,string src,string input,string song,string movie)
        {
            var scope=Activator.CreateInstance(mod.GetType("Forge.Media.Scope",true)!,["test",id,src,input])!;
            var draft=Activator.CreateInstance(mod.GetType("Forge.Media.Draft",true)!,[song,movie,"","","","","","","","","",""])!;
            mh.GetMethod("Set")!.Invoke(null,[scope,draft]);
        }
        if(a[1]=="edit")
        {
            string input=Path.GetFullPath(a[2]),output=Path.GetFullPath(a[3]),game=Path.GetFullPath(a[4]),song=a[5],movie=a[6];
            Directory.CreateDirectory(output);
            Set("mods_ch93304","",input,song,movie);
            var req=new JsonObject{["command"]="save_existing_superstar",["input_svrmod"]=input,["out"]=output,["game"]=game,["mod_id"]="mods_ch93304",["base"]=139,["mod_name"]="Native check"};
            var res=Call(req);
            string archive=res["svrmod"]!.ToString();
            Console.WriteLine("Inspect: "+guard.GetMethod("Inspect")!.Invoke(null,[archive]));
            using var z=ZipFile.OpenRead(archive);using var original=ZipFile.OpenRead(input);
            using(var f=z.GetEntry("ch.pac")!.Open())using(var g=original.GetEntry("ch.pac")!.Open())
                if(!SHA256.HashData(f).SequenceEqual(SHA256.HashData(g)))throw new Exception("Model changed");
            var result=mod.GetType("Forge.Media.InstallSaved",true)!.GetMethod("Run")!.Invoke(null,[archive,game,null]);
            Console.WriteLine("Installed "+result);
        }
        else
        {
            string source=Path.GetFullPath(a[2]),output=Path.GetFullPath(a[3]),game=Path.GetFullPath(a[4]);
            string id="forge-clean-native";
            var req=new JsonObject{["command"]="port",["source"]="2k26",["id"]="pac:"+source,["path"]=Path.GetDirectoryName(source),["game"]=game,["out"]=output,["base"]=a.Length>7?int.Parse(a[7]):160,["height_cm"]=195.0,["weight_kg"]=112.0,["moving_hair"]=true,["hair_feel"]="natural",["budget"]=190,["hd_size"]=2048,["mod_id"]=id,["mod_name"]="Forge native test",["face"]=false,["female"]=false,["entrance_mode"]="none"};
            if(a.Length>6)Set(id,"pac:"+source,"",a[5],a[6]);
            var res=Call(req);
            Console.WriteLine("Native new conversion verified: "+guard.GetMethod("Inspect")!.Invoke(null,[res["svrmod"]!.ToString()]));
        }
    }
}