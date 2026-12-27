# Lista os textos usados no programa e na web que faltam em textos.tsv (e os que sobram). Rode depois de mudar textos.
import re, os, sys
here = os.path.dirname(os.path.abspath(__file__)); rd = lambda *p: open(os.path.join(here, '..', *p), encoding='utf-8-sig').read()
S = r'"((?:[^"\\]|\\.)*)"'; used = []
for f in sorted(f for f in os.listdir(os.path.join(here, '..', 'src')) if f.endswith('.cs')):
    t = rd('src', f)
    if f == 'Names.cs':
        for a in re.findall(r'string\[\] (?:Sprites|Standard) = \((.*?)\)\.Split', t, re.S): used += ''.join(re.findall(S, a)).split('|')
        for a in re.findall(r'List\(' + S + r'\)', t): used += a.split('|')
        used += re.findall(r'\{0x[0-9A-F]+,' + S + r'\}', t)
    for m in re.finditer(r'(?:\bT|\b(?:Add|Check)\(\w+|\bNewMenu\(menu|\bButton\(bar|\bCaption|\bDef|\bSearch|\bWarn|\bAsk|\bTry|\bTuple\.Create|\bMiss|\bAskFile\(new \w+\(\))(?:\(|, )', t):
        # todos os textos do primeiro argumento (e do segundo, em Ask)
        d, i, args = 0, m.end(), 1
        while i < len(t):
            q = re.compile(S).match(t, i)
            if q: used.append(q.group(1).split('\\t')[0]); i = q.end(); continue
            if t[i] in '([{': d += 1
            elif t[i] in ')]}':
                d -= 1
                if d < 0: break
            elif t[i] == ',' and not d:
                args -= 1
                if args < (0 if m.group().startswith('Ask(') else 1): break
            elif t[i] == ';': break
            i += 1
if os.path.exists(os.path.join(here, '..', 'web', 'modelo.html')):
    h = rd('web', 'modelo.html'); js = h[h.index('/*NOMES*/'):]; used.append(re.search('<title>(.*?)</title>', h).group(1)); body = h[h.index('<body>'):h.index('<script id="nucleo">')]
    Q = re.compile(r"'((?:[^'\\]|\\.)*)'|" + S)
    for m in re.finditer(r'\b(?:t|toast)\(', js):
        d, i = 0, m.end()
        while i < len(js):
            q = Q.match(js, i)
            if q and js[:i].endswith('=== '): i = q.end(); continue      # comparação, não texto
            if q: used.append((q.group(1) if q.group(1) is not None else q.group(2)).replace("\\'", "'")); i = q.end(); continue
            if js[i] in '([{': d += 1
            elif js[i] in ')]}':
                d -= 1
                if d < 0: break
            elif js[i] == ',' and not d: break
            i += 1
    used += [x.strip() for x in re.findall(r'>([^<>]+)<', re.sub(r'<svg.*?</svg>', '', body, flags=re.S)) if x.strip()]
    used += re.findall(r'(?:aria-label|title|placeholder)="([^"]+)"', body)
    used += re.findall(r"Error\('((?:[^'\\]|\\.)*)'\)", rd('web', 'nucleo.js'))
used = [u for u in dict.fromkeys(x.replace('\\"', '"') for x in used) if re.search('[A-Za-zÀ-ú]{2}', u)]
have = [l.split('\t') for l in rd('idiomas', 'textos.tsv').splitlines()]
bad = [r[0] for r in have if len(r) != len(have[0]) or not all(r) or any(sorted(set(re.findall(r'\{\d\}', r[0]))) != sorted(set(re.findall(r'\{\d\}', c))) for c in r)]
keys = {r[0] for r in have}; miss = [u for u in used if u not in keys]
if __name__ == '__main__':
    if '-v' in sys.argv: print('\n'.join(miss))
    print(len(used), 'textos;', len(miss), 'faltam;', len(bad), 'com erro', bad[:5]); print('sobram:', [k for k in list(keys)[0:] if k not in used and k not in (have[0][0], have[1][0])][:20]); sys.exit(bool(miss or bad))
