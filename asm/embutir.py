# Troca os blocos de dados de src/SnesCode.cs pelo código compilado.
import sys, re, base64, os
t = sys.argv[1]; path = os.path.join('..', 'src', 'SnesCode.cs'); s = open(path, encoding='utf-8').read(); rd = lambda n: open(os.path.join(t, n), 'rb').read()
for name, data in (('CpuData', rd('cpu.bin')), ('GlueData', rd('glue.bin')), ('StubData', rd('stub.bin'))):
    s, n = re.subn(name + r' = "[^"]*"', lambda m: name + ' = "' + base64.b64encode(data).decode() + '"', s); assert n == 1, name; print(name, len(data))
# onde começa cada rotina, na ordem bloco, sprite, quadro, início, dano, morte
for name, f in (('GlueAt', 'glue.sym'), ('StubAt', 'stub.sym')):
    at = {l.split()[2].split('_')[0]: int(l.split()[0], 16) for l in rd(f).decode().splitlines()}
    s, n = re.subn(name + r' = \{[^}]*\}', name + ' = { ' + ', '.join(str(at[k]) for k in ('block', 'sprite', 'frame', 'start', 'hurt', 'kill')) + ' }', s); assert n == 1, name
s = re.sub(r'StubCfg = \d+', 'StubCfg = %d' % rd('stub.bin').index(b'\x11' * 4), s)
open(path, 'w', encoding='utf-8', newline='').write(s)
