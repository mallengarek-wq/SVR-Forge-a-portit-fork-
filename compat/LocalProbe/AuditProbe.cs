using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Loader;
using Avalonia.Controls;
public static class AuditProbe
{
    static readonly BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly;
    public static void Run(string[] args)
    {
        string root=Path.GetFullPath(args[0]);
        AssemblyLoadContext.Default.Resolving+=(ctx,n)=>{string p=Path.Combine(root,n.Name+".dll");return File.Exists(p)?ctx.LoadFromAssemblyPath(p):null;};
        var ui=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(root,"PortIT.dll"));
        var engine=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(root,"PortIT.Engine.dll"));
        foreach(var asm in new[]{ui,engine})
        foreach(var t in asm.GetTypes())
        {
            if(t.FullName==null)continue;
            bool relevant=t.FullName.Contains("MainWindow")||t.FullName=="PortIT.Core.Engine"||t.FullName.Contains("PortIT.Engine.Worker")||t.FullName=="PortIT.Engine.Port.Port2k";
            if(!relevant)continue;
            if(t.FullName=="PortIT.MainWindow")foreach(var f in t.GetFields(Flags))Console.WriteLine("FIELD "+f.FieldType+" "+f.Name);
            foreach(var m in t.GetMethods(Flags))
            {
                var n=t.FullName+"."+m.Name;
                if(!new[]{"port","request","attire","hair","style","saveexisting","run","install"}.Any(k=>n.Contains(k,StringComparison.OrdinalIgnoreCase)))continue;
                Console.WriteLine("METHOD "+n+" "+m);
                if(args.Length>1&&!args.Skip(1).Any(k=>n.Contains(k,StringComparison.OrdinalIgnoreCase)))continue;
                Dump(m);
            }
        }
    }
    static void Dump(MethodInfo m)
    {
        var b=m.GetMethodBody()?.GetILAsByteArray();if(b==null)return;
        var ops=typeof(OpCodes).GetFields(BindingFlags.Public|BindingFlags.Static).Where(f=>f.FieldType==typeof(OpCode)).Select(f=>(OpCode)f.GetValue(null)!).ToDictionary(o=>unchecked((ushort)o.Value));
        for(int p=0;p<b.Length;)
        {
            int at=p;ushort k=b[p++];if(k==0xfe)k=(ushort)(0xfe00|b[p++]);if(!ops.TryGetValue(k,out var op))break;
            string value="";
            switch(op.OperandType)
            {
                case OperandType.InlineNone:break;
                case OperandType.ShortInlineBrTarget:case OperandType.ShortInlineI:case OperandType.ShortInlineVar:value=b[p++].ToString();break;
                case OperandType.InlineVar:value=BitConverter.ToUInt16(b,p).ToString();p+=2;break;
                case OperandType.InlineI8:case OperandType.InlineR:value=BitConverter.ToInt64(b,p).ToString();p+=8;break;
                case OperandType.InlineSwitch:int c=BitConverter.ToInt32(b,p);p+=4+4*c;value=c.ToString();break;
                default:
                    int token=BitConverter.ToInt32(b,p);p+=4;value=token.ToString();
                    try
                    {
                        if(op.OperandType==OperandType.InlineString)value="\""+m.Module.ResolveString(token)+"\"";
                        else if(op.OperandType is OperandType.InlineMethod or OperandType.InlineField or OperandType.InlineType or OperandType.InlineTok)value=m.Module.ResolveMember(token)?.ToString()??value;
                    }catch{}
                    break;
            }
            Console.WriteLine($" {at:x4} {op.Name} {value}");
        }
    }
}