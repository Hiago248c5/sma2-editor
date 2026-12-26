// Emulador mínimo de GBA (CPU ARM7TDMI, memória, DMA, BIOS e VBlank).
// Serve só para executar o código da própria ROM que monta as fases. Sem som e sem vídeo.
using System;

namespace Sma2Editor
{
    public class GbaException : Exception { public GbaException(string m) : base(m) { } }

    public sealed class Gba
    {
        public byte[] Rom;
        public readonly byte[] Ewram = new byte[0x40000], Iwram = new byte[0x8000], Io = new byte[0x400],
            Pal = new byte[0x400], Vram = new byte[0x18000], Oam = new byte[0x400], Sram = new byte[0x10000];
        public readonly uint[] R = new uint[16];
        bool N, Z, C, V, T, irqOff;
        int mode = 0x1F;
        uint spsr;
        readonly uint[] bankSp = new uint[32], bankLr = new uint[32], bankSpsr = new uint[32];
        bool halted, branched;
        int lineBudget, vcount;
        public long Instructions;
        public int Frame;
        const int PerLine = 420;                 // instruções por linha de vídeo (aproximação)
        const uint IrqReturn = 0x138, CallReturn = 0x1F0;

        /// Endereço (>>1, a partir de 0x08000000) marcado => chama Hook antes de executar.
        public readonly bool[] HookMap = new bool[0x200000];
        public Action<uint> Hook;
        /// Avisado a cada byte escrito na EWRAM (só escritas de 8 bits, as que o jogo usa para pôr blocos).
        public Action<int> OnEwramWrite;

        public Gba(byte[] rom)
        {
            Rom = rom;
            for (int i = 0; i < Sram.Length; i++) Sram[i] = 0xFF;
            Reset();
        }

        public void Reset()
        {
            Array.Clear(R, 0, 16);
            Array.Clear(Io, 0, Io.Length);
            Io[0x130] = 0xFF; Io[0x131] = 0x03; Io[0x89] = 0x02;
            mode = 0x1F; T = false; irqOff = false; halted = false; vcount = 0; lineBudget = PerLine;
            R[13] = 0x03007F00; bankSp[0x12] = 0x03007FA0; bankSp[0x13] = 0x03007FE0;
            R[15] = 0x08000000;
        }

        // ---------- estado completo, para voltar sempre ao mesmo ponto ----------
        public sealed class State
        {
            internal byte[] ew, iw, io, pal, vram, oam;
            internal uint[] r, bs, bl, bp; internal uint spsr; internal int mode, line, vc;
            internal bool n, z, c, v, t, irq, halt;
        }
        public State Save()
        {
            var s = new State();
            s.ew = (byte[])Ewram.Clone(); s.iw = (byte[])Iwram.Clone(); s.io = (byte[])Io.Clone();
            s.pal = (byte[])Pal.Clone(); s.vram = (byte[])Vram.Clone(); s.oam = (byte[])Oam.Clone();
            s.r = (uint[])R.Clone(); s.bs = (uint[])bankSp.Clone(); s.bl = (uint[])bankLr.Clone(); s.bp = (uint[])bankSpsr.Clone();
            s.spsr = spsr; s.mode = mode; s.line = lineBudget; s.vc = vcount;
            s.n = N; s.z = Z; s.c = C; s.v = V; s.t = T; s.irq = irqOff; s.halt = halted;
            return s;
        }
        public void Load(State s)
        {
            s.ew.CopyTo(Ewram, 0); s.iw.CopyTo(Iwram, 0); s.io.CopyTo(Io, 0); s.pal.CopyTo(Pal, 0);
            s.vram.CopyTo(Vram, 0); s.oam.CopyTo(Oam, 0); s.r.CopyTo(R, 0); s.bs.CopyTo(bankSp, 0);
            s.bl.CopyTo(bankLr, 0); s.bp.CopyTo(bankSpsr, 0);
            spsr = s.spsr; mode = s.mode; lineBudget = s.line; vcount = s.vc;
            N = s.n; Z = s.z; C = s.c; V = s.v; T = s.t; irqOff = s.irq; halted = s.halt;
        }

        // ---------- memória ----------
        static int VramOff(uint a) { a &= 0x1FFFF; return (int)(a >= 0x18000 ? a - 0x8000 : a); }

