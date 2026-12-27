// Núcleo da versão web: o mesmo do programa de PC (src/Gba.cs, Level.cs, LevelView.cs, SpriteView.cs).
// Roda na página (ler e gravar a ROM) e num Worker (desenhar com o código da própria ROM).
'use strict';
const G = 0x03002340, STATE = G + 0x1C58, BASE = 0x08000000, HEADER = 7, LEVELS = 512;

// ---------- emulador mínimo de GBA, sem som e sem vídeo ----------
function Gba(romBytes) {
  const rom = romBytes, rom16 = new Uint16Array(rom.buffer, rom.byteOffset, rom.length >> 1), rom32 = new Int32Array(rom.buffer, rom.byteOffset, rom.length >> 2);
  const ew = new Uint8Array(0x40000), ew16 = new Uint16Array(ew.buffer), ew32 = new Int32Array(ew.buffer);
  const iw = new Uint8Array(0x8000), iw16 = new Uint16Array(iw.buffer), iw32 = new Int32Array(iw.buffer);
  const io = new Uint8Array(0x400), pal = new Uint8Array(0x400), vram = new Uint8Array(0x18000), oam = new Uint8Array(0x400);
  const R = new Int32Array(16), bSp = new Int32Array(32), bLr = new Int32Array(32), bSpsr = new Int32Array(32), dma = new Int32Array(8), io32 = new Int32Array(io.buffer);
  const hookMap = new Uint8Array(0x200000), LINE = 420, IRQ_RETURN = 0x138;
  let N = false, Z = false, C = false, V = false, T = false, irqOff = false, mode = 0x1F, spsr = 0, halted = false, branched = false, budget = LINE, vcount = 0, sc = false;
  const self = { rom, ew, iw, io, pal, vram, R, hookMap, frame: 0, hook: null, onWrite: null, R8, R16, R32, W8, W16, W32, save, load, runFrames, runUntil };
  const fail = m => { throw new Error(m); };

  io[0x130] = 0xFF; io[0x131] = 3; io[0x89] = 2;
  R[13] = 0x03007F00; bSp[0x12] = 0x03007FA0; bSp[0x13] = 0x03007FE0; R[15] = BASE;

  function save() { return { m: [ew, iw, io, pal, vram, oam, R, bSp, bLr, bSpsr, dma].map(a => a.slice()), f: [N, Z, C, V, T, irqOff, mode, spsr, halted, budget, vcount] }; }
  function load(s) { [ew, iw, io, pal, vram, oam, R, bSp, bLr, bSpsr, dma].forEach((a, i) => a.set(s.m[i])); [N, Z, C, V, T, irqOff, mode, spsr, halted, budget, vcount] = s.f; }

  // memória
  const vo = a => { a &= 0x1FFFF; return a >= 0x18000 ? a - 0x8000 : a; };
  function R8(a) {
    switch (a >>> 24) {
      case 2: return ew[a & 0x3FFFF];
      case 3: return iw[a & 0x7FFF];
      case 4: return ioRead(a & 0xFFFFFF);
      case 5: return pal[a & 0x3FF];
      case 6: return vram[vo(a)];
      case 7: return oam[a & 0x3FF];
      case 13: return (a & 1) ^ 1;                 // EEPROM: sempre pronta e vazia
      case 8: case 9: case 10: case 11: case 12: a &= 0x1FFFFFF; return a < rom.length ? rom[a] : 0;
      case 14: return 0xFF;
    }
    return 0;
  }
  function R16(a) {
    a &= ~1;
    switch (a >>> 24) {
      case 2: return ew16[(a & 0x3FFFF) >> 1];
      case 3: return iw16[(a & 0x7FFF) >> 1];
      case 8: case 9: return rom16[(a & 0x1FFFFFF) >> 1] | 0;
    }
    return R8(a) | R8(a + 1) << 8;
  }
  function R32(a) {
    a &= ~3;
    switch (a >>> 24) {
      case 2: return ew32[(a & 0x3FFFF) >> 2];
      case 3: return iw32[(a & 0x7FFF) >> 2];
      case 8: case 9: return rom32[(a & 0x1FFFFFF) >> 2] | 0;
    }
    return R16(a) | R16(a + 2) << 16;
  }
  function W8(a, v) {
    switch (a >>> 24) {
      case 2: ew[a & 0x3FFFF] = v; if (self.onWrite) self.onWrite(a & 0x3FFFF); break;
      case 3: iw[a & 0x7FFF] = v; break;
      case 4: ioWrite(a & 0xFFFFFF, v & 255); break;
      case 5: pal[a & 0x3FE] = v; pal[(a & 0x3FE) + 1] = v; break;
      case 6: { const o = vo(a & ~1); vram[o] = v; vram[o + 1] = v; break; }
    }
  }
  function W16(a, v) {
    a &= ~1; let o;
    switch (a >>> 24) {
      case 2: ew16[(a & 0x3FFFF) >> 1] = v; break;
      case 3: iw16[(a & 0x7FFF) >> 1] = v; break;
      case 4: ioWrite(a & 0xFFFFFF, v & 255); ioWrite((a & 0xFFFFFF) + 1, v >> 8 & 255); break;
      case 5: o = a & 0x3FF; pal[o] = v; pal[o + 1] = v >> 8; break;
      case 6: o = vo(a); vram[o] = v; vram[o + 1] = v >> 8; break;
      case 7: o = a & 0x3FF; oam[o] = v; oam[o + 1] = v >> 8; break;
    }
  }
  function W32(a, v) {
    a &= ~3;
    if (a >>> 24 === 3) iw32[(a & 0x7FFF) >> 2] = v;
    else if (a >>> 24 === 2) ew32[(a & 0x3FFFF) >> 2] = v;
    else { W16(a, v); W16(a + 2, v >>> 16); }
  }
  function ioRead(a) {
    if (a === 4) return io[4] & 0xF8 | (vcount >= 160 && vcount < 227 ? 1 : 0) | (budget < 90 ? 2 : 0) | (vcount === io[5] ? 4 : 0);
    if (a === 6) return vcount;
    return a < 0x400 ? io[a] : 0;
  }
  function ioWrite(a, v) {
    if (a >= 0x400 || a === 0x130 || a === 0x131 || a === 6 || a === 7) return;
    if (a === 0x202 || a === 0x203) { io[a] &= ~v; return; }
    if (a === 0x301) { halted = true; return; }
    const old = io[a]; io[a] = v;
    if (a >= 0xB0 && a <= 0xDF && (a - 0xB0) % 12 === 11 && v & 0x80 && !(old & 0x80)) {
      const ch = (a - 0xB0) / 12 | 0, b = 0xB0 + ch * 12;
      dma[ch * 2] = io32[b >> 2]; dma[ch * 2 + 1] = io32[(b >> 2) + 1];
      if (!(v & 0x30)) runDma(ch);
    }
  }
  function runDma(ch) {
    const b = 0xB0 + ch * 12; let s = dma[ch * 2], d = dma[ch * 2 + 1]; const d0 = d;
    let n = io[b + 8] | io[b + 9] << 8; const c = io[b + 10] | io[b + 11] << 8;
    if (!n) n = ch === 3 ? 0x10000 : 0x4000;
    const size = c & 0x400 ? 4 : 2, da = c >> 5 & 3, sa = c >> 7 & 3, ds = da === 1 ? -size : da === 2 ? 0 : size, ss = sa === 1 ? -size : sa === 2 ? 0 : size;
    for (let i = 0; i < n; i++) { if (size === 4) W32(d, R32(s)); else W16(d, R16(s)); s = s + ss | 0; d = d + ds | 0; }
    dma[ch * 2] = s; dma[ch * 2 + 1] = da === 3 ? d0 : d;
    if (!(c & 0x200) || !(c & 0x3000)) io[b + 11] &= 0x7F;
    if (c & 0x4000) raise(8 + ch);
  }

  // tempo e interrupções
  function raise(bit) { io[0x202 + (bit >> 3)] |= 1 << (bit & 7); }
  function nextLine() {
    budget += LINE;
    if (++vcount === 228) vcount = 0;
    if (vcount === 160) {
      self.frame++;
      if (io[4] & 8) raise(0);
      for (let ch = 0; ch < 4; ch++) if ((io[0xB0 + ch * 12 + 11] & 0xB0) === 0x90) runDma(ch);
    }
    if (io[4] & 0x20 && vcount === io[5]) raise(2);
  }
  function checkIrq() {
    if (!((io[0x200] & io[0x202]) | (io[0x201] & io[0x203] & 0x3F))) return;
    halted = false;
    if (irqOff || !(io[0x208] & 1)) return;
    const cp = getCpsr(), ret = R[15] + 4;
    switchMode(0x12); spsr = cp; R[14] = ret; T = false; irqOff = true;
    const sp = R[13] - 24; R[13] = sp;
    for (let i = 0; i < 4; i++) W32(sp + i * 4, R[i]);
    W32(sp + 16, R[12]); W32(sp + 20, R[14]);
    R[0] = 0x04000000; R[14] = IRQ_RETURN; R[15] = R32(0x03007FFC) & ~3;
  }
  function getCpsr() { return (N ? 1 << 31 : 0) | (Z ? 1 << 30 : 0) | (C ? 1 << 29 : 0) | (V ? 1 << 28 : 0) | (irqOff ? 0x80 : 0) | (T ? 0x20 : 0) | mode; }
  function setCpsr(v) { switchMode(v & 0x1F | 0x10); N = v < 0; Z = !!(v >> 30 & 1); C = !!(v >> 29 & 1); V = !!(v >> 28 & 1); irqOff = !!(v & 0x80); T = !!(v & 0x20); }
  function switchMode(m) {
    const a = mode === 0x1F ? 0x10 : mode, b = m === 0x1F ? 0x10 : m;
    if (a !== b) { bSp[a] = R[13]; bLr[a] = R[14]; bSpsr[a] = spsr; R[13] = bSp[b]; R[14] = bLr[b]; spsr = bSpsr[b]; }
    mode = m;
  }

  // execução
  function runFrames(n) { const end = self.frame + n; while (self.frame < end) slice(); }
  function runUntil(done, max) { const end = self.frame + max; while (!done()) { if (self.frame >= end) return false; slice(); } return true; }
  function slice() {
    checkIrq();
    if (halted) budget = 0;
    while (budget > 0 && !halted) { step(); budget--; }
    if (budget <= 0) nextLine();
  }
  function step() {
    const pc = R[15];
    if (pc >= 0 && pc < 0x4000) {
      if (pc !== IRQ_RETURN) fail('O código da ROM saltou para um endereço inválido: ' + pc.toString(16));
      const sp = R[13];
      for (let i = 0; i < 4; i++) R[i] = R32(sp + i * 4);
      R[12] = R32(sp + 16); R[14] = R32(sp + 20); R[13] = sp + 24;
      const ret = R[14] - 4; setCpsr(spsr); R[15] = ret; checkIrq(); return;
    }
    if (pc >>> 25 === 4 && hookMap[pc >> 1 & 0x1FFFFF] && self.hook) { self.hook(pc); if (R[15] !== pc) return; }
    if (T) thumb(pc); else arm(pc);
  }
  function add(a, b, cin) {
    const s = (a >>> 0) + (b >>> 0) + cin, r = s | 0;
    N = r < 0; Z = r === 0; C = s > 0xFFFFFFFF; V = (~(a ^ b) & (a ^ r)) < 0;
    return r;
  }
  function sub(a, b) { return add(a, ~b, 1); }
  function nz(r) { r |= 0; N = r < 0; Z = r === 0; return r; }
  // o vai-um do deslocamento sai em sc
  function shift(type, v, n, imm) {
    sc = C;
    if (imm && n === 0) {
      if (type === 0) return v;
      if (type === 3) { sc = !!(v & 1); return v >>> 1 | (C ? 1 << 31 : 0); }
      n = 32;
    }
    if (n === 0) return v;
    switch (type) {
      case 0: if (n < 32) { sc = !!(v >>> (32 - n) & 1); return v << n; } sc = n === 32 && !!(v & 1); return 0;
      case 1: if (n < 32) { sc = !!(v >>> (n - 1) & 1); return v >>> n | 0; } sc = n === 32 && v < 0; return 0;
      case 2: if (n < 32) { sc = !!(v >>> (n - 1) & 1); return v >> n; } sc = v < 0; return v >> 31;
    }
    n &= 31; if (n === 0) { sc = v < 0; return v; } sc = !!(v >>> (n - 1) & 1); return v >>> n | v << (32 - n);
  }
  function loadRot(a) { const v = R32(a), s = (a & 3) * 8; return s ? v >>> s | v << (32 - s) : v; }
  function cond(c) {
    switch (c) {
      case 0: return Z; case 1: return !Z; case 2: return C; case 3: return !C;
      case 4: return N; case 5: return !N; case 6: return V; case 7: return !V;
      case 8: return C && !Z; case 9: return !C || Z; case 10: return N === V; case 11: return N !== V;
      case 12: return !Z && N === V; case 13: return Z || N !== V;
    }
    return true;
  }
  const bad = (op, pc) => fail('Instrução inválida ' + (op >>> 0).toString(16) + ' em ' + pc.toString(16));

  function thumb(pc) {
    const op = R16(pc), rd = op & 7, rs = op >> 3 & 7, rn = op >> 6 & 7, r8 = op >> 8 & 7, i5 = op >> 6 & 31, i8 = op & 255;
    let next = pc + 2, a;
    switch (op >> 11) {
      case 0: case 1: case 2: R[rd] = nz(shift(op >> 11, R[rs], i5, true)); C = sc; break;
      case 3: { const b = op & 0x400 ? rn : R[rn]; R[rd] = op & 0x200 ? sub(R[rs], b) : add(R[rs], b, 0); break; }
      case 4: R[r8] = nz(i8); break;
      case 5: sub(R[r8], i8); break;
      case 6: R[r8] = add(R[r8], i8, 0); break;
      case 7: R[r8] = sub(R[r8], i8); break;
      case 8: {
        if (!(op & 0x400)) { thumbAlu(op >> 6 & 15, rd, R[rs]); break; }
        const h = rd | op >> 4 & 8, m = op >> 3 & 15, v = m === 15 ? pc + 4 : R[m];
        switch (op >> 8 & 3) {
          case 0: { const x = (h === 15 ? pc + 4 : R[h]) + v | 0; if (h === 15) next = x & ~1; else R[h] = x; break; }
          case 1: sub(h === 15 ? pc + 4 : R[h], v); break;
          case 2: if (h === 15) next = v & ~1; else R[h] = v; break;
          default: T = !!(v & 1); next = T ? v & ~1 : v & ~3;
        }
        break;
      }
      case 9: R[r8] = R32((pc + 4 & ~3) + i8 * 4); break;
      case 10: case 11:
        a = R[rs] + R[rn] | 0;
        switch (op >> 9 & 7) {
          case 0: W32(a, R[rd]); break;
          case 1: W16(a, R[rd]); break;
          case 2: W8(a, R[rd]); break;
          case 3: R[rd] = R8(a) << 24 >> 24; break;
          case 4: R[rd] = loadRot(a); break;
          case 5: R[rd] = R16(a); break;
          case 6: R[rd] = R8(a); break;
          default: R[rd] = R16(a) << 16 >> 16;
        }
        break;
      case 12: W32(R[rs] + i5 * 4 | 0, R[rd]); break;
      case 13: R[rd] = loadRot(R[rs] + i5 * 4 | 0); break;
      case 14: W8(R[rs] + i5 | 0, R[rd]); break;
      case 15: R[rd] = R8(R[rs] + i5 | 0); break;
      case 16: W16(R[rs] + i5 * 2 | 0, R[rd]); break;
      case 17: R[rd] = R16(R[rs] + i5 * 2 | 0); break;
      case 18: W32(R[13] + i8 * 4 | 0, R[r8]); break;
      case 19: R[r8] = loadRot(R[13] + i8 * 4 | 0); break;
      case 20: R[r8] = (pc + 4 & ~3) + i8 * 4; break;
      case 21: R[r8] = R[13] + i8 * 4; break;
      case 22: case 23:
        if (!(op & 0xF00)) { const k = (op & 0x7F) * 4; R[13] += op & 0x80 ? -k : k; }
        else if ((op & 0x600) === 0x400) {
          if (!(op & 0x800)) {
            let n = op & 0x100 ? 4 : 0; for (let i = 0; i < 8; i++) if (op >> i & 1) n += 4;
            a = R[13] -= n;
            for (let i = 0; i < 8; i++) if (op >> i & 1) { W32(a, R[i]); a += 4; }
            if (op & 0x100) W32(a, R[14]);
          } else {
            a = R[13];
            for (let i = 0; i < 8; i++) if (op >> i & 1) { R[i] = R32(a); a += 4; }
            if (op & 0x100) { next = R32(a) & ~1; a += 4; }
            R[13] = a;
          }
        } else bad(op, pc);
        break;
      case 24: a = R[r8]; for (let i = 0; i < 8; i++) if (op >> i & 1) { W32(a, R[i]); a += 4; } R[r8] = a; break;
      case 25: a = R[r8]; for (let i = 0; i < 8; i++) if (op >> i & 1) { R[i] = R32(a); a += 4; } if (!(op >> r8 & 1)) R[r8] = a; break;
      case 26: case 27: {
        const c = op >> 8 & 15;
        if (c === 15) { R[15] = next; swi(i8); return; }
        if (c === 14) bad(op, pc);
        if (cond(c)) next = pc + 4 + (i8 << 24 >> 24) * 2;
        break;
      }
      case 28: next = pc + 4 + (op << 21 >> 20); break;
      case 30: R[14] = pc + 4 + (op << 21 >> 9); break;
      case 31: { const t = R[14] + (op & 0x7FF) * 2; R[14] = pc + 2 | 1; next = t & ~1; break; }
      default: bad(op, pc);
    }
    R[15] = next;
  }
  function thumbAlu(op, d, s) {
    const a = R[d];
    switch (op) {
      case 0: R[d] = nz(a & s); break;
      case 1: R[d] = nz(a ^ s); break;
      case 2: R[d] = nz(shift(0, a, s & 255, false)); C = sc; break;
      case 3: R[d] = nz(shift(1, a, s & 255, false)); C = sc; break;
      case 4: R[d] = nz(shift(2, a, s & 255, false)); C = sc; break;
      case 5: R[d] = add(a, s, C ? 1 : 0); break;
      case 6: R[d] = add(a, ~s, C ? 1 : 0); break;
      case 7: R[d] = nz(shift(3, a, s & 255, false)); C = sc; break;
      case 8: nz(a & s); break;
      case 9: R[d] = sub(0, s); break;
      case 10: sub(a, s); break;
      case 11: add(a, s, 0); break;
      case 12: R[d] = nz(a | s); break;
      case 13: R[d] = nz(Math.imul(a, s)); break;
      case 14: R[d] = nz(a & ~s); break;
      default: R[d] = nz(~s);
    }
  }

  function setPc(v) { R[15] = v; branched = true; }
  function arm(pc) {
    const op = R32(pc);
    if (op >>> 28 !== 14 && !cond(op >>> 28)) { R[15] = pc + 4; return; }
    branched = false; R[15] = pc + 8;
    const rn = op >> 16 & 15, rd = op >> 12 & 15, rm = op & 15, rs = op >> 8 & 15;
    if ((op & 0x0FFFFFF0) === 0x012FFF10) { const v = R[rm]; T = !!(v & 1); setPc(T ? v & ~1 : v & ~3); }
    else if ((op & 0x0E000000) === 0x0A000000) { if (op & 0x01000000) R[14] = pc + 4; setPc(pc + 8 + (op << 8 >> 6)); }
    else if ((op & 0x0F000000) === 0x0F000000) { R[15] = pc + 4; swi(op >> 16 & 255); return; }
    else if ((op & 0x0FC000F0) === 0x90) { let r = Math.imul(R[rm], R[rs]); if (op & 0x200000) r = r + R[rd] | 0; R[rn] = r; if (op & 0x100000) nz(r); }
    else if ((op & 0x0F8000F0) === 0x00800090) {
      let r = op & 0x400000 ? BigInt(R[rm]) * BigInt(R[rs]) : BigInt(R[rm] >>> 0) * BigInt(R[rs] >>> 0);
      if (op & 0x200000) r += BigInt(R[rn] >>> 0) << 32n | BigInt(R[rd] >>> 0);
      r = BigInt.asUintN(64, r); R[rd] = Number(r & 0xFFFFFFFFn); R[rn] = Number(r >> 32n);
      if (op & 0x100000) { N = r >> 63n !== 0n; Z = r === 0n; }
    }
    else if ((op & 0x0FB00FF0) === 0x01000090) {
      const a = R[rn]; let v;
      if (op & 0x400000) { v = R8(a); W8(a, R[rm]); } else { v = loadRot(a); W32(a, R[rm]); }
      R[rd] = v;
    }
    else if ((op & 0x0E000090) === 0x90) armHalf(op, rn, rd, rm);
    else if ((op & 0x0C000000) === 0) armData(op, rn, rd, rm, rs);
    else if ((op & 0x0C000000) === 0x04000000) armLdr(op, rn, rd, rm);
    else if ((op & 0x0E000000) === 0x08000000) armLdm(op, rn);
    else bad(op, pc);
    if (!branched) R[15] = pc + 4;
  }
  function armHalf(op, rn, rd, rm) {
    const off = op & 0x400000 ? op >> 4 & 0xF0 | op & 15 : R[rm], pre = !!(op & 0x1000000), b = R[rn], t = (op & 0x800000 ? b + off : b - off) | 0, a = pre ? t : b, wb = !pre || !!(op & 0x200000);
    let val = R[rd];
    if (!(op & 0x100000)) { W16(a, val); if (wb) R[rn] = t; return; }
    if (wb) R[rn] = t;
    switch (op >> 5 & 3) { case 1: val = R16(a); break; case 2: val = R8(a) << 24 >> 24; break; default: val = R16(a) << 16 >> 16; }
    if (rd === 15) setPc(val & ~3); else R[rd] = val;
  }
  const ror = (v, n) => n ? v >>> n | v << (32 - n) : v;
  function armData(op, rn, rd, rm, rs) {
    const o = op >> 21 & 15, s = !!(op & 0x100000); let c = C, b, a = R[rn];
    if (!s && o >= 8 && o <= 11) {
      const useSpsr = !!(op & 0x400000);
      if (!(op & 0x200000)) { R[rd] = useSpsr ? spsr : getCpsr(); return; }
      const v = op & 0x2000000 ? ror(op & 255, op >> 7 & 30) : R[rm]; let mask = 0;
      if (op & 0x10000) mask |= 0xFF; if (op & 0x80000) mask |= 0xFF000000;
      if (useSpsr) spsr = spsr & ~mask | v & mask; else { const t = T; setCpsr(getCpsr() & ~mask | v & mask); T = t; }
      return;
    }
    if (op & 0x2000000) { const r = op >> 7 & 30; b = ror(op & 255, r); if (r) c = b < 0; }
    else if (op & 0x10) { const v = R[rm] + (rm === 15 ? 4 : 0) | 0; if (rn === 15) a += 4; b = shift(op >> 5 & 3, v, R[rs] & 255, false); c = sc; }
    else { b = shift(op >> 5 & 3, R[rm], op >> 7 & 31, true); c = sc; }
    const n0 = N, z0 = Z, c0 = C, v0 = V, cin = c0 ? 1 : 0; let res = 0, write = true, logic = false;
    switch (o) {
      case 0: res = a & b; logic = true; break;
      case 1: res = a ^ b; logic = true; break;
      case 2: res = sub(a, b); break;
      case 3: res = sub(b, a); break;
      case 4: res = add(a, b, 0); break;
      case 5: res = add(a, b, cin); break;
      case 6: res = add(a, ~b, cin); break;
      case 7: res = add(b, ~a, cin); break;
      case 8: res = a & b; logic = true; write = false; break;
      case 9: res = a ^ b; logic = true; write = false; break;
      case 10: sub(a, b); write = false; break;
      case 11: add(a, b, 0); write = false; break;
      case 12: res = a | b; logic = true; break;
      case 13: res = b; logic = true; break;
      case 14: res = a & ~b; logic = true; break;
      default: res = ~b; logic = true;
    }
    if (!s) { N = n0; Z = z0; C = c0; V = v0; } else if (logic) { nz(res); C = c; }
    if (!write) return;
    if (rd === 15) { if (s) setCpsr(spsr); setPc(res & (T ? ~1 : ~3)); } else R[rd] = res;
  }
  function armLdr(op, rn, rd, rm) {
    const off = op & 0x2000000 ? shift(op >> 5 & 3, R[rm], op >> 7 & 31, true) : op & 0xFFF, pre = !!(op & 0x1000000), b = R[rn], t = (op & 0x800000 ? b + off : b - off) | 0, a = pre ? t : b, wb = !pre || !!(op & 0x200000), by = !!(op & 0x400000);
    if (!(op & 0x100000)) { const v = R[rd] + (rd === 15 ? 4 : 0) | 0; if (by) W8(a, v); else W32(a, v); if (wb) R[rn] = t; return; }
    if (wb) R[rn] = t;
    const x = by ? R8(a) : loadRot(a);
    if (rd === 15) setPc(x & ~3); else R[rd] = x;
  }
  function armLdm(op, rn) {
    const pre = !!(op & 0x1000000), up = !!(op & 0x800000), wb = !!(op & 0x200000), ld = !!(op & 0x100000), user = !!(op & 0x400000);
    let n = 0; for (let i = 0; i < 16; i++) if (op >> i & 1) n += 4;
    const b = R[rn], end = up ? b + n : b - n; let a = up ? b : b - n;
    if (pre === up) a += 4;
    const m0 = mode, swap = user && !(ld && op & 0x8000);
    if (swap) switchMode(0x1F);
    if (ld && wb && !swap) R[rn] = end;
    for (let i = 0; i < 16; i++) {
      if (!(op >> i & 1)) continue;
      if (!ld) W32(a, R[i] + (i === 15 ? 4 : 0));
      else if (i === 15) { const v = R32(a); if (user) setCpsr(spsr); setPc(v & (T ? ~1 : ~3)); }
      else R[i] = R32(a);
      a += 4;
    }
    if (swap) switchMode(m0);
    if (wb && (!ld || swap)) R[rn] = end;
  }

  // BIOS
  function swi(n) {
    switch (n) {
      case 0: R[15] = BASE; T = false; switchMode(0x1F); irqOff = false; iw.fill(0, 0x7E00); break;
      case 1: if (R[0] & 1) ew.fill(0); if (R[0] & 2) iw.fill(0, 0, 0x7E00); if (R[0] & 4) pal.fill(0); if (R[0] & 8) vram.fill(0); if (R[0] & 16) oam.fill(0); break;
      case 2: case 3: halted = true; break;
      case 4: case 5: io[0x208] = 1; halted = true; break;
      case 6: case 7: {
        const a = R[n === 6 ? 0 : 1], b = R[n === 6 ? 1 : 0]; if (!b) fail('Divisão por zero na ROM');
        const q = Math.trunc(a / b); R[0] = q; R[1] = a % b; R[3] = Math.abs(q); break;
      }
      case 8: R[0] = Math.floor(Math.sqrt(R[0] >>> 0)); break;
      case 11: case 12: {
        let s = R[0], d = R[1], c = R[2] & 0x1FFFFF; const fill = R[2] & 0x1000000, w = n === 12 || R[2] & 0x4000000; if (n === 12) c = c + 7 & ~7;
        for (let i = 0; i < c; i++) if (w) { W32(d, R32(s)); d += 4; if (!fill) s += 4; } else { W16(d, R16(s)); d += 2; if (!fill) s += 2; }
        break;
      }
      case 15: {
        let s = R[0], d = R[1]; const st = R[3], s16 = a => R16(a) << 16 >> 16;
        for (let i = 0; i < R[2]; i++, s += 8) {
          const sx = s16(s) / 256, sy = s16(s + 2) / 256, th = (R16(s + 4) >> 8) / 128 * Math.PI, co = Math.cos(th), si = Math.sin(th);
          for (const v of [sx * co, -sx * si, sy * si, sy * co]) { W16(d, Math.trunc(v * 256)); d += st; }
        }
        break;
      }
      case 17: case 18: write(R[1], lz77(R[0])); break;
      case 19: write(R[1], huffman(R[0])); break;
      case 20: case 21: write(R[1], runLength(R[0])); break;
      case 25: break;
      default: fail('Chamada de BIOS não suportada: ' + n);
    }
  }
  function write(d, b) { let i = 0; for (; i + 1 < b.length; i += 2) W16(d + i, b[i] | b[i + 1] << 8); if (b.length & 1) W8(d + b.length - 1, b[b.length - 1]); }
  function lz77(s) {
    const o = new Uint8Array(R32(s) >>> 8); s += 4; let p = 0;
    while (p < o.length) {
      let f = R8(s++);
      for (let i = 0; i < 8 && p < o.length; i++, f <<= 1) {
        if (!(f & 0x80)) { o[p++] = R8(s++); continue; }
        const a = R8(s++), b = R8(s++), dist = ((a & 15) << 8 | b) + 1; let len = (a >> 4) + 3;
        while (len-- > 0 && p < o.length) { o[p] = p >= dist ? o[p - dist] : 0; p++; }
      }
    }
    return o;
  }
  function runLength(s) {
    const o = new Uint8Array(R32(s) >>> 8); s += 4; let p = 0;
    while (p < o.length) {
      const f = R8(s++), rep = f & 0x80; let len = (f & 0x7F) + (rep ? 3 : 1); const v = rep ? R8(s++) : 0;
      while (len-- > 0 && p < o.length) o[p++] = rep ? v : R8(s++);
    }
    return o;
  }
  function huffman(s) {
    const h = R32(s), bits = h & 15, o = new Uint8Array((h >>> 8) + 3 & ~3), o32 = new Int32Array(o.buffer), tree = s + 5;
    let data = s + 4 + (R8(s + 4) + 1) * 2, node = tree, acc = 0, p = 0, got = 0;
    while (p < o32.length) {
      const w = R32(data); data += 4;
      for (let i = 31; i >= 0 && p < o32.length; i--) {
        const bit = w >>> i & 1, nd = R8(node), leaf = nd & (bit ? 0x40 : 0x80);
        node = (node & ~1) + (nd & 0x3F) * 2 + 2 + bit;
        if (!leaf) continue;
        acc |= R8(node) << got; got += bits; node = tree;
        if (got === 32) { o32[p++] = acc; acc = 0; got = 0; }
      }
    }
    return o;
  }
  return self;
}

