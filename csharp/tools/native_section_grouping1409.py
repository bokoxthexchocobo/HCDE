#!/usr/bin/env python3
"""Extract native connectivity/grouping bodies; supplied bounds exclude FindOuterLoops."""
import json
from pathlib import Path
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[2]
native = (repo / "src/r_data/r_sections.cpp").read_text().splitlines()
signatures = ["int MakeKey(int sector, int mapsection)", "int MakeKey(const subsector_t &sub)",
              "void GroupSubsectors()", "void CompileSections(TArray<int> &list, TArray<TArray<int>>&rawsections)",
              "void GroupSections()", "void GroupWorkingSet(TArray<GroupWork> &workingSet)",
              "bool CheckForSharedSidedef(WorkSection &set1, WorkSection &set2)"]
ranges = []
for signature in signatures:
    start = next(i for i, line in enumerate(native) if line.strip() == signature)
    depth = 0
    for end in range(start + 1, len(native)):
        depth += native[end].count("{") - native[end].count("}")
        if depth == 0 and end > start + 1:
            ranges.append((start + 1, end + 1))
            break

# Each section: sector, mapsection, bounds, sidedef identities, subsector IDs.
cases = [
    [[1, 0, [0,0,1,1], [0], [10]], [1,0,[200,0,201,1],[1],[11]],
     [1,0,[400,0,401,1],[2],[12]], [1,0,[2000,0,2001,1],[3],[13]]],
    [[1,0,[0,0,1,1],[0],[0]], [1,0,[257,0,258,1],[1],[1]],
     [1,0,[3000,0,3001,1],[0],[2]], [1,0,[6000,0,6001,1],[-1],[3]]],
    [[1,0,[0,0,1,1],[0],[0]], [2,0,[0,0,1,1],[0],[1]],
     [1,0,[0,0,1,1],[0],[2]], [1,1,[0,0,1,1],[0],[3]]],
    [[1,0,[0,0,1,1],[],[0]], [2,0,[0,0,1,1],[],[1]],
     [1,0,[0,0,1,1],[1],[2]], [2,0,[0,0,1,1],[2],[3]]],
    [[1,0,[0,0,1,1],[0],[5,6]]],
]
support = r'''
#include <vector>
#include <map>
#include <cmath>
#include <cfloat>
#include <iostream>
#include <algorithm>
using std::min;using std::max;using std::fabs;
template<class T> struct TArray:std::vector<T>{
    unsigned Size()const{return this->size();}void Clear(){this->clear();}
    void Resize(unsigned n){this->resize(n);}void Push(T v){this->push_back(std::move(v));}
    void Delete(unsigned i){this->erase(this->begin()+i);}
    void Pop(T& v){v=this->back();this->pop_back();}
    void Append(const TArray& v){this->insert(this->end(),v.begin(),v.end());}
};
struct sector_t{int id;int Index()const{return id;}};
struct side_t{int id;};struct subsector_t;
struct seg_t{side_t* sidedef;subsector_t* Subsector;seg_t* PartnerSeg;};
struct subsector_t{int id;sector_t* render_sector;int mapsection;unsigned numlines;seg_t* firstline;int Index()const{return id;}};
constexpr int BCOMPATF_NOSECTIONMERGE=1;
struct FLevelLocals{TArray<subsector_t> subsectors;int ib_compatflags=0;};
'''
header = (repo / "src/r_data/r_sections.h").read_text()
support += header[header.index("struct BoundingRect"):header.index("struct FSectionLine")]
support += r'''
struct WorkSectionLine{side_t* sidedef;};
struct WorkSection{int sectorindex,mapsection;TArray<WorkSectionLine*> segments;TArray<int> subsectors;};
struct SectionWork{BoundingRect boundingBox;};
struct GroupWork{WorkSection* section;SectionWork* work;int index;};
struct Group{TArray<int> subsectors;TArray<GroupWork> groupedSections;};
struct FSectionCreator{
    FLevelLocals* Level;std::map<int,TArray<int>> subsectormap;
    TArray<WorkSection> sections;TArray<SectionWork> triangles;TArray<int> groupForSection;TArray<Group> groups;
'''
support += "\n".join("\n".join(native[a-1:b]) for a,b in ranges)
support += r'''
};
template<class T> void Ints(const T& values){std::cout<<'[';bool comma=false;for(auto v:values){if(comma)std::cout<<',';comma=true;std::cout<<v;}std::cout<<']';}
void Dump(FSectionCreator& c){std::cout<<"{\"map\":";Ints(c.groupForSection);std::cout<<",\"groups\":[";
    for(unsigned i=0;i<c.groups.Size();i++){if(i)std::cout<<',';auto& g=c.groups[i];std::cout<<"{\"sections\":[";
        for(unsigned j=0;j<g.groupedSections.Size();j++){if(j)std::cout<<',';std::cout<<g.groupedSections[j].index;}
        std::cout<<"],\"sub\":";Ints(g.subsectors);std::cout<<'}';}
    std::cout<<"],\"remaining\":[";for(unsigned i=0;i<c.sections.Size();i++){if(i)std::cout<<',';Ints(c.sections[i].subsectors);}std::cout<<"]}";
}
int main(){std::cout<<"{\"sections\":[";
'''
blocks = []
for n, case in enumerate(cases):
    code = ["{FSectionCreator c;side_t sides[8]{};std::vector<WorkSectionLine> lines;lines.reserve(100);",
            f"c.sections.Resize({len(case)});c.triangles.Resize({len(case)});"]
    for i,(sector,mapsection,bounds,sides,subs) in enumerate(case):
        code.append(f"c.sections[{i}].sectorindex={sector};c.sections[{i}].mapsection={mapsection};")
        for field, value in zip(["left", "top", "right", "bottom"], bounds, strict=True):
            code.append(f"c.triangles[{i}].boundingBox.{field}={value};")
        for side in sides:
            ptr = "nullptr" if side < 0 else f"&sides[{side}]"
            code.append(f"lines.push_back({{{ptr}}});c.sections[{i}].segments.Push(&lines.back());")
        for sub in subs: code.append(f"c.sections[{i}].subsectors.Push({sub});")
    code.append(("std::cout<<',';" if n else "") + "c.GroupSections();Dump(c);}")
    blocks.append("\n".join(code))