        public byte R8(uint a)
        {
            switch (a >> 24)
            {
                case 2: return Ewram[a & 0x3FFFF];
                case 3: return Iwram[a & 0x7FFF];
                case 4: return IoRead(a & 0xFFFFFF);
                case 5: return Pal[a & 0x3FF];
                case 6: return Vram[VramOff(a)];
                case 7: return Oam[a & 0x3FF];
                case 13: return (byte)((a & 1) ^ 1);   // EEPROM: sempre "pronta", conteúdo vazio
                case 8: case 9: case 10: case 11: case 12:
                    a &= 0x1FFFFFF; return a < Rom.Length ? Rom[a] : (byte)0;
                case 14: return Sram[a & 0xFFFF];
            }
            return 0;
        }
        public ushort R16(uint a)
        {
            a &= ~1u;
            byte[] m; uint o;
            switch (a >> 24)
            {
                case 2: m = Ewram; o = a & 0x3FFFF; break;
                case 3: m = Iwram; o = a & 0x7FFF; break;
                case 8: case 9: m = Rom; o = a & 0x1FFFFFF; if (o + 1 >= m.Length) return 0; break;
                default: return (ushort)(R8(a) | R8(a + 1) << 8);
            }
            return (ushort)(m[o] | m[o + 1] << 8);
        }
        public uint R32(uint a)
        {
            a &= ~3u;
            byte[] m; uint o;
            switch (a >> 24)
            {
                case 2: m = Ewram; o = a & 0x3FFFF; break;
                case 3: m = Iwram; o = a & 0x7FFF; break;
                case 8: case 9: m = Rom; o = a & 0x1FFFFFF; if (o + 3 >= m.Length) return 0; break;
                default: return (uint)(R16(a) | R16(a + 2) << 16);
            }
            return (uint)(m[o] | m[o + 1] << 8 | m[o + 2] << 16 | m[o + 3] << 24);
        }
        public void W8(uint a, byte v)
        {
            switch (a >> 24)
            {
                case 2: Ewram[a & 0x3FFFF] = v; if (OnEwramWrite != null) OnEwramWrite((int)(a & 0x3FFFF)); break;
                case 3: Iwram[a & 0x7FFF] = v; break;
                case 4: IoWrite(a & 0xFFFFFF, v); break;
                case 5: Pal[a & 0x3FE] = v; Pal[(a & 0x3FE) + 1] = v; break;
                case 6: { int o = VramOff(a & ~1u); Vram[o] = v; Vram[o + 1] = v; break; }
                case 14: Sram[a & 0xFFFF] = v; break;
            }
        }
        public void W16(uint a, ushort v)
        {
            a &= ~1u;
            byte lo = (byte)v, hi = (byte)(v >> 8);
            uint o;
            switch (a >> 24)
            {
                case 2: o = a & 0x3FFFF; Ewram[o] = lo; Ewram[o + 1] = hi; break;
                case 3: o = a & 0x7FFF; Iwram[o] = lo; Iwram[o + 1] = hi; break;
                case 4: IoWrite(a & 0xFFFFFF, lo); IoWrite((a & 0xFFFFFF) + 1, hi); break;
                case 5: o = a & 0x3FF; Pal[o] = lo; Pal[o + 1] = hi; break;
                case 6: { int q = VramOff(a); Vram[q] = lo; Vram[q + 1] = hi; break; }
                case 7: o = a & 0x3FF; Oam[o] = lo; Oam[o + 1] = hi; break;
            }
        }
        public void W32(uint a, uint v)
        {
            a &= ~3u;
            if (a >> 24 == 3)
            {
                uint o = a & 0x7FFF;
                Iwram[o] = (byte)v; Iwram[o + 1] = (byte)(v >> 8); Iwram[o + 2] = (byte)(v >> 16); Iwram[o + 3] = (byte)(v >> 24);
                return;
            }
            W16(a, (ushort)v); W16(a + 2, (ushort)(v >> 16));
        }

        byte IoRead(uint a)
        {
            if (a == 4) return (byte)((Io[4] & 0xF8) | (vcount >= 160 && vcount < 227 ? 1 : 0) | (lineBudget < 90 ? 2 : 0) | (vcount == Io[5] ? 4 : 0));
            if (a == 6) return (byte)vcount;
            return a < 0x400 ? Io[a] : (byte)0;
        }
        void IoWrite(uint a, byte v)
        {
            if (a >= 0x400 || a == 0x130 || a == 0x131 || a == 6 || a == 7) return;
            if (a == 0x202 || a == 0x203) { Io[a] &= (byte)~v; return; }
            if (a == 0x301) { halted = true; return; }
            byte old = Io[a];
            Io[a] = v;
            if (a >= 0xB0 && a <= 0xDF && (a - 0xB0) % 12 == 11 && (v & 0x80) != 0 && (old & 0x80) == 0)
            {
                int ch = (int)(a - 0xB0) / 12, b = 0xB0 + ch * 12;
                for (int i = 0; i < 8; i++) dmaCur[ch * 8 + i] = Io[b + i];
                if ((v & 0x30) == 0) RunDma(ch);
            }
        }
        readonly byte[] dmaCur = new byte[32];
        void RunDma(int ch)
        {
            int b = 0xB0 + ch * 12;
            uint s = BitConverter.ToUInt32(dmaCur, ch * 8), d = BitConverter.ToUInt32(dmaCur, ch * 8 + 4), d0 = d;
            int n = Io[b + 8] | Io[b + 9] << 8, c = Io[b + 10] | Io[b + 11] << 8;
            if (n == 0) n = ch == 3 ? 0x10000 : 0x4000;
            int size = (c & 0x400) != 0 ? 4 : 2, da = (c >> 5) & 3, sa = (c >> 7) & 3;
            int ds = da == 1 ? -size : da == 2 ? 0 : size, ss = sa == 1 ? -size : sa == 2 ? 0 : size;
            for (int i = 0; i < n; i++)
            {
                if (size == 4) W32(d, R32(s)); else W16(d, R16(s));
                s = (uint)(s + ss); d = (uint)(d + ds);
            }
            if (da == 3) d = d0;
            BitConverter.GetBytes(s).CopyTo(dmaCur, ch * 8); BitConverter.GetBytes(d).CopyTo(dmaCur, ch * 8 + 4);
            if ((c & 0x200) == 0 || (c & 0x3000) == 0) Io[b + 11] &= 0x7F;
            if ((c & 0x4000) != 0) RaiseIrq(8 + ch);
        }

