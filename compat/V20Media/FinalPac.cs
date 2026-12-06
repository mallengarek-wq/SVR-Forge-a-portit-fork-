using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using HarmonyLib;
using System.Reflection;
namespace Forge.Media;
public static class FinalPac
{
    static int LE(byte[] b,int p)=>checked((int)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(p,4)));
    static void LE(byte[] b,int p,int n)=>BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(p,4),checked((uint)n));
    static bool Is(byte[] b,string s,int p=0)=>b.Length>=p+s.Length&&b.AsSpan(p,s.Length).SequenceEqual(Encoding.ASCII.GetBytes(s));
    static int Align(int v,int n)=>checked((v+n-1)/n*n);
    static void Pad(MemoryStream m,int n){m.SetLength(Align((int)m.Length,n));m.Position=m.Length;}
    static (byte[] Raw,List<(int Start,int End,int Length)> Blocks) Decode(byte[] b)
    {
        if(!Is(b,"BPE "))return(b,new());
        int end=16+LE(b,8),p=16;var list=new List<(int,int,int)>();using var output=new MemoryStream();
        if(end>b.Length||LE(b,12)>256_000_000)throw new InvalidDataException("BPE size");
        while(p<end)
        {
            int start=p,c=0;int[] left=Enumerable.Range(0,256).ToArray(),right=new int[256];
            while(c<256)
            {
                int n=b[p++];if(n>127){c+=n-127;n=0;}if(c==256)break;
                for(int k=0;k<=n;k++){left[c]=b[p++];if(left[c]!=c)right[c]=b[p++];c++;}
            }
            int count=BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(p,2));p+=2;long old=output.Length;
            byte[][] cache=new byte[256][];byte[] Expand(int v,int depth)
            {
                if(depth>256)throw new InvalidDataException("BPE cycle");
                if(cache[v]!=null)return cache[v];
                if(left[v]==v)return cache[v]=[(byte)v];
                var a=Expand(left[v],depth+1);var z=Expand(right[v],depth+1);
                if(a.Length+z.Length>4000)throw new InvalidDataException("BPE expansion");
                return cache[v]=[..a,..z];
            }
            for(int k=0;k<count;k++)output.Write(Expand(b[p++],0));
            int len=(int)(output.Length-old);if(len>4000||p>end||output.Length>LE(b,12))throw new InvalidDataException("BPE block");
            list.Add((start,p,len));
        }
        if(p!=end||output.Length!=LE(b,12))throw new InvalidDataException("BPE decoded length");
        return(output.ToArray(),list);
    }
    static byte[] RepackBpe(byte[] b,byte[] raw,byte[] fixedRaw,List<(int Start,int End,int Length)> blocks)
    {
        if(blocks.Count==0)return fixedRaw;
        using var m=new MemoryStream();m.Write(b,0,16);int p=0;
        foreach(var block in blocks)
        {
            if(raw.AsSpan(p,block.Length).SequenceEqual(fixedRaw.AsSpan(p,block.Length)))m.Write(b,block.Start,block.End-block.Start);
            else{m.WriteByte(255);m.WriteByte(128);m.WriteByte(254);m.WriteByte((byte)block.Length);m.WriteByte((byte)(block.Length>>8));m.Write(fixedRaw,p,block.Length);}
            p+=block.Length;
        }
        var data=m.ToArray();LE(data,8,data.Length-16);LE(data,12,fixedRaw.Length);
        if(!Decode(data).Raw.AsSpan().SequenceEqual(fixedRaw))throw new InvalidDataException("BPE verification");
        return data;
    }
    static (byte[] Data,int Count) Pach(byte[] b)
    {
        if(!Is(b,"PACH"))return(b,0);
        int n=LE(b,4),start=8+12*n;if(n<1||n>4096||start>b.Length)throw new InvalidDataException("PACH table");
        var entries=new List<(int Id,byte[] Data)>();int count=0;
        for(int i=0;i<n;i++)
        {
            int p=8+i*12,id=LE(b,p),off=LE(b,p+4),len=LE(b,p+8);
            var a=b.AsSpan(start+off,len).ToArray();
            if(id==0){var (raw,blocks)=Decode(a);var (fixedRaw,changed)=FinalChest.Correct(raw);if(changed>0){a=RepackBpe(a,raw,fixedRaw,blocks);count+=changed;}}
            entries.Add((id,a));
        }
        if(count==0)return(b,0);
        var head=b.AsSpan(0,start).ToArray();using var body=new MemoryStream();
        for(int i=0;i<n;i++){var e=entries[i];LE(head,8+i*12+4,(int)body.Length);LE(head,8+i*12+8,e.Data.Length);body.Write(e.Data);Pad(body,4);}
        return([..head,..body.ToArray()],count);
    }
    public static (byte[] Data,int Count) Correct(byte[] b)
    {
        // EPK8 regular superstar container, including all ring and entrance models.
        // Refuse unknown layouts rather than changing other groups or bytes.
        if(b.Length<0x4000||!Is(b,"EPK8")||!Is(b,"EMD ",0x800))return(b,0);
        int n=(LE(b,4)-12)/16,bodyLen=LE(b,8);
        if(n<1||n>16||LE(b,4)!=12+16*n||0x4000L+bodyLen>b.Length||LE(b,0x804)!=0x10000+4*n)return(b,0);
        if(!b.AsSpan(0x80c+n*16,4).SequenceEqual(new byte[4]))return(b,0);
        var header=b.AsSpan(0,0x4000).ToArray();using var body=new MemoryStream();int changes=0;
        for(int i=0;i<n;i++)
        {
            int p=0x80c+i*16,off=LE(b,p+8)*2048,len=LE(b,p+12)*256;
            if(off<0||len<=0||off+(long)len>bodyLen)throw new InvalidDataException("EPK8 entry range");
            var old=b.AsSpan(0x4000+off,len).ToArray();var (data,c)=Pach(old);changes+=c;
            Pad(body,2048);LE(header,p+8,(int)body.Length/2048);LE(header,p+12,Align(data.Length,256)/256);body.Write(data);Pad(body,256);
        }
        if(changes==0)return(b,0);
        Pad(body,2048);LE(header,8,(int)body.Length);
        return([..header,..body.ToArray(),..b.AsSpan(0x4000+bodyLen).ToArray()],changes);
    }
    public static void Install(Assembly engine)
    {
        var worker=engine.GetType("PortIT.Engine.Worker",true)!;
        var method=worker.GetMethod("Run",BindingFlags.Public|BindingFlags.Instance,null,[typeof(JsonObject)],null)!;
        // Run before the media postfix so the share ZIP and installation see the corrected PAC.
        var post=new HarmonyMethod(typeof(FinalPac),nameof(AfterExport)){priority=Priority.First};
        new Harmony("svrforge.v26.finalpac").Patch(method,postfix:post);
    }
    public static void AfterExport(JsonObject __0,JsonObject __result)
    {
        if(__result["ok"]?.GetValue<bool>()!=true||__0["command"]?.ToString() is not ("port" or "port_project"))return;
        string mod=__result["svrmod"]?.ToString()??"";
        if(!File.Exists(mod))return;
        try
        {
            int changes=Apply(mod,__result["out"]?.ToString()??"",__result["share_zip"]?.ToString()??"");
            if(changes>0){StartupHook.Log($"Final native PAC: {changes} chest vertices corrected");if(__result["report"] is JsonArray a)a.Add($"SvR Forge: peitoral corrigido em {changes} vértices do PAC final.");}
        }
        catch(Exception ex){StartupHook.Log("Final native PAC failed: "+ex);__result["ok"]=false;__result["error"]="Correção do peitoral falhou: "+ex.Message;}
    }
    static string Temp(string path)=>path+".forge-"+Guid.NewGuid().ToString("N")+".tmp";
    public static int Apply(string mod,string dir,string share)
    {
        var stages=new List<(string Path,string Temp)>();var committed=new List<(string Path,string Bak)>();int count=0;
        var replacement=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using(var z=ZipFile.OpenRead(mod))
            {
                foreach(var e in z.Entries)
                {
                    if(e.FullName.Contains('/')||e.FullName.Contains('\\')||!e.Name.EndsWith(".pac",StringComparison.OrdinalIgnoreCase))continue;
                    if(e.Length>256_000_000)throw new InvalidDataException("PAC too large");
                    using var s=e.Open();using var m=new MemoryStream();s.CopyTo(m);var (data,n)=Correct(m.ToArray());
                    if(n>0){replacement[e.FullName]=data;count+=n;}
                }
                if(count==0)return 0;
                var temp=Temp(mod);stages.Add((mod,temp));
                using var dst=ZipFile.Open(temp,ZipArchiveMode.Create);
                foreach(var e in z.Entries)
                {
                    var d=dst.CreateEntry(e.FullName,CompressionLevel.NoCompression);d.LastWriteTime=e.LastWriteTime;d.ExternalAttributes=e.ExternalAttributes;
                    using var o=d.Open();if(replacement.TryGetValue(e.FullName,out var bytes))o.Write(bytes);else{using var s=e.Open();s.CopyTo(o);}
                }
            }
            if(Directory.Exists(dir))
                foreach(var (name,bytes) in replacement)
                {
                    string f=Path.Combine(dir,name);if(!File.Exists(f))throw new InvalidDataException("Missing native PAC "+name);
                    string t=Temp(f);stages.Add((f,t));File.WriteAllBytes(t,bytes);
                }
            if(share.Length>0)
            {
                if(!File.Exists(share))throw new InvalidDataException("Missing share ZIP");
                string t=Temp(share);stages.Add((share,t));
                using var src=ZipFile.OpenRead(share);using var dst=ZipFile.Open(t,ZipArchiveMode.Create);int found=0;
                foreach(var e in src.Entries)
                {
                    var d=dst.CreateEntry(e.FullName,CompressionLevel.NoCompression);d.LastWriteTime=e.LastWriteTime;d.ExternalAttributes=e.ExternalAttributes;using var o=d.Open();
                    if(e.Name.Equals(Path.GetFileName(mod),StringComparison.OrdinalIgnoreCase)){using var f=File.OpenRead(stages[0].Temp);f.CopyTo(o);found++;}
                    else{using var s=e.Open();s.CopyTo(o);}
                }
                if(found!=1)throw new InvalidDataException("Share ZIP mismatch");
            }
            foreach(var s in stages){string bak=Temp(s.Path);File.Replace(s.Temp,s.Path,bak);committed.Add((s.Path,bak));}
            foreach(var s in committed)try{File.Delete(s.Bak);}catch{}
            return count;
        }
        catch{foreach(var s in committed.AsEnumerable().Reverse())try{File.Replace(s.Bak,s.Path,null);}catch{}throw;}
        finally{foreach(var s in stages)try{File.Delete(s.Temp);}catch{}}
    }
}