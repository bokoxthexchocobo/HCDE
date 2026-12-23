#!/usr/bin/env python3
"""Compile native manager bodies with the previous reader bodies and traced engine callees."""
import ast
import json
from pathlib import Path
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[2]
native = (repo/'src/common/audio/music/i_soundfont.cpp').read_text().splitlines()
reader_script = ast.parse((repo/'csharp/tools/native_soundfont_readers1416.py').read_text())
# Reuse the prior native type adapter declarations, without executing its fixture generator.
support = next(n.value.value for n in reader_script.body if isinstance(n, ast.Assign)
               and any(isinstance(t, ast.Name) and t.id == 'support' for t in n.targets)
               and isinstance(n.value, ast.Constant))
support = support.replace('#include <strings.h>', '#include <strings.h>\n#include <map>')
support = support.replace('int CompareNoCase(const char* p)const', 'operator const char*()const{return s.c_str();}int CompareNoCase(const char* p)const')
start = support.index('struct FileReader')
end = support.index('struct FileSystem', start)
support = support[:start] + r'''
std::map<std::string,std::vector<unsigned char>> data;
bool catalogValid=true,readerValid=true;
struct FileReader{std::string id;bool opened=false;int pos=0;FileReader()=default;explicit FileReader(std::string name):id(name),opened(true){}
 FileReader(const FileReader&)=delete;FileReader(FileReader&& other):id(other.id),opened(other.opened),pos(other.pos){other.opened=false;}
 FileReader& operator=(FileReader&& other){Close();id=other.id;opened=other.opened;pos=other.pos;other.opened=false;return *this;}
 ~FileReader(){Close();}bool isOpen()const{return opened;}void Close(){if(opened){Log("file:close:"+id);opened=false;}}
 bool OpenFile(const char* p){Close();id=p;pos=0;Log("file:open:"+id);opened=data.count(id);return opened;}
 int Read(void* out,int count){Log("file:read:"+std::to_string(count));auto& bytes=data[id];int n=std::min(count,int(bytes.size())-pos);std::memcpy(out,bytes.data()+pos,n);pos+=n;return n;}
 void OpenMemory(const char* p,int n){id="memory";opened=true;Log("memory:"+Hex(p,n));}};
namespace FileSys{enum{READER_NEW=1,READERFLAG_SEEKABLE=1};}
struct FResourceFile{static FResourceFile* OpenResourceFile(const char* p,bool quiet=false){Log(std::string("archive:open:")+p+":"+(quiet?"1":"0"));return (quiet?catalogValid:readerValid)?new FResourceFile:nullptr;}
 ~FResourceFile(){Log("archive:close");}int EntryCount(){Log("archive:count");return entries.size();}
 int FindEntry(const char* p){Log(std::string("archive:find:")+p);auto i=std::find(entries.begin(),entries.end(),p);return i==entries.end()?-1:i-entries.begin();}
 FileReader GetEntryReader(int i,int,int){return FileReader("entry:"+std::to_string(i));}};
''' + support[end:]
support += r'''
enum{SF_SF2=1,SF_GUS=2,SF_WOPL=4,SF_WOPN=8,DMSG_SPAMMY=1,DMSG_NOTIFY=2};
void DPrintf(int level,const char* format,...){char buffer[2048];va_list args;va_start(args,format);vsnprintf(buffer,sizeof(buffer),format,args);va_end(args);Log(std::string(level==DMSG_SPAMMY?"spam:":"notify:")+buffer);}
#define SF_LOG(type,path) DPrintf(DMSG_SPAMMY,"SF." type ": %s\n",path)
#define GAMENAMELOWERCASE "hcde"
FString ExtractFileBase(const char* p,bool ext){std::string s=p;auto slash=s.find_last_of("/\\");s=slash==std::string::npos?s:s.substr(slash+1);if(s.size()>1&&s[1]==':')s=s.substr(2);auto dot=s.find_last_of('.');if(!ext&&dot!=std::string::npos)s.resize(dot);return s;}
std::map<std::string,std::string> nice;FString NicePath(const char* p){Log(std::string("nice:")+p);return nice.count(p)?nice[p]:std::string(p);}
bool FileExists(const char* p){Log(std::string("exists:")+p);return data.count(p);}
struct FSoundFontInfo{FString mName,mNameExt,mFilename;int type;};
std::vector<std::pair<std::string,std::string>> configEntries;bool configPresent=true,sectionPresent=true;unsigned configPos=0;
struct FConfigFile{bool SetSection(const char* s){Log(std::string("config:section:")+s);configPos=0;return sectionPresent;}
 bool NextInSection(const char*& key,const char*& value){Log("config:next");if(configPos==configEntries.size())return false;auto& p=configEntries[configPos++];key=p.first.c_str();value=p.second.c_str();return true;}}config;
FConfigFile* GetConfig(){Log("config:get");return configPresent?&config:nullptr;}
struct{FConfigFile*(*GetConfig)();}sysCallbacks{GetConfig};
namespace FileSys{struct Entry{std::string FilePath;bool isDirectory;};using FileList=std::vector<Entry>;std::map<std::string,FileList> directories;
 bool ScanDirectory(FileList& out,const char* dir,const char* mask,bool recursive){Log(std::string("scan:")+dir+":"+mask+":"+(recursive?"1":"0"));auto it=directories.find(dir);if(it==directories.end())return false;out=it->second;return true;}}
class FSoundFontManager{public:TArray<FSoundFontInfo> soundfonts;void ProcessOneFile(const char*);void CollectSoundfonts();const FSoundFontInfo* FindSoundFont(const char*,int)const;FSoundFontReader* OpenSoundFont(const char*,int);};FSoundFontManager sfmanager;
'''
reader_ranges=[(53,67),(75,95),(97,100),(108,123),(131,139),(148,152),(160,168),(170,178),(186,190),(192,195),(197,200),(202,215),(223,262),(265,270),(272,280),(288,296),(298,301),(303,311)]
manager_ranges=[(323,381),(389,430),(438,459),(467,527),(529,532)]
support += '\n'.join('\n'.join(native[a-1:b]) for a,b in reader_ranges+manager_ranges)