// ---------- formato das fases ----------
// Bloco: {screen,x,y,num,size} ou saída {exit:true,screen,flags,dest}. Sprite: {screen,x,y,id,extra,param}.
const hasParam = id => id === 0xF9 || id === 0xFA || id === 0xFC;
// blocos diretos (25 = página 0, 26 = página 1): um retângulo do bloco 16x16 tile. Quem os desenha é o código que o transplante põe na ROM
const isDirect = num => num === 0x25 || num === 0x26, itemLength = (a, b, c) => { const num = (a & 0x60) >> 1 | b >> 4; return !num && !c || isDirect(num) ? 4 : 3; };
const modeHasObjects2 = m => m >= 1 && m <= 8 || m === 0xF || m === 0x1F;
// 1 = a metade baixa do tamanho é o tipo do bloco, 2 = a metade alta, 0 = nenhuma
const kindBits = n => [0x0F, 0x12, 0x13, 0x15, 0x1E].includes(n) ? 1 : n === 0x10 || n === 0x17 ? 2 : 0;
const clamp = (v, lo, hi) => Math.max(lo, Math.min(hi, v));
const same = (a, b) => a.length === b.length && a.every((v, i) => v === b[i]);

function resizeBlock(b, dx, dy) {
  if (!b.num) return false;
  const kind = kindBits(b.num), old = b.size;
  if (b.num === 0x21) b.size = clamp(b.size + dx, 0, 255);
  else b.size = (kind === 2 ? b.size >> 4 : clamp((b.size >> 4) + dy, 0, 15)) << 4 | (kind === 1 ? b.size & 15 : clamp((b.size & 15) + dx, 0, 15));
  return b.size !== old;
}
function parseObjects(d) {
  const list = []; let p = HEADER, screen = 0;
  while (d[p] !== 0xFF) {
    const a = d[p], b = d[p + 1], c = d[p + 2], num = (a & 0x60) >> 1 | b >> 4; p += 3;
    if (a & 0x80) screen++;
    if (!num && !c) list.push({ exit: true, screen: a & 31, flags: b & 15, dest: d[p++] });
    else if (!num && c === 1) screen = a & 31;
    else { const o = { screen, x: b & 15, y: a & 31, num, size: c }; if (isDirect(num)) o.tile = d[p++]; list.push(o); }
  }
  return list;
}
const objectBytes = lv => serialize(lv.header, lv.objects), object2Bytes = lv => serialize(lv.header2, lv.objects2);
function serialize(header, objects) {
  const o = [...header]; let screen = 0;
  for (const b of objects) {
    if (b.exit) { o.push(b.screen, b.flags, 0, b.dest); continue; }
    let flag = 0;
    if (b.screen === screen + 1) flag = 0x80; else if (b.screen !== screen) o.push(b.screen, 0, 1);
    screen = b.screen;
    let first = flag | (b.num & 0x30) << 1 | b.y;
    if (first === 0xFF) { o.push(b.screen, 0, 1); first = 0x7F; }        // 0xFF seria lido como fim da fase
    o.push(first, (b.num << 4 | b.x) & 255, b.size); if (isDirect(b.num)) o.push(b.tile);
  }
  o.push(0xFF); return Uint8Array.from(o);
}
function parseSprites(d) {
  const list = [];
  for (let p = 1; d[p] !== 0xFF; p += hasParam(d[p + 2]) ? 4 : 3)
    list.push({ y: d[p] >> 4 | (d[p] & 1) << 4, extra: d[p] >> 2 & 3, screen: d[p + 1] & 15 | (d[p] & 2) << 3, x: d[p + 1] >> 4, id: d[p + 2], param: hasParam(d[p + 2]) ? d[p + 3] : 0 });
  return list;
}
function spriteBytes(lv) {
  const o = [lv.spriteHeader];
  for (const s of [...lv.sprites].sort((a, b) => a.screen * 16 + a.x - b.screen * 16 - b.x)) {     // fora desta ordem o jogo trava
    o.push((s.y & 15) << 4 | s.extra << 2 | (s.screen & 16) >> 3 | s.y >> 4, s.x << 4 | s.screen & 15, s.id);
    if (hasParam(s.id)) o.push(s.param);
  }
  o.push(0xFF); return Uint8Array.from(o);
}
// posição em células de 16x16; em fase vertical os eixos mudam
function cellOf(it, vertical) {
  if (it.num === undefined) return vertical ? { x: it.y, y: it.screen * 16 + it.x } : { x: it.screen * 16 + it.x, y: it.y };
  return vertical ? { x: it.x + (it.y & 16), y: it.screen * 16 + (it.y & 15) } : { x: it.screen * 16 + it.x, y: it.y };
}
function placeAt(it, c, vertical) {
  if (it.num === undefined) { const along = vertical ? c.y : c.x; it.screen = along >> 4; it.x = along & 15; it.y = vertical ? c.x : c.y; }
  else if (vertical) { it.x = c.x & 15; it.screen = c.y >> 4; it.y = c.x & 16 | c.y & 15; }
  else { it.x = c.x & 15; it.screen = c.x >> 4; it.y = c.y; }
}

