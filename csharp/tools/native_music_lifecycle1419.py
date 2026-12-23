#!/usr/bin/env python3
"""Extract music lookup/playlist/lifecycle bodies with the prior native stream integration."""
import ast
import json
from pathlib import Path
import subprocess
import tempfile

repo=Path(__file__).resolve().parents[2]
native=(repo/'src/common/audio/music/music.cpp').read_text().splitlines()
tree=ast.parse((repo/'csharp/tools/native_music_streams1418.py').read_text())
support=next(n.value.value for n in tree.body if isinstance(n,ast.Assign)
             and any(isinstance(t,ast.Name) and t.id=='support' for t in n.targets) and isinstance(n.value,ast.Constant))
support=support.replace('#include <algorithm>','#include <algorithm>\n#include <stdexcept>')
failure=r'''
std::string failure;bool thrown=false,runtimeFailure=true;
void MaybeFail(const char* stage){if(!thrown&&failure==stage){thrown=true;if(runtimeFailure)throw std::runtime_error(std::string("backend:")+stage);throw std::logic_error(std::string("logic:")+stage);}}
struct FString{std::string s;FString()=default;FString(const char* p):s(p){}FString(std::string p):s(p){}
 bool IsEmpty()const{return s.empty();}bool IsNotEmpty()const{return !s.empty();}const char* GetChars()const{return s.c_str();}};
'''
support=support.replace('struct SoundStream{',failure+'\nstruct SoundStream{')
support=support.replace('void Stop(){Log("stop:"+std::to_string(id));}', 'void Stop(){Log("stop:"+std::to_string(id));MaybeFail("streamstop");}')
support=support.replace('bool isfloat=false;float musicVolume=1;', 'bool isfloat=false;float musicVolume=1;FString name,LastSong;int baseorder=0;bool loop=false;')
support=support.replace('void ZMusic_Stop(void* song){Log("song:stop:"+std::to_string((uintptr_t)song));}', 'void ZMusic_Stop(void* song){Log("song:stop:"+std::to_string((uintptr_t)song));MaybeFail("songstop");}')
support=support.replace('void ZMusic_Resume(void* song){Log("song:resume:"+std::to_string((uintptr_t)song));}', 'void ZMusic_Resume(void* song){Log("song:resume:"+std::to_string((uintptr_t)song));MaybeFail("resume");}')
support=support.replace('void S_StopMusic(bool force){Log("music:stop:"+std::to_string(force));}', 'void S_StopMusic(bool force);')
support=support.replace('auto snd_musicvolume=&volume;', 'float currentVolume=1;struct VolumeCVar{CVar* operator->(){return &volume;}operator float()const{return currentVolume;}}snd_musicvolume;')
support+=r'''
bool external=false,readOpen=true;int findResult=-1,fallback=4;int64_t fileLength=64;int nomusic=0;bool mus_enabled=true;
bool FileExists(const char* name){Log(std::string("exists:")+name);return external;}
struct FileReader{std::string id;FileReader()=default;explicit FileReader(std::string s):id(s){}
 FileReader(const FileReader&)=delete;FileReader(FileReader&& f):id(std::move(f.id)){f.id.clear();}FileReader& operator=(FileReader&& f){id=std::move(f.id);f.id.clear();return *this;}
 ~FileReader(){if(!id.empty())Log("file:close:"+id);}bool OpenFile(const char* name){Log(std::string("file:open:")+name);if(readOpen)id=std::string("external:")+name;return readOpen;}};
namespace FileSys{enum{ns_music=1};}
struct FileSystem{int CheckNumForName(const char* name,int){Log(std::string("lump:check:")+name);return fallback;}
 int64_t FileLength(int lump){Log("lump:length:"+std::to_string(lump));return fileLength;}
 FileReader ReopenFileReader(int lump){Log("lump:reopen:"+std::to_string(lump));return FileReader(readOpen?"lump:"+std::to_string(lump):"");}}fileSystem;
int DefaultFindMusic(const char*){return -1;}int FindMusic(const char* name){Log(std::string("find:")+name);return findResult;}
FString Lookup(const char* name,int& order){return name;}
struct MusicCallbacks{FString(*LookupFileName)(const char*,int&);int(*FindMusic)(const char*);};MusicCallbacks mus_cb{nullptr,DefaultFindMusic};
struct Playlist{std::vector<std::string> songs;int pos=0;int GetNumSongs(){Log("playlist:count");MaybeFail("count");return songs.size();}
 int GetPosition(){Log("playlist:position");return pos;}const char* GetSong(int p){Log("playlist:song:"+std::to_string(p));return p>=0&&p<int(songs.size())?songs[p].c_str():nullptr;}
 int Advance(){pos=songs.empty()?0:(pos+1)%songs.size();Log("playlist:next:"+std::to_string(pos));return pos;}
 int Backup(){pos=songs.empty()?0:(pos+int(songs.size())-1)%songs.size();Log("playlist:back:"+std::to_string(pos));return pos;}
 void Clear(){Log("playlist:clear");songs.clear();pos=0;}}PlayList;
std::vector<std::string> playable;bool isPlaying=false,isMidi=true;
bool S_ChangeMusic(const char* name,int order=0,bool looping=true,bool force=false){Log(std::string("change:")+(name?name:"(null)")+":"+std::to_string(order)+":"+std::to_string(looping)+":"+std::to_string(force));MaybeFail("change");return name&&std::find(playable.begin(),playable.end(),name)!=playable.end();}
void ZMusic_Update(void* song){Log("song:update:"+std::to_string((uintptr_t)song));MaybeFail("update");}
bool ZMusic_IsPlaying(void* song){Log("song:playing:"+std::to_string((uintptr_t)song));MaybeFail("playing");return isPlaying;}
bool ZMusic_IsMIDI(void* song){Log("song:midi:"+std::to_string((uintptr_t)song));MaybeFail("midi");return isMidi;}
void ZMusic_Close(void* song){Log("song:close:"+std::to_string((uintptr_t)song)+":"+std::to_string((uintptr_t)mus_playing.handle));MaybeFail("close");}
void Printf(const char* format,...){char buffer[2048];va_list args;va_start(args,format);vsnprintf(buffer,sizeof(buffer),format,args);va_end(args);Log(std::string("print:")+buffer);}
void S_ActivatePlayList(bool);
'''
reader_ranges=[(164,182),(184,193),(195,205),(208,241),(244,264),(267,270),(272,279),(288,312),(322,330),(339,347),(385,394)]
ranges=[(100,123),(125,141),(143,147),(149,152),(355,377),(405,421),(430,433),(842,855),(864,874),(882,897),(905,935)]
support+='\n'.join('\n'.join(native[a-1:b]) for a,b in reader_ranges+ranges)
defaults=dict(external=False,read=True,callback=True,find=-1,fallback=4,length=64,enabled=True,nomusic=0,
              volume=1,name='old',last='remember',order=7,loop=True,handle=True,stream=True,paused=True,
              songs=['bad','good','last'],position=0,playable=['good'],playing=False,midi=True,
              op='stop',force=True,back=False,failure='',runtime=True)
