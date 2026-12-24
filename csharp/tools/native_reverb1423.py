#!/usr/bin/env python3
"""Extract reverb lookup/parser/list functions with native preset and field declarations."""
import json
from pathlib import Path
import re
import subprocess
import tempfile
from generate_reverb_catalog1423 import catalog_spec

repo=Path(__file__).resolve().parents[2]
text=(repo/'src/common/audio/sound/s_environment.cpp').read_text();native=text.splitlines()
header=(repo/'src/common/audio/sound/i_soundinternal.h').read_text()
soundheader=(repo/'src/common/audio/sound/s_soundinternal.h').read_text()
fields,_,_=catalog_spec()
def definition(name,a,b,values):
    return [name,str(a),str(b),'{']+[v for key,value in values for v in (key,str(value))]+['}']
def env(name='Custom',a=2,b=3,index=0,extra=()):
    return definition(name,a,b,[('Environment',index)]+list(extra))
all_values=[]
for i,f in enumerate(fields):
    value=12 if i==0 else ('True' if i%2 else 'False') if f['kind']=='Flag' else f['min']-100 if f['kind']=='Integer' else f['max']/1000+100
    all_values.append((f['name'],value))
defaults=dict(tokens=[],manual=[],unload=True,detail=False,names=['off','DSP WATER','missing',None,'Custom','Same'],ids=[-1,0,1,2,255,256,515,65535,65536])
cases=[defaults|c for c in [
    dict(detail=True),dict(tokens=env()),dict(tokens=env(index=25)),dict(tokens=definition('Clamped',3,4,all_values)),
    dict(tokens=env(extra=[('bDecayTimeScale','False'),('bReflectionsScale','True')])),
    dict(tokens=env('First')+env('Second',index=3)),dict(tokens=env('Blocked',0,1)),
    dict(tokens=env('A',0,2)+env('B',1,255)+env('C',1,1)),
    dict(tokens=env('Same',2,0)+env('Same',1,0)),dict(tokens=definition('Missing',2,3,[('Room',-1000)])),
    dict(tokens=env(index=-1)),dict(tokens=env(index=26)),dict(tokens=env(extra=[('bogus','1')])),
    dict(tokens=env(extra=[('bDecayTimeScale','maybe')])),dict(tokens=['Broken','2','3','[']),
    dict(tokens=['Short']),dict(tokens=env('Good')+definition('Bad',1,2,[('Room',0)])),
    dict(tokens=env(extra=[('Environment',25),('EnvironmentSize',3.25)])),dict(tokens=env('Wrapped',0,65537)),
    dict(manual=[['First',2],['Second',2]]),dict(manual=[['Blocked',65535]]),
    dict(manual=[['Low',2],['High',65534]],tokens=env()),dict(tokens=env(),unload=False),
    dict(tokens=env('Zero',0,0)),dict(tokens=env(extra=[('bEchoTimeScale','True'),('bEchoTimeScale','False')])),
    dict(tokens=env(extra=[('EnvironmentSize',-10),('Room',100),('ReflectionsPanX',-3000)])),
]]
support=r'''
#include <string>
#include <vector>
#include <iostream>
#include <cstring>
#include <cstdint>
#include <cstdarg>
#include <cstdio>
#include <cstdlib>
#include <strings.h>
#include <stdexcept>
#include <algorithm>
#define stricmp strcasecmp
#define countof(x) (sizeof(x)/sizeof((x)[0]))
std::vector<std::string> trace;void Log(std::string s){trace.push_back(s);}
uint32_t Bits(float f){uint32_t n;memcpy(&n,&f,4);return n;}
char* copystring(const char* s){auto p=(char*)std::malloc(strlen(s)+1);strcpy(p,s);return p;}
void FreeName(char* s){Log(std::string("free:")+s);std::free(s);}
#define free FreeName
template<class T>T clamp(T value,T low,T high){return value<low?low:value>high?high:value;}
class FScanner{public:std::vector<std::string> tokens;unsigned pos=0;std::string current;const char* String="";int Number=0;double Float=0;
 [[noreturn]]void ScriptError(const char* format,...){char buffer[2048];va_list args;va_start(args,format);vsnprintf(buffer,sizeof(buffer),format,args);va_end(args);Log(std::string("error:")+buffer);throw std::runtime_error(buffer);}
 void Next(){if(pos==tokens.size())ScriptError("Unexpected end of tokens.");current=tokens[pos++];String=current.c_str();}
 bool GetString(){if(pos==tokens.size()){Log("eof");return false;}Next();Log("token:"+current);return true;}
 void MustGetString(){Next();Log("must:"+current);}void MustGetStringName(const char* name){MustGetString();if(current!=name)ScriptError("Expected %s.",name);}
 void MustGetNumber(){Next();Log("int:"+current);try{Number=std::stoi(current);}catch(...){ScriptError("Invalid integer token.");}}
 void MustGetFloat(){Next();Log("float:"+current);try{Float=std::stod(current);}catch(...){ScriptError("Invalid float token.");}}
 int MustMatchString(const char** names){for(int i=0;names[i];i++)if(!strcasecmp(names[i],String)){Log("match:"+current+":"+std::to_string(i));return i;}ScriptError("Unknown token %s.",String);}};
'''
props=re.search(r'struct REVERB_PROPERTIES\s*\{.*?\};',header,re.S).group(0)
container=re.search(r'struct ReverbContainer\s*\{.*?\};',header,re.S).group(0)
container=container.replace('\n};','\n ~ReverbContainer(){Log("delete:"+std::to_string(ID));}\n};')
field_decl=re.search(r'struct FReverbField\s*\{.*?\};',soundheader,re.S).group(0)
support+='\n'+props+'\n'+container+'\n'+field_decl+'\n'
support+=text[text.index('FReverbField ReverbFields[]'):text.index('ReverbContainer *S_FindEnvironment')]
ranges=[(494,510),(512,521),(523,550),(552,652),(654,675)]
support+='\n'.join('\n'.join(native[a-1:b]) for a,b in ranges)
support+=r'''
std::string Quote(const std::string& s){std::string r="\"";for(auto c:s){if(c=='\n')r+="\\n";else if(c=='\\'||c=='"'){r+='\\';r+=c;}else r+=c;}return r+'"';}
std::string Snapshot(bool detail){std::string out="[";bool first=true;for(auto p=Environments;p;p=p->Next){if(!first)out+=',';first=false;
 out+='['+Quote(p->Name)+','+std::to_string(p->ID)+','+std::to_string(p->Builtin)+','+std::to_string(p->SoftwareWater)+','+std::to_string(p->Properties.Instance)+','+std::to_string(p->Properties.Flags)+',';
 if(p->Builtin&&!detail)out+="null";else{out+='[';bool firstValue=true;for(auto& f:ReverbFields){if(!f.Float&&!f.Int)continue;if(!firstValue)out+=',';firstValue=false;out+=f.Float?std::to_string(Bits(p->Properties.*f.Float)):std::to_string(p->Properties.*f.Int);}out+=']';}out+=']';}return out+']';}
int main(int argc,char** args){int which=std::stoi(args[1]);bool detail=false,unload=true;std::string error,before,after;FScanner scanner;std::vector<std::string> nameQueries;std::vector<int> idQueries;std::vector<int> foundNames,foundIds;
'''
for i,c in enumerate(cases):
    q=json.dumps
    support+=f'if(which=={i}){{detail={int(c["detail"])};unload={int(c["unload"])};scanner.tokens={{'+','.join(q(s) for s in c['tokens'])+'};'
    support+='nameQueries={'+','.join(q(s) for s in c['names'] if s is not None)+'};idQueries={'+','.join(str(s) for s in c['ids'])+'};'
    for name,id in c['manual']:
        support+=f'{{auto p=new ReverbContainer{{nullptr,copystring({q(name)}),uint16_t({id}),false,false,Off.Properties,false}};S_AddEnvironment(p);}}'
    support+='try{S_ReadReverbDef(scanner);}catch(const std::exception& e){error=e.what();}before=Snapshot(detail);'
    for name in c['names']:
        support+=f'{{auto p=S_FindEnvironment({q(name) if name is not None else "(const char*)nullptr"});foundNames.push_back(p?p->ID:-1);}}'
    support+='for(auto id:idQueries){auto p=S_FindEnvironment(id);foundIds.push_back(p?p->ID:-1);}if(unload)S_UnloadReverbDef();after=Snapshot(detail);}\n'
