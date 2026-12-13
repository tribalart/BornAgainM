# Ghidra headless export (Jython 2.7) of game methods to text:
#   code/<asm>/<ns>/<Type>.c : pseudo-C per method, field offsets annotated, calls / callers / strings
#   calls.tsv  : caller \t callee
#   fields.tsv : Class.field \t R|W \t method
# Args: <gamemap_dir> <stringliteral.json> [class_regex]
import json, re, os, codecs, time
from ghidra.app.decompiler import DecompInterface, DecompileOptions

args = getScriptArgs()
OUT = args[0]
STR_JSON = args[1]
FLT = re.compile(args[2]) if len(args) > 2 else None

L = json.load(open(os.path.join(OUT, '_build', 'lookup.json')))
TYPES, METHODS = L['types'], L['methods']
base = currentProgram.getImageBase().getOffset()
STRINGS = {}
for s in json.load(codecs.open(STR_JSON, 'r', 'utf-8')):
    STRINGS[int(s['address'], 16) + base] = s['value']

listing = currentProgram.getListing()
symtab = currentProgram.getSymbolTable()
dec = DecompInterface()
dec.setOptions(DecompileOptions())
dec.openProgram(currentProgram)

PTR_SIZES = {'longlong': 8, 'ulonglong': 8, 'undefined8': 8, 'int': 4, 'uint': 4, 'undefined4': 4,
             'float': 4, 'short': 2, 'ushort': 2, 'undefined2': 2, 'char': 1, 'byte': 1,
             'undefined': 1, 'bool': 1}
OFF = r'(0x[0-9a-f]+|\d+)'
assign_re = re.compile(r'(\w+) = \*\([\w ]+?\*+\)\((\w+) \+ ' + OFF + r'\);')
assign_idx_re = re.compile(r'(\w+) = \*?\(?(\w+)\[(\d+)\]\)?;')
copy_re = re.compile(r'^\s*(\w+) = (\w+);')
access_re = re.compile(r'(?<![\*\w])(\w+) \+ ' + OFF + r'\b')
idx_re = re.compile(r'\b(\w+)\[(\d+)\]')
vcall_re = re.compile(r'\(\*\*\(code \*\*\)\(\*(\w+) \+ (0x[0-9a-f]+)\)\)')
VT_BASE = 0x138  # Il2CppClass vtable start (calibrated on WorldObject$$HitBy -> slot 29)

def hexoff(s):
    return '0x%x' % int(s, 0)
decl_re = re.compile(r'\b(\w+) \*+(\w+)\b')

code_dir = os.path.join(OUT, 'code')
calls_f = codecs.open(os.path.join(OUT, '_build', 'calls.part.tsv'), 'w', 'utf-8')
fields_f = codecs.open(os.path.join(OUT, '_build', 'fields.part.tsv'), 'w', 'utf-8')

def fields_of(t):
    ti = TYPES.get(t) if t else None
    return ti['fields'] if ti else None

