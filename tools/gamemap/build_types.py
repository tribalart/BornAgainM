"""Split Il2CppDumper's dump.cs into one file per type + index, and emit lookup JSON
used by the Ghidra export (field offsets, method VA -> class/params).

Usage: py build_types.py <dump.cs> <out_dir>
"""
import json, os, re, sys

GAME_ASM = re.compile(r'^(Assembly-CSharp|Ronin\.|Zero\.|ZeroServices\.|UnnamedStudios\.)')

dump_path, out = sys.argv[1], sys.argv[2]
types_dir = os.path.join(out, 'types')

img_re = re.compile(r'^// Image \d+: (\S+)\.dll - (\d+)')
decl_re = re.compile(r'^(?P<mods>(?:[\w]+ )*)(?P<kind>class|struct|interface|enum) (?P<name>.+?)(?: : (?P<bases>.+?))? // TypeDefIndex: (?P<idx>\d+)')
field_re = re.compile(r'^\t(?P<mods>(?:[\w]+ )*)(?P<type>[^;=]+?) (?P<name>[^ ;=]+)(?: = [^;]*)?; // (?P<off>0x[0-9A-F]+)')
rva_re = re.compile(r'^\t// RVA: (0x[0-9A-F]+) .* VA: (0x[0-9A-F]+)(?: Slot: (\d+))?')
meth_re = re.compile(r'^\t(?P<mods>(?:[\w]+ )*)(?P<ret>.+?) (?P<name>[^ (]+)\((?P<params>.*)\) \{ \}')

images = []  # (first_idx, asm)
lines = open(dump_path, encoding='utf-8', errors='replace').read().split('\n')
for l in lines:
    m = img_re.match(l)
    if m:
        images.append((int(m.group(2)), m.group(1)))
    elif l.startswith('// Namespace'):
        break
images.sort()

def asm_of(idx):
    a = images[0][1]
    for first, name in images:
        if idx >= first:
            a = name
        else:
            break
    return a

def safe(s):
    return re.sub(r'[<>:"/\\|?*`, ]', '_', s) or '_'

def split_params(p):
    out, depth, cur = [], 0, ''
    for ch in p:
        if ch == '<': depth += 1
        elif ch == '>': depth -= 1
        if ch == ',' and depth == 0:
            out.append(cur.strip()); cur = ''
        else:
            cur += ch
    if cur.strip(): out.append(cur.strip())
    res = []
    for prm in out:
        prm = re.sub(r'^(ref|out|in|params|this) ', '', prm)
        prm = prm.split(' = ')[0]
        res.append(prm.rsplit(' ', 1)[0] if ' ' in prm else prm)
    return res

types = {}      # full name -> info
files = {}      # rel path -> [text blocks]
methods = {}    # VA -> [full type, static, [param types]]
i, ns, n = 0, '', len(lines)
while i < n:
    l = lines[i]
    if l.startswith('// Namespace: '):
        ns = l[len('// Namespace: '):].strip()
        start = i
        # find declaration line
        j = i + 1
        while j < n and 'TypeDefIndex:' not in lines[j]:
            j += 1
        m = decl_re.match(lines[j]) if j < n else None
        # find end of block
        k = j
        while k < n and lines[k] != '}':
            k += 1
        block = lines[start:k + 1]
        if m:
            idx = int(m.group('idx'))
            asm = asm_of(idx)
            name = m.group('name').strip()
            full = (ns + '.' + name) if ns else name
            outer = name.split('.')[0]
            rel = os.path.join(safe(asm), safe(ns or '_global'), safe(outer) + '.cs')
            bases = [b.strip() for b in (m.group('bases') or '').split(',') if b.strip()]
            fields, slots, last_va, last_slot = {}, {}, None, None
            for bl in block:
                fm = field_re.match(bl)
                if fm and 'const ' not in fm.group('mods') and 'static ' not in fm.group('mods'):
                    fields[fm.group('off').lower()] = [fm.group('name'), fm.group('type').strip()]
                    continue
                rm = rva_re.match(bl)
                if rm:
                    last_va, last_slot = rm.group(2).lower(), rm.group(3); continue
                mm = meth_re.match(bl)
                if mm and last_va:
                    if last_va != '0x0':
                        methods[last_va] = [full, 'static ' in mm.group('mods'), split_params(mm.group('params'))]
                    if last_slot is not None:
                        slots[last_slot] = full + '$$' + mm.group('name')
                    last_va = None
            types[full] = {'asm': asm, 'ns': ns, 'name': name, 'kind': m.group('kind'),
                           'base': bases[0] if bases else '', 'path': rel.replace('\\', '/'),
                           'fields': fields, 'slots': slots, 'game': bool(GAME_ASM.match(asm))}
            files.setdefault(rel, []).append('\n'.join(block))
        i = k + 1
        continue
    i += 1

