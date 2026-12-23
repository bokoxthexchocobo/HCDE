#!/usr/bin/env python3
"""Extract screen-job lifecycle/dispatch with explicit VM, GC, renderer and sound adapters."""
import json
from pathlib import Path
import subprocess
import tempfile

repo=Path(__file__).resolve().parents[2]
native=(repo/'src/common/cutscenes/screenjob.cpp').read_text().splitlines()
ranges=[(54,65),(73,91),(99,106),(114,121),(129,134),(142,148),(150,160),(168,172),
        (174,188),(197,228),(236,252),(260,276),(284,300),(308,333),(335,340),(363,375)]
defaults=dict(function='Build.Scene',video='',sound='',resid=-1,fps=0,flags=3,binding='',keydown=False,
              named=5,resolved=9,valid=1,validate=True,event=True,tick=True,frame=True,wipe=True,wipevalue=0,
              nested=True,twice=True,startcallback=True,failure='',badreturn=0,badimplicit=0,badtype=False,missingclass=False,useString=False)
cases=[defaults|c for c in [
    {},dict(function='',video='clip',sound='named',fps=24,keydown=True,binding='ToGgLeCoNsOlE'),
    dict(function='',video='clip',sound='missing',resid=42,named=-1,keydown=True,binding='ScReEnShOt',wipe=False),
    dict(function='',video='clip',sound='zero',named=0),dict(function='',video='clip',startcallback=False),
    dict(function='NoNe',video='ignored',keydown=True,binding='toggleconsole'),dict(function=''),
    dict(valid=0),dict(validate=False),dict(failure='build'),dict(failure='validate'),dict(failure='start'),
    dict(failure='event'),dict(failure='tick'),dict(event=False,tick=False,frame=False),dict(badreturn=1),
    dict(missingclass=True),dict(badtype=True),dict(function='Build.Missing'),dict(badimplicit=1),
    dict(video='ignored',sound='ignored',keydown=True,binding='ordinary',wipevalue=-7,nested=False),
    dict(useString=True),
]]
support=r'''
#include <vector>
#include <map>
#include <memory>
#include <string>
#include <variant>
#include <functional>
#include <stdexcept>
#include <cstring>
#include <cstdint>
#include <cstdarg>
#include <cstdio>
#include <iostream>
#include <iomanip>
#include <strings.h>
std::vector<std::string> trace;
void Log(std::string s){trace.push_back(std::move(s));}
struct FString{std::string value;FString(const char* s=""):value(s){}bool IsNotEmpty()const{return !value.empty();}const char* GetChars()const{return value.c_str();}int CompareNoCase(const char* s)const{return strcasecmp(value.c_str(),s);}};
template<class T>struct Array:std::vector<T>{unsigned Size()const{return this->size();}};
struct DObject;struct FInputEvent;
struct VMValue{std::variant<DObject*,bool,int,const FString*,FInputEvent*,double> value;
    VMValue(DObject* v):value(v){}VMValue(bool v):value(v){}VMValue(int v):value(v){}VMValue(const FString* v):value(v){}VMValue(FInputEvent* v):value(v){}VMValue(double v):value(v){}};
struct PType{std::string name;};PType pointerType{"runnerptr"},otherType{"other"};
struct Proto{Array<int> ReturnTypes;Array<PType*> ArgumentTypes;};
struct VMFunction{std::string name;struct Proto* Proto;int ImplicitArgs=0;std::function<int(const std::vector<VMValue>&)> invoke;};
struct DObject{int id;VMFunction *OnEvent=nullptr,*OnTick=nullptr,*RunFrame=nullptr,*Validate=nullptr;void Destroy(){Log("destroy:"+std::to_string(id));}};
struct event_t{int type,data1,data2,data3;};constexpr int EV_KeyDown=1;
struct FInputEvent{int type,key,data2,data3;FInputEvent(event_t* e):type(e->type),key(e->data1),data2(e->data2),data3(e->data3){Log("event:convert");}};
std::string Encode(const VMValue& v){
    switch(v.value.index()){
    case 0:return "obj:"+std::to_string(std::get<DObject*>(v.value)->id);
    case 1:return std::string("bool:")+(std::get<bool>(v.value)?"1":"0");
    case 2:return "int:"+std::to_string(std::get<int>(v.value));
    case 3:return "str:"+std::get<const FString*>(v.value)->value;
    case 4:{auto e=std::get<FInputEvent*>(v.value);return "event:"+std::to_string(e->type)+","+std::to_string(e->key)+","+std::to_string(e->data2)+","+std::to_string(e->data3);}
    default:{double d=std::get<double>(v.value);uint64_t bits;std::memcpy(&bits,&d,8);return "float:"+std::to_string(bits);}}
}
struct VMReturn{int* output;VMReturn(int* p):output(p){}};
void VMCall(VMFunction* func,VMValue* params,int n,VMReturn* ret,int count){std::vector<VMValue> values(params,params+n);std::string row="call:"+func->name;for(auto& v:values)row+='|'+Encode(v);Log(row);int value=func->invoke(values);if(count)*ret->output=value;}
struct FName{std::string value;FName(const char* s,size_t n,bool):value(s,n){}FName(const char* s,bool):value(s){}};
std::map<std::string,VMFunction*> functions;std::vector<std::unique_ptr<DObject>> objects;int nextId=0;
bool missingClass=false,hasEvent=true,hasTick=true,hasFrame=true,hasValidate=true;
struct PClass{static PClass* FindClass(const char*);static VMFunction* FindFunction(FName,FName);DObject* CreateNew();}runnerClass;
PClass* PClass::FindClass(const char* name){Log(std::string("class:")+name);return missingClass?nullptr:&runnerClass;}
VMFunction* PClass::FindFunction(FName cls,FName name){auto key=cls.value+'.'+name.value;Log("function:"+key);auto it=functions.find(key);return it==functions.end()?nullptr:it->second;}
DObject* PClass::CreateNew(){auto obj=std::make_unique<DObject>();obj->id=++nextId;Log("create:"+std::to_string(obj->id));
    obj->OnEvent=hasEvent?functions["virtual.OnEvent"]:nullptr;obj->OnTick=hasTick?functions["virtual.OnTick"]:nullptr;obj->RunFrame=hasFrame?functions["virtual.RunFrame"]:nullptr;obj->Validate=hasValidate?functions["virtual.Validate"]:nullptr;
    auto p=obj.get();objects.push_back(std::move(obj));return p;}
PType* NewPointer(PClass*){Log("pointer:new");return &pointerType;}
using CompletionFunc=std::function<void(bool)>;
struct{DObject* runner=nullptr;PClass* runnerclass=nullptr;PType* runnerclasstype=nullptr;CompletionFunc completion;}cutscene;
std::vector<std::function<void()>> markers;
namespace GC{void AddMarkerFunc(std::function<void()> f){Log("marker:add");markers.push_back(f);}void Mark(DObject* p){Log("mark:"+std::to_string(p?p->id:0));}void WriteBarrier(DObject* p){Log("barrier:"+std::to_string(p->id));}}
[[noreturn]]void I_Error(const char* format,...){char out[512];va_list args;va_start(args,format);vsnprintf(out,sizeof(out),format,args);va_end(args);throw std::runtime_error(out);}
[[noreturn]]void I_FatalError(const char* s){throw std::runtime_error(s);}
int depth=0;struct Drawer{void ClearScreen(){Log("clear");}}drawer;Drawer* twod=&drawer;
struct ScaleOverrider{ScaleOverrider(Drawer*){depth++;Log("scale:enter");}~ScaleOverrider(){depth--;Log("scale:exit");}};
struct FSoundID{int id;int index(){return id;}};const FSoundID INVALID_SOUND{-1};
bool operator==(FSoundID a,FSoundID b){return a.id==b.id;}
int namedResult=5,resolvedResult=9;
struct SoundEngine{FSoundID FindSound(const char* s){Log(std::string("sound:name:")+s);return {namedResult};}FSoundID FindSoundByResID(int id){Log("sound:res:"+std::to_string(id));return {id<0?-1:resolvedResult};}}sounds;SoundEngine* soundEngine=&sounds;
struct CutsceneDef{FString video,function,soundName;int soundID=-1,framespersec=0;int GetSound();void Create(DObject*);};
std::string binding;struct{FString GetBinding(int key){Log("binding:"+std::to_string(key));return binding.c_str();}}Bindings;
void C_ToggleConsole(){Log("toggle");}void C_DoCommand(const char* s){Log(std::string("command:")+s);}
double I_GetTimeFrac(){Log("timefrac");return 0.375;}void I_ResetFrameTime(){Log("resetframe");}
struct{std::function<void(int)> StartCutscene;}sysCallbacks;constexpr int SJ_BLOCKUI=1;
VMFunction* canWipe=nullptr;
VMFunction* FindCanWipe(){Log("wipe:find");return canWipe;}
#define IFVIRTUALPTRNAME(obj,base,name) if(auto func=(obj)->name)
#define IFVM(cls,name) if(auto func=FindCanWipe())
static int ticks=0;VMFunction* LookupFunction(const char*,bool=true);DObject* CreateRunner(bool=true,int=0);
'''
support+='\n'.join('\n'.join(native[a-1:b]) for a,b in ranges[:13])
support+='\nbool StartCutscene(CutsceneDef&,int,const CompletionFunc&);\n'
support+='\n'.join('\n'.join(native[a-1:b]) for a,b in ranges[13:])
support+=r'''
std::vector<std::unique_ptr<Proto>> protos;std::vector<std::unique_ptr<VMFunction>> methods;
void Add(std::string name,int returns,int implicit,int args,std::function<int(const std::vector<VMValue>&)> invoke,bool other=false){
    auto p=std::make_unique<Proto>();p->ReturnTypes.resize(returns);p->ArgumentTypes.resize(args,other?&otherType:&pointerType);
    auto f=std::make_unique<VMFunction>();f->name=name;f->Proto=p.get();f->ImplicitArgs=implicit;f->invoke=invoke;functions[name]=f.get();protos.push_back(std::move(p));methods.push_back(std::move(f));}
int main(int argc,char** argv){int which=argc>1?std::stoi(argv[1]):0;bool started=false,event=false,tick=false,wipe=false;int completions=0;std::string error;
'''
blocks=[]
for i,c in enumerate(cases):
    code=[f'if(which=={i}){{missingClass={int(c["missingclass"])};hasEvent={int(c["event"])};hasTick={int(c["tick"])};hasFrame={int(c["frame"])};hasValidate={int(c["validate"])};',
          f'namedResult={c["named"]};resolvedResult={c["resolved"]};binding={json.dumps(c["binding"])};',
          'Add("ScreenJobRunner.Init",1,1,4,[](auto&){return 0;});Add("ScreenJobRunner.AddGenericVideo",1,1,4,[](auto&){return 0;});',
          f'Add("Build.Scene",{c["badreturn"]},{c["badimplicit"]},1,[](auto&){{'+('throw std::runtime_error("build failed");' if c['failure']=='build' else '')+'return 0;},'+str(c['badtype']).lower()+');']
    for name,key,result in [('OnEvent','event',3),('OnTick','tick',-2),('RunFrame','frame',0),('Validate','validate',c['valid'])]:
        fail='throw std::runtime_error("'+key+' failed");' if c['failure']==key else ''
        code.append(f'Add("virtual.{name}",1,1,1,[](auto&){{{fail}return {result};}});')
    code.append(f'Add("global.CanWipe",1,1,1,[](auto&){{return {c["wipevalue"]};}});canWipe='+('functions["global.CanWipe"]' if c['wipe'] else 'nullptr')+';')
    if c['startcallback']:
        code.append('sysCallbacks.StartCutscene=[](int flags){Log("start:"+std::to_string(flags));'+('throw std::runtime_error("start failed");' if c['failure']=='start' else '')+'};')
    code += ['try{Job_Init();'+('Job_Init();' if c['twice'] else ''),
             f'CutsceneDef def;def.function={json.dumps(c["function"])};def.video={json.dumps(c["video"])};def.soundName={json.dumps(c["sound"])};def.soundID={c["resid"]};def.framespersec={c["fps"]};',
             f'started=StartCutscene({json.dumps(c["function"]) if c["useString"] else "def"},{c["flags"]},[&](bool value){{completions++;Log(std::string("complete:")+(value?"1":"0"));'+('EndScreenJob();' if c['nested'] else '')+'});',
             'for(auto& mark:markers)mark();',f'event_t input{{{1 if c["keydown"] else 0},7,8,9}};event=ScreenJobResponder(&input);tick=ScreenJobTick();ScreenJobDraw();wipe=CanWipe();EndScreenJob();EndScreenJob();for(auto& mark:markers)mark();',
             '}catch(const std::exception& e){error=e.what();}}']
    blocks.append('\n'.join(code))