cases=[defaults|c for c in [
    {},dict(force=False),dict(force=False,songs=[]),dict(name=''),dict(handle=False),
    dict(op='restart'),dict(op='restart',volume=0),dict(op='restart',last=''),dict(op='restart',enabled=False),
    dict(op='midi',playing=True),dict(op='midi',midi=False),dict(op='midi',playing=False),
    dict(op='update',playing=True),dict(op='update'),dict(op='update',songs=[]),
    dict(op='activate'),dict(op='activate',back=True,playable=['last']),dict(op='activate',playable=[]),
    dict(op='start'),dict(external=True),dict(external=True,read=False),dict(callback=False),
    dict(find=8),dict(find=-2),dict(fallback=-1),dict(length=0),dict(read=False),dict(nomusic=2),
    dict(failure='resume'),dict(failure='streamstop'),dict(failure='songstop'),dict(failure='close'),
    dict(failure='streamstop',runtime=False),dict(op='update',failure='update'),
    dict(op='restart',failure='change'),dict(force=False,failure='count'),
]]
support+=r'''
std::string Quote(const std::string& s){std::string r="\"";for(auto c:s){if(c=='\n')r+="\\n";else if(c=='\\'||c=='"'){r+='\\';r+=c;}else r+=c;}return r+'"';}
int main(int argc,char** argv){int which=std::stoi(argv[1]);bool exists=false,nullExists=false,startResult=false;int enabled=0,beforeOrder=0,afterOrder=0;std::string opened,error,beforeName,afterName;bool beforeHas=false,afterHas=false;
'''
for i,c in enumerate(cases):
    q=json.dumps
    support+=f'if(which=={i}){{external={int(c["external"])};readOpen={int(c["read"])};findResult={c["find"]};fallback={c["fallback"]};fileLength={c["length"]};mus_enabled={int(c["enabled"])};nomusic={c["nomusic"]};currentVolume={float(c["volume"])}f;'
    support+=f'mus_playing.name={q(c["name"])};mus_playing.LastSong={q(c["last"])};mus_playing.baseorder={c["order"]};mus_playing.loop={int(c["loop"])};mus_playing.handle={"(void*)1" if c["handle"] else "nullptr"};isPlaying={int(c["playing"])};isMidi={int(c["midi"])};'
    support+='PlayList.songs={'+','.join(q(x) for x in c['songs'])+f'}};PlayList.pos={c["position"]};playable={{'+','.join(q(x) for x in c['playable'])+'};'
    support+=f'{{MusicCallbacks cb{{Lookup,{"FindMusic" if c["callback"] else "nullptr"}}};S_SetMusicCallbacks(&cb);}}'
    support+='enabled=MusicEnabled();nullExists=MusicExists(nullptr);exists=MusicExists("probe");{auto r=OpenMusic("probe");opened=r.id;}'
    support+='streamInfo={16,44100,SampleType_Float32,ChannelConfig_Stereo};'
    if c['stream']: support+='S_CreateStream();'
    if c['paused']: support+='S_PauseMusic();'
    support+='{{const char* name;beforeOrder=S_GetMusic(&name);beforeHas=name!=nullptr;if(name)beforeName=name;}}'
    support+=f'failure={q(c["failure"])};runtimeFailure={int(c["runtime"])};try{{'
    support+=dict(stop=f'S_StopMusic({int(c["force"])});',restart='S_RestartMusic();',midi='S_MIDIDeviceChanged(12);',update='S_UpdateMusic();',activate=f'S_ActivatePlayList({int(c["back"])});',start='startResult=S_StartMusic("good");')[c['op']]
    support+='}catch(const std::exception& e){error=e.what();}{const char* name;afterOrder=S_GetMusic(&name);afterHas=name!=nullptr;if(name)afterName=name;}}\n'
