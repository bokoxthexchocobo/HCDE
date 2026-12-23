#!/usr/bin/env python3
"""Extract all eighteen soundfont reader functions for Windows/POSIX trace fixtures."""
import json
from pathlib import Path
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[2]
native = (repo / 'src/common/audio/music/i_soundfont.cpp').read_text().splitlines()
ranges = [(53,67),(75,95),(97,100),(108,123),(131,139),(148,152),(160,168),(170,178),
          (186,190),(192,195),(197,200),(202,215),(223,262),(265,270),(272,280),(288,296),(298,301),(303,311)]
defaults = dict(windows=False,kind='sf2',filename='bank.sf2',paths=[],files=[],archive=True,entries=[],lumps=[],
                queries=[None,'bank.sf2','missing'],interface='bank.sf2')
cases = [defaults | c for c in [
    {}, dict(files=['bank.sf2']), dict(filename='Bank.sf2',files=['bank.sf2'],queries=['bank.sf2','other.sf2']),
    dict(paths=['','/absolute','A\\B','a/b/','last'],files=['bank.sf2']),
    dict(kind='zip',filename='patch.zip',entries=['timidity.cfg','patch.pat'],queries=[None,'patch.pat','missing'],interface='patch.pat'),
    dict(kind='zip',archive=False,files=['timidity.cfg','patch.pat'],queries=[None,'patch.pat'],interface='patch.pat'),
    dict(kind='zip',entries=[],files=['last/patch.pat','first/patch.pat','patch.pat'],paths=['first','last'],queries=['patch.pat'],interface='patch.pat'),
    dict(kind='zip',entries=['first/patch.pat'],paths=['first','last','FIRST'],queries=['patch.pat'],interface='missing'),
    dict(kind='zip',entries=['/absolute/patch.pat'],paths=['/absolute'],queries=['patch.pat','/absolute/patch.pat'],interface='/absolute/patch.pat'),
    dict(kind='patch',filename='cfg/timidity.cfg',files=['cfg/timidity.cfg','cfg/patch.pat'],queries=[None,'patch.pat'],interface='patch.pat'),
    dict(kind='patch',filename='timidity.cfg',files=['/usr/local/lib/timidity/timidity.cfg','/etc/timidity/timidity.cfg','/etc/timidity.cfg','/etc/patch.pat'],queries=[None,'patch.pat'],interface='patch.pat'),
    dict(kind='patch',filename='timidity.cfg',files=[],queries=[None,'patch.pat','/absolute.pat']),
    dict(kind='patch',filename='/missing.cfg',files=[],queries=[None,'patch.pat']),
    dict(kind='patch',filename='cfg\\timidity.cfg',files=['cfg\\timidity.cfg','cfg/patch.pat'],queries=[None,'patch.pat'],interface='patch.pat'),
    dict(kind='patch',filename='timidity.cfg',paths=['A','a','A/'],queries=['patch.pat']),
    dict(windows=True,kind='patch',filename='timidity.cfg',files=['C:/TIMIDITY/timidity.cfg','/TIMIDITY/timidity.cfg','P:/app/timidity.cfg','P:/app/patch.pat'],queries=[None,'patch.pat'],interface='patch.pat'),
    dict(windows=True,kind='patch',filename='C:missing.cfg',files=[],queries=[None,'patch.pat']),
    dict(windows=True,kind='patch',filename='timidity.cfg',paths=['A','a','A/'],queries=['patch.pat']),
    dict(windows=True,kind='patch',filename='timidity.cfg',files=['timidity.cfg','C:patch.pat','\\patch.pat'],queries=['C:patch.pat','\\patch.pat'],interface='C:patch.pat'),
    dict(kind='lump',filename='music/timidity.cfg',lumps=['music/timidity.cfg','music/patch.pat'],queries=[None,'patch.pat','/absolute.pat'],interface='patch.pat'),
    dict(kind='lump',filename='music\\timidity.cfg',lumps=['music\\timidity.cfg','music/patch.pat'],queries=[None,'patch.pat'],interface='patch.pat'),
    dict(kind='lump',filename='missing.cfg',queries=[None,'patch.pat']),
    dict(kind='lump',filename='music/timidity.cfg',paths=['','/absolute','first','last','FIRST/'],lumps=['music/timidity.cfg','music/last/patch.pat','music/FIRST/patch.pat'],queries=['patch.pat'],interface='patch.pat'),
    dict(windows=True,kind='lump',filename='music/timidity.cfg',lumps=['music/timidity.cfg'],queries=['C:patch.pat','\\patch.pat','/patch.pat'],interface='C:patch.pat'),
    dict(kind='zip',filename='patch.zip',paths=['first','last','first'],entries=['first/patch.pat','last/patch.pat'],queries=['patch.pat'],interface='patch.pat'),
    dict(kind='zip',filename='patch.zip',paths=['relative'],entries=['C:patch.pat'],queries=['C:patch.pat'],interface='C:patch.pat'),
]]
support = r'''
#include <string>
#include <vector>
#include <iostream>
#include <sstream>
#include <algorithm>
#include <cstring>
#include <cstdarg>
#include <cctype>
#include <strings.h>
#define stricmp strcasecmp
std::vector<std::string> trace,files,entries,lumps;bool validArchive=true;
void Log(std::string s){trace.push_back(s);}
std::string Hex(const char* p,int n){std::string s;const char* digits="0123456789abcdef";for(int i=0;i<n;i++){auto c=(unsigned char)p[i];s+=digits[c>>4];s+=digits[c&15];}return s;}
struct FString{std::string s;FString()=default;FString(const char* p):s(p){}FString(std::string p):s(p){}
 const char* GetChars()const{return s.c_str();}int Len()const{return s.size();}bool IsNotEmpty()const{return !s.empty();}char Back()const{return s.back();}
 int CompareNoCase(const char* p)const{return stricmp(s.c_str(),p);}FString& operator+=(char c){s+=c;return *this;}
 void Format(const char* f,const char* p){char buffer[2048];snprintf(buffer,sizeof(buffer),f,p);s=buffer;}
};FString operator+(const FString& a,const char* b){return a.s+b;}
struct FStringf:FString{FStringf(const char* f,const char* a,const char* b){char buffer[2048];snprintf(buffer,sizeof(buffer),f,a,b);s=buffer;}};
template<class T>struct TArray:std::vector<T>{int Size()const{return this->size();}void Delete(int i){this->erase(this->begin()+i);}void Push(T v){this->push_back(v);}};
bool IsAbsPath(const char* p){if(*p=='/')return true;
#ifdef _WIN32
 if(*p=='\\'||(std::isalpha((unsigned char)*p)&&p[1]==':'))return true;
#endif
 return false;}
void FixPathSeperator(FString& p){std::replace(p.s.begin(),p.s.end(),'\\','/');}
FString ExtractFilePath(const char* p){std::string s=p;auto i=s.find_last_of('/');return i==std::string::npos?"":s.substr(0,i+1);}
FString progdir{"P:/app"};
struct FileReader{std::string id;bool isOpen()const{return !id.empty();}bool OpenFile(const char* p){Log(std::string("open:")+p);id=std::find(files.begin(),files.end(),p)!=files.end()?std::string("file:")+p:"";return isOpen();}
 void OpenMemory(const char* p,int n){id="memory:"+Hex(p,n);Log(id);}};
namespace FileSys{enum{READER_NEW=1,READERFLAG_SEEKABLE=1};}
struct FResourceFile{static FResourceFile* OpenResourceFile(const char* p){Log(std::string("archive:open:")+p);return validArchive?new FResourceFile:nullptr;}
 ~FResourceFile(){Log("archive:close");}int FindEntry(const char* p){Log(std::string("archive:find:")+p);auto i=std::find(entries.begin(),entries.end(),p);return i==entries.end()?-1:i-entries.begin();}
 FileReader GetEntryReader(int i,int,int){Log("archive:entry:new:seekable:"+std::to_string(i));return FileReader{"entry:"+std::to_string(i)};}};
struct FileSystem{int CheckNumForFullName(const char* p){Log(std::string("lump:check:")+p);auto i=std::find(lumps.begin(),lumps.end(),p);return i==lumps.end()?-1:i-lumps.begin();}
 FileReader ReopenFileReader(int i){Log("lump:reopen:"+std::to_string(i));return FileReader{i<0?"":"lump:"+std::to_string(i)};}}fileSystem;
struct ZMusicCustomReader{std::string id;};ZMusicCustomReader* GetMusicReader(FileReader& f){Log("wrap:"+f.id);return new ZMusicCustomReader{f.id};}
class FSoundFontReader{public:bool mAllowAbsolutePaths=false,mCaseSensitivePaths=false;TArray<FString> mPaths;
 virtual ~FSoundFontReader()=default;int pathcmp(const char*,const char*);void AddPath(const char*);std::pair<FileReader,FString> LookupFile(const char*);
 virtual FileReader Open(const char*,std::string&);ZMusicCustomReader* open_interface(const char*);virtual FileReader OpenMainConfigFile()=0;virtual FileReader OpenFile(const char*)=0;
 virtual FString basePath()const{return "";}virtual FString MainConfigFileName(){return basePath()+"timidity.cfg";}};
class FSF2Reader:public FSoundFontReader{FString mMainConfigForSF2,mFilename;public:FSF2Reader(const char*);FileReader OpenMainConfigFile()override;FileReader OpenFile(const char*)override;};
class FZipPatReader:public FSoundFontReader{FResourceFile* resf;public:FZipPatReader(const char*);~FZipPatReader();FileReader OpenMainConfigFile()override;FileReader OpenFile(const char*)override;};
class FPatchSetReader:public FSoundFontReader{FString mFullPathToConfig,mBasePath;public:FPatchSetReader(const char*);FileReader OpenMainConfigFile()override;FileReader OpenFile(const char*)override;FString basePath()const override{return mBasePath;}};
class FLumpPatchSetReader:public FSoundFontReader{int mLumpIndex;FString mBasePath;public:FLumpPatchSetReader(const char*);FileReader OpenMainConfigFile()override;FileReader OpenFile(const char*)override;FString basePath()const override{return mBasePath;}};
'''
support += '\n'.join('\n'.join(native[a-1:b]) for a,b in ranges)
support += r'''
std::string Quote(const std::string& s){std::string r="\"";for(auto c:s){if(c=='\n')r+="\\n";else if(c=='\\'||c=='"'){r+='\\';r+=c;}else r+=c;}return r+'"';}
int main(int argc,char** argv){int which=std::stoi(argv[1]);FSoundFontReader* reader=nullptr;std::vector<std::pair<std::string,std::string>> results;std::string custom;
'''
def strings(values):
    return '{'+','.join(json.dumps(s) for s in values)+'}'
