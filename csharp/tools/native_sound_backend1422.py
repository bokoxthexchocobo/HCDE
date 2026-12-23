#!/usr/bin/env python3
"""Extract backend lifecycle/format/VOC functions with deterministic renderer and raw-load adapters."""
import json
from pathlib import Path
import subprocess
import tempfile

repo=Path(__file__).resolve().parents[2]
native=(repo/'src/common/audio/sound/i_sound.cpp').read_text().splitlines()
header=b'Creative Voice File'+bytes(7)
def block(kind,data=b''):
    return bytes([kind])+len(data).to_bytes(3,'little')+data
def voc(*blocks,end=True):
    return (header+b''.join(blocks)+(b'\0' if end else b'')).hex()
old=block(1,bytes([131,0,0,127,255]))
new16=(22050).to_bytes(4,'little')+bytes([16,2])+bytes([4,0])+bytes(4)
new8=(44100).to_bytes(4,'little')+bytes([99,1])+bytes(6)
voc_cases=[
    voc(old),voc(block(1,bytes([131,4,1,2,255,0]))),voc(block(9,new16+bytes([1,2,3,4]))),
    voc(block(9,new8+bytes([0,128,255]))),
    voc(block(1,bytes([131,0,1,2])),block(6,bytes([2,0])),block(2,bytes([3,4])),block(7),block(3,bytes([1,0,131])),block(4,bytes([0,1])),block(5,b'text')),
    voc(block(8,bytes([0,128,0,1])),old),voc(block(8,bytes([0,128,0,1]))),
    voc(block(2,bytes([1,2,3]))),voc(block(1,bytes([131,5,1,2,3]))),voc(block(99)),
    voc(old,block(1,bytes([131,4,1,2]))),voc(old,block(3,bytes([1,0,130]))),
    voc(block(7),old),voc(old,block(2)),voc(old,end=False),
    voc(block(9,new16+bytes([1,2])),block(9,new16+bytes([3,4]))),
    voc(block(4,bytes([1,2])),block(5,b'text')),voc(block(1,bytes([255,0,1]))),
    bytes(27).hex(),header.hex(),'',
]
defaults=dict(backend='openal',present=True,valid=True,eternitynull=False,nosound=False,nosfx=False,engine=True,
              noal=False,load=True,voc=voc_cases[0])