        // ---------- tempo e interrupções ----------
        void RaiseIrq(int bit) { Io[0x202 + bit / 8] |= (byte)(1 << (bit % 8)); }
        void NextLine()
        {
            lineBudget += PerLine;
            if (++vcount == 228) vcount = 0;
            if (vcount == 160)
            {
                Frame++;
                if ((Io[4] & 8) != 0) RaiseIrq(0);
                for (int ch = 0; ch < 4; ch++)
                    if ((Io[0xB0 + ch * 12 + 11] & 0xB0) == 0x90) RunDma(ch);
            }
            if ((Io[4] & 0x20) != 0 && vcount == Io[5]) RaiseIrq(2);
        }
        void CheckIrq()
        {
            int pend = (Io[0x200] | Io[0x201] << 8) & (Io[0x202] | Io[0x203] << 8) & 0x3FFF;
            if (pend == 0) return;
            halted = false;
            if (irqOff || (Io[0x208] & 1) == 0) return;
            uint cp = Cpsr, ret = R[15] + 4;
            SwitchMode(0x12); spsr = cp; R[14] = ret; T = false; irqOff = true;
            uint sp = R[13] - 24;
            R[13] = sp;
            for (int i = 0; i < 4; i++) W32(sp + (uint)i * 4, R[i]);
            W32(sp + 16, R[12]); W32(sp + 20, R[14]);
            R[0] = 0x04000000; R[14] = IrqReturn; R[15] = R32(0x03007FFC) & ~3u;
        }

        uint Cpsr
        {
            get { return (N ? 1u << 31 : 0) | (Z ? 1u << 30 : 0) | (C ? 1u << 29 : 0) | (V ? 1u << 28 : 0) | (irqOff ? 0x80u : 0) | (T ? 0x20u : 0) | (uint)mode; }
            set
            {
                SwitchMode((int)(value & 0x1F) | 0x10);
                N = (value >> 31) != 0; Z = (value >> 30 & 1) != 0; C = (value >> 29 & 1) != 0; V = (value >> 28 & 1) != 0;
                irqOff = (value & 0x80) != 0; T = (value & 0x20) != 0;
            }
        }
        static int Bank(int m) { return m == 0x1F ? 0x10 : m; }
        void SwitchMode(int m)
        {
            int a = Bank(mode), b = Bank(m);
            if (a != b)
            {
                bankSp[a] = R[13]; bankLr[a] = R[14]; bankSpsr[a] = spsr;
                R[13] = bankSp[b]; R[14] = bankLr[b]; spsr = bankSpsr[b];
            }
            mode = m;
        }

        // ---------- execução ----------
        /// Roda até o contador de quadros avançar n vezes.
        public void RunFrames(int n) { int end = Frame + n; while (Frame < end) Slice(); }

        /// Roda até a condição valer (verificada a cada linha de vídeo). false = passou do limite de quadros.
        public bool RunUntil(Func<bool> done, int maxFrames)
        {
            int end = Frame + maxFrames;
            while (!done()) { if (Frame >= end) return false; Slice(); }
            return true;
        }
        void Slice()
        {
            CheckIrq();
            if (halted) lineBudget = 0;
            while (lineBudget > 0 && !halted) { Step(); lineBudget--; Instructions++; }
            if (lineBudget <= 0) NextLine();
        }

