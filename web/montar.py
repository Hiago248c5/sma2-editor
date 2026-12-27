# Junta nucleo.js, transplante.js, os nomes de src/Names.cs e modelo.html num arquivo só: web/index.html
import re, json, os
here = os.path.dirname(os.path.abspath(__file__)); rd = lambda *p: open(os.path.join(here, *p), encoding='utf-8').read()
cs = rd('..', 'src', 'Names.cs')
def strings(a, b): return json.loads('"' + ''.join(re.findall(r'"((?:[^"\\]|\\.)*)"', cs[cs.index(a):cs.index(b, cs.index(a))])) + '"').split('|')
def table(a): return {int(k, 16): v for k, v in re.findall(r'\{0x([0-9A-F]+),"([^"]*)"\}', cs[cs.index(a):cs.index('};', cs.index(a))])}
names = {'Sprites': strings('string[] Sprites', '.Split'), 'Standard': strings('string[] Standard', '.Split'), 'Extended': table('> Extended'), 'Variants': table('> Variants')}
for n in ('Musics', 'Times', 'Tilesets', 'SpriteSets', 'BackPalettes', 'BackColors', 'Backgrounds', 'Layer3', 'Animations'): names[n] = strings('string[] ' + n + ' ', ');')
rows = [[c.replace('\\n', '\n') for c in l.split('\t')] for l in rd('..', 'idiomas', 'textos.tsv').splitlines()]
puts = lambda v: json.dumps(v, ensure_ascii=False, separators=(',', ':')).replace('</', '<\\/')
js = 'const TEXTS = ' + puts({'codes': rows[0], 'names': rows[1], 'rows': {l[0]: l[1:] for l in rows[2:]}}) + ''';
// idioma: o escolhido; se automático, o primeiro do navegador que tenha tradução; se nenhum, inglês dos EUA
let chosenLang = ''; try { chosenLang = localStorage.getItem('idioma') || ''; } catch (e) { }
if (!TEXTS.codes.includes(chosenLang)) chosenLang = '';
const lang = chosenLang || (navigator.languages || [navigator.language]).map(l => TEXTS.codes.find(c => c.split('-')[0] === String(l).split('-')[0].toLowerCase())).find(c => c) || 'en-US', langColumn = TEXTS.codes.indexOf(lang) - 1;
function t(s, ...a) { if (langColumn >= 0 && Object.hasOwn(TEXTS.rows, s)) s = TEXTS.rows[s][langColumn]; return a.length ? s.replace(/\\{(\\d)\\}/g, (_, i) => a[i]) : s; }
{        // textos fixos da página
  document.documentElement.lang = lang; document.title = t(document.title); const w = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT, n => /SCRIPT|STYLE/.test(n.parentNode.nodeName) ? 2 : 1);
  for (let n; n = w.nextNode();) if (n.data.trim()) n.data = n.data.replace(n.data.trim(), () => t(n.data.trim()));
  for (const e of document.querySelectorAll('[aria-label],[title],[placeholder]')) for (const k of ['aria-label', 'title', 'placeholder']) if (e.hasAttribute(k)) e.setAttribute(k, t(e.getAttribute(k)));
}
const NAMES = ''' + puts(names) + ''';
const spriteName = id => t(NAMES.Sprites[id] || (hasParam(id) ? 'Comando de câmera (com parâmetro)' : 'Comando de câmera'));
function objectName(num, size) {
  if (!num) return t(NAMES.Extended[size] || 'Bloco especial'); if (isDirect(num)) return t('Bloco avulso, trazido pelo transplante');
  const kind = kindBits(num);
  if (kind) { const k = kind === 1 ? size & 15 : size >> 4; const v = NAMES.Variants[num << 4 | k]; return v ? t(v) : t('{0} (tipo {1})', t(NAMES.Standard[num]), k.toString(16).toUpperCase()); }
  return t(NAMES.Standard[num] || (num >= 0x2E ? 'Próprio do tileset' : 'Bloco comum'));
}
const modeName = m => [9, 11, 16].includes(m) ? t('Luta de chefe') : t([3, 4, 7, 8, 10].includes(m) ? 'Vertical' : 'Horizontal') + (modeHasObjects2(m) ? t(m <= 8 && m % 2 === 0 || m === 31 ? ', camada 2 com colisão' : ', camada 2 sem colisão') : '') + ([12, 13, 17].includes(m) ? t(', fundo escuro') : m === 14 ? t(', fundo na frente') : m >= 30 ? t(', translúcida') : '');'''
# o transplante usa as impressões digitais e as rotinas do programa de PC
prints, port = rd('..', 'src', 'SnesPrints.cs'), rd('transplante.js')
port = port.replace('/*IMPRESSOES*/', ''.join(re.findall(r'"([A-Za-z0-9+/=]*)"', prints[prints.index('Data ='):])))
for n in ('DirectCode', 'BlocksCode', 'CopiesCode', 'ScrollCode', 'SetupCode', 'StartCode', 'HideCode', 'MessageCode', 'EndCode'): port = port.replace('/*' + n + '*/', re.search(n + r' = Hex\("([0-9A-F]+)"', rd('..', 'src', 'Transplant.cs')).group(1))
# e o mesmo processador 65816 com as mesmas tabelas
code = rd('..', 'src', 'SnesCode.cs')
for n in ('CpuData', 'GlueData', 'StubData', 'Single', 'Moved', 'Original', 'ToolJumps'): port = port.replace('/*' + n + '*/', re.search(r'\b' + n + r' = "([^"]*)"', code).group(1))
port = port.replace('/*Tables*/', re.search(r'string\[\] Tables = \{(.*?)\};', code, re.S).group(1)); port = port.replace('/*StubCfg*/0', re.search(r'StubCfg = (\d+)', code).group(1))
for n in ('GlueAt', 'StubAt'): port = port.replace('/*' + n + '*/', re.search(n + r' = \{([^}]*)\}', code).group(1))
html = rd('modelo.html').replace('/*NUCLEO*/', rd('nucleo.js') + '\n' + port).replace('/*NOMES*/', js)
open(os.path.join(here, 'index.html'), 'w', encoding='utf-8', newline='\n').write(html); print(len(html), len(names['Sprites']), len(names['Standard']))
