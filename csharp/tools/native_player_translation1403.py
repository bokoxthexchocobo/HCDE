#!/usr/bin/env python3
"""Build a player recoloring oracle from the actual native functions using WSL g++."""
from pathlib import Path
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[2]
native = (repo / "src/r_data/r_translate.cpp").read_text().splitlines()
color = (repo / "src/common/utility/palette.cpp").read_text().splitlines()
support = r'''
#include <vector>
#include <algorithm>
#include <cstdint>
#include <cstring>
#include <cmath>
#include <iostream>
using std::min; using std::max; using std::clamp;
struct PalEntry {
    union {uint32_t value; struct {uint8_t b,g,r,a;};};
    PalEntry(uint32_t v=0):value(v){}
    PalEntry(int a,int r,int g,int b):b(b),g(g),r(r),a(a){}
    operator uint32_t() const {return value;}
};
struct FRemapTable {uint8_t Remap[256]{}; PalEntry Palette[256]; int NumEntries=256; bool Inactive=false; void MakeIdentity();};
struct {PalEntry BaseColors[256]; uint8_t Remap[256];} GPalette;
void FRemapTable::MakeIdentity() {for(int i=0;i<256;i++){Remap[i]=i;Palette[i]=GPalette.BaseColors[i];if(i)Palette[i].a=255;}}
struct {int Pick(int r,int g,int b){return (r*3+g*5+b*7)&255;}} ColorMatcher;
struct FPlayerSkin {uint8_t range0start,range0end; bool othergame; int sprite;};
struct Range {int RangeStart,RangeEnd,FirstColor,LastColor;};
struct FPlayerColorSet {int Lump=-1,FirstColor=0,LastColor=0,NumExtraRanges=0;Range Extra[2];};
std::vector<uint8_t> lump;
struct Reader {const uint8_t* bytes(){return lump.data();}};
struct {int FileLength(int){return lump.size();}Reader ReadFile(int){return {};}} fileSystem;
struct {int gametype;} gameinfo;
struct Sprite {char name[5];} sprites[2]={{"PLAY"},{"MAGE"}};
constexpr int GAME_DoomStrifeChex=25,GAME_Heretic=2,GAME_Hexen=4;
uint8_t OtherGameSkinRemap[256]; PalEntry OtherGameSkinPalette[256];
'''
main = r'''
void Write(const FRemapTable& table) {
    std::cout.put(table.Inactive ? 1 : 0);
    for(int i=0;i<256;i++) {std::cout.write((const char*)&table.Remap[i],1);std::cout.write((const char*)&table.Palette[i].value,4);}
}
int main() {
    for(int i=0;i<256;i++) {
        GPalette.BaseColors[i]=uint32_t((i*47&255)<<16|(i*71&255)<<8|(i*113&255));
        GPalette.Remap[i]=(i+7)&255;
        OtherGameSkinRemap[i]=255-i;
        OtherGameSkinPalette[i]=0x44000000u|uint32_t((i*11&255)<<16|(i*13&255)<<8|(i*17&255));
    }
    GPalette.BaseColors[0]=0x12000000;
    for(int game : {1,2,4,8,16,0}) for(int mode=0;mode<6;mode++)
    for(int fighter=0;fighter<2;fighter++) for(int foreign=0;foreign<2;foreign++) {
        gameinfo.gametype=game;
        int start=game==2 ? 225 : game==4 ? 164 : 112;
        int end=game==2 ? 240 : game==4 ? 185 : 127;
        if(mode==5) start=end=0;
        FPlayerSkin skin{(uint8_t)start,(uint8_t)end,bool(foreign),fighter ? 0 : 1};
        FPlayerColorSet set; FPlayerColorSet* selected=nullptr;
        if(mode>=1 && mode<=4) {
            selected=&set;
            set.FirstColor=mode==4 ? start : 64; set.LastColor=mode==4 ? end : 32;
            if(mode==1) {set.NumExtraRanges=2;set.Extra[0]={1,1,11,19};set.Extra[1]={10,13,30,20};}
            if(mode==2 || mode==3) {set.Lump=0;lump.resize(mode==3 ? 255 : 256);for(unsigned i=0;i<lump.size();i++)lump[i]=255-i;}
        }
        FRemapTable table,alt,pillar;
        R_CreatePlayerTranslation(137.5f,.72f,.83f,selected,&skin,&table,&alt,&pillar);
        Write(table);Write(alt);Write(pillar);
    }
}
'''
functions = "\n".join(native[347:355] + native[364:378] + native[381:406] + native[413:605])
source = support + "\n".join(color[251:315]) + functions + main
with tempfile.TemporaryDirectory(prefix="hcde1403-") as directory:
    cpp = Path(directory) / "reference.cpp"
    cpp.write_text(source)
    path = cpp.as_posix()
    linux = "/mnt/" + path[0].lower() + path[2:]
    executable = linux.removesuffix(".cpp")
    subprocess.run(["bash", "-lc", f"g++ -std=c++17 -O2 -ffp-contract=off '{linux}' -o '{executable}'"], check=True)
    output = subprocess.run(["bash", "-lc", f"'{executable}'"], capture_output=True, check=True).stdout
    destination = repo / "csharp/tests/HCDE.Client.Tests/Fixtures/player-translation1403-native.bin"
    destination.write_bytes(output)
    print(f"Wrote {len(output)} bytes for 144 native player/alternate/pillar cases")
