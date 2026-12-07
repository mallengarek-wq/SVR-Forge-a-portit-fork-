using System.Diagnostics;
using System.Security.Cryptography;
namespace Forge.Media;
public static class VideoNative
{
    // The official loader prefers HD MP4 and uses a same-stem Bink on
    // platforms or versions without HD decoding. Preserve both paths.
    public static (string Mp4,string Bik) PreparePair(string file)
    {
        using var f=File.OpenRead(file);string hash=Convert.ToHexString(SHA256.HashData(f));f.Close();
        string dir=Path.Combine(DraftStore.DefaultRoot,"MoviePairV33",hash);
        Directory.CreateDirectory(dir);string mp4=Path.Combine(dir,"movie.mp4");
        if(!File.Exists(mp4)||new FileInfo(mp4).Length<64)
        {
            string ffmpeg=Path.Combine(AppContext.BaseDirectory,"Video","ffmpeg.exe");
            if(!File.Exists(ffmpeg))throw new FileNotFoundException("Conversor de vídeo ausente.",ffmpeg);
            string tmp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".mp4");
            try
            {
                // A square source is an already-composed entrance. Other videos
                // are repeated in the two screen regions, as the native Bink helper does.
                string filter="[0:v]split=2[a][b];[a]crop=iw:if(eq(iw\\,ih)\\,floor(ih*220/320/2)*2\\,ih):0:0,scale=320:220,setsar=1[top];[b]crop=iw:if(eq(iw\\,ih)\\,floor(ih*100/320/2)*2\\,ih):0:if(eq(iw\\,ih)\\,ih-oh\\,0),scale=320:100,setsar=1[bottom];[top][bottom]vstack,fps=30,format=yuv420p[out]";
                Run(ffmpeg,["-hide_banner","-loglevel","error","-y","-i",file,"-filter_complex",filter,"-map","[out]","-an","-c:v","libopenh264","-b:v","1800k","-movflags","+faststart",tmp]);
                Run(ffmpeg,["-hide_banner","-loglevel","error","-xerror","-i",tmp,"-f","null","-"]);
                if(new FileInfo(tmp).Length<64)throw new InvalidDataException("MP4 de entrada vazio.");
                File.Move(tmp,mp4,true);
            }
            finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        return(mp4,Prepare(mp4));
    }
    static void Run(string exe,string[] args)
    {
        var p=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(var a in args)p.ArgumentList.Add(a);
        using var proc=Process.Start(p)??throw new InvalidOperationException("Falha ao iniciar FFmpeg.");
        var stdout=proc.StandardOutput.ReadToEndAsync();var stderr=proc.StandardError.ReadToEndAsync();
        if(!proc.WaitForExit(600000)){proc.Kill(true);throw new TimeoutException("Conversão excedeu o limite.");}
        if(proc.ExitCode!=0)throw new InvalidDataException("Falha no vídeo: "+stderr.GetAwaiter().GetResult());
        stdout.GetAwaiter().GetResult();
    }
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