defaults=dict(files={},process=[],collect=0,callback=True,config=True,section=True,settings=[],directories={},
              catalog=True,archive=True,entries=['timidity.cfg','patch.pat'],find=[],open=[],nice={'$PROGDIR/soundfonts/hcde.sf2':'fallback.sf2'})
cases=[defaults | c for c in [
    dict(files={'a.sf2':'sf2','b.wopl':'wopl','c.wopn':'wopn','d.wopn':'wopn2','e.zip':'zip'},process=['a.sf2','b.wopl','c.wopn','d.wopn','e.zip'],find=[[None,15],['B',4],['C.WOPN',8],['missing',2],['a.sf2',0]],open=[['a',1],['b',4],['c',8],['e',2]]),
    dict(files={'one/Bank.sf2':'sf2','two/bank.zip':'zip'},process=['one/Bank.sf2','two/bank.zip'],find=[['BANK.SF2',1]]),
    dict(files={'short.sf2':'short','empty.sf2':'empty','bad.bin':'bad','p.wopl':'shortwopl'},process=['short.sf2','empty.sf2','bad.bin','p.wopl'],find=[['p',4]]),
    dict(files={'z.zip':'zip'},process=['z.zip'],entries=[]),
    dict(files={'z.zip':'zip'},process=['z.zip'],entries=['timidity.cfg']),
    dict(files={'z.zip':'zip'},process=['z.zip'],entries=['other','patch.pat']),
    dict(files={'z.zip':'zip'},process=['z.zip'],catalog=False),
    dict(files={'fallback.sf2':'sf2'},collect=1,callback=False),
    dict(files={'fallback.sf2':'sf2'},collect=1,config=False),
    dict(files={'fallback.sf2':'sf2'},collect=1,section=False),
    dict(files={'fallback.sf2':'sf2'},collect=1,settings=[['Ignore','x'],['pAtH',''],['Path','missing']]),
    dict(files={'dir/a.sf2':'sf2','dir/b.wopl':'wopl'},collect=2,settings=[['Other','unused'],['PATH','dir\\']],directories={'dir/':[{'path':'dir/sub','directory':True},{'path':'dir/a.sf2','directory':False},{'path':'dir/b.wopl','directory':False}]},find=[['no',15]]),
    dict(files={'old.sf2':'sf2','fallback.sf2':'sf2'},process=['old.sf2'],collect=1),
    dict(files={'fake.bin':'sf2'},open=[['fake.bin',1]]),
    dict(files={'z.zip':'zip'},open=[['z.zip',2]],entries=[]),
    dict(files={'z.zip':'zip','a.sf2':'sf2'},process=['a.sf2'],open=[['z.zip',3]],archive=False),
    dict(files={'custom.cfg':'bad'},open=[['custom.cfg',2]]),
    dict(files={'custom.CFG':'bad'},open=[['custom.CFG',0]],lumps=['custom.CFG']),
    dict(files={'.cfg':'bad'},open=[['.cfg',2],['',3],['x',0],[None,15]]),
    dict(files={'a.sf2':'sf2'},process=['a.sf2'],open=[['missing',1],['missing',0]]),
    dict(files={'b.wopl':'wopl'},process=['b.wopl'],open=[['b',4]],archive=False),
    dict(files={'z.cfg':'zip'},open=[['z.cfg',2]],archive=False),
    dict(collect=1,settings=[['Path','x']],nice={'x':'','$PROGDIR/soundfonts/hcde.sf2':'none.sf2'}),
    dict(files={'dir/a.sf2':'sf2','fallback.sf2':'sf2'},collect=1,settings=[['Path','x']],nice={'x':'dir\\','$PROGDIR/soundfonts/hcde.sf2':'fallback.sf2'},directories={'dir/':[{'path':'dir/a.sf2','directory':False}]}),
]]
def bytes_for(kind):
    return dict(sf2=b'RIFF1234sfbkLIST',wopl=b'WOPL3-BANK\0',wopn=b'WOPN2-BANK\0',wopn2=b'WOPN2-B2NK\0',zip=b'PKarchive',short=b'RIFF',empty=b'',bad=b'not a bank',shortwopl=b'WOPL3-BANK')[kind]
