#!/usr/bin/env python3
"""Run all four actual v_blend.cpp functions through typed renderer/VM adapters."""
import json
from pathlib import Path
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[2]
native = (repo / 'src/rendering/2d/v_blend.cpp').read_text().splitlines()
defaults = dict(camera=1, inventory=[], pain=0, damage=0, bonus=0, poison=0, hazard=0, ice=False,
                powerup=1, pickup=1, blood=1, underwater=1, smooth=False, strength=0.6, palette=0,
                selfmap=0, globalmap=0, truecolor=False, conversion=0, height=False, floorside=0,
                ceilside=0, bottom=0, top=0, mid=0, floors3d=False, lights=[], fadecolor=0, z=60,
                fixedmap=-1, extra=0, fixedlight=-1, force=False, mode=0, renderer=0, enhanced=False,
                fadeto=[0,0,0,0], consolefade=[0,0,0,0], radio=False, radiostrength=0,
                ao=False, aostrength=0, maxalpha=0.5, maxpain=175)
overrides = [
    dict(camera=0),
    dict(inventory=[None,0,0x4080ff20,0x803020ff], pain=0xffff4020, damage=25, bonus=12, poison=22, hazard=128, ice=True, smooth=True, strength=1),
    dict(inventory=[0xff20ff80], powerup=1.6, pain=0xc0ff0000, damage=200, poison=64, hazard=561, ice=True, palette=14),
    dict(hazard=1, palette=8), dict(hazard=8, palette=8),
    dict(camera=0, height=True, floorside=-1, bottom=0x80336699),
    dict(camera=0, height=True, floorside=1, ceilside=-1, top=0xff306090),
    dict(camera=0, height=True, floorside=0, ceilside=1, mid=0x00112233, truecolor=True, conversion=0x408090a0),
    dict(camera=0, globalmap=0xff000000), dict(selfmap=0xa04080ff, underwater=0.3),
    dict(floors3d=True, lights=[[100,0x80ff0000,True,True],[50,0x0000ff00,False,True]]),
    dict(floors3d=True, lights=[[100,0x80402010,False,False]], fadecolor=0x80402010, truecolor=True),
    dict(floors3d=True, z=50, lights=[[100,0x80ff0000,False,False],[50,0x400000ff,True,False]]),
    dict(fixedmap=2, selfmap=0x80ff0000, radio=True, radiostrength=1, inventory=[0x408080ff]),
    dict(extra=-2147483648, selfmap=0x80ff0000, ao=True, aostrength=1),
    dict(fixedlight=4, mode=1, renderer=4, enhanced=True),
    dict(force=True, mode=1, renderer=0, enhanced=True), dict(force=True, mode=2),
    dict(camera=2, consolefade=[0.2,0.4,0.6,0.3], selfmap=0x40112233, poison=60),
    dict(fadeto=[0.8,0.1,0.2,0.3], radio=True, radiostrength=2, ao=True, aostrength=0.75, pain=0xffff0000, damage=100),
    dict(camera=0, consolefade=[1,0,0,1], ao=True, aostrength=1),
    dict(poison=-5, hazard=-8, palette=14),
    dict(pain=0xffff0000, damage=100, maxpain=-5, maxalpha=0.2),
    dict(inventory=[0xff00ff00], powerup=0, bonus=1, pickup=0.3, pain=0xffff0000, damage=1, blood=0.25),
]
cases = [defaults | values for values in overrides]
support = r'''
#include <vector>
#include <functional>
#include <algorithm>
#include <cstdint>
#include <cstring>
#include <climits>
#include <iostream>
using std::min;using std::clamp;
template<class T>struct TArray:std::vector<T>{unsigned Size()const{return this->size();}};
struct PalEntry{union{uint32_t d;struct{uint8_t b,g,r,a;};};PalEntry(uint32_t x=0):d(x){}
    PalEntry(int aa,int rr,int gg,int bb):d(uint32_t(aa)<<24|uint32_t(uint8_t(rr))<<16|uint32_t(uint8_t(gg))<<8|uint8_t(bb)){}
    operator uint32_t()const{return d;}};
struct Pos{double X,Y,Z;};struct Plane{double height=0;int side=0;double ZatPoint(Pos)const{return height;}int PointOnSide(Pos)const{return side;}};
struct Caster{int flags;};constexpr int FF_FADEWALLS=1;
struct lightlist_t{Plane plane;Caster* caster;PalEntry blend;};
struct XFloorData{TArray<int> ffloors;TArray<lightlist_t> lightlist;};struct Extra{XFloorData XFloor;};
struct Level{uint32_t hazardflash=0xa0204080,hazardcolor=0x40306090,globalcolormap=0;};
struct sector_t{Extra* e;sector_t* heightsec=nullptr;struct Level* Level;Plane floorplane,ceilingplane;PalEntry bottommap,topmap,midmap,selfmap;struct{PalEntry FadeColor;}Colormap;
    sector_t* GetHeightSec(){return heightsec;}};
struct player_t;struct AActor{struct Level* Level;AActor* Inventory=nullptr;player_t* player=nullptr;int DamageType=0;
    std::function<uint32_t()> GetBlend,GetPainFlash;};
enum EFullbrightMode{FBMODE_NONE,FBMODE_TORCH,FBMODE_NIGHTVISION};
struct player_t{AActor* mo=nullptr;AActor* camera=nullptr;uint32_t bonuscount=0,damagecount=0;int poisoncount=0,hazardcount=0;
    int fixedcolormap=-1,extralight=0,fixedlightlevel=-1;bool bForceFullbright=false;EFullbrightMode mode=FBMODE_NONE;
    float BlendR=0,BlendG=0,BlendB=0,BlendA=0;EFullbrightMode GetFullbrightMode(){return mode;}};
constexpr int NAME_Ice=1,NOFIXEDCOLORMAP=-1,TICRATE=35,PF_POISON=2,PF_ICE=4,PF_HAZARD=8;
struct VMValue{AActor* actor;VMValue(AActor* a):actor(a){}};struct VMReturn{int* output;VMReturn(int* p):output(p){}};
void VMCall(std::function<uint32_t()> func,VMValue*,int,VMReturn* ret,int){*ret->output=int(func());}
#define IFVIRTUALPTRNAME(obj,base,name) if(auto func=(obj)->name)
#define RPART(c) (((c)>>16)&255)
#define GPART(c) (((c)>>8)&255)
#define BPART(c) ((c)&255)
struct{uint32_t pickupcolor=0xd7ba45;}gameinfo;
float powerup_fade_scalar=1,pickup_fade_scalar=1,blood_fade_scalar=1,underwater_fade_scalar=1;
bool r_view_pain_smooth=false,r_fakeradio=false,r_geom_ao=false,gl_enhanced_nightvision=false;
float painStrength=0.6f,radioStrength=0,aoStrength=0;
float *r_view_pain_smooth_strength=&painStrength,*r_fakeradio_strength=&radioStrength,*r_geom_ao_strength=&aoStrength;
int paletteflash=0,vid_rendermode=0,consoleplayer=0;player_t players[1];struct{struct Pos Pos;}r_viewpoint;
bool truecolor=false;PalEntry conversion;bool V_IsTrueColor(){return truecolor;}int conversions=0;
PalEntry R_BlendForColormap(PalEntry){conversions++;return conversion;}
struct FVector4{float X,Y,Z,W;};struct Command{uint32_t color;float alpha;bool multiply;int x,y,w,h;};
struct Drawer{int GetWidth(){return 320;}int GetHeight(){return 200;}} drawer;Drawer* twod=&drawer;
constexpr int STYLE_Multiply=0;int LegacyRenderStyles[1];std::vector<Command> commands;
void Dim(Drawer*,PalEntry c,float a,int x,int y,int w,int h,int* style=nullptr){commands.push_back({c.d,a,style!=nullptr,x,y,w,h});}
'''
smooth = (repo / 'src/r_view_pain_smooth.cpp').read_text()
start = smooth.index('float HCDEViewPainSmoothScale(')
support += smooth[start:smooth.index('\n}', start)+2]
table_start = next(i for i,line in enumerate(native) if line.startswith('static uint8_t DamageToAlpha'))
table_end = next(i for i in range(table_start,len(native)) if native[i].strip() == '};')
support += '\n' + '\n'.join(native[table_start:table_end+1])
support += '\n' + '\n'.join('\n'.join(native[a-1:b]) for a,b in [(81,94),(102,236),(244,402),(410,422)])
support += r'''
uint32_t Bits(float f){uint32_t v;std::memcpy(&v,&f,4);return v;}
void Floats(float* f){std::cout<<'['<<Bits(f[0])<<','<<Bits(f[1])<<','<<Bits(f[2])<<','<<Bits(f[3])<<']';}
int main(){std::cout<<'[';
'''
def fl(value):
    return str(float(value)) + 'f'

