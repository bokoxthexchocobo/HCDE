#!/usr/bin/env python3
"""Extract active character drawing and text layout, with captured renderer/font/tag callees."""
import json
from pathlib import Path
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[2]
native = (repo / 'src/common/2d/v_drawtext.cpp').read_text().splitlines()
defaults = dict(kind='text', normal=1, character=65, font=True, reject=False, color=0x804080c0, translation=0,
                sx=1,sy=1,px=1,py=1,cellx=0,celly=0,mono=0,spacing=0,maximum=100,
                bytes=[65,66,0],wide=[])
cases = [defaults | c for c in [
    {}, dict(bytes=[65,32,63,66,10,65,0],spacing=2,sx=2,px=0.75,sy=2,py=0.75),
    dict(bytes=[65,28,65,66,28,43,65,28,63,66,28,45,65,0],normal=0),
    dict(bytes=[65,28,66,66,0],normal=-1,translation=900),
    dict(mono=1,spacing=5,cellx=10), dict(mono=2,spacing=5,bytes=[65,10,66,0]),
    dict(mono=3,spacing=5,bytes=[65,10,66,0]),
    dict(bytes=[65,63,66,0],cellx=11,celly=5,sy=2,py=0.75),
    dict(bytes=[0xe2,0x82,0xac,65,0],maximum=1), dict(bytes=[0x80,0xc0,65,0]),
    dict(kind='wide',wide=[0x1f600,65,0],maximum=1), dict(kind='wide',wide=[65,28,66,10,65,0],mono=2,spacing=5),
    dict(maximum=0,normal=99,sy=2,py=0.5), dict(normal=-1),
    dict(kind='direct'), dict(kind='vm',normal=99), dict(kind='direct',normal=-1,translation=900),
    dict(kind='vm',normal=-1,translation=0), dict(kind='vm',reject=True),
    dict(kind='direct',character=32), dict(kind='vm',font=False),
]]
support = r'''
#include <vector>
#include <map>
#include <string>
#include <cstdint>
#include <cstring>
#include <cstdarg>
#include <iostream>
struct PalEntry{union{uint32_t d;struct{uint8_t b,g,r,a;};};PalEntry(uint32_t v=0):d(v){}
    PalEntry(int aa,int rr,int gg,int bb):d(uint32_t(aa)<<24|uint32_t(rr)<<16|uint32_t(gg)<<8|uint32_t(bb)){}operator uint32_t()const{return d;}};
using FTranslationID=int;using EColorRange=int;
constexpr int CR_UNDEFINED=-1,CR_NATIVEPAL=-1,CR_UNTRANSLATED=12,NO_TRANSLATION=0,INVALID_TRANSLATION=-1,TEXTCOLOR_ESCAPE=28,DrawTexture_Normal=0;
int NumTextColors=16;
enum EMonospacing{Off,CellLeft,CellCenter,CellRight};
struct DrawParms{int scalex=1,scaley=1;double patchscalex=1,patchscaley=1;int cellx=0,celly=0,monospace=0,spacing=0,maxstrlen=100;
    int TranslationId=0;PalEntry color=0xffffffff;double x=0,y=0,destwidth=0,destheight=0,left=0;};
struct FGameTexture{int id,w,h;double left=1.25,top=2;};
std::vector<std::vector<int64_t>> queries,translations,tags,draws,colors,sets;
int64_t Bits(double d){int64_t v;std::memcpy(&v,&d,8);return v;}
std::vector<int64_t> Params(const DrawParms& p){return {p.TranslationId,p.color.d,Bits(p.x),Bits(p.y),Bits(p.destwidth),Bits(p.destheight),Bits(p.left),p.cellx,p.celly,p.monospace,p.spacing,p.maxstrlen};}
struct FFont{std::map<int,FGameTexture> textures;
    int GetHeight(){return 10;}int GetDefaultKerning(){return 1;}
    FGameTexture* GetChar(int c,int range,int* width){*width=c%5+3;bool missing=c==32||c==63;
        queries.push_back({c,range,*width,missing?-1:c});if(missing)return nullptr;
        auto p=textures.emplace(c,FGameTexture{c,*width+2,8});return &p.first->second;}
    int GetColorTranslation(int range,PalEntry* color){uint32_t value=range==1?0x80c86432u:range==2?0x4032c864u:range==12?0xffffffffu:0xc0804020u;
        *color=value;translations.push_back({range,100+range,value});return 100+range;}
};
struct F2DDrawer{void AddTexture(FGameTexture* pic,const DrawParms& p){auto row=Params(p);row.insert(row.begin(),pic->id);draws.push_back(row);}};
struct Va_List{va_list list;};struct VMVa_List{std::vector<int> values;int position=0;};
int ListGetInt(VMVa_List& v){return v.values[v.position++];}
DrawParms prototype;bool reject=false;int directConsumed=0;
void Stamp(DrawParms* p,FGameTexture* pic,double x,double y){p->x=x;p->y=y;p->destwidth=pic->w*p->scalex*p->patchscalex;p->destheight=pic->h*p->scaley*p->patchscaley;p->left=pic->left;}
bool ParseDrawTextureTags(F2DDrawer*,FGameTexture* pic,double x,double y,int tag,Va_List& v,DrawParms* p,int){
    int next=va_arg(v.list,int);directConsumed++;tags.push_back({tag,next,Bits(x),Bits(y)});*p=prototype;Stamp(p,pic,x,y);return !reject;}
bool ParseDrawTextureTags(F2DDrawer*,FGameTexture* pic,double x,double y,int tag,VMVa_List& v,DrawParms* p,int){
    int next=ListGetInt(v);tags.push_back({tag,next,Bits(x),Bits(y)});*p=prototype;Stamp(p,pic,x,y);return !reject;}
void SetTextureParms(F2DDrawer*,DrawParms* p,FGameTexture* pic,double x,double y){sets.push_back({pic->id,Bits(x),Bits(y)});Stamp(p,pic,x,y);}
int V_ParseFontColor(const uint8_t*& p,int normal,int bold){int c=*p++;int result=c=='-'?normal:c=='+'?bold:c=='A'?1:c=='B'?2:CR_UNDEFINED;
    colors.push_back({normal,bold,c,result});return result;}
int V_ParseFontColor(const char32_t*&,int,int){return CR_UNTRANSLATED;}
int GetCharFromString(const char32_t*& p){return *p++;}
'''
utf8 = (repo / 'src/common/utility/utf8.cpp').read_text()
def body(text, signature):
    start = text.index(signature); opening = text.index('{',start); depth=0
    for end in range(opening,len(text)):
        depth += (text[end]=='{')-(text[end]=='}')
        if depth==0:return text[start:end+1]
    raise ValueError(signature)