support+=r'''
std::cout<<"{\"trace\":[";for(unsigned i=0;i<trace.size();i++){if(i)std::cout<<',';std::cout<<Quote(trace[i]);}
std::cout<<"],\"before\":"<<before<<",\"after\":"<<after<<",\"names\":[";for(unsigned i=0;i<foundNames.size();i++){if(i)std::cout<<',';std::cout<<foundNames[i];}
std::cout<<"],\"ids\":[";for(unsigned i=0;i<foundIds.size();i++){if(i)std::cout<<',';std::cout<<foundIds[i];}
std::cout<<"],\"defaults\":[";for(int i=0;i<26;i++){if(i)std::cout<<',';std::cout<<DefaultEnvironments[i]->ID;}std::cout<<"],\"error\":"<<Quote(error)<<'}';}
'''
with tempfile.TemporaryDirectory(prefix='hcde1423-') as directory:
    cpp=Path(directory)/'reference.cpp';cpp.write_text(support)
    path=cpp.as_posix();linux='/mnt/'+path[0].lower()+path[2:];exe=linux.removesuffix('.cpp')
    subprocess.run(['bash','-lc',f"g++ -std=c++17 -O2 '{linux}' -o '{exe}'"],check=True)
    expected=[]
    for i in range(len(cases)):
        result=subprocess.run(['bash','-lc',f"'{exe}' {i}"],capture_output=True,text=True,check=True)
        expected.append(json.loads(result.stdout))
    target=repo/'csharp/tests/HCDE.Client.Tests/Fixtures/reverb1423-native.json'
    target.write_text(json.dumps(dict(cases=cases,expected=expected),indent=2)+'\n')
    print(f'Wrote {len(cases)} extracted-native reverb parser/list cases including all preset data')