support+=r'''
std::cout<<"{\"trace\":[";for(unsigned i=0;i<trace.size();i++){if(i)std::cout<<',';std::cout<<Quote(trace[i]);}
std::cout<<"],\"enabled\":"<<enabled<<",\"exists\":["<<(nullExists?"true":"false")<<','<<(exists?"true":"false")<<"],\"opened\":"<<Quote(opened)
 <<",\"before\":["<<(beforeHas?Quote(beforeName):"null")<<','<<beforeOrder<<"],\"after\":["<<(afterHas?Quote(afterName):"null")<<','<<afterOrder
 <<"],\"state\":["<<Quote(mus_playing.name.s)<<','<<Quote(mus_playing.LastSong.s)<<','<<mus_playing.baseorder<<','<<mus_playing.loop<<','<<(uintptr_t)mus_playing.handle<<','<<MusicPaused<<','<<bool(musicStream)<<','<<PlayList.pos<<','<<PlayList.songs.size()
 <<"],\"started\":"<<(startResult?"true":"false")<<",\"error\":"<<Quote(error)<<'}';}
'''
with tempfile.TemporaryDirectory(prefix='hcde1419-') as directory:
    cpp=Path(directory)/'reference.cpp';cpp.write_text(support)
    path=cpp.as_posix();linux='/mnt/'+path[0].lower()+path[2:];exe=linux.removesuffix('.cpp')
    subprocess.run(['bash','-lc',f"g++ -std=c++17 -O2 -ffp-contract=off '{linux}' -o '{exe}'"],check=True)
    expected=[]
    for i in range(len(cases)):
        result=subprocess.run(['bash','-lc',f"'{exe}' {i}"],capture_output=True,text=True,check=True)
        expected.append(json.loads(result.stdout))
    target=repo/'csharp/tests/HCDE.Client.Tests/Fixtures/music-lifecycle1419-native.json'
    target.write_text(json.dumps(dict(cases=cases,expected=expected),indent=2)+'\n')
    print(f'Wrote {len(cases)} extracted-native music lookup and playlist lifecycle cases')
