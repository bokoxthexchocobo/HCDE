#!/usr/bin/env python3
"""Extract section compilation/bounds/output with explicit sorted-map adapters."""
import json
from pathlib import Path
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[2]
native = (repo / "src/r_data/r_sections.cpp").read_text().splitlines()
credited = [(184,223), (497,535), (668,759)]
dependencies = [(139,142), (144,147), (167,175), (231,274), (543,569), (577,637), (645,658)]
cases = [
    dict(vertices=[[0,0],[1,0],[0,1],[2,0]],
         sides=[[0,0,0,1],[1,0,0,1],[2,1,2,-1],[3,1,-1,-1]],
         subs=[[0,40000,-1],[1,0,1],[0,2,-1]], links=[],
         sections=[dict(sector=0,map=40000,sub=[0],original=[0,0,2,3],
                        lines=[[0,1,0,0,3],[1,2,-1,0,-1],[-1,-1,-1,-1,-1]]),
                   dict(sector=1,map=0,sub=[1],original=[1,0,2],
                        lines=[[1,0,1,1,0],[0,2,2,1,-1],[2,1,3,1,-1]])]),
    dict(vertices=[[0,0],[10,10],[2,2],[3,3],[-1,-1],[11,11]], sides=[],
         subs=[[0,0,-1],[0,0,1],[0,1,-1]], links=[[0,1,-1]],
         sections=[dict(sector=0,map=0,sub=[0,1],original=[],
                        lines=[[0,1,-1,0,-1],[-1,-1,-1,-1,-1],[2,3,-1,1,-1],
                               [-1,-1,-1,-1,-1],[4,5,-1,1,-1],[-1,-1,-1,-1,-1]])]),
    dict(vertices=[[0,0],[1,1]], sides=[[0,1,0,1],[1,1,0,1]],
         subs=[[0,0,-1],[1,0,1],[1,0,-1]], links=[],
         sections=[dict(sector=0,map=0,sub=[0],original=[],lines=[]),
                   dict(sector=1,map=0,sub=[1],original=[1,0],lines=[[0,1,0,1,-1]]),
                   dict(sector=1,map=0,sub=[2],original=[],lines=[])])
]
support = r'''
#include <vector>
#include <map>
#include <cmath>
#include <cfloat>
#include <cstring>
#include <iostream>
#include <iomanip>
#include <algorithm>
using std::min;using std::max;using std::fabs;
template<class T> struct TArray:std::vector<T>{
    unsigned Size()const{return this->size();}void Clear(){this->clear();}
    void Resize(unsigned n){this->resize(n);}void Push(T v){this->push_back(std::move(v));}
    void Delete(unsigned i){this->erase(this->begin()+i);}void Pop(T& v){v=this->back();this->pop_back();}
    void Append(const TArray& v){this->insert(this->end(),v.begin(),v.end());}
};
template<class K,class V> struct TMap {
    struct Pair{K Key;V Value;};std::map<K,V> values;
    V& operator[](K k){return values[k];}unsigned CountUsed(){return values.size();}void Clear(){values.clear();}
    struct Iterator {typename std::map<K,V>::iterator current,end;Pair pair;
        Iterator(TMap& m):current(m.values.begin()),end(m.values.end()){}
        bool NextPair(Pair*& p){if(current==end)return false;pair={current->first,current->second};++current;p=&pair;return true;}
    };
};
template<class T> struct View {T* data=nullptr;unsigned count=0;void Set(T* p,unsigned n){data=p;count=n;}};
struct vertex_t{int id;double x,y;double fX(){return x;}double fY(){return y;}};
struct sector_t{int id;int Index()const{return id;}};struct FSection;struct subsector_t;struct side_t;
struct line_t{side_t* sidedef[2];};
struct side_t{int id;sector_t* sector;line_t* linedef;int Index(){return id;}};
struct seg_t{side_t* sidedef;subsector_t* Subsector;seg_t* PartnerSeg;};
struct subsector_t{int id;sector_t* render_sector;int mapsection;sector_t* sector;unsigned numlines=0;seg_t* firstline=nullptr;int flags=0;FSection* section=nullptr;int Index()const{return id;}};
constexpr int BCOMPATF_NOSECTIONMERGE=1,SSECF_POLYORG=1;
'''
header = (repo / "src/r_data/r_sections.h").read_text()
support += header[header.index("struct BoundingRect"):header.index("struct FSectionLine")]
support += r'''
struct FSectionLine{vertex_t* start;vertex_t* end;FSectionLine* partner;side_t* sidedef;FSection* section;};
struct FSection{sector_t* sector;short mapsection;bool hacked;int validcount,vertexindex,vertexcount,flags;BoundingRect bounds;
    View<FSectionLine> segments;View<side_t*> sides;View<subsector_t*> subsectors;};
struct FSectionContainer{TArray<FSection> allSections;TArray<int> allIndices;int *firstSectionForSectorPtr,*numberOfSectionForSectorPtr;
    TArray<FSectionLine> allLines;TArray<side_t*> allSides;TArray<subsector_t*> allSubsectors;};
struct FLevelLocals{TArray<sector_t> sectors;TArray<subsector_t> subsectors;TArray<side_t> sides;int ib_compatflags=0;};
struct WorkSectionLine{vertex_t* start;vertex_t* end;side_t* sidedef;seg_t* refseg;int tempindex=-1;WorkSectionLine* partner=nullptr;};
struct WorkSection{int sectorindex,mapsection;TArray<WorkSectionLine*> segments;TArray<side_t*> originalSides;TArray<int> subsectors;};
struct TriangleWorkData{BoundingRect boundingBox;unsigned boundingLoopStart;};
struct GroupWork{WorkSection* section;TriangleWorkData* work;int index;};
struct Group{TArray<GroupWork> groupedSections;TMap<int,bool> sideMap;TArray<WorkSectionLine*> segments;TArray<int> subsectors;};
struct FSectionCreator{FLevelLocals* Level;TMap<int,TArray<int>> subsectormap;TArray<WorkSection> sections;
    TArray<TriangleWorkData> triangles;TArray<Group> groups;TArray<int> groupForSection;
'''
support += "\n".join("\n".join(native[a-1:b]) for a,b in dependencies+credited)
support += r'''
};
template<class T,class F> void Array(const T& values,F write){std::cout<<'[';bool comma=false;for(auto& v:values){if(comma)std::cout<<',';comma=true;write(v);}std::cout<<']';}
template<class T> void Ints(const T& values){Array(values,[](auto v){std::cout<<v;});}
void Bounds(const BoundingRect& b){std::cout<<'['<<b.left<<','<<b.top<<','<<b.right<<','<<b.bottom<<']';}
void Dump(FSectionCreator& c,FSectionContainer& out,const TArray<TArray<int>>& raw,const std::vector<WorkSectionLine>& input){
    std::cout<<"{\"raw\":";Array(raw,[](auto& v){Ints(v);});
    std::cout<<",\"sectors\":";Array(c.Level->subsectors,[](auto& s){std::cout<<s.sector->id;});
    std::cout<<",\"loops\":";Array(c.triangles,[](auto& t){std::cout<<"{\"start\":"<<t.boundingLoopStart<<",\"bounds\":";Bounds(t.boundingBox);std::cout<<'}';});
    std::cout<<",\"indices\":";Ints(out.allIndices);
    std::cout<<",\"lines\":";Array(out.allLines,[&](auto& l){std::cout<<'['<<l.start->id<<','<<l.end->id<<','<<(l.partner?l.partner-out.allLines.data():-1)<<','<<(l.sidedef?l.sidedef->id:-1)<<','<<(l.section-out.allSections.data())<<']';});
    std::cout<<",\"sides\":";Array(out.allSides,[](auto s){std::cout<<s->id;});
    std::cout<<",\"subs\":";Array(out.allSubsectors,[](auto s){std::cout<<(s?s->id:-1);});
    std::cout<<",\"refs\":";Array(c.Level->subsectors,[&](auto& s){std::cout<<(s.section?s.section-out.allSections.data():-1);});
    std::cout<<",\"temp\":";Array(input,[](auto& l){std::cout<<l.tempindex;});
    std::cout<<",\"sections\":";Array(out.allSections,[&](auto& s){
        std::cout<<"{\"metadata\":["<<s.sector->id<<','<<s.mapsection<<','<<s.hacked<<','<<s.validcount<<','<<s.vertexindex<<','<<s.vertexcount<<','<<s.flags<<"],\"bounds\":";Bounds(s.bounds);
        std::cout<<",\"ranges\":["<<(s.segments.data-out.allLines.data())<<','<<s.segments.count<<','<<(s.sides.count?s.sides.data-out.allSides.data():0)<<','<<s.sides.count<<','<<(s.subsectors.data-out.allSubsectors.data())<<','<<s.subsectors.count<<"]}";
    });std::cout<<'}';
}
int main(){std::cout<<std::setprecision(17)<<'[';
'''
blocks = []
for case_index, case in enumerate(cases):
    count = sum(len(section['lines']) for section in case['sections'])
    code = ["{FLevelLocals level;level.sectors.Resize(3);for(int i=0;i<3;i++)level.sectors[i].id=i;FSectionCreator c;c.Level=&level;",
            f"level.subsectors.Resize({len(case['subs'])});level.sides.Resize({len(case['sides'])});std::vector<vertex_t> vertices({len(case['vertices'])});std::vector<line_t> linedefs({len(case['sides'])});",
            f"c.sections.Resize({len(case['sections'])});std::vector<WorkSectionLine> lines({count});std::vector<seg_t> refs({count});"]
    for i,(x,y) in enumerate(case['vertices']): code.append(f"vertices[{i}]={{{i},{x},{y}}};")
    for i,(sector,mapsection,actual) in enumerate(case['subs']):
        ptr = "nullptr" if actual < 0 else f"&level.sectors[{actual}]"
        code.append(f"level.subsectors[{i}]={{{i},&level.sectors[{sector}],{mapsection},{ptr}}};")
    for i,(_,sector,front,back) in enumerate(case['sides']):
        ptr = "nullptr" if front < 0 else f"&linedefs[{i}]"
        code.append(f"level.sides[{i}]={{{i},&level.sectors[{sector}],{ptr}}};")
        if front >= 0:
            back_ptr = "nullptr" if back < 0 else f"&level.sides[{back}]"
            code.append(f"linedefs[{i}]={{{{&level.sides[{front}],{back_ptr}}}}};")
    directed = [[] for _ in case['subs']]
    for link_id,(first,second,side) in enumerate(case['links']):
        directed[first].append((link_id*2,second,side)); directed[second].append((link_id*2+1,first,side))
    flat = [(owner,*edge) for owner,edges in enumerate(directed) for edge in edges]
    positions = {edge[1]:i for i,edge in enumerate(flat)}
    code.append(f"std::vector<seg_t> graph({len(flat)});")
    for i,(owner,edge,_,side) in enumerate(flat):
        ptr = "nullptr" if side < 0 else f"&level.sides[{side}]"
        code.append(f"graph[{i}]={{{ptr},&level.subsectors[{owner}],&graph[{positions[edge^1]}]}};")
    offset = 0
    for i,edges in enumerate(directed):
        if edges: code.append(f"level.subsectors[{i}].numlines={len(edges)};level.subsectors[{i}].firstline=&graph[{offset}];")
        offset += len(edges)
    line_index = 0
    for i,section in enumerate(case['sections']):
        code.append(f"c.sections[{i}].sectorindex={section['sector']};c.sections[{i}].mapsection={section['map']};")
        for sub in section['sub']: code.append(f"c.sections[{i}].subsectors.Push({sub});")
        for side in section['original']: code.append(f"c.sections[{i}].originalSides.Push(&level.sides[{side}]);")
        for start,end,side,owner,partner in section['lines']:
            v1 = "nullptr" if start < 0 else f"&vertices[{start}]"; v2 = "nullptr" if end < 0 else f"&vertices[{end}]"
            sd = "nullptr" if side < 0 else f"&level.sides[{side}]"; ref = "nullptr" if owner < 0 else f"&refs[{line_index}]"
            pair = "nullptr" if partner < 0 else f"&lines[{partner}]"
            if owner >= 0: code.append(f"refs[{line_index}].Subsector=&level.subsectors[{owner}];")
            code.append(f"lines[{line_index}]={{{v1},{v2},{sd},{ref},-1,{pair}}};c.sections[{i}].segments.Push(&lines[{line_index}]);")
            line_index += 1
    code.append("c.GroupSubsectors();auto raw=c.CompileSections();c.FindOuterLoops();c.GroupSections();FSectionContainer out;c.ConstructOutput(out);")
    code.append(("std::cout<<',';" if case_index else "") + "Dump(c,out,raw,lines);}")
    blocks.append("\n".join(code))
with tempfile.TemporaryDirectory(prefix="hcde1410-") as directory:
    cpp = Path(directory) / "reference.cpp"; cpp.write_text(support + "\n".join(blocks) + "std::cout<<']';}")
    path = cpp.as_posix(); linux = "/mnt/" + path[0].lower() + path[2:]; executable = linux.removesuffix(".cpp")
    subprocess.run(["bash", "-lc", f"g++ -std=c++17 -O2 -ffp-contract=off '{linux}' -o '{executable}'"], check=True)
    result = subprocess.run(["bash", "-lc", f"'{executable}'"], capture_output=True, text=True, check=True)
    output = dict(cases=cases, expected=json.loads(result.stdout))
    target = repo / "csharp/tests/HCDE.MapLoader.Tests/Fixtures/section-output1410-native.json"
    target.write_text(json.dumps(output, indent=2) + "\n")
    print("Wrote three extracted-native compilation/bounds/output cases; credited native LOC 171")
