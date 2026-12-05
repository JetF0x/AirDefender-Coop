import json, sys, re, collections
# usage: python -I analyze.py <dir-with-old.json-and-new.json>   (or: analyze.py <old.json> <new.json>)
if len(sys.argv) > 2:
    old = json.load(open(sys.argv[1])); new = json.load(open(sys.argv[2]))
else:
    S = sys.argv[1]
    old = json.load(open(S + '/old.json'))
    new = json.load(open(S + '/new.json'))

def is_mb(t):
    return bool(re.search(r'\bMonoBehaviour\b', t['bases']))
def frame(t):
    return [m for m in ('Update', 'LateUpdate', 'FixedUpdate') if m in t['methods']]

added = sorted(set(new) - set(old))
removed = sorted(set(old) - set(new))
print('TYPES old', len(old), 'new', len(new), 'added', len(added), 'removed', len(removed))
print('\n## Removed types'); [print(' ', k) for k in removed]

print('\n## Added types (kind, bases, flags)')
for k in added:
    t = new[k]
    fl = []
    if is_mb(t): fl.append('MB')
    if frame(t): fl.append('frame=' + '/'.join(frame(t)))
    if t.get('tick'): fl.append('TICK')
    if 'IContact' in t['bases']: fl.append('ICONTACT')
    if any('Serializable' in a for a in t['attrs']): fl.append('SER')
    st = [n for n, d in t['fields'].items() if ' static ' in ' ' + d + ' ' and 'const ' not in d]
    if st: fl.append('static=' + str(len(st)))
    print(f"  {k:55s} {t['kind']:9s} : {t['bases'][:50]:50s} {' '.join(fl)}")

print('\n## Changed method signatures in existing types (same name, sig set differs)')
sigchg = []
for k in sorted(set(old) & set(new)):
    o, n = old[k]['methods'], new[k]['methods']
    for name in sorted(set(o) & set(n)):
        if sorted(o[name]) != sorted(n[name]):
            sigchg.append((k, name, o[name], n[name]))
for k, name, a, b in sigchg:
    print(f'  {k}.{name}')
    for s in a:
        if s not in b: print('     -', s)
    for s in b:
        if s not in a: print('     +', s)

print('\n## Removed methods in existing types')
for k in sorted(set(old) & set(new)):
    r = sorted(set(old[k]['methods']) - set(new[k]['methods']))
    if r: print(f'  {k}: {", ".join(r)}')

print('\n## Added methods count per existing type (top 40)')
cnt = []
for k in sorted(set(old) & set(new)):
    a = sorted(set(new[k]['methods']) - set(old[k]['methods']))
    if a: cnt.append((len(a), k, a))
cnt.sort(reverse=True)
for c, k, a in cnt[:40]:
    print(f'  {c:3d} {k}: {", ".join(a[:14])}{" ..." if len(a) > 14 else ""}')

print('\n## Field changes in existing types (removed / added), top')
fch = []
for k in sorted(set(old) & set(new)):
    of, nf = old[k]['fields'], new[k]['fields']
    rem = sorted(set(of) - set(nf)); add = sorted(set(nf) - set(of))
    typechg = sorted(f for f in set(of) & set(nf) if of[f] != nf[f])
    if rem or add or typechg: fch.append((len(rem) + len(add) + len(typechg), k, rem, add, typechg))
fch.sort(reverse=True)
for c, k, rem, add, tc in fch[:60]:
    print(f'  {k}: -[{", ".join(rem)}] +[{", ".join(add[:20])}{" ..." if len(add) > 20 else ""}] ~[{", ".join(tc)}]')

print('\n## Existing types that GAINED frame methods / tick')
for k in sorted(set(old) & set(new)):
    a = set(frame(new[k])) - set(frame(old[k]))
    r = set(frame(old[k])) - set(frame(new[k]))
    tk = new[k].get('tick') and not old[k].get('tick')
    if a or r or tk: print(f'  {k}: +{sorted(a)} -{sorted(r)} {"+TICK" if tk else ""}')

print('\n## New static fields on existing types')
for k in sorted(set(old) & set(new)):
    of, nf = old[k]['fields'], new[k]['fields']
    add = [nf[f] for f in sorted(set(nf) - set(of)) if ' static ' in ' ' + nf[f] + ' ' and 'const ' not in nf[f]]
    if add: print(f'  {k}:'); [print('     ', d) for d in add]

print('\n## Static collection fields in NEW types')
for k in added:
    for f, d in new[k]['fields'].items():
        if ' static ' in ' ' + d + ' ' and re.search(r'(List|Dictionary|HashSet|Queue|\[\])', d):
            print(f'  {k}: {d}')

print('\n## Singletons (static <Type> instance/Instance/_impl) in new build, NEW ones marked *')
for k, t in sorted(new.items()):
    for f, d in t['fields'].items():
        if ' static ' in ' ' + d + ' ' and re.search(r'\b(instance|Instance|_instance|s_instance|_impl|s_Instance)\b', f):
            mark = '*' if k not in old or f not in old[k]['fields'] else ' '
            if mark == '*': print(f'  {mark} {k}: {d}')

print('\n## Serializable / *State / *SaveData / *SaveState types: new or field-changed')
for k, t in sorted(new.items()):
    nm = k.split(':')[1]
    if any('Serializable' in a for a in t['attrs']) or re.search(r'(State|SaveData|SaveState|Entry|Snapshot)$', nm):
        if k not in old:
            print(f'  NEW {k} fields={list(t["fields"])[:15]}')
        else:
            of, nf = old[k]['fields'], t['fields']
            add = sorted(set(nf) - set(of)); rem = sorted(set(of) - set(nf))
            if add or rem: print(f'  CHG {k} +{add} -{rem}')

print('\n## IContact implementers (new marked *)')
for k, t in sorted(new.items()):
    if re.search(r'\bIContact\b', t['bases']):
        print(f'  {"*" if k not in old else " "} {k} : {t["bases"]}')
print('\n## All MB with frame methods in new build: count', sum(1 for t in new.values() if is_mb(t) and frame(t)), 'old', sum(1 for t in old.values() if is_mb(t) and frame(t)))