const T_BACK = 0xF3B38, T_MAIN = 0xF3D44, T_SECOND = 0xF4744, T_MIDLEVEL = 0xF5354, T_MIDWAY = 0xF5754, T_TEXT = 0xD7540, T_TEXT2 = 0xD75D0, MUSIC_REF = 0xF044, SONG_REF = 0x3D84, TAG = 0x564C3253;
const BACKGROUNDS = [0xE42D0, 0xE4489, 0xE4641, 0xE4714, 0xE4824, 0xE4929, 0xE4AD3, 0xE4E42, 0xE5044, 0xE5054, 0xE5190, 0xE52BE, 0xE52CE, 0xE564E, 0xE59D2, 0xE5CD0, 0xE5EC5, 0xE61AA].map(o => o + BASE);
const LETTERS = {};
[[0, 'ABCDEFGHIJKLMNOPQRSTUVWXYZ!.-,'], [0x1E, '? '], [0x20, 'ÉäöüßâàçéèêîôùáíñóúÃ¿'], [0x33, '¿¡ºªÄÖÜÁÍÑÓÚ'], [0x40, 'abcdefghijklmnopqrstuvwxyz#()'], [0x5E, '·'], [0x64, "1234567'"], [0x6F, '+']].forEach(([at, s]) => [...s].forEach((c, i) => LETTERS[at + i] = c));
const letterCode = c => { const k = Object.keys(LETTERS).find(k => LETTERS[k] === c); return k === undefined ? -1 : +k; };
// erro com partes variáveis: a tela traduz a frase e encaixa os valores
const fail = (text, ...args) => Object.assign(new Error(text), { args });