cases=[defaults|c for c in [
    {},dict(backend='NuLl'),dict(backend='ETERNITY'),dict(backend='eternity',valid=False),
    dict(backend='eternity',eternitynull=True),dict(present=False),dict(valid=False),dict(backend='unknown'),
    dict(noal=True),dict(noal=True,backend='eternity'),dict(nosound=True),dict(nosound=True,nosfx=True),
    dict(nosfx=True,engine=False),dict(load=False),
]]+[defaults|dict(backend='null',voc=data) for data in voc_cases[1:]]
support=r'''
#include <string>
#include <vector>
#include <iostream>
#include <cstring>
#include <cstdint>
#include <cstdarg>
#include <cstdio>
#include <strings.h>
#define stricmp strcasecmp
std::vector<std::string> trace;void Log(std::string s){trace.push_back(s);}
std::string Hex(const void* p,int n){auto bytes=(const uint8_t*)p;const char* digits="0123456789abcdef";std::string s;for(int i=0;i<n;i++){s+=digits[bytes[i]>>4];s+=digits[bytes[i]&15];}return s;}
struct FString{std::string s;const char* GetChars()const{return s.c_str();}}progdir{"P:/app"};
struct Backend{std::string s="openal";const char* operator*()const{return s.c_str();}operator const char*()const{return s.c_str();}}snd_backend;
bool runtimePresent=true,rendererValid=true,eternityNull=false,argNoSound=false,argNoSfx=false,loadSuccess=true;
struct SoundHandle{int id;};enum SampleType{SampleType_UInt8,SampleType_Int16,SampleType_Float32};enum ChannelConfig{ChannelConfig_Mono,ChannelConfig_Stereo};
std::string rawData;bool rawNull=true;int rawLength=0,rawFrequency=0,rawChannels=0,rawBits=0,rawStart=0,rawEnd=0;
class SoundRenderer{public:std::string kind;bool valid;SoundRenderer(std::string k,bool v,bool factory=false):kind(k),valid(v){if(factory)Log("create:"+kind);}
 virtual ~SoundRenderer(){if(kind!="loader")Log("dispose:"+kind);}virtual bool IsValid(){Log("valid:"+kind);return valid;}
 SoundHandle LoadSoundVoc(uint8_t*,int);SoundHandle LoadSoundRaw(uint8_t* data,int length,int rate,int channels,int bits,int start,int end){
 rawNull=data==nullptr;rawData=data?Hex(data,length):"";rawLength=length;rawFrequency=rate;rawChannels=channels;rawBits=bits;rawStart=start;rawEnd=end;
 Log("raw:"+std::to_string(length)+":"+std::to_string(rate)+":"+std::to_string(channels)+":"+std::to_string(bits)+":"+std::to_string(start)+":"+std::to_string(end));return {loadSuccess?21:0};}};
class NullSoundRenderer:public SoundRenderer{public:NullSoundRenderer():SoundRenderer("null",true,true){}};
class OpenALSoundRenderer:public SoundRenderer{public:OpenALSoundRenderer():SoundRenderer("openal",rendererValid,true){}};
SoundRenderer* I_CreateEternitySoundRenderer(){Log("create:eternity");return eternityNull?nullptr:new SoundRenderer("eternity",rendererValid);}
bool IsOpenALPresent(){Log("openal:present");return runtimePresent;}
SoundRenderer* GSnd=nullptr;bool nosound=false,nosfx=false;
struct Engine{void UnloadAllSounds(){Log("unload");}}engine;Engine* soundEngine=&engine;
void FModule_SetProgDir(const char* path){Log(std::string("module:")+path);}
constexpr const char* FArg_nosound="-nosound";constexpr const char* FArg_nosfx="-nosfx";
struct Arguments{bool CheckParm(const char* p){Log(std::string("arg:")+p);return !strcmp(p,"-nosound")?argNoSound:argNoSfx;}}arguments;auto Args=&arguments;
struct CVar{void Callback(){Log("sfx:callback");}}sfx;auto snd_sfxvolume=&sfx;
namespace DebugTrace{void Markf(const char*,const char* f,...){char buffer[2048];va_list args;va_start(args,f);vsnprintf(buffer,sizeof(buffer),f,args);va_end(args);Log(std::string("debug:")+buffer);}}
#define TEXTCOLOR_RED "\034R"
#define TEXTCOLOR_ORANGE "\034O"
void Printf(const char* f,...){char buffer[2048];va_list args;va_start(args,f);vsnprintf(buffer,sizeof(buffer),f,args);va_end(args);std::string text=buffer;std::string color=text[1]=='R'?"red":"orange";Log("print:"+color+":"+text.substr(2));}
constexpr int DMSG_ERROR=1;void DPrintf(int,const char* f,int type){char buffer[256];snprintf(buffer,sizeof(buffer),f,type);Log(std::string("error:")+buffer);}
void I_CloseSound();
'''
ranges=[(246,291),(294,301),(303,313),(315,323),(353,501)]
support+='\n'.join('\n'.join(native[a-1:b]) for a,b in ranges)
support+=r'''
std::string Quote(const std::string& s){std::string r="\"";for(auto c:s){if(c=='\n')r+="\\n";else if(c=='\\'||c=='"'){r+='\\';r+=c;}else r+=c;}return r+'"';}
std::vector<uint8_t> Unhex(std::string s){std::vector<uint8_t> out;for(unsigned i=0;i<s.size();i+=2)out.push_back(std::stoi(s.substr(i,2),nullptr,16));return out;}
int main(int argc,char** args){int which=std::stoi(args[1]);int handle=0;std::string selected;
'''
for i,c in enumerate(cases):
    support+=f'if(which=={i}){{snd_backend.s={json.dumps(c["backend"])};runtimePresent={int(c["present"])};rendererValid={int(c["valid"])};eternityNull={int(c["eternitynull"])};argNoSound={int(c["nosound"])};argNoSfx={int(c["nosfx"])};soundEngine={"&engine" if c["engine"] else "nullptr"};loadSuccess={int(c["load"])};'
    support+=f'I_InitSound();selected=GSnd->kind;{{auto bytes=Unhex({json.dumps(c["voc"])});SoundRenderer loader("loader",true);handle=loader.LoadSoundVoc(bytes.data(),bytes.size()).id;}}I_CloseSound();}}\n'
support+=r'''
std::cout<<"{\"trace\":[";for(unsigned i=0;i<trace.size();i++){if(i)std::cout<<',';std::cout<<Quote(trace[i]);}
std::cout<<"],\"selected\":"<<Quote(selected)<<",\"state\":["<<nosound<<','<<nosfx<<','<<bool(GSnd)<<','<<handle<<"],\"raw\":[";
if(rawNull)std::cout<<"null";else std::cout<<Quote(rawData);std::cout<<','<<rawLength<<','<<rawFrequency<<','<<rawChannels<<','<<rawBits<<','<<rawStart<<','<<rawEnd<<"],\"samples\":[";
for(int i=-1;i<=3;i++){if(i!=-1)std::cout<<',';std::cout<<Quote(GetSampleTypeName(SampleType(i)));}std::cout<<"],\"channels\":[";
for(int i=-1;i<=2;i++){if(i!=-1)std::cout<<',';std::cout<<Quote(GetChannelConfigName(ChannelConfig(i)));}std::cout<<"]}";}
'''
with tempfile.TemporaryDirectory(prefix='hcde1422-') as directory:
    cpp=Path(directory)/'reference.cpp';cpp.write_text(support)
    path=cpp.as_posix();linux='/mnt/'+path[0].lower()+path[2:]
    binaries={False:linux.removesuffix('.cpp')+'-openal',True:linux.removesuffix('.cpp')+'-noal'}
    for noal,exe in binaries.items():
        define='-DNO_OPENAL' if noal else ''
        subprocess.run(['bash','-lc',f"g++ -std=c++17 -O2 {define} '{linux}' -o '{exe}'"],check=True)
    expected=[]
    for i,c in enumerate(cases):
        result=subprocess.run(['bash','-lc',f"'{binaries[c['noal']]}' {i}"],capture_output=True,text=True,check=True)
        expected.append(json.loads(result.stdout))
    target=repo/'csharp/tests/HCDE.Client.Tests/Fixtures/sound-backend1422-native.json'
    target.write_text(json.dumps(dict(cases=cases,expected=expected),indent=2)+'\n')
    print(f'Wrote {len(cases)} extracted-native sound lifecycle/format/VOC cases')
