using System.Diagnostics;
using System.Security.Cryptography;
namespace Forge.Media;
public static class VideoNative
{
    public static string Prepare(string file)
    {
        if(file.Length==0)return file;
        if(!file.EndsWith(".mp4",StringComparison.OrdinalIgnoreCase)){if(!Valid(file))throw new InvalidDataException("Bink inválido.");return file;}
        string exe=Path.Combine(AppContext.BaseDirectory,"Forge.Video.exe");
        if(!File.Exists(exe))throw new FileNotFoundException("Conversor Bink ausente. Extraia todo o programa.",exe);
        using var source=File.OpenRead(file);string hash=Convert.ToHexString(SHA256.HashData(source));source.Close();
        string dir=Path.Combine(DraftStore.DefaultRoot,"BinkCacheV27",hash);Directory.CreateDirectory(dir);
        string dest=Path.Combine(dir,"movie.bik");
        if(Valid(dest))return dest;
        string tmp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".bik");
        try
        {
            var p=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
            p.ArgumentList.Add(file);p.ArgumentList.Add(tmp);
            using var proc=Process.Start(p)??throw new InvalidOperationException("Não foi possível iniciar conversor Bink.");
            var stdout=proc.StandardOutput.ReadToEndAsync();var stderr=proc.StandardError.ReadToEndAsync();
            if(!proc.WaitForExit(600000)){proc.Kill(true);throw new TimeoutException("Conversão Bink excedeu o limite.");}
            string err=stderr.GetAwaiter().GetResult();
            if(proc.ExitCode!=0||!Valid(tmp))throw new InvalidDataException("Não foi possível converter vídeo para Bink: "+err);
            File.Move(tmp,dest,true);StartupHook.Log(stdout.GetAwaiter().GetResult());return dest;
        }
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    public static bool Valid(string path)
    {
        if(!File.Exists(path))return false;
        using var f=File.OpenRead(path);using var r=new BinaryReader(f);
        if(f.Length<48||System.Text.Encoding.ASCII.GetString(r.ReadBytes(3))!="BIK")return false;
        f.Position=4;uint bytes=r.ReadUInt32(),frames=r.ReadUInt32();
        f.Position=20;return bytes+8L<=f.Length&&frames>0&&r.ReadUInt32()==320&&r.ReadUInt32()==320;
    }
}