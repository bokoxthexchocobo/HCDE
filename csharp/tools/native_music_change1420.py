#!/usr/bin/env python3
"""Extract song switching and console controls with previous native lifecycle/stream integration."""
import ast
import json
from pathlib import Path
import subprocess
import tempfile

repo=Path(__file__).resolve().parents[2]
native=(repo/'src/common/audio/music/music.cpp').read_text().splitlines()
previous=repo/'csharp/tools/native_music_lifecycle1419.py'
nodes=[]
for node in ast.parse(previous.read_text()).body:
    if isinstance(node,ast.Assign) and any(isinstance(t,ast.Name) and t.id=='defaults' for t in node.targets): break
    nodes.append(node)
namespace={'__file__':str(previous)}
exec(compile(ast.Module(nodes,type_ignores=[]),str(previous),'exec'),namespace)
support=namespace['support']
start=support.index('bool S_ChangeMusic(const char* name,int order=0')
end=support.index('\nvoid ZMusic_Update',start)
support=support[:start]+'bool S_ChangeMusic(const char*,int order=0,bool looping=true,bool force=false);'+support[end:]
support=support.replace('#include <stdexcept>','#include <stdexcept>\n#include <strings.h>\n#include <cstdlib>')
support=support.replace('bool IsEmpty()const', 'int CompareNoCase(const char* p)const{return strcasecmp(s.c_str(),p);}bool IsEmpty()const')
support=support.replace('struct FileReader{std::string id;', '''bool disableAfterRead=false;
struct FileReader{std::string id;enum{SeekSet=0};bool isOpen()const{return !id.empty();}
 int Read(){Log("reader:all:"+id);return 32;}int Seek(int offset,int origin){Log("reader:seek:"+id+":"+std::to_string(offset)+":"+std::to_string(origin));if(disableAfterRead)mus_enabled=false;return 0;}''')
support=support.replace('FString Lookup(const char* name,int& order){return name;}', '''std::string mappedName;bool mapName=false;int orderDelta=0;
FString Lookup(const char* name,int& order){Log(std::string("lookup:")+(name?name:"(null)")+":"+std::to_string(order));order+=orderDelta;return mapName?mappedName:std::string(name?name:"");}''')
support+=r'''
enum EMidiDevice{MDEV_DEFAULT=-1};using zmusic_bool=bool;
bool actualLoop=true,canSubsong=true,canOpenSong=true;
bool ZMusic_IsLooping(void* song){Log("song:looping:"+std::to_string((uintptr_t)song));return actualLoop;}
bool ZMusic_SetSubsong(void* song,int order){Log("song:subsong:"+std::to_string((uintptr_t)song)+":"+std::to_string(order));return canSubsong;}
struct MidiDeviceSetting{int device=4;FString args{"bank.sf2"};};
template<class T>struct Map{std::string label;bool present=false;T value;T* CheckKey(int id){Log("map:"+label+":"+std::to_string(id));return present?&value:nullptr;}};
Map<MidiDeviceSetting> MidiDevices{"device",false,{}};Map<int> ModPlayers{"mod",false,3};Map<float> MusicVolumes{"volume",false,0.25f};int preferred=7;auto mod_preferred_player=&preferred;int snd_mididevice=-5;
void CheckReplayGain(const char* name,EMidiDevice device,const char* args){Log(std::string("replay:")+name+":"+std::to_string(device)+":"+args);mus_playing.musicVolume=1.5f;}
struct ZMusicCustomReader{std::string file;};ZMusicCustomReader* GetMusicReader(FileReader& reader){Log("wrap:"+reader.id);auto result=new ZMusicCustomReader{reader.id};reader.id.clear();return result;}
constexpr int zmusic_mod_preferredplayer=9;void ChangeMusicSettingInt(int,void* song,int player,int* scratch){Log("setting:"+std::to_string((uintptr_t)song)+":"+std::to_string(player));*scratch=player;}
void* ZMusic_OpenSong(ZMusicCustomReader* reader,EMidiDevice device,const char* args){Log("open:42:"+std::to_string(device)+":"+args);Log("file:close:"+reader->file);delete reader;return canOpenSong?(void*)2:nullptr;}
struct Arguments{std::vector<std::string> values;int argc()const{return values.size();}const char* operator[](int i)const{return values[i].c_str();}}argv;
#define CCMD(name) void cmd_##name()
'''
ranges=[(691,834),(943,969),(977,982)]
support+='\n'.join('\n'.join(native[a-1:b]) for a,b in ranges)
defaults=dict(enabled=True,nomusic=0,songs=[],lookup=False,mapped=None,delta=0,request='new',order=3,loop=False,force=False,
              name='old',last='remember',base=7,oldloop=True,handle=True,stream=True,paused=True,playing=False,subsong=True,
              external=True,read=True,find=4,fallback=4,length=64,callback=True,volume=1,disable=False,
              device=False,mod=False,override=False,open=True,start=True,create=True,error='backend failed',
              op='change',args=['changemus'])
