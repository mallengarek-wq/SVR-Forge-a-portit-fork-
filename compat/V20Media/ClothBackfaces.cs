using System.Text.Json.Nodes;
namespace Forge.Media;
public static class ClothBackfaces
{
    // A thin sheet can be culled by the game even when a material says double-sided.
    // Add a real reversed surface only for open, single-layer cloth. A closed shell
    // or one already carrying reverse faces is left alone.
    public static int Add(JsonObject mesh)
    {
        var pos=mesh["positions"]?.AsArray();var tri=mesh["triangles"]?.AsArray();
        var normals=mesh["normals"]?.AsArray();var uv=mesh["uvs"]?.AsArray();var weights=mesh["weights"]?.AsArray();
        if(pos==null||tri==null||normals==null||uv==null||weights==null||pos.Count==0||pos.Count!=normals.Count||pos.Count!=uv.Count||pos.Count!=weights.Count)return 0;
        if(pos.Count>32000||tri.Count>60000)return -1; // avoid unexpectedly doubling a very large mesh; native material fallback
        var ids=new Dictionary<(long,long,long),int>();var weld=new int[pos.Count];
        for(int i=0;i<pos.Count;i++)
        {
            var p=pos[i]!.AsArray();if(p.Count!=3)return 0;
            var key=((long)Math.Round(p[0]!.GetValue<double>()*100000),(long)Math.Round(p[1]!.GetValue<double>()*100000),(long)Math.Round(p[2]!.GetValue<double>()*100000));
            if(!ids.TryGetValue(key,out int id)){id=ids.Count;ids.Add(key,id);}weld[i]=id;
        }
        var edge=new Dictionary<(int,int),int>();var face=new Dictionary<(int,int,int),int>();
        var original=new List<(int A,int B,int C)>();
        void Edge(int a,int b){if(a>b)(a,b)=(b,a);edge[(a,b)]=edge.GetValueOrDefault((a,b))+1;}
        foreach(var t in tri)
        {
            var a=t!.AsArray();if(a.Count!=3)return 0;
            int x=a[0]!.GetValue<int>(),y=a[1]!.GetValue<int>(),z=a[2]!.GetValue<int>();
            if(x<0||y<0||z<0||x>=pos.Count||y>=pos.Count||z>=pos.Count)return 0;
            int i=weld[x],j=weld[y],k=weld[z];if(i==j||j==k||i==k)continue;
            int[] key=[i,j,k];Array.Sort(key);var f=(key[0],key[1],key[2]);
            face[f]=face.GetValueOrDefault(f)+1;
            Edge(i,j);Edge(j,k);Edge(k,i);original.Add((x,y,z));
        }
        if(original.Count==0||!edge.Values.Any(n=>n==1)||face.Values.Any(n=>n>1))return 0;
        // Do not edit the existing front vertices. Opposite side needs its own
        // normals; weights, UVs and positions are identical. Keep original name.
        var p2=(JsonArray)pos.DeepClone();var n2=(JsonArray)normals.DeepClone();
        var u2=(JsonArray)uv.DeepClone();var w2=(JsonArray)weights.DeepClone();var t2=(JsonArray)tri.DeepClone();
        int count=pos.Count;
        for(int i=0;i<count;i++)
        {
            p2.Add(pos[i]!.DeepClone());
            n2.Add(new JsonArray(normals[i]!.AsArray().Select(v=>(JsonNode?)JsonValue.Create(-v!.GetValue<double>())).ToArray()));
            u2.Add(uv[i]!.DeepClone());w2.Add(weights[i]!.DeepClone());
        }
        foreach(var (a,b,c) in original)t2.Add(new JsonArray(a+count,c+count,b+count));
        mesh["positions"]=p2;mesh["normals"]=n2;mesh["uvs"]=u2;mesh["weights"]=w2;mesh["triangles"]=t2;
        return original.Count;
    }
}