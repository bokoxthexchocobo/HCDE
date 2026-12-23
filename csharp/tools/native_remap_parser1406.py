#!/usr/bin/env python3
"""Exercise the extracted native range parser with a minimal scanner adapter."""
import ast
from pathlib import Path
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[2]
lines = (repo / "src/common/engine/palettecontainer.cpp").read_text().splitlines()
previous = ast.parse((repo / "csharp/tools/native_remap_ranges1405.py").read_text())
support = next(ast.literal_eval(node.value) for node in previous.body if isinstance(node, ast.Assign)
               and any(isinstance(target, ast.Name) and target.id == "support" for target in node.targets))
support = support.replace("void MakeIdentity();", "void MakeIdentity(); bool IsIdentity() const; bool operator==(const FRemapTable&) const; bool AddToTranslation(const char*);")
scanner = r'''
#include <cstring>
#include <cstdlib>
#include <string>
#include <stdexcept>
#include <cctype>
constexpr int TK_IntConst=259,TK_FloatConst=261;
struct FScanner {
    std::string data; size_t position=0; int TokenType=0,Number=0; double Float=0;
    void OpenMem(const char*,const char* text,int length) {data.assign(text,length);position=0;}
    void SetCMode(bool) {} // This adapter implements only the C-mode grammar used here.
    void ScriptError(const char* message) {throw std::runtime_error(message);}
    void TokenMustBe(int type) {if(TokenType!=type) ScriptError("Unexpected token");}
    void MustGetAnyToken() {
        while(position<data.size() && std::isspace((unsigned char)data[position])) position++;
        if(position==data.size()) ScriptError("Unexpected EOF");
        const char* first=data.c_str()+position;
        if(std::isdigit((unsigned char)*first) || (*first=='.' && std::isdigit((unsigned char)first[1]))) {
            char* end; Float=std::strtod(first,&end);
            std::string text(first,size_t(end-first));position+=text.size();
            bool hex=text.size()>1 && text[0]=='0' && (text[1]=='x'||text[1]=='X');
            bool floating=!hex && text.find_first_of(".eE")!=std::string::npos;
            TokenType=floating ? TK_FloatConst : TK_IntConst;
            Number=floating ? int(Float) : int(std::strtoll(text.c_str(),nullptr,0));
            if(!floating) Float=Number;
        } else {TokenType=(unsigned char)data[position++];}
    }
    void MustGetToken(int type) {MustGetAnyToken();TokenMustBe(type);}
};
'''
main = r'''
int main() {
    for(int i=0;i<256;i++) {
        GPalette.BaseColors[i]=0x12000000u|uint32_t((i*47&255)<<16|(i*71&255)<<8|(i*113&255));
        GPalette.Remap[i]=(i+7)&255;
    }
    const char* cases[]={
        "1:3=20:21", "3:1=21:20", "1:1=20:200",
        "0:255=[0,12,511]:[255,40,0]", "3:1=[250,1,3]:[0,0,1]",
        "1:3=%[0,.25,2]:[1.25,1,0]", "3:1=%[0,.25,2]:[1.25,1,0]",
        "0:255=#[200,100,50]", "255:0=#[200,100,50]",
        "0:255=@130[100,200,300]", "1:1=@0[255,0,0]",
        "0x1:0x3=0x14:0x15", "1:3=20:21 ignored",
        "0:256=1:2", "-1:2=1:2", "1:2=3",
        "1:2=%[-.5,0,0]:[1,1,1]", "1:2=[1,2]:[3,4,5]",
        "1:2=300:0", "1:2=#[256,511,0]"
    };
    uint32_t count=sizeof(cases)/sizeof(cases[0]);std::cout.write((char*)&count,4);
    for(const char* range:cases) {
        FRemapTable table;table.MakeIdentity();uint8_t result;
        try {result=table.AddToTranslation(range) ? 1 : 0;} catch(const std::runtime_error&) {result=2;}
        uint32_t size=std::strlen(range);std::cout.write((char*)&size,4);std::cout.write(range,size);std::cout.put(result);
        for(int i=0;i<256;i++) {std::cout.write((char*)&table.Remap[i],1);std::cout.write((char*)&table.Palette[i].value,4);}
    }
}
'''
ranges = [(332,354),(362,369),(377,393),(401,411),(419,452),(460,517),(525,571),(579,602),(610,633),(641,784),(792,813)]
source = support + scanner + "\n".join("\n".join(lines[start-1:end]) for start,end in ranges) + main
with tempfile.TemporaryDirectory(prefix="hcde1406-") as directory:
    cpp = Path(directory) / "reference.cpp"
    cpp.write_text(source)
    path = cpp.as_posix()
    linux = "/mnt/" + path[0].lower() + path[2:]
    executable = linux.removesuffix(".cpp")
    subprocess.run(["bash", "-lc", f"g++ -std=c++17 -O2 -ffp-contract=off '{linux}' -o '{executable}'"], check=True)
    output = subprocess.run(["bash", "-lc", f"'{executable}'"], capture_output=True, check=True).stdout
    destination = repo / "csharp/tests/HCDE.Client.Tests/Fixtures/remap-parser1406-native.bin"
    destination.write_bytes(output)
    print(f"Wrote {len(output)} bytes for 20 native parser cases")