class RomFile {
  constructor(bytes) {
    if (bytes.length < 0x400000 || bytes.length > 0x2000000 || String.fromCharCode(...bytes.subarray(0xAC, 0xB0)) !== 'AA2E')
      throw new Error('Esta não é a ROM do Super Mario Advance 2 versão USA (código AA2E).');
    this.setData(new Uint8Array(bytes.length + 3 & ~3)); this.data.set(bytes);
    this.l1 = this.ptr(0x1C604); this.l2 = this.ptr(0x1C60C); this.spr = this.ptr(0x1C618); this.reserved = new Set();
    for (const t of [this.l1, this.l2, this.spr]) if (t < 0 || t + LEVELS * 4 > this.data.length) throw new Error('As tabelas de fases desta ROM não estão no lugar esperado.');
  }
  setData(d) { this.data = d; this.view = new DataView(d.buffer); }
  u32(o) { return this.view.getUint32(o, true); }
  u16(o) { return this.view.getUint16(o, true); }
  put32(o, v) { this.view.setUint32(o, v >>> 0, true); }
  ptr(o) { const p = this.u32(o) - BASE; return p >= 0 && p < this.data.length ? p : -1; }
  slice(start, objects) {
    const d = this.data; if (start < 0) throw new Error('Ponteiro de fase inválido.');
    let p = start + (objects ? HEADER : 1);
    for (;;) {
      if (p + 4 >= d.length || p - start > 0x4000) throw new Error('Dados da fase corrompidos (sem marca de fim).');
      if (d[p] === 0xFF) return d.slice(start, p + 1);
      p += objects ? itemLength(d[p], d[p + 1], d[p + 2]) : hasParam(d[p + 2]) ? 4 : 3;
    }
  }
  rawObjects(n) { return this.slice(this.ptr(this.l1 + n * 4), true); }
  rawSprites(n) { return this.slice(this.ptr(this.spr + n * 4), false); }
  read(n) {
    const o = this.rawObjects(n), s = this.rawSprites(n);
    return { number: n, header: o.slice(0, HEADER), objects: parseObjects(o), spriteHeader: s[0], sprites: parseSprites(s),
      background: this.data[T_BACK + n], layer2: this.u32(this.l2 + n * 4), main: Uint8Array.from([0, 1, 2, 3, 4], i => this.data[T_MAIN + i * LEVELS + n]),
      midway: Uint8Array.from([0, 1, 2, 3], i => this.data[T_MIDWAY + i * LEVELS + n]), midwayLevel: this.u16(T_MIDLEVEL + n * 2), entrances: this.entrancesOf(n), ...this.readLayer2(n, o) };
  }
  // blocos da camada 2, quando a fase usa blocos no lugar de um fundo; objects2 null = imagem de fundo
  readLayer2(n, o) {
    if (this.data[T_BACK + n] !== 0xFF || !modeHasObjects2(o[1] & 31)) return { objects2: null, header2: new Uint8Array(HEADER) };
    const d = this.slice(this.ptr(this.l2 + n * 4), true); return { objects2: parseObjects(d), header2: d.slice(0, HEADER) };
  }
  second(s) { return Uint8Array.from([1, 2, 3, 4], i => this.data[T_SECOND + i * LEVELS + s]); }
  hasEntrance(s) { return this.data[T_SECOND + s] !== 0 || this.second(s).some(b => b); }
  entranceLevel(s) { return s & 0x100 | this.data[T_SECOND + s]; }
  entrancesOf(n) {
    const l = []; for (let s = n & 0x100; s < (n & 0x100) + 0x100; s++) if (this.data[T_SECOND + s] === (n & 255)) { const data = this.second(s); if (data.some(b => b)) l.push({ slot: s, data }); } return l;
  }
  // um número de entrada que ninguém usa, na mesma metade da fase; -1 se não houver
  freeEntrance(lv) {
    const page = lv.number & 0x100, used = new Set(lv.entrances.map(e => e.slot));
    for (let n = page; n < page + 0x100; n++) for (const b of n === lv.number ? lv.objects : parseObjects(this.rawObjects(n))) if (b.exit && b.flags & 2) used.add(page | b.dest);
    for (let s = page + 0xFF; s > page; s--) if (!used.has(s) && !this.hasEntrance(s)) return s;
    return -1;
  }
  write(lv) {
    const keep = this.data.slice(), n = lv.number;
    try {
      this.put(this.l1 + n * 4, this.rawObjects(n), objectBytes(lv));
      this.put(this.spr + n * 4, this.rawSprites(n), spriteBytes(lv));
      const slot = this.l2 + n * 4, before = this.readLayer2(n, this.rawObjects(n));
      if (!lv.objects2) this.put32(slot, lv.layer2);
      else if (before.objects2) { if (!same(object2Bytes(before), object2Bytes(lv))) this.put(slot, this.slice(this.ptr(slot), true), object2Bytes(lv)); }
      else { const now = object2Bytes(lv), at = this.allocate(now.length, slot); this.put32(slot, at + BASE); this.data.set(now, at); }
      this.data[T_BACK + n] = lv.background;
      lv.main.forEach((v, i) => this.data[T_MAIN + i * LEVELS + n] = v); lv.midway.forEach((v, i) => this.data[T_MIDWAY + i * LEVELS + n] = v); this.view.setUint16(T_MIDLEVEL + n * 2, lv.midwayLevel, true);
      for (const e of this.entrancesOf(n)) if (!lv.entrances.some(q => q.slot === e.slot)) for (let i = 0; i < 5; i++) this.data[T_SECOND + i * LEVELS + e.slot] = 0;
      for (const e of lv.entrances) { this.data[T_SECOND + e.slot] = n; e.data.forEach((v, i) => this.data[T_SECOND + (i + 1) * LEVELS + e.slot] = v); }
      if (lv.header[2] >> 4 >= 10) this.extraMusic();
    } catch (e) { this.setData(keep); throw e; }
  }
  slots() {
    if (!this._slots) {
      const s = this._slots = []; const run = (t, n) => { for (let i = 0; i < n; i++) s.push(t + i * 4); };
      [this.l1, this.l2, this.spr].forEach(t => run(t, LEVELS)); [0xDDDC0, 0xDDDF4].forEach(t => run(t, 13)); [0xD7540, 0xD75D0].forEach(t => run(t, 36)); s.push(MUSIC_REF, SONG_REF);
    }
    return this._slots;
  }
  put(slot, old, now) {
    if (same(old, now)) return;
    let at = this.ptr(slot);
    const shared = this.slots().some(s => { const p = this.ptr(s); return s !== slot && p >= at && p < at + old.length; });
    if (shared || now.length > old.length) { at = this.allocate(now.length, slot); this.put32(slot, at + BASE); }
    this.data.set(now, at);
  }
  // Espaço novo: depois do último dado que não é do editor. Blocos antigos sem uso são reciclados.
  allocate(size, slot) {
    const align = v => v + 3 & ~3, targets = new Set([...this.slots().filter(s => s !== slot).map(s => this.ptr(s)), ...this.reserved]), blocks = [];
    let d = this.data;
    for (let p = 0x300000; p + 12 <= d.length; p += 4) {
      if (d[p] !== 0x53 || this.u32(p) !== TAG) continue;
      const len = this.u32(p + 4); if (len !== (~this.u32(p + 8) >>> 0) || len > 0x4000 || p + 12 + len > d.length) continue;
      blocks.push([p, align(p + 12 + len), targets.has(p + 12)]);       // sem pular o miolo: a sobra de um bloco velho pode ter blocos em uso por cima
    }
    let foreign = d.length - 1;
    while (foreign >= 0) {
      if (d[foreign] === 0 || d[foreign] === 0xFF) { foreign--; continue; }
      const over = blocks.find(b => foreign >= b[0] && foreign < b[1]); if (!over) break;
      foreign = over[0] - 1;
    }
    const need = align(12 + size); let at = align(foreign + 65);
    for (const b of blocks) if (b[2] && b[1] > at) { if (b[0] - at >= need) break; at = b[1]; }
    if (at + need > d.length) {
      if (d.length >= 0x2000000) throw new Error('Não há mais espaço na ROM.');
      const big = new Uint8Array(d.length * 2); big.set(d); this.setData(big); d = big;
    }
    d.fill(0, at, at + need); this.put32(at, TAG); this.put32(at + 4, size); this.put32(at + 8, ~size);
    return at + 12;
  }
  // Dados fixos no fim da ROM, sem a marca do editor: allocate nunca os recicla. O último byte não pode ser 0 nem FF.
  append(block) {
    const d = this.data; let end = d.length, size = d.length; while (end > 0 && (d[end - 1] === 0 || d[end - 1] === 0xFF)) end--;
    const at = end + 67 & ~3; if (at + block.length > 0x2000000) throw new Error('Não há mais espaço na ROM.');
    while (at + block.length > size) size *= 2; if (size !== d.length) { const big = new Uint8Array(size); big.set(d); this.setData(big); }
    this.data.set(block, at); return at;
  }
  setEntrance(slot, level, e) { this.data[T_SECOND + slot] = level; e.forEach((v, i) => this.data[T_SECOND + (i + 1) * LEVELS + slot] = v); }
  // O jogo tem 10 músicas de fase, mas o cabeçalho aceita 16: as 6 que sobram tocam músicas dos mapas.
  extraMusic() {
    const IDS = [0x13, 0x14, 0x15, 0x19, 0x1A, 0x1B], SONGS = [3, 0x1C, 0x1E, 0x1D, 0x1B, 0x19], music = this.ptr(MUSIC_REF), songs = this.ptr(SONG_REF);
    if (this.data[music + 10] === IDS[0]) return;
    const ids = new Uint8Array(16), list = new Uint8Array(64);
    ids.set(this.data.subarray(music, music + 10)); ids.set(IDS, 10); list.set(this.data.subarray(songs, songs + 0x26)); SONGS.forEach((v, i) => list[IDS[i] * 2] = v);
    for (const [ref, b] of [[MUSIC_REF, ids], [SONG_REF, list]]) { const at = this.allocate(b.length, ref); this.data.set(b, at); this.put32(ref, at + BASE); }
  }
  // Cópia da ROM que abre direto nesta fase, sem título nem mapa (igual a RomFile.TestRom do PC).
  testRom(level) {
    const r = new RomFile(this.data), main = level < 0x100 ? Math.min(level, 0x24) : Math.min(level - 0x100 + 0x24, 0x5C), modes = r.ptr(0x554), states = r.ptr(0x440);
    // números = instruções Thumb prontas; [reg, valor] = ldr reg, =valor; {here} = endereço da instrução de índice here
    const code = list => {
      const bytes = base => {
        const n = list.length + (list.length & 1), v = new DataView(new ArrayBuffer(n * 2 + list.filter(o => typeof o !== 'number').length * 4)); let k = 0;
        list.forEach((o, i) => {
          if (typeof o === 'number') return v.setUint16(i * 2, o, true);
          const at = n * 2 + k++ * 4; v.setUint16(i * 2, 0x4800 | o[0] << 8 | (at - (i * 2 + 4 & ~3)) / 4, true); v.setUint32(at, o[1].here === undefined ? o[1] : base + o[1].here * 2 + 1, true);
        });
        if (list.length & 1) v.setUint16(n * 2 - 2, 0x46C0, true);
        return new Uint8Array(v.buffer);
      };
      const at = r.allocate(bytes(0).length, -1); r.data.set(bytes(at + BASE), at); r.reserved.add(at); return at + BASE + 1;
    };
    // 1) depois de 20 quadros de preparação, entra no Super Mario World
    r.put32(modes, code([0xB500, [0, r.u32(modes)], [3, { here: 5 }], 0x469E, 0x4700, [1, 0x0203FFF0], 0x7808, 0x3001, 0x7008, 0x2814, 0xD105, [1, G + 0x56B8], 0x2001, 0x7008, [1, G + 0x886], 0x2000, 0x7008, 0xBC01, 0x4700]));
    // 2) no lugar da abertura e do mapa, carrega a fase com 5 vidas (sair ou morrer recomeça)
    const again = code([[3, G], 0x6A1A, 0x329C, 0x2004, 0x8010, 0x3248, 0x2001, 0x7010, [0, 0x1C58], 0x181A, 0x6812, [0, 0x114B], 0x1812, 0x2000, 0x7010, [1, G + 0x899], 0x200F, 0x7008, [1, G + 0x89D], 0x2010, 0x7008, [1, G + 0x886], 0x2021, 0x7008, 0x4770]);
    r.put32(states + 5 * 4, again); r.put32(states + 0x1C * 4, again);
    // 3) na primeira sala, troca o número da fase, a fase do mapa e a metade (000 ou 100)
    const hook = code([[3, G], 0x4698, [1, 0x87C], 0x4441, [0, 0x1C58], 0x4440, 0x6800, [2, 0x114B], 0x1880, 0x7800, 0x2800, 0xD107, [0, level], 0x8008, 0x6A1A, 0x32A0, [0, main], 0x8010, 0x323E, [0, level >> 8], 0x7010, 0x2400, [0, 0x0801CB0D], 0x4700]);
    r.data.set([0x01, 0x4B, 0x18, 0x47, 0xC0, 0x46], 0x1CB02); r.put32(0x1CB08, hook);
    return r.data;
  }
  // troca o modo e acerta o que depende dele (direção das entradas)
  setMode(lv, mode) { lv.header[1] = lv.header[1] & 0xE0 | mode; lv.main[4] = lv.main[4] & 0x9F | (this.data[0xD9604 + mode] & 3) << 5; }
  // id 0xFF = camada 2 de blocos (começa vazia se a fase não tinha), sem colisão, como um fundo
  setBackground(lv, id) {
    const vertical = this.data[0xD9604 + (lv.header[1] & 31)] & 1, two = modeHasObjects2(lv.header[1] & 31);
    if (id === 0xFF) { if (!two) this.setMode(lv, vertical ? 7 : 1); lv.objects2 ||= []; lv.header2 = lv.header.slice(); }
    else { if (two) this.setMode(lv, vertical ? 0xA : 0); lv.objects2 = null; lv.layer2 = BACKGROUNDS[id]; }
    lv.background = id;
  }