for rel, blocks in files.items():
    p = os.path.join(types_dir, rel)
    os.makedirs(os.path.dirname(p), exist_ok=True)
    with open(p, 'w', encoding='utf-8') as f:
        f.write('\n\n'.join(blocks) + '\n')

# short name -> full names, to resolve base classes / field / param types
short = {}
for full, t in types.items():
    sn = re.sub(r'<.*', '', t['name'].split('.')[-1])
    short.setdefault(sn, []).append(full)

def resolve(tn, ctx_ns=''):
    tn = re.sub(r'<.*', '', tn.strip()).rstrip('[]?')
    cands = short.get(tn.split('.')[-1], [])
    if not cands: return None
    for c in cands:
        if types[c]['ns'] == ctx_ns: return c
    for c in cands:
        if types[c]['game']: return c
    return cands[0]

# flattened field maps (own + inherited + embedded struct members), with resolved field types
flat, vt = {}, {}
def flatten(full, depth=0):
    if full in flat: return flat[full]
    flat[full] = {}  # cycle guard
    t = types[full]
    res, slots = {}, {}
    if t['base'] and depth < 20 and t['kind'] == 'class':
        b = resolve(t['base'], t['ns'])
        if b and b != full:
            res.update(flatten(b, depth + 1))
            slots.update(vt.get(b, {}))
    slots.update(t['slots'])
    tn = t['name'].split('.')[-1]
    for off, (fname, ftype) in sorted(t['fields'].items(), key=lambda x: int(x[0], 16)):
        rt = resolve(ftype, t['ns'])
        res[off] = [tn + '.' + fname, rt if rt and types[rt]['kind'] in ('class', 'interface') else '']
        if rt and types[rt]['kind'] == 'struct' and rt != full and depth < 20 and not ftype.endswith('[]'):
            for ioff, (iname, itype) in flatten(rt, depth + 1).items():
                o = '0x%x' % (int(off, 16) + int(ioff, 16))
                if o not in res:
                    res[o] = [tn + '.' + fname + '.' + iname.split('.', 1)[1], itype]
    flat[full], vt[full] = res, slots
    return res

for full in types: flatten(full)

with open(os.path.join(out, 'index.tsv'), 'w', encoding='utf-8') as f:
    f.write('# type\tkind\tnamespace\tassembly\tbase\tfile (relative to gamemap/types and gamemap/code)\n')
    for full in sorted(types):
        t = types[full]
        f.write('\t'.join([t['name'], t['kind'], t['ns'] or '-', t['asm'], t['base'] or '-', t['path']]) + '\n')

lookup = {
    'types': {full: {'path': t['path'], 'game': t['game'], 'fields': flat[full], 'vt': vt[full]}
              for full, t in types.items()},
    'methods': {va: [c, s, [r if r and types[r]['kind'] != 'enum' and flat[r] else '' for r in
                            (resolve(p) for p in ps)]] for va, (c, s, ps) in methods.items()},
}
os.makedirs(os.path.join(out, '_build'), exist_ok=True)
with open(os.path.join(out, '_build', 'lookup.json'), 'w', encoding='utf-8') as f:
    json.dump(lookup, f)

print('types=%d files=%d methods=%d game_types=%d' % (len(types), len(files), len(methods),
      sum(1 for t in types.values() if t['game'])))
