#!/usr/bin/env python3
"""Extract music init/callback/MIDI-loader bodies for full and ZMUSIC_LITE adapters."""
import json
from pathlib import Path
import subprocess
import tempfile

repo=Path(__file__).resolve().parents[2]
native=(repo/'src/common/audio/music/i_music.cpp').read_text().splitlines()
defaults=dict(lite=False,gen=0,extra=0,dmxc=False,dmx=False,opn=False,state=2,severity=0,
              sfinfo=True,sfopen=True,sffile=True,relative=3.25,factor=4,filename='song',lookup=0,
              short=32,seek=0,type=1,create=True)
cases=[defaults|c for c in [
    {},dict(gen=1,extra=4,dmx=True,opn=True,severity=1,filename='*'),
    dict(gen=2,dmxc=True,dmx=True,severity=10),dict(gen=3,severity=50),
    dict(severity=100),dict(severity=666),dict(severity=49,sfinfo=False),dict(severity=99,sfopen=False),
    dict(severity=665,sffile=False),dict(severity=-1,relative=-0.5,factor=-1),
    dict(lookup=1),dict(lookup=2),dict(short=31),dict(seek=1),dict(type=0),dict(create=False),
    dict(type=4,factor=1.23456789),dict(lite=True,gen=1,dmxc=True,opn=True),
    dict(lite=True,short=31),dict(lite=True,lookup=1,severity=50),dict(lite=True,severity=666),
]]
support=r'''
#include <vector>
#include <string>
#include <cstring>
#include <cstdint>
#include <cstdarg>
#include <cstdio>
#include <stdexcept>
#include <algorithm>
#include <iostream>
#include <iomanip>
using std::clamp;
std::vector<std::string> trace;
void Log(std::string s){trace.push_back(std::move(s));}
std::string Hex(const void* ptr,size_t n){static const char* digits="0123456789abcdef";auto p=(const uint8_t*)ptr;std::string s;for(size_t i=0;i<n;i++){s+=digits[p[i]>>4];s+=digits[p[i]&15];}return s;}
uint32_t Bits(float f){uint32_t b;std::memcpy(&b,&f,4);return b;}
struct FString{std::string value;FString(const char* s=""):value(s){}FString(std::string s):value(std::move(s)){}const char* GetChars()const{return value.c_str();}int Compare(const char* s)const{return value.compare(s);}};
constexpr int ZMUSIC_MSG_DEBUG=1,ZMUSIC_MSG_NOTIFY=10,ZMUSIC_MSG_WARNING=50,ZMUSIC_MSG_ERROR=100,ZMUSIC_MSG_FATAL=666,DMSG_SPAMMY=9,MIDI_NOTMIDI=0;
#define TEXTCOLOR_RED "\034R"
#define TEXTCOLOR_YELLOW "\034Y"
[[noreturn]]void I_FatalError(const char*,const char* msg){Log(std::string("fatal:")+msg);throw std::runtime_error(msg);}
void Printf(const char* format,...){char buffer[1024];va_list args;va_start(args,format);vsnprintf(buffer,sizeof(buffer),format,args);va_end(args);std::string s=buffer,color="plain";if(s.size()>=2&&s[0]==28){color=s[1]=='R'?"red":"yellow";s.erase(0,2);}Log("print:"+color+":"+s);}
void DPrintf(int,const char*,const char* msg){Log(std::string("debug:")+msg+"\n");}
int nomusic=0;float relative_volume=1;
void I_InitSoundFonts(){Log("soundfonts:init");}
struct CVar{int kind;void Callback(){if(kind==0)Log("volume:"+std::to_string(nomusic)+":"+std::to_string(Bits(relative_volume)));else if(kind==1)Log("enabled:"+std::to_string(nomusic));else Log("midi:"+std::to_string(nomusic));}}volume{0},enabled{1},device{2};
CVar *snd_musicvolume=&volume,*mus_enabled=&enabled,*snd_mididevice=&device;
constexpr int zmusic_relative_volume=5;void ChangeMusicSetting(int,void*,float v){Log("relative:"+std::to_string(Bits(v)));}
FString strv;FString NicePath(const char* p){Log(std::string("nice:")+p);return FString(std::string("/nice/")+p);}
struct ZMusicCustomReader{int id;};ZMusicCustomReader customReader{11};
bool sfinfo=true,sfopen=true,sffile=true;
struct FSoundFontReader{ZMusicCustomReader* open_interface(const char* f){Log(std::string("sf:file:")+f);return sffile?&customReader:nullptr;}
    void AddPath(const char* p){Log(std::string("sf:path:")+p);}void close(){Log("sf:close");}}fontReader;
struct SoundFontInfo{FString mFilename{"fonts/font.sf2"};}fontInfo;
struct{SoundFontInfo* FindSoundFont(const char* n,int t){Log(std::string("sf:find:")+n+":"+std::to_string(t));return sfinfo?&fontInfo:nullptr;}
    void* OpenSoundFont(const char* n,int t){Log(std::string("sf:open:")+n+":"+std::to_string(t));return sfopen?&fontReader:nullptr;}}sfmanager;
struct ZMusicCallbacks{void(*MessageFunc)(int,const char*);const char*(*NicePath)(const char*);const char*(*PathForSoundfont)(const char*,int);void*(*OpenSoundFont)(const char*,int);
    ZMusicCustomReader*(*SF_OpenFile)(void*,const char*);void(*SF_AddToSearchPath)(void*,const char*);void(*SF_Close)(void*);};
ZMusicCallbacks callbacks{};void ZMusic_SetCallbacks(ZMusicCallbacks* cb){callbacks=*cb;Log("callbacks");}
struct FileData{std::vector<uint8_t> content;size_t size()const{return content.size();}const void* data()const{return content.data();}const uint8_t* bytes()const{return content.data();}};
int genMode=0,extraBytes=0,midiLookup=0,readCount=32,seekResult=0,midiType=1;bool hasDmxc=false,hasDmx=false,hasOpn=false,canCreate=true;
namespace FileSys{enum{ns_global=0,ns_music=1};}using namespace FileSys;
FileData Gen(){FileData d;if(genMode==2){d.content.resize(10);return d;}d.content.resize(6308+extraBytes);for(unsigned i=0;i<d.content.size();i++)d.content[i]=i%251;std::memcpy(d.content.data(),genMode==3?"BADxxxxx":"#OPL_II#",8);return d;}
FileData Midi(){FileData d;d.content.resize(64);for(int i=0;i<64;i++)d.content[i]=i;return d;}
struct FileReader{enum{SeekCur=1};int pos=0;FileReader()=default;FileReader(const FileReader&)=delete;FileReader(FileReader&&)=default;
    ~FileReader(){Log("reader:close");}int Read(void* out,int n){Log("reader:read:"+std::to_string(n));int count=std::min(readCount,n);auto d=Midi();std::memcpy(out,d.bytes()+pos,count);pos+=count;return count;}
    int Seek(int offset,int){Log("reader:seek:"+std::to_string(offset));if(!seekResult)pos+=offset;return seekResult;}
    FileData Read(){Log("reader:remaining");auto d=Midi();d.content.erase(d.content.begin(),d.content.begin()+pos);pos=64;return d;}};
struct FileSystem{int CheckNumForName(const char* name,int ns){Log(std::string("check:")+(ns==ns_music?"music:":"global:")+name);if(ns==ns_music)return midiLookup==0?4:-1;
        if(!std::strcmp(name,"GENMIDI"))return genMode?0:-1;if(!std::strcmp(name,"DMXGUSC"))return hasDmxc?1:-1;return hasDmx?2:-1;}
    int CheckNumForFullName(const char* name){Log(std::string("full:")+name);return !std::strcmp(name,"xg.wopn")?(hasOpn?3:-1):(midiLookup==1?4:-1);}
    FileData ReadFile(int id){Log("file:"+std::to_string(id));if(id==0)return Gen();FileData d;d.content=id==3?std::vector<uint8_t>{3,4,5}:std::vector<uint8_t>{1,2};return d;}
    FileReader OpenFileReader(int id){Log("reader:open:"+std::to_string(id));return FileReader();}}fileSystem;
void ZMusic_SetGenMidi(const void* p){Log("bank:gen:"+Hex(p,6300));}void ZMusic_SetWgOpn(const void* p,uint32_t n){Log("bank:opn:"+Hex(p,n));}void ZMusic_SetDmxGus(const void* p,uint32_t n){Log("bank:dmx:"+Hex(p,n));}
struct{FString name{"song"};}mus_playing;
struct MidiSource{int id;};using ZMusic_MidiSource=MidiSource*;MidiSource midiSource{21};
int ZMusic_IdentifyMIDIType(const void* p,int n){Log("identify:"+Hex(p,n));return midiType;}
ZMusic_MidiSource ZMusic_CreateMIDISource(const void* p,size_t n,int type){Log("create:"+std::to_string(type)+":"+Hex(p,n));return canCreate?&midiSource:nullptr;}
const char* ZMusic_GetLastError(){Log("last-error");return "backend failed";}
'''
support+='\n'.join('\n'.join(native[a-1:b]) for a,b in [(98,120),(123,127),(129,133),(135,138),(140,143),(145,148),(150,153)])
support+='\n#ifndef ZMUSIC_LITE\n'+'\n'.join('\n'.join(native[a-1:b]) for a,b in [(163,177),(179,188),(190,200)])+'\n#endif\n'
support+='\n'.join('\n'.join(native[a-1:b]) for a,b in [(210,237),(246,251),(258,262),(301,339)])
support+=r'''
int main(int argc,char** argv){int which=argc>1?std::stoi(argv[1]):0;std::string nice,path,error;bool hasPath=false;int custom=-1,midi=-1;
'''
blocks=[]
for i,c in enumerate(cases):
    code=[f'if(which=={i}){{genMode={c["gen"]};extraBytes={c["extra"]};hasDmxc={int(c["dmxc"])};hasDmx={int(c["dmx"])};hasOpn={int(c["opn"])};midiLookup={c["lookup"]};readCount={c["short"]};seekResult={c["seek"]};midiType={c["type"]};canCreate={int(c["create"])};',
          f'sfinfo={int(c["sfinfo"])};sfopen={int(c["sfopen"])};sffile={int(c["sffile"])};',
          f'try{{I_InitMusic({c["state"]});callbacks.MessageFunc({c["severity"]},"hello");nice=callbacks.NicePath("~bank");auto p=callbacks.PathForSoundfont("font",7);hasPath=p!=nullptr;if(p)path=p;',
          'auto reader=callbacks.OpenSoundFont("font",7);if(reader){callbacks.SF_AddToSearchPath(reader,"patches");auto r=callbacks.SF_OpenFile(reader,"patch.pat");custom=r?r->id:-1;callbacks.SF_Close(reader);}',
          f'I_SetRelativeVolume({float(c["relative"])}f);I_SetMusicVolume({float(c["factor"])});auto source=GetMIDISource({json.dumps(c["filename"])});midi=source?source->id:-1;',
          '}catch(const std::exception& e){error=e.what();}}']
    blocks.append('\n'.join(code))
