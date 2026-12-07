import os, re, sys, json, collections

TYPE_RE = re.compile(r'^(\t*)((?:public|internal|private|protected|static|sealed|abstract|partial|readonly|ref|unsafe|new)\s+)*(class|struct|interface|enum|record)\s+([A-Za-z_][\w<>,\s]*?)(?:\s*:\s*(.+))?\s*$')
METH_RE = re.compile(r'^(\t+)((?:public|private|internal|protected|static|virtual|override|abstract|sealed|async|extern|unsafe|new|readonly)\s+)+([\w<>\[\],\.\?\s]+?)\s+([A-Za-z_]\w*)\s*(<[^>]*>)?\s*\((.*)\)\s*(where.*)?$')
FIELD_RE = re.compile(r'^(\t+)((?:public|private|internal|protected|static|readonly|volatile|const|new)\s+)+([\w<>\[\],\.\?\s]+?)\s+([A-Za-z_]\w*)\s*(=.*)?;\s*$')

def scan(root):
    types = {}  # fullname -> info
    for dp, dn, fn in os.walk(root):
        for f in fn:
            if not f.endswith('.cs') or 'MonoScriptTypes' in f:
                continue
            p = os.path.join(dp, f)
            rel = os.path.relpath(p, root).replace('\\', '/')
            ns = '(root)' if os.path.normpath(dp) == os.path.normpath(root) else os.path.basename(dp)
            stack = []  # (indent, name)
            with open(p, encoding='utf-8', errors='replace') as fh:
                lines = fh.read().split('\n')
            prev_attr = []
            for i, ln in enumerate(lines):
                s = ln.rstrip('\r')
                st = s.strip()
                if st.startswith('['):
                    prev_attr.append(st)
                    continue
                m = TYPE_RE.match(s)
                if m and '(' not in s:
                    ind = len(m.group(1))
                    while stack and stack[-1][0] >= ind:
                        stack.pop()
                    name = re.sub(r'\s+', '', m.group(4))
                    full = '.'.join([x[1] for x in stack] + [name])
                    mods = s.strip()
                    stack.append((ind, name))
                    key = ns + ':' + full
                    types[key] = dict(file=rel, kind=m.group(3), bases=(m.group(5) or '').strip(), decl=mods,
                                      attrs=list(prev_attr), methods={}, fields={}, line=i + 1)
                    prev_attr = []
                    continue
                if stack:
                    ind = len(s) - len(s.lstrip('\t'))
                    while stack and stack[-1][0] >= ind and st not in ('{', '}') and st:
                        stack.pop()
                    if not stack:
                        prev_attr = []
                        continue
                    key = ns + ':' + '.'.join(x[1] for x in stack)
                    t = types.get(key)
                    if t is None:
                        prev_attr = []
                        continue
                    if ind == stack[-1][0] + 1:
                        mm = METH_RE.match(s)
                        if mm and ' = ' not in s.split('(')[0] and not st.startswith('return'):
                            name = mm.group(4)
                            sig = re.sub(r'\s+', ' ', st)
                            t['methods'].setdefault(name, []).append(sig)
                        else:
                            fm = FIELD_RE.match(s)
                            if fm:
                                t['fields'][fm.group(4)] = re.sub(r'\s*=.*', '', re.sub(r'\s+', ' ', st)).rstrip(';')
                        if 'TickManager.Register(' in s:
                            t.setdefault('tick', True)
                    elif 'TickManager.Register(' in s:
                        t['tick'] = True
                prev_attr = []
    return types

if __name__ == '__main__':
    root, out = sys.argv[1], sys.argv[2]
    t = scan(root)
    json.dump(t, open(out, 'w'), indent=0)
    print(len(t), 'types')