cases=[defaults|c for c in [
    {},dict(enabled=False),dict(nomusic=1),dict(songs=['x']),dict(songs=['x'],force=True),
    dict(lookup=True,mapped='mapped',delta=2),dict(request=None),dict(request=''),
    dict(request='OLD',order=7,loop=True,playing=True),dict(request='old',order=4,loop=True),
    dict(request='old',order=4,loop=True,subsong=False),dict(request='old',order=7,loop=True),
    dict(request='old',order=7,loop=True,start=False),dict(request='file://new'),dict(request='FILE://new'),
    dict(external=False),dict(external=False,find=-1,fallback=-1),dict(read=False),dict(external=False,length=0),
    dict(volume=0),dict(disable=True),dict(device=True,mod=True,override=True),dict(override=True),
    dict(open=False),dict(open=False,error=None),dict(start=False),dict(handle=False,name=''),
    dict(request='old',loop=False),dict(callback=False,external=False),dict(create=False),
    dict(op='command',args=['changemus','new',' +3junk']),dict(op='command'),dict(op='command',name=''),
    dict(op='command',enabled=False),dict(op='stop'),dict(lookup=True,mapped=''),
    dict(lookup=True,mapped='new',request=None),dict(request='file://'),
]]
support+=r'''
std::string Quote(const std::string& s){std::string r="\"";for(auto c:s){if(c=='\n')r+="\\n";else if(c=='\\'||c=='"'){r+='\\';r+=c;}else r+=c;}return r+'"';}
int main(int argc,char** args){int which=std::stoi(args[1]);bool result=false,hasResult=false;
'''
for i,c in enumerate(cases):
    q=json.dumps
    support+=f'if(which=={i}){{mus_enabled={int(c["enabled"])};nomusic={c["nomusic"]};external={int(c["external"])};readOpen={int(c["read"])};findResult={c["find"]};fallback={c["fallback"]};fileLength={c["length"]};currentVolume={float(c["volume"])}f;'
    support+=f'mus_playing.name={q(c["name"])};mus_playing.LastSong={q(c["last"])};mus_playing.baseorder={c["base"]};mus_playing.loop={int(c["oldloop"])};mus_playing.handle={"(void*)1" if c["handle"] else "nullptr"};mus_playing.musicVolume=0.75f;relative_volume=1.25f;saved_relative_volume=0.5f;'
    support+=f'actualLoop={int(c["oldloop"])};isPlaying={int(c["playing"])};canSubsong={int(c["subsong"])};canOpenSong={int(c["open"])};canStart={int(c["start"])};canCreate={int(c["create"])};disableAfterRead={int(c["disable"])};'
    support+=f'error={q(c["error"] or "")};nullError={int(c["error"] is None)};mapName={int(c["mapped"] is not None)};mappedName={q(c["mapped"] or "")};orderDelta={c["delta"]};'
    support+=f'MidiDevices.present={int(c["device"])};ModPlayers.present={int(c["mod"])};MusicVolumes.present={int(c["override"])};'
    support+='PlayList.songs={'+','.join(q(s) for s in c['songs'])+'};argv.values={'+','.join(q(s) for s in c['args'])+'};'
    support+=f'{{MusicCallbacks cb{{{"Lookup" if c["lookup"] else "nullptr"},{"FindMusic" if c["callback"] else "nullptr"}}};S_SetMusicCallbacks(&cb);}}streamInfo={{16,44100,SampleType_Float32,ChannelConfig_Stereo}};'
    if c['stream']: support+='S_CreateStream();'
    if c['paused']: support+='S_PauseMusic();'
    if c['op']=='change': support+=f'hasResult=true;result=S_ChangeMusic({q(c["request"]) if c["request"] is not None else "nullptr"},{c["order"]},{int(c["loop"])},{int(c["force"])});'
    elif c['op']=='command': support+='cmd_changemus();'
    else: support+='cmd_stopmus();'
    support+='}\n'
support+=r'''
std::cout<<"{\"trace\":[";for(unsigned i=0;i<trace.size();i++){if(i)std::cout<<',';std::cout<<Quote(trace[i]);}
std::cout<<"],\"result\":"<<(hasResult?(result?"true":"false"):"null")<<",\"state\":["<<Quote(mus_playing.name.s)<<','<<Quote(mus_playing.LastSong.s)<<','<<mus_playing.baseorder<<','<<mus_playing.loop<<','<<(uintptr_t)mus_playing.handle<<','<<MusicPaused<<','<<bool(musicStream)<<','<<Bits(mus_playing.musicVolume)<<','<<Bits(relative_volume)<<','<<Bits(saved_relative_volume)<<','<<PlayList.songs.size()<<"]}";}
'''
with tempfile.TemporaryDirectory(prefix='hcde1420-') as directory:
    cpp=Path(directory)/'reference.cpp';cpp.write_text(support)
    path=cpp.as_posix();linux='/mnt/'+path[0].lower()+path[2:];exe=linux.removesuffix('.cpp')
    subprocess.run(['bash','-lc',f"g++ -std=c++17 -O2 -ffp-contract=off '{linux}' -o '{exe}'"],check=True)
    expected=[]
    for i in range(len(cases)):
        result=subprocess.run(['bash','-lc',f"'{exe}' {i}"],capture_output=True,text=True,check=True)
        expected.append(json.loads(result.stdout))
    target=repo/'csharp/tests/HCDE.Client.Tests/Fixtures/music-change1420-native.json'
    target.write_text(json.dumps(dict(cases=cases,expected=expected),indent=2)+'\n')
    print(f'Wrote {len(cases)} extracted-native music change and command cases')