support += body(utf8,'int utf8_decode(')+'\n'
start = utf8.index('uint16_t win1252map[]')
support += utf8[start:utf8.index('};',start)+2]+'\n'
support += body(utf8,'int GetCharFromString(')+'\n'
support += '\n'.join('\n'.join(native[a-1:b]) for a,b in [(156,184),(186,209)])
support += '\ntemplate<class chartype>\n'+'\n'.join(native[256:354])
support += r'''
template<class T>void Ints(const T& values){std::cout<<'[';bool comma=false;for(auto v:values){if(comma)std::cout<<',';comma=true;std::cout<<v;}std::cout<<']';}
void Rows(const std::vector<std::vector<int64_t>>& rows){std::cout<<'[';for(unsigned i=0;i<rows.size();i++){if(i)std::cout<<',';Ints(rows[i]);}std::cout<<']';}
void Dump(int consumed,bool final){std::cout<<"{\"queries\":";Rows(queries);std::cout<<",\"translations\":";Rows(translations);std::cout<<",\"tags\":";Rows(tags);std::cout<<",\"draws\":";Rows(draws);std::cout<<",\"colors\":";Rows(colors);std::cout<<",\"sets\":";Rows(sets);std::cout<<",\"consumed\":"<<consumed<<",\"final\":";
    if(final)Ints(Params(prototype));else std::cout<<"null";std::cout<<'}';}
int main(){std::cout<<'[';
'''
blocks=[]
for i,c in enumerate(cases):
    code=['{queries.clear();translations.clear();tags.clear();draws.clear();colors.clear();sets.clear();directConsumed=0;prototype=DrawParms{};FFont font;F2DDrawer drawer;',f'reject={int(c["reject"])};']
    for field,key in [('scalex','sx'),('scaley','sy'),('patchscalex','px'),('patchscaley','py'),('cellx','cellx'),('celly','celly'),('monospace','mono'),('spacing','spacing'),('maxstrlen','maximum'),('TranslationId','translation')]:
        code.append(f'prototype.{field}={c[key]};')
    code.append(f'prototype.color={c["color"]}u;')
    font='&font' if c['font'] else 'nullptr'
    if c['kind']=='direct':code.append(f'DrawChar(&drawer,{font},{c["normal"]},10.25,20.5,{c["character"]},10,20,30);int consumed=directConsumed;')
    elif c['kind']=='vm':code.append(f'VMVa_List args{{{{10,20,30}},0}};DrawChar(&drawer,{font},{c["normal"]},10.25,20.5,{c["character"]},args);int consumed=args.position;')
    elif c['kind']=='wide':code.append(f'char32_t text[]={{{",".join(map(str,c["wide"]))}}};DrawTextCommon(&drawer,&font,{c["normal"]},10.25,20.5,text,prototype);int consumed=0;')
    else:code.append(f'uint8_t text[]={{{",".join(map(str,c["bytes"]+[0,0,0,0]))}}};DrawTextCommon(&drawer,&font,{c["normal"]},10.25,20.5,text,prototype);int consumed=0;')
    code.append(("std::cout<<',';" if i else '')+f'Dump(consumed,{str(c["kind"] in ["text","wide"]).lower()});'+'}')
    blocks.append('\n'.join(code))
with tempfile.TemporaryDirectory(prefix='hcde1413-') as directory:
    cpp=Path(directory)/'reference.cpp';cpp.write_text(support+'\n'.join(blocks)+"std::cout<<']';}")
    path=cpp.as_posix();linux='/mnt/'+path[0].lower()+path[2:];executable=linux.removesuffix('.cpp')
    subprocess.run(['bash','-lc',f"g++ -std=c++17 -O2 -ffp-contract=off '{linux}' -o '{executable}'"],check=True)
    result=subprocess.run(['bash','-lc',f"'{executable}'"],capture_output=True,text=True,check=True)
    target=repo/'csharp/tests/HCDE.Client.Tests/Fixtures/draw-text1413-native.json'
    target.write_text(json.dumps(dict(cases=cases,expected=json.loads(result.stdout)),indent=2)+'\n')
    print(f'Wrote {len(cases)} extracted-native character/text cases with exact coordinate bits and renderer/font/tag traces')
