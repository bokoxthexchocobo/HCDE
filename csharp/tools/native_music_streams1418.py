#!/usr/bin/env python3
"""Extract music.cpp stream/PCM/lifecycle functions for deterministic backend traces."""
import json
from pathlib import Path
import subprocess
import tempfile

repo=Path(__file__).resolve().parents[2]
native=(repo/'src/common/audio/music/music.cpp').read_text().splitlines()
ranges=[(164,182),(184,193),(195,205),(208,241),(244,264),(267,270),(272,279),
        (288,312),(322,330),(339,347),(385,394)]
defaults=dict(create=True,channels=1,customfloat=True,size=64,rate=48000,sample=2,buffer=16,second=8,
              fmtrate=44100,fmtchannels=1,volume=0.5,relative=1.25,saved=0.5,rel=0.25,replay=False,
              start=True,error='backend failed',loop=True,subsong=3,handle=True,length=28,fill=True)
cases=[defaults|c for c in [
    {},dict(sample=1),dict(sample=0),dict(buffer=0),dict(buffer=-1),dict(create=False),
    dict(channels=0),dict(channels=3),dict(size=4294967315),dict(start=False),
    dict(start=False,error=None),dict(start=False,error=''),dict(rel=0),dict(rel=-1),dict(replay=True),
    dict(saved=0),dict(volume=0),dict(volume=1),dict(volume=-1),dict(volume=2.5),
    dict(fill=False),dict(sample=1,fill=False),dict(length=0),dict(length=1),dict(sample=1,length=7),
    dict(handle=False),dict(second=0),dict(sample=1,length=64,relative=-0.5),
]]
support=r'''
#include <vector>
#include <string>
#include <memory>
#include <iostream>
#include <cstring>
#include <cstdint>
#include <cstdarg>
#include <cstdio>
#include <algorithm>
std::vector<std::string> trace;void Log(std::string s){trace.push_back(s);}uint32_t Bits(float f){uint32_t n;std::memcpy(&n,&f,4);return n;}
std::string Hex(const void* p,int n){std::string s;auto bytes=(const uint8_t*)p;const char* digits="0123456789abcdef";for(int i=0;i<n;i++){s+=digits[bytes[i]>>4];s+=digits[bytes[i]&15];}return s;}
template<class T>struct TArray:std::vector<T>{int Size()const{return this->size();}void Push(T v){this->push_back(v);}void Delete(int i){this->erase(this->begin()+i);}int Find(T v){return std::find(this->begin(),this->end(),v)-this->begin();}void Resize(int n){this->resize(n);}T* Data(){return this->data();}};
enum ChannelConfig{ChannelConfig_Mono,ChannelConfig_Stereo};enum SampleType{SampleType_UInt8,SampleType_Int16,SampleType_Float32};enum MusicCustomStreamType:bool{MusicSamples16bit,MusicSamplesFloat};
struct SoundStream{int id;void Play(bool loop,float v){Log("play:"+std::to_string(id)+":"+std::to_string(loop)+":"+std::to_string(Bits(v)));}
 void Stop(){Log("stop:"+std::to_string(id));}void SetPaused(bool p){Log("pause:"+std::to_string(id)+":"+std::to_string(p));}~SoundStream(){Log("dispose:"+std::to_string(id));}};
using StreamCallback=bool(*)(SoundStream*,void*,int,void*);bool CustomCallback(SoundStream*,void*,int,void*){return true;}
bool canCreate=true;int nextStream=0;
struct SoundSystem{SoundStream* CreateStream(StreamCallback cb,int size,SampleType sample,ChannelConfig channels,int rate,void* data){
 Log(std::string("create:")+(cb==CustomCallback?"custom":"music")+":"+std::to_string(size)+":"+std::to_string(sample)+":"+std::to_string(channels)+":"+std::to_string(rate)+":"+std::to_string((uintptr_t)data));
 return canCreate?new SoundStream{++nextStream}:nullptr;}}soundSystem;auto GSnd=&soundSystem;
using ZMusic_MusicStream=void*;struct{ZMusic_MusicStream handle=nullptr;bool isfloat=false;float musicVolume=1;}mus_playing;
bool MusicPaused=false,mus_usereplaygain=false,canStart=true,canFill=true;float relative_volume=1,saved_relative_volume=1;
struct SoundStreamInfoEx{int mBufferSize,mSampleRate;SampleType mSampleType;ChannelConfig mChannelConfig;};SoundStreamInfoEx streamInfo{};
std::string error="backend failed";bool nullError=false;
void ZMusic_GetStreamInfoEx(void* song,SoundStreamInfoEx* info){Log("info:"+std::to_string((uintptr_t)song));*info=streamInfo;}
void ZMusic_Stop(void* song){Log("song:stop:"+std::to_string((uintptr_t)song));}
void ZMusic_Pause(void* song){Log("song:pause:"+std::to_string((uintptr_t)song));}void ZMusic_Resume(void* song){Log("song:resume:"+std::to_string((uintptr_t)song));}
bool ZMusic_Start(void* song,int sub,bool loop){Log("song:start:"+std::to_string((uintptr_t)song)+":"+std::to_string(sub)+":"+std::to_string(loop));return canStart;}
const char* ZMusic_GetLastError(){Log("last-error");return nullError?nullptr:error.c_str();}
void I_SetRelativeVolume(float value){relative_volume=value;Log("relative:"+std::to_string(Bits(value)));}
struct CVar{std::string name;void Callback(){Log("cvar:"+name);}}fluid{"fluid"},mod{"mod"},volume{"volume"};auto fluid_gain=&fluid;auto mod_dumb_mastervolume=&mod;auto snd_musicvolume=&volume;
namespace DebugTrace{void Markf(const char*,const char* format,...){char buffer[2048];va_list args;va_start(args,format);vsnprintf(buffer,sizeof(buffer),format,args);va_end(args);Log(std::string("debug:")+buffer);}}
bool ZMusic_FillStream(void* song,void* output,int length){Log("fill:"+std::to_string((uintptr_t)song)+":"+std::to_string(length));
 float f[]={-2.f,0.5f,1.25f,-0.f,32768.f,0.000001f};int16_t s[]={-32768,-12345,0,1,12345,32767};
 auto src=mus_playing.isfloat?(uint8_t*)f:(uint8_t*)s;int n=mus_playing.isfloat?sizeof(f):sizeof(s);for(int i=0;i<length;i++)((uint8_t*)output)[i]=src[i%n];return canFill;}
void S_StopMusic(bool force){Log("music:stop:"+std::to_string(force));}
static std::unique_ptr<SoundStream> musicStream;static TArray<SoundStream*> customStreams;static TArray<int16_t> convert;
void S_PauseStream(bool);void S_StopStream();
'''
support+='\n'.join('\n'.join(native[a-1:b]) for a,b in ranges)
support+=r'''
std::string Quote(const std::string& s){std::string r="\"";for(auto c:s){if(c=='\n')r+="\\n";else if(c=='\\'||c=='"'){r+='\\';r+=c;}else r+=c;}return r+'"';}
int main(int argc,char** argv){int which=std::stoi(argv[1]);bool started=false,written=false,didFill=false;std::string bytes;
'''
for i,c in enumerate(cases):
    f=lambda x:repr(float(x))+'f'
    support+=f'if(which=={i}){{canCreate={int(c["create"])};canStart={int(c["start"])};canFill={int(c["fill"])};mus_usereplaygain={int(c["replay"])};'
    support+=f'mus_playing.handle={"(void*)1" if c["handle"] else "nullptr"};mus_playing.isfloat={int(c["sample"]==2)};mus_playing.musicVolume={f(c["volume"])};relative_volume={f(c["relative"])};saved_relative_volume={f(c["saved"])};'
    support+=f'error={json.dumps(c["error"] or "")};nullError={int(c["error"] is None)};streamInfo={{{c["buffer"]},{c["fmtrate"]},SampleType({c["sample"]}),ChannelConfig({c["fmtchannels"]})}};'
    support+=f'auto a=S_CreateCustomStream({c["size"]}ULL,{c["rate"]},{c["channels"]},MusicCustomStreamType({int(c["customfloat"])}),CustomCallback,(void*)5);'
    support+='S_PauseAllCustomStreams(true);S_PauseAllCustomStreams(true);auto b=S_CreateCustomStream(32,22050,2,MusicSamples16bit,CustomCallback,(void*)5);S_PauseAllCustomStreams(true);S_PauseAllCustomStreams(false);S_StopCustomStream(a);S_PauseAllCustomStreams(true);S_StopCustomStream(b);S_StopCustomStream(nullptr);'
    support+=f'started=S_StartMusicPlaying((void*)1,{int(c["loop"])},{f(c["rel"])},{c["subsong"]});S_CreateStream();S_PauseMusic();S_PauseMusic();S_ResumeMusic();S_ResumeMusic();'
    if c['handle']:
        support+=f'{{std::vector<uint8_t> output({c["length"]},170);written=FillStream(nullptr,output.data(),output.size(),nullptr);bytes=Hex(output.data(),output.size());didFill=true;}}'
    support+=f'streamInfo.mBufferSize={c["second"]};S_CreateStream();S_PauseMusic();S_ResetMusic();S_StopStream();S_StopStream();}}\n'