blocks = []
for i,c in enumerate(cases):
    code = ['{Level level;Extra extra;sector_t sector{};sector.e=&extra;sector.Level=&level;sector.floorplane.height=0;',
            'sector_t height{};sector.heightsec=nullptr;AActor pawn{},other{};pawn.Level=&level;other.Level=&level;player_t p{};p.mo=&pawn;pawn.player=&p;players[0]=player_t{};',
            'r_viewpoint.Pos={1,2,'+str(c['z'])+'};commands.clear();conversions=0;',
            f'std::vector<AActor> inventory({len(c["inventory"])});']
    for name,key in [('powerup_fade_scalar','powerup'),('pickup_fade_scalar','pickup'),('blood_fade_scalar','blood'),('underwater_fade_scalar','underwater'),('painStrength','strength'),('radioStrength','radiostrength'),('aoStrength','aostrength')]:
        code.append(f'{name}={fl(c[key])};')
    for name,key in [('r_view_pain_smooth','smooth'),('r_fakeradio','radio'),('r_geom_ao','ao'),('gl_enhanced_nightvision','enhanced'),('truecolor','truecolor')]:
        code.append(f'{name}={int(c[key])};')
    for name,key in [('paletteflash','palette'),('vid_rendermode','renderer'),('level.globalcolormap','globalmap'),('conversion','conversion'),('sector.selfmap','selfmap'),('sector.Colormap.FadeColor','fadecolor')]:
        code.append(f'{name}={c[key]}u;' if c[key]>=0 else f'{name}={c[key]};')
    for name,key in [('bonuscount','bonus'),('damagecount','damage'),('poisoncount','poison'),('hazardcount','hazard'),('fixedcolormap','fixedmap'),('extralight','extra'),('fixedlightlevel','fixedlight'),('bForceFullbright','force')]:
        code.append(f'p.{name}={int(c[key])};')
    code += [f'p.mode=EFullbrightMode({c["mode"]});pawn.DamageType={int(c["ice"])};', f'pawn.GetPainFlash=[]{{return uint32_t({c["pain"]}u);}};']
    for j,value in enumerate(c['inventory']):
        if value is not None: code.append(f'inventory[{j}].GetBlend=[]{{return uint32_t({value}u);}};')
        if j+1<len(c['inventory']): code.append(f'inventory[{j}].Inventory=&inventory[{j+1}];')
    if c['inventory']: code.append('pawn.Inventory=&inventory[0];')
    for field,value in zip(['BlendR','BlendG','BlendB','BlendA'],c['fadeto'],strict=True): code.append(f'p.{field}={fl(value)};')
    for field,value in zip(['BlendR','BlendG','BlendB','BlendA'],c['consolefade'],strict=True): code.append(f'players[0].{field}={fl(value)};')
    code.append('players[0].camera=' + ('nullptr' if c['camera']==0 else '&pawn' if c['camera']==1 else '&other') + ';')
    if c['height']:
        code += ['sector.heightsec=&height;', f'height.floorplane.side={c["floorside"]};height.ceilingplane.side={c["ceilside"]};',
                 f'height.bottommap={c["bottom"]}u;height.topmap={c["top"]}u;height.midmap={c["mid"]}u;']
    if c['floors3d']: code.append('extra.XFloor.ffloors.push_back(1);')
    code.append(f'std::vector<Caster> casters({len(c["lights"])});')
    for j,(z,color,has_caster,fade) in enumerate(c['lights']):
        code.append(f'casters[{j}].flags={int(fade)};extra.XFloor.lightlist.push_back({{{{{z},0}},{"&casters["+str(j)+"]" if has_caster else "nullptr"},{color}u}});')
    code += ['float playerblend[4]={0.2f,0.3f,0.4f,0.25f};', f'V_AddPlayerBlend(&p,playerblend,{fl(c["maxalpha"])},{c["maxpain"]});',
             'PalEntry mod;auto result=V_CalcBlend(&sector,&mod);V_DrawBlend(&sector);',
             ("std::cout<<',';" if i else '') + r'''std::cout<<"{\"player\":";''']
    code += [r'''Floats(playerblend);std::cout<<",\"calc\":["<<Bits(result.X)<<','<<Bits(result.Y)<<','<<Bits(result.Z)<<','<<Bits(result.W)<<"],\"mod\":"<<mod.d<<",\"conversions\":"<<conversions<<",\"draw\":[";''',
             r'''for(unsigned j=0;j<commands.size();j++){if(j)std::cout<<',';auto d=commands[j];std::cout<<'['<<d.color<<','<<Bits(d.alpha)<<','<<d.multiply<<','<<d.x<<','<<d.y<<','<<d.w<<','<<d.h<<']';}std::cout<<"]}";}''']
    blocks.append('\n'.join(code))
with tempfile.TemporaryDirectory(prefix='hcde1411-') as directory:
    cpp = Path(directory) / 'reference.cpp'; cpp.write_text(support + '\n'.join(blocks) + "std::cout<<']';}")
    path = cpp.as_posix(); linux = '/mnt/' + path[0].lower() + path[2:]; executable = linux.removesuffix('.cpp')
    subprocess.run(['bash','-lc',f"g++ -std=c++17 -O2 -ffp-contract=off '{linux}' -o '{executable}'"],check=True)
    result = subprocess.run(['bash','-lc',f"'{executable}'"],capture_output=True,text=True,check=True)
    target = repo / 'csharp/tests/HCDE.Client.Tests/Fixtures/view-blend1411-native.json'
    target.write_text(json.dumps(dict(cases=cases,expected=json.loads(result.stdout)),indent=2)+'\n')
    print(f'Wrote {len(cases)} extracted-native full blend cases with exact float bits and draw commands')