# Two-way connectivity across real sides vs minisegs, plus an isolated mapsection.
blocks.append(r'''
std::cout<<"],\"connectivity\":[";
for(int compat=0;compat<2;compat++){
    if(compat)std::cout<<',';FLevelLocals level;level.ib_compatflags=compat;level.subsectors.Resize(4);
    sector_t sector{7};side_t side{0};seg_t segs[4];
    for(int i=0;i<4;i++)level.subsectors[i]={i,&sector,i==3?2:1,0,nullptr};
    segs[0]={&side,&level.subsectors[0],&segs[1]};segs[1]={&side,&level.subsectors[1],&segs[0]};
    segs[2]={nullptr,&level.subsectors[1],&segs[3]};segs[3]={nullptr,&level.subsectors[2],&segs[2]};
    level.subsectors[0].numlines=1;level.subsectors[0].firstline=&segs[0];
    level.subsectors[1].numlines=2;level.subsectors[1].firstline=&segs[1];
    level.subsectors[2].numlines=1;level.subsectors[2].firstline=&segs[3];
    FSectionCreator c;c.Level=&level;c.GroupSubsectors();
    std::cout<<"{\"keys\":[";bool comma=false;for(auto& p:c.subsectormap){if(comma)std::cout<<',';comma=true;std::cout<<p.first;}
    std::cout<<"],\"raw\":[";TArray<TArray<int>> raw;for(auto& p:c.subsectormap)c.CompileSections(p.second,raw);
    for(unsigned i=0;i<raw.Size();i++){if(i)std::cout<<',';Ints(raw[i]);}std::cout<<"]}";
}std::cout<<"]}";}
''')
with tempfile.TemporaryDirectory(prefix="hcde1409-") as directory:
    cpp = Path(directory) / "reference.cpp"
    cpp.write_text(support + "\n".join(blocks))
    path = cpp.as_posix(); linux = "/mnt/" + path[0].lower() + path[2:]; executable = linux.removesuffix(".cpp")
    subprocess.run(["bash", "-lc", f"g++ -std=c++17 -O2 -ffp-contract=off '{linux}' -o '{executable}'"], check=True)
    result = subprocess.run(["bash", "-lc", f"'{executable}'"], capture_output=True, text=True, check=True)
    output = dict(cases=cases, expected=json.loads(result.stdout))
    target = repo / "csharp/tests/HCDE.MapLoader.Tests/Fixtures/section-grouping1409-native.json"
    target.write_text(json.dumps(output, indent=2) + "\n")
    print(f"Extracted ranges: {ranges}; native LOC {sum(b-a+1 for a,b in ranges)}")
    print("Wrote five section-grouping cases and two connectivity cases")
