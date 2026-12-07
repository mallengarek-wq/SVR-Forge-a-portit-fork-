using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using HarmonyLib;

namespace Forge.Media;
public static class ModelCorrection
{
    static bool Installed;
    static readonly ConditionalWeakTable<JsonObject,object> Processed=new();
    static readonly Regex Fabric=new(@"(?:^|[_ .-])(?:cape|cloak|coat|jacket|robe|poncho|skirt|kilt|dress|scarf|towel|hood|vest|shirt|sleeve|mantle|trench|cloth|fabric|capa|casaco|saia|manto)(?:$|[_ .-]|[0-9])",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.Compiled);
    static readonly Regex Body=new(@"^M_Body(?:_\d+)?$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.Compiled);
    static string Name(JsonObject m)=>m["name"]?.ToString()??"";
    static double D(JsonNode? n)=>n?.GetValue<double>()??throw new InvalidDataException("Missing number");
    public static void Install(Assembly engine)
    {
        if(Installed||Environment.GetEnvironmentVariable("FORGE_MODEL_CORRECTION_DISABLED")=="1")return;
        var t=engine.GetType("PortIT.Engine.Build.SvrBuilder",true)!;
        var ctor=t.GetConstructor([typeof(JsonObject),typeof(string)])??throw new MissingMethodException("SvrBuilder constructor");
        var h=new Harmony("svrforge.v24.model");
        h.Patch(ctor,prefix:new HarmonyMethod(typeof(ModelCorrection),nameof(BeforeBuilder)));
        Installed=true;
        StartupHook.Log("Model correction active at final SvrBuilder input.");
    }
    public static void BeforeBuilder(JsonObject __0)
    {
        // Every conversion/preview/rebuild reaching the final native builder is covered.
        // No archive rewrite, no altered topology, no change to the existing media or editor.
        try{lock(Processed){if(Processed.TryGetValue(__0,out _))return;Apply(__0,s=>StartupHook.Log(s));Processed.Add(__0,new object());}}
        catch(Exception ex){StartupHook.Log("Model correction skipped: "+ex);}
    }
    public static void Apply(JsonObject spec,Action<string> report)
    {
        if(spec["attires"] is not JsonArray attires)return;
        var joints=new Dictionary<string,double[]>(StringComparer.Ordinal);
        if(spec["joints"] is JsonObject j)
            foreach(var p in j)
                if(p.Value is JsonArray a&&a.Count==3)joints[p.Key]=a.Select(D).ToArray();
        foreach(var attire in attires.OfType<JsonObject>())
        {
            if(attire["meshes"] is not JsonArray meshes)continue;
            try{GarmentClearance.Apply(meshes,report);}catch(Exception ex){report("Garment clearance skipped: "+ex.Message);}
            // Preserve alpha and front geometry. For a demonstrably single-layer open cloth,
            // add a real reversed surface; the native builder retains its own memory checks.
            foreach(var m in meshes.OfType<JsonObject>())
            {
                if(!Fabric.IsMatch(Name(m))||m["kind"]?.ToString() is "hair" or "lash" or "eye")continue;
                if(m["material"] is not JsonObject mat){mat=new JsonObject();m["material"]=mat;}
                int added=ClothBackfaces.Add(m);
                if(added>0)
                {
                    // Real front/back surfaces need normal culling to avoid two coincident draws.
                    mat["double_sided"]=false;
                    report("Fabric real inner faces: "+Name(m)+" +"+added+" triangles");
                }
                else if(added<0 && mat["double_sided"]?.GetValue<bool>()!=true)
                {
                    mat["double_sided"]=true;
                    report("Fabric native two-sided fallback: "+Name(m));
                }
            }
            // Chest weights are corrected on the actual exported JBOY by FinalPac.
        }
    }
    sealed record Part(JsonObject Mesh,int Start,int Count);
    static void CorrectBody(JsonArray meshes,Dictionary<string,double[]> joints,Action<string> report)
    {
        if(!joints.ContainsKey("mune"))return;
        var parts=new List<Part>();var points=new List<double>();var tris=new List<int>();
        var names=new List<string>();var index=new Dictionary<string,int>(StringComparer.Ordinal);
        var weights=new List<List<(int B,double W)>>();
        int Id(string s){if(!index.TryGetValue(s,out var id)){id=names.Count;names.Add(s);index[s]=id;}return id;}
        foreach(var name in joints.Keys)Id(name);
        foreach(var mesh in meshes.OfType<JsonObject>().Where(m=>Body.IsMatch(Name(m))))
        {
            var pos=mesh["positions"]!.AsArray();var w=mesh["weights"]!.AsArray();var bones=mesh["bones"]!.AsArray().Select(n=>Id(n!.GetValue<string>())).ToArray();
            int start=weights.Count;
            if(pos.Count!=w.Count||pos.Count==0)throw new InvalidDataException("Body vertex/weight count mismatch");
            foreach(var p in pos){var a=p!.AsArray();if(a.Count!=3)throw new InvalidDataException("Invalid vertex");points.AddRange(a.Select(D));}
            foreach(var row in w)
            {
                var list=new List<(int B,double W)>();
                foreach(var pair in row!.AsArray())
                {
                    var a=pair!.AsArray();int b=a[0]!.GetValue<int>();double v=D(a[1]);
                    if(b<0||b>=bones.Length||!double.IsFinite(v)||v<0)throw new InvalidDataException("Invalid weight");
                    if(v>0)list.Add((bones[b],v));
                }
                if(list.Count==0||list.Count>4||list.Select(x=>x.B).Distinct().Count()!=list.Count)throw new InvalidDataException("Invalid body influence count");
                double total=list.Sum(x=>x.W);if(Math.Abs(total-1)>0.002)throw new InvalidDataException("Body weights not normalized");
                weights.Add(list.Select(x=>(x.B,x.W/total)).ToList());
            }
            foreach(var triangle in mesh["triangles"]!.AsArray())
            {
                var a=triangle!.AsArray();if(a.Count!=3)throw new InvalidDataException("Invalid triangle");
                foreach(var v in a){int k=v!.GetValue<int>();if(k<0||k>=pos.Count)throw new InvalidDataException("Invalid vertex index");tris.Add(start+k);}
            }
            parts.Add(new(mesh,start,pos.Count));
        }
        if(parts.Count==0)return;
        var corrected=PecAnchor.Apply(points.ToArray(),tris.ToArray(),weights,names,joints,report);
        // The source is split into material/bone groups. Identical coincident seam
        // vertices must retain identical corrected weights; reject an inconsistent correction.
        var seam=new Dictionary<(long,long,long),int>();
        bool Equal(List<(int B,double W)> a,List<(int B,double W)> b)=>a.Count==b.Count&&a.All(x=>b.Any(y=>x.B==y.B&&Math.Abs(x.W-y.W)<0.0001));
        for(int i=0;i<weights.Count;i++)
        {
            var p=( (long)Math.Round(points[3*i]*100000), (long)Math.Round(points[3*i+1]*100000), (long)Math.Round(points[3*i+2]*100000));
            if(seam.TryGetValue(p,out int q)&&Equal(weights[i],weights[q])&&!Equal(corrected[i],corrected[q]))
            {report("Shoulder guard: seam consistency rejected candidate");return;}
            seam.TryAdd(p,i);
        }
        var changes=new List<(JsonObject Mesh,JsonArray Bones,JsonArray Weights)>();int count=0;
        foreach(var part in parts)
        {
            if(!Enumerable.Range(part.Start,part.Count).Any(i=>!ReferenceEquals(weights[i],corrected[i])))continue;
            var oldBones=part.Mesh["bones"]!.AsArray().Select(n=>n!.GetValue<string>()).ToList();
            var newBones=new List<string>(oldBones);
            var output=(JsonArray)part.Mesh["weights"]!.DeepClone();
            for(int i=0;i<part.Count;i++)
            {
                int k=part.Start+i;if(ReferenceEquals(weights[k],corrected[k]))continue;
                var row=new JsonArray();
                foreach(var (b,v) in corrected[k])
                {
                    string name=names[b];int idx=newBones.IndexOf(name);
                    if(idx<0){idx=newBones.Count;newBones.Add(name);}
                    row.Add(new JsonArray((double)idx,v));
                }
                output[i]=row;count++;
            }
            changes.Add((part.Mesh,new JsonArray(newBones.Select(n=>(JsonNode?)JsonValue.Create(n)).ToArray()),output));
        }
        foreach(var c in changes){c.Mesh["bones"]=c.Bones;c.Mesh["weights"]=c.Weights;}
        if(count>0)report($"Shoulder guard: {count} final body vertices corrected across {changes.Count} mesh groups.");
    }
}