support+='\n'.join(blocks)+r'''
std::cout<<"{\"trace\":[";for(unsigned i=0;i<trace.size();i++){if(i)std::cout<<',';std::cout<<std::quoted(trace[i]);}
std::cout<<"],\"state\":["<<started<<','<<event<<','<<tick<<','<<wipe<<','<<completions<<','<<ticks<<','<<depth<<','<<(cutscene.runner!=nullptr)<<','<<bool(cutscene.completion)<<','<<markers.size()<<"],\"error\":"<<std::quoted(error)<<'}';}
'''
with tempfile.TemporaryDirectory(prefix='hcde1414-') as directory:
    cpp=Path(directory)/'reference.cpp';cpp.write_text(support)
    path=cpp.as_posix();linux='/mnt/'+path[0].lower()+path[2:];executable=linux.removesuffix('.cpp')
    subprocess.run(['bash','-lc',f"g++ -std=c++17 -O2 -ffp-contract=off '{linux}' -o '{executable}'"],check=True)
    expected=[]
    for i in range(len(cases)):
        result=subprocess.run(['bash','-lc',f"'{executable}' {i}"],capture_output=True,text=True,check=True)
        expected.append(json.loads(result.stdout))
    target=repo/'csharp/tests/HCDE.Client.Tests/Fixtures/screen-job1414-native.json'
    target.write_text(json.dumps(dict(cases=cases,expected=expected),indent=2)+'\n')
    print(f'Wrote {len(cases)} extracted-native screen-job lifecycle/error/reentrancy traces; native LOC 219')
