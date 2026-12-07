using System.Collections;
using System.Buffers.Binary;
using System.Reflection;
using HarmonyLib;
namespace Forge.Media;

// Recover the original vertex tint and hair coverage from legacy Yuke's PACs.
// Runs after native extraction (including cache hits), before preview or conversion.
public static class HairImport
{
    public sealed record Part(double[] UV,byte[] RGBA,int[] Tri);
    static readonly object Gate=new();
    static MethodInfo? ModelFile,Stem;
    static object? Field(object x,string n)=>x.GetType().GetField(n,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)?.GetValue(x);
    public static void Install(Assembly engine)
    {
        var t=engine.GetType("PortIT.Engine.Readers.YukesPack",true)!;
        ModelFile=t.GetMethod("ModelFile",BindingFlags.Static|BindingFlags.NonPublic)??throw new MissingMethodException("YukesPack.ModelFile");
        Stem=t.GetMethod("StemOf",BindingFlags.Public|BindingFlags.Static)??throw new MissingMethodException("YukesPack.StemOf");
        var extract=t.GetMethod("Extract",BindingFlags.Public|BindingFlags.Static,null,[typeof(string),typeof(string),typeof(Action<string>),typeof(string)],null)??throw new MissingMethodException("YukesPack.Extract");
        new Harmony("svrforge.v29.hair").Patch(extract,postfix:new HarmonyMethod(typeof(HairImport),nameof(AfterExtract)));
        StartupHook.Log("Legacy PAC hair tint recovery active");
    }
    public static void AfterExtract(string __result)
    {
        try{lock(Gate)RepairCache(__result);}catch(Exception ex){StartupHook.Log("Hair import skipped: "+ex);}
    }
    public static int RepairCache(string chr)
    {
        string model=Path.GetFullPath(Path.Combine(chr,"..","models.bin"));if(!File.Exists(model))return 0;
        var folders=new[]{"BaseModel","Attire"}.Select(x=>Path.Combine(chr,x,"Textures")).Where(Directory.Exists).ToArray();
        // The paired maps must be BC3; skip packages without matching maps.
        if(!folders.Any(d=>Directory.EnumerateFiles(d,"*_color.dds").Any(f=>File.Exists(f[..^10]+"_nrm.dds"))))return 0;
        // ModelFile is the native reader, retaining original ARGB vertex colors.
        var whole=ModelFile!.Invoke(null,[model])!;
        var parts=new Dictionary<string,List<Part>>(StringComparer.OrdinalIgnoreCase);
        var nonHair=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var p in (IEnumerable)Field(whole,"Meshes")!)
        {
            string stem=Stem!.Invoke(null,[p])?.ToString()??"";
            if(stem.Length==0||stem!=Path.GetFileName(stem))continue;
            string shader=Field(p,"Shader")?.ToString()??"";
            if(!shader.Equals("yCS_hair",StringComparison.OrdinalIgnoreCase)){nonHair.Add(stem);continue;}
            if(Field(p,"Uv") is not double[] uv||Field(p,"Rgba") is not byte[] rgba||Field(p,"Tris") is not int[] tri||rgba.Length/4!=uv.Length/2||rgba.Length==0)continue;
            if(!parts.TryGetValue(stem,out var list))parts[stem]=list=new();
            list.Add(new(uv,rgba,tri));
        }
        int count=0;
        foreach(var (stem,group) in parts)
        {
            if(nonHair.Contains(stem))continue;
            foreach(var dir in folders)
            {
                string color=Path.Combine(dir,stem+"_color.dds"),normal=Path.Combine(dir,stem+"_nrm.dds");
                if(!File.Exists(color)||!File.Exists(normal))continue;
                try
                {
                    var d=File.ReadAllBytes(color);var n=File.ReadAllBytes(normal);
                    var corrected=Recover(d,n,group);
                    if(corrected==null)continue;
                    string tmp=color+"."+Guid.NewGuid().ToString("N")+".tmp";
                    try{File.WriteAllBytes(tmp,corrected);File.Move(tmp,color,true);}finally{if(File.Exists(tmp))File.Delete(tmp);}
                    count++;StartupHook.Log("Hair tint/coverage recovered: "+Path.GetFileName(chr)+" / "+stem);
                }
                catch(Exception ex){StartupHook.Log("Hair texture skipped: "+stem+" "+ex.Message);}
            }
        }
        return count;
    }
    static int U(byte[] b,int p)=>checked((int)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(p,4)));
    static ushort H(byte[] b,int p)=>BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(p,2));
    static bool Info(byte[] b,out int w,out int h,out int m)
    {
        w=h=m=0;
        if(b.Length<144||!b.AsSpan(0,4).SequenceEqual("DDS "u8)||!b.AsSpan(84,4).SequenceEqual("DXT5"u8))return false;
        w=U(b,16);h=U(b,12);m=Math.Max(1,U(b,28));
        if(w<4||h<4||w>8192||h>8192||m>15)return false;
        long size=128;int x=w,y=h;
        for(int i=0;i<m;i++){size+=(long)((x+3)/4)*((y+3)/4)*16;x=Math.Max(1,x/2);y=Math.Max(1,y/2);}
        return size<=b.Length;
    }
    static int R(int c)=>((c>>11)&31)*255/31;
    static int G(int c)=>((c>>5)&63)*255/63;
    static int B(int c)=>(c&31)*255/31;
    static int Alpha(byte[] d,int off,int pix)
    {
        int a=d[off],b=d[off+1],shift=pix*3;
        ulong bits=0;for(int k=0;k<6;k++)bits|=(ulong)d[off+2+k]<<(8*k);
        int i=(int)((bits>>shift)&7);
        if(i==0)return a;if(i==1)return b;
        if(a>b)return ((8-i)*a+(i-1)*b)/7;
        return i==6?0:i==7?255:((6-i)*a+(i-1)*b)/5;
    }
    static int SampleAlpha(byte[] d,int w,int x,int y)=>Alpha(d,128+((y/4)*((w+3)/4)+x/4)*16,(y%4)*4+x%4);
    static int Lum(int c)=>(R(c)+G(c)+B(c))/3;
    static int Cross(int ax,int ay,int bx,int by,int cx,int cy)=>(bx-ax)*(cy-ay)-(by-ay)*(cx-ax);
    const int N=512;
    static (int[] Color,bool[] Mask,double Score) Raster(IReadOnlyList<Part> parts,int[] alpha,bool flip)
    {
        int[] colors=new int[N*N];bool[] mask=new bool[N*N];int sum=alpha.Sum();
        foreach(var part in parts)
        {
            int n=part.UV.Length/2;
            int[] px=new int[n],py=new int[n];bool[] valid=new bool[n];
            for(int i=0;i<n;i++)
            {
                double u=part.UV[2*i],v=part.UV[2*i+1];
                valid[i]=double.IsFinite(u)&&double.IsFinite(v)&&u>=-.01&&u<=1.01&&v>=-.01&&v<=1.01;
                if(valid[i]){px[i]=(int)Math.Round(Math.Clamp(u,0,1)*(N-1));py[i]=(int)Math.Round(Math.Clamp(flip?1-v:v,0,1)*(N-1));}
            }
            for(int t=0;t+2<part.Tri.Length;t+=3)
            {
                int a=part.Tri[t],b=part.Tri[t+1],c=part.Tri[t+2];
                if((uint)a>=n||(uint)b>=n||(uint)c>=n||!valid[a]||!valid[b]||!valid[c]||a==b||a==c||b==c)continue;
                int rgb=0;for(int k=0;k<3;k++)rgb|=((part.RGBA[4*a+k]+part.RGBA[4*b+k]+part.RGBA[4*c+k]+1)/3)<<(16-8*k);
                int minx=Math.Min(px[a],Math.Min(px[b],px[c])),maxx=Math.Max(px[a],Math.Max(px[b],px[c]));
                int miny=Math.Min(py[a],Math.Min(py[b],py[c])),maxy=Math.Max(py[a],Math.Max(py[b],py[c]));
                if(Cross(px[a],py[a],px[b],py[b],px[c],py[c])==0)continue;
                for(int y=miny;y<=maxy;y++)for(int x=minx;x<=maxx;x++)
                {
                    int ab=Cross(px[a],py[a],px[b],py[b],x,y),bc=Cross(px[b],py[b],px[c],py[c],x,y),ca=Cross(px[c],py[c],px[a],py[a],x,y);
                    if(!((ab>=0&&bc>=0&&ca>=0)||(ab<=0&&bc<=0&&ca<=0)))continue;
                    int i=y*N+x;mask[i]=true;colors[i]=rgb;
                }
                foreach(int q in new[]{a,b,c}){int i=py[q]*N+px[q];mask[i]=true;colors[i]=rgb;}
            }
        }
        long cover=0;for(int i=0;i<mask.Length;i++)if(mask[i])cover+=alpha[i];
        return(colors,mask,sum==0?0:(double)cover/sum);
    }
    static void Extend(int[] colors,bool[] mask)
    {
        // Multi-source nearest-region propagation, no black outside the UV islands.
        var queue=new int[mask.Length];int head=0,tail=0;
        for(int i=0;i<mask.Length;i++)if(mask[i])queue[tail++]=i;
        while(head<tail)
        {
            int i=queue[head++],x=i%N,y=i/N;
            for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++)
            {int xx=x+dx,yy=y+dy;if((uint)xx>=N||(uint)yy>=N)continue;int p=yy*N+xx;if(mask[p])continue;mask[p]=true;colors[p]=colors[i];queue[tail++]=p;}
        }
    }
    public static byte[]? Recover(byte[] d,byte[] normal,IReadOnlyList<Part> parts)
    {
        if(!Info(d,out int w,out int h,out int m)||!Info(normal,out int nw,out int nh,out int nm)||w!=nw||h!=nh||m!=nm||parts.Count==0)return null;
        long vCount=0,nonWhite=0;
        foreach(var p in parts)
        {
            if(p.RGBA.Length!=p.UV.Length*2||p.Tri.Length%3!=0)return null;
            for(int i=0;i<p.RGBA.Length;i+=4){vCount++;if(Math.Min(p.RGBA[i],Math.Min(p.RGBA[i+1],p.RGBA[i+2]))<175)nonWhite++;}
        }
        if(vCount<6||nonWhite<.25*vCount)return null; // true white/blond with neutral vertex colors is preserved
        int[] alpha=new int[N*N];long lum=0,opaque=0,clear=0,visible=0,green=0;
        for(int y=0;y<N;y++)for(int x=0;x<N;x++)
        {
            int xx=x*w/N,yy=y*h/N,o=128+((yy/4)*((w+3)/4)+xx/4)*16;
            lum+= (Lum(H(d,o+8))+Lum(H(d,o+10)))/2;
            green+=(G(H(normal,o+8))+G(H(normal,o+10)))/2;
            if(SampleAlpha(d,w,xx,yy)>=248)opaque++;
            int a=SampleAlpha(normal,w,xx,yy);alpha[y*N+x]=a;if(a<16)clear++;if(a>64)visible++;
        }
        int size=N*N;
        // Only recognized missing-tint/packed-coverage materials. Do not tint an
        // already colored or cutout texture, or treat a conventional normal alpha as hair coverage.
        if(lum<185L*size||opaque<.97*size||clear<.05*size||visible<.015*size||green>35L*size)return null;
        var front=Raster(parts,alpha,false);var back=Raster(parts,alpha,true);
        var best=front.Score>=back.Score?front:back;
        if(best.Score<.55)return null;
        Extend(best.Color,best.Mask);
        var output=(byte[])d.Clone();int pos=128;
        for(int mip=0;mip<m;mip++)
        {
            int bw=(w+3)/4,bh=(h+3)/4;
            for(int y=0;y<bh;y++)for(int x=0;x<bw;x++)
            {
                int off=pos+(y*bw+x)*16;
                // Sample/average the vertex tint at this BC3 block footprint.
                int x0=x*N/bw,x1=Math.Max(x0+1,(x+1)*N/bw),y0=y*N/bh,y1=Math.Max(y0+1,(y+1)*N/bh);
                int r=0,g=0,b=0,cnt=0;
                for(int yy=y0;yy<Math.Min(N,y1);yy++)for(int xx=x0;xx<Math.Min(N,x1);xx++){int c=best.Color[yy*N+xx];r+=(c>>16)&255;g+=(c>>8)&255;b+=c&255;cnt++;}
                if(cnt==0)throw new InvalidDataException("Empty tint footprint");
                for(int k=8;k<=10;k+=2)
                {
                    int c=H(d,off+k);
                    int rr=(int)Math.Round(((c>>11)&31)*(double)r/(255*cnt)),gg=(int)Math.Round(((c>>5)&63)*(double)g/(255*cnt)),bb=(int)Math.Round((c&31)*(double)b/(255*cnt));
                    BinaryPrimitives.WriteUInt16LittleEndian(output.AsSpan(off+k,2),(ushort)((rr<<11)|(gg<<5)|bb));
                }
                // BC3 alpha block exact copy, preserve selectors and every mip level.
                normal.AsSpan(off,8).CopyTo(output.AsSpan(off,8));
            }
            pos+=bw*bh*16;w=Math.Max(1,w/2);h=Math.Max(1,h/2);
        }
        return output;
    }
}