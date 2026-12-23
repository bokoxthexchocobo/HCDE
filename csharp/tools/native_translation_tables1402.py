#!/usr/bin/env python3
"""Extract and run the chunk 1402 native functions to generate a table oracle."""
from pathlib import Path
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[2]
native = (repo / "src/r_data/r_translate.cpp").read_text().splitlines()
support = r'''
#include <vector>
#include <map>
#include <algorithm>
#include <cstdint>
#include <iostream>
#include <stdexcept>
using std::max;
struct PalEntry {
    union { uint32_t value; struct { uint8_t b,g,r,a; }; };
    PalEntry(uint32_t v=0):value(v){}
    PalEntry(int a,int r,int g,int b):b(b),g(g),r(r),a(a){}
    operator uint32_t() const {return value;}
};
struct FRemapTable {
    uint8_t Remap[256]{}; PalEntry Palette[256];
    void MakeIdentity();
};
template<class T> struct TArray : std::vector<T> {
    unsigned Size() const {return this->size();}
    unsigned Push(const T& value) {this->push_back(value); return this->size()-1;}
};
struct PaletteStore {
    PalEntry BaseColors[256]; FRemapTable IceMap;
    std::map<int,std::vector<FRemapTable>> slots;
    void PushIdentityTable(int slot) {FRemapTable table; table.MakeIdentity(); slots[slot].push_back(table);}
    void AddTranslation(int slot,FRemapTable* table,int count=1) {
        for(int i=0;i<count;i++) slots[slot].push_back(table[i]);
    }
} GPalette;
void FRemapTable::MakeIdentity() {
    for(int i=0;i<256;i++) {Remap[i]=i; Palette[i]=GPalette.BaseColors[i]; if(i) Palette[i].a=255;}
}
struct {int Pick(int r,int g,int b) {return (r*3+g*5+b*7)&255;}} ColorMatcher;
struct {int gametype;} gameinfo;
struct FLevelLocals {static const int BODYQUESIZE=32;};
constexpr int MAXPLAYERS=64, MAX_DECORATE_TRANSLATIONS=65535;
constexpr int GAME_DoomChex=17,GAME_Heretic=2,GAME_Strife=8;
constexpr int TRANSLATION_Players=1,TRANSLATION_PlayersExtra=2,TRANSLATION_Standard=3;
constexpr int TRANSLATION_PlayerCorpses=6,TRANSLATION_Blood=8,TRANSLATION_RainPillar=9;
using FTranslationID=int;
int TRANSLATION(int slot,unsigned index) {return (slot<<16)|index;}
uint32_t MAKEARGB(int a,int r,int g,int b) {return uint32_t(a)<<24|r<<16|g<<8|b;}
void I_Error(const char* message) {throw std::runtime_error(message);}
TArray<PalEntry> BloodTranslationColors;
'''
main = r'''
void Write(const FRemapTable& table) {
    for(int i=0;i<256;i++) {
        std::cout.write((const char*)&table.Remap[i],1);
        std::cout.write((const char*)&table.Palette[i].value,4);
    }
}
int main() {
    for(int i=0;i<256;i++) {
        GPalette.BaseColors[i]=uint32_t((i*47&255)<<16|(i*71&255)<<8|(i*113&255));
        GPalette.IceMap.Remap[i]=255-i;
        GPalette.IceMap.Palette[i]=0x7f000000u|i;
    }
    for(int game : {1,16,2,8,4,0,3}) {
        GPalette.slots.clear(); gameinfo.gametype=game;
        R_InitTranslationTables();
        for(const auto& table:GPalette.slots[TRANSLATION_Standard]) Write(table);
    }
    for(uint32_t color : {0x11804723u,0xff804723u,0u,0xff0000u,0xffffffu,0x123456u}) {
        int id=CreateBloodTranslation(color);
        std::cout.write((const char*)&id,4);
        Write(GPalette.slots[TRANSLATION_Blood][id&65535]);
    }
}
'''
source = support + "\n".join(native[167:207]) + "\n" + "\n".join(native[216:339]) + main
with tempfile.TemporaryDirectory(prefix="hcde1402-") as directory:
    cpp = Path(directory) / "reference.cpp"
    cpp.write_text(source)
    path = cpp.as_posix()
    linux = "/mnt/" + path[0].lower() + path[2:]
    executable = linux.removesuffix(".cpp")
    subprocess.run(["bash", "-lc", f"g++ -std=c++17 -O2 '{linux}' -o '{executable}'"], check=True)
    result = subprocess.run(["bash", "-lc", f"'{executable}'"], capture_output=True, check=True)
    target = repo / "csharp/tests/HCDE.Client.Tests/Fixtures/translation-tables1402-native.bin"
    target.parent.mkdir(exist_ok=True)
    target.write_bytes(result.stdout)
    print(f"Wrote {len(result.stdout)} bytes: seven games and six blood color requests")
