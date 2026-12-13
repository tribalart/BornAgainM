"""Turns the raw Ghidra export into sorted, grep-friendly cross-reference files.
  xref/calls.tsv    caller \t callee \t [virtual]
  xref/callers.tsv  callee \t caller \t [virtual]      (grep '^Callee\t' -> who calls it)
  xref/fields.tsv   Class.field \t R|W \t method       (grep '^Class.field\t' -> who reads/writes)
Usage: py build_xref.py <gamemap_dir>
"""
import os, sys

out = sys.argv[1]
b, x = os.path.join(out, '_build'), os.path.join(out, 'xref')
os.makedirs(x, exist_ok=True)

def rows(name):
    p = os.path.join(b, name)
    if not os.path.exists(p): return []
    with open(p, encoding='utf-8') as f:
        return sorted(set(l.rstrip('\n') for l in f if l.strip()))

calls = rows('calls.part.tsv')
with open(os.path.join(x, 'calls.tsv'), 'w', encoding='utf-8') as f:
    f.write('\n'.join(calls) + '\n')
callers = []
for l in calls:
    p = l.split('\t')
    callers.append('\t'.join([p[1], p[0]] + p[2:]))
with open(os.path.join(x, 'callers.tsv'), 'w', encoding='utf-8') as f:
    f.write('\n'.join(sorted(callers)) + '\n')
fields = rows('fields.part.tsv')
with open(os.path.join(x, 'fields.tsv'), 'w', encoding='utf-8') as f:
    f.write('\n'.join(fields) + '\n')
print('calls=%d fields=%d' % (len(calls), len(fields)))