support+=r'''
std::cout<<"{\"trace\":[";for(unsigned i=0;i<trace.size();i++){if(i)std::cout<<',';std::cout<<Quote(trace[i]);}
std::cout<<"],\"state\":["<<MusicPaused<<','<<mus_playing.isfloat<<','<<Bits(relative_volume)<<','<<Bits(saved_relative_volume)<<','<<customStreams.Size()<<','<<bool(musicStream)
 <<"],\"started\":"<<(started?"true":"false")<<",\"written\":"<<(didFill?(written?"true":"false"):"null")<<",\"bytes\":"<<Quote(bytes)<<'}';}
'''
with tempfile.TemporaryDirectory(prefix='hcde1418-') as directory:
    cpp=Path(directory)/'reference.cpp';cpp.write_text(support)
    path=cpp.as_posix();linux='/mnt/'+path[0].lower()+path[2:];exe=linux.removesuffix('.cpp')
    subprocess.run(['bash','-lc',f"g++ -std=c++17 -O2 -ffp-contract=off '{linux}' -o '{exe}'"],check=True)
    expected=[]
    for i in range(len(cases)):
        result=subprocess.run(['bash','-lc',f"'{exe}' {i}"],capture_output=True,text=True,check=True)
        expected.append(json.loads(result.stdout))
    target=repo/'csharp/tests/HCDE.Client.Tests/Fixtures/music-streams1418-native.json'
    target.write_text(json.dumps(dict(cases=cases,expected=expected),indent=2)+'\n')
    print(f'Wrote {len(cases)} extracted-native music stream cases with exact PCM and lifecycle traces')
