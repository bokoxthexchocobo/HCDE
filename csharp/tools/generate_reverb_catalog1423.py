#!/usr/bin/env python3
"""Generate uncredited reverb field/preset data from native declarations."""
import json
from pathlib import Path
import re

repo=Path(__file__).resolve().parents[2]
def catalog_spec():
    text=(repo/'src/common/audio/sound/s_environment.cpp').read_text()
    header=(repo/'src/common/audio/sound/i_soundinternal.h').read_text()
    props=re.search(r'struct REVERB_PROPERTIES\s*\{(.*?)\};',header,re.S).group(1)
    members=re.findall(r'\b(unsigned int|int|float)\s+(\w+)\s*;',props)
    rows=re.search(r'FReverbField ReverbFields\[\]\s*=\s*\{(.*?)\n\};',text,re.S).group(1)
    names=re.findall(r'"([^"]*)"',re.search(r'const char \*ReverbFieldNames.*?=\s*\{(.*?)\n\};',text,re.S).group(1))[:-1]
    fields=[]
    for name,row in zip(names,re.findall(r'\{([^{}]+)\}',rows)):
        low,high,fp,ip,flag=[x.strip() for x in row.split(',')]
        fields.append(dict(name=name,min=int(low),max=int(high),kind='Float' if fp!='0' else 'Integer' if ip!='0' else 'Flag',
                           member=(fp if fp!='0' else ip).split('::')[-1],flag=int(flag)))
    assert len(fields)==37
    presets=[]
    for symbol,body in re.findall(r'static ReverbContainer (\w+)\s*=\s*\{(.*?)\n\};',text,re.S):
        body=re.sub(r'//[^\n]*','',body)
        values=re.search(r'\{([^{}]*)\}',body)
        prefix=[x.strip() for x in body[:values.start()].split(',') if x.strip()]
        numbers=[x.strip() for x in values.group(1).split(',')]
        assert len(numbers)==len(members)
        presets.append(dict(symbol=symbol,next=prefix[0].lstrip('&'),name=json.loads(prefix[1]),id=int(prefix[2],0),
                            water='true' in body[values.end():],values=dict(zip([n for _,n in members],numbers))))
    defaults=re.findall(r'&(\w+)',re.search(r'ReverbContainer \*DefaultEnvironments\[26\]\s*=\s*\{(.*?)\n\};',text,re.S).group(1))
    assert len(presets)==33 and len(defaults)==26
    return fields,presets,defaults

def generate():
    fields,presets,defaults=catalog_spec()
    lines=['// Generated native field/preset data; no native LOC credit.','using static HCDE.Client.VmReverb1423Slice;',
           'using Environment = HCDE.Client.VmReverb1423Slice.Environment;',
           'namespace HCDE.Client;','internal static class VmReverbCatalog1423Data','{','    internal static readonly Field[] Fields = [']
    lines += [f'        new({json.dumps(f["name"])}, {f["min"]}, {f["max"]}, ValueKind.{f["kind"]}, {f["flag"]}),' for f in fields]
    lines += ['    ];','    private static Environment Preset(string name, int id, bool water, uint flags, int[] ints, float[] floats)',
              '    {','        var properties = new Properties { Flags = flags };','        var integer = 0; var single = 0;',
              '        for (var i = 0; i < Fields.Length; i++)','        {',
              '            if (Fields[i].Kind == ValueKind.Integer) properties.SetInteger(i, ints[integer++]);',
              '            else if (Fields[i].Kind == ValueKind.Float) properties.SetFloat(i, floats[single++]);','        }',
              '        return new(name, id, true, properties, water);','    }',
              '    internal static (Environment Off, Environment[] Defaults) Create()','    {']
    for p in presets:
        ints=', '.join(p['values'][f['member']] for f in fields if f['kind']=='Integer')
        floats=', '.join(p['values'][f['member']] for f in fields if f['kind']=='Float')
        flags=int(p['values']['Flags'],0)
        assert int(p['values']['Instance'])==0
        lines.append(f'        var n_{p["symbol"]} = Preset({json.dumps(p["name"])}, {p["id"]}, {str(p["water"]).lower()}, {flags}u, [{ints}], [{floats}]);')
    for p in presets:
        if p['next']!='NULL': lines.append(f'        n_{p["symbol"]}.Next = n_{p["next"]};')
    lines += ['        return (n_Off, ['+', '.join('n_'+n for n in defaults)+']);','    }','}']
    target=repo/'csharp/src/HCDE.Client/VmReverbCatalog1423Data.cs';target.write_text('\n'.join(lines)+'\n')
    print(f'Generated {len(fields)} fields / {len(presets)} presets / {len(defaults)} inheritance defaults; uncredited data')

if __name__=='__main__': generate()
