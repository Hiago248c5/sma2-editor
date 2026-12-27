// ---------- transplante de um hack de SNES (igual a src/Transplant.cs, onde cada parte está explicada) ----------
// Roda no Worker. PRINTS vem de src/SnesPrints.cs.
const transplant = (() => {
const PRINTS = '/*IMPRESSOES*/';
const range = (n, from = 0) => Array.from({ length: n }, (_, i) => from + i);
const realPtr = p => p !== 0 && p !== 0xFFFFFF;

class SnesRom {
  constructor(file) {
    this.d = file.subarray(file.length % 1024); const d = this.d;
    this.sa1 = d.length > 0x7FD5 && (d[0x7FD5] & 15) === 3;
    const bad = () => { throw new Error('Este arquivo não é uma ROM de Super Mario World (SNES, versão USA) nem um hack dela.'); };
    if (d.length < 0x80000) bad();
    for (const [at, ...s] of [[0x05D90D, 0xB9, 0x00, 0xF0], [0x05D96B, 0xBF, 0x50, 0xD7, 0x05]]) s.forEach((v, i) => { if (this.b(at + i) !== v) bad(); });
  }
  at(a) {
    const bank = a >> 16 & 255, o = a & 0xFFFF, big = this.d.length > 0x400000;
    const p = this.sa1 ? bank >= 0xC0 ? (bank - 0xC0) * 0x10000 + o + (big ? 0x400000 : 0) : (bank >= 0x80 ? bank - 0x40 : bank) * 0x8000 + (o & 0x7FFF) : (bank & 0x7F) * 0x8000 + (o & 0x7FFF) + (big && bank < 0x80 ? 0x400000 : 0);
    if (p >= this.d.length) throw new Error('O hack aponta para fora do arquivo.');
    return p;
  }
  b(a) { return this.d[this.at(a)]; }
  w(a) { return this.b(a) | this.b(a + 1) << 8; }
  l(a) { return this.w(a) | this.b(a + 2) << 16; }
  bytes(a, n) { const p = this.at(a); if (p + n > this.d.length) throw new Error('O hack aponta para fora do arquivo.'); return this.d.slice(p, p + n); }
  // gráficos em LC_LZ2 ou LC_LZ3; null = não é esse formato
  unpack(a, lz3) {
    const d = this.d, o = [];
    for (let p = this.at(a); d[p] !== 0xFF;) {
      if (p >= d.length) return null;
      const c = d[p++]; let k = c >> 5, n = (c & 31) + 1;
      if (k === 7) { k = c >> 2 & 7; n = ((c & 3) << 8 | d[p++]) + 1; }
      if (k === 0) { if (p + n > d.length) return null; while (n-- > 0) o.push(d[p++]); }
      else if (k === 1) { while (n-- > 0) o.push(d[p]); p++; }
      else if (k === 2) { for (let i = 0; i < n; i++) o.push(d[p + (i & 1)]); p += 2; }
      else if (k === 3) { for (let i = 0; i < n; i++) o.push(lz3 ? 0 : d[p] + i & 255); if (!lz3) p++; }
      else {
        let s; if (lz3 && d[p] >= 0x80) s = o.length - (d[p++] & 0x7F) - 1; else { s = d[p] << 8 | d[p + 1]; p += 2; }
        for (let i = 0; i < n; i++) {
          let v = o[lz3 && k === 6 ? s - i : s + i]; if (v === undefined) return null;
          if (lz3 && k === 5) { let r = 0; for (let b = 0; b < 8; b++) r |= (v >> b & 1) << 7 - b; v = r; }
          o.push(v);
        }
      }
      if (p > d.length || o.length > 0x8000) return null;
    }
    return Uint8Array.from(o);
  }
}

const DIRECT_HOOK = 0x1806C, BLOCKS_HOOK = 0xF5DA, STATE_TABLE = 0x440, LOAD_STATE = 0x22, GFX_TABLE = 0xD5780, SPRITE_LISTS = 0xD56A0, SCENE_LISTS = 0xD5714, SHARED_COLORS = 0xD5964 - 0x30B0;
const FILES = 0x32, VRAM = 0x06000000, PAL_BUFFER = 0x02012C00, AIR = 0x25;
const AIR_POOL = [...range(0x79, 0x73), ...range(0x2B, 0x3F)], SOLID_POOL = [...range(0x19, 0x140), ...range(0xA, 0x15C), ...range(4, 0x13B)], LEDGE_POOL = range(0x11, 0x100);
const MOVED = new Set([0x03, 0x12, 0x24, 0x26, 0x27, 0x28, 0x29, 0x2A, 0x2B, 0x2F, 0x30, 0x31]);
const P_GFX = 512, P_COLOR = P_GFX + FILES * 128, P_NAME = P_COLOR + 824, P_MESSAGE = P_NAME + 96, P_BLOCK = P_MESSAGE + 192, P_PICTURE = P_BLOCK + 544, P_STUB = P_PICTURE + 18, SAME_TILES = 2048 + (P_STUB + 1) * 2;
const PICTURES = [0xD900, 0xDAB9, 0xDC71, 0xDD44, 0xDE54, 0xDF59, 0xE103, 0xE472, 0xE674, 0xE684, 0xE7C0, 0xE8EE, -1, 0xE8FE, 0xEC82, 0xEF80, 0xF175, 0xF45A];
const PLAYER_REDRAWN = [0x46, 0x47, 0x48, 0x49, 0x4A, 0x4B, 0x56, 0x57, 0x58, 0x59, 0x5A, 0x5B, 0xA8, 0xA9, 0xB8, 0xB9, 0xD3, 0x148, 0x149, 0x158, 0x159, 0x162, 0x164, 0x168, 0x197, 0x198, 0x1B7, 0x28E, 0x28F, 0x29E, 0x29F];
const MOVING_REDRAWN = [...range(0x40, 0x40), 0x86, 0x87, 0x96, 0x97, 0x147, 0x157, 0x167, 0x177, 0x179, 0x17A, 0x17B, 0x17C, 0x17E, 0x17F];
const fnv = b => { let h = 0x811C9DC5; for (const v of b) h = Math.imul(h ^ v, 0x01000193); return h >>> 0; }, hash = b => { const h = fnv(b); return (h >>> 16 ^ h) & 0xFFFF; };
const order = (i, sprite) => sprite ? i & ~0x30 | (i & 0x10) << 1 | (i & 0x20) >> 1 : i;
const entry = w => w & 0x3FF | (w >> 14 & 1) << 10 | w >> 15 << 11 | (w >> 10 & 7) << 12;
const above = w => (w[0] >> 13 & 1) << 3 | (w[1] >> 13 & 1) << 2 | (w[2] >> 13 & 1) << 1 | w[3] >> 13 & 1;
const gbaColor = c => { const up = v => Math.min(31, v + 6); return c === 0 ? 0 : up(c & 31) | up(c >> 5 & 31) << 5 | up(c >> 10 & 31) << 10; };
const le16 = v => [v & 255, v >> 8 & 255], le32 = v => [v & 255, v >>> 8 & 255, v >>> 16 & 255, v >>> 24];
function pixels8(file, tile, size) {
  size ||= file.length <= 0xC00 && file.length !== 0x800 ? 24 : 32; const p = tile * size, o = new Uint8Array(64); if (p + size > file.length) return o;
  for (let y = 0; y < 8; y++) for (let x = 0; x < 8; x++) {
    const s = 7 - x; o[y * 8 + x] = file[p + y * 2] >> s & 1 | (file[p + y * 2 + 1] >> s & 1) << 1 | (size === 24 ? (file[p + 16 + y] >> s & 1) << 2 : (file[p + 16 + y * 2] >> s & 1) << 2 | (file[p + 17 + y * 2] >> s & 1) << 3);
  }
  return o;
}
const pack8 = px => Uint8Array.from({ length: 32 }, (_, i) => px[i * 2] | px[i * 2 + 1] << 4);
const DIRECT_CODE = '/*DirectCode*/', BLOCKS_CODE = '/*BlocksCode*/', COPIES_CODE = '/*CopiesCode*/';
const SCROLL_CODE = '/*ScrollCode*/', SETUP_CODE = '/*SetupCode*/', START_CODE = '/*StartCode*/', HIDE_CODE = '/*HideCode*/', MESSAGE_CODE = '/*MessageCode*/', END_CODE = '/*EndCode*/';
const SCROLL_FACTOR = range(32).map(i => ({ 0: 0, 2: 0x8000, 3: 0x4000, 4: 0x800, 5: 0x3333, 24: 0x2000, 25: 0x1000, 26: 0x400 })[i] ?? 0x10000), SCROLL_SPEED = [0x40, 0x80, 0x100, 0x200, -0x40, -0x80, -0x100, -0x200, -0x300, -0x400, 0x300, 0x400], LAYER3_ROW = 14, LAYER3_TILES = 0x100;
const thumbCode = (hex, ...pool) => Uint8Array.from([...hex.match(/..../g).flatMap(h => le16(parseInt(h, 16))), ...pool.flatMap(le32)]);
const snesLetter = c => c === 0x5D ? "'" : c === 0x5A ? '#' : c < 26 ? String.fromCharCode(65 + c) : c >= 0x40 && c < 0x5A ? String.fromCharCode(97 + c - 0x40) : c >= 0x64 && c < 0x6B ? String.fromCharCode(49 + c - 0x64) : { 0x1A: '!', 0x1B: '.', 0x1C: '-', 0x1D: ',', 0x1E: '?' }[c] || ' ';
const snesText = b => Array.from(b, snesLetter).join('');

// ---------- ASM do hack: processador 65816 dentro da ROM (igual a src/SnesCode.cs, onde cada parte está explicada) ----------
const snesCode = (() => {
  const hex = s => parseInt(s, 16), decode = s => Uint8Array.from(atob(s), c => c.charCodeAt(0)), HOOK = 0x6D1A4, PLAY_STATE = 0x24;
  const TABLES = [/*Tables*/], GLUE_AT = [/*GlueAt*/], STUB_AT = [/*StubAt*/], STUB_CFG = /*StubCfg*/0, HOOKS = [0x05808C, 0x00A5EE, 0x009322, 0x00A242, 0x00A2EE];
  const pairs = s => s.split(' ').map(v => v.split(':')), SINGLE = pairs('/*Single*/'), MOVED_TO = new Map(pairs('/*Moved*/').map(v => v.map(hex))), ORIGINAL = pairs('/*Original*/'), TOOLS = new Set('/*ToolJumps*/'.split(' ').map(hex));
  function mapOf(sa1, special) {
    const map = new Uint16Array(0x2800), fields = [];
    for (const r of SINGLE) { const [from, to, n] = r.map(hex); for (let i = 0; i < n; i++) map[from + i] = to + i; }
    for (const t of TABLES) {
      const [head, ...part] = t.split(' '), [base, step, count] = head.split(':').map(hex);
      for (const f of part) { const [from, k] = f.split('='), two = k.replace(/s$/, '').split('>'); fields.push([hex(from), base + hex(two[0]), step, count, k.endsWith('s') ? 0 : two.length > 1 ? base + hex(two[1]) : -1]); }
    }
    if (sa1) { map.copyWithin(0x2000, 0, 0x100); for (const to of MOVED_TO.values()) for (let i = 0; i < 22; i++) map[to - (to < 0x4000 ? 0x1000 : 0x6000) + i] = 0; }
    for (const [from, first, step, count, second] of fields) {
      let to = sa1 && MOVED_TO.has(from) ? MOVED_TO.get(from) : from; to = to >= 0x6000 ? to - 0x6000 : to >= 0x3000 ? to - 0x1000 : to;
      for (let i = 0; i < count; i++) {
        const at = first + i * step; if (second < 0) { map[to + i] = at; continue; }
        map[to + i] = 0x8000 | special.length / 2; special.push(at, second ? second + i * step : 0);
      }
    }
    return map;
  }
  const jumps = (h, at) => { const op = h.b(at); return (op === 0x5C || op === 0x22) && (h.b(at + 3) & 0x7F) >= 0x10; };
  function leaves(h, a) {
    const op = h.b(a); if (op !== 0x5C && op !== 0x22) return false;
    const bank = h.b(a + 3); if (bank < (h.sa1 ? 0x11 : 0x10) || bank >= 0x40 || h.w(a + 1) < 0x8000) return false;
    const before = (a & 0xFFFF) === 0x8000 ? 0 : h.b(a - 1), first = h.l(h.l(a + 1)); return (op === 0x5C || before < 0x50 || before > 0x54) && first !== 0 && first !== 0xFFFFFF;
  }
  function patched(h) {
    const o = new Set();
    for (const r of ORIGINAL) {
      const at = hex(r[0]), size = hex(r[1]); let changed = false;
      if (h.sa1) for (let a = at; a < at + size - 3 && !changed; a++) changed = leaves(h, a) && !TOOLS.has(a);
      else changed = hash(h.bytes(at, size)) !== hex(r[2]);
      if (changed) for (const i of r[3].split(',')) o.add(hex(i));
    }
    return o;
  }
  function others(h) {
    const skip = new Set(TOOLS); let n = 0; for (const r of ORIGINAL) for (let i = 0; i < hex(r[1]); i++) skip.add(hex(r[0]) + i);
    for (let bank = 0; bank < 8; bank++) for (let a = 0x8000; a < 0xFFFC; a++) { const at = bank << 16 | a; if ((at < 0x06F660 || at >= 0x06F800) && leaves(h, at) && !skip.has(at)) { n++; a += 3; } }
    return n;
  }
  function blocks(h) {
    if (h.b(0x06F660) !== 0x20) return null;
    const text = [...'GPS_VeRsIoN'].map(c => c.charCodeAt(0)); let at = h.d.indexOf(text[0]); while (at >= 0 && !text.every((c, i) => h.d[at + i] === c)) at = h.d.indexOf(text[0], at + 1);
    if (at < 0) return null;
    const banks = h.d[at + 13] | h.d[at + 14] << 8 | h.d[at + 15] << 16; return t => t < 0x4000 && h.b(banks + t) !== 0;
  }
  function install(rom, h) {
    const special = [], map = mapOf(h.sa1, special), raw = decode('/*CpuData*/'), cpu = new Uint8Array(raw.length + 3 & ~3), stubs = decode('/*StubData*/'), changed = patched(h), own = new Uint8Array(32); cpu.set(raw);
    for (const i of changed) if (i < 0x100) own[i >> 3] |= 1 << (i & 7);
    const parts = []; let size = 0; const add = b => { size = size + 3 & ~3; parts.push([size, b]); const p = size; size += b.length; return p; }, halves = l => Uint8Array.from([...l].flatMap(le16));
    const levels = add(new Uint8Array(LEVELS * 12)), code = add(cpu), table = add(halves(map)), spec = add(halves(special)), owns = add(own), glue = add(decode('/*GlueData*/')), cfg = add(new Uint8Array(56)), stub = add(stubs), data = add(h.d);
    const o = new Uint8Array(size + 4); for (const [p, b] of parts) o.set(b, p); o.fill(1, size);
    const states = rom.ptr(STATE_TABLE); let at = -1, load = rom.u32(states + LOAD_STATE * 4), play = rom.u32(states + PLAY_STATE * 4);
    if (rom.u32(HOOK) === 0x47184B00) { const old = rom.ptr(rom.ptr(HOOK + 4) - 1 + STUB_CFG); load = rom.u32(old + 40); play = rom.u32(old + 44); if (rom.u32(old + 16) === h.d.length) { at = rom.ptr(old + 24); rom.data.set(o, at); } }
    if (at < 0) at = rom.append(o);
    const b0 = BASE + at; let hooks = 0; HOOKS.forEach((k, i) => { if (jumps(h, k)) hooks |= 1 << i; });
    if (h.sa1 && h.l(0x108008) === 0xB7FCA9 && h.l(0x10800B) === 0x01888D) hooks |= 32; if (changed.has(0x100)) hooks |= 64; if (changed.has(0x101)) hooks |= 128;
    [b0 + code, cpu.length / 4, b0 + table, b0 + data, h.d.length, h.sa1 ? 1 : 0, b0 + levels, b0 + spec, b0 + levels + LEVELS * 4, b0 + owns, load, play, hooks, b0 + levels + LEVELS * 8].forEach((v, i) => rom.put32(at + cfg + i * 4, v));
    for (let i = at + stub; i < at + stub + stubs.length; i += 4) { const v = rom.u32(i); if (v === 0x11111111) rom.put32(i, b0 + cfg); else if (v >= 0x22222220 && v < 0x22222226) rom.put32(i, b0 + glue + GLUE_AT[v - 0x22222220] + 1); }
    [[HOOK, 0], [0x2BB3C, 1], [0x7081C, 4], [0x70A14, 5]].forEach(([p, k]) => { rom.put32(p, 0x47184B00); rom.put32(p + 4, b0 + stub + STUB_AT[k] + 1); });
    rom.put32(states + PLAY_STATE * 4, b0 + stub + STUB_AT[2] + 1); rom.put32(states + LOAD_STATE * 4, b0 + stub + STUB_AT[3] + 1);
    return at + levels;
  }
  return { blocks, patched, others, install, hasSprites: h => [0x0187A7, 0x018127, 0x07F785].every(a => h.b(a) === 0x5C), hasLevels: h => HOOKS.some(k => jumps(h, k)) };
})();

class Transplant {
  constructor(rom, file) {
    this.rom = rom; this.hack = new SnesRom(file); this.prints = Uint8Array.from(atob(PRINTS), c => c.charCodeAt(0)); this.bulk = new Uint8Array(1 << 20); this.used = 0; this.fixups = []; this.artAt = new Map(); this.unpacked = new Map();
    this.missing = new Map(); this.failed = []; this.spriteFiles = new Set(); this.partial = new Set(); this.lifted = new Set(); this.tops = new Map(); this.readMain = new Map(); this.changed = new Set();
    this.codeTable = -1; this.coded = this.owned = this.conditional = this.levels = this.layers3 = this.tiles = this.frames = this.colors = this.names = this.messages = 0;
  }
  print(i) { return this.prints[2048 + i * 2] | this.prints[2049 + i * 2] << 8; }
  miss(what, n = 1) { if (n > 0) this.missing.set(what, (this.missing.get(what) || 0) + n); }

  // ---------- leitura das fases do hack ----------
  item(p) {
    const h = this.hack, a = h.b(p), b = h.b(p + 1), c = h.b(p + 2), num = (a & 0x60) >> 1 | b >> 4;
    return [num, num === 0 ? c === 0 ? 4 : c === 2 ? 5 : 3 : num === 0x22 || num === 0x23 ? 4 : num === 0x27 || num === 0x29 ? [5, 5, 6, 7][h.b(p + 3) >> 6] : num === 0x2D ? 5 : 3];
  }
  stream(p) {
    let e = p + 5; while (this.hack.b(e) !== 0xFF) { e += this.item(e)[1]; if (e - p > 0x7000) throw new Error('Dados da fase corrompidos (sem marca de fim).'); }
    return this.hack.bytes(p, e + 1 - p);
  }
  spritePointer(n) { const bank = this.hack.b(0x0EF100 + n); return (bank === 0xFF ? 7 : bank) << 16 | this.hack.w(0x05EC00 + n * 2); }
  spriteSize(extra, id) { const t = this.hack.l(0x0EF30C); return this.hack.b(0x0EF30F) === 0x42 && realPtr(t) ? Math.max(3, this.hack.b(t + extra * 256 + id)) : 3; }
  bypass(n) { const t = this.hack.l(0x0FF7FF); return realPtr(t) && this.hack.b(0x0FF7F0) === 0x08 && (this.hack.b(t + n * 32 + 1) & 0x80) !== 0; }
  palette(n) { const p = this.hack.b(0x0EF570) === 0xC2 ? this.hack.l(0x0EF600 + n * 3) : 0; return realPtr(p) ? p : 0; }
  isChanged(n) {
    const h = this.hack; if (this.bypass(n) || this.palette(n)) return true;
    const first = this.stream(h.l(0x05E000 + n * 3)), back = h.l(0x05E600 + n * 3), p = this.spritePointer(n), all = [...first]; let e = p + 1;
    if (h.b(e) === 0xFF && hash(first) === this.print(P_STUB)) return false;
    if (this.hasPicture(n)) { const id = this.knownPicture(n, false); if (id < 0) return true; all.push(...le16(PICTURES[id])); } else all.push(...this.stream(back));
    while (h.b(e) !== 0xFF) e += this.spriteSize(h.b(e) >> 2 & 3, h.b(e + 2));
    const sprites = h.bytes(p, e + 1 - p); sprites[0] &= 0xC0;
    all.push(...sprites); for (const t of [0x05F000, 0x05F200, 0x05F400, 0x05F600]) all.push(h.b(t + n));
    const q = n * 4, d = this.prints; return fnv(all) !== (d[q] | d[q + 1] << 8 | d[q + 2] << 16 | d[q + 3] << 24) >>> 0;
  }
  pictureFlags(n) { const h = this.hack; return h.b(0x0EF300) === 0x8B && h.l(0x05E600 + n * 3) >> 16 !== 0xFF ? h.b(0x0EF310 + n) : 0; }
  hasPicture(n) { const h = this.hack, f = this.pictureFlags(n); return h.l(0x05E600 + n * 3) >> 16 === 0xFF || f !== 0xFF && ((f & 8) !== 0 || (f & 0xE) === 6 && !modeHasObjects2(h.b(h.l(0x05E000 + n * 3) + 1) & 31)); }
  pictureTable(n) { const f = this.pictureFlags(n); return f & 8 ? this.hack.l(0x0EFD50) : this.hack.l(0x0EFD50 + (f >> 4) * 3); }
  pictureBytes(n) {
    const h = this.hack, raw = []; let p = h.l(0x05E600 + n * 3);
    while (raw.length < 0x800 && !(h.b(p) === 0xFF && h.b(p + 1) === 0xFF)) { const c = h.b(p++); let k = (c & 127) + 1; if (c >= 128) { while (k-- > 0) raw.push(h.b(p)); p++; } else while (k-- > 0) raw.push(h.b(p++)); }
    return raw;
  }
  knownPicture(n, blocks = true) {
    const h = this.hack, back = h.l(0x05E600 + n * 3); if (back >> 16 === 0xFF) return PICTURES.indexOf(back & 0xFFFF);
    if (!(this.pictureFlags(n) & 8)) return -1;
    const raw = this.pictureBytes(n), table = this.pictureTable(n), page = (this.pictureFlags(n) & 0x10) << 4;
    if (blocks && table !== 0x0D9100)
      for (const tile of new Set(raw)) for (let q = 0; q < 4; q++) if (!realPtr(table) || entry(h.w(table & 0xFF0000 | table + (tile | page) * 8 + q * 2 & 0xFFFF)) !== this.rom.u16(0xE0B58 + (tile | page) * 8 + q * 2)) return -1;
    const k = hash(raw.slice(0, 864)); return PICTURES.findIndex((v, i) => v > 0 && this.print(P_PICTURE + i) === k);
  }
  lookOf(tile) {
    const h = this.hack; let acts = tile;
    if (h.b(0x06F623) === 0xBF)
      for (let guard = 0; acts >= 0x200; guard++) {
        if (guard === 32) { acts = AIR; break; }
        const table = acts < 0x4000 ? h.l(0x06F624) : h.b(0x06F639) === 0xBF ? h.l(0x06F63A) : 0; if (!realPtr(table)) { acts = AIR; break; }
        acts = h.w(table & 0xFF0000 | table + acts * 2 & 0xFFFF);
      }
    if (tile < 0x200) return { acts: tile, words: null };
    const def = this.definition(tile); return { acts, words: def ? range(4).map(i => h.w(def + i * 2)) : null };
  }
  definition(tile) {
    const h = this.hack; if (h.w(0x06F540) !== 0x00C9) return 0;
    const code = [0x06F552, 0x06F55B, 0x06F566, 0x06F56F, 0x06F593, 0x06F59C, 0x06F5A7][tile >> 12] ?? 0x06F5B0;
    if (h.b(code) !== 0x69 || h.b(code + 3) !== 0xA0) return 0;
    const bank = h.b(code + 5); if (!bank) return 0;
    const carry = tile >= 0x2000 && tile < 0x4000 || tile >= 0x6000 ? 1 : 0; return bank << 16 | tile * 8 + h.w(code + 1) + carry & 0xFFFF;
  }
  objects(p, vertical, w, exits) {
    const h = this.hack, list = []; let screen = 0, high = 0; p += 5;
    for (let n; h.b(p) !== 0xFF; p += n) {
      let num; [num, n] = this.item(p); const a = h.b(p), b = h.b(p + 1), c = h.b(p + 2), x = b & 15; let y = a & 31;
      if (num === 0 && (c === 0 || c === 2)) {
        if (a & 0x80) screen++;
        if (exits) w.exits.push({ screen: a & 31, flags: b & 15, dest: n === 4 ? h.b(p + 3) : h.w(p + 3) }); continue;
      }
      if (a & 0x80) screen++;
      if (num === 0 && c === 1) { screen = a & 31; high = b & 15; continue; }
      if (!vertical) y += high * 32 - w.top;
      const direct = num === 0x22 || num === 0x23 || num === 0x27 || num === 0x29;
      if (screen >= 32 || !vertical && (y > 26 || y < 0 && (!direct || y + (c >> 4) < 0))) { this.miss('Blocos fora do tamanho de fase que o GBA aceita: {0}.'); continue; }
      if (num === 0 && (c < 0x10 || c >= 0x98) || num === 0x2D) { this.miss('Objetos customizados (dependem de ASM): {0}.'); continue; }
      if (num >= 0x22 && num < 0x2E && !direct) continue;
      if (!direct) { list.push({ screen, x, y, num, size: c }); continue; }

      const wide = (c & 15) + 1, d = h.b(p + 3); let tall = (c >> 4) + 1, tile, pw = 1, ph = 1, flag = -1;
      if (num < 0x24) tile = num - 0x22 << 8 | d;
      else {
        tile = (d & 63 | (num === 0x29 ? 64 : 0)) << 8 | h.b(p + 4); const kind = d >> 6;
        if (kind === 1) { pw = wide; ph = tall; }
        else if (kind >= 2) { const q = h.b(p + 5); pw = (q & 15) + 1; ph = (q >> 4) + 1; }
        if (kind === 3 && h.b(p + 6) < 0x80 && exits && this.codeTable >= 0) { flag = h.b(p + 6); this.conditional++; }
        else if (kind === 3 && h.b(p + 6) < 0x80) { this.miss('Blocos condicionais (dependem de ASM): {0}.'); continue; }
      }
      if (!vertical) tall = Math.min(tall, 27 - y);
      const single = pw === 1 && ph === 1;
      for (let r = Math.max(0, vertical ? 0 : -y); r < tall; r += single ? tall : 1)
        for (let k = 0; k < wide;) {
          const t = tile + k % pw + r % ph * 16; let run = 1; while (k + run < wide && pw === 1) run++;
          const o = { flag, screen, x, y: Math.max(0, y), num: 0x25, size: run - 1 | (single ? tall - r - 1 : 0) << 4, tile: t };
          if (vertical) { const cell = cellOf(o, true); cell.x += k; cell.y += r; if (cell.x < 32 && cell.y >> 4 < 32) { placeAt(o, cell, true); list.push(o); } }
          else { o.x = x + k & 15; o.screen = screen + (x + k >> 4); o.y = y + r; if (o.screen < 32) list.push(o); }
          if (!w.looks.has(t)) w.looks.set(t, this.lookOf(t));
          k += run;
        }
    }
    return list;
  }
  topRow(p, entrance) {
    const h = this.hack, rows = new Int32Array(600); let high = 0, last = 0;
    for (p += 5; h.b(p) !== 0xFF;) {
      const [num, n] = this.item(p), c = h.b(p + 2), y = h.b(p) & 31; if (num === 0 && c === 1) high = h.b(p + 1) & 15;
      if (!(num === 0 && c < 0x10)) for (let k = 0; k <= (num === 0 ? 0 : c >> 4); k++) { rows[high * 32 + y + k]++; last = Math.max(last, high * 32 + y + k); }
      p += n;
    }
    if (last < 27 && entrance < 27) return 0;
    let best = -1, most = -1; for (let t = Math.max(0, entrance - 24); t <= entrance; t++) { const s = rows.subarray(t, t + 27).reduce((a, v) => a + v, 0); if (s > most) { most = s; best = t; } }
    return best;
  }
  readLevel(n) {
    const hk = this.hack, rom = this.rom, old = rom.read(n), lv = rom.read(n), p = hk.l(0x05E000 + n * 3), h = hk.bytes(p, 5), w = { lv, exits: [], looks: new Map(), top: 0, coded: [], own: [], conds: [] };
    lv.header = Uint8Array.from([h[0], (h[4] >> 4 & 3) << 5 | h[1] & 31, h[2] & 0x7F, h[3], h[4] & 0xCF, h[1] >> 5 << 4, 0]);
    if ((old.header[4] & 15) === (h[4] & 15)) { lv.header[1] |= old.header[1] & 0x80; lv.header[4] |= old.header[4] & 0x30; lv.header[5] |= old.header[5] & 15; lv.header[6] = old.header[6]; }
    const f0 = hk.b(0x05F000 + n), f2 = hk.b(0x05F200 + n), f4 = hk.b(0x05F400 + n), f6 = hk.b(0x05F600 + n);
    lv.main = Uint8Array.from([f0, f2, f4 & 0xF0 | f4 & 3, f4 >> 2 & 3, f6]);
    rom.setMode(lv, h[1] & 31); const vertical = (rom.data[0xD9604 + (h[1] & 31)] & 1) !== 0; if (vertical) lv.main[4] |= 0x60;
    const de = hk.b(0x05DD00) === 0x2C ? hk.b(0x05DE00 + n) : 0;
    if (de & 0x20 && de !== 0xFF) {
      const x = (de & 8) << 4 | (f2 & 7) << 4, s = f6 & 31; let y = (f0 & 15) << 4 | (hk.b(0x06FC00 + n) & 63) << 8;
      if (!vertical) { w.top = this.topRow(p, y >> 4); y -= w.top * 16; this.tops.set(n, w.top); }
      rom.moveMain(lv, vertical ? { x: x | (de & 16) << 4, y: y & 255 | s << 8 } : { x: x | s << 8, y });
    }
    w.three = this.readLayer3(n, w);
    this.readMain.set(n, lv.main); lv.midwayLevel = 0; lv.midway = Uint8Array.from([lv.main[0], lv.main[1] & 7, f4 & 0xF0 | lv.main[2] & 15, lv.main[3]]);

    lv.objects = this.objects(p, vertical, w, true);
    if (modeHasObjects2(lv.header[1] & 31)) { lv.background = 0xFF; lv.header2 = lv.header.slice(); lv.objects2 = this.objects(hk.l(0x05E600 + n * 3), vertical, w, false); if (!old.layer2) lv.layer2 = BACKGROUNDS[0]; }
    else { const id = Math.max(0, this.knownPicture(n)); lv.objects2 = null; lv.background = id; lv.layer2 = BACKGROUNDS[id]; }

    let sp = this.spritePointer(n), high = 0; const first = hk.b(sp) & 0xDF, news = hk.b(sp) & 0x20; lv.spriteHeader = (first & 31) === 8 ? first & 0xE0 : first; lv.sprites = [];
    for (sp++; ;) {
      const a = hk.b(sp); if (a === 0xFF) { if (!news || hk.b(sp + 1) >= 0x80) break; high = hk.b(sp + 1); sp += 2; continue; }
      const b = hk.b(sp + 1), i = hk.b(sp + 2), extra = a >> 2 & 3; sp += this.spriteSize(extra, i);
      if (extra >= 2 && i < 0xC0 && this.ownSprites) {
        const y = (a >> 4 | (a & 1) << 4) + high * 32 - w.top, x = b >> 4, screen = b & 15 | (a & 2) << 3; if (y < 0 || y > 31) { this.miss('Sprites fora do tamanho de fase que o GBA aceita: {0}.'); continue; }
        lv.sprites.push({ y, extra: 0, screen, x, id: 0x36, param: 0 }); const size = this.spriteSize(extra, i), more = range(4).map(k => k < size - 3 ? hk.b(sp - size + 3 + k) : 0), along = screen * 256 + x * 16;
        w.own.push([vertical ? y * 16 : along, vertical ? along : y * 16, i | (8 | (extra & 1) << 2) << 8, more[0] | more[1] << 8, more[2] | more[3] << 8]); this.owned++; continue;
      }
      if (extra >= 2 || i > 0xF5) { this.miss('Sprites customizados (dependem de ASM): {0}.'); continue; }
      const y = (a >> 4 | (a & 1) << 4) + high * 32 - w.top; if (y < 0 || y > 31) { this.miss('Sprites fora do tamanho de fase que o GBA aceita: {0}.'); continue; }
      lv.sprites.push({ y, extra, screen: b & 15 | (a & 2) << 3, x: b >> 4, id: i >= 0xC9 ? i + 3 : i, param: 0 });
    }
    return w;
  }

  // ---------- camada 3 ----------
  readLayer3(n, w) {
    if (!this.bypass(n)) return null;
    const h = this.hack, lv = w.lv, kind = lv.main[1] >> 6, t = h.l(0x0FF7FF) + n * 32, o = range(16).map(i => h.w(t + i * 2)), art = range(4).map(i => o[15 - i] & 0xFFF), file = o[1] & 0xFFF, wants = o[0] & 0x2000 && file !== 0x7F, map = wants ? this.file(file) : null;
    if (!map || kind === 1 || kind === 2) {
      if (wants && !map) lv.main[1] &= 0x3F;
      if (wants || kind === 3 && range(4).some(i => art[i] !== 0x28 + i)) { if (kind === 3) lv.main[1] &= 0x3F; this.miss('Imagens de camada 3 que não vieram: {0}.'); }
      return null;
    }
    lv.main[1] &= 0x3F;
    const start = [0xA0, 0, 0x80, 0x800][o[1] >> 14], size = [0x1000, 0x800, 0x400, 0][o[1] >> 12 & 3], skip = start < 0x800 ? start : 0, cells = Array(0x1000).fill(-1);
    for (let i = skip; i < size && i * 2 + 1 < map.length && start - skip + i < 0x1000; i++) cells[start - skip + i] = map[i * 2] | map[i * 2 + 1] << 8;
    const r = { tiles: [], map: [], colors: [] }, known = new Map(), used = new Set(); let front = 0, drawn = 0, lost = 0;
    for (const e of cells) {
      const tile = e & 0x3FF, bank = e >> 10 & 7, g = e >= 0 && tile < 0x200 ? this.file(art[tile >> 7]) : null, px = Array(64).fill(0); let word = 0xFC;
      if (g && ((tile & 127) + 1) * 16 <= g.length) for (let y = 0; y < 8; y++) for (let x = 0; x < 8; x++) { const p = (tile & 127) * 16 + y * 2, v = g[p] >> 7 - x & 1 | (g[p + 1] >> 7 - x & 1) << 1; if (v) px[y * 8 + x] = (bank & 3) * 4 + v; }
      if (px.some(v => v)) {
        drawn++; front += e >> 13 & 1; let flip = 0, at = -1;
        for (let f = 0; f < 4 && at < 0; f++) { const k = known.get(px.map((_, i) => px[i ^ (f & 1) * 7 ^ (f >> 1) * 56]).join()); if (k !== undefined) { at = k; flip = f; } }
        if (at < 0 && known.size < 0x100) { at = known.size; known.set(px.join(), at); r.tiles.push(...pack8(px)); }
        if (at < 0) lost++; else { word = LAYER3_TILES + at | (flip ^ e >> 14 & 3) << 10 | LAYER3_ROW + (bank >> 2) << 12; for (const v of px) if (v) used.add((bank & 4) * 4 + v); }
      }
      r.map.push(...le16(word));
    }
    this.miss('Partes da camada 3 que não couberam: {0}.', lost); if (!drawn) return null;
    const b = lv.header, pal = this.palette(n);
    for (let c = 0; c < 32; c++) {
      const k = c & 15, v = !used.has(c) ? 0 : pal ? h.w(pal + 2 + c * 2) : k >= 8 ? h.w(0x00B170 + (c >> 4) * 16 + (k - 8) * 2) : k === 1 ? 0x7FDD : h.w(0x00B0B0 + (b[0] >> 5) * 24 + (c >> 4) * 12 + (k - 2) * 2);
      r.colors.push(...le16(gbaColor(v & 0x7FFF)));
    }
    const own = (o[12] & 0x1000) !== 0, sub = own && (o[11] & 0x8000) !== 0, above = front * 2 > drawn && (h.b(h.l(0x05E000 + n * 3) + 2) & 0x80) !== 0, mode = b[1] & 31, blend = h.b(0x058477 + mode), clear = own && (o[11] & 0x4000) !== 0 && !sub;
    const high = o[10] >> 12 << 4 | o[9] >> 12, still = b[4] & 15, fixed = still === 1 || still === 3, left = o[11] >> 12 & 3, sideways = own ? o[14] >> 12 | (high & 0x80) >> 3 : fixed ? 2 : 0, upright = own ? o[15] >> 12 | (high & 0x40) >> 2 : 0;
    let down = own ? (o[13] >> 12 << 4 | o[12] >> 12 & 8) * 2 | (high & 0x1F) << 9 : fixed ? 0xC0 : 0xD0; if (own && high & 0x20) down -= 0x4000;
    const speed = i => i >= 6 && i < 18 ? SCROLL_SPEED[i - 6] / 64 : 0, order = above && !sub ? 0 : above || !(h.b(0x058437 + mode) & 2) && !sub ? 2 : 3, half = blend & 0xC0;
    r.record = [...le32(SCROLL_FACTOR[sideways]), ...le32(SCROLL_FACTOR[upright]), ...[left === 3 ? 0x100 : left * 0x40, down + (SCROLL_FACTOR[upright] * w.top * 16 >> 16), speed(sideways), speed(upright), 0xDC44 | order, clear ? 0x1748 : 0].flatMap(le16), half ? 8 : 0x1F, half ? 8 : 0x1C, clear ? 0x3F : 0, clear ? 0x3F : 0x1F];
    return r;
  }

  // ---------- gráficos ----------
  file(f) {
    if (this.unpacked.has(f)) return this.unpacked.get(f);
    const h = this.hack, ok = r => r && r.length >= 0x600 && r.length % 0x100 === 0 ? r : null; let r = null;
    const a = f < FILES ? h.b(0x00B992 + f) | h.b(0x00B9C4 + f) << 8 | h.b(0x00B9F6 + f) << 16 : f >= 0x80 && f < 0x100 ? h.l(0x0FF600 + (f - 0x80) * 3) : f >= 0x100 && realPtr(h.l(0x0FF937)) ? h.l(h.l(0x0FF937) + (f - 0x100) * 3) : 0;
    if (realPtr(a)) r = ok(h.unpack(a, false)) || ok(h.unpack(a, true));
    this.unpacked.set(f, r); return r;
  }
  upper(at) { let any = false; for (let k = 0; k < 32; k++) { const v = this.rom.data[at + k]; if (v & 15 && (v & 15) < 8 || v >> 4 && v >> 4 < 8) return false; any ||= v !== 0; } return any; }
  lift(px, to) { if (this.upper(to) && px.every(v => v < 8)) for (let k = 0; k < 64; k++) if (px[k]) px[k] += 8; return pack8(px); }
  player() {
    const h = this.hack; if (this.moving(0x080000 | h.w(0x00B8D8), 744, 0x177A54, true, PLAYER_REDRAWN)) this.poses();
    this.moving(0x080000 | h.w(0x00B88B), 384, 0x185A54, false, MOVING_REDRAWN);
  }
  poses() {
    const h = this.hack, d = this.rom.data;
    for (let i = 0; i < 192; i++) for (const [from, to] of [[0x00E00C, 0x109AD4], [0x00E0CC, 0x109C5C]]) { const s = h.b(from + i); d.set(le16(order((s & 0xF0) << 1 | (s & 8) << 6 | (s & 7) << 1, true)), to + i * 2); }
    const table = (from, count, to, turn) => { const b = Array.from(h.bytes(from, count), turn); if (b.every(v => v >= 0)) d.set(b, to); };
    table(0x00DCEC, 70, 0x10968C, v => v < 56 ? v : -1); table(0x00DD32, 28, 0x1096D2, v => v % 2 === 0 && v < 228 ? v / 2 : -1); table(0x00DFDA, 50, 0x1098D6, v => v === 0x80 ? v : v < 0x80 ? order(v, true) : -1);
    for (let a = 0xDD4E; a < 0xDF14; a++) if (![0xDDF0, 0xDDF2, 0xDED4, 0xDED6].includes(a)) d[a + 0xFB9A0] = h.b(a);
  }
  moving(from, count, at, player, redrawn) {
    const file = [false, true].map(z => this.hack.unpack(from, z)).find(f => f && (f.length === count * 32 || f.length === count * 24)), d = this.rom.data, news = new Map();
    if (!file) { this.miss('Arquivos de gráficos que não consegui abrir: {0}.'); return false; }
    const place = i => at + (player ? order(i, true) : i < 0x40 ? i : i - 0x40) * 32;
    for (let i = 0; i < count; i++) {
      if (!player && i >= 0x40 && i < 0x80) continue;
      const to = place(i), tile = this.lift(pixels8(file, i, file.length / count), to); if (tile.some((v, k) => v !== d[to + k])) news.set(i, tile);
    }
    const whole = player && [...news.keys()].filter(k => !redrawn.includes(k)).length > count / 4;
    for (const [k, v] of news) { if (!whole && redrawn.includes(k)) continue; d.set(v, place(k)); if (player) this.frames++; else this.tiles++; }
    return whole;
  }
  sharedArt() {
    const d = this.rom.data;
    for (let f = 0; f < FILES; f++) {
      if (f >= 0x27 && f <= 0x2B || f === 0x2F) continue;
      const file = this.file(f); if (!file) { this.miss('Arquivos de gráficos que não consegui abrir: {0}.'); continue; }
      const at = this.rom.ptr(GFX_TABLE + f * 4); if (at < 0) continue;
      for (let i = 0; i < 128; i++) {
        const px = pixels8(file, i), print = this.print(P_GFX + f * 128 + i), to = at + order(i, this.spriteFiles.has(f)) * 32;
        if (file.length > 0xC00) for (let k = 0; k < 64; k++) if (px[k] < 8 && (d[to + (k >> 1)] >> (k & 1) * 4 & 15) > 7) { this.lifted.add(f); break; }
        if (!print || hash(px.map(v => v & 7)) === print) continue;
        if (MOVED.has(f) || !(this.prints[SAME_TILES + f * 16 + (i >> 3)] >> (i & 7) & 1)) { this.partial.add(f); continue; }
        d.set(this.lift(px, to), to); this.tiles++;
      }
    }
  }
  sharedTables() {
    const d = this.rom.data;
    for (let p = 0x30A0, i = 0; p < 0x3710; p += 2, i++) { const c = this.hack.bytes(0x8000 + p, 2); if (hash(c) === this.print(P_COLOR + i)) continue; d.set(le16(gbaColor(c[0] | (c[1] & 0x7F) << 8)), SHARED_COLORS + p); this.colors++; }
    for (let i = 0; i < 544; i++) {
      const b = this.hack.bytes(0x0D8000 + i * 8, 8), print = this.print(P_BLOCK + i); if (!print || hash(b) === print) continue;
      for (let q = 0; q < 4; q++) d.set(le16(entry(b[q * 2] | b[q * 2 + 1] << 8)), (i < 334 ? 0xDF958 : 0xDF9A6) + i * 8 + q * 2);
    }
  }
  store(data) {
    const at = this.used + 3 & ~3; this.used = at + data.length; if (this.used > this.bulk.length) { const big = new Uint8Array(Math.max(this.used, this.bulk.length * 2)); big.set(this.bulk); this.bulk = big; }
    this.bulk.set(data, at); return at;
  }
  art(f, sprite) {
    const key = f << 1 | sprite; if (this.artAt.has(key)) return this.artAt.get(key);
    const file = this.file(f); let at = -1; if (file) { const o = new Uint8Array(0x1000); for (let i = 0; i < 128; i++) o.set(pack8(pixels8(file, i)), order(i, sprite) * 32); at = this.store(o); }
    this.artAt.set(key, at); return at;
  }

  // ---------- itens por fase ----------
  regions(n, lv, copies) {
    const h = this.hack, d = this.rom.data, ts = lv.header[4] & 15, ss = lv.header[2] & 15, t = h.l(0x0FF7FF), own = this.bypass(n), colors = this.palette(n) !== 0, slot = i => own ? h.w(t + n * 32 + i * 2) & 0xFFF : 0x7F;
    for (let i = 0; i < 4; i++) {
      this.region(copies, own ? slot(7 - i) : h.b(0x00A92B + ts * 4 + i), d[SCENE_LISTS + ts * 4 + i], false, VRAM + i * 0x1000, colors);
      this.region(copies, own ? slot(11 - i) : h.b(0x00A8C3 + ss * 4 + i), d[SPRITE_LISTS + ss * 4 + i], true, VRAM + 0x10000 + i * 0x1000, colors);
    }
    return [slot(3), slot(2), own ? slot(6) : h.b(0x00A92B + ts * 4 + 1)];
  }
  region(copies, file, usual, sprite, to, colors) {
    const whole = !sprite && (this.partial.has(file) || colors && this.lifted.has(file) || MOVED.has(file) && file !== usual); if (file === usual && !whole || file === 0x7F) return;
    let at = file < FILES && !whole && this.spriteFiles.has(file) === sprite ? this.rom.ptr(GFX_TABLE + file * 4) : -1; if (at >= 0) { copies.push([at, 0, to, 0x1000]); return; }
    at = this.art(file, sprite); if (at < 0) { this.miss('Arquivos de gráficos que não consegui abrir: {0}.'); return; }
    copies.push([at, 1, to, 0x1000]);
  }
  conditions(w) {
    const lv = w.lv, vertical = !!(lv.main[4] & 0x20);
    for (const o of lv.objects.filter(v => v.flag >= 0))
      for (let r = 0; r <= o.size >> 4; r++)
        for (let k = 0; k <= (o.size & 15); k++) {
          let at;
          if (vertical) { const c = cellOf(o, true), x = c.x + k, y = c.y + r; if (x > 31 || y >> 4 >= 32) continue; at = y >> 4 << 9 | (x & 16) << 4 | (y & 15) << 4 | x & 15; }
          else { const x = o.x + k, s = o.screen + (x >> 4), y = o.y + r; if (s >= 32 || y > 26) continue; at = s * 0x1B0 + y * 16 + (x & 15); }
          const last = w.conds.at(-1), slot = o.num - 0x25 << 8 | o.tile;
          if (last && last[0] === o.flag && last[2] === slot && last[1] + last[3] === at) last[3]++; else w.conds.push([o.flag, at, slot, 1]);
        }
    lv.objects = lv.objects.filter(v => !(v.flag >= 0));
  }
  hasCode(tile) { return !!this.codeOf && this.codeOf(tile); }
  dress(n, w, copies) {
    const h = this.hack, lv = w.lv, all = [...lv.objects, ...lv.objects2 || []].filter(o => isDirect(o.num)), scene = this.regions(n, lv, copies), count = new Map(), blocks = [];
    const fg2 = scene[2] === 0x7F ? null : this.file(scene[2]), drawn = !!fg2 && pixels8(fg2, 0x78).some(v => v); if (drawn) copies.push([this.store(new Uint8Array(32)), 1, VRAM + 0xF8 * 32, 32]);       // 0F8 é o tile vazio do jogo
    for (const o of all) if (w.looks.get(o.tile).words || this.hasCode(o.tile)) count.set(o.tile, (count.get(o.tile) || 0) + 1);
    const custom = [...count].map(([k, v]) => [k, this.hasCode(k) ? 100000 : v]).sort((a, b) => b[1] - a[1]).map(k => k[0]), number = new Map([...w.looks].map(([k, v]) => [k, v.acts])), image = this.hasPicture(n) && (this.knownPicture(n) < 0 || this.palette(n) !== 0);
    if (custom.length || image) {
      const strip = l => l.filter(o => !isDirect(o.num) || !w.looks.get(o.tile).words).map(o => { const k = { ...o }; if (isDirect(k.num)) { k.num = 0x25 + (number.get(o.tile) >> 8 & 1); k.tile = number.get(o.tile) & 255; } return k; });
      const plain = { ...lv, objects: strip(lv.objects), objects2: lv.objects2 && strip(lv.objects2) }, seen = new Set([...range(0x80), 0x80, 0x81, 0x90, 0x91, 0xF8]); let used = null;
      try { const img = this.view.render(plain); used = img.used; for (const t of used) for (const e of this.view.words(t)) seen.add(e & 0x3FF); if (!image) for (const e of this.view.backWords()) seen.add(e & 0x3FF); }
      catch (e) { if (e.constructor !== Error) throw e; this.failed.push(['Fase {0}: sem os blocos customizados; o jogo não montou a fase.', n.toString(16).toUpperCase().padStart(3, '0')]); }
      if (used) {
        const words = new Map(), same = new Map(); let short = 0;
        for (const t of custom) {
          const look = w.looks.get(t), acts = look.acts, air = acts === AIR || AIR_POOL.includes(acts), solid = acts === 0x130 || acts === 0x132 || SOLID_POOL.includes(acts), ledge = LEDGE_POOL.includes(acts), key = (this.hasCode(t) ? t + ':' : '') + (air ? 'a' : solid ? 's' : ledge ? 'l' : acts) + ':' + look.words;
          let to = same.get(key);
          if (to === undefined) { to = (air ? AIR_POOL : solid ? SOLID_POOL : ledge ? LEDGE_POOL : [acts]).find(v => !used.has(v) && !words.has(v) && v !== AIR); if (to === undefined && !look.words && acts !== AIR) to = acts; if (to !== undefined) { if (look.words) words.set(to, look.words); else used.add(to); same.set(key, to); } }
          if (to !== undefined) number.set(t, to); else if (look.words) short++;
          if (this.hasCode(t)) { if (to !== undefined) { w.coded.push([to, t, look.acts]); this.coded++; } else this.miss('Blocos com ASM que ficaram sem efeito, por falta de lugar: {0}.'); }
        }
        this.miss('Blocos customizados que ficaram com o desenho de um bloco do jogo: {0}.', short);
        const picture = image ? this.readPicture(n) : null, every = [...words.values()].flat().concat(picture || []); for (const e of every) if ((e & 0x3FF) < 0x200) seen.add(e & 0x3FF);
        const free = range(0x180, 0x80).filter(v => !seen.has(v)), moved = new Map(); let lost = 0;
        for (const e of [...new Set(every.map(v => v & 0x3FF).filter(v => v >= 0x200 && v < 0x300 || v === 0xF8 && drawn))].sort((a, b) => a - b)) {
          const f = scene[e === 0xF8 ? 2 : e - 0x200 >> 7], at = f === 0x7F ? -1 : this.art(f, false); if (at < 0 || !free.length) { lost++; continue; }
          moved.set(e, free.shift()); copies.push([at + (e & 127) * 32, 1, VRAM + moved.get(e) * 32, 32]);
        }
        this.miss('Tiles 8x8 dos arquivos BG2 e BG3 que não couberam: {0}.', lost);
        const place = e => { const v = e & 0x3FF; return entry(moved.has(v) ? e & ~0x3FF | moved.get(v) : v < 0x200 ? e : e & ~0x3FF | 0xF8); };
        for (const [k, v] of words) blocks.push(...le16(k), above(v), 0, ...v.flatMap(e => le16(place(e))));
        if (picture) this.picture(picture.map(place), copies);
      }
    }
    for (const o of all) { const v = number.get(o.tile); o.num = 0x25 + (v >> 8 & 1); o.tile = v & 255; }
    const pal = this.palette(n);
    if (pal) {
      const raw = range(256).map(i => h.w(i === 0 ? pal : pal + 2 + i * 2) & 0x7FFF), at = this.store(raw.flatMap(c => le16(gbaColor(c)))), times = new Map(); for (const v of raw) times.set(v, (times.get(v) || 0) + 1);
      const good = i => i < 256 && !(raw[i] && times.get(raw[i]) >= 48) && (i < 134 || i > 143);
      for (let i = 0; i < 256;) {
        if (!good(i)) { i++; continue; }
        const from = i++; while (good(i) && i !== 128) i++;
        copies.push([at + from * 2, 1, PAL_BUFFER + (from < 128 ? from * 2 : 512 + (from - 128) * 2), (i - from) * 2]);
      }
    }
    return blocks;
  }
  readPicture(n) {
    const h = this.hack, raw = this.pictureBytes(n), table = this.pictureTable(n), page = this.pictureFlags(n) & 0x10, original = (this.pictureFlags(n) & 8) !== 0, o = Array(0x1000).fill(0);
    if (raw.length < (original ? 864 : 0x800) || !realPtr(table)) { this.miss('Fundos que não consegui ler: {0}.'); return o; }
    for (let i = 0; i < 0x400; i++) {
      const cell = original ? (i >> 9) * 0x1B0 + Math.min(26, i >> 4 & 31) * 16 + (i & 15) : i, tile = raw[cell] | (original ? page << 4 : raw[0x400 + i] << 8), def = table & 0xFF0000 | table + tile * 8 & 0xFFFF;
      for (let q = 0; q < 4; q++) o[i * 4 + q] = h.w(def + q * 2);
    }
    return o;
  }
  picture(e, copies) {
    for (let half = 0; half < 2; half++) {
      const o = new Uint8Array(0x1000); for (let y = 0; y < 32; y++) for (let x = 0; x < 16; x++) for (let q = 0; q < 4; q++) o.set(le16(e[(half * 0x200 + y * 16 + x) * 4 + q]), ((y * 2 + (q & 1)) * 32 + x * 2 + (q >> 1)) * 2);
      const at = this.store(o); copies.push([at, 1, VRAM + 0xC000 + half * 0x800, 0x800], [at + 0x800, 1, VRAM + 0xD000 + half * 0x800, 0x800]);
    }
  }
  install() {
    const rom = this.rom, setPtr = (o, to) => rom.put32(o, to + BASE), jump = [0x00, 0x4B, 0x18, 0x47];
    if (hasTransplant(rom)) { this.blockTable = rom.ptr(DIRECT_HOOK + 4) - 1 - LEVELS * 8; this.copyTable = this.blockTable + LEVELS * 4; rom.data.fill(0, this.blockTable, this.blockTable + LEVELS * 8); return; }
    const at = rom.append(new Uint8Array(LEVELS * 8 + 512).fill(1)), d = rom.data; d.fill(0, at, at + LEVELS * 8); this.blockTable = at; this.copyTable = at + LEVELS * 4; let p = at + LEVELS * 8;
    const put = c => { d.set(c, p); p += c.length; }, NUMBER = 0x03002BBC, STATES = 0x03003F98, sprites = BASE + rom.spr;
    const direct = p; put(thumbCode(DIRECT_CODE, STATES, 0x1173, 0x08018075, 0x1178, 0x1164, 0x1171, 0x02005E00));
    const blocks = p; put(thumbCode(BLOCKS_CODE, NUMBER, STATES, 0x1194, sprites, BASE + this.blockTable, 0x808, 0x0800F5E5, G));
    const copies = p, state = rom.ptr(STATE_TABLE) + LOAD_STATE * 4; put(thumbCode(COPIES_CODE, rom.u32(state), BASE + p + 11, NUMBER, STATES, 0x1194, sprites, BASE + this.copyTable));
    d.set(jump, DIRECT_HOOK); setPtr(DIRECT_HOOK + 4, direct + 1); d.set([0x01, 0x49, 0x08, 0x47, 0xC0, 0x46], BLOCKS_HOOK); setPtr(BLOCKS_HOOK + 6, blocks + 1); d.set([0xC3, 0xE7], BLOCKS_HOOK + 0x76); setPtr(state, copies + 1);
  }

  installLayer3() {
    const rom = this.rom, d = rom.data; if (rom.u32(0x257E4) === 0x47184B00) { this.layer3Table = rom.ptr(0x257E8) - 1 - LEVELS * 4; d.fill(0, this.layer3Table, this.layer3Table + LEVELS * 4); return; }
    this.layer3Table = rom.append(new Uint8Array(LEVELS * 4 + 768).fill(1)); rom.data.fill(0, this.layer3Table, this.layer3Table + LEVELS * 4);
    const NUMBER = 0x087C, STATE = 0x03003F98, sprites = BASE + rom.spr, table = BASE + this.layer3Table, state = rom.ptr(STATE_TABLE) + LOAD_STATE * 4, find = [STATE, G, 0x10F3, NUMBER, sprites, 0x1194, table]; let at = this.layer3Table + LEVELS * 4;
    const put = c => { rom.data.set(c, at); at += c.length; return BASE + at - c.length + 1; }, here = () => BASE + at + 1, scroll = here(), setup = scroll + SCROLL_CODE.length / 2 + 16 * 4;
    put(thumbCode(SCROLL_CODE, ...find, setup, scroll + 64, 0x1190, 0x08C4, 0x08D4, 0x08C8, 0x08D8, 0x1CCA, 0x080257ED)); put(thumbCode(SETUP_CODE, 0x1038, 0x0832, 0x0834));
    const start = put(thumbCode(START_CODE, rom.u32(state), here() + 10, ...find, setup, here() + 70, scroll, here() + 78)), hide = put(thumbCode(HIDE_CODE, ...find, 0x08132E90, 0x06006000, 0x2400, 0x0600E080, 0x01000FC0, 0x0842, 0x08D4, 0xDC44, 0x083A));
    const message = put(thumbCode(MESSAGE_CODE, hide, here() + 10, 0x080098C1)), end = put(thumbCode(END_CODE, hide, here() + 10, G, 0x0800C20D));
    for (const [o, to] of [[0x257E4, scroll], [0x98B8, message], [0xC204, end]]) { rom.data.set([0x00, 0x4B, 0x18, 0x47], o); rom.put32(o + 4, to); } rom.put32(state, start);
  }

  // ---------- tudo junto ----------
  run(progress) {
    const rom = this.rom, works = [], fixups = [], tables = [];
    for (let i = 0; i < 104; i++) this.spriteFiles.add(rom.data[SPRITE_LISTS + i]); for (let i = 0; i < 104; i++) this.spriteFiles.delete(rom.data[SCENE_LISTS + i]);
    this.install(); this.installLayer3(); this.codeOf = snesCode.blocks(this.hack); this.ownSprites = snesCode.hasSprites(this.hack);
    if (this.codeOf || this.ownSprites || snesCode.hasLevels(this.hack) || snesCode.patched(this.hack).size) this.codeTable = snesCode.install(rom, this.hack); this.player(); this.sharedArt(); this.sharedTables(); this.view = new Renderer(rom.data);
    for (let n = 0; n < LEVELS; n++) {
      try { if (this.isChanged(n)) { const w = this.readLevel(n), copies = [], blocks = this.dress(n, w, copies); this.conditions(w); works.push({ w, blocks, copies }); this.changed.add(n); } }
      catch (e) { if (e.constructor !== Error) throw e; this.failed.push(['Fase {0}: {1}', n.toString(16).toUpperCase().padStart(3, '0'), e.message]); }
      progress(n * 90 / LEVELS | 0);
    }
    this.secondEntrances();
    const write = lv => { lv.entrances = rom.entrancesOf(lv.number); rom.write(lv); };
    for (const k of works) write(k.w.lv);
    for (const k of works) { this.exits(k.w); write(k.w.lv); this.levels++; }
    this.texts();
    for (const { w, blocks, copies } of works) {
      const n = w.lv.number, l3 = w.three;
      if (l3) {
        const o = [[this.store(l3.tiles), VRAM + 0x4000 + LAYER3_TILES * 32, l3.tiles.length / 2], [this.store(l3.map.slice(0x80)), VRAM + 0xE080, 0xFC0], [this.store(l3.colors), PAL_BUFFER + LAYER3_ROW * 32, 32]].flat().flatMap(le32), list = this.store([...o, 0, 0, 0, 0]), rec = this.store([...l3.record, ...le32(list)]);
        fixups.push(list, list + 12, list + 24, rec + 24); tables.push([this.layer3Table + n * 4, rec]); this.layers3++;
      }
      [w.coded, w.own, w.conds].forEach((rows, i) => { if (rows.length) tables.push([this.codeTable + (i * LEVELS + n) * 4, this.store([...rows.flat().flatMap(le16), 255, 255])]); });
      if (blocks.length) { blocks.push(255, 255, 255, 255); tables.push([this.blockTable + n * 4, this.store(blocks)]); }
      if (!copies.length) continue;
      const o = [], links = []; for (const [from, own, to, size] of copies) { if (own) links.push(o.length); o.push(...le32(from + (own ? 0 : BASE)), ...le32(to), ...le32(size / 2)); }
      o.push(0, 0, 0, 0); const at = this.store(o); fixups.push(...links.map(l => at + l)); tables.push([this.copyTable + n * 4, at]);
    }
    if (this.used) {
      const block = new Uint8Array(this.used + 4); block.set(this.bulk.subarray(0, this.used)); block.fill(1, this.used); const at = rom.append(block);
      for (const f of fixups) rom.put32(at + f, rom.u32(at + f) + at + BASE); for (const [slot, to] of tables) rom.put32(slot, at + to + BASE);
    }
    progress(100);
    const code = this.codeTable < 0 ? [] : [['ASM do hack que roda dentro do GBA: {0} blocos, {1} sprites, {2} blocos condicionais e {3} partes do SMW alteradas.', this.coded, this.owned, this.conditional, snesCode.patched(this.hack).size]];
    this.miss('Patches em partes do SMW que não têm lugar no SMA2: {0}.', snesCode.others(this.hack));
    return [['Trazidos: {0} fases, {1} nomes, {2} mensagens, {3} tiles, {4} cores, {5} tiles do Mario e {6} imagens de camada 3.', this.levels, this.names, this.messages, this.tiles, this.colors, this.frames, this.layers3], ...code, ...[...this.missing].sort((a, b) => a[0] < b[0] ? -1 : 1), ...this.failed];
  }
  mainOf(n) { return this.readMain.get(n) || this.rom.read(n).main; }
  secondEntrances() {
    const h = this.hack, rom = this.rom, lm = h.b(0x05DC80) === 0xBF && h.b(0x05DC85) === 0xBF;
    for (let s = 0; s < 0x200; s++) {
      const e = [0x05F800, 0x05FA00, 0x05FC00, 0x05FE00].map(t => h.b(t + s)); if (hash(e) === this.print(s)) continue;
      if (e.every(v => !v)) { rom.setEntrance(s, 0, [0, 0, 0, 0]); continue; }
      const page = lm ? e[3] >> 3 & 1 : s >> 8; if (page !== s >> 8) { this.miss('Entradas secundárias que levam à outra metade das fases (000-0FF e 100-1FF): {0}.'); continue; }
      const level = page << 8 | e[0], made = { slot: s, data: Uint8Array.from([e[1] >> 6 << 4 | e[1] & 15, e[1] >> 4 & 3, e[2], e[3] & 7]) };
      if (lm && e[3] & 0x40) {
        const x = (e[3] & 0x10) << 3 | e[2] >> 1 & 0x70, screen = e[2] & 31, lv = rom.read(level); let y = (e[1] & 15) << 4 | (h.b(h.l(0x05DC86) + s) & 63) << 8;
        if (this.changed.has(level)) { rom.setMode(lv, h.b(h.l(0x05E000 + level * 3) + 1) & 31); lv.main = this.mainOf(level); }
        if (this.tops.has(level)) y = Math.max(0, y - this.tops.get(level) * 16);
        rom.moveEntrance(lv, made, lv.main[4] & 0x20 ? { x: x | (e[3] & 0x20) << 3, y: y & 255 | screen << 8 } : { x: x | screen << 8, y });
      }
      rom.setEntrance(s, level, made.data);
    }
  }
  exits(w) {
    const rom = this.rom, lv = w.lv, half = lv.number & 0x100; let list = [];
    for (const e of w.exits) {
      const dest = e.dest & 0xFF | (e.dest > 0xFF ? e.dest & 0x1F00 : e.flags & 4 ? (e.flags & 1) << 8 : half);
      if ((dest & ~0xFF) !== half) { this.miss('Saídas que levam à outra metade das fases (000-0FF e 100-1FF): {0}.'); continue; }
      list.push({ exit: true, screen: e.screen, flags: e.flags & 2, dest: dest & 255 });
    }
    if (list.some(e => e.flags) && list.some(e => !e.flags))
      list = list.filter(e => {
        if (e.flags) return true;
        lv.entrances = rom.entrancesOf(lv.number); const to = half | e.dest, m = this.mainOf(to), place = Uint8Array.from([m[3] << 4 | m[0] & 15, m[2] & 15, (m[1] & 3) << 5 | m[4] & 31, m[1] >> 3 & 7]);
        const slot = range(255, half + 1).find(s => rom.entranceLevel(s) === to && same(rom.second(s), place)) ?? rom.freeEntrance(lv); if (slot < 0) { this.miss('Saídas sem entrada secundária livre: {0}.'); return false; }
        rom.setEntrance(slot, to, place); e.flags = 2; e.dest = slot & 255; return true;
      });
    lv.objects.push(...list);
  }
  texts() {
    const h = this.hack, rom = this.rom, attempt = (f, text) => { try { f(); return 1; } catch (e) { if (e.constructor !== Error) throw e; this.miss(text); return 0; } };
    if (h.b(0x048E81) === 0x22 && h.b(0x03BB56) === 0xBF)
      for (let i = 1; i < 0x5D; i++) {
        const b = h.bytes(h.l(0x03BB57) + i * 19, 19); if (hash(b) === this.print(P_NAME + i)) continue;
        const level = i <= 0x24 ? i : i - 0x24 + 0x100, s = snesText(b).trim(); if (s && rom.mapName(level)) this.names += attempt(() => rom.setMapName(level, s), 'Nomes que o mapa do GBA não aceita: {0}.');
      }
    if (h.b(0x03BBD8) !== 0xBD || h.b(0x03BC0A) !== 0xBF) return;
    for (let i = 0; i < 0x23; i++) {
      const where = rom.data[0xD6374 + i], level = where & 127; if (level >= 0x60) continue;
      let b = h.bytes(h.l(0x03BC0B) + h.w(0x03BE80 + (level * 2 + (where >> 7)) * 2), 144); if (b.includes(0xFE)) b = b.slice(0, b.indexOf(0xFE)); if (b.every(c => c === 0x1F) || hash(b) === this.print(P_MESSAGE + level * 2 + (where >> 7))) continue;
      const s = snesText(b), text = range(8).map(l => s.slice(l * 18, l * 18 + 18)).join('\n');
      this.messages += attempt(() => { for (const alt of [false, true]) if (rom.message(i, alt) !== null) rom.setMessage(i, alt, text); }, 'Mensagens que o GBA não aceita: {0}.');
    }
  }
}
// devolve a ROM nova e o relatório, como [frase, ...valores]
return (bytes, file, progress) => { const rom = new RomFile(bytes), report = new Transplant(rom, file).run(progress); return { data: rom.data, report }; };
})();