        void Step()
        {
            uint pc = R[15];
            if (pc < 0x4000)
            {
                if (pc == IrqReturn)
                {
                    uint sp = R[13];
                    for (int i = 0; i < 4; i++) R[i] = R32(sp + (uint)i * 4);
                    R[12] = R32(sp + 16); R[14] = R32(sp + 20); R[13] = sp + 24;
                    uint ret = R[14] - 4; Cpsr = spsr; R[15] = ret;
                    CheckIrq();
                    return;
                }
                throw new GbaException("O código da ROM saltou para um endereço inválido: " + pc.ToString("X8"));
            }
            if (pc >> 25 == 4 && HookMap[(pc >> 1) & 0x1FFFFF] && Hook != null) { Hook(pc); if (R[15] != pc) return; }
            if (T) Thumb(pc); else Arm(pc);
        }

        uint Add(uint a, uint b, uint cin)
        {
            ulong s = (ulong)a + b + cin; uint r = (uint)s;
            N = (int)r < 0; Z = r == 0; C = s >> 32 != 0; V = ((~(a ^ b)) & (a ^ r)) >> 31 != 0;
            return r;
        }
        uint Sub(uint a, uint b) { return Add(a, ~b, 1); }
        uint NZ(uint r) { N = (int)r < 0; Z = r == 0; return r; }

        uint Shift(int type, uint v, int n, bool imm, ref bool c)
        {
            if (imm && n == 0)
            {
                if (type == 0) return v;
                if (type == 3) { uint x = (v >> 1) | (C ? 0x80000000u : 0); c = (v & 1) != 0; return x; }
                n = 32;
            }
            if (n == 0) return v;
            switch (type)
            {
                case 0: if (n < 32) { c = (v >> (32 - n) & 1) != 0; return v << n; } c = n == 32 && (v & 1) != 0; return 0;
                case 1: if (n < 32) { c = (v >> (n - 1) & 1) != 0; return v >> n; } c = n == 32 && v >> 31 != 0; return 0;
                case 2: if (n < 32) { c = (v >> (n - 1) & 1) != 0; return (uint)((int)v >> n); } c = v >> 31 != 0; return (uint)((int)v >> 31);
                default: n &= 31; if (n == 0) { c = v >> 31 != 0; return v; } c = (v >> (n - 1) & 1) != 0; return (v >> n) | (v << (32 - n));
            }
        }
        uint LoadRot(uint a) { uint v = R32(a); int s = (int)(a & 3) * 8; return s == 0 ? v : (v >> s) | (v << (32 - s)); }

        bool Cond(int c)
        {
            switch (c)
            {
                case 0: return Z; case 1: return !Z; case 2: return C; case 3: return !C;
                case 4: return N; case 5: return !N; case 6: return V; case 7: return !V;
                case 8: return C && !Z; case 9: return !C || Z; case 10: return N == V; case 11: return N != V;
                case 12: return !Z && N == V; case 13: return Z || N != V;
            }
            return true;
        }

