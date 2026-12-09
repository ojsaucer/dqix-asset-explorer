import re, collections, sys

path = sys.argv[1] if len(sys.argv) > 1 else 'probe-app.log'
lines = open(path, encoding='utf-8', errors='replace').read().splitlines()
pat = re.compile(r'[\\/]([A-Za-z0-9_.]+\.cs)\((\d+),\d+\): error (CS\d+)')
m = collections.defaultdict(list)
for l in lines:
    g = pat.search(l)
    if g:
        m[g.group(1)].append((g.group(2), g.group(3)))
for f in sorted(m):
    first = m[f][0]
    print(f, 'errors=%d' % len(m[f]), 'first=line', first[0], first[1])
