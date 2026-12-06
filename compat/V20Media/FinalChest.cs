using System.Buffers.Binary;
using System.Numerics;
using System.Text;
namespace Forge.Media;

// Final native JBOY correction. The two passes reproduce the parameters of the
// exact Laredo Kid PAC repair approved in-game (not the earlier model.json pass).
public static class FinalChest
{
    static int U(byte[] b,int p)=>checked((int)BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(p,4)));
    static int I(byte[] b,int p)=>BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(p,4));
    static float F(byte[] b,int p)=>BinaryPrimitives.ReadSingleBigEndian(b.AsSpan(p,4));
    static void F(byte[] b,int p,double v)=>BinaryPrimitives.WriteSingleBigEndian(b.AsSpan(p,4),(float)v);
    static string Name(byte[] b,int p)=>Encoding.ASCII.GetString(b,p,16).TrimEnd('\0');
    static double S(double x){x=Math.Clamp(x,0,1);return x*x*(3-2*x);}
    static Vector3 Pos(byte[] b,int p)=>new(F(b,p),F(b,p+4),F(b,p+8));
    sealed record Vertex(int Offset,int Slots,int[] Pal,Vector3 Position,double[] Original,double[] W);
    public static (byte[] Data,int Changed) Correct(byte[] raw)
    {
        if(raw.Length<48||!raw.AsSpan(0,4).SequenceEqual("JBOY"u8))return(raw,0);
        int nn=U(raw,32),np=U(raw,40)+8,mc=U(raw,24),mp=U(raw,28)+8;
        if(nn<1||nn>4096||mc<1||mc>2048||np+80L*nn>raw.Length||mp+180L*mc>raw.Length)throw new InvalidDataException("JBOY tables");
        var names=new string[nn];var world=new Matrix4x4[nn];var joints=new Vector3[nn];
        for(int i=0;i<nn;i++)
        {
            int p=np+i*80;names[i]=Name(raw,p);var t=Pos(raw,p+16);var r=Pos(raw,p+32);int parent=I(raw,p+48);
            if(parent>=i)throw new InvalidDataException("JBOY parent order");
            // scipy Rotation.from_euler('xyz') equivalent, row-vector convention.
            var m=Matrix4x4.CreateRotationX(r.X)*Matrix4x4.CreateRotationY(r.Y)*Matrix4x4.CreateRotationZ(r.Z)*Matrix4x4.CreateTranslation(t);
            world[i]=parent<0?m:m*world[parent];joints[i]=world[i].Translation;
        }
        int chest=Array.IndexOf(names,"mune");if(chest<0)return(raw,0);
        var vertices=new List<Vertex>();
        for(int i=0;i<mc;i++)
        {
            int o=mp+i*180,vc=U(raw,o),pc=U(raw,o+8),nw=Math.Max(1,U(raw,o+92));
            if(vc<1||vc>65535||pc<1||pc>20||nw>4||Name(raw,o+120)!="yBumpMapSS")continue;
            int[] pal=Enumerable.Range(0,pc).Select(k=>U(raw,o+12+k*4)-1).ToArray();
            if(pal.Any(n=>n<0||n>=nn)||!pal.Contains(chest))continue;
            // PortIT's body atlas occupies U=.25-.75,V=0-.5. Do not touch
            // head, gear, hair or cape. Require a real torso/arm palette.
            if(!pal.Any(n=>names[n] is "l_ninoude" or "r_ninoude" or "l_sakotsu" or "r_sakotsu"))continue;
            int uv=U(raw,o+112)+8,vp=U(raw,U(raw,o+104)+8)+8,wp=U(raw,o+108)+8;
            if(uv+8L*vc>raw.Length||vp+28L*vc>raw.Length||wp+8L*vc*nw>raw.Length)throw new InvalidDataException("JBOY mesh range");
            int body=0;for(int k=0;k<vc;k++){float u=F(raw,uv+k*8),v=F(raw,uv+k*8+4);if(u>=.25f&&u<=.75f&&v>=0&&v<=.50f)body++;}
            if(body!=vc)continue;
            for(int k=0;k<vc;k++)
            {
                var p=Pos(raw,vp+k*28);var w=new double[pc];int off=wp+k*nw*8;
                bool ok=float.IsFinite(p.X)&&float.IsFinite(p.Y)&&float.IsFinite(p.Z);
                for(int s=0;s<nw;s++)
                {
                    int q=off+8*s;double value=F(raw,q+4);int bone=raw[q];
                    if(!double.IsFinite(value)||value<0||(value>0&&bone>=pc)){ok=false;break;}
                    if(value>0)w[bone]+=value;
                }
                if(ok&&Math.Abs(w.Sum()-1)<.002)vertices.Add(new(off,nw,pal,p,(double[])w.Clone(),w));
            }
        }
        if(vertices.Count==0)return(raw,0);
        foreach(var side in new[]{"l","r"})
        {
            int arm=Array.IndexOf(names,side+"_ninoude"),clav=Array.IndexOf(names,side+"_sakotsu"),elbow=Array.IndexOf(names,side+"_kote");
            if(arm<0||clav<0||elbow<0)continue;
            var A=joints[arm];double L=Vector3.Distance(A,joints[elbow]),sg=Math.Sign(A.X-joints[chest].X);
            if(L<.01||!double.IsFinite(L)||sg==0)continue;
            // Trigger only when a substantial group of actual anterior chest
            // vertices has arm influence. The approved V2 already falls below this.
            int core=0;double influence=0;
            foreach(var v in vertices)
            {
                int ai=Array.IndexOf(v.Pal,arm),ci=Array.IndexOf(v.Pal,clav),ti=Array.IndexOf(v.Pal,chest);
                if(ai<0||ci<0||ti<0)continue;
                var d=v.Position-A;double x=d.X*sg/L,y=d.Y/L,z=d.Z/L,a=v.W[ai],c=v.W[ci];
                if(x<-.055&&x>-.55&&y>.15&&y<.60&&z<-.24&&a>.10&&v.W[ti]+a+c>.93){core++;influence+=a;}
            }
            if(core<6||influence/core<.15)continue;
            // Pass 1: parameters selected against the actual exported V25 PAC.
            double shift=side=="l"?-.05:0;
            foreach(var v in vertices)
            {
                int ai=Array.IndexOf(v.Pal,arm),ci=Array.IndexOf(v.Pal,clav),ti=Array.IndexOf(v.Pal,chest);
                if(ai<0||ci<0||ti<0)continue;
                var d=v.Position-A;double x=d.X*sg/L,y=d.Y/L,z=d.Z/L,a=v.W[ai],c=v.W[ci];
                if(v.W[ti]+a+c<=.93||v.W.Count(w=>w>0)+(v.W[ti]==0?1:0)>v.Slots)continue;
                double shell=S((y+.07)/.23)*S((.95-y)/.28)*S((Math.Abs(z)-.12)/.16)*S((x+.9)/.25);
                double cap=.035+.965*S((x-shift)/.36),da=Math.Max(0,a-cap)*shell,dc=Math.Max(0,c-.20)*shell;
                if(da+dc<=.0001)continue;
                v.W[ai]-=da;v.W[ci]-=dc;v.W[ti]+=da+dc;
            }
            // Pass 2: the exact refinement approved by the user, anterior only.
            // Quantize pass 1 to the PAC's float precision before refining.
            foreach(var v in vertices)
            {
                int ai=Array.IndexOf(v.Pal,arm),ci=Array.IndexOf(v.Pal,clav),ti=Array.IndexOf(v.Pal,chest);
                if(ti<0||v.W.Count(w=>w>0)+(v.W[ti]==0?1:0)>v.Slots)continue;
                var d=v.Position-A;double x=d.X*sg/L,y=d.Y/L,z=d.Z/L;
                double a=ai>=0?v.W[ai]:0,c=ci>=0?v.W[ci]:0;
                double shell=S((y+.08)/.22)*S((.93-y)/.20)*S((-z-.09)/.16)*S((x+.85)/.20)*S((.58-x)/.28);
                double cap=.005+.995*S(x/.30),ccap=S((x-.03)/.35);
                double da=Math.Max(0,a-cap)*shell,dc=Math.Max(0,c-ccap)*shell;
                if(ai>=0)v.W[ai]-=da;if(ci>=0)v.W[ci]-=dc;v.W[ti]+=da+dc;
            }
        }
        var output=(byte[])raw.Clone();int changed=0;
        foreach(var v in vertices)
        {
            if(!v.W.Where((w,i)=>Math.Abs(w-v.Original[i])>=.0001).Any())continue;
            var row=v.W.Select((w,i)=>(w,i)).Where(p=>p.w>1e-8).OrderByDescending(p=>p.w).ToArray();
            if(row.Length>v.Slots||Math.Abs(row.Sum(p=>p.w)-1)>.002)throw new InvalidDataException("Final chest weights");
            double total=row.Sum(p=>p.w);
            for(int k=0;k<v.Slots;k++){int p=v.Offset+k*8;output[p]=(byte)(k<row.Length?row[k].i:255);output[p+1]=output[p+2]=output[p+3]=0;F(output,p+4,k<row.Length?row[k].w/total:0);}
            changed++;
        }
        return changed>0?(output,changed):(raw,0);
    }
}