for i,c in enumerate(cases):
    cls = dict(sf2='FSF2Reader',zip='FZipPatReader',patch='FPatchSetReader',lump='FLumpPatchSetReader')[c['kind']]
    support += f'if(which=={i}){{files={strings(c["files"])};entries={strings(c["entries"])};lumps={strings(c["lumps"])};validArchive={int(c["archive"])};reader=new {cls}({json.dumps(c["filename"])});\n'
    for p in c['paths']:
        support += f'reader->AddPath({json.dumps(p)});\n'
    for q in c['queries']:
        name = 'nullptr' if q is None else json.dumps(q)
        support += f'{{std::string filename;auto file=reader->Open({name},filename);results.push_back({{file.id,filename}});}}\n'
    support += f'{{auto r=reader->open_interface({json.dumps(c["interface"])});if(r){{custom=r->id;delete r;}}}}}}\n'
support += r'''
auto paths=reader->mPaths;auto base=reader->basePath();auto main=reader->MainConfigFileName();delete reader;
std::cout<<"{\"trace\":[";for(unsigned i=0;i<trace.size();i++){if(i)std::cout<<',';std::cout<<Quote(trace[i]);}
std::cout<<"],\"paths\":[";for(unsigned i=0;i<paths.size();i++){if(i)std::cout<<',';std::cout<<Quote(paths[i].s);}
std::cout<<"],\"base\":"<<Quote(base.s)<<",\"main\":"<<Quote(main.s)<<",\"results\":[";
for(unsigned i=0;i<results.size();i++){if(i)std::cout<<',';std::cout<<'['<<Quote(results[i].first)<<','<<Quote(results[i].second)<<']';}
std::cout<<"],\"custom\":"<<Quote(custom)<<'}';}
'''
with tempfile.TemporaryDirectory(prefix='hcde1416-') as directory:
    cpp=Path(directory)/'reference.cpp';cpp.write_text(support)
    path=cpp.as_posix();linux='/mnt/'+path[0].lower()+path[2:]
    binaries={False:linux.removesuffix('.cpp')+'-posix',True:linux.removesuffix('.cpp')+'-windows'}
    for windows,executable in binaries.items():
        define='-D_WIN32' if windows else ''
        subprocess.run(['bash','-lc',f"g++ -std=c++17 -O2 {define} '{linux}' -o '{executable}'"],check=True)
    expected=[]
    for i,c in enumerate(cases):
        result=subprocess.run(['bash','-lc',f"'{binaries[c['windows']]}' {i}"],capture_output=True,text=True,check=True)
        expected.append(json.loads(result.stdout))
    target=repo/'csharp/tests/HCDE.Client.Tests/Fixtures/soundfont-readers1416-native.json'
    target.write_text(json.dumps(dict(cases=cases,expected=expected),indent=2)+'\n')
    print(f'Wrote {len(cases)} extracted-native Windows/POSIX soundfont reader cases')
