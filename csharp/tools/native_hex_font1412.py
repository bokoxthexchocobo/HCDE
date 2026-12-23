#!/usr/bin/env python3
"""Extract HEX glyph/font bodies; supply parsed glyph storage and capture texture/bitmap calls."""
import json
from pathlib import Path
import struct
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[2]
native = (repo / 'src/common/fonts/hexfont.cpp').read_text().splitlines()
console_palette = [0] + [0xff000000 | (int((0.01 if i == 1 else 0.5 + (i-2)*(0.5/17)) * 255) * 0x10101) for i in range(1,18)]
small_palette = [0] + [0xff000000 | (i*255//17)*0x10101 for i in range(1,18)]
cases = []
for first,last,definitions in [
    (65,69,[(65,[128,64,32,16,8,4,2,1]*2),(67,[128,1,64,2,32,4,16,8]*4),(69,[255]*16)]),
    (0,3,[(0,[0]*16),(2,[128,1]*16)]),
    (65534,65535,[(65535,[0]*15+[1])])
]:
    glyphs = [0]; entries = []
    for codepoint, pixels in definitions:
        entries.append([codepoint,len(glyphs)]); glyphs += [len(pixels)] + pixels
    cases.append(dict(first=first,last=last,glyphs=glyphs,map=entries))

support = r'''
#include <vector>
#include <memory>
#include <string>
#include <iostream>
#include <cstdint>
#include <cstring>
#include <cassert>
#include <climits>
template<class T>struct TArray:std::vector<T>{void Resize(unsigned n){this->resize(n);}T* Data(){return this->data();}};
struct PalEntry{union{uint32_t d;struct{uint8_t b,g,r,a;};};PalEntry(uint32_t v=0):d(v){}};
struct HexDataSource{int FirstChar=INT_MAX,LastChar=INT_MIN;TArray<uint8_t> glyphdata;unsigned glyphmap[65536]{};PalEntry ConsolePal[18],SmallPal[18];}hexdata;
struct PalettedPixels{std::vector<uint8_t> pixels;PalettedPixels(int size):pixels(size){}uint8_t* Data(){return pixels.data();}};
struct FBitmap{std::vector<int> args;std::vector<uint32_t> rgba;
    void CopyPixelData(int x,int y,uint8_t* source,int w,int h,int xp,int yp,int rotate,PalEntry* palette,void*){
        args={x,y,w,h,xp,yp,rotate};for(int yy=0;yy<h;yy++)for(int xx=0;xx<w;xx++)rgba.push_back(palette[source[xx*xp+yy*yp]].d);
    }};
struct FImageSource{enum{normal=0,luminance=1};int Width=0,Height=0,LeftOffset=0,TopOffset=0;virtual ~FImageSource()=default;
    virtual PalettedPixels CreatePalettedPixels(int,int=0)=0;virtual int CopyPixels(FBitmap*,int,int=0)=0;};
class FHexFontChar:public FImageSource{public:
    int SourceWidth;const uint8_t* SourceData;
    FHexFontChar(uint8_t*,int,int,int);PalettedPixels CreatePalettedPixels(int,int=0)override;int CopyPixels(FBitmap*,int,int=0)override;
};
'''
support += '\n'.join('\n'.join(native[a-1:b]) for a,b in [(118,126),(136,165),(167,175)])
support += r'''
class FHexFontChar2:public FHexFontChar{public:FHexFontChar2(uint8_t*,int,int,int);
    PalettedPixels CreatePalettedPixels(int,int=0)override;int CopyPixels(FBitmap*,int,int=0)override;};
'''
support += '\n'.join('\n'.join(native[a-1:b]) for a,b in [(195,198),(208,245),(247,254)])
support += r'''
struct FImageTexture{std::unique_ptr<FImageSource> image;FImageTexture(FImageSource* p):image(p){}};
struct GameTexture{std::unique_ptr<FImageTexture> texture;GameTexture(FImageTexture* p):texture(p){}};
enum class ETextureType{FontChar};GameTexture* MakeGameTexture(FImageTexture* image,void*,ETextureType){return new GameTexture(image);}
struct{std::vector<std::unique_ptr<GameTexture>> textures;void AddGameTexture(GameTexture* p){textures.emplace_back(p);}}TexMan;
struct FTranslationID{int value;static constexpr FTranslationID fromInt(int v){return {v};}operator int()const{return value;}};
constexpr FTranslationID NO_TRANSLATION=FTranslationID::fromInt(0);constexpr int CR_UNTRANSLATED=12;int NumTextColors=16;
'''
header = (repo / 'src/common/engine/palettecontainer.h').read_text()
start = header.index('inline constexpr FTranslationID MakeLuminosityTranslation(')
support += header[start:header.index('\n}',start)+2]
support += r'''
struct Character{GameTexture* OriginalPic=nullptr;int XMove=0;};
struct FFont{std::string FontName;int FirstChar=0,LastChar=0,FontHeight=0,SpaceWidth=0,GlobalKerning=0;TArray<Character> Chars;TArray<FTranslationID> Translations;
    FFont(int){}virtual ~FFont()=default;virtual void LoadTranslations()=0;};
class FHexFont:public FFont{public:
'''
support += '\n'.join('\n'.join(native[a-1:b]) for a,b in [(270,299),(307,318)])
support += '\n};\nclass FHexFont2:public FFont{public:\n'
support += '\n'.join('\n'.join(native[a-1:b]) for a,b in [(335,363),(371,382)])
support += '\n};\n'
support += '\n'.join('\n'.join(native[a-1:b]) for a,b in [(392,396),(404,408),(416,426)])
support += r'''
template<class T>void Ints(const T& values){std::cout<<'[';bool comma=false;for(auto v:values){if(comma)std::cout<<',';comma=true;std::cout<<int64_t(v);}std::cout<<']';}
void Dump(FFont& f){std::cout<<"{\"name\":\""<<f.FontName<<"\",\"metadata\":["<<f.FirstChar<<','<<f.LastChar<<','<<f.FontHeight<<','<<f.SpaceWidth<<','<<f.GlobalKerning<<"],\"registrations\":"<<TexMan.textures.size()<<",\"translations\":";Ints(f.Translations);
    std::cout<<",\"chars\":[";for(unsigned i=0;i<f.Chars.size();i++){if(i)std::cout<<',';auto c=f.Chars[i];std::cout<<"{\"move\":"<<c.XMove<<",\"image\":";
        if(!c.OriginalPic)std::cout<<"null";else{auto image=static_cast<FHexFontChar*>(c.OriginalPic->texture->image.get());auto pixels=image->CreatePalettedPixels(1,7);FBitmap bitmap;image->CopyPixels(&bitmap,1,7);
            std::cout<<"{\"metadata\":["<<image->SourceWidth<<','<<image->Width<<','<<image->Height<<','<<image->LeftOffset<<','<<image->TopOffset<<"],\"pixels\":";Ints(pixels.pixels);std::cout<<",\"copy\":";Ints(bitmap.args);std::cout<<",\"rgba\":";Ints(bitmap.rgba);std::cout<<'}';}std::cout<<'}';}
    std::cout<<"]}";
}
int main(){std::cout<<'[';
'''
blocks = []
for case_index,case in enumerate(cases):
    code = ['{hexdata=HexDataSource{};',f'hexdata.FirstChar={case["first"]};hexdata.LastChar={case["last"]};',
            'hexdata.glyphdata.assign({'+','.join(map(str,case['glyphs']))+'});']
    for cp,offset in case['map']: code.append(f'hexdata.glyphmap[{cp}]={offset};')
    for i,(console,small) in enumerate(zip(console_palette,small_palette,strict=True)):
        code.append(f'hexdata.ConsolePal[{i}]={console}u;hexdata.SmallPal[{i}]={small}u;')
    code += [("std::cout<<',';" if case_index else '') + r'''std::cout<<"{\"console\":";''',
             'TexMan.textures.clear();std::unique_ptr<FFont> console(CreateHexLumpFont("fixture",9));console->LoadTranslations();Dump(*console);',
             r'''std::cout<<",\"small\":";''',
             'TexMan.textures.clear();std::unique_ptr<FFont> small(CreateHexLumpFont2("fixture",9));small->LoadTranslations();Dump(*small);',
             r'''std::cout<<",\"lookup\":[";for(int cp=hexdata.FirstChar;cp<=hexdata.LastChar;cp++){if(cp!=hexdata.FirstChar)std::cout<<',';auto ptr=GetHexChar(cp);if(!ptr)std::cout<<"null";else{std::vector<int> raw(ptr,ptr+ptr[0]+1);Ints(raw);}}std::cout<<"]}";}''']
    blocks.append('\n'.join(code))
with tempfile.TemporaryDirectory(prefix='hcde1412-') as directory:
    cpp = Path(directory) / 'reference.cpp'; cpp.write_text(support+'\n'.join(blocks)+"std::cout<<']';}")
    path = cpp.as_posix(); linux = '/mnt/'+path[0].lower()+path[2:]; executable = linux.removesuffix('.cpp')
    subprocess.run(['bash','-lc',f"g++ -std=c++17 -O2 -ffp-contract=off '{linux}' -o '{executable}'"],check=True)
    result = subprocess.run(['bash','-lc',f"'{executable}'"],capture_output=True,text=True,check=True)
    expected = json.loads(result.stdout)
    for case in expected:
        for name in ['console','small']:
            for char in case[name]['chars']:
                if char['image']:
                    image=char['image'];image['pixels']=bytes(image['pixels']).hex()
                    image['rgba']=struct.pack('<'+'I'*len(image['rgba']),*image['rgba']).hex()
        case['lookup']=[None if v is None else bytes(v).hex() for v in case['lookup']]
    target = repo / 'csharp/tests/HCDE.Client.Tests/Fixtures/hex-font1412-native.json'
    target.write_text(json.dumps(dict(consolePalette=console_palette,smallPalette=small_palette,cases=cases,expected=expected),indent=2)+'\n')
    print('Wrote three extracted-native HEX font cases with complete indexed/ARGB pixels, metadata, registration and translations')