support+='\n'.join(blocks)+r'''
std::cout<<"{\"trace\":[";for(unsigned i=0;i<trace.size();i++){if(i)std::cout<<',';std::string s=trace[i];std::cout<<'"';for(char c:s){if(c=='\n')std::cout<<"\\n";else if(c=='"'||c=='\\')std::cout<<'\\'<<c;else std::cout<<c;}std::cout<<'"';}
std::cout<<"],\"state\":["<<nomusic<<','<<Bits(relative_volume)<<','<<custom<<','<<midi<<','<<bool(callbacks.MessageFunc)<<"],\"nice\":"<<std::quoted(nice)<<",\"path\":";if(hasPath)std::cout<<std::quoted(path);else std::cout<<"null";std::cout<<",\"error\":"<<std::quoted(error)<<'}';}
'''
with tempfile.TemporaryDirectory(prefix='hcde1415-') as directory:
    cpp=Path(directory)/'reference.cpp';cpp.write_text(support)
    path=cpp.as_posix();linux='/mnt/'+path[0].lower()+path[2:]
    binaries={False:linux.removesuffix('.cpp')+'-full',True:linux.removesuffix('.cpp')+'-lite'}
    for lite,executable in binaries.items():
        define='-DZMUSIC_LITE' if lite else ''
        subprocess.run(['bash','-lc',f"g++ -std=c++17 -O2 -ffp-contract=off {define} '{linux}' -o '{executable}'"],check=True)
    expected=[]
    for i,c in enumerate(cases):
        result=subprocess.run(['bash','-lc',f"'{binaries[c['lite']]}' {i}"],capture_output=True,text=True,check=True)
        expected.append(json.loads(result.stdout))
    target=repo/'csharp/tests/HCDE.Client.Tests/Fixtures/music-init1415-native.json'
    target.write_text(json.dumps(dict(cases=cases,expected=expected),indent=2)+'\n')
    print(f'Wrote {len(cases)} extracted-native full/lite music cases with callback, bank, volume and reader traces')