        void Thumb(uint pc)
        {
            uint op = R16(pc);
            uint next = pc + 2;
            int rd = (int)(op & 7), rs = (int)(op >> 3 & 7), rn = (int)(op >> 6 & 7), r8 = (int)(op >> 8 & 7);
            uint i5 = op >> 6 & 31, i8 = op & 0xFF;
            switch (op >> 11)
            {
                case 0: case 1: case 2: { bool c = C; R[rd] = NZ(Shift((int)(op >> 11), R[rs], (int)i5, true, ref c)); C = c; break; }
                case 3:
                    {
                        uint b = (op & 0x400) != 0 ? (uint)rn : R[rn];
                        R[rd] = (op & 0x200) != 0 ? Sub(R[rs], b) : Add(R[rs], b, 0); break;
                    }
                case 4: R[r8] = NZ(i8); break;
                case 5: Sub(R[r8], i8); break;
                case 6: R[r8] = Add(R[r8], i8, 0); break;
                case 7: R[r8] = Sub(R[r8], i8); break;
                case 8:
                    if ((op & 0x400) == 0) { ThumbAlu((int)(op >> 6 & 15), rd, R[rs]); break; }
                    {
                        int h = rd | (int)(op >> 4 & 8), m = (int)(op >> 3 & 15);
                        uint v = m == 15 ? pc + 4 : R[m];
                        switch (op >> 8 & 3)
                        {
                            case 0: { uint x = (h == 15 ? pc + 4 : R[h]) + v; if (h == 15) next = x & ~1u; else R[h] = x; break; }
                            case 1: Sub(h == 15 ? pc + 4 : R[h], v); break;
                            case 2: if (h == 15) next = v & ~1u; else R[h] = v; break;
                            default: T = (v & 1) != 0; next = T ? v & ~1u : v & ~3u; break;
                        }
                    }
                    break;
                case 9: R[r8] = R32(((pc + 4) & ~3u) + i8 * 4); break;
                case 10: case 11:
                    {
                        uint a = R[rs] + R[rn];
                        switch (op >> 9 & 7)
                        {
                            case 0: W32(a, R[rd]); break;
                            case 1: W16(a, (ushort)R[rd]); break;
                            case 2: W8(a, (byte)R[rd]); break;
                            case 3: R[rd] = (uint)(sbyte)R8(a); break;
                            case 4: R[rd] = LoadRot(a); break;
                            case 5: R[rd] = R16(a); break;
                            case 6: R[rd] = R8(a); break;
                            default: R[rd] = (uint)(short)R16(a); break;
                        }
                        break;
                    }
                case 12: W32(R[rs] + i5 * 4, R[rd]); break;
                case 13: R[rd] = LoadRot(R[rs] + i5 * 4); break;
                case 14: W8(R[rs] + i5, (byte)R[rd]); break;
                case 15: R[rd] = R8(R[rs] + i5); break;
                case 16: W16(R[rs] + i5 * 2, (ushort)R[rd]); break;
                case 17: R[rd] = R16(R[rs] + i5 * 2); break;
                case 18: W32(R[13] + i8 * 4, R[r8]); break;
                case 19: R[r8] = LoadRot(R[13] + i8 * 4); break;
                case 20: R[r8] = ((pc + 4) & ~3u) + i8 * 4; break;
                case 21: R[r8] = R[13] + i8 * 4; break;
                case 22: case 23:
                    if ((op & 0xF00) == 0) { uint k = (op & 0x7F) * 4; R[13] = (op & 0x80) != 0 ? R[13] - k : R[13] + k; }
                    else if ((op & 0x600) == 0x400)
                    {
                        if ((op & 0x800) == 0)
                        {
                            uint n = 0; for (int i = 0; i < 8; i++) if ((op >> i & 1) != 0) n += 4;
                            if ((op & 0x100) != 0) n += 4;
                            uint a = R[13] -= n;
                            for (int i = 0; i < 8; i++) if ((op >> i & 1) != 0) { W32(a, R[i]); a += 4; }
                            if ((op & 0x100) != 0) W32(a, R[14]);
                        }
                        else
                        {
                            uint a = R[13];
                            for (int i = 0; i < 8; i++) if ((op >> i & 1) != 0) { R[i] = R32(a); a += 4; }
                            if ((op & 0x100) != 0) { next = R32(a) & ~1u; a += 4; }
                            R[13] = a;
                        }
                    }
                    else throw Bad(op, pc);
                    break;
                case 24: { uint a = R[r8]; for (int i = 0; i < 8; i++) if ((op >> i & 1) != 0) { W32(a, R[i]); a += 4; } R[r8] = a; break; }
                case 25:
                    {
                        uint a = R[r8];
                        for (int i = 0; i < 8; i++) if ((op >> i & 1) != 0) { R[i] = R32(a); a += 4; }
                        if ((op >> r8 & 1) == 0) R[r8] = a;
                        break;
                    }
                case 26: case 27:
                    {
                        int c = (int)(op >> 8 & 15);
                        if (c == 15) { R[15] = next; Swi((int)i8); return; }
                        if (c == 14) throw Bad(op, pc);
                        if (Cond(c)) next = (uint)(pc + 4 + (sbyte)i8 * 2);
                        break;
                    }
                case 28: next = (uint)(pc + 4 + ((int)(op << 21) >> 20)); break;
                case 30: R[14] = (uint)(pc + 4 + ((int)(op << 21) >> 9)); break;
                case 31: { uint t = R[14] + (op & 0x7FF) * 2; R[14] = (pc + 2) | 1; next = t & ~1u; break; }
                default: throw Bad(op, pc);
            }
            R[15] = next;
        }
        static GbaException Bad(uint op, uint pc) { return new GbaException("Instrução inválida " + op.ToString("X") + " em " + pc.ToString("X8")); }

        void ThumbAlu(int op, int d, uint s)
        {
            uint a = R[d]; bool c = C;
            switch (op)
            {
                case 0: R[d] = NZ(a & s); break;
                case 1: R[d] = NZ(a ^ s); break;
                case 2: R[d] = NZ(Shift(0, a, (int)(s & 255), false, ref c)); C = c; break;
                case 3: R[d] = NZ(Shift(1, a, (int)(s & 255), false, ref c)); C = c; break;
                case 4: R[d] = NZ(Shift(2, a, (int)(s & 255), false, ref c)); C = c; break;
                case 5: R[d] = Add(a, s, C ? 1u : 0); break;
                case 6: R[d] = Add(a, ~s, C ? 1u : 0); break;
                case 7: R[d] = NZ(Shift(3, a, (int)(s & 255), false, ref c)); C = c; break;
                case 8: NZ(a & s); break;
                case 9: R[d] = Sub(0, s); break;
                case 10: Sub(a, s); break;
                case 11: Add(a, s, 0); break;
                case 12: R[d] = NZ(a | s); break;
                case 13: R[d] = NZ(a * s); break;
                case 14: R[d] = NZ(a & ~s); break;
                default: R[d] = NZ(~s); break;
            }
        }

