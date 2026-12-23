#!/usr/bin/env python3
"""Generate the chunk 1401 oracle using extracted native functions (WSL g++)."""
from pathlib import Path
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[2]
native = (repo / "src/r_data/portalgroups.cpp").read_text().splitlines()
support = r'''
#include <vector>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <iostream>
using fixed_t = int32_t;
template<class T> struct TArray : std::vector<T> {
    unsigned Size() const { return this->size(); }
    void Clear() { this->clear(); }
    void Push(const T& value) { this->push_back(value); }
    void Resize(unsigned size) { this->resize(size); }
    T& Last() { return this->back(); }
};
int RoundHalfUp(double v) { return int(std::floor(v + .5)); }
int RoundHalfEven(double v) { return int(std::llrint(v)); }
#define FLOAT2FIXED(v) RoundHalfEven((v)*65536.)
struct node_t { int x=0, y=0, dx=0, dy=0; float len=128; void* children[2]; };
int R_PointOnSide(int x, int y, const node_t* n) {
    return int32_t(((int64_t(y-n->y)*n->dx)+(int64_t(n->x-x)*n->dy))>>32)>0;
}
struct MapVertex { double x,y; double fX() {return x;} double fY() {return y;} };
struct Seg { MapVertex* v1; };
struct alignas(8) subsector_t { unsigned index, numlines; Seg* firstline; unsigned Index() { return index; } };
struct FLevelLocals { void* root; void* HeadNode() {return root;} };
struct FPortalCoverage { uint32_t* subsectors; unsigned sscount; };
struct DVector2 { double X,Y; };
'''
main = r'''
int main() {
    subsector_t leaves[4] = {{0,0,nullptr},{1,0,nullptr},{2,0,nullptr},{3,0,nullptr}};
    auto leaf = [&](int i) { return (void*)((uint8_t*)&leaves[i]+1); };
    node_t right; right.dx=128*65536; right.children[0]=leaf(0); right.children[1]=leaf(1);
    node_t left; left.dx=128*65536; left.children[0]=leaf(2); left.children[1]=leaf(3);
    node_t root; root.dy=128*65536; root.children[0]=&right; root.children[1]=&left;
    FLevelLocals level{&root};
    for (int mode=0; mode<2; mode++) {
    root.dx=mode ? 79*65536 : 0;
    root.dy=mode ? 83*65536 : 128*65536;
    root.len=mode ? (float)std::sqrt(79.*79.+83.*83.) : 128;
    for (int x=-40; x<=40; x+=8) for (int y=-40; y<=40; y+=8)
    for (double radius : {0.00006103515625, 1., 8., 32.}) {
        MapVertex vertices[4]={{x-radius,y-radius},{x+radius,y-radius},{x+radius,y+radius},{x-radius,y+radius}};
        Seg segs[4]={{&vertices[0]},{&vertices[1]},{&vertices[2]},{&vertices[3]}};
        subsector_t source{0,4,segs};
        FPortalCoverage coverage{};
        DVector2 displacement{.00000762939453125,-.00000762939453125};
        BuildPortalCoverage(&level,&coverage,&source,displacement);
        std::cout.precision(17);
        std::cout<<mode<<' '<<x<<' '<<y<<' '<<radius;
        for (unsigned i=0;i<coverage.sscount;i++) std::cout<<' '<<coverage.subsectors[i];
        std::cout<<'\n';
        delete[] coverage.subsectors;
    }
    }
}
'''
source = support + "\n".join(native[71:277]) + "\n" + "\n".join(native[290:311]) + main
with tempfile.TemporaryDirectory(prefix="hcde1401-") as directory:
    cpp = Path(directory) / "reference.cpp"
    cpp.write_text(source)
    windows_path = cpp.as_posix()
    linux_path = "/mnt/" + windows_path[0].lower() + windows_path[2:]
    executable = linux_path.removesuffix(".cpp")
    subprocess.run(["bash", "-lc", f"g++ -std=c++17 -O2 '{linux_path}' -o '{executable}'"], check=True)
    result = subprocess.run(["bash", "-lc", f"'{executable}'"], check=True, capture_output=True, text=True)
    destination = repo / "csharp/tests/HCDE.MapLoader.Tests/Fixtures/portal-coverage1401-native.txt"
    destination.parent.mkdir(exist_ok=True)
    destination.write_text(result.stdout, encoding="ascii")
    print(f"Wrote {len(result.stdout.splitlines())} native reference cases")