  // O jogo só aceita as posições destas tabelas, mais a tela.
  startY(i) { return this.data[0xF21A2 + i] << 8 | this.data[0xF2192 + i]; }
  startX(i) { return this.data[0xF21CA + i] << 8 | this.data[0xF21B2 + i]; }
  spot(v, y, x, s) { y = this.startY(y); x = this.startX(x) & 255; return v ? { x, y: y & 255 | s << 8 } : { x: x | s << 8, y }; }
  mainSpot(lv) { const m = lv.main; return this.spot(m[4] & 0x20, m[0] & 15, m[1] & 3, m[4] & 31); }
  entranceSpot(lv, e) { const d = e.data; return this.spot(lv.main[4] & 0x20, d[0] & 15, d[2] >> 5 & 3, d[2] & 31); }
  midwaySpot(lv) {
    const m = lv.midway, x = this.startX(m[1] % 24), y = this.startY(m[0] & 15);
    return lv.main[4] & 0x20 ? { x, y: y & 255 | (lv.main[4] & 31) << 8 } : { x: x | (m[2] >> 4) << 8, y };
  }
  findSpot(v, p) {
    const s = clamp((v ? p.y : p.x) >> 8, 0, 31);
    const near = (n, f, t) => { let best = 0; for (let i = 1; i < n; i++) if (Math.abs(f(i) - t) < Math.abs(f(best) - t)) best = i; return best; };
    const fy = i => v ? this.startY(i) & 255 : this.startY(i), y = near(16, fy, v ? p.y - (s << 8) : p.y);
    const x = near(4, i => v ? this.startX(i) : this.startX(i) & 255, v ? p.x : p.x - (s << 8));
    return { s, y, x, c: near(7, i => this.view.getInt16(0xF2176 + i * 2, true) + 0x38 & 255, clamp(fy(y) - 104, 0, 248)) };
  }
  moveMain(lv, p) {
    const m = lv.main, f = this.findSpot(!!(m[4] & 0x20), p);
    m[0] = m[0] & 0xF0 | f.y; m[1] = m[1] & 0xFC | f.x; m[3] = m[3] & 0xF0 | f.c; m[4] = m[4] & 0xE0 | f.s;
  }
  moveEntrance(lv, e, p) { const f = this.findSpot(!!(lv.main[4] & 0x20), p); e.data[0] = f.c << 4 | f.y; e.data[2] = f.x << 5 | f.s; }
  moveMidway(lv, p) {
    const v = !!(lv.main[4] & 0x20), m = lv.midway;
    // em fase vertical o jogo usa a tela da entrada principal; na horizontal só há 4 bits para a tela
    const f = this.findSpot(v, v ? { x: p.x, y: p.y & 255 | (lv.main[4] & 31) << 8 } : { x: Math.min(p.x, 0xFFF), y: p.y });
    m[0] = m[0] & 0xF0 | f.y; m[1] = f.x; m[3] = m[3] & 0xF0 | f.c; if (!v) m[2] = f.s << 4 | m[2] & 15;
  }

