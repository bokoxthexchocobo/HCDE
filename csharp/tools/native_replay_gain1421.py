#!/usr/bin/env python3
"""Extract replay-gain orchestration/config bodies with deterministic decode/analyzer adapters."""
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
support=support.replace('#include <stdexcept>','#include <stdexcept>\n#include <cmath>\n#include <cstdlib>')
support=support.replace('bool IsEmpty()const', 'FString& operator<<(const char* p){s+=p;return *this;}bool IsEmpty()const')
support=support.replace('FString name,LastSong;', 'FString name,LastSong,hash;')
support=support.replace('template<class T>struct TArray:std::vector<T>{', 'template<class T>struct TArray:std::vector<T>{TArray()=default;TArray(int n,bool):std::vector<T>(n){}unsigned Reserve(int n){unsigned old=this->size();this->resize(old+n);return old;}')
support=support.replace('struct FileReader{std::string id;', 'struct FileReader{std::string id;bool isOpen()const{return !id.empty();}int64_t GetLength(){Log("reader:length:"+id);return fileLength;}')
start=support.index('bool ZMusic_FillStream(')
end=support.index('\nvoid S_StopMusic',start)
support=support[:start]+r'''
int blocks=2,fillCalls=0;
bool ZMusic_FillStream(void* song,void* output,int length){Log("decode:fill:"+std::to_string((uintptr_t)song)+":"+std::to_string(length));if(fillCalls++>=blocks)return false;
 float floats[]={-1.f,0.5f,0.25f,-0.125f};int16_t ints[]={-32768,16384,8192,-4096};
 auto src=streamInfo.mSampleType==SampleType_Float32?(uint8_t*)floats:(uint8_t*)ints;int size=streamInfo.mSampleType==SampleType_Float32?sizeof(floats):sizeof(ints);
 for(int i=0;i<length;i++)((uint8_t*)output)[i]=src[i%size];return true;}
''' + support[end:]
support=support.replace('void ZMusic_Close(void* song){Log("song:close:"+std::to_string((uintptr_t)song)+":"+std::to_string((uintptr_t)mus_playing.handle));MaybeFail("close");}', 'void ZMusic_Close(void* song){Log("decode:close:"+std::to_string((uintptr_t)song));}')
support+=r'''
float AmplitudeTodB(float amplitude){return 20.f*log10f(amplitude);}float dBToAmplitude(float db){return powf(10.f,db/20.f);}
template<class K,class V>struct TMap{struct Pair{K Key;V Value;};std::vector<Pair> values;
 void Insert(K key,V value){for(auto& p:values)if(p.Key.s==key.s){p.Value=value;return;}values.push_back({key,value});}
 V* CheckKey(K key){for(auto& p:values)if(p.Key.s==key.s)return &p.Value;return nullptr;}
 struct Iterator{TMap& map;unsigned pos=0;Iterator(TMap& m):map(m){}bool NextPair(Pair*& p){if(pos==map.values.size())return false;p=&map.values[pos++];return true;}};};
TMap<FString,float> gainMap;
std::string appPath="/data";FString M_GetAppDataPath(bool create){Log("appdata:"+std::to_string(create));return appPath;}
bool readSection=true,writeSection=true;std::vector<std::pair<std::string,std::string>> settings;
struct FConfigFile{unsigned pos=0;FConfigFile(const char* p){Log(std::string("config:open:")+p);}~FConfigFile(){Log("config:close");}
 bool SetSection(const char* s,bool create=false){Log(std::string("config:section:")+s+":"+std::to_string(create));return create?writeSection:readSection;}
 bool NextInSection(const char*& key,const char*& value){Log("config:next");if(pos==settings.size())return false;key=settings[pos].first.c_str();value=settings[pos++].second.c_str();return true;}
 void SetValueForKey(const char* key,const char* value){Log(std::string("config:set:")+key+"="+value);}void WriteConfigFile(){Log("config:write");}};
struct ZMusicCustomReader{std::string file;};std::vector<ZMusicCustomReader*> readers;
ZMusicCustomReader* GetMusicReader(FileReader& file){Log("wrap:"+file.id);auto r=new ZMusicCustomReader{file.id};file.id.clear();readers.push_back(r);return r;}
std::string cacheKey="KEY";enum EMidiDevice{MDEV_DEFAULT=-1};
FString ReplayGainHash(ZMusicCustomReader*,int length,int device,const char* args){Log("key:41:"+std::to_string(length)+":"+std::to_string(device)+":"+args);return cacheKey;}
bool mus_calcgain=true,canOpen=true;
void* ZMusic_OpenSong(ZMusicCustomReader* reader,EMidiDevice device,const char* args){Log("decode:open:41:"+std::to_string(device)+":"+args);auto it=std::find(readers.begin(),readers.end(),reader);if(it!=readers.end())readers.erase(it);delete reader;return canOpen?(void*)2:nullptr;}
constexpr int GAIN_ANALYSIS_OK=1;int initStatus=1,analyzeStatus=1;float titleGain=6;
struct GainAnalyzer{GainAnalyzer(){Log("analyzer:create");}~GainAnalyzer(){Log("analyzer:close");}
 int InitGainAnalysis(int rate){Log("analyzer:init:"+std::to_string(rate));return initStatus;}
 int AnalyzeSamples(const float* left,const float* right,unsigned count,int channels){std::string text="analyzer:samples:"+std::to_string(channels)+":";for(unsigned i=0;i<count;i++)text+=std::to_string(Bits(left[i]))+",";text+=':';if(right)for(unsigned i=0;i<count;i++)text+=std::to_string(Bits(right[i]))+",";Log(text);return analyzeStatus;}
 float GetTitleGain(){Log("analyzer:gain");return titleGain;}};
struct Arguments{std::vector<std::string> values;int argc()const{return values.size();}const char* operator[](int i)const{return values[i].c_str();}}argv;
#define CCMD(name) void cmd_##name()
'''
ranges=[(515,531),(533,551),(553,572),(574,689)]
support+='\n'.join('\n'.join(native[a-1:b]) for a,b in ranges)
defaults=dict(replay=True,read=True,hash='KEY',calculate=True,open=True,start=True,buffer=16,sample=2,channels=1,rate=44100,
              blocks=2,init=1,analyze=1,gain=6,settings=[],seed=[],readsection=True,writesection=True,
              path='/data',op='check',repeat=False,handle=True,currenthash='old-hash',args=['setreplaygain','6'])
