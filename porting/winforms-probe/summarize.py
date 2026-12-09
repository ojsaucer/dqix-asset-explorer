import re, collections, sys

path = sys.argv[1] if len(sys.argv) > 1 else 'probe.log'
lines = open(path, encoding='utf-8', errors='replace').read().splitlines()
errs = [l for l in lines if ' error ' in l]
print('error lines:', len(errs))

pat = re.compile(r'[\\/]([A-Za-z0-9_.]+\.cs)\((\d+),\d+\): (error|warning) (CS\d+): (.*?) \[')
files = collections.Counter()
msgs = collections.Counter()
unmatched = []
for l in errs:
    m = pat.search(l)
    if not m:
        unmatched.append(l)
        continue
    files[m.group(1)] += 1
    msgs[(m.group(4), m.group(5)[:130])] += 1

print('--- messages')
for (code, msg), n in msgs.most_common(30):
    print(n, code, msg)

print('--- files')
for f, n in files.most_common(60):
    print(n, f)

print('--- unmatched', len(unmatched))
for l in unmatched[:8]:
    print(l[:220])
