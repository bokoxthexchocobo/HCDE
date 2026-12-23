#!/usr/bin/env python3
"""Run extracted native outline and merge methods on small geometry fixtures."""
import json
from pathlib import Path
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[2]
native = (repo / "src/r_data/r_sections.cpp").read_text().splitlines()
cases = [
    dict(vertices=[[0,0],[1,0],[0,1]], sides=[0,1,2], subsectors=[[0,0,0,3]],
         segments=[[0,1,2,1,-1],[0,2,0,2,-1],[0,0,1,0,-1]], raw=[[0]], merge=False),
    dict(vertices=[[0,0],[1,0],[3,0],[4,0]], sides=[0,2], subsectors=[[0,0,0,2]],
         segments=[[0,0,1,0,-1],[0,2,3,1,-1]], raw=[[0]], merge=False),
    dict(vertices=[[0,0],[1,0],[0,1],[3,0],[4,0],[3,1]], sides=[1,2,3,4,5], subsectors=[[0,0,0,6]],
         segments=[[0,0,1,-1,-1],[0,1,2,0,-1],[0,2,0,1,-1],[0,3,4,2,-1],[0,4,5,3,-1],[0,5,3,4,-1]], raw=[[0]], merge=False),
    dict(vertices=[[0,0],[1,0],[2,0],[2,1],[0,-1]], sides=[0,2,3,2,0,4], subsectors=[[0,0,0,4],[1,0,4,4]],
         segments=[[0,0,1,0,5],[0,1,2,0,4],[0,2,3,1,-1],[0,3,0,2,-1],
                   [1,2,1,3,1],[1,1,0,3,0],[1,0,4,4,-1],[1,4,2,5,-1]], raw=[[0],[1]], merge=True),
    dict(vertices=[[0,0],[1,0],[1,1],[1,-1]], sides=[0,1,2,1,3], subsectors=[[0,0,0,5]],
         segments=[[0,0,1,0,-1],[0,1,2,1,-1],[0,2,0,2,-1],[0,1,3,3,-1],[0,3,0,4,-1]], raw=[[0]], merge=False)
]
support = r'''
#include <vector>
#include <memory>
#include <algorithm>
#include <cstdint>
#include <cmath>
#include <cstring>
#include <iostream>
template<class T> struct TArray:std::vector<T> {
    TArray()=default;TArray(unsigned n,bool):std::vector<T>(n){}
    unsigned Size()const{return this->size();}void Reset(){this->clear();}T* Data(){return this->data();}
    unsigned Push(const T& v){this->push_back(v);return this->size()-1;}
    void Delete(unsigned i){this->erase(this->begin()+i);}T& Last(){return this->back();}
    unsigned Reserve(unsigned n){unsigned old=this->size();this->resize(old+n);return old;}
    unsigned Find(T v){auto i=std::find(this->begin(),this->end(),v);return i==this->end() ? unsigned(-1) : i-this->begin();}
};
struct Vec {double X,Y;bool operator!=(Vec v)const{return X!=v.X||Y!=v.Y;}bool operator==(Vec v)const{return !(*this!=v);}
    Vec operator-(Vec v)const{return {X-v.X,Y-v.Y};}};
struct Angle {double value;bool operator<(Angle a)const{return value<a.value;}};
Angle VecToAngle(Vec v){return {std::atan2(v.Y,v.X)*(180./std::acos(-1.))};}
Angle deltaangle(Angle a,Angle b){return {int32_t(std::llrint((b.value-a.value)*(0x40000000/90.)))*(90./0x40000000)};}
constexpr int DMSG_NOTIFY=0;void DPrintf(int,const char*,...){}
struct vertex_t {int id;double x,y;Vec fPos(){return{x,y};}double fX(){return x;}double fY(){return y;}};
struct side_t {int id;vertex_t* first;vertex_t* V1(){return first;}};
struct sector_t {int id;int Index(){return id;}};
struct subsector_t;
struct seg_t {int id;vertex_t* v1;vertex_t* v2;side_t* sidedef;subsector_t* Subsector;seg_t* PartnerSeg;int Index(){return id;}};
struct subsector_t {sector_t* render_sector;int mapsection;unsigned numlines;seg_t* firstline;};
struct FLevelLocals {TArray<subsector_t> subsectors;TArray<seg_t> segs;};
struct WorkSectionLine {vertex_t* start;vertex_t* end;side_t* sidedef;seg_t* refseg;int tempindex,mygroup;WorkSectionLine* partner;bool flagged;};
struct WorkSection {int sectorindex,mapsection;bool hasminisegs,bad;TArray<WorkSectionLine*> segments;TArray<side_t*> originalSides;TArray<int> subsectors;};
struct FSectionCreator {
    FLevelLocals* Level;TArray<WorkSection> sections;TArray<TArray<int>> raw;
    std::vector<std::unique_ptr<WorkSectionLine>> allocated;
    WorkSectionLine* NewLine(){allocated.push_back(std::make_unique<WorkSectionLine>());return allocated.back().get();}
    TArray<TArray<int>> CompileSections(){return raw;}
'''
methods = "\n".join("\n".join(native[start-1:end]) for start,end in [(282,304),(312,446),(454,488)])
dump = r'''
};
void Dump(FSectionCreator& c){
    std::cout<<'[';bool comma=false;
    for(auto& s:c.sections){if(comma)std::cout<<',';comma=true;
        std::cout<<"{\"sector\":"<<s.sectorindex<<",\"map\":"<<s.mapsection<<",\"mini\":"<<s.hasminisegs<<",\"bad\":"<<s.bad<<",\"sub\":[";
        for(unsigned i=0;i<s.subsectors.Size();i++){if(i)std::cout<<',';std::cout<<s.subsectors[i];}
        std::cout<<"],\"sides\":[";for(unsigned i=0;i<s.originalSides.Size();i++){if(i)std::cout<<',';std::cout<<s.originalSides[i]->id;}
        std::cout<<"],\"lines\":[";
        for(unsigned i=0;i<s.segments.Size();i++){auto l=s.segments[i];if(i)std::cout<<',';
            std::cout<<'['<<(l->start?l->start->id:-1)<<','<<(l->end?l->end->id:-1)<<','<<(l->sidedef?l->sidedef->id:-1)<<','
                <<(l->refseg?l->refseg->id:-1)<<','<<(l->partner&&l->partner->refseg?l->partner->refseg->id:-1)<<','<<l->tempindex<<','<<l->mygroup<<','<<l->flagged<<']';}
        std::cout<<"]}";
    }std::cout<<']';
}
int main(){std::cout<<'[';
'''
blocks = []
for case_index, case in enumerate(cases):
    code = ["{ FLevelLocals level; FSectionCreator c; c.Level=&level;",
            f"std::vector<vertex_t> v({len(case['vertices'])});std::vector<side_t> sides({len(case['sides'])});std::vector<sector_t> sectors(2);sectors[0].id=0;sectors[1].id=1;",
            f"level.subsectors.resize({len(case['subsectors'])});level.segs.resize({len(case['segments'])});"]
    for i, (x,y) in enumerate(case['vertices']): code.append(f"v[{i}]={{{i},{x},{y}}};")
    for i, first in enumerate(case['sides']): code.append(f"sides[{i}]={{{i},&v[{first}]}};")
    for i,(sector,map_section,first,count) in enumerate(case['subsectors']): code.append(f"level.subsectors[{i}]={{&sectors[{sector}],{map_section},{count},&level.segs[{first}]}};")
    for i,(owner,first,last,side,partner) in enumerate(case['segments']):
        side_ptr = "nullptr" if side < 0 else f"&sides[{side}]"
        partner_ptr = "nullptr" if partner < 0 else f"&level.segs[{partner}]"
        code.append(f"level.segs[{i}]={{{i},&v[{first}],&v[{last}],{side_ptr},&level.subsectors[{owner}],{partner_ptr}}};")
    for group in case['raw']:
        code.append("{TArray<int> group;" + "".join(f"group.Push({i});" for i in group) + "c.raw.Push(group);}")
    code.append("c.MakeOutlines();" + ("c.MergeLines();" if case['merge'] else ""))
    code.append(("std::cout<<',';" if case_index else "") + "Dump(c);}")
    blocks.append("\n".join(code))
source = support + methods + dump + "\n".join(blocks) + "std::cout<<']';}\n"
with tempfile.TemporaryDirectory(prefix="hcde1408-") as directory:
    cpp = Path(directory) / "reference.cpp"; cpp.write_text(source)
    path = cpp.as_posix(); linux = "/mnt/" + path[0].lower() + path[2:]; executable = linux.removesuffix(".cpp")
    subprocess.run(["bash","-lc",f"g++ -std=c++17 -O2 -ffp-contract=off '{linux}' -o '{executable}'"],check=True)
    result = subprocess.run(["bash","-lc",f"'{executable}'"],capture_output=True,text=True,check=True)
    for case, expected in zip(cases,json.loads(result.stdout),strict=True): case['expected'] = expected
    target = repo / "csharp/tests/HCDE.MapLoader.Tests/Fixtures/section-outlines1408-native.json"
    target.write_text(json.dumps(cases,indent=2)+"\n")
    print(f"Wrote {len(cases)} extracted-native outline cases")