support += r'''
std::string Quote(const std::string& s){std::string r="\"";for(auto c:s){if(c=='\n')r+="\\n";else if(c=='\\'||c=='"'){r+='\\';r+=c;}else r+=c;}return r+'"';}
int main(int argc,char** argv){int which=std::stoi(argv[1]);std::vector<int> found;std::vector<std::string> opened;
'''
for i,c in enumerate(cases):
    q=json.dumps
    support+=f'if(which=={i}){{catalogValid={int(c["catalog"])};readerValid={int(c["archive"])};configPresent={int(c["config"])};sectionPresent={int(c["section"])};'
    support+=f'sysCallbacks.GetConfig={"GetConfig" if c["callback"] else "nullptr"};entries={{'+','.join(q(v) for v in c['entries'])+'};'
    support+='lumps={'+','.join(q(v) for v in c.get('lumps',[]))+'};'
    for name,kind in c['files'].items():
        support+=f'data[{q(name)}]={{'+','.join(map(str,bytes_for(kind)))+'};'
    for key,value in c['nice'].items(): support+=f'nice[{q(key)}]={q(value)};'
    for key,value in c['settings']: support+=f'configEntries.push_back({{{q(key)},{q(value)}}});'
    for directory,listing in c['directories'].items():
        support+=f'FileSys::directories[{q(directory)}]={{'+','.join('{'+q(e['path'])+','+str(int(e['directory']))+'}' for e in listing)+'};'
    for name in c['process']: support+=f'sfmanager.ProcessOneFile({q(name)});'
    for _ in range(c['collect']): support+='I_InitSoundFonts();'
    for name,allowed in c['find']:
        support+=f'{{auto p=sfmanager.FindSoundFont({q(name) if name is not None else "nullptr"},{allowed});found.push_back(p?int(p-sfmanager.soundfonts.data()):-1);}}'
    for name,allowed in c['open']:
        support+=f'{{auto p=sfmanager.OpenSoundFont({q(name) if name is not None else "nullptr"},{allowed});std::string kind="none";'
        support+='if(dynamic_cast<FSF2Reader*>(p)){kind="sf2";auto memory=p->OpenMainConfigFile();}else if(auto z=dynamic_cast<FZipPatReader*>(p)){kind=z->resf?"zip":"zip-invalid";}else if(dynamic_cast<FPatchSetReader*>(p))kind="patch";else if(dynamic_cast<FLumpPatchSetReader*>(p))kind="lump";opened.push_back(kind);delete p;}'
    support+='}\n'
# Expose only the native ZIP validity bit for harness observation.
support=support.replace('class FZipPatReader:public FSoundFontReader{FResourceFile* resf;', 'class FZipPatReader:public FSoundFontReader{public:FResourceFile* resf;bool isOk(){return resf!=nullptr;}')
support+=r'''
std::cout<<"{\"trace\":[";for(unsigned i=0;i<trace.size();i++){if(i)std::cout<<',';std::cout<<Quote(trace[i]);}
std::cout<<"],\"fonts\":[";for(unsigned i=0;i<sfmanager.soundfonts.size();i++){if(i)std::cout<<',';auto& f=sfmanager.soundfonts[i];std::cout<<'['<<Quote(f.mName.s)<<','<<Quote(f.mNameExt.s)<<','<<Quote(f.mFilename.s)<<','<<f.type<<']';}
std::cout<<"],\"found\":[";for(unsigned i=0;i<found.size();i++){if(i)std::cout<<',';std::cout<<found[i];}
std::cout<<"],\"opened\":[";for(unsigned i=0;i<opened.size();i++){if(i)std::cout<<',';std::cout<<Quote(opened[i]);}std::cout<<"]}";}
'''
with tempfile.TemporaryDirectory(prefix='hcde1417-') as directory:
    cpp=Path(directory)/'reference.cpp';cpp.write_text(support)
    path=cpp.as_posix();linux='/mnt/'+path[0].lower()+path[2:];exe=linux.removesuffix('.cpp')
    subprocess.run(['bash','-lc',f"g++ -std=c++17 -O2 -D_WIN32 '{linux}' -o '{exe}'"],check=True)
    expected=[]
    for i in range(len(cases)):
        result=subprocess.run(['bash','-lc',f"'{exe}' {i}"],capture_output=True,text=True,check=True)
        expected.append(json.loads(result.stdout))
    target=repo/'csharp/tests/HCDE.Client.Tests/Fixtures/soundfont-manager1417-native.json'
    target.write_text(json.dumps(dict(cases=cases,expected=expected),indent=2)+'\n')
    print(f'Wrote {len(cases)} extracted-native soundfont-manager cases with reader integration')