        void SetPc(uint v) { R[15] = v; branched = true; }
        void Arm(uint pc)
        {
            uint op = R32(pc);
            if (op >> 28 != 14 && !Cond((int)(op >> 28))) { R[15] = pc + 4; return; }
            branched = false;
            R[15] = pc + 8;
            int rn = (int)(op >> 16 & 15), rd = (int)(op >> 12 & 15), rm = (int)(op & 15), rs = (int)(op >> 8 & 15);
            if ((op & 0x0FFFFFF0) == 0x012FFF10) { uint v = R[rm]; T = (v & 1) != 0; SetPc(T ? v & ~1u : v & ~3u); }
            else if ((op & 0x0E000000) == 0x0A000000)
            {
                if ((op & 0x01000000) != 0) R[14] = pc + 4;
                SetPc((uint)(pc + 8 + ((int)(op << 8) >> 6)));
            }
            else if ((op & 0x0F000000) == 0x0F000000) { R[15] = pc + 4; Swi((int)(op >> 16 & 255)); return; }
            else if ((op & 0x0FC000F0) == 0x00000090)
            {
                uint r = R[rm] * R[rs]; if ((op & 0x200000) != 0) r += R[rd];
                R[rn] = r; if ((op & 0x100000) != 0) NZ(r);
            }
            else if ((op & 0x0F8000F0) == 0x00800090)
            {
                ulong r = (op & 0x400000) != 0 ? (ulong)((long)(int)R[rm] * (int)R[rs]) : (ulong)R[rm] * R[rs];
                if ((op & 0x200000) != 0) r += (ulong)R[rn] << 32 | R[rd];
                R[rd] = (uint)r; R[rn] = (uint)(r >> 32);
                if ((op & 0x100000) != 0) { N = r >> 63 != 0; Z = r == 0; }
            }
            else if ((op & 0x0FB00FF0) == 0x01000090)
            {
                uint a = R[rn], v;
                if ((op & 0x400000) != 0) { v = R8(a); W8(a, (byte)R[rm]); } else { v = LoadRot(a); W32(a, R[rm]); }
                R[rd] = v;
            }
            else if ((op & 0x0E000090) == 0x00000090) ArmHalf(op, rn, rd, rm);
            else if ((op & 0x0C000000) == 0) ArmData(op, rn, rd, rm, rs);
            else if ((op & 0x0C000000) == 0x04000000) ArmLdr(op, rn, rd, rm);
            else if ((op & 0x0E000000) == 0x08000000) ArmLdm(op, rn);
            else throw Bad(op, pc);
            if (!branched) R[15] = pc + 4;
        }
        void ArmHalf(uint op, int rn, int rd, int rm)
        {
            uint off = (op & 0x400000) != 0 ? (op >> 4 & 0xF0) | (op & 15) : R[rm];
            bool pre = (op & 0x1000000) != 0; uint b = R[rn], t = (op & 0x800000) != 0 ? b + off : b - off, a = pre ? t : b;
            uint val = R[rd];
            if ((op & 0x100000) == 0) { W16(a, (ushort)val); if (!pre || (op & 0x200000) != 0) R[rn] = t; return; }
            if (!pre || (op & 0x200000) != 0) R[rn] = t;
            switch (op >> 5 & 3) { case 1: val = R16(a); break; case 2: val = (uint)(sbyte)R8(a); break; default: val = (uint)(short)R16(a); break; }
            if (rd == 15) SetPc(val & ~3u); else R[rd] = val;
        }
        void ArmData(uint op, int rn, int rd, int rm, int rs)
        {
            int o = (int)(op >> 21 & 15); bool s = (op & 0x100000) != 0, c = C; uint b, a = R[rn];
            if (!s && o >= 8 && o <= 11)
            {
                bool useSpsr = (op & 0x400000) != 0;
                if ((op & 0x200000) == 0) { R[rd] = useSpsr ? spsr : Cpsr; return; }
                uint v = (op & 0x2000000) != 0 ? Ror(op & 255, (int)(op >> 7 & 30)) : R[rm], mask = 0;
                if ((op & 0x10000) != 0) mask |= 0xFF; if ((op & 0x80000) != 0) mask |= 0xFF000000;
                if (useSpsr) spsr = (spsr & ~mask) | (v & mask);
                else { bool t = T; Cpsr = (Cpsr & ~mask) | (v & mask); T = t; }
                return;
            }
            if ((op & 0x2000000) != 0) { int r = (int)(op >> 7 & 30); b = Ror(op & 255, r); if (r != 0) c = b >> 31 != 0; }
            else if ((op & 0x10) != 0)
            {
                uint v = R[rm] + (rm == 15 ? 4u : 0); if (rn == 15) a += 4;
                b = Shift((int)(op >> 5 & 3), v, (int)(R[rs] & 255), false, ref c);
            }
            else b = Shift((int)(op >> 5 & 3), R[rm], (int)(op >> 7 & 31), true, ref c);
            bool n0 = N, z0 = Z, c0 = C, v0 = V; uint res = 0; bool write = true, logic = false;
            switch (o)
            {
                case 0: res = a & b; logic = true; break;
                case 1: res = a ^ b; logic = true; break;
                case 2: res = Sub(a, b); break;
                case 3: res = Sub(b, a); break;
                case 4: res = Add(a, b, 0); break;
                case 5: res = Add(a, b, c0 ? 1u : 0); break;
                case 6: res = Add(a, ~b, c0 ? 1u : 0); break;
                case 7: res = Add(b, ~a, c0 ? 1u : 0); break;
                case 8: res = a & b; logic = true; write = false; break;
                case 9: res = a ^ b; logic = true; write = false; break;
                case 10: Sub(a, b); write = false; break;
                case 11: Add(a, b, 0); write = false; break;
                case 12: res = a | b; logic = true; break;
                case 13: res = b; logic = true; break;
                case 14: res = a & ~b; logic = true; break;
                default: res = ~b; logic = true; break;
            }
            if (!s) { N = n0; Z = z0; C = c0; V = v0; }
            else if (logic) { NZ(res); C = c; }
            if (!write) return;
            if (rd == 15) { if (s) Cpsr = spsr; SetPc(res & (T ? ~1u : ~3u)); } else R[rd] = res;
        }
        static uint Ror(uint v, int n) { return n == 0 ? v : (v >> n) | (v << (32 - n)); }
        void ArmLdr(uint op, int rn, int rd, int rm)
        {
            bool dummy = false;
            uint off = (op & 0x2000000) != 0 ? Shift((int)(op >> 5 & 3), R[rm], (int)(op >> 7 & 31), true, ref dummy) : op & 0xFFF;
            bool pre = (op & 0x1000000) != 0; uint b = R[rn], t = (op & 0x800000) != 0 ? b + off : b - off, a = pre ? t : b;
            bool wb = !pre || (op & 0x200000) != 0, by = (op & 0x400000) != 0;
            if ((op & 0x100000) == 0)
            {
                uint v = R[rd] + (rd == 15 ? 4u : 0);
                if (by) W8(a, (byte)v); else W32(a, v);
                if (wb) R[rn] = t; return;
            }
            if (wb) R[rn] = t;
            uint x = by ? R8(a) : LoadRot(a);
            if (rd == 15) SetPc(x & ~3u); else R[rd] = x;
        }
        void ArmLdm(uint op, int rn)
        {
            bool pre = (op & 0x1000000) != 0, up = (op & 0x800000) != 0, wb = (op & 0x200000) != 0, ld = (op & 0x100000) != 0;
            bool user = (op & 0x400000) != 0; uint n = 0;
            for (int i = 0; i < 16; i++) if ((op >> i & 1) != 0) n += 4;
            uint b = R[rn], a = up ? b : b - n, end = up ? b + n : b - n;
            if (pre == up) a += 4;
            int m0 = mode; bool bankSwap = user && !(ld && (op & 0x8000) != 0);
            if (bankSwap) SwitchMode(0x1F);
            if (ld && wb && !bankSwap) R[rn] = end;
            for (int i = 0; i < 16; i++)
            {
                if ((op >> i & 1) == 0) continue;
                if (!ld) W32(a, R[i] + (i == 15 ? 4u : 0));
                else if (i == 15) { uint v = R32(a); if (user) Cpsr = spsr; SetPc(v & (T ? ~1u : ~3u)); }
                else R[i] = R32(a);
                a += 4;
            }
            if (bankSwap) SwitchMode(m0);
            if (wb && (!ld || bankSwap)) R[rn] = end;
        }

