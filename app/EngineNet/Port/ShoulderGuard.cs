using System.Numerics;
using System.Globalization;

namespace PortIT.Engine.Port;

/// <summary>
/// Pose-aware, conservative correction of axillary skinning on the final body mesh.
/// Uses actual target joint positions, not source helper names. Tests representative
/// shoulder rotations, not actual game animations. Only adopts a candidate that
/// reduces measured local strain without increasing severe area collapse.
/// </summary>
public static class ShoulderGuard
{
    static readonly (double Down, double Forward)[] Poses =
        [(35,0), (65,0), (90,0), (65,25), (45,45), (-25,0)];
    static readonly double[] Strengths = [0.25, 0.5, 0.75, 1.0];
    static double Smooth(double x) { x = Math.Clamp(x, 0, 1); return x*x*(3-2*x); }
    static double Sq(double x) => x*x;
    static Vector3 Point(double[] a, int i = 0) => new((float)a[3*i], (float)a[3*i+1], (float)a[3*i+2]);
    static string F(double x) => x.ToString("F4", CultureInfo.InvariantCulture);
    static double Weight(List<(int B,double W)> a, int b) => a.Where(x => x.B == b).Sum(x => x.W);
    static bool Finite(Vector3 p) => float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z);
    static double Area(Vector3 a, Vector3 b, Vector3 c) => Vector3.Cross(b-a,c-a).Length();

    public static List<List<(int B,double W)>> Apply(double[] positions, int[] triangles,
        List<List<(int B,double W)>> weights, List<string> names,
        Dictionary<string,double[]> joints, Action<string> report)
    {
        if (Environment.GetEnvironmentVariable("SVRFORGE_SHOULDER_GUARD") == "0")
        { report("Shoulder guard: disabled by environment"); return weights; }
        int count = weights.Count;
        if (count == 0 || positions.Length != count*3 || triangles.Length % 3 != 0 ||
            triangles.Any(i => i < 0 || i >= count)) return weights;
        var points = Enumerable.Range(0,count).Select(i => Point(positions,i)).ToArray();
        if (points.Any(p => !Finite(p))) return weights;
        int chest = names.IndexOf("mune");
        if (chest < 0 || !joints.ContainsKey("mune")) return weights;
        var output = weights;
        foreach (string side in new[]{"l","r"})
        {
            string clavName = side+"_sakotsu", armName = side+"_ninoude", elbowName = side+"_kote";
            int clav = names.IndexOf(clavName), arm = names.IndexOf(armName), twist = names.IndexOf(armName+"_x");
            if (clav < 0 || arm < 0 || !joints.TryGetValue(clavName,out var c0) ||
                !joints.TryGetValue(armName,out var a0) || !joints.TryGetValue(elbowName,out var e0)) continue;
            Vector3 C = Point(c0), A = Point(a0), E = Point(e0);
            double length = Vector3.Distance(A,E);
            if (!Finite(C) || !Finite(A) || !Finite(E) || !double.IsFinite(length) || length < 0.01) continue;
            double sign = Math.Sign(A.X - Point(joints["mune"]).X);
            if (sign == 0) continue;
            bool ArmFamily(int id) => id == arm || id == twist;
            bool ArmDescendant(int id) => ArmFamily(id) || (id >= 0 && id < names.Count &&
                (names[id].StartsWith(side+"_kote",StringComparison.Ordinal) ||
                 names[id] == side+"_te" || names[id].StartsWith(side+"_yubi",StringComparison.Ordinal)));
            var gate = new double[count];
            var amount = new double[count];
            for(int i=0;i<count;i++)
            {
                var w = output[i];
                if(w.Count == 0 || w.Count > 4 || w.Any(x => !double.IsFinite(x.W) || x.W < 0) ||
                    Math.Abs(w.Sum(x => x.W)-1)>0.001) continue;
                double a = w.Where(x=>ArmFamily(x.B)).Sum(x=>x.W);
                double local = w.Where(x=>x.B==chest || x.B==clav || ArmFamily(x.B)).Sum(x=>x.W);
                if(a <= 0.025 || local <= 0.98) continue;
                // Medial to shoulder; smooth falloff in all directions. No edits to hands,
                // neck, head, legs, opposite shoulder or unrelated material groups.
                var p=points[i]-A;
                double x=p.X*sign/length, y=p.Y/length, z=p.Z/length;
                double g=Smooth((0.18-x)/0.45)*Smooth((x+0.85)/0.30)*
                    Smooth((y+0.20)/0.25)*Smooth((0.85-y)/0.30)*Smooth((1.0-Math.Abs(z))/0.35);
                if (g*a < 0.0001) continue;
                // Never drop an unrelated bone to make room in the four-weight budget.
                int extra=(w.Any(t=>t.B==chest)?0:1)+(w.Any(t=>t.B==clav)?0:1);
                if(w.Count+extra>4) continue;
                gate[i]=g; amount[i]=a;
            }
            var edges = new HashSet<(int,int)>();
            var faces = new List<(int A,int B,int C,double Area)>();
            void Edge(int a,int b) { if(a>b) (a,b)=(b,a); if(Vector3.Distance(points[a],points[b])>1e-4) edges.Add((a,b)); }
            for(int i=0;i<triangles.Length;i+=3)
            {
                int a=triangles[i], b=triangles[i+1], c=triangles[i+2];
                if(gate[a]==0 && gate[b]==0 && gate[c]==0) continue;
                double ar=Area(points[a],points[b],points[c]);
                if(ar<=1e-5) continue;
                faces.Add((a,b,c,ar)); Edge(a,b); Edge(b,c); Edge(c,a);
            }
            if(faces.Count<12 || edges.Count<12) { report($"Shoulder guard {side}: insufficient local geometry; unchanged"); continue; }
            var ee=edges.Select(e=>(A:e.Item1,B:e.Item2,L:(double)Vector3.Distance(points[e.Item1],points[e.Item2]))).ToArray();
            var used=faces.SelectMany(f=>new[]{f.A,f.B,f.C}).Distinct().ToArray();
            var posed=new Vector3[count];
            (double Loss,double Collapse)[] Score(List<List<(int B,double W)>> w)
            {
                var result=new (double Loss,double Collapse)[Poses.Length];
                for(int k=0;k<Poses.Length;k++)
                {
                    var (down,forward)=Poses[k];
                    float rad=(float)(Math.PI/180);
                    var armZ=Quaternion.CreateFromAxisAngle(Vector3.UnitZ,(float)(sign*down)*rad);
                    var armY=Quaternion.CreateFromAxisAngle(Vector3.UnitY,(float)(-sign*forward)*rad);
                    var clavZ=Quaternion.CreateFromAxisAngle(Vector3.UnitZ,(float)(sign*down*0.15)*rad);
                    var ac=Vector3.Transform(A-C,clavZ)+C;
                    foreach(int i in used)
                    {
                        var p=points[i];
                        var pc=Vector3.Transform(p-C,clavZ)+C;
                        var pa=Vector3.Transform(Vector3.Transform(Vector3.Transform(p-A,armZ),armY),clavZ)+ac;
                        double cw=Weight(w[i],clav), aw=w[i].Where(x=>ArmDescendant(x.B)).Sum(x=>x.W);
                        posed[i]=p+(pc-p)*(float)cw+(pa-p)*(float)aw;
                    }
                    double edgeLoss=0,areaLoss=0; int collapsed=0;
                    foreach(var e in ee)
                    {
                        double q=Vector3.Distance(posed[e.A],posed[e.B])/e.L;
                        edgeLoss+=Sq(Math.Max(0,0.70-q))+Sq(Math.Max(0,q-1.4));
                    }
                    foreach(var f in faces)
                    {
                        double q=Area(posed[f.A],posed[f.B],posed[f.C])/f.Area;
                        areaLoss+=Sq(Math.Max(0,0.55-q))+Sq(Math.Max(0,q-1.8));
                        if(q<0.35) collapsed++;
                    }
                    result[k]=(edgeLoss/ee.Length+areaLoss/faces.Count,(double)collapsed/faces.Count);
                }
                return result;
            }
            var baseline=Score(output);
            double original=baseline.Average(s=>s.Loss), collapse=baseline.Average(s=>s.Collapse);
            if(!double.IsFinite(original) || original<0.008 || collapse<0.01)
            { report($"Shoulder guard {side}: low pose strain ({F(original)}); unchanged"); continue; }
            var best=output; double bestLoss=original,bestCollapse=collapse,bestStrength=0; int bestCount=0;
            foreach(double strength in Strengths)
            {
                var candidate=new List<List<(int B,double W)>>(output);
                int changed=0;
                for(int i=0;i<count;i++)
                {
                    double move=amount[i]*gate[i]*strength;
                    if(move<0.0001) continue;
                    var row=output[i].ToDictionary(x=>x.B,x=>x.W);
                    foreach(int id in row.Keys.Where(ArmFamily).ToArray()) row[id]*=1-move/amount[i];
                    row[chest]=row.GetValueOrDefault(chest)+move*0.75;
                    row[clav]=row.GetValueOrDefault(clav)+move*0.25;
                    var next=row.Where(x=>x.Value>1e-8).OrderByDescending(x=>x.Value).ToList();
                    if(next.Count>4) continue;
                    double sum=next.Sum(x=>x.Value);
                    candidate[i]=next.Select(x=>(B:x.Key,W:x.Value/sum)).ToList(); changed++;
                }
                if(changed==0) continue;
                var score=Score(candidate);
                double loss=score.Average(s=>s.Loss), severe=score.Average(s=>s.Collapse);
                if(!double.IsFinite(loss) || !double.IsFinite(severe) || loss>original*0.80 ||
                    loss>=bestLoss || severe>collapse+0.002 ||
                    score.Where((s,i)=>s.Loss>baseline[i].Loss+Math.Max(0.002,baseline[i].Loss*0.05)).Any() ||
                    score.Where((s,i)=>s.Collapse>baseline[i].Collapse+0.02).Any()) continue;
                best=candidate; bestLoss=loss; bestCollapse=severe; bestStrength=strength; bestCount=changed;
            }
            if(bestCount>0)
            {
                output=best;
                report($"Shoulder guard {side}: {bestCount} vertices, strength {F(bestStrength)}, synthetic strain {F(original)} -> {F(bestLoss)}, severe collapse {F(collapse)} -> {F(bestCollapse)}");
            }
            else report($"Shoulder guard {side}: strain {F(original)} detected, no safe candidate; unchanged (check animated model)");
        }
        return output;
    }
}