  // ---------- textos ----------
  message(i, alt) {
    let p = this.ptr((alt ? T_TEXT2 : T_TEXT) + i * 4), s = ''; if (p < 0) return null;
    for (let lines = 0; lines < 8; p++) { const c = this.data[p]; s += LETTERS[c & 127] ?? '{' + (c & 127).toString(16).toUpperCase().padStart(2, '0') + '}'; if (c >= 128) { lines++; s += '\n'; } }
    return s;
  }
  // até 8 linhas de 24 letras
  setMessage(i, alt, text) {
    const o = [], lines = text.replace(/\r/g, '').replace(/\n+$/, '').split('\n'); if (lines.length > 8) throw fail('A mensagem tem {0} linhas. O máximo é 8.', lines.length);
    for (let n = 0; n < 8; n++) {
      const l = (lines[n] || '').trimEnd() || ' ', start = o.length;
      for (const q of l.match(/\{[0-7][0-9A-Fa-f]\}|./gu)) {
        const code = q.length === 4 ? parseInt(q.slice(1, 3), 16) : letterCode(q); if (code < 0) throw fail('O jogo não tem a letra {0} (linha {1}).', q, n + 1); o.push(code);
      }
      if (o.length - start > 24) throw fail('A linha {0} tem {1} letras. O máximo é 24.', n + 1, o.length - start);
      o[o.length - 1] |= 128;
    }
    const slot = (alt ? T_TEXT2 : T_TEXT) + i * 4, p = this.ptr(slot); let end = p; for (let n = 0; n < 8; end++) if (this.data[end] >= 128) n++;
    this.put(slot, this.data.slice(p, end), Uint8Array.from(o));
  }
  // 19 letras por nome; a última tem o bit 15 ligado
  nameAt(n) { const i = n < 0x100 ? n : n - 0x100 + 0x24; return !(n & 255) || n < 0x100 && i > 0x24 || i > 0x5C ? -1 : 0xF7054 + this.data[0xF6312 + i * 2] * 38; }
  mapName(n) {
    const at = this.nameAt(n); let s = ''; if (at < 0) return '';
    for (let k = 0; k < 19; k++) { const t = this.u16(at + k * 2) & 0x3FF; s += t >= 0x100 && LETTERS[t - 0x100] || ' '; }
    return s.trim().replace(/ +/g, ' ');
  }
  setMapName(n, name) {
    name = name.trim().toUpperCase(); if (!this.mapName(n)) throw new Error('Esta fase não tem nome no mapa.');
    if (name.length < 1 || name.length > 19) throw new Error('O nome precisa ter de 1 a 19 letras.');
    for (const c of name) if (!"ABCDEFGHIJKLMNOPQRSTUVWXYZ!.-,? #'1234567".includes(c)) throw fail("O mapa não tem a letra {0}. Use A a Z, 1 a 7 e ! . - , ? # '", c);
    for (let k = 0; k < 19; k++) this.view.setUint16(this.nameAt(n) + k * 2, k >= name.length ? 0 : 0x1100 | letterCode(name[k]) | (k === name.length - 1 ? 0x8000 : 0), true);
  }
  // Nomes do mapa do jogo; as salas internas recebem o nome da fase de onde se chega nelas.
  levelNames() {
    const names = Array(LEVELS).fill(null), queue = [], d = this.data;
    for (let i = 1; i < 0x5D; i++) {
      const n = i <= 0x24 ? i : i - 0x24 + 0x100, s = this.mapName(n); if (s) { names[n] = s; queue.push(n); }
    }
    while (queue.length) {
      const from = queue.shift(), room = names[from].endsWith(' (sala)') ? names[from] : names[from] + ' (sala)'; let exits;
      try { exits = parseObjects(this.rawObjects(from)).filter(o => o.exit); } catch (e) { continue; }
      for (const e of exits) {
        let to = from & 0x100 | e.dest; if (exits[exits.length - 1].flags & 2) to = to & 0x100 | d[T_SECOND + to];
        if (names[to] === null) { names[to] = room; queue.push(to); }
      }
    }
    return names;
  }
}

// ---------- desenho, rodando o código da ROM ----------
const color = v => (255 << 24 | ((v >> 10 & 31) * 255 / 31 | 0) << 16 | ((v >> 5 & 31) * 255 / 31 | 0) << 8 | ((v & 31) * 255 / 31 | 0)) >>> 0;     // ABGR, a ordem do ImageData
const blankLevel = (lv, h0, h1) => { const header = lv.header.slice(); header[0] = header[0] & 0xE0 | h0; header[1] = h1; return { number: 0x105, header, objects: [], sprites: [], spriteHeader: 0 }; };

// ---------- arquivo de fase, patch IPS, ordem e conferência (iguais a src/Tools.cs) ----------
const LEVEL_MAGIC = [...'SMA2FASE1'].map(c => c.charCodeAt(0));
function saveLevel(lv) {
  const o = [...LEVEL_MAGIC], u32 = v => [v & 255, v >>> 8 & 255, v >>> 16 & 255, v >>> 24];
  for (const p of [objectBytes(lv), spriteBytes(lv), lv.objects2 ? object2Bytes(lv) : [], [lv.background, ...u32(lv.layer2), ...lv.main, ...lv.midway, lv.midwayLevel & 255, lv.midwayLevel >> 8]]) o.push(p.length & 255, p.length >> 8, ...p);
  return Uint8Array.from(o);
}
// lê o arquivo como a fase into, mantendo o número e as entradas secundárias dela
function loadLevel(d, into) {
  if (LEVEL_MAGIC.some((v, i) => d[i] !== v)) throw new Error('Este arquivo não é uma fase salva por este editor.');
  const parts = []; let p = LEVEL_MAGIC.length;
  while (p + 2 <= d.length && parts.length < 4) { const n = d[p] | d[p + 1] << 8; if (p + 2 + n > d.length) break; parts.push(d.slice(p + 2, p + 2 + n)); p += 2 + n; }
  const ends = (b, objects) => { let q = objects ? HEADER : 1; while (q < b.length && b[q] !== 0xFF) { if (q + 3 >= b.length) return false; q += objects ? itemLength(b[q], b[q + 1], b[q + 2]) : hasParam(b[q + 2]) ? 4 : 3; } return q === b.length - 1; };
  const [a, s, b, r] = parts; if (parts.length < 4 || p !== d.length || r.length !== 16 || !ends(a, true) || !ends(s, false) || b.length && !ends(b, true)) throw new Error('O arquivo da fase está incompleto ou estragado.');
  return { number: into.number, header: a.slice(0, HEADER), objects: parseObjects(a), spriteHeader: s[0], sprites: parseSprites(s), background: r[0], layer2: (r[1] | r[2] << 8 | r[3] << 16 | r[4] << 24) >>> 0,
    main: r.slice(5, 10), midway: r.slice(10, 14), midwayLevel: r[14] | r[15] << 8, objects2: b.length ? parseObjects(b) : null, header2: b.length ? b.slice(0, HEADER) : new Uint8Array(HEADER), entrances: structuredClone(into.entrances) };
}
function makeIps(before, now) {
  const o = [new Uint8Array([80, 65, 84, 67, 72])], last = now.length - 1, differs = i => now[i] !== (i < before.length ? before[i] : 0) || i === last && now.length > before.length;     // o último byte garante o tamanho novo
  for (let i = 0; i < now.length; i++) {
    if (!differs(i)) continue;
    const start = i === 0x454F46 ? i - 1 : i; let end = i + 1;        // este endereço em bytes é "EOF", que terminaria o patch
    while (end < now.length && end - start < 0xFFFF && (differs(end) || end + 4 < now.length && differs(end + 4))) end++;
    if (start > 0xFFFFFF) throw new Error('As mudanças passam do limite de 16 MB do formato IPS.');
    const n = end - start; o.push(new Uint8Array([start >> 16, start >> 8, start, n >> 8, n]), now.slice(start, end)); i = end - 1;
  }
  o.push(new Uint8Array([69, 79, 70])); const all = new Uint8Array(o.reduce((s, b) => s + b.length, 0)); let p = 0; for (const b of o) { all.set(b, p); p += b.length; } return all;
}
function applyIps(rom, patch) {
  const bad = () => { throw new Error('Este arquivo não é um patch IPS válido.'); }, need = n => { if (p + n > patch.length) bad(); };
  let d = rom.slice(), p = 5; if (patch.length < 8 || String.fromCharCode(...patch.subarray(0, 5)) !== 'PATCH') bad();
  for (;;) {
    need(3); const at = patch[p] << 16 | patch[p + 1] << 8 | patch[p + 2]; p += 3; if (at === 0x454F46) return d;
    need(2); let n = patch[p] << 8 | patch[p + 1]; const run = !n; p += 2; if (run) { need(3); n = patch[p] << 8 | patch[p + 1]; p += 2; }
    need(run ? 1 : n); if (at + n > d.length) { const big = new Uint8Array(at + n); big.set(d); d = big; }
    if (run) d.fill(patch[p++], at, at + n); else { d.set(patch.subarray(p, p + n), at); p += n; }
  }
}
// where: 2 = na frente de tudo, 1 = um passo à frente, -1 = um passo atrás, -2 = atrás de tudo
function reorder(list, chosen, where) {
  if (Math.abs(where) === 2) { const mine = list.filter(b => chosen.has(b)), rest = list.filter(b => !chosen.has(b)); list.splice(0, list.length, ...(where > 0 ? [...rest, ...mine] : [...mine, ...rest])); return; }
  for (let k = 1; k < list.length; k++) { const i = where > 0 ? list.length - 1 - k : k, to = i + where; if (chosen.has(list[i]) && !chosen.has(list[to])) [list[i], list[to]] = [list[to], list[i]]; }
}
// resumo e problemas da fase, como [frase, ...valores]; a primeira é sempre o resumo
function checkLevel(rom, lv, img, fits, name) {
  const blocks = lv.objects.filter(b => !b.exit), exits = lv.objects.filter(b => b.exit), doors = new Set(), o = [['{0} blocos, {1} sprites, {2} saídas, {3} bytes.', blocks.length, lv.sprites.length, exits.length, objectBytes(lv).length + spriteBytes(lv).length]];
  blocks.forEach((b, i) => {
    const c = img.cells[i]; if (c.length && (b.num === 0x0F && (b.size & 15) === 1 || b.num === 0x10 && b.size >> 4 === 1 || !b.num && (b.size === 0x47 || b.size === 0x90))) { const m = Math.min(...c); doors.add((img.vertical ? m / img.columns | 0 : m % img.columns) >> 4); }
  });
  const order = s => [...s].sort((a, b) => a - b);
  for (const s of order(doors)) if (!exits.some(e => e.screen === s)) o.push(['Tela {0}: tem cano ou porta de entrar, mas nenhuma saída.', s]);
  for (const s of order(new Set(exits.map(e => e.screen)))) {
    const g = exits.filter(e => e.screen === s), slot = lv.number & 0x100 | g[g.length - 1].dest;
    if (g.length > 1) o.push(['Tela {0}: há mais de uma saída; só a última vale.', s]);
    if (s >= img.screens) o.push(['Tela {0}: a saída fica depois do fim da fase.', s]);
    if (exits[exits.length - 1].flags & 2 && !lv.entrances.some(e => e.slot === slot) && !rom.hasEntrance(slot)) o.push(['Tela {0}: a saída leva à entrada secundária {1}, que não existe.', s, slot.toString(16).toUpperCase().padStart(3, '0')]);
  }
  let far = blocks.filter(b => b.screen >= img.screens).length; if (far) o.push(['{0} bloco(s) depois do fim da fase.', far]);
  far = lv.sprites.filter(s => s.screen >= img.screens).length; if (far) o.push(['{0} sprite(s) depois do fim da fase.', far]);
  if (lv.sprites.length > 128) o.push(['Há {0} sprites. O jogo só cria os primeiros 128.', lv.sprites.length]);
  for (const id of new Set(lv.sprites.map(s => s.id))) if (!fits(id)) o.push(['Sprite {0} ({1}): pode sair com o desenho errado nesta fase.', id.toString(16).toUpperCase().padStart(2, '0'), name(id)]);
  if (o.length === 1) o.push(['Nenhum problema encontrado.']);
  return o;
}

