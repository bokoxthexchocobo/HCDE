#!/usr/bin/env python3
"""Generate a remap-operation oracle from extracted native functions (WSL g++)."""
from pathlib import Path
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[2]
lines = (repo / "src/common/engine/palettecontainer.cpp").read_text().splitlines()
support = r'''
#include <algorithm>
#include <cstdint>
#include <cmath>
#include <iostream>
using std::min; using std::clamp; using std::round;
#define TEXTCOLOR_ORANGE ""
void Printf(const char*,...) {}
struct PalEntry {
    union {uint32_t value; struct {uint8_t b,g,r,a;};};
    PalEntry(uint32_t v=0):value(v){}
    PalEntry(uint8_t r,uint8_t g,uint8_t b):b(b),g(g),r(r),a(0){}
    PalEntry(uint8_t a,uint8_t r,uint8_t g,uint8_t b):b(b),g(g),r(r),a(a){}
    operator uint32_t() const {return value;}
};
struct FRemapTable {
    uint8_t Remap[256]{}; PalEntry Palette[256]; int NumEntries=256;
    void MakeIdentity();
    bool AddIndexRange(int,int,int,int);
    bool AddColorRange(int,int,int,int,int,int,int,int);
    bool AddDesaturation(int,int,double,double,double,double,double,double);
    bool AddColourisation(int,int,int,int,int);
    bool AddTint(int,int,int,int,int,int);
    bool AddColors(int,int,const uint8_t*,int);
};
struct {PalEntry BaseColors[256]; uint8_t Remap[256];} GPalette;
struct {int Pick(PalEntry pe) {return (pe.r*3+pe.g*5+pe.b*7)&255;}} ColorMatcher;
'''
main = r'''
int main() {
    int ranges[][2]={{0,255},{255,0},{1,1},{12,17},{17,12},{-1,12},{10,256}};
    uint8_t colors[768]; for(int i=0;i<768;i++) colors[i]=(i*29)&255;
    for(int mode=0;mode<2;mode++) {
        for(int i=0;i<256;i++) {
            GPalette.BaseColors[i]=mode ? 0x42ffffffu : 0x12000000u|uint32_t((i*47&255)<<16|(i*71&255)<<8|(i*113&255));
            GPalette.Remap[i]=(i+7)&255;
        }
        for(int operation=0;operation<6;operation++) for(auto& range:ranges) {
            FRemapTable table; table.MakeIdentity();
            int start=range[0],end=range[1]; bool success=false;
            switch(operation) {
                case 0: success=table.AddIndexRange(start,end,20,200);break;
                case 1: success=table.AddColorRange(start,end,-10,256,511,250,1,3);break;
                case 2: success=table.AddDesaturation(start,end,-1,.25,3,1.25,1,0);break;
                case 3: success=table.AddColourisation(start,end,-10,256,511);break;
                case 4: success=table.AddTint(start,end,-10,256,511,mode ? 130 : -30);break;
                case 5: success=table.AddColors(start,end-start+1,colors,9);break;
            }
            std::cout.put(success ? 1 : 0);
            for(int i=0;i<256;i++) {std::cout.write((char*)&table.Remap[i],1);std::cout.write((char*)&table.Palette[i].value,4);}
        }
    }
}
'''
ranges = [(332,354),(377,393),(419,452),(460,517),(525,571),(579,602),(610,633),(792,813)]
source = support + "\n".join("\n".join(lines[start-1:end]) for start,end in ranges) + main
with tempfile.TemporaryDirectory(prefix="hcde1405-") as directory:
    cpp = Path(directory) / "reference.cpp"
    cpp.write_text(source)
    path = cpp.as_posix()
    linux = "/mnt/" + path[0].lower() + path[2:]
    executable = linux.removesuffix(".cpp")
    subprocess.run(["bash", "-lc", f"g++ -std=c++17 -O2 -ffp-contract=off '{linux}' -o '{executable}'"], check=True)
    output = subprocess.run(["bash", "-lc", f"'{executable}'"], capture_output=True, check=True).stdout
    destination = repo / "csharp/tests/HCDE.Client.Tests/Fixtures/remap-ranges1405-native.bin"
    destination.write_bytes(output)
    print(f"Wrote {len(output)} bytes for 84 native range-operation cases")
