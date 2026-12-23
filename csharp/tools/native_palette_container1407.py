#!/usr/bin/env python3
"""Generate derived palette maps using the original SetPalette body and adapters."""
import ast
from pathlib import Path
import subprocess
import sys
import tempfile

repo = Path(__file__).resolve().parents[2]
native = (repo / "src/common/engine/palettecontainer.cpp").read_text().splitlines()
previous = ast.parse((repo / "csharp/tools/native_remap_ranges1405.py").read_text())
support = next(ast.literal_eval(node.value) for node in previous.body if isinstance(node, ast.Assign)
               and any(isinstance(target, ast.Name) and target.id == "support" for target in node.targets))
start = support.index("struct FRemapTable")
support = support[:start] + r'''
#include <vector>
struct FRemapTable {uint8_t Remap[256]{};PalEntry Palette[256];int NumEntries=256;uint32_t crc32=0;void MakeIdentity();};
struct PaletteContainer {
    PalEntry BaseColors[256],RawColors[256];uint8_t Remap[256]{},GrayMap[256]{};
    FRemapTable GrayRamp,GrayscaleMap,IceMap,identity;std::vector<FRemapTable*> uniqueRemaps{&identity};
    int WhiteIndex=0,BlackIndex=0;
    void SetPalette(const uint8_t*,int);
} GPalette;
struct {int Pick(int r,int g,int b){return (r*3+g*5+b*7)&255;}} ColorMatcher;
uint8_t IcePalette[16][3];
// Checksum itself is covered by the existing CRC helper, not this derived-map oracle.
uint32_t CalcCRC32(uint8_t*,size_t) {return 0;}
int BestColor(uint32_t* colors,int r,int g,int b,int first,int end) {
    int best=first;long distance=257L*257*3;
    for(int i=first;i<end;i++) {
        PalEntry p=colors[i];long x=r-p.r,y=g-p.g,z=b-p.b,d=x*x+y*y+z*z;
        if(d<distance){best=i;distance=d;if(!d)return i;}
    }
    return best;
}
'''
main = r'''
void Write(const FRemapTable& table) {
    for(int i=0;i<256;i++){std::cout.write((char*)&table.Remap[i],1);std::cout.write((char*)&table.Palette[i].value,4);}
}
int main() {
    uint8_t colors[768];for(int i=0;i<256;i++)for(int j=0;j<3;j++)colors[i*3+j]=CHROMATIC ? (i*(j==0 ? 47 : j==1 ? 71 : 113))&255 : i;
    for(int i=0;i<16;i++)for(int j=0;j<3;j++)IcePalette[i][j]=(i*17+j*23)&255;
    for(int transparent : {-1,0,17,255,256}) {
        GPalette.SetPalette(colors,transparent);
        std::cout.write((char*)&GPalette.WhiteIndex,4);std::cout.write((char*)&GPalette.BlackIndex,4);
        for(int i=0;i<256;i++){std::cout.write((char*)&GPalette.RawColors[i].value,4);std::cout.write((char*)&GPalette.BaseColors[i].value,4);}
        std::cout.write((char*)GPalette.Remap,256);std::cout.write((char*)GPalette.GrayMap,256);
        Write(GPalette.GrayRamp);Write(GPalette.GrayscaleMap);Write(GPalette.IceMap);Write(GPalette.identity);
    }
}
'''
chromatic = "--chromatic" in sys.argv
main = main.replace("CHROMATIC", "true" if chromatic else "false")
source = support + "\n".join(native[376:393]) + "\n" + "\n".join(native[59:139]) + main
with tempfile.TemporaryDirectory(prefix="hcde1407-") as directory:
    cpp = Path(directory) / "reference.cpp"
    cpp.write_text(source)
    path = cpp.as_posix()
    linux = "/mnt/" + path[0].lower() + path[2:]
    executable = linux.removesuffix(".cpp")
    subprocess.run(["bash", "-lc", f"g++ -std=c++17 -O2 '{linux}' -o '{executable}'"], check=True)
    output = subprocess.run(["bash", "-lc", f"'{executable}'"], capture_output=True, check=True).stdout
    filename = "palette-container1407-chromatic-native.bin" if chromatic else "palette-container1407-native.bin"
    target = repo / "csharp/tests/HCDE.Client.Tests/Fixtures" / filename
    target.write_bytes(output)
    print(f"Wrote {len(output)} bytes for five native transparency cases")