        // ---------- BIOS ----------
        void Swi(int n)
        {
            switch (n)
            {
                case 0: R[15] = 0x08000000; T = false; SwitchMode(0x1F); irqOff = false; Array.Clear(Iwram, 0x7E00, 0x200); break;
                case 1:
                    if ((R[0] & 1) != 0) Array.Clear(Ewram, 0, Ewram.Length);
                    if ((R[0] & 2) != 0) Array.Clear(Iwram, 0, 0x7E00);
                    if ((R[0] & 4) != 0) Array.Clear(Pal, 0, Pal.Length);
                    if ((R[0] & 8) != 0) Array.Clear(Vram, 0, Vram.Length);
                    if ((R[0] & 16) != 0) Array.Clear(Oam, 0, Oam.Length);
                    break;
                case 2: case 3: halted = true; break;
                case 4: case 5: Io[0x208] = 1; halted = true; break;
                case 6: case 7:
                    {
                        int a = (int)R[n == 6 ? 0 : 1], b = (int)R[n == 6 ? 1 : 0];
                        if (b == 0) throw new GbaException("Divisão por zero na ROM");
                        long q = (long)a / b;
                        R[0] = (uint)q; R[1] = (uint)((long)a % b); R[3] = (uint)Math.Abs(q); break;
                    }
                case 8: R[0] = (uint)Math.Sqrt(R[0]); break;
                case 11: case 12:
                    {
                        uint s = R[0], d = R[1]; int c = (int)(R[2] & 0x1FFFFF); bool fill = (R[2] & 0x1000000) != 0;
                        bool w = n == 12 || (R[2] & 0x4000000) != 0; if (n == 12) c = (c + 7) & ~7;
                        for (int i = 0; i < c; i++)
                        {
                            if (w) { W32(d, R32(s)); d += 4; if (!fill) s += 4; }
                            else { W16(d, R16(s)); d += 2; if (!fill) s += 2; }
                        }
                        break;
                    }
                case 15:
                    {
                        uint s = R[0], d = R[1], st = R[3];
                        for (uint i = 0; i < R[2]; i++, s += 8)
                        {
                            double sx = (short)R16(s) / 256.0, sy = (short)R16(s + 2) / 256.0, th = (R16(s + 4) >> 8) / 128.0 * Math.PI;
                            double co = Math.Cos(th), si = Math.Sin(th);
                            W16(d, (ushort)(short)(sx * co * 256)); d += st; W16(d, (ushort)(short)(-sx * si * 256)); d += st;
                            W16(d, (ushort)(short)(sy * si * 256)); d += st; W16(d, (ushort)(short)(sy * co * 256)); d += st;
                        }
                        break;
                    }
                case 17: case 18: Write(R[1], Lz77(R[0])); break;
                case 19: Write(R[1], Huffman(R[0])); break;
                case 20: case 21: Write(R[1], RunLength(R[0])); break;
                case 25: break;
                default: throw new GbaException("Chamada de BIOS não suportada: " + n);
            }
        }
        void Write(uint d, byte[] b)
        {
            for (int i = 0; i + 1 < b.Length; i += 2) W16(d + (uint)i, (ushort)(b[i] | b[i + 1] << 8));
            if (b.Length % 2 != 0) W8(d + (uint)b.Length - 1, b[b.Length - 1]);
        }
        byte[] Lz77(uint s)
        {
            var o = new byte[R32(s) >> 8]; s += 4; int p = 0;
            while (p < o.Length)
            {
                int f = R8(s++);
                for (int i = 0; i < 8 && p < o.Length; i++, f <<= 1)
                {
                    if ((f & 0x80) == 0) { o[p++] = R8(s++); continue; }
                    int a = R8(s++), b = R8(s++), len = (a >> 4) + 3, dist = ((a & 15) << 8 | b) + 1;
                    while (len-- > 0 && p < o.Length) { o[p] = p >= dist ? o[p - dist] : (byte)0; p++; }
                }
            }
            return o;
        }
        byte[] RunLength(uint s)
        {
            var o = new byte[R32(s) >> 8]; s += 4; int p = 0;
            while (p < o.Length)
            {
                int f = R8(s++), len = (f & 0x7F) + ((f & 0x80) != 0 ? 3 : 1); byte v = 0;
                if ((f & 0x80) != 0) v = R8(s++);
                while (len-- > 0 && p < o.Length) o[p++] = (f & 0x80) != 0 ? v : R8(s++);
            }
            return o;
        }
        byte[] Huffman(uint s)
        {
            uint h = R32(s); int bits = (int)(h & 15); var o = new byte[(h >> 8) + 3 & ~3u];
            uint tree = s + 5, data = s + 4 + (uint)(R8(s + 4) + 1) * 2, node = tree, acc = 0; int p = 0, got = 0;
            while (p < o.Length)
            {
                uint w = R32(data); data += 4;
                for (int i = 31; i >= 0 && p < o.Length; i--)
                {
                    uint bit = w >> i & 1; byte nd = R8(node); bool leaf = (nd & (bit != 0 ? 0x40 : 0x80)) != 0;
                    node = (node & ~1u) + (uint)(nd & 0x3F) * 2 + 2 + bit;
                    if (!leaf) continue;
                    acc |= (uint)R8(node) << got; got += bits; node = tree;
                    if (got == 32) { BitConverter.GetBytes(acc).CopyTo(o, p); p += 4; acc = 0; got = 0; }
                }
            }
            return o;
        }
    }
}