def annotate(text, ptypes, fname, vcalls):
    vtype = dict(ptypes)
    psize = {}
    for m in decl_re.finditer(text):
        if m.group(1) in PTR_SIZES:
            psize[m.group(2)] = PTR_SIZES[m.group(1)]
    out = []
    for line in text.split('\n'):
        m = assign_re.search(line)
        if m and m.group(2) in vtype:
            fs = fields_of(vtype[m.group(2)])
            o = hexoff(m.group(3))
            if fs and o in fs and fs[o][1]:
                vtype[m.group(1)] = fs[o][1]
        m = copy_re.match(line)
        if m and m.group(2) in vtype:
            vtype[m.group(1)] = vtype[m.group(2)]
        m = assign_idx_re.search(line)
        if m and m.group(2) in vtype and m.group(2) in psize:
            fs = fields_of(vtype[m.group(2)])
            off = '0x%x' % (int(m.group(3)) * psize[m.group(2)])
            if fs and off in fs and fs[off][1]:
                vtype[m.group(1)] = fs[off][1]

        def rep(mm, idx=False):
            var = mm.group(1)
            if var not in vtype: return mm.group(0)
            fs = fields_of(vtype[var])
            if not fs: return mm.group(0)
            if idx:
                if var not in psize: return mm.group(0)
                off = '0x%x' % (int(mm.group(2)) * psize[var])
            else:
                off = hexoff(mm.group(2))
            if off not in fs: return mm.group(0)
            fld = fs[off][0]
            after = line[mm.end():]
            w = 'W' if re.match(r'\)?\s*=[^=]', after) else 'R'
            fields_f.write(u'%s\t%s\t%s\n' % (fld, w, fname))
            return mm.group(0) + '/*' + fld + '*/'

        def vrep(mm):
            var = mm.group(1)
            ti = TYPES.get(vtype.get(var, ''))
            d = int(mm.group(2), 16) - VT_BASE
            if not ti or d < 0 or d % 16: return mm.group(0)
            target = ti['vt'].get(str(d // 16))
            if not target: return mm.group(0)
            if target not in vcalls: vcalls.append(target)
            return mm.group(0) + '/*vcall ' + target + '*/'
        line = vcall_re.sub(vrep, line)
        line = access_re.sub(rep, line)
        line = idx_re.sub(lambda mm: rep(mm, True), line)
        out.append(line)
    return '\n'.join(out)

fm = currentProgram.getFunctionManager()
todo = []
for f in fm.getFunctions(True):
    va = '0x%x' % f.getEntryPoint().getOffset()
    m = METHODS.get(va)
    if not m: continue
    t = TYPES.get(m[0])
    if not t or not t['game']: continue
    if FLT and not FLT.search(m[0]): continue
    todo.append((f, m, t))
println('EXPORT functions=%d' % len(todo))

t0 = time.time()
done = 0
for f, m, t in todo:
    if monitor.isCancelled(): break
    name = f.getName()
    va = f.getEntryPoint()
    callees = sorted(set(c.getName() for c in f.getCalledFunctions(monitor)))
    callers = sorted(set(c.getName() for c in f.getCallingFunctions(monitor)))
    for c in callees:
        calls_f.write(u'%s\t%s\n' % (name, c))
    strs = []
    for ins in listing.getInstructions(f.getBody(), True):
        for r in ins.getReferencesFrom():
            v = STRINGS.get(r.getToAddress().getOffset())
            if v is not None and v not in strs:
                strs.append(v)
    res = dec.decompileFunction(f, 60, monitor)
    code = res.getDecompiledFunction().getC() if res and res.decompileCompleted() else '/* decompile failed */'
    ptypes = []
    owner, static, prm = m
    if not static:
        ptypes.append(('param_1', owner))
    for i, p in enumerate(prm):
        if p:
            ptypes.append(('param_%d' % (i + (1 if static else 2)), p))
    vcalls = []
    code = annotate(code, ptypes, name, vcalls)
    for c in vcalls:
        calls_f.write(u'%s\t%s\tvirtual\n' % (name, c))
    hdr = [u'// ===== %s  @%s' % (name, va)]
    if callees: hdr.append(u'// calls: ' + u', '.join(callees))
    if vcalls: hdr.append(u'// vcalls: ' + u', '.join(vcalls))
    if callers: hdr.append(u'// called-by: ' + u', '.join(callers))
    for s in strs:
        hdr.append(u'// string: ' + json.dumps(s))
    p = os.path.join(code_dir, t['path'][:-3] + '.c')
    d = os.path.dirname(p)
    if not os.path.isdir(d): os.makedirs(d)
    fo = codecs.open(p, 'a', 'utf-8')
    fo.write(u'\n'.join(hdr) + u'\n' + code.strip() + u'\n\n')
    fo.close()
    done += 1
    if done % 500 == 0:
        println('PROGRESS %d/%d  %.0fs' % (done, len(todo), time.time() - t0))
calls_f.close()
fields_f.close()
println('EXPORT DONE %d in %.0fs' % (done, time.time() - t0))
