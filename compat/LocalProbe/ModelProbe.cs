using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json.Nodes;
public static class ModelProbe
{
    public static void Run(string folder,string specPath)
    {
        folder=Path.GetFullPath(folder);
        AssemblyLoadContext.Default.Resolving+=(c,n)=>{var p=Path.Combine(folder,n.Name+".dll");return File.Exists(p)?c.LoadFromAssemblyPath(p):null;};
        var engine=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder,"PortIT.Engine.dll"));
        var module=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder,"Forge.Media.dll"));
        var correction=module.GetType("Forge.Media.ModelCorrection",true)!;
        correction.GetMethod("Install")!.Invoke(null,[engine]);
        var builder=engine.GetType("PortIT.Engine.Build.SvrBuilder",true)!;
        var spec=JsonNode.Parse(File.ReadAllText(specPath))!.AsObject();
        var original=(JsonObject)spec.DeepClone();
        var b=Activator.CreateInstance(builder,[spec,Path.GetDirectoryName(Path.GetFullPath(specPath))!])!;
        var m=spec["attires"]![0]!["meshes"]!.AsArray();
        var before=original["attires"]![0]!["meshes"]!.AsArray();
        int changed=0;
        for(int i=0;i<m.Count-1;i++){
            if(!JsonNode.DeepEquals(m[i]!["positions"],before[i]!["positions"])||!JsonNode.DeepEquals(m[i]!["triangles"],before[i]!["triangles"]))throw new Exception("Body topology changed");
            for(int j=0;j<m[i]!["weights"]!.AsArray().Count;j++)
                if(!JsonNode.DeepEquals(m[i]!["weights"]![j],before[i]!["weights"]![j]))changed++;
        }
        Console.WriteLine("REAL changed body vertices "+changed);
        var cape=m[^1]!.AsObject();var old=before[^1]!.AsObject();
        int v=old["positions"]!.AsArray().Count,t=old["triangles"]!.AsArray().Count;
        if(cape["positions"]!.AsArray().Count!=v*2||cape["triangles"]!.AsArray().Count!=t*2)throw new Exception("Missing cape interior");
        Console.WriteLine("REAL cape "+v+" -> "+cape["positions"]!.AsArray().Count+" vertices; "+t+" -> "+cape["triangles"]!.AsArray().Count+" triangles");
        for(int i=0;i<v;i++){
            if(!JsonNode.DeepEquals(cape["positions"]![i],cape["positions"]![i+v])||!JsonNode.DeepEquals(cape["weights"]![i],cape["weights"]![i+v])||!JsonNode.DeepEquals(cape["uvs"]![i],cape["uvs"]![i+v]))throw new Exception("Cape attribute mismatch");
            for(int k=0;k<3;k++)if(Math.Abs(cape["normals"]![i]![k]!.GetValue<double>()+cape["normals"]![i+v]![k]!.GetValue<double>())>1e-6)throw new Exception("Cape normal not reversed");
        }
        if(changed==0)throw new Exception("Shoulder correction skipped");
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(specPath)!,"corrected.json"),spec.ToJsonString());
        var page=builder.GetField("PageLimit");if(page!=null)page.SetValue(b,1600);
        var build=builder.GetMethods(BindingFlags.Public|BindingFlags.Instance).Single(x=>x.Name=="Build");
        Console.WriteLine("Build signature "+build);
        var pars=build.GetParameters();var args=new object?[pars.Length];args[0]=Path.Combine(Path.GetDirectoryName(specPath)!,"test.pac");
        for(int i=1;i<pars.Length;i++){if(pars[i].HasDefaultValue)args[i]=pars[i].DefaultValue;else throw new Exception("Unexpected build argument "+pars[i]);}
        var result=build.Invoke(b,args);Console.WriteLine("REAL native builder result "+result);
    }
}