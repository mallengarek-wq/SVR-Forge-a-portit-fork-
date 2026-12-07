using System.Numerics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
namespace Forge.Media;

// Local clearance of tight torso garments on the final, already posed and
// simplified mesh. No change to skin, weights, materials, UV or topology.
public static class GarmentClearance
{
    static readonly Regex Body=new(@"^M_Body(?:_\d+)?$",RegexOptions.IgnoreCase);
    static readonly Regex Top=new(@"^(?:M_)?(?:tops?x?|shirt|tshirt|tanktop|singlet|jersey|vest|regata)(?:_\d+)?$",RegexOptions.IgnoreCase);
    static string Name(JsonObject m)=>m["name"]?.ToString()??"";
    static Vector3 V(JsonNode? a)=>new((float)a![0]!.GetValue<double>(),(float)a[1]!.GetValue<double>(),(float)a[2]!.GetValue<double>());
    static Vector3 Unit(Vector3 v)=>v.LengthSquared()>1e-12f?Vector3.Normalize(v):Vector3.Zero;
    static Vector3[] Read(JsonObject m,string k)=>m[k]!.AsArray().Select(V).ToArray();
    static int[][] Tri(JsonObject m,int count)=>m["triangles"]!.AsArray().Select(t=>t!.AsArray().Select(n=>n!.GetValue<int>()).ToArray()).Where(t=>t.Length==3&&t.All(i=>i>=0&&i<count)).ToArray();
    sealed record Face(Vector3 A,Vector3 E1,Vector3 E2,Vector3 Normal);
    public static int Apply(JsonArray meshes,Action<string> log)
    {
        var body=meshes.OfType<JsonObject>().Where(m=>Body.IsMatch(Name(m))).ToList();
        var tops=meshes.OfType<JsonObject>().Where(m=>Top.IsMatch(Name(m))&&m["kind"]?.ToString() is not ("hair" or "lash" or "eye")&&m["material"]?["cutout"]?.GetValue<bool>()!=true).ToList();
        if(body.Count==0||tops.Count==0)return 0;
        var all=body.SelectMany(m=>Read(m,"positions")).ToArray();
        float height=all.Max(v=>v.Y)-all.Min(v=>v.Y);
        if(!float.IsFinite(height)||height<1)return 0;
        // ~0.4 cm clearance, bounded by ~2.8 cm on a 180 cm body.
        float margin=height*.0025f,limit=height*.016f,cell=limit*2;
        var faces=new List<Face>();var grid=new Dictionary<(int,int,int),List<int>>();
        (int,int,int) Key(Vector3 v)=>((int)MathF.Floor(v.X/cell),(int)MathF.Floor(v.Y/cell),(int)MathF.Floor(v.Z/cell));
        foreach(var m in body)
        {
            var p=Read(m,"positions");
            foreach(var t in Tri(m,p.Length))
            {
                var a=p[t[0]];var b=p[t[1]];var c=p[t[2]];
                var n=Unit(Vector3.Cross(b-a,c-a));if(n==Vector3.Zero)continue;
                var lo=Key(Vector3.Min(a,Vector3.Min(b,c))-new Vector3(limit));var hi=Key(Vector3.Max(a,Vector3.Max(b,c))+new Vector3(limit));
                if((long)(hi.Item1-lo.Item1+1)*(hi.Item2-lo.Item2+1)*(hi.Item3-lo.Item3+1)>1000)continue;
                int id=faces.Count;faces.Add(new(a,b-a,c-a,n));
                for(int x=lo.Item1;x<=hi.Item1;x++)for(int y=lo.Item2;y<=hi.Item2;y++)for(int z=lo.Item3;z<=hi.Item3;z++)
                {
                    if(!grid.TryGetValue((x,y,z),out var list))grid[(x,y,z)]=list=new();
                    list.Add(id);
                }
            }
        }
        float Hit(Vector3 p,Vector3 dir)
        {
            if(dir==Vector3.Zero||!grid.TryGetValue(Key(p),out var cand))return float.NegativeInfinity;
            float best=float.NegativeInfinity;
            foreach(int i in cand)
            {
                var f=faces[i];if(MathF.Abs(Vector3.Dot(f.Normal,dir))<.45f)continue;
                var h=Vector3.Cross(dir,f.E2);float det=Vector3.Dot(f.E1,h);if(MathF.Abs(det)<1e-10f)continue;
                var s=p-f.A;float u=Vector3.Dot(s,h)/det;if(u<-.0001f||u>1.0001f)continue;
                var q=Vector3.Cross(s,f.E1);float v=Vector3.Dot(dir,q)/det;if(v<-.0001f||u+v>1.0001f)continue;
                float dist=Vector3.Dot(f.E2,q)/det;
                if(MathF.Abs(dist)>limit)continue;
                if(MathF.Abs(dist)<MathF.Abs(best))best=dist;
            }
            return best;
        }
        int changed=0;
        foreach(var m in tops)
        {
            var p=Read(m,"positions");var ns=Read(m,"normals");if(p.Length<6||p.Length!=ns.Length)continue;
            var t=Tri(m,p.Length);if(t.Length==0)continue;
            var center=(p.Aggregate(Vector3.Min)+p.Aggregate(Vector3.Max))*.5f;
            // Native normals can be reversed. Determine outward direction against
            // the garment's torso-centered radial direction, not triangle winding.
            var dir=new Vector3[p.Length];
            for(int i=0;i<p.Length;i++)
            {
                var radial=Unit(new Vector3(p[i].X-center.X,0,p[i].Z-center.Z));
                var n=Unit(ns[i]);float dot=Vector3.Dot(n,radial);
                if(MathF.Abs(dot)>.25f)dir[i]=dot<0?-n:n;
            }
            // Weld coincident vertices, including UV seams, for one consistent move.
            var groups=new Dictionary<(long,long,long),List<int>>();
            float weld=height*1e-5f;
            for(int i=0;i<p.Length;i++)
            {
                var k=((long)Math.Round(p[i].X/weld),(long)Math.Round(p[i].Y/weld),(long)Math.Round(p[i].Z/weld));
                if(!groups.TryGetValue(k,out var g))groups[k]=g=new();g.Add(i);
            }
            foreach(var g in groups.Values)
            {
                var n=Unit(g.Aggregate(Vector3.Zero,(s,i)=>s+dir[i]));
                foreach(int i in g)dir[i]=n;
            }
            var original=(Vector3[])p.Clone();var offsets=new float[p.Length];
            var samples=new[]{(1f,0f,0f),(0f,1f,0f),(0f,0f,1f),(.5f,.5f,0f),(.5f,0f,.5f),(0f,.5f,.5f),(1f/3,1f/3,1f/3)};
            (int Count,float Max) Check()
            {
                int n=0;float max=0;
                foreach(var f in t)foreach(var (a,b,c) in samples)
                {
                    var d=Unit(dir[f[0]]*a+dir[f[1]]*b+dir[f[2]]*c);
                    float hit=Hit(p[f[0]]*a+p[f[1]]*b+p[f[2]]*c,d);
                    if(hit>margin*.1f){n++;max=MathF.Max(max,hit);}
                }
                return(n,max);
            }
            var before=Check();if(before.Count==0)continue;
            for(int pass=0;pass<4;pass++)
            {
                var add=new float[p.Length];
                foreach(var f in t)foreach(var (a,b,c) in samples)
                {
                    var d=Unit(dir[f[0]]*a+dir[f[1]]*b+dir[f[2]]*c);if(d==Vector3.Zero)continue;
                    float hit=Hit(p[f[0]]*a+p[f[1]]*b+p[f[2]]*c,d);if(hit<=margin*.1f)continue;
                    float delta=MathF.Min(limit,hit+margin);
                    float[] w=[a,b,c];
                    for(int i=0;i<3;i++)if(w[i]>.15f&&Vector3.Dot(dir[f[i]],d)>.4f)add[f[i]]=MathF.Max(add[f[i]],delta);
                }
                foreach(var g in groups.Values)
                {
                    float max=g.Max(i=>add[i]);
                    foreach(int i in g){offsets[i]=MathF.Min(limit,offsets[i]+max);p[i]=original[i]+dir[i]*offsets[i];}
                }
            }
            // Smooth movement across welded UV seams and adjacent triangles.
            // Use group-level vectors rather than changing individual corners.
            var weldGroups=groups.Values.ToArray();var index=new int[p.Length];
            for(int i=0;i<weldGroups.Length;i++)foreach(int j in weldGroups[i])index[j]=i;
            var neighbors=Enumerable.Range(0,weldGroups.Length).Select(_=>new HashSet<int>()).ToArray();
            foreach(var f in t)for(int k=0;k<3;k++){int a=index[f[k]],b=index[f[(k+1)%3]];if(a!=b){neighbors[a].Add(b);neighbors[b].Add(a);}}
            var raw=weldGroups.Select(g=>dir[g[0]]*offsets[g[0]]).ToArray();
            var delta=(Vector3[])raw.Clone();
            for(int pass=0;pass<6;pass++)
            {
                var next=(Vector3[])delta.Clone();
                for(int i=0;i<delta.Length;i++)
                {
                    if(neighbors[i].Count==0)continue;
                    Vector3 mean=neighbors[i].Aggregate(Vector3.Zero,(sum,j)=>sum+delta[j])/neighbors[i].Count;
                    next[i]=raw[i]*.35f+mean*.65f;
                }
                delta=next;
            }
            void Place(){for(int i=0;i<p.Length;i++)p[i]=original[i]+delta[index[i]];}
            bool Bad(int[] f)
            {
                var n0=Vector3.Cross(original[f[1]]-original[f[0]],original[f[2]]-original[f[0]]);
                var n1=Vector3.Cross(p[f[1]]-p[f[0]],p[f[2]]-p[f[0]]);
                // Degenerate source triangles carry no rendered area.
                return n0.LengthSquared()>MathF.Pow(height*.00015f,4)&&(n1.LengthSquared()<n0.LengthSquared()*.09f||Vector3.Dot(n0,n1)<=0);
            }
            Place();
            for(int pass=0;pass<24;pass++)
            {
                var bad=t.Where(Bad).ToArray();if(bad.Length==0)break;
                var clamp=bad.SelectMany(f=>f.Select(i=>index[i])).Distinct().ToArray();
                foreach(int i in clamp)delta[i]*=.5f;
                Place();
            }
            if(t.Any(Bad)){log("Garment clearance rejected fold risk: "+Name(m));continue;}
            var after=Check();
            if(after.Count>=before.Count*.95||after.Max>before.Max+margin){log($"Garment clearance no safe improvement {Name(m)}: {before.Count} -> {after.Count}");continue;}
            for(int i=0;i<p.Length;i++)offsets[i]=delta[index[i]].Length();
            var rows=(JsonArray)m["positions"]!.DeepClone();int nChanged=0;
            for(int i=0;i<p.Length;i++)if(offsets[i]>1e-6f)
            {rows[i]=new JsonArray((double)p[i].X,(double)p[i].Y,(double)p[i].Z);nChanged++;}
            m["positions"]=rows;changed+=nChanged;
            log($"Garment clearance {Name(m)}: {nChanged} vertices; penetrating samples {before.Count} -> {after.Count}.");
        }
        return changed;
    }
}