cases=[defaults|c for c in [
    {},dict(sample=1),dict(sample=1,channels=0),dict(channels=0),dict(replay=False),dict(read=False),
    dict(hash=''),dict(settings=[['KEY','-6']]),dict(calculate=False),dict(open=False),dict(start=False),dict(buffer=0),
    dict(init=0),dict(analyze=0),dict(sample=0),dict(blocks=0),dict(rate=1,buffer=1024,channels=0,blocks=10),
    dict(repeat=True),dict(gain=12),dict(settings=[['A','1.25junk'],['A','-2'],['HEX','0x1.8p+1']],op='read'),
    dict(readsection=False,op='read'),dict(op='save',seed=[['FIRST',1.25],['SECOND',-2]],path='/data/'),
    dict(op='save',writesection=False,seed=[['KEY',1]]),dict(op='command'),dict(op='command',args=['setreplaygain','20']),
    dict(op='command',args=['setreplaygain','-40']),dict(op='command',args=['setreplaygain','0x1.8p+1junk']),
    dict(op='command',args=['setreplaygain']),dict(op='command',handle=False),dict(op='command',currenthash=''),
    dict(op='command',args=['setreplaygain','bad']),dict(op='command',args=['setreplaygain','-0']),
]]
support+=r'''
std::string Quote(const std::string& s){std::string r="\"";for(auto c:s){if(c=='\n')r+="\\n";else if(c=='\\'||c=='"'){r+='\\';r+=c;}else r+=c;}return r+'"';}
int main(int argc,char** args){int which=std::stoi(args[1]);
'''
for i,c in enumerate(cases):
    q=json.dumps
    support+=f'if(which=={i}){{mus_usereplaygain={int(c["replay"])};external=true;readOpen={int(c["read"])};cacheKey={q(c["hash"])};mus_calcgain={int(c["calculate"])};canOpen={int(c["open"])};canStart={int(c["start"])};'
    support+=f'streamInfo={{{c["buffer"]},{c["rate"]},SampleType({c["sample"]}),ChannelConfig({c["channels"]})}};blocks={c["blocks"]};initStatus={c["init"]};analyzeStatus={c["analyze"]};titleGain={float(c["gain"])}f;'
    support+=f'readSection={int(c["readsection"])};writeSection={int(c["writesection"])};appPath={q(c["path"])};mus_playing.handle={"(void*)1" if c["handle"] else "nullptr"};mus_playing.hash={q(c["currenthash"])};mus_playing.musicVolume=0.75f;'
    support+='argv.values={'+','.join(q(s) for s in c['args'])+'};'
    for key,value in c['settings']: support+=f'settings.push_back({{{q(key)},{q(value)}}});'
    for key,value in c['seed']: support+=f'gainMap.Insert({q(key)},{float(value)}f);'
    if c['op']=='check':
        support+='CheckReplayGain("music",MDEV_DEFAULT,"font");'
        if c['repeat']: support+='CheckReplayGain("music",MDEV_DEFAULT,"font");'
    elif c['op']=='read': support+='ReadGains();ReadGains();SaveGains();'
    elif c['op']=='save': support+='SaveGains();'
    else: support+='cmd_setreplaygain();'
    support+='}\n'
support+=r'''
std::cout<<"{\"trace\":[";for(unsigned i=0;i<trace.size();i++){if(i)std::cout<<',';std::cout<<Quote(trace[i]);}
std::cout<<"],\"volume\":"<<Bits(mus_playing.musicVolume)<<",\"hash\":"<<Quote(mus_playing.hash.s)<<",\"cache\":[";
for(unsigned i=0;i<gainMap.values.size();i++){if(i)std::cout<<',';auto& p=gainMap.values[i];std::cout<<'['<<Quote(p.Key.s)<<','<<Quote(std::to_string(p.Value))<<']';}std::cout<<"]}";
for(auto r:readers)delete r;}
'''
with tempfile.TemporaryDirectory(prefix='hcde1421-') as directory:
    cpp=Path(directory)/'reference.cpp';cpp.write_text(support)
    path=cpp.as_posix();linux='/mnt/'+path[0].lower()+path[2:];exe=linux.removesuffix('.cpp')
    subprocess.run(['bash','-lc',f"g++ -std=c++17 -O2 -ffp-contract=off '{linux}' -o '{exe}'"],check=True)
    expected=[]
    for i in range(len(cases)):
        result=subprocess.run(['bash','-lc',f"'{exe}' {i}"],capture_output=True,text=True,check=True)
        expected.append(json.loads(result.stdout))
    target=repo/'csharp/tests/HCDE.Client.Tests/Fixtures/replay-gain1421-native.json'
    target.write_text(json.dumps(dict(cases=cases,expected=expected),indent=2)+'\n')
    print(f'Wrote {len(cases)} extracted-native replay-gain control/PCM/config cases')
