// Entrance directory format adapted from KaikoClanworth1/wwe-svr2011-pc,
// port/modmaker/app.cpp and svrfmt/pac.cpp (MIT, see LICENSE-upstream.txt).
using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;

namespace PortIT.Engine;
public static class EntranceCatalog
{
    public sealed record Row(int Id,string Name,string From="")
    {
        public override string ToString()=>Id==0 && Name=="Manter original" ? Name : $"{Name}  ·  ID {Id}"+(From.Length>0?$"  [{From}]":"");
    }
    record Entry(string Group,string Name,long Offset,int Size);
    static uint U(byte[] b,int p)=>BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(p,4));
    static ushort H(byte[] b,int p)=>BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(p,2));
    static string Name(byte[] b,int p,int n)=>Encoding.Latin1.GetString(b,p,n).Split('\0')[0].Trim();
    static int Number(string s)=>int.TryParse(Regex.Match(s,@"^\d+").Value,out int n)?n:-1;
    static List<Entry>? Table(byte[] h,long length,int stride)
    {
        int p=0x800,nlen=stride==16?8:4,words=stride==12?3:4;
        var rows=new List<Entry>();
        while(p+12<=h.Length)
        {
            if(U(h,p)==0)break;
            string group=Name(h,p,4);
            if(group.Any(c=>c<32||c>126))return null;
            int w=H(h,p+4);if(w%words!=0)return null;
            int count=w/words;p+=12;if(p+stride*count>h.Length)return null;
            for(int k=0;k<count;k++,p+=stride)
            {
                string n=Name(h,p,nlen);if(n.Any(c=>c<32))return null;
                uint sec=U(h,p+nlen),sz=U(h,p+nlen+4);
                long offset=0x4000L+sec*0x800L,size=sz*0x100L;
                if(sec>=0x200000||size>int.MaxValue||offset+size>length+0x800L)return null;
                if(stride==20&&U(h,p+12)!=sz)return null;
                if(size>0&&offset+size<=length)rows.Add(new(group,n,offset,(int)size));
            }
        }
        return rows;
    }
    static byte[] Unpack(byte[] b)
    {
        if(b.Length<16||!b.AsSpan(0,4).SequenceEqual("BPE "u8))return b;
        long end=16L+U(b,8);int expected=checked((int)U(b,12));
        if(end>b.Length||expected>16_000_000)throw new InvalidDataException("EVP BPE");
        using var output=new MemoryStream(expected);int p=16;
        while(p<end)
        {
            int c=0;int[] l=Enumerable.Range(0,256).ToArray(),r=new int[256];
            while(c<256)
            {
                int n=b[p++];if(n>127){c+=n-127;n=0;}
                if(c==256)break;if(c>256||c+n>=256)throw new InvalidDataException("BPE table");
                for(int j=0;j<=n;j++,c++){l[c]=b[p++];if(l[c]!=c)r[c]=b[p++];}
            }
            int size=H(b,p);p+=2;if(p+size>end)throw new InvalidDataException("BPE size");
            int steps=0;
            void Expand(int v,int depth){if(depth>256||++steps>32000||output.Length>=expected)throw new InvalidDataException("BPE expansion");if(l[v]==v)output.WriteByte((byte)v);else{Expand(l[v],depth+1);Expand(r[v],depth+1);}}
            for(int i=0;i<size;i++)Expand(b[p++],0);
        }
        if(p!=end||output.Length!=expected)throw new InvalidDataException("BPE length");
        return output.ToArray();
    }
    static string EvpName(byte[] raw)
    {
        var b=Unpack(raw);if(b.Length<0x42)return "";
        return Name(b,0x22,32);
    }
    static string SafeName(byte[] raw,int id)
    {
        try{string n=EvpName(raw);if(n.Length>0&&n.All(c=>!char.IsControl(c)))return n;}catch{}
        return "Entrada "+id;
    }
    public static List<Row> Load(string game)
    {
        var rows=new Dictionary<int,Row>();
        string evt=Path.Combine(game,"pac","evt");
        if(Directory.Exists(evt))
            foreach(var path in Directory.EnumerateFiles(evt).Where(p=>Path.GetFileName(p).StartsWith("nyujyo",StringComparison.OrdinalIgnoreCase)&&p.EndsWith(".pac",StringComparison.OrdinalIgnoreCase)).OrderBy(p=>p,StringComparer.OrdinalIgnoreCase))
                try
                {
                    using var f=File.OpenRead(path);if(f.Length<0x4000)continue;
                    byte[] h=new byte[0x4000];f.ReadExactly(h);
                    string magic=Encoding.ASCII.GetString(h,0,4);if(magic is not ("EPAC" or "EPK8"))continue;
                    bool wide=(H(h,0x806)&1)!=0;
                    var table=new[]{wide?16:12,magic=="EPK8"?16:12,magic=="EPK8"?12:16,20}.Distinct().Select(s=>Table(h,f.Length,s)).FirstOrDefault(t=>t!=null);
                    if(table==null)continue;
                    foreach(var e in table.Where(e=>e.Group.StartsWith("EVP",StringComparison.Ordinal)))
                    {
                        int id=Number(e.Name);if(id<=0||id>=1000||rows.ContainsKey(id)||e.Size>16_000_000)continue;
                        f.Position=e.Offset;byte[] b=new byte[e.Size];f.ReadExactly(b);
                        rows.Add(id,new(id,SafeName(b,id)));
                    }
                }catch(Exception ex){System.Diagnostics.Debug.WriteLine("Entrance catalog "+path+": "+ex.Message);}
        foreach(var kind in new[]{"Moves","Superstars"})
        {
            var where=Path.Combine(game,"Mods",kind);if(!Directory.Exists(where))continue;
            foreach(var folder in Directory.EnumerateDirectories(where).OrderBy(s=>s,StringComparer.OrdinalIgnoreCase))
            {
                if(File.Exists(Path.Combine(folder,"disabled")))continue;
                var pack=kind=="Moves"?folder:Path.Combine(folder,"moves");
                var manifest=Path.Combine(pack,"pack.txt");if(!File.Exists(manifest))continue;
                try
                {
                    foreach(var line in File.ReadLines(manifest))
                    {
                        var m=Regex.Match(line,@"^\s*pacentry\s+\S+\s+(EVP\S*)\s+(\d+)\S*\s+(.+?)\s*$",RegexOptions.IgnoreCase);
                        if(!m.Success)continue;
                        int id=Number(m.Groups[2].Value);
                        if(id<=0||id>65535||(id>=6000&&id<=7999)||rows.ContainsKey(id))continue;
                        string path=Path.GetFullPath(Path.Combine(pack,m.Groups[3].Value.Trim('"').Replace('\\',Path.DirectorySeparatorChar)));
                        if(!path.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(pack))+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||!File.Exists(path)||new FileInfo(path).Length>16_000_000)continue;
                        rows.Add(id,new(id,SafeName(File.ReadAllBytes(path),id),Path.GetFileName(folder)));
                    }
                }catch(Exception ex){System.Diagnostics.Debug.WriteLine("Entrance pack "+folder+": "+ex.Message);}
            }
        }
        return rows.Values.OrderBy(r=>r.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(r=>r.Id).ToList();
    }
    public static List<Row> Filter(IEnumerable<Row> rows,string? query)
    {
        string q=query?.Trim()??"";
        return rows.Where(r=>q.Length==0||r.ToString().Contains(q,StringComparison.OrdinalIgnoreCase)).ToList();
    }
}