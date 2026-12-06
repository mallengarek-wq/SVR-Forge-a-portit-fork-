// Native Windows MP4 -> game-ready Bink 1, using the MIT encoder from
// KaikoClanworth1/wwe-svr2011-pc. Keep the entire 320x320 composite intact.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <mferror.h>
#include <wrl/client.h>
#include <propvarutil.h>
#include <vector>
#include <algorithm>
#include <cmath>
#include <cstdio>
#include <stdexcept>
#include <string>
extern "C" {
#include "bink_encode.h"
}
using Microsoft::WRL::ComPtr;
static void check(HRESULT hr,const char* message){if(FAILED(hr))throw std::runtime_error(std::string(message)+" (HRESULT "+std::to_string((unsigned)hr)+")");}
static void write_frame(BinkWriter* w,const std::vector<unsigned char>& p){if(bink_writer_frame(w,p.data())!=1)throw std::runtime_error("Bink write failed");}
static void convert_frame(const unsigned char* scan,LONG pitch,UINT32 w,UINT32 h,std::vector<unsigned char>& dst)
{
    // Square movies already contain the full titantron + minitron layout.
    // A normal video is letterboxed into the top 320x220; lower strip remains black.
    std::fill(dst.begin(),dst.end(),0);
    int dw=320,dh=320,ox=0,oy=0;
    if(w!=h){
        double s=std::min(320.0/w,220.0/h);
        dw=std::max(1,(int)std::round(w*s));dh=std::max(1,(int)std::round(h*s));
        ox=(320-dw)/2;oy=(220-dh)/2;
    }
    for(int y=0;y<dh;y++)for(int x=0;x<dw;x++){
        double fy=std::clamp((y+.5)*h/dh-.5,0.0,(double)h-1),fx=std::clamp((x+.5)*w/dw-.5,0.0,(double)w-1);
        int y0=(int)fy,y1=std::min(y0+1,(int)h-1),x0=(int)fx,x1=std::min(x0+1,(int)w-1);
        auto a=scan+(ptrdiff_t)y0*pitch+x0*4;auto b=scan+(ptrdiff_t)y0*pitch+x1*4;
        auto c=scan+(ptrdiff_t)y1*pitch+x0*4;auto d=scan+(ptrdiff_t)y1*pitch+x1*4;
        auto out=dst.data()+((y+oy)*320+x+ox)*4;
        double xx=fx-x0,yy=fy-y0;
        for(int k=0;k<3;k++)out[k]=(unsigned char)std::round((a[k]*(1-xx)+b[k]*xx)*(1-yy)+(c[k]*(1-xx)+d[k]*xx)*yy);
        out[3]=255;
    }
}
int wmain(int argc,wchar_t** argv)
{
    if(argc!=3){fprintf(stderr,"Forge.Video input.mp4 output.bik\n");return 2;}
    FILE* f=nullptr;BinkWriter* writer=nullptr;bool co=false,mf=false;
    try{
        check(CoInitializeEx(nullptr,COINIT_MULTITHREADED),"COM");co=true;
        check(MFStartup(MF_VERSION,MFSTARTUP_FULL),"Media Foundation");mf=true;
        {
            ComPtr<IMFAttributes> attrs;check(MFCreateAttributes(&attrs,2),"attributes");
            check(attrs->SetUINT32(MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING,TRUE),"RGB conversion");
            ComPtr<IMFSourceReader> reader;check(MFCreateSourceReaderFromURL(argv[1],attrs.Get(),&reader),"Open video");
            check(reader->SetStreamSelection(MF_SOURCE_READER_ALL_STREAMS,FALSE),"Select streams");
            check(reader->SetStreamSelection(MF_SOURCE_READER_FIRST_VIDEO_STREAM,TRUE),"Select video");
            ComPtr<IMFMediaType> target;check(MFCreateMediaType(&target),"Create media type");
            check(target->SetGUID(MF_MT_MAJOR_TYPE,MFMediaType_Video),"Video type");
            check(target->SetGUID(MF_MT_SUBTYPE,MFVideoFormat_RGB32),"RGB32");
            check(reader->SetCurrentMediaType(MF_SOURCE_READER_FIRST_VIDEO_STREAM,nullptr,target.Get()),"Decode RGB32");
            ComPtr<IMFMediaType> actual;check(reader->GetCurrentMediaType(MF_SOURCE_READER_FIRST_VIDEO_STREAM,&actual),"Decoded type");
            UINT32 w=0,h=0;check(MFGetAttributeSize(actual.Get(),MF_MT_FRAME_SIZE,&w,&h),"Video dimensions");
            if(!w||!h||w>8192||h>8192)throw std::runtime_error("Invalid video size");
            UINT32 stride=0;LONG pitch=0;
            if(SUCCEEDED(actual->GetUINT32(MF_MT_DEFAULT_STRIDE,&stride)))pitch=(LONG)stride;
            else check(MFGetStrideForBitmapInfoHeader(MFVideoFormat_RGB32.Data1,w,&pitch),"Stride");
            PROPVARIANT duration;PropVariantInit(&duration);
            HRESULT hr=reader->GetPresentationAttribute(MF_SOURCE_READER_MEDIASOURCE,MF_PD_DURATION,&duration);
            LONGLONG length=SUCCEEDED(hr)&&duration.vt==VT_UI8?(LONGLONG)duration.uhVal.QuadPart:0;PropVariantClear(&duration);
            if(length<=0||length>600LL*10000000)throw std::runtime_error("Video duration must be 0-600 seconds");
            int count=(int)((length*30+9999999)/10000000);
            if(_wfopen_s(&f,argv[2],L"wb")||!f)throw std::runtime_error("Cannot create Bink");
            writer=bink_writer_open(f,count);if(!writer)throw std::runtime_error("Bink allocation failed");
            std::vector<unsigned char> previous(320*320*4),current(320*320*4);bool have=false,visible=false;
            LONGLONG start=0;int frames=0,samples=0;
            while(frames<count){
                DWORD flags=0;LONGLONG ts=0;ComPtr<IMFSample> sample;
                check(reader->ReadSample(MF_SOURCE_READER_FIRST_VIDEO_STREAM,0,nullptr,&flags,&ts,&sample),"Read video frame");
                if(flags&MF_SOURCE_READERF_ERROR)throw std::runtime_error("Video decoder error");
                if(flags&MF_SOURCE_READERF_ENDOFSTREAM)break;
                if(flags&MF_SOURCE_READERF_CURRENTMEDIATYPECHANGED)throw std::runtime_error("Video changes format mid-stream");
                if(!sample)continue;
                if(!have)start=ts;
                if(have)while(frames<count&&(LONGLONG)frames*10000000/30<ts-start){write_frame(writer,previous);frames++;}
                ComPtr<IMFMediaBuffer> buffer;check(sample->ConvertToContiguousBuffer(&buffer),"Video buffer");
                ComPtr<IMF2DBuffer> two;
                if(SUCCEEDED(buffer.As(&two))){
                    BYTE* scan=nullptr;LONG row=0;check(two->Lock2D(&scan,&row),"Lock image");
                    convert_frame(scan,row,w,h,current);two->Unlock2D();
                }else{
                    BYTE* scan=nullptr;DWORD max=0,len=0;check(buffer->Lock(&scan,&max,&len),"Lock buffer");
                    if((LONGLONG)std::abs(pitch)*h>len){buffer->Unlock();throw std::runtime_error("Truncated RGB frame");}
                    const BYTE* top=pitch<0?scan+(ptrdiff_t)(h-1)*(-pitch):scan;
                    convert_frame(top,pitch,w,h,current);buffer->Unlock();
                }
                for(size_t k=0;k<current.size();k+=16)if(current[k]>20||current[k+1]>20||current[k+2]>20){visible=true;break;}
                previous.swap(current);have=true;samples++;
            }
            if(!have||!visible)throw std::runtime_error("No visible decoded frames");
            while(frames<count){write_frame(writer,previous);frames++;}
            int ok=bink_writer_close(writer);writer=nullptr;if(ok!=1)throw std::runtime_error("Cannot finalize Bink");
            if(fclose(f)!=0){f=nullptr;throw std::runtime_error("Cannot close Bink");}f=nullptr;
            printf("Bink 1 320x320 30fps: %d frames from %d decoded samples\n",frames,samples);
        }
        MFShutdown();CoUninitialize();return 0;
    }catch(const std::exception& e){fprintf(stderr,"%s\n",e.what());if(writer)bink_writer_free(writer);if(f)fclose(f);DeleteFileW(argv[2]);if(mf)MFShutdown();if(co)CoUninitialize();return 1;}
}