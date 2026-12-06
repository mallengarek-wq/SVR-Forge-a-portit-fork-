// Decode with bundled FFmpeg; encode native Bink with the proven MIT encoder.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <cstdio>
#include <vector>
#include <string>
#include <stdexcept>
#include <filesystem>
extern "C" {
#include "bink_encode.h"
}
namespace fs=std::filesystem;
static std::wstring Quote(const std::wstring &s){
    // Windows command line quoting (paths may contain spaces or Unicode).
    std::wstring r=L"\"";size_t n=0;
    for(wchar_t c:s){if(c==L'\\'){n++;continue;}if(c==L'"'){r.append(n*2+1,L'\\');r+=c;}else{r.append(n,L'\\');r+=c;}n=0;}
    r.append(n*2,L'\\');r+=L'"';return r;
}
static void Run(const fs::path& exe,const std::vector<std::wstring>& args){
    std::wstring cmd=Quote(exe.wstring());for(auto& a:args)cmd+=L" "+Quote(a);
    STARTUPINFOW si{};si.cb=sizeof(si);PROCESS_INFORMATION pi{};
    if(!CreateProcessW(exe.c_str(),cmd.data(),nullptr,nullptr,TRUE,CREATE_NO_WINDOW,nullptr,nullptr,&si,&pi))throw std::runtime_error("Cannot start bundled FFmpeg");
    CloseHandle(pi.hThread);
    DWORD wait=WaitForSingleObject(pi.hProcess,300000);
    if(wait!=WAIT_OBJECT_0){TerminateProcess(pi.hProcess,1);WaitForSingleObject(pi.hProcess,5000);CloseHandle(pi.hProcess);throw std::runtime_error("Video decode timeout");}
    DWORD code=0;GetExitCodeProcess(pi.hProcess,&code);CloseHandle(pi.hProcess);
    if(code!=0)throw std::runtime_error("FFmpeg decode failed: "+std::to_string(code));
}
int wmain(int argc,wchar_t** argv){
    if(argc!=3){fprintf(stderr,"Forge.Video input.mp4 output.bik\n");return 2;}
    fs::path out=fs::absolute(argv[2]),tmp=out;tmp+=L".bgra";
    FILE *raw=nullptr,*f=nullptr;BinkWriter* writer=nullptr;
    try{
        wchar_t module[32768];DWORD n=GetModuleFileNameW(nullptr,module,32768);
        if(!n||n>=32768)throw std::runtime_error("Cannot locate helper");
        auto ffmpeg=fs::path(module).parent_path()/L"Video"/L"ffmpeg.exe";
        if(!fs::is_regular_file(ffmpeg))throw std::runtime_error("Bundled FFmpeg missing; extract the complete ZIP");
        // Preserve square composites exactly. Ordinary widescreen footage is
        // fitted into the top 220 lines; use the same source on the minitron
        // strip to avoid a black stage. Scale both regions independently.
        // Conditional filter geometry is evaluated on the input dimensions.
        std::wstring filter=L"[0:v:0]fps=30,setsar=1,split=2[t][b];[t]crop=iw:'if(eq(iw,ih),ih*220/320,ih)':0:0,scale=320:220:force_original_aspect_ratio=decrease:force_divisible_by=2,pad=320:220:(ow-iw)/2:(oh-ih)/2:black[top];[b]crop=iw:'if(eq(iw,ih),ih*100/320,ih)':0:'if(eq(iw,ih),ih*220/320,0)',scale=320:100:force_original_aspect_ratio=increase:force_divisible_by=2,crop=320:100[bottom];[top][bottom]vstack=inputs=2[out]";
        // FFmpeg uses its own codecs, not the Windows Media Foundation decoder.
        Run(ffmpeg,{L"-hide_banner",L"-loglevel",L"error",L"-nostdin",L"-y",L"-i",fs::absolute(argv[1]).wstring(),L"-filter_complex_threads",L"1",L"-filter_complex",filter,L"-map",L"[out]",L"-an",L"-sn",L"-dn",L"-t",L"601",L"-pix_fmt",L"bgra",L"-f",L"rawvideo",tmp.wstring()});
        constexpr size_t FRAME=320*320*4;
        auto bytes=fs::file_size(tmp);
        if(bytes==0||bytes%FRAME!=0||bytes/FRAME>18000)throw std::runtime_error("Invalid decoded frame count");
        int count=(int)(bytes/FRAME);
        if(_wfopen_s(&raw,tmp.c_str(),L"rb")||!raw||_wfopen_s(&f,out.c_str(),L"wb")||!f)throw std::runtime_error("Cannot open video staging files");
        writer=bink_writer_open(f,count);if(!writer)throw std::runtime_error("Bink allocation failed");
        std::vector<unsigned char> frame(FRAME);bool visible=false;
        for(int i=0;i<count;i++){
            if(fread(frame.data(),1,FRAME,raw)!=FRAME)throw std::runtime_error("Truncated decoded frame");
            if(!visible)for(size_t k=0;k<FRAME;k+=16)if(frame[k]>20||frame[k+1]>20||frame[k+2]>20){visible=true;break;}
            if(bink_writer_frame(writer,frame.data())!=1)throw std::runtime_error("Bink encode failed");
        }
        if(!visible)throw std::runtime_error("Video contains only dark decoded frames");
        int ok=bink_writer_close(writer);writer=nullptr;
        if(ok!=1)throw std::runtime_error("Bink finalization failed");
        fclose(raw);raw=nullptr;if(fclose(f)!=0){f=nullptr;throw std::runtime_error("Cannot close Bink");}f=nullptr;
        fs::remove(tmp);
        // Decode the actual Bink payload, not only its header. Reject corrupt
        // output before the editor can save it into a superstar archive.
        Run(ffmpeg,{L"-hide_banner",L"-loglevel",L"error",L"-xerror",L"-nostdin",L"-i",out.wstring(),L"-map",L"0:v:0",L"-f",L"null",L"NUL"});
        printf("Native Bink verified: %d frames, 320x320, 30fps\n",count);
        return 0;
    }catch(const std::exception& e){fprintf(stderr,"%s\n",e.what());if(writer)bink_writer_free(writer);if(raw)fclose(raw);if(f)fclose(f);std::error_code ec;fs::remove(tmp,ec);fs::remove(out,ec);return 1;}
}