class Renderer {
  constructor(bytes) {
    this.file = new RomFile(bytes); this.len = this.file.data.length;
    const copy = new Uint8Array(this.len + 0x10000); copy.set(this.file.data); this.view = new DataView(copy.buffer);
    const g = this.g = Gba(copy);
    const H = this.H = { level: 0x0801CB02, entrance: 0x0801CD54, room: 0x0801D25E, object: 0x0800F3EE, objectEnd: 0x0800F5FE, sprites: 0x0803708C };
    for (const h of Object.values(H)) g.hookMap[h - BASE >> 1] = 1;
    this.spin = BASE + this.len + 0x10000 - 128; this.park = false; this.target = null; this.seen = []; this.list1 = this.list2 = null; this.scene = null;
    g.runFrames(20); g.W8(G + 0x56B8, 1); g.W8(G + 0x886, 0);          // pula o menu e entra no Super Mario World
    if (!g.runUntil(() => g.R8(G + 0x886) === 5, 400)) throw new Error('O jogo não chegou à tela de título.');
    g.runFrames(200);
    g.hook = pc => {
      if (pc === H.level) g.W16(G + 0x87C, this.wanted);
      else if (pc === H.entrance) g.R[15] = 0x0801D150;                // sem a cena de entrada de castelo ou casa
      else if (pc === H.room) g.R[15] = 0x0801D4E0;
      else if (pc === H.objectEnd) this.target = null;
      else if (pc === H.sprites) { if (this.park) g.R[15] = this.spin; }
      else {
        const s = g.R32(STATE), second = !!g.R8(s + 0x1164), off = g.R32(s + 0x1178) - (BASE + this.len) - (second ? this.start2 : 0), l = second ? this.list2 : this.list1;     // second = lista da camada 2
        if (!second) this.seen.push(off); this.target = l.touched[l.index.get(off)] || null;
      }
    };
    this.ready = g.save();
  }
  // copia a ROM para o emulador com esta fase no lugar da original
  load(lv, sprites) {
    const g = this.g, l1 = objectBytes(lv), l2 = lv.objects2 ? object2Bytes(lv) : [], n = lv.number, f = this.file;
    if (l1.length + sprites.length + l2.length + 200 > 0x10000) throw new Error('A fase ficou grande demais.');
    g.rom.set(f.data); g.rom.set(l1, this.len); g.rom.set(sprites, this.len + l1.length);
    this.view.setUint32(f.l1 + n * 4, BASE + this.len, true); this.view.setUint32(f.spr + n * 4, BASE + this.len + l1.length, true);
    if (lv.main) { g.rom[T_BACK + n] = lv.background; lv.main.forEach((v, i) => g.rom[T_MAIN + i * LEVELS + n] = v); this.view.setUint32(f.l2 + n * 4, lv.layer2, true); }
    this.start2 = l1.length + sprites.length; if (lv.objects2) { g.rom.set(l2, this.len + this.start2); this.view.setUint32(f.l2 + n * 4, BASE + this.len + this.start2, true); }
    const map = d => {        // posição de cada bloco nos bytes, na ordem da lista sem as saídas
      const l = { index: new Map(), touched: [] };
      for (let p = HEADER; p < d.length && d[p] !== 0xFF; p += itemLength(d[p], d[p + 1], d[p + 2])) {
        const ext = !(d[p] & 0x60) && !(d[p + 1] & 0xF0);
        if (ext && d[p + 2] === 0) continue;
        if (!(ext && d[p + 2] === 1)) { l.index.set(p, l.touched.length); l.touched.push(new Set()); }
      }
      return l;
    };
    this.wanted = n; this.target = null; this.seen = []; this.list1 = map(l1); this.list2 = map(l2);
  }
  // sempre sem sprites: não mudam os blocos, e alguns travam o carregamento
  render(lv, layer2 = true, layer1 = true, layer3 = false) {
    const g = this.g; this.load(lv, [lv.spriteHeader, 0xFF]); g.load(this.ready);
    g.onWrite = a => { if (this.target && a >= 0x2800 && a < 0x5E00) this.target.add(a); };
    try {
      g.W8(G + 0x886, 0x21);
      if (!g.runUntil(() => g.R8(G + 0x886) === 0x23, 90)) throw new Error('O jogo travou ao montar esta fase.');
      g.runFrames(3);
    } finally { g.onWrite = null; }
    return this.compose(layer2, layer1, layer3);
  }
  compose(layer2, layer1 = true, layer3 = false) {
    const g = this.g, s = g.R32(STATE), mode = g.R16(s + 4), flags = g.R16(s + 0x1E), screens = clamp(g.R8(s + 0x1174), 1, 32), vertical = !!(flags & 1), vertical2 = !!(flags & 2);
    const width = vertical ? 512 : screens * 256, height = vertical ? screens * 256 : 432, columns = width / 16, img = { width, height, screens, vertical, vertical2, columns, pixels: new Uint32Array(width * height), used: new Set() };       // used = blocos 16x16 presentes nas duas camadas
    const pal = Uint32Array.from({ length: 256 }, (_, i) => color(g.R16(0x02012C00 + i * 2))); img.pixels.fill(pal[0]);
    const picture = g.R8(BASE + T_BACK + this.wanted) !== 0xFF, two = !picture && modeHasObjects2(mode), pages = Math.min(screens, (vertical ? 28 : 32) / (two ? 2 : 1));
    const own = layer2 && picture && hasOwnPicture(this.file, this.wanted);     // imagem do hack: só existe na memória de vídeo
    layer3 = layer3 && (g.R16(G + 0x830) & 0x800) !== 0 && (g.R8(s + 0x10F3) !== 0 || ownLayer3(this.file, this.wanted) >= 0); const order = g.R16(G + 0x83A) & 3;
    if (layer3 && order === 3) this.layer3(img, pal, s);
    if (layer2 && picture)
      for (let y = 0; y < height / 16; y++) for (let x = 0; x < columns; x++) {
        const o = (x >> 4 & 1) * 0x1B0 + y % 27 * 16 + (x & 15), row = y % 27, v = (row < 16 ? 0x0600C000 : 0x0600D000) + (x >> 4 & 1) * 0x800 + (row & 15) * 128 + (x & 15) * 4;
        if (own) { this.block(img, pal, x * 16, y * 16, 0, [v, v + 64, v + 2, v + 66].map(a => g.R16(a))); continue; }
        this.block(img, pal, x * 16, y * 16, 0x080E0B58 + (g.R8(0x02001800 + o) | g.R8(0x02001C00 + o) << 8) * 8);
      }
    const cells = (l, cell) => l.touched.map(t => [...new Set([...t].filter(a => cell.has(a)).map(a => cell.get(a)))]);
    if (layer3 && order === 2) this.layer3(img, pal, s);
    img.cells2 = two ? cells(this.list2, this.map(img, pal, mode, 0x080D9224, 0x080D9324, vertical2, s, pages, layer2)) : [];
    img.cells = cells(this.list1, this.map(img, pal, mode, 0x080D91A4, 0x080D92A4, vertical, s, pages, layer1));
    if (layer3 && order < 2) this.layer3(img, pal, s);
    return img;
  }
  // camada 3 na posição em que aparece quando a fase começa
  layer3(img, pal, s) {
    const g = this.g, own = g.R8(s + 0x10F3) === 0, clear = (g.R16(G + 0x842) & 0xC8) === 0x48, left = g.R16(G + 0x8D4) - (own ? g.R16(G + 0x8C4) : 0), top = g.R16(G + 0x8D8) - (own ? g.R16(G + 0x8C8) : 0xF8), a = Math.min(g.R8(G + 0x895), 16), b = Math.min(g.R8(G + 0x896), 16);
    const mix = (p, q) => { let o = 255 << 24; for (let i = 0; i < 24; i += 8) o |= Math.min(255, ((p >> i & 255) * a + (q >> i & 255) * b) / 16 | 0) << i; return o >>> 0; };
    const tide = !own && g.R8(s + 0x10F3) < 3, above = -((top + 256 & 511) - 256);
    for (let y = 0; y < img.height; y++) {
      const row = y + top & 511; let e = 0; if (tide && y < above) continue;      // a água não dá a volta no mapa
      for (let x = 0; x < img.width; x++) {
        const col = x + left & 511; if (row < 16 && col < 256) continue;      // placar
        if (x === 0 || !(col & 7)) e = g.R16(0x0600E000 + (row >> 8) * 0x1000 + (col >> 8) * 0x800 + (row >> 3 & 31) * 64 + (col >> 3 & 31) * 2);
        const k = e & 0x400 ? 7 - (col & 7) : col & 7, j = e & 0x800 ? 7 - (row & 7) : row & 7, v = g.vram[0x4000 + (e & 0x3FF) * 32 + j * 4 + (k >> 1)] >> (k & 1) * 4 & 15; if (!v) continue;
        const at = y * img.width + x, c = pal[(e >> 12) * 16 + v]; img.pixels[at] = clear ? mix(c, img.pixels[at]) : c;
      }
    }
  }
  map(img, pal, mode, loTab, hiTab, vertical, s, pages, draw) {
    const g = this.g, lo = g.R32(loTab + mode * 4), hi = g.R32(hiTab + mode * 4), cell = new Map();
    for (let n = 0; n < pages; n++) {
      const pl = g.R32(lo + n * 4), ph = g.R32(hi + n * 4);
      for (let c = 0; c < (vertical ? 0x200 : 0x1B0); c++) {
        const t = g.R8(pl + c) | (g.R8(ph + c) & 1) << 8, x = vertical ? (c & 15) + (c >> 8) * 16 : n * 16 + (c & 15), y = vertical ? n * 16 + (c >> 4 & 15) : c >> 4;
        if (x * 16 >= img.width || y * 16 >= img.height) continue;
        cell.set((pl & 0x3FFFF) + c, y * img.columns + x); img.used.add(t);
        if (!draw) continue;
        // os canos coloridos (133-139) trocam de cor a cada tela
        this.block(img, pal, x * 16, y * 16, t >= 0x133 && t <= 0x139 ? g.R32(0x080D9808 + (n & 3) * 4) + (t - 0x133) * 8 : g.R32(s + 0xE8 + t * 4));
      }
    }
    return cell;
  }
  // os 4 tiles 8x8 de um bloco, e os da imagem de fundo, na fase montada por último
  words(tile) { const g = this.g, def = g.R32(g.R32(STATE) + 0xE8 + tile * 4); return [0, 2, 4, 6].map(q => g.R16(def + q)); }
  backWords() { return Array.from({ length: 0x1000 }, (_, i) => this.g.R16(0x0600C000 + i * 2)); }
  block(img, pal, x, y, def, words) {
    const g = this.g, vram = g.vram, px = img.pixels, w = img.width;
    for (let q = 0; q < 4; q++) {
      const e = words ? words[q] : g.R16(def + q * 2), bank = (e >> 12) * 16, fx = e & 0x400 ? 7 : 0, fy = e & 0x800 ? 7 : 0, src = (e & 0x3FF) * 32, at = (y + (q & 1) * 8) * w + x + (q >> 1) * 8;
      for (let j = 0; j < 8; j++) {
        const row = src + (j ^ fy) * 4, dst = at + j * w;
        for (let i = 0; i < 8; i++) { const k = i ^ fx, v = vram[row + (k >> 1)] >> (k & 1) * 4 & 15; if (v) px[dst + i] = pal[bank + v]; }
      }
    }
  }
  // um bloco sozinho, com os gráficos e cores de lv; null = não existe neste tileset
  icon(lv, num, size) {
    const t = blankLevel(lv, 2, 0); t.objects.push({ num, size, screen: 1, x: 4, y: 10 });
    const img = this.render(t, false), c = img.cells[0]; if (!c.length) return null;
    const cols = img.columns, xs = c.map(v => v % cols), ys = c.map(v => v / cols | 0), x0 = Math.min(...xs), y0 = Math.min(...ys), back = img.pixels[0];
    const width = Math.min(16, Math.max(...xs) - x0 + 1) * 16, height = Math.min(16, Math.max(...ys) - y0 + 1) * 16, pixels = new Uint32Array(width * height);
    for (let y = 0; y < height; y++) for (let x = 0; x < width; x++) { const p = img.pixels[(y0 * 16 + y) * img.width + x0 * 16 + x]; if (p !== back) pixels[y * width + x] = p; }
    return { left: 0, top: 0, width, height, pixels };
  }
  // sprite desenhado pelo próprio jogo numa fase vazia; null = sem desenho próprio
  sprite(lv, sp) {
    if (sp.id >= 0xEA) return null;
    const g = this.g, x = 8 | sp.x & 1, y = 20 | sp.y & 1, key = sceneKey(lv);
    if (this.scene !== key) {
      this.scene = null;
      const t = blankLevel(lv, 3, 0x20); t.objects.push({ num: 0x1A, size: 0x0F, screen: 0, x: 0, y: 26 });      // a bolha de lava trava o jogo sem lava
      this.load(t, [0, 0xFF]); this.view.setUint16(this.spin - BASE, 0xE7FE, true); g.load(this.ready); g.W8(G + 0x886, 0x21); this.park = true;
      try { if (!g.runUntil(() => g.R[15] === this.spin, 60)) throw new Error('O jogo travou ao preparar os sprites.'); } finally { this.park = false; }
      this.sceneState = g.save(); this.sceneRom = g.rom.slice(); this.empty = this.capture([0, 0xFF]); this.scene = key;
    }
    try {
      const list = this.capture(spriteBytes({ spriteHeader: 0, sprites: [{ id: sp.id, extra: sp.extra, param: 0, screen: 0, x, y }] }));
      for (const o of this.empty) { const i = list.indexOf(o); if (i >= 0) list.splice(i, 1); }                  // tira Mario e placar
      return this.drawSprite(list, x * 16 - g.R16(G + 0x8C4), y * 16 - g.R16(G + 0x8C8));
    } catch (e) { return null; }
  }
  capture(bytes) {
    const g = this.g, at = this.len + 0x10000 - 64, list = [];
    g.rom.set(this.sceneRom); g.load(this.sceneState); g.rom.set(bytes, at); g.W32(g.R32(STATE) + 0x1194, BASE + at); g.R[15] = this.H.sprites; g.runFrames(6);
    for (let i = 0; i < 128; i++) {
      const a = g.R32(0x03002C28 + i * 8), y = a & 255; if ((a >> 8 & 3) === 2 || y >= 160 && y < 192) continue;
      list.push((a >>> 0) + ',' + g.R16(0x03002C28 + i * 8 + 4));
    }
    return list;
  }
  drawSprite(list, ox, oy) {
    const g = this.g, SIZES = [8, 8, 16, 16, 32, 32, 64, 64, 16, 8, 32, 8, 32, 16, 64, 32, 8, 16, 8, 32, 16, 32, 32, 64];
    const parts = list.map(o => {
      const [a, b] = o.split(',').map(Number); let k = ((a >>> 14 & 3) * 4 + (a >>> 30)) * 2, x = a >>> 16 & 511, y = a & 255; if (k >= SIZES.length) k = 0; if (x >= 256) x -= 512; if (y >= 192) y -= 256;
      const plain = !(a >> 8 & 1); return { x: x - ox, y: y - oy, w: SIZES[k], h: SIZES[k + 1], tile: b & 0x3FF, bank: b >> 12, pri: b >> 10 & 3, fx: plain && a >>> 28 & 1, fy: plain && a >>> 29 & 1 };
    }).filter(p => p.x + p.w > -112 && p.x < 112 && p.y + p.h > -112 && p.y < 80);
    if (!parts.length) return null;
    const left = Math.min(...parts.map(p => p.x)), top = Math.min(...parts.map(p => p.y)), width = Math.max(...parts.map(p => p.x + p.w)) - left, height = Math.max(...parts.map(p => p.y + p.h)) - top;
    const pixels = new Uint32Array(width * height), linear = g.io[0] & 0x40; let any = false;
    for (const p of parts.map((p, i) => [p.pri * 1000 + i, p]).sort((a, b) => b[0] - a[0]).map(q => q[1]))
      for (let y = 0; y < p.h; y++) for (let x = 0; x < p.w; x++) {
        const sx = p.fx ? p.w - 1 - x : x, sy = p.fy ? p.h - 1 - y : y, t = p.tile + (sx >> 3) + (sy >> 3) * (linear ? p.w >> 3 : 32);
        const c = g.vram[0x10000 + (t & 0x3FF) * 32 + (sy & 7) * 4 + ((sx & 7) >> 1)] >> (sx & 1) * 4 & 15; if (!c) continue;
        any = true; pixels[(p.y - top + y) * width + p.x - left + x] = color(g.R16(0x02012E00 + (p.bank * 16 + c) * 2));
      }
    return any ? { left, top, width, height, pixels } : null;
  }
}
// a ROM já recebeu um transplante? e a fase usa uma imagem de fundo trazida por ele?
const hasTransplant = rom => rom.u32(0x1806C) === 0x47184B00;
function hasOwnPicture(rom, n) {
  if (!hasTransplant(rom)) return false;
  let p = rom.ptr(rom.ptr(0x18070) - 1 - LEVELS * 4 + n * 4); if (p < 0) return false;
  for (; rom.u32(p); p += 12) if (rom.u32(p + 4) === 0x0600C000) return true;
  return false;
}
// registro da camada 3 trazida para a fase; -1 = não tem
const ownLayer3 = (rom, n) => rom.u32(0x257E4) === 0x47184B00 ? rom.ptr(rom.ptr(0x257E8) - 1 - LEVELS * 4 + n * 4) : -1;
const sceneKey = lv => [lv.header[2] % 16, lv.header[3] % 64, lv.header[4] % 16, lv.header[0] >> 5].join();

// dentro do Worker: um pedido por vez, resposta com o mesmo número
if (typeof document === 'undefined') {
  let r;
  onmessage = e => {
    const { id, op, args } = e.data;
    try {
      const out = op === 'open' ? (r = new Renderer(args[0]), true) : op === 'transplant' ? transplant(...args, progress => postMessage({ id, progress })) : r[op](...args);
      postMessage({ id, out }, out && out.pixels ? [out.pixels.buffer] : out && out.data ? [out.data.buffer] : []);
    } catch (err) { postMessage({ id, error: err.message }); }
  };
}
