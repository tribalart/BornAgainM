# Ghidra headless (Jython 2.7): applies method names from tools/gamemap/cpp2il_dump's script.json
# (same format as Il2CppDumper's ScriptMethod / Addresses), creating functions where missing.
# Args: <script.json>
import json
from ghidra.program.model.symbol import SourceType

args = getScriptArgs()
data = json.loads(open(args[0], 'rb').read().decode('utf-8'))
base = currentProgram.getImageBase()
fm = currentProgram.getFunctionManager()

made = 0
for rva in data.get('Addresses', []):
    a = base.add(rva)
    if fm.getFunctionAt(a) is None:
        disassemble(a)
        if createFunction(a, None) is not None:
            made += 1
println('NAMES functions created=%d' % made)

named = 0
for m in data.get('ScriptMethod', []):
    a = base.add(m['Address'])
    name = m['Name'].replace(' ', '-')
    try:
        createLabel(a, name, True, SourceType.USER_DEFINED)
        named += 1
    except Exception as e:
        println('NAMES skip %s: %s' % (name, e))
println('NAMES done named=%d' % named)
