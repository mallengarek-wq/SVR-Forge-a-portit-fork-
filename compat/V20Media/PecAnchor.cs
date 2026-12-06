using System.Numerics;
using System.Globalization;
namespace Forge.Media;

/// <summary>Protect the medial chest shell from following the humerus when the arm is lowered.
/// Evaluate displacement of actual chest vertices, not just edge distortion.</summary>
public static class PecAnchor
{
    static double S(double x){x=Math.Clamp(x,0,1);return x*x*(3-2*x);}
    static double Sq(double x)=>x*x;
    static Vector3 P(double[] a,int i=0)=>new((float)a[3*i],(float)a[3*i+1],(float)a[3*i+2]);
    static string F(double x)=>x.ToString("F5",CultureInfo.InvariantCulture);
    static double W(List<(int B,double W)> a,int b)=>a.Where(x=>x.B==b).Sum(x=>x.W);
    static double Area(Vector3 a,Vector3 b,Vector3 c)=>Vector3.Cross(b-a,c-a).Length();
    static readonly (double Down,double Front)[] Poses=[(35,0),(65,0),(80,0),(90,0),(65,25),(45,45),(-25,0)];
    public static List<List<(int B,double W)>> Apply(double[] positions,int[] triangles,List<List<(int B,double W)>> weights,List<string> names,Dictionary<string,double[]> joints,Action<string> report)
    {
        if(Environment.GetEnvironmentVariable("SVRFORGE_SHOULDER_GUARD")=="0")return weights;
        var points=Enumerable.Range(0,weights.Count).Select(i=>P(positions,i)).ToArray();
        if(!joints.TryGetValue("mune",out var chestPos))return weights;
        int chest=names.IndexOf("mune");if(chest<0)return weights;
        var output=weights;
        foreach(var side in new[]{"l","r"})
        {
            int arm=names.IndexOf(side+"_ninoude"),twist=names.IndexOf(side+"_ninoude_x"),clav=names.IndexOf(side+"_sakotsu");
            if(arm<0||clav<0||!joints.TryGetValue(side+"_ninoude",out var a0)||!joints.TryGetValue(side+"_sakotsu",out var c0)||!joints.TryGetValue(side+"_kote",out var e0))continue;
            var A=P(a0);var C=P(c0);double L=Vector3.Distance(A,P(e0)),sg=Math.Sign(A.X-P(chestPos).X);
            if(!double.IsFinite(L)||L<.01||sg==0)continue;
            bool Arm(int b)=>b==arm||b==twist;
            bool ArmTree(int b)=>Arm(b)||(b>=0&&b<names.Count&&(names[b].StartsWith(side+"_kote",StringComparison.Ordinal)||names[b]==side+"_te"||names[b].StartsWith(side+"_yubi",StringComparison.Ordinal)));
            int count=points.Length;var da=new double[count];var dc=new double[count];var near=new bool[count];var core=new List<int>();
            for(int i=0;i<count;i++)
            {
                var v=points[i]-A;double x=v.X*sg/L,y=v.Y/L,z=v.Z/L;
                var row=output[i];double a=row.Where(t=>Arm(t.B)).Sum(t=>t.W),c=W(row,clav),local=W(row,chest)+a+c;
                near[i]=x<.28&&x>-.65&&y>-.15&&y<.9&&Math.Abs(z)>.10;
                if(local>.93&&a>.10&&x<-.055&&x>-.55&&y>.15&&y<.60&&Math.Abs(z)>.24)core.Add(i);
                if(local<=.93||row.Count+(row.Any(t=>t.B==chest)?0:1)>4)continue;
                double shell=S((y+.07)/.23)*S((.95-y)/.28)*S((Math.Abs(z)-.12)/.16)*S((x+.9)/.25);
                double cap=.035+.965*S((x+.10)/.36);
                double dA=Math.Max(0,a-cap)*shell,dC=Math.Max(0,c-.20)*shell;
                if(dA+dC>.0001){da[i]=dA;dc[i]=dC;}
            }
            if(core.Count<6||core.Average(i=>output[i].Where(t=>Arm(t.B)).Sum(t=>t.W))<.15){report("Pec anchor "+side+": no excessive chest/arm influence");continue;}
            var faces=new List<(int A,int B,int C,double Area)>();var edges=new Dictionary<(int,int),double>();
            void Edge(int a,int b){if(a>b)(a,b)=(b,a);double len=Vector3.Distance(points[a],points[b]);if(len>1e-4)edges.TryAdd((a,b),len);}
            for(int k=0;k<triangles.Length;k+=3)
            {
                int a=triangles[k],b=triangles[k+1],c=triangles[k+2];
                if(!near[a]&&!near[b]&&!near[c])continue;
                Edge(a,b);Edge(b,c);Edge(c,a);double area=Area(points[a],points[b],points[c]);if(area>1e-5)faces.Add((a,b,c,area));
            }
            if(faces.Count<12||edges.Count<12)continue;
            var used=faces.SelectMany(f=>new[]{f.A,f.B,f.C}).Concat(edges.Keys.SelectMany(e=>new[]{e.Item1,e.Item2})).Concat(core).Distinct().ToArray();
            var posed=new Vector3[count];
            (double Movement,double Strain,double Collapse)[] Score(List<List<(int B,double W)>> ws)
            {
                var result=new (double Movement,double Strain,double Collapse)[Poses.Length];
                for(int k=0;k<Poses.Length;k++)
                {
                    var (down,front)=Poses[k];float rad=(float)(Math.PI/180);
                    var rz=Quaternion.CreateFromAxisAngle(Vector3.UnitZ,(float)(sg*down)*rad);
                    var ry=Quaternion.CreateFromAxisAngle(Vector3.UnitY,(float)(-sg*front)*rad);
                    var rc=Quaternion.CreateFromAxisAngle(Vector3.UnitZ,(float)(sg*down*.15)*rad);
                    var ac=Vector3.Transform(A-C,rc)+C;
                    foreach(int i in used)
                    {
                        var p=points[i];var pc=Vector3.Transform(p-C,rc)+C;
                        var pa=Vector3.Transform(Vector3.Transform(Vector3.Transform(p-A,rz),ry),rc)+ac;
                        posed[i]=p+(pc-p)*(float)W(ws[i],clav)+(pa-p)*(float)ws[i].Where(t=>ArmTree(t.B)).Sum(t=>t.W);
                    }
                    double move=core.Average(i=>(double)Vector3.Distance(posed[i],points[i]));
                    double el=0,al=0;int collapse=0;
                    foreach(var e in edges){double q=Vector3.Distance(posed[e.Key.Item1],posed[e.Key.Item2])/e.Value;el+=Sq(Math.Max(0,.70-q))+Sq(Math.Max(0,q-1.4));}
                    foreach(var f in faces){double q=Area(posed[f.A],posed[f.B],posed[f.C])/f.Area;al+=Sq(Math.Max(0,.55-q))+Sq(Math.Max(0,q-1.8));if(q<.35)collapse++;}
                    result[k]=(move,el/edges.Count+al/faces.Count,(double)collapse/faces.Count);
                }
                return result;
            }
            var baseline=Score(output);double movement=baseline.Take(4).Average(x=>x.Movement);
            if(!double.IsFinite(movement)||movement<.015*L)continue;
            var best=output;double bestMove=movement;int bestCount=0;
            foreach(double strength in new[]{1.0,.85,.70,.55})
            {
                var candidate=new List<List<(int B,double W)>>(output);int changed=0;
                for(int i=0;i<count;i++)
                {
                    if(da[i]+dc[i]<=.0001)continue;
                    var row=output[i].ToDictionary(t=>t.B,t=>t.W);
                    double a=row.Where(t=>Arm(t.Key)).Sum(t=>t.Value);
                    if(a>0)foreach(int b in row.Keys.Where(Arm).ToArray())row[b]*=1-da[i]*strength/a;
                    if(row.ContainsKey(clav))row[clav]-=dc[i]*strength;
                    row[chest]=row.GetValueOrDefault(chest)+(da[i]+dc[i])*strength;
                    var next=row.Where(t=>t.Value>1e-8).OrderByDescending(t=>t.Value).ToList();double total=next.Sum(t=>t.Value);
                    if(next.Count>4||total<=0)continue;
                    candidate[i]=next.Select(t=>(B:t.Key,W:t.Value/total)).ToList();changed++;
                }
                var score=Score(candidate);double m=score.Take(4).Average(x=>x.Movement);
                if(!double.IsFinite(m)||m>=bestMove||m>movement*.60||score.Average(x=>x.Strain)>baseline.Average(x=>x.Strain)+.001||
                    score.Where((x,k)=>x.Strain>baseline[k].Strain+Math.Max(.002,baseline[k].Strain*.05)||x.Collapse>baseline[k].Collapse+.01).Any())continue;
                best=candidate;bestMove=m;bestCount=changed;
            }
            if(bestCount>0){output=best;report("Pec anchor "+side+": "+bestCount+" vertices; lowered-arm chest displacement "+F(movement)+" -> "+F(bestMove));}
            else report("Pec anchor "+side+": no safe candidate");
        }
        if(ReferenceEquals(output,weights))return ShoulderGuard.Apply(positions,triangles,weights,names,joints,report);
        return output;
    }
}