// Transplante: traz fases, sprites, entradas, nomes, mensagens, gráficos e cores de um hack de Super Mario World (SNES) feito no Lunar Magic.
// O código ASM do hack nunca é trazido: o GBA tem outro processador. O que não couber no jogo vai para o relatório.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Sma2Editor
{
    /// ROM do SNES, só para leitura. Endereços no formato do SNES (banco e endereço).
    public sealed class SnesRom
    {
        readonly byte[] d; readonly bool sa1;
        public SnesRom(byte[] file)
        {
            int head = file.Length % 1024; d = head == 0 ? file : file.Skip(head).ToArray();
            sa1 = d.Length > 0x7FD5 && (d[0x7FD5] & 15) == 3;
            var bad = new InvalidDataException(Lang.T("Este arquivo não é uma ROM de Super Mario World (SNES, versão USA) nem um hack dela."));
            if (d.Length < 0x80000) throw bad;
            // trechos do carregador de fases que o Lunar Magic não muda
            foreach (var s in new[] { new[] { 0x05D90D, 0xB9, 0x00, 0xF0 }, new[] { 0x05D96B, 0xBF, 0x50, 0xD7, 0x05 } })
                for (int i = 1; i < s.Length; i++) if (B(s[0] + i - 1) != s[i]) throw bad;
        }
        internal bool Sa1 { get { return sa1; } }
        internal byte[] All { get { return d; } }
        internal int Raw(int p) { return d[p]; }
        internal int Find(string text) { var k = text.Select(c => (byte)c).ToArray(); for (int i = 0; i + k.Length <= d.Length; i++) { int j = 0; while (j < k.Length && d[i + j] == k[j]) j++; if (j == k.Length) return i; } return -1; }
        int At(int a)
        {
            int bank = a >> 16 & 255, o = a & 0xFFFF, p;
            if (sa1) p = bank >= 0xC0 ? (bank - 0xC0) * 0x10000 + o + (d.Length > 0x400000 ? 0x400000 : 0) : (bank >= 0x80 ? bank - 0x40 : bank) * 0x8000 + (o & 0x7FFF);
            else p = (bank & 0x7F) * 0x8000 + (o & 0x7FFF) + (d.Length > 0x400000 && bank < 0x80 ? 0x400000 : 0);
            if (p >= d.Length) throw new InvalidDataException(Lang.T("O hack aponta para fora do arquivo."));
            return p;
        }
        public int B(int a) { return d[At(a)]; }
        public int W(int a) { return B(a) | B(a + 1) << 8; }
        public int L(int a) { return W(a) | B(a + 2) << 16; }
        public byte[] Bytes(int a, int n) { int p = At(a); if (p + n > d.Length) throw new InvalidDataException(Lang.T("O hack aponta para fora do arquivo.")); var r = new byte[n]; Array.Copy(d, p, r, 0, n); return r; }
        public static bool Real(int pointer) { return pointer != 0 && pointer != 0xFFFFFF; }

        /// Descompacta gráficos (LC_LZ2 ou LC_LZ3). null = não é esse formato.
        public byte[] Unpack(int a, bool lz3)
        {
            var o = new List<byte>();
            try
            {
                for (int p = At(a); d[p] != 0xFF; )
                {
                    int c = d[p++], k = c >> 5, n = (c & 31) + 1;
                    if (k == 7) { k = c >> 2 & 7; n = ((c & 3) << 8 | d[p++]) + 1; }
                    if (k == 0) while (n-- > 0) o.Add(d[p++]);
                    else if (k == 1) { while (n-- > 0) o.Add(d[p]); p++; }
                    else if (k == 2) { for (int i = 0; i < n; i++) o.Add(d[p + (i & 1)]); p += 2; }
                    else if (k == 3) { for (int i = 0; i < n; i++) o.Add((byte)(lz3 ? 0 : d[p] + i)); if (!lz3) p++; }
                    else
                    {
                        int s; if (lz3 && d[p] >= 0x80) s = o.Count - (d[p++] & 0x7F) - 1; else { s = d[p] << 8 | d[p + 1]; p += 2; }
                        for (int i = 0; i < n; i++)
                        {
                            int v = o[lz3 && k == 6 ? s - i : s + i];
                            if (lz3 && k == 5) { int r = 0; for (int b = 0; b < 8; b++) r |= (v >> b & 1) << 7 - b; v = r; }
                            o.Add((byte)v);
                        }
                    }
                    if (o.Count > 0x8000) return null;
                }
            }
            catch (ArgumentOutOfRangeException) { return null; }
            catch (IndexOutOfRangeException) { return null; }
            return o.ToArray();
        }
    }

    public sealed class Transplant
    {
        const int DirectHook = 0x1806C, BlocksHook = 0xF5DA, ScrollHook = 0x257E4, MessageHook = 0x98B8, EndHook = 0xC204, StateTable = 0x440, LoadState = 0x22;
        const int GfxTable = 0xD5780, SpriteLists = 0xD56A0, SceneLists = 0xD5714, SharedColors = 0xD5964 - 0x30B0;
        const int Files = 0x32, Vram = 0x06000000, PalBuffer = 0x02012C00, Air = 0x25;
        // Blocos do jogo que se comportam igual ao ar, ao sólido comum e ao chão que se atravessa por baixo, medidos no emulador nos 15 tilesets: emprestam o número a blocos customizados.
        static readonly int[] AirPool = Enumerable.Range(0x73, 0x79).Concat(Enumerable.Range(0x3F, 0x2B)).ToArray(), SolidPool = Enumerable.Range(0x140, 0x19).Concat(Enumerable.Range(0x15C, 0xA)).Concat(Enumerable.Range(0x13B, 4)).ToArray(), LedgePool = Enumerable.Range(0x100, 0x11).ToArray();
        // Arquivos que o SMA2 reorganizou: não dá para trocar tile por tile.
        static readonly HashSet<int> Moved = new HashSet<int> { 0x03, 0x12, 0x24, 0x26, 0x27, 0x28, 0x29, 0x2A, 0x2B, 0x2F, 0x30, 0x31 };

        readonly RomFile rom; readonly SnesRom hack; readonly byte[] prints = Convert.FromBase64String(SnesPrints.Data);
        readonly List<byte> bulk = new List<byte>(); readonly List<int> fixups = new List<int>();     // dados novos; fixups = onde há ponteiros para dentro deles
        readonly Dictionary<int, int> artAt = new Dictionary<int, int>();
        readonly Dictionary<int, byte[]> unpacked = new Dictionary<int, byte[]>();
        readonly SortedDictionary<string, int> missing = new SortedDictionary<string, int>(StringComparer.Ordinal);
        readonly List<string> failed = new List<string>();
        readonly HashSet<int> spriteFiles = new HashSet<int>(), partial = new HashSet<int>(), lifted = new HashSet<int>();     // partial = arquivos com mudanças que não cabem no do GBA; lifted = o GBA guarda tiles na metade de cima da paleta
        LevelRenderer view; int blockTable, copyTable, layer3Table;
        public int Levels, Layers3, Tiles, Frames, Colors, NamesDone, MessagesDone; public readonly List<int> Changed = new List<int>();

        Transplant(RomFile rom, byte[] file) { this.rom = rom; hack = new SnesRom(file); }

        /// Traz tudo para rom (em memória) e devolve o relatório. Se falhar no meio, a ROM volta a ser o que era.
        public static List<string> Run(RomFile rom, byte[] file, Action<int> progress)
        {
            var keep = (byte[])rom.Data.Clone();
            try { var t = new Transplant(rom, file); t.All(progress ?? (p => { })); return t.Report(); }
            catch { rom.Data = keep; throw; }
        }

        // ---------- impressões digitais ----------
        static uint Fnv(IEnumerable<byte> b) { uint h = 0x811C9DC5; foreach (byte v in b) h = (h ^ v) * 0x01000193; return h; }
        static int Hash(IEnumerable<byte> b) { uint h = Fnv(b); return (int)((h >> 16 ^ h) & 0xFFFF); }
        int Print(int index) { return prints[2048 + index * 2] | prints[2049 + index * 2] << 8; }
        const int GfxPrint = 512, ColorPrint = GfxPrint + Files * 128, NamePrint = ColorPrint + 824, MessagePrint = NamePrint + 96, BlockPrint = MessagePrint + 192, PicturePrint = BlockPrint + 544, StubPrint = PicturePrint + 18, SameTiles = 2048 + (StubPrint + 1) * 2;

        void Miss(string what, int n) { int v; if (n > 0) { missing.TryGetValue(what, out v); missing[what] = v + n; } }

        // ---------- leitura das fases do hack ----------
        sealed class Look { public int Acts; public ushort[] Words; }      // Words null = aparência do próprio bloco do jogo
        sealed class Work { public Level Lv; public List<LevelObject> Exits = new List<LevelObject>(); public Dictionary<int, Look> Looks = new Dictionary<int, Look>(); public int Top; public Layer3 Three; public List<int[]> Coded = new List<int[]>(), Own = new List<int[]>(), Conds = new List<int[]>(); }          // Top = primeira linha trazida, em fases mais altas que as do GBA

        int Item(int p, out int length)        // número do item e tamanho em bytes, com os objetos do Lunar Magic
        {
            int a = hack.B(p), b = hack.B(p + 1), c = hack.B(p + 2), num = (a & 0x60) >> 1 | b >> 4;
            length = num == 0 ? c == 0 ? 4 : c == 2 ? 5 : 3 : num == 0x22 || num == 0x23 ? 4 : num == 0x27 || num == 0x29 ? new[] { 5, 5, 6, 7 }[hack.B(p + 3) >> 6] : num == 0x2D ? 5 : 3;
            return num;
        }
        byte[] Stream(int p)
        {
            int e = p + 5, n; while (hack.B(e) != 0xFF) { Item(e, out n); e += n; if (e - p > 0x7000) throw new InvalidDataException(Lang.T("Dados da fase corrompidos (sem marca de fim).")); }
            return hack.Bytes(p, e + 1 - p);
        }
        int SpritePointer(int n) { int bank = hack.B(0x0EF100 + n); return (bank == 0xFF ? 7 : bank) << 16 | hack.W(0x05EC00 + n * 2); }
        int SpriteSize(int extra, int id) { int t = hack.L(0x0EF30C); return hack.B(0x0EF30F) == 0x42 && SnesRom.Real(t) ? Math.Max(3, hack.B(t + extra * 256 + id)) : 3; }
        bool Bypass(int n) { int t = hack.L(0x0FF7FF); return SnesRom.Real(t) && hack.B(0x0FF7F0) == 0x08 && (hack.B(t + n * 32 + 1) & 0x80) != 0; }
        int Palette(int n) { int p = hack.B(0x0EF570) == 0xC2 ? hack.L(0x0EF600 + n * 3) : 0; return SnesRom.Real(p) ? p : 0; }

        bool IsChanged(int n)
        {
            if (Bypass(n) || Palette(n) != 0) return true;
            var first = Stream(hack.L(0x05E000 + n * 3)); int back = hack.L(0x05E600 + n * 3), p = SpritePointer(n), e = p + 1; var all = new List<byte>(first);
            if (hack.B(e) == 0xFF && Hash(first) == Print(StubPrint)) return false;         // fase vazia do jogo original
            if (HasPicture(n)) { int id = KnownPicture(n, false); if (id < 0) return true; all.Add((byte)Pictures[id]); all.Add((byte)(Pictures[id] >> 8)); } else all.AddRange(Stream(back));
            while (hack.B(e) != 0xFF) e += SpriteSize(hack.B(e) >> 2 & 3, hack.B(e + 2));
            var sprites = hack.Bytes(p, e + 1 - p); sprites[0] &= 0xC0;                          // o Lunar Magic 3 troca a memória de sprites de todas as fases
            all.AddRange(sprites); foreach (int t in new[] { 0x05F000, 0x05F200, 0x05F400, 0x05F600 }) all.Add((byte)hack.B(t + n));
            return Fnv(all) != BitConverter.ToUInt32(prints, n * 4);
        }
        /// O Lunar Magic 3 marca com 20 o formato novo da lista e com 8 a memória de sprites automática (0 no jogo original).
        static byte SpriteHeader(int h) { h &= 0xDF; return (byte)((h & 31) == 8 ? h & 0xE0 : h); }

        // O Lunar Magic guarda por fase um byte com o formato da imagem de fundo: 8 = o do jogo original, 6 = o dele. Bits 4-7: página ou banco de blocos.
        int PictureFlags(int n) { return hack.B(0x0EF300) == 0x8B && hack.L(0x05E600 + n * 3) >> 16 != 0xFF ? hack.B(0x0EF310 + n) : 0; }
        bool HasPicture(int n) { int f = PictureFlags(n); return hack.L(0x05E600 + n * 3) >> 16 == 0xFF || f != 0xFF && ((f & 8) != 0 || (f & 0xE) == 6 && !Level.ModeHasObjects2(hack.B(hack.L(0x05E000 + n * 3) + 1) & 31)); }
        int PictureTable(int n) { int f = PictureFlags(n); return (f & 8) != 0 ? hack.L(0x0EFD50) : hack.L(0x0EFD50 + (f >> 4) * 3); }
        List<byte> PictureBytes(int n)
        {
            int p = hack.L(0x05E600 + n * 3); var raw = new List<byte>();
            while (raw.Count < 0x800 && !(hack.B(p) == 0xFF && hack.B(p + 1) == 0xFF)) { int c = hack.B(p++), k = (c & 127) + 1; if (c >= 128) { while (k-- > 0) raw.Add((byte)hack.B(p)); p++; } else while (k-- > 0) raw.Add((byte)hack.B(p++)); }
            return raw;
        }
        /// Número, no SMA2, da imagem de fundo da fase; -1 = imagem do hack.
        int KnownPicture(int n, bool blocks = true)
        {
            int back = hack.L(0x05E600 + n * 3); if (back >> 16 == 0xFF) return Array.IndexOf(Pictures, back & 0xFFFF);
            if ((PictureFlags(n) & 8) == 0) return -1;
            var raw = PictureBytes(n); int table = PictureTable(n), page = (PictureFlags(n) & 0x10) << 4;
            if (blocks && table != 0x0D9100)        // o hack mudou os blocos de fundo: a imagem só é a do jogo se os que ela usa ficaram iguais
                foreach (int tile in raw.Distinct()) for (int q = 0; q < 4; q++) if (!SnesRom.Real(table) || Entry(hack.W((table & 0xFF0000) | (table + (tile | page) * 8 + q * 2 & 0xFFFF))) != BitConverter.ToUInt16(rom.Data, 0xE0B58 + (tile | page) * 8 + q * 2)) return -1;
            int h = Hash(raw.Take(864)); for (int i = 0; i < Pictures.Length; i++) if (Pictures[i] > 0 && Print(PicturePrint + i) == h) return i;
            return -1;
        }

        Func<int, bool> coded; int codeTable = -1; bool sprites; public int Coded, Owned, Conditional;
        bool HasCode(int tile) { return coded != null && coded(tile); }
        Look LookOf(int tile)
        {
            int acts = tile;
            if (hack.B(0x06F623) == 0xBF)
                for (int guard = 0; acts >= 0x200; guard++)
                {
                    if (guard == 32) { acts = Air; break; }
                    int table = acts < 0x4000 ? hack.L(0x06F624) : hack.B(0x06F639) == 0xBF ? hack.L(0x06F63A) : 0; if (!SnesRom.Real(table)) { acts = Air; break; }
                    acts = hack.W((table & 0xFF0000) | (table + acts * 2 & 0xFFFF));
                }
            if (tile < 0x200) return new Look { Acts = tile };
            int def = Definition(tile); var words = new ushort[4];
            if (def == 0) return new Look { Acts = acts };
            for (int i = 0; i < 4; i++) words[i] = (ushort)hack.W(def + i * 2);
            return new Look { Acts = acts, Words = words };
        }
        /// Onde o hack guarda o desenho de um bloco 16x16 da frente (200-7FFF). A tabela fica dentro do código do Lunar Magic.
        int Definition(int tile)
        {
            if (hack.W(0x06F540) != 0x00C9) return 0;
            int code = tile < 0x1000 ? 0x06F552 : tile < 0x2000 ? 0x06F55B : tile < 0x3000 ? 0x06F566 : tile < 0x4000 ? 0x06F56F : tile < 0x5000 ? 0x06F593 : tile < 0x6000 ? 0x06F59C : tile < 0x7000 ? 0x06F5A7 : 0x06F5B0;
            if (hack.B(code) != 0x69 || hack.B(code + 3) != 0xA0) return 0;
            int bank = hack.B(code + 5); if (bank == 0) return 0;
            int carry = tile >= 0x2000 && tile < 0x4000 || tile >= 0x6000 ? 1 : 0;       // o ADC soma o bit que sobrou do deslocamento
            return bank << 16 | (tile * 8 + hack.W(code + 1) + carry & 0xFFFF);
        }

        List<LevelObject> Objects(int p, bool vertical, Work w, bool exits)
        {
            var list = new List<LevelObject>(); int screen = 0, high = 0; p += 5;
            for (int n; hack.B(p) != 0xFF; p += n)
            {
                int num = Item(p, out n), a = hack.B(p), b = hack.B(p + 1), c = hack.B(p + 2), x = b & 15, y = a & 31;
                if (num == 0 && (c == 0 || c == 2))
                {
                    if ((a & 0x80) != 0) screen++;
                    if (exits) w.Exits.Add(new LevelObject { Exit = true, Screen = a & 31, ExitFlags = b & 15, ExitDest = n == 4 ? hack.B(p + 3) : hack.W(p + 3) }); continue;
                }
                if ((a & 0x80) != 0) screen++;
                if (num == 0 && c == 1) { screen = a & 31; high = b & 15; continue; }
                if (!vertical) y += high * 32 - w.Top;
                bool direct = num == 0x22 || num == 0x23 || num == 0x27 || num == 0x29;
                if (screen >= Level.MaxScreens || !vertical && (y > 26 || y < 0 && (!direct || y + (c >> 4) < 0))) { Miss("Blocos fora do tamanho de fase que o GBA aceita: {0}.", 1); continue; }
                if (num == 0 && (c < 0x10 || c >= 0x98) || num == 0x2D) { Miss("Objetos customizados (dependem de ASM): {0}.", 1); continue; }
                if (num >= 0x22 && num < 0x2E && !direct) continue;                       // música e gráficos escolhidos por objeto
                if (!direct) { list.Add(new LevelObject { Screen = screen, X = x, Y = y, Num = num, Size = c }); continue; }

                int flag = -1, wide = (c & 15) + 1, tall = (c >> 4) + 1, d = hack.B(p + 3), tile, pw = 1, ph = 1;
                if (num < 0x24) tile = (num - 0x22) << 8 | d;
                else
                {
                    tile = (d & 63 | (num == 0x29 ? 64 : 0)) << 8 | hack.B(p + 4); int kind = d >> 6;
                    if (kind == 1) { pw = wide; ph = tall; }
                    else if (kind >= 2) { int q = hack.B(p + 5); pw = (q & 15) + 1; ph = (q >> 4) + 1; }
                    if (kind == 3 && hack.B(p + 6) < 0x80 && exits && codeTable >= 0) { flag = hack.B(p + 6); Conditional++; }
                    else if (kind == 3 && hack.B(p + 6) < 0x80) { Miss("Blocos condicionais (dependem de ASM): {0}.", 1); continue; }
                }
                if (!vertical) tall = Math.Min(tall, 27 - y);
                // um retângulo por trecho de blocos iguais
                for (int r = Math.Max(0, vertical ? 0 : -y); r < tall; r += pw == 1 && ph == 1 ? tall : 1)
                    for (int k = 0; k < wide; )
                    {
                        int t = tile + k % pw + r % ph * 16, run = 1; while (k + run < wide && pw == 1) run++;
                        var o = new LevelObject { Flag = flag, Num = 0x25, Tile = t, Size = run - 1 | (pw == 1 && ph == 1 ? tall - r - 1 : 0) << 4, Screen = screen, X = x, Y = Math.Max(0, y) };
                        if (vertical) { var cell = Level.CellOf(o, true); cell.X += k; cell.Y += r; if (cell.X < 32 && cell.Y >> 4 < Level.MaxScreens) { Level.Place(o, cell, true); list.Add(o); } }
                        else { o.X = (x + k) & 15; o.Screen = screen + (x + k >> 4); o.Y = y + r; if (o.Screen < Level.MaxScreens) list.Add(o); }
                        if (!w.Looks.ContainsKey(t)) w.Looks[t] = LookOf(t);
                        k += run;
                    }
            }
            return list;
        }

        /// No GBA a fase horizontal tem 27 linhas. Em fases mais altas, escolhe as 27 com mais blocos entre as que incluem a entrada.
        int TopRow(int p, int entrance)
        {
            var rows = new int[600]; int n, high = 0, last = 0;
            for (p += 5; hack.B(p) != 0xFF; p += n)
            {
                int num = Item(p, out n), c = hack.B(p + 2), y = hack.B(p) & 31; if (num == 0 && c == 1) high = hack.B(p + 1) & 15; if (num == 0 && c < 0x10) continue;
                for (int k = 0; k <= (num == 0 ? 0 : c >> 4); k++) { rows[high * 32 + y + k]++; last = Math.Max(last, high * 32 + y + k); }
            }
            if (last < 27 && entrance < 27) return 0;
            return Enumerable.Range(0, entrance + 1).Where(t => t + 24 >= entrance).OrderByDescending(t => rows.Skip(t).Take(27).Sum()).First();
        }
        readonly Dictionary<int, int> tops = new Dictionary<int, int>();

        Work ReadLevel(int n)
        {
            var old = rom.Read(n); var lv = old.Clone(); int p = hack.L(0x05E000 + n * 3); var h = hack.Bytes(p, 5); var w = new Work { Lv = lv };
            bool sameTileset = (old.Header[4] & 15) == (h[4] & 15);
            lv.Header = new[] { h[0], (byte)((h[4] >> 4 & 3) << 5 | h[1] & 31), (byte)(h[2] & 0x7F), h[3], (byte)(h[4] & 0xCF), (byte)(h[1] >> 5 << 4), (byte)0 };
            if (sameTileset) { lv.Header[1] |= (byte)(old.Header[1] & 0x80); lv.Header[4] |= (byte)(old.Header[4] & 0x30); lv.Header[5] |= (byte)(old.Header[5] & 15); lv.Header[6] = old.Header[6]; }     // camada 3
            int f0 = hack.B(0x05F000 + n), f2 = hack.B(0x05F200 + n), f4 = hack.B(0x05F400 + n), f6 = hack.B(0x05F600 + n);
            lv.Main = new[] { (byte)f0, (byte)f2, (byte)(f4 & 0xF0 | f4 & 3), (byte)(f4 >> 2 & 3), (byte)f6 };
            rom.SetMode(lv, h[1] & 31); bool vertical = (rom.Data[0xD9604 + (h[1] & 31)] & 1) != 0;
            if (vertical) lv.Main[4] |= 0x60;                                          // sem estes dois bits o jogo trava ao pôr sprites numa fase vertical
            int de = hack.B(0x05DD00) == 0x2C ? hack.B(0x05DE00 + n) : 0;
            if ((de & 0x20) != 0 && de != 0xFF)                                        // entrada em posição livre: usa a mais próxima que o jogo aceita
            {
                int x = (de & 8) << 4 | (f2 & 7) << 4, y = (f0 & 15) << 4 | (hack.B(0x06FC00 + n) & 63) << 8, s = f6 & 31;
                if (!vertical) { w.Top = TopRow(p, y >> 4); y -= w.Top * 16; tops[n] = w.Top; }
                rom.MoveMain(lv, vertical ? new System.Drawing.Point(x | (de & 16) << 4, y & 255 | s << 8) : new System.Drawing.Point(x | s << 8, y));
            }
            w.Three = ReadLayer3(n, w);
            ReadMain[n] = lv.Main; lv.MidwayLevel = 0; lv.Midway = new[] { lv.Main[0], (byte)(lv.Main[1] & 7), (byte)(f4 & 0xF0 | lv.Main[2] & 15), lv.Main[3] };

            lv.Objects = Objects(p, vertical, w, true);
            int back = hack.L(0x05E600 + n * 3), id;
            if (Level.ModeHasObjects2(lv.Mode))
            {
                lv.Background = Level.ObjectBackground; lv.Header2 = (byte[])lv.Header.Clone(); lv.Objects2 = Objects(back, vertical, w, false);
                if (old.Layer2Pointer == 0) lv.Layer2Pointer = RomFile.BackgroundPointer(0);
            }
            else
            {
                id = Math.Max(0, KnownPicture(n));
                lv.Objects2 = null; lv.Background = (byte)id; lv.Layer2Pointer = RomFile.BackgroundPointer(id);
            }

            int sp = SpritePointer(n); lv.SpriteHeader = SpriteHeader(hack.B(sp)); lv.Sprites = new List<LevelSprite>(); bool news = (hack.B(sp) & 0x20) != 0; int spriteHigh = 0;
            for (sp++; ; )
            {
                int a = hack.B(sp);
                if (a == 0xFF) { if (!news || hack.B(sp + 1) >= 0x80) break; spriteHigh = hack.B(sp + 1); sp += 2; continue; }       // formato novo do Lunar Magic: FF nn é comando
                int b = hack.B(sp + 1), i = hack.B(sp + 2), extra = a >> 2 & 3; sp += SpriteSize(extra, i);
                if (extra >= 2 && i < 0xC0 && sprites)
                {
                    int cy = (a >> 4 | (a & 1) << 4) + spriteHigh * 32 - w.Top, screen = b & 15 | (a & 2) << 3; if (cy < 0 || cy > 31) { Miss("Sprites fora do tamanho de fase que o GBA aceita: {0}.", 1); continue; }
                    // no jogo ele nasce como o sprite 36, que não faz nada; a posição diz qual é o do hack
                    var one = new LevelSprite { Id = 0x36, X = b >> 4, Y = cy, Screen = screen }; lv.Sprites.Add(one); int size = SpriteSize(extra, i), more = 0; for (int k = 0; k < size - 3 && k < 4; k++) more |= hack.B(sp - size + 3 + k) << k * 8;
                    int px = vertical ? one.Y * 16 : one.Screen * 256 + one.X * 16, py = vertical ? one.Screen * 256 + one.X * 16 : one.Y * 16;
                    w.Own.Add(new[] { px, py, i | (8 | (extra & 1) << 2) << 8, more & 0xFFFF, more >> 16 & 0xFFFF }); Owned++; continue;
                }
                if (extra >= 2 || i > 0xF5) { Miss("Sprites customizados (dependem de ASM): {0}.", 1); continue; }
                int y = (a >> 4 | (a & 1) << 4) + spriteHigh * 32 - w.Top; if (y < 0 || y > 31) { Miss("Sprites fora do tamanho de fase que o GBA aceita: {0}.", 1); continue; }
                lv.Sprites.Add(new LevelSprite { Id = i >= 0xC9 ? i + 3 : i, Extra = extra, X = b >> 4, Y = y, Screen = b & 15 | (a & 2) << 3 });     // o SMA2 pôs três sprites novos antes do C9
            }
            return w;
        }
        // imagens de fundo do SNES, na ordem dos números de fundo do SMA2
        static readonly int[] Pictures = { 0xD900, 0xDAB9, 0xDC71, 0xDD44, 0xDE54, 0xDF59, 0xE103, 0xE472, 0xE674, 0xE684, 0xE7C0, 0xE8EE, -1, 0xE8FE, 0xEC82, 0xEF80, 0xF175, 0xF45A };

        // ---------- gráficos ----------
        byte[] File(int f)
        {
            byte[] r; if (unpacked.TryGetValue(f, out r)) return r;
            int a = f < Files ? hack.B(0x00B992 + f) | hack.B(0x00B9C4 + f) << 8 | hack.B(0x00B9F6 + f) << 16 : f >= 0x80 && f < 0x100 ? hack.L(0x0FF600 + (f - 0x80) * 3) : f >= 0x100 && SnesRom.Real(hack.L(0x0FF937)) ? hack.L(hack.L(0x0FF937) + (f - 0x100) * 3) : 0;
            if (SnesRom.Real(a)) { r = hack.Unpack(a, false); if (r == null || r.Length < 0x600 || r.Length % 0x100 != 0) r = hack.Unpack(a, true); if (r != null && (r.Length < 0x600 || r.Length % 0x100 != 0)) r = null; }
            return unpacked[f] = r;
        }
        /// Um tile 8x8 em pixels (0-15). Arquivos de 0xC00 bytes têm 8 cores; os demais, 16.
        static byte[] Pixels(byte[] file, int tile, int size = 0)
        {
            if (size == 0) size = file.Length <= 0xC00 && file.Length != 0x800 ? 24 : 32; int p = tile * size; var o = new byte[64]; if (p + size > file.Length) return o;
            for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++)
            {
                int s = 7 - x; o[y * 8 + x] = (byte)(file[p + y * 2] >> s & 1 | (file[p + y * 2 + 1] >> s & 1) << 1
                    | (size == 24 ? (file[p + 16 + y] >> s & 1) << 2 : (file[p + 16 + y * 2] >> s & 1) << 2 | (file[p + 17 + y * 2] >> s & 1) << 3));
            }
            return o;
        }
        static byte[] Pack(byte[] px) { var o = new byte[32]; for (int i = 0; i < 32; i++) o[i] = (byte)(px[i * 2] | px[i * 2 + 1] << 4); return o; }
        // no GBA os gráficos de sprite ficam em linhas de 32 tiles, não de 16
        static int Order(int i, bool sprite) { return sprite ? i & ~0x30 | (i & 0x10) << 1 | (i & 0x20) >> 1 : i; }

        bool Upper(int at) { bool any = false; for (int k = 0; k < 32; k++) { int v = rom.Data[at + k]; if ((v & 15) != 0 && (v & 15) < 8 || v >> 4 != 0 && v >> 4 < 8) return false; any |= v != 0; } return any; }

        // Tiles que o SMA2 redesenhou: só a comparação com o arquivo do hack não diz se ele mudou algo ali.
        static readonly int[] PlayerRedrawn = { 0x46, 0x47, 0x48, 0x49, 0x4A, 0x4B, 0x56, 0x57, 0x58, 0x59, 0x5A, 0x5B, 0xA8, 0xA9, 0xB8, 0xB9, 0xD3, 0x148, 0x149, 0x158, 0x159, 0x162, 0x164, 0x168, 0x197, 0x198, 0x1B7, 0x28E, 0x28F, 0x29E, 0x29F }, MovingRedrawn = Enumerable.Range(0x40, 0x40).Concat(new[] { 0x86, 0x87, 0x96, 0x97, 0x147, 0x157, 0x167, 0x177, 0x179, 0x17A, 0x17B, 0x17C, 0x17E, 0x17F }).ToArray();
        /// Mario (GFX32) e tiles animados (GFX33): o SMA2 guarda os dois sem compressão.
        void Player()
        {
            if (Moving(0x080000 | hack.W(0x00B8D8), 744, 0x177A54, true, PlayerRedrawn)) Poses();
            Moving(0x080000 | hack.W(0x00B88B), 384, 0x185A54, false, MovingRedrawn);
        }
        /// Tabelas que montam o Mario com seus tiles. Outro personagem pode ter mudado as poses, e o SMA2 aponta algumas para quadros que redesenhou.
        void Poses()
        {
            for (int i = 0; i < 192; i++)
            {
                Action<int, int> half = (from, to) => { int s = hack.B(from + i); BitConverter.GetBytes((ushort)Order((s & 0xF0) << 1 | (s & 8) << 6 | (s & 7) << 1, true)).CopyTo(rom.Data, to + i * 2); };
                half(0x00E00C, 0x109AD4); half(0x00E0CC, 0x109C5C);
            }
            Action<int, int, int, Func<int, int>> table = (from, count, to, turn) =>
            {
                var b = hack.Bytes(from, count).Select(v => turn(v)).ToArray(); if (b.All(v => v >= 0)) for (int i = 0; i < count; i++) rom.Data[to + i] = (byte)b[i];
            };
            table(0x00DCEC, 70, 0x10968C, v => v < 28 * 2 ? v : -1); table(0x00DD32, 28, 0x1096D2, v => v % 2 == 0 && v < 228 ? v / 2 : -1);
            table(0x00DFDA, 50, 0x1098D6, v => v == 0x80 ? v : v < 0x80 ? Order(v, true) : -1);        // há hacks com código ASM no lugar desta
            foreach (int a in Enumerable.Range(0x00DD4E, 0xDF14 - 0xDD4E)) if (!new[] { 0xDDF0, 0xDDF2, 0xDED4, 0xDED6 }.Contains(a)) rom.Data[a + 0xFB9A0] = (byte)hack.B(a);        // posições; as quatro de fora o SMA2 corrigiu
        }
        bool Moving(int from, int count, int at, bool player, int[] redrawn)
        {
            byte[] file = null; foreach (bool other in new[] { false, true }) { file = hack.Unpack(from, other); if (file != null && (file.Length == count * 32 || file.Length == count * 24)) break; file = null; }
            if (file == null) { Miss("Arquivos de gráficos que não consegui abrir: {0}.", 1); return false; }
            var news = new Dictionary<int, byte[]>();
            Func<int, int> place = i => at + (player ? Order(i, true) : i < 0x40 ? i : i - 0x40) * 32;       // o SMA2 não tem os animados 40-7F
            for (int i = 0; i < count; i++)
            {
                if (!player && i >= 0x40 && i < 0x80) continue;
                var px = Pixels(file, i, file.Length / count); int to = place(i); if (Upper(to) && px.All(v => v < 8)) for (int k = 0; k < 64; k++) if (px[k] != 0) px[k] += 8;
                var tile = Pack(px); if (Enumerable.Range(0, 32).Any(k => tile[k] != rom.Data[to + k])) news[i] = tile;
            }
            bool whole = player && news.Keys.Except(redrawn).Count() > count / 4;       // outro personagem: troca também os quadros que o SMA2 redesenhou
            foreach (var k in news) { if (!whole && redrawn.Contains(k.Key)) continue; k.Value.CopyTo(rom.Data, place(k.Key)); if (player) Frames++; else Tiles++; }
            return whole;
        }

        void SharedArt()
        {
            for (int f = 0; f < Files; f++)
            {
                if (f >= 0x27 && f <= 0x2B || f == 0x2F) continue;                          // animações e mapa
                var file = File(f); if (file == null) { Miss("Arquivos de gráficos que não consegui abrir: {0}.", 1); continue; }
                int at = rom.Ptr(GfxTable + f * 4); if (at < 0) continue;
                for (int i = 0; i < 128; i++)
                {
                    var px = Pixels(file, i); int print = Print(GfxPrint + f * 128 + i);
                    int now = at + Order(i, spriteFiles.Contains(f)) * 32;
                    if (file.Length > 0xC00) for (int k = 0; k < 64; k++) if (px[k] < 8 && (rom.Data[now + k / 2] >> (k & 1) * 4 & 15) > 7) { lifted.Add(f); break; }
                    if (print == 0 || Hash(px.Select(v => (byte)(v & 7))) == print) continue;
                    if (Moved.Contains(f) || (prints[SameTiles + f * 16 + (i >> 3)] >> (i & 7) & 1) == 0) { partial.Add(f); continue; }
                    int to = now;
                    // o SMA2 guarda alguns tiles já na metade de cima da paleta
                    if (Upper(to) && px.All(v => v < 8)) for (int k = 0; k < 64; k++) if (px[k] != 0) px[k] += 8;
                    Pack(px).CopyTo(rom.Data, to); Tiles++;
                }
            }
        }
        static int Color(int c) { Func<int, int> up = v => Math.Min(31, v + 6); return c == 0 ? 0 : up(c & 31) | up(c >> 5 & 31) << 5 | up(c >> 10 & 31) << 10; }     // a tela do GBA é mais escura: o jogo clareia todas as cores
        void SharedColorTable()
        {
            for (int p = 0x30A0, i = 0; p < 0x3710; p += 2, i++)
            {
                var c = hack.Bytes(0x8000 + p, 2); if (Hash(c) == Print(ColorPrint + i)) continue;
                BitConverter.GetBytes((ushort)Color(c[0] | (c[1] & 0x7F) << 8)).CopyTo(rom.Data, SharedColors + p); Colors++;
            }
        }

        /// Desenho dos blocos do próprio jogo (0D8000), que no GBA fica em dois pedaços.
        void SharedBlocks()
        {
            for (int i = 0; i < 544; i++)
            {
                var b = hack.Bytes(0x0D8000 + i * 8, 8); int print = Print(BlockPrint + i); if (print == 0 || Hash(b) == print) continue;
                for (int q = 0; q < 4; q++) BitConverter.GetBytes(Entry(BitConverter.ToUInt16(b, q * 2))).CopyTo(rom.Data, (i < 334 ? 0xDF958 : 0xDF9A6) + i * 8 + q * 2);
            }
        }

        int Store(IEnumerable<byte> data) { while (bulk.Count % 4 != 0) bulk.Add(0); int at = bulk.Count; bulk.AddRange(data); return at; }
        void Word(List<byte> o, uint v) { o.AddRange(BitConverter.GetBytes(v)); }
        /// Um arquivo inteiro de gráficos já no formato do GBA, dentro dos dados novos. -1 = não existe.
        int Art(int f, bool sprite)
        {
            int at, key = f << 1 | (sprite ? 1 : 0); if (artAt.TryGetValue(key, out at)) return at;
            var file = File(f); at = -1;
            if (file != null) { var o = new byte[0x1000]; for (int i = 0; i < 128; i++) Pack(Pixels(file, i)).CopyTo(o, Order(i, sprite) * 32); at = Store(o); }
            return artAt[key] = at;
        }

        // ---------- itens por fase ----------
        sealed class Copies { public readonly List<int[]> Items = new List<int[]>(); }     // origem (nova ou da ROM), é nova?, destino, bytes

        void Regions(int n, Level lv, Copies c, out int[] scene)
        {
            int ts = lv.Header[4] & 15, ss = lv.Header[2] & 15, t = hack.L(0x0FF7FF); bool own = Bypass(n), colors = Palette(n) != 0;      // paleta própria: as cores ficam onde o SNES as põe
            // ordem do Lunar Magic: ... BG3, BG2, FG3, BG1, FG2, FG1, SP4, SP3, SP2, SP1
            Func<int, int> slot = i => own ? hack.W(t + n * 32 + i * 2) & 0xFFF : 0x7F;
            var bg = new[] { slot(7), slot(6), slot(5), slot(4) }; var sp = new[] { slot(11), slot(10), slot(9), slot(8) }; scene = new[] { slot(3), slot(2), own ? bg[1] : hack.B(0x00A92B + ts * 4 + 1) };
            for (int i = 0; i < 4; i++)
            {
                Region(c, own ? bg[i] : hack.B(0x00A92B + ts * 4 + i), rom.Data[SceneLists + ts * 4 + i], false, Vram + i * 0x1000, colors);
                Region(c, own ? sp[i] : hack.B(0x00A8C3 + ss * 4 + i), rom.Data[SpriteLists + ss * 4 + i], true, Vram + 0x10000 + i * 0x1000, colors);
            }
        }
        void Region(Copies c, int file, int usual, bool sprite, int to, bool colors)
        {
            bool whole = !sprite && (partial.Contains(file) || colors && lifted.Contains(file) || Moved.Contains(file) && file != usual);       // só a cópia do hack serve
            if (file == usual && !whole || file == 0x7F) return;
            int at = file < Files && !whole && spriteFiles.Contains(file) == sprite ? rom.Ptr(GfxTable + file * 4) : -1;
            if (at >= 0) { c.Items.Add(new[] { at, 0, to, 0x1000 }); return; }
            at = Art(file, sprite); if (at < 0) { Miss("Arquivos de gráficos que não consegui abrir: {0}.", 1); return; }
            c.Items.Add(new[] { at, 1, to, 0x1000 });
        }

        static ushort Entry(int w) { return (ushort)(w & 0x3FF | (w >> 14 & 1) << 10 | w >> 15 << 11 | (w >> 10 & 7) << 12); }
        static int Above(ushort[] w) { return (w[0] >> 13 & 1) << 3 | (w[1] >> 13 & 1) << 2 | (w[2] >> 13 & 1) << 1 | w[3] >> 13 & 1; }

        /// Tira da fase os blocos condicionais e guarda onde pôr cada um: o jogo só põe os que têm o sinal ligado.
        static void Conditions(Work w)
        {
            foreach (var o in w.Lv.Objects.Where(v => v.Flag >= 0))
                for (int r = 0; r <= o.Size >> 4; r++)
                    for (int k = 0; k <= (o.Size & 15); k++)
                    {
                        int at;
                        if (w.Lv.Upright) { var c = Level.CellOf(o, true); int x = c.X + k, y = c.Y + r; if (x > 31 || y >> 4 >= Level.MaxScreens) continue; at = y >> 4 << 9 | (x & 16) << 4 | (y & 15) << 4 | x & 15; }
                        else { int x = o.X + k, s = o.Screen + (x >> 4), y = o.Y + r; if (s >= Level.MaxScreens || y > 26) continue; at = s * 0x1B0 + y * 16 + (x & 15); }
                        var last = w.Conds.LastOrDefault(); int slot = (o.Num - 0x25) << 8 | o.Tile;
                        if (last != null && last[0] == o.Flag && last[2] == slot && last[1] + last[3] == at) last[3]++; else w.Conds.Add(new[] { o.Flag, at, slot, 1 });
                    }
            w.Lv.Objects.RemoveAll(v => v.Flag >= 0);
        }

        /// Dá um número do jogo a cada bloco customizado, faz as cópias da fase e devolve a lista de blocos trocados.
        List<byte> Dress(int n, Work w, Copies copies)
        {
            var lv = w.Lv; var all = lv.Objects.Concat(lv.Objects2 ?? new List<LevelObject>()).Where(o => LevelObject.IsDirect(o.Num)).ToList(); int[] scene;
            Regions(n, lv, copies, out scene);
            // o jogo enche de tiles 0F8 o que é vazio nas camadas; se o hack desenha nele, o desenho muda de lugar
            var fg2 = scene[2] == 0x7F ? null : File(scene[2]); bool drawn = fg2 != null && Pixels(fg2, 0x78).Any(v => v != 0); if (drawn) copies.Items.Add(new[] { Store(new byte[32]), 1, Vram + 0xF8 * 32, 32 });
            var custom = all.Where(o => w.Looks[o.Tile].Words != null || HasCode(o.Tile)).GroupBy(o => o.Tile).OrderByDescending(g => HasCode(g.Key) ? 100000 : g.Count()).Select(g => g.Key).ToList();
            var number = w.Looks.ToDictionary(k => k.Key, k => k.Value.Acts); var blocks = new List<byte>(); bool image = HasPicture(n) && (KnownPicture(n) < 0 || Palette(n) != 0);      // com paleta própria vale a imagem do hack: a do SMA2 usa outras linhas de cores
            Action settle = () => { foreach (var o in all) { int v = number[o.Tile]; o.Num = 0x25 + (v >> 8 & 1); o.Tile = v & 255; } };
            if (custom.Count > 0 || image)
            {
                // quais blocos do jogo a fase já usa sem os customizados
                var plain = lv.Clone(); Func<List<LevelObject>, List<LevelObject>> strip = l => l.Where(o => !LevelObject.IsDirect(o.Num) || w.Looks[o.Tile].Words == null).Select(o => { var k = o.Clone(); if (LevelObject.IsDirect(k.Num)) { k.Num = 0x25 + (number[o.Tile] >> 8 & 1); k.Tile = number[o.Tile] & 255; } return k; }).ToList();
                plain.Objects = strip(lv.Objects); if (lv.Objects2 != null) plain.Objects2 = strip(lv.Objects2);
                HashSet<int> used = null; var seen = new HashSet<int>(Enumerable.Range(0, 0x80).Concat(new[] { 0x80, 0x81, 0x90, 0x91, 0xF8 }));        // tiles 8x8 ocupados: os que o jogo anima, em toda fase
                try { var img = view.Render(plain, true, true); used = img.Used; foreach (int t in used) foreach (int e in view.Words(t)) seen.Add(e & 0x3FF); if (!image) foreach (int e in view.BackWords()) seen.Add(e & 0x3FF); }
                catch (GbaException) { failed.Add(Lang.T("Fase {0}: sem os blocos customizados; o jogo não montou a fase.", n.ToString("X3"))); }
                if (used != null)
                {
                    var words = new Dictionary<int, ushort[]>();          // número do jogo -> desenho novo
                    var same = new Dictionary<string, int>(); int short_ = 0;
                    foreach (int t in custom)
                    {
                        var look = w.Looks[t]; int acts = look.Acts; bool air = acts == Air || AirPool.Contains(acts), solid = acts == 0x130 || acts == 0x132 || SolidPool.Contains(acts), ledge = LedgePool.Contains(acts);
                        string key = (HasCode(t) ? t + ":" : "") + (air ? "a" : solid ? "s" : ledge ? "l" : acts.ToString()) + (look.Words == null ? "" : string.Join(",", look.Words)); int to;
                        if (!same.TryGetValue(key, out to))
                        {
                            to = (air ? AirPool : solid ? SolidPool : ledge ? LedgePool : new[] { acts }).Where(v => !used.Contains(v) && !words.ContainsKey(v) && v != Air).DefaultIfEmpty(-1).First();
                            if (to < 0 && look.Words == null && acts != Air) to = acts;
                            if (to >= 0) { if (look.Words != null) words[to] = look.Words; else used.Add(to); same[key] = to; }
                        }
                        if (to >= 0) number[t] = to; else if (look.Words != null) short_++;
                        if (HasCode(t)) { if (to >= 0) { w.Coded.Add(new[] { to, t, look.Acts }); Coded++; } else Miss("Blocos com ASM que ficaram sem efeito, por falta de lugar: {0}.", 1); }
                    }
                    Miss("Blocos customizados que ficaram com o desenho de um bloco do jogo: {0}.", short_);
                    ushort[] picture = image ? ReadPicture(n) : null;

                    // tiles 8x8 dos arquivos BG2 e BG3: no GBA esse lugar é da camada 3, então vão para tiles livres
                    var every = words.Values.SelectMany(v => v).Concat(picture ?? new ushort[0]).ToList(); foreach (int e in every) if ((e & 0x3FF) < 0x200) seen.Add(e & 0x3FF);
                    var free = new Queue<int>(Enumerable.Range(0x80, 0x180).Where(v => !seen.Contains(v))); var moved = new Dictionary<int, int>(); int lost = 0;
                    foreach (int e in every.Select(v => v & 0x3FF).Where(v => v >= 0x200 && v < 0x300 || v == 0xF8 && drawn).Distinct().OrderBy(v => v))
                    {
                        int f = scene[e == 0xF8 ? 2 : (e - 0x200) >> 7], at = f == 0x7F ? -1 : Art(f, false);
                        if (at < 0 || free.Count == 0) { lost++; continue; }
                        moved[e] = free.Dequeue(); copies.Items.Add(new[] { at + (e & 127) * 32, 1, Vram + moved[e] * 32, 32 });
                    }
                    Miss("Tiles 8x8 dos arquivos BG2 e BG3 que não couberam: {0}.", lost);
                    Func<ushort, ushort> place = e => { int v = e & 0x3FF; return Entry(moved.ContainsKey(v) ? e & ~0x3FF | moved[v] : v < 0x200 ? e : e & ~0x3FF | 0xF8); };
                    foreach (var k in words)
                    {
                        blocks.AddRange(BitConverter.GetBytes((ushort)k.Key)); blocks.Add((byte)Above(k.Value)); blocks.Add(0);
                        foreach (ushort e in k.Value) blocks.AddRange(BitConverter.GetBytes(place(e)));
                    }
                    if (picture != null) Picture(picture.Select(place).ToArray(), copies);
                }
            }
            settle();
            int pal = Palette(n);
            if (pal != 0)
            {
                // cor do fundo + 256 cores; as linhas 8-F são as dos sprites. As cores do Mario (linha 8) o jogo põe sozinho.
                var o = new List<byte>(); for (int i = 0; i < 256; i++) o.AddRange(BitConverter.GetBytes((ushort)Color(hack.W(i == 0 ? pal : pal + 2 + i * 2) & 0x7FFF)));
                int at = Store(o);
                // cor repetida demais é preenchimento de posições sem uso: ali ficam as cores do SMA2, que as usa no placar e na camada 3
                var raw = Enumerable.Range(0, 256).Select(i => hack.W(i == 0 ? pal : pal + 2 + i * 2) & 0x7FFF).ToArray(); var fill = new HashSet<int>(raw.GroupBy(v => v).Where(g => g.Count() >= 48 && g.Key != 0).Select(g => g.Key));
                Func<int, bool> good = i => i < 256 && !fill.Contains(raw[i]) && (i < 134 || i > 143);
                for (int i = 0; i < 256; )
                {
                    if (!good(i)) { i++; continue; }
                    int from = i++; while (good(i) && i != 128) i++;
                    copies.Items.Add(new[] { at + from * 2, 1, PalBuffer + (from < 128 ? from * 2 : 512 + (from - 128) * 2), (i - from) * 2 });
                }
            }
            return blocks;
        }

        // ---------- camada 3 ----------
        sealed class Layer3 { public byte[] Record; public readonly List<byte> Tiles = new List<byte>(), Map = new List<byte>(), Colors = new List<byte>(); }
        static readonly int[] ScrollFactor = Enumerable.Range(0, 32).Select(i => i == 0 ? 0 : i == 2 ? 0x8000 : i == 3 ? 0x4000 : i == 4 ? 0x800 : i == 5 ? 0x3333 : i == 24 ? 0x2000 : i == 25 ? 0x1000 : i == 26 ? 0x400 : 0x10000).ToArray();     // quanto a camada 3 anda por pixel da câmera
        static readonly int[] ScrollSpeed = { 0x40, 0x80, 0x100, 0x200, -0x40, -0x80, -0x100, -0x200, -0x300, -0x400, 0x300, 0x400 };     // opções 6 a 17: anda sozinha, em 1/256 de pixel por quadro
        const int Layer3Row = 14, Layer3Tiles = 0x100;           // linhas de cores e tiles 8x8 que o SMA2 deixa livres nas fases sem camada 3

        /// Imagem de camada 3 do hack, já no formato do GBA. null = a fase fica com a do jogo (ou sem nenhuma).
        Layer3 ReadLayer3(int n, Work w)
        {
            if (!Bypass(n)) return null;
            var lv = w.Lv; int kind = lv.Main[1] >> 6, t = hack.L(0x0FF7FF) + n * 32; var o = Enumerable.Range(0, 16).Select(i => hack.W(t + i * 2)).ToArray(); var art = Enumerable.Range(0, 4).Select(i => o[15 - i] & 0xFFF).ToArray();
            int file = o[1] & 0xFFF; var map = (o[0] & 0x2000) == 0 || file == 0x7F ? null : File(file);
            if (map == null || kind == 1 || kind == 2)            // sem imagem própria, ou maré: vale a do jogo, que fica com os gráficos do SMA2
            {
                if ((o[0] & 0x2000) != 0 && file != 0x7F && map == null) lv.Main[1] &= 0x3F;
                if ((o[0] & 0x2000) != 0 && file != 0x7F || kind == 3 && Enumerable.Range(0, 4).Any(i => art[i] != 0x28 + i)) { if (kind == 3) lv.Main[1] &= 0x3F; Miss("Imagens de camada 3 que não vieram: {0}.", 1); }
                return null;
            }
            lv.Main[1] &= 0x3F;
            int start = new[] { 0xA0, 0, 0x80, 0x800 }[o[1] >> 14], size = new[] { 0x1000, 0x800, 0x400, 0 }[o[1] >> 12 & 3], skip = start < 0x800 ? start : 0;
            var cells = Enumerable.Repeat(-1, 0x1000).ToArray(); for (int i = skip; i < size && i * 2 + 1 < map.Length && start - skip + i < 0x1000; i++) cells[start - skip + i] = map[i * 2] | map[i * 2 + 1] << 8;

            var r = new Layer3(); var known = new Dictionary<string, int>(); int front = 0, drawn = 0, lost = 0; var used = new HashSet<int>();
            for (int i = 0; i < 0x1000; i++)
            {
                int e = cells[i], tile = e & 0x3FF, bank = e >> 10 & 7, word = 0xFC; var g = e >= 0 && tile < 0x200 ? File(art[tile >> 7]) : null; var px = new byte[64];
                if (g != null && ((tile & 127) + 1) * 16 <= g.Length)
                    for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++) { int p = (tile & 127) * 16 + y * 2, v = g[p] >> 7 - x & 1 | (g[p + 1] >> 7 - x & 1) << 1; if (v != 0) px[y * 8 + x] = (byte)((bank & 3) * 4 + v); }
                if (px.Any(v => v != 0))
                {
                    drawn++; front += e >> 13 & 1; string key = null; int flip = 0, at = -1;
                    for (int f = 0; f < 4 && at < 0; f++) { key = Convert.ToBase64String(Enumerable.Range(0, 64).Select(k => px[k ^ (f & 1) * 7 ^ (f >> 1) * 56]).ToArray()); if (known.TryGetValue(key, out at)) flip = f; else at = -1; }
                    if (at < 0 && known.Count < 0x100) { at = known.Count; known[Convert.ToBase64String(px)] = at; r.Tiles.AddRange(Pack(px)); }
                    if (at < 0) lost++; else { word = Layer3Tiles + at | (flip ^ (e >> 14 & 3)) << 10 | Layer3Row + (bank >> 2) << 12; foreach (int v in px) if (v != 0) used.Add((bank & 4) * 4 + v); }
                }
                r.Map.AddRange(BitConverter.GetBytes((ushort)word));
            }
            Miss("Partes da camada 3 que não couberam: {0}.", lost); if (drawn == 0) return null;
            var h = lv.Header; int pal = Palette(n);
            for (int c = 0; c < 32; c++)
            {
                int k = c & 15, v = !used.Contains(c) ? 0 : pal != 0 ? hack.W(pal + 2 + c * 2) : k >= 8 ? hack.W(0x00B170 + (c >> 4) * 16 + (k - 8) * 2) : k == 1 ? 0x7FDD : hack.W(0x00B0B0 + (h[0] >> 5) * 24 + (c >> 4) * 12 + (k - 2) * 2);
                r.Colors.AddRange(BitConverter.GetBytes((ushort)Color(v & 0x7FFF)));
            }

            // opções avançadas do Lunar Magic: rolagem, posição, transparência e ordem das camadas
            bool own = (o[12] & 0x1000) != 0, sub = own && (o[11] & 0x8000) != 0, clear = own && (o[11] & 0x4000) != 0, above = front * 2 > drawn && (hack.B(hack.L(0x05E000 + n * 3) + 2) & 0x80) != 0; int blend = hack.B(0x058477 + lv.Mode);
            int high = o[10] >> 12 << 4 | o[9] >> 12, still = h[4] & 15, left = o[11] >> 12 & 3, sideways = own ? o[14] >> 12 | (high & 0x80) >> 3 : still == 1 || still == 3 ? 2 : 0, upright = own ? o[15] >> 12 | (high & 0x40) >> 2 : 0;
            int down = own ? (o[13] >> 12 << 4 | o[12] >> 12 & 8) * 2 | (high & 0x1F) << 9 : still == 1 || still == 3 ? 0xC0 : 0xD0; if (own && (high & 0x20) != 0) down -= 0x4000;
            Func<int, int> speed = i => i >= 6 && i < 18 ? ScrollSpeed[i - 6] / 64 : 0;
            bool backInMain = (hack.B(0x058437 + lv.Mode) & 2) != 0; int order = above && !sub ? 0 : above || !backInMain && !sub ? 2 : 3; if (clear && sub) clear = false;
            var rec = new List<byte>(); Word(rec, (uint)ScrollFactor[sideways]); Word(rec, (uint)ScrollFactor[upright]);
            foreach (int v in new[] { left == 3 ? 0x100 : left * 0x40, down + (ScrollFactor[upright] * w.Top * 16 >> 16), speed(sideways), speed(upright), 0xDC44 | order, clear ? 0x1748 : 0 }) rec.AddRange(BitConverter.GetBytes(unchecked((ushort)v)));
            bool half = (blend & 0xC0) != 0; rec.AddRange(new byte[] { (byte)(half ? 8 : 0x1F), (byte)(half ? 8 : 0x1C), (byte)(clear ? 0x3F : 0), (byte)(clear ? 0x3F : 0x1F) });
            r.Record = rec.ToArray(); return r;
        }

        /// Imagem de fundo do hack em 32 x 32 blocos: duas metades de 16 colunas, cada uma com 32 linhas. Devolve 4 tiles por bloco.
        ushort[] ReadPicture(int n)
        {
            var raw = PictureBytes(n); int table = PictureTable(n), page = PictureFlags(n) & 0x10; bool original = (PictureFlags(n) & 8) != 0; var o = new ushort[0x400 * 4];
            if (raw.Count < (original ? 864 : 0x800) || !SnesRom.Real(table)) { Miss("Fundos que não consegui ler: {0}.", 1); return o; }
            for (int i = 0; i < 0x400; i++)
            {
                int cell = original ? (i >> 9) * 0x1B0 + Math.Min(26, i >> 4 & 31) * 16 + (i & 15) : i, tile = raw[cell] | (original ? page << 4 : raw[0x400 + i] << 8);
                int def = (table & 0xFF0000) | (table + tile * 8 & 0xFFFF); for (int q = 0; q < 4; q++) o[i * 4 + q] = (ushort)hack.W(def + q * 2);
            }
            return o;
        }
        void Picture(ushort[] e, Copies copies)
        {
            for (int half = 0; half < 2; half++)
            {
                var o = new byte[0x1000];
                for (int y = 0; y < 32; y++) for (int x = 0; x < 16; x++) for (int q = 0; q < 4; q++) BitConverter.GetBytes(e[(half * 0x200 + y * 16 + x) * 4 + q]).CopyTo(o, ((y * 2 + (q & 1)) * 32 + x * 2 + (q >> 1)) * 2);
                int at = Store(o); copies.Items.Add(new[] { at, 1, Vram + 0xC000 + half * 0x800, 0x800 }); copies.Items.Add(new[] { at + 0x800, 1, Vram + 0xD000 + half * 0x800, 0x800 });
            }
        }

        // ---------- código que entra na ROM ----------
        // Cada rotina: instruções Thumb e, depois, suas constantes. O fonte comentado está em testes/rotinas.txt.
        static readonly int[] DirectCode = Hex("B5004A2C68114B2C5CC838252801D901482A4700B4F0B08546074B29185B681878063001601868DC691D1B2D7F8A4B255CC82800D0000852200140024B22185B78189002785909089000200F4001910120D80040210102092A00D0014608004990039104462198029A01180BB4044A174293D202701E195B701FBC043001230F4218D10238109B0318C93A01D5ED980230102301021B4298D3021AC09B0418E49002980038019000D5DCB005BCF0BC01470046C0");
        static readonly int[] BlocksCode = Hex("4811880000804D1168294A1158894A1158124291D111491058082800D00D682931E888020A53D10800921D03508B4B0B18D21C83508B300CE7F34A094E09682888812909471046C0");
        static readonly int[] CopiesCode = Hex("B5104B0F480F46864718480F880000804B0E68194A0E58894A0E58124291D10B490D580C2C00D00768202800D004686168A2340CDF0BE7F7BC10BC01470046C0");
        static readonly int[] ScrollCode = Hex("B5F04E2B68364D2B482B5C302800D146482A5A2800804A2A5812492A58714291D13D4929580C2C00D039463030CA88012900D005210080014B2448254686471848245C37463030C688032F00D10289A1185B800348205A283808682143481400300889211840089B18C0491C5268463030C888032F00D10289E1185B800348185A283838686143481400303889611840089B18C049135268BCF0BC014700BCF0BC014686B53049034A0F18884B0F4718");
        static readonly int[] SetupCode = Hex("B58069A768382800D004687968BA370CDF0BE7F7481049115268220449105A6843105268025239045A68431052688A20310A52687DA0310252687DE0310252688A60310452687D20315354687D6031015468BC80BC014700");
        static readonly int[] StartCode = Hex("B5F04B144814468647184E1468364D1448145C302800D11A48135A2800804A135812491358714291D1114912580C2C00D00D2000463131C68008804880884B0E480E468647184B0E480E46864718BCF0BC014700");
        static readonly int[] HideCode = Hex("B5F04E2568364D2548255C302800D13F48245A2800804A245812492458714291D1364923580C2C00D032463030CA88012900D12D210180014C1E4E1F27024620463122010252DF0B481C182021010289187122010252DF0B200102C0182418363F01D1EC46204631220102D2DF0B20FCB401466849124A13DF0BBC012000491252684912526831045268481149115268BCF0BC01470046C0");
        static readonly int[] MessageCode = Hex("B5004B06480646864718BC014686B5F0464F4646B4C04B03471846C0");
        static readonly int[] EndCode = Hex("B5004B06480646864718BC014686B530B08148046A004B04471846C0");
        static int[] Hex(string s) { return Enumerable.Range(0, s.Length / 4).Select(i => Convert.ToInt32(s.Substring(i * 4, 4), 16)).ToArray(); }
        static byte[] Code(int[] ops, params uint[] pool) { return ops.SelectMany(v => BitConverter.GetBytes((ushort)v)).Concat(pool.SelectMany(BitConverter.GetBytes)).ToArray(); }
        const int LevelNumber = 0x03002BBC, StateBase = 0x03003F98;

        /// A ROM já recebeu um transplante? Sem ele os blocos avulsos não funcionam.
        internal static bool IsIn(RomFile rom) { return rom.U32(DirectHook) == 0x47184B00; }        // ldr r3,[pc]; bx r3
        /// A fase usa uma imagem de fundo trazida de um hack?
        internal static bool HasOwnPicture(RomFile rom, int n)
        {
            if (!IsIn(rom)) return false;
            int p = rom.Ptr(rom.Ptr(DirectHook + 4) - 1 - RomFile.Levels * 4 + n * 4); if (p < 0) return false;
            for (; rom.U32(p) != 0; p += 12) if (rom.U32(p + 4) == Vram + 0xC000) return true;
            return false;
        }

        /// Onde está o registro da camada 3 trazida para a fase; -1 = não tem.
        internal static int OwnLayer3(RomFile rom, int n) { return rom.U32(ScrollHook) == 0x47184B00 ? rom.Ptr(rom.Ptr(ScrollHook + 4) - 1 - RomFile.Levels * 4 + n * 4) : -1; }

        void InstallLayer3()
        {
            if (rom.U32(ScrollHook) == 0x47184B00) { layer3Table = rom.Ptr(ScrollHook + 4) - 1 - RomFile.Levels * 4; Array.Clear(rom.Data, layer3Table, RomFile.Levels * 4); return; }
            layer3Table = rom.Append(Enumerable.Repeat((byte)1, RomFile.Levels * 4 + 768).ToArray()); Array.Clear(rom.Data, layer3Table, RomFile.Levels * 4);
            const uint Base = RomFile.Base, G = 0x03002340; int at = layer3Table + RomFile.Levels * 4, scroll = at, state = rom.Ptr(StateTable) + LoadState * 4; uint sprites = Base + (uint)rom.SpriteTable, table = Base + (uint)layer3Table;
            Func<byte[], uint> put = c => { c.CopyTo(rom.Data, at); uint a = Base + (uint)at + 1; at += c.Length; return a; };     // o endereço já vem com o bit que marca código Thumb
            uint setup = Base + (uint)scroll + 1 + (uint)ScrollCode.Length * 2 + 16 * 4;
            put(Code(ScrollCode, StateBase, G, 0x10F3, 0x087C, sprites, 0x1194, table, setup, Base + (uint)at + 64 + 1, 0x1190, 0x08C4, 0x08D4, 0x08C8, 0x08D8, 0x1CCA, 0x080257ED));
            put(Code(SetupCode, 0x1038, 0x0832, 0x0834)); uint here = Base + (uint)at + 1;
            uint start = put(Code(StartCode, rom.U32(state), here + 10, StateBase, G, 0x10F3, 0x087C, sprites, 0x1194, table, setup, here + 70, Base + (uint)scroll + 1, here + 78));
            uint hide = put(Code(HideCode, StateBase, G, 0x10F3, 0x087C, sprites, 0x1194, table, 0x08132E90, 0x06006000, 0x2400, 0x0600E080, 0x01000FC0, 0x0842, 0x08D4, 0xDC44, 0x083A)); here = Base + (uint)at + 1;
            uint message = put(Code(MessageCode, hide, here + 10, 0x080098C1)); here = Base + (uint)at + 1; uint end = put(Code(EndCode, hide, here + 10, G, 0x0800C20D));
            Action<int, uint> hook = (o, to) => { new byte[] { 0x00, 0x4B, 0x18, 0x47 }.CopyTo(rom.Data, o); BitConverter.GetBytes(to).CopyTo(rom.Data, o + 4); };
            hook(ScrollHook, Base + (uint)scroll + 1); hook(MessageHook, message); hook(EndHook, end); rom.SetPtr(state, (int)(start - Base));
        }

        void Install()
        {
            var jump = new byte[] { 0x00, 0x4B, 0x18, 0x47 };                          // ldr r3,[pc]; bx r3
            if (IsIn(rom))                 // já transplantado antes: as tabelas ficam logo antes do código
            {
                blockTable = rom.Ptr(DirectHook + 4) - 1 - RomFile.Levels * 8; copyTable = blockTable + RomFile.Levels * 4;
                Array.Clear(rom.Data, blockTable, RomFile.Levels * 8); return;
            }
            int at = rom.Append(Enumerable.Repeat((byte)1, RomFile.Levels * 8 + 512).ToArray()); Array.Clear(rom.Data, at, RomFile.Levels * 8);
            blockTable = at; copyTable = at + RomFile.Levels * 4; int p = at + RomFile.Levels * 8; const uint Base = RomFile.Base;
            Action<byte[]> put = c => { c.CopyTo(rom.Data, p); p += c.Length; };
            int direct = p; put(Code(DirectCode, StateBase, 0x1173, 0x08018075, 0x1178, 0x1164, 0x1171, 0x02005E00));
            int blocks = p; put(Code(BlocksCode, LevelNumber, StateBase, 0x1194, Base + (uint)rom.SpriteTable, Base + (uint)blockTable, 0x808, 0x0800F5E5, 0x03002340));
            int copies = p, state = rom.Ptr(StateTable) + LoadState * 4; put(Code(CopiesCode, rom.U32(state), Base + (uint)p + 11, LevelNumber, StateBase, 0x1194, Base + (uint)rom.SpriteTable, Base + (uint)copyTable));
            jump.CopyTo(rom.Data, DirectHook); rom.SetPtr(DirectHook + 4, direct + 1);
            new byte[] { 0x01, 0x49, 0x08, 0x47, 0xC0, 0x46 }.CopyTo(rom.Data, BlocksHook); rom.SetPtr(BlocksHook + 6, blocks + 1);     // ldr r1,[pc,#4]; bx r1; nop
            new byte[] { 0xC3, 0xE7 }.CopyTo(rom.Data, BlocksHook + 0x76);      // para montar a camada 2 o jogo voltava ao meio deste desvio; agora volta ao começo dele
            rom.SetPtr(state, copies + 1);
        }

        // ---------- tudo junto ----------
        void All(Action<int> progress)
        {
            for (int i = 0; i < 26 * 4; i++) spriteFiles.Add(rom.Data[SpriteLists + i]); for (int i = 0; i < 26 * 4; i++) spriteFiles.Remove(rom.Data[SceneLists + i]);
            Install(); InstallLayer3(); coded = SnesCode.Blocks(hack); sprites = SnesCode.HasSprites(hack); if (coded != null || sprites || SnesCode.HasLevels(hack) || SnesCode.Patched(hack).Count > 0) codeTable = SnesCode.Install(rom, hack); Player(); SharedArt(); SharedColorTable(); SharedBlocks();
            var works = new List<KeyValuePair<Work, KeyValuePair<List<byte>, Copies>>>(); view = new LevelRenderer(rom);
            for (int n = 0; n < RomFile.Levels; n++)
            {
                try
                {
                    if (!IsChanged(n)) continue;
                    var w = ReadLevel(n); var c = new Copies(); var b = Dress(n, w, c); Conditions(w);
                    works.Add(new KeyValuePair<Work, KeyValuePair<List<byte>, Copies>>(w, new KeyValuePair<List<byte>, Copies>(b, c))); Changed.Add(n);
                }
                catch (InvalidDataException e) { failed.Add(Lang.T("Fase {0}: {1}", n.ToString("X3"), e.Message)); }
                progress(n * 90 / RomFile.Levels);
            }
            SecondEntrances();
            Action<Level> write = lv => { lv.Entrances = rom.Read(lv.Number).Entrances; rom.Write(lv); };
            foreach (var k in works) write(k.Key.Lv);           // ainda sem saídas: as das fases substituídas não podem ocupar entradas secundárias
            foreach (var k in works) { Exits(k.Key); write(k.Key.Lv); Levels++; }
            Texts();

            // dados novos: por último, quando já se sabe onde começam
            var tables = new List<int[]>();
            foreach (var k in works)
            {
                var l3 = k.Key.Three;
                if (l3 != null)
                {
                    // o mapa pula as duas primeiras linhas, onde fica o placar
                    var r = new List<byte>(l3.Record); int list = Store(new[] { new[] { Store(l3.Tiles), Vram + 0x4000 + Layer3Tiles * 32, l3.Tiles.Count / 2 }, new[] { Store(l3.Map.Skip(0x80)), Vram + 0xE080, 0xFC0 }, new[] { Store(l3.Colors), PalBuffer + Layer3Row * 32, 32 } }.SelectMany(i => { var b = new List<byte>(); Word(b, (uint)i[0]); Word(b, (uint)i[1]); Word(b, (uint)i[2]); return b; }).Concat(new byte[4]));
                    fixups.AddRange(new[] { list, list + 12, list + 24 }); Word(r, (uint)list); int rec = Store(r); fixups.Add(rec + 24); tables.Add(new[] { layer3Table + k.Key.Lv.Number * 4, rec }); Layers3++;
                }
                var blocks = k.Value.Key; var items = k.Value.Value.Items; int n = k.Key.Lv.Number;
                for (int i = 0; i < 3; i++)
                {
                    var rows = i == 0 ? k.Key.Coded : i == 1 ? k.Key.Own : k.Key.Conds; if (rows.Count == 0) continue;
                    var b = new List<byte>(); foreach (var c in rows) foreach (int v in c) b.AddRange(BitConverter.GetBytes((ushort)v)); b.AddRange(new byte[] { 255, 255 }); tables.Add(new[] { codeTable + (i * RomFile.Levels + n) * 4, Store(b) });
                }
                if (blocks.Count > 0) { blocks.AddRange(BitConverter.GetBytes(0xFFFFFFFF)); tables.Add(new[] { blockTable + n * 4, Store(blocks) }); }
                if (items.Count == 0) continue;
                var o = new List<byte>(); var links = new List<int>();
                foreach (var i in items) { if (i[1] == 1) links.Add(o.Count); Word(o, (uint)(i[0] + (i[1] == 1 ? 0 : RomFile.Base))); Word(o, (uint)i[2]); Word(o, (uint)(i[3] / 2)); }
                Word(o, 0); int at = Store(o); fixups.AddRange(links.Select(l => at + l)); tables.Add(new[] { copyTable + n * 4, at });
            }
            if (bulk.Count > 0)
            {
                bulk.AddRange(new byte[] { 1, 1, 1, 1 }); var block = bulk.ToArray(); int at = rom.Append(block);
                foreach (int f in fixups) BitConverter.GetBytes((uint)(BitConverter.ToInt32(block, f) + at + RomFile.Base)).CopyTo(rom.Data, at + f);
                foreach (var t in tables) rom.SetPtr(t[0], at + t[1]);
            }
            progress(100);
        }

        void SecondEntrances()
        {
            bool lm = hack.B(0x05DC80) == 0xBF && hack.B(0x05DC85) == 0xBF;
            for (int s = 0; s < 0x200; s++)
            {
                var e = new[] { 0x05F800, 0x05FA00, 0x05FC00, 0x05FE00 }.Select(t => (byte)hack.B(t + s)).ToArray(); if (Hash(e) == Print(s)) continue;
                if (e.All(v => v == 0)) { rom.SetEntrance(s, 0, new byte[4]); continue; }
                int page = lm ? e[3] >> 3 & 1 : s >> 8; if (page != s >> 8) { Miss("Entradas secundárias que levam à outra metade das fases (000-0FF e 100-1FF): {0}.", 1); continue; }
                int level = page << 8 | e[0]; var made = new SecondaryEntrance { Slot = s, Data = new[] { (byte)((e[1] >> 6) << 4 | e[1] & 15), (byte)(e[1] >> 4 & 3), e[2], (byte)(e[3] & 7) } };
                if (lm && (e[3] & 0x40) != 0)
                {
                    int x = (e[3] & 0x10) << 3 | e[2] >> 1 & 0x70, y = (e[1] & 15) << 4 | (hack.B(hack.L(0x05DC86) + s) & 63) << 8, screen = e[2] & 31;
                    var lv = Changed.Contains(level) ? HeaderOnly(level) : rom.Read(level); int top; if (tops.TryGetValue(level, out top)) y = Math.Max(0, y - top * 16);
                    rom.MoveEntrance(lv, made, lv.Upright ? new System.Drawing.Point(x | (e[3] & 0x20) << 3, y & 255 | screen << 8) : new System.Drawing.Point(x | screen << 8, y));
                }
                rom.SetEntrance(s, level, made.Data);
            }
        }
        Level HeaderOnly(int n) { var lv = rom.Read(n); rom.SetMode(lv, hack.B(hack.L(0x05E000 + n * 3) + 1) & 31); lv.Main = MainOf(n); return lv; }

        /// No SMA2 a saída leva só à mesma metade das fases, e todas as saídas da fase são do mesmo tipo (fase ou entrada secundária).
        void Exits(Work w)
        {
            var lv = w.Lv; var list = new List<LevelObject>(); int half = lv.Number & 0x100;
            foreach (var e in w.Exits)
            {
                bool second = (e.ExitFlags & 2) != 0; int dest = e.ExitDest & 0xFF | (e.ExitDest > 0xFF ? e.ExitDest & 0x1F00 : (e.ExitFlags & 4) != 0 ? (e.ExitFlags & 1) << 8 : half);
                if ((dest & ~0xFF) != half) { Miss("Saídas que levam à outra metade das fases (000-0FF e 100-1FF): {0}.", 1); continue; }
                list.Add(new LevelObject { Exit = true, Screen = e.Screen, ExitFlags = second ? 2 : 0, ExitDest = dest & 255 });
            }
            if (list.Any(e => e.ExitFlags == 2) && list.Any(e => e.ExitFlags == 0))
                foreach (var e in list.Where(q => q.ExitFlags == 0).ToList())
                {
                    lv.Entrances = rom.Read(lv.Number).Entrances; int to = half | e.ExitDest; var m = MainOf(to);
                    var place = new[] { (byte)(m[3] << 4 | m[0] & 15), (byte)(m[2] & 15), (byte)((m[1] & 3) << 5 | m[4] & 31), (byte)(m[1] >> 3 & 7) };
                    int slot = Enumerable.Range(half + 1, 255).Where(s => rom.EntranceLevel(s) == to && rom.SecondData(s).SequenceEqual(place)).DefaultIfEmpty(-1).First(); if (slot < 0) slot = rom.FreeEntrance(lv);
                    if (slot < 0) { Miss("Saídas sem entrada secundária livre: {0}.", 1); list.Remove(e); continue; }
                    rom.SetEntrance(slot, to & 255, place);
                    e.ExitFlags = 2; e.ExitDest = slot & 255;
                }
            lv.Objects.AddRange(list);
        }
        byte[] MainOf(int n) { byte[] m; return ReadMain.TryGetValue(n, out m) ? m : rom.Read(n).Main; }
        readonly Dictionary<int, byte[]> ReadMain = new Dictionary<int, byte[]>();

        static int Letter(int c) { return c == 0x5D ? '\'' : c == 0x5A ? '#' : c < 26 ? 'A' + c : c >= 0x40 && c < 0x5A ? 'a' + c - 0x40 : c >= 0x64 && c < 0x6B ? '1' + c - 0x64 : c == 0x1A ? '!' : c == 0x1B ? '.' : c == 0x1C ? '-' : c == 0x1D ? ',' : c == 0x1E ? '?' : ' '; }
        static string Text(IEnumerable<byte> b) { return new string(b.Select(c => (char)Letter(c)).ToArray()); }
        void Texts()
        {
            if (hack.B(0x048E81) == 0x22 && hack.B(0x03BB56) == 0xBF)
                for (int i = 1; i < 0x5D; i++)
                {
                    var b = hack.Bytes(hack.L(0x03BB57) + i * 19, 19); if (Hash(b) == Print(NamePrint + i)) continue;
                    int level = i <= 0x24 ? i : i - 0x24 + 0x100; string s = Text(b).Trim(); if (s == "" || rom.MapName(level) == "") continue;
                    try { rom.SetMapName(level, s); NamesDone++; } catch (ArgumentException) { Miss("Nomes que o mapa do GBA não aceita: {0}.", 1); }
                }
            if (hack.B(0x03BBD8) != 0xBD || hack.B(0x03BC0A) != 0xBF) return;
            for (int i = 0; i < RomFile.Messages; i++)
            {
                int where = rom.MessagePlace(i), level = where & 127; if (level >= 0x60) continue;
                var b = hack.Bytes(hack.L(0x03BC0B) + hack.W(0x03BE80 + (level * 2 + (where >> 7)) * 2), 144).TakeWhile(c => c != 0xFE).ToArray(); if (b.All(c => c == 0x1F) || Hash(b) == Print(MessagePrint + level * 2 + (where >> 7))) continue;
                string s = Text(b); s = string.Join("\n", Enumerable.Range(0, 8).Select(l => l * 18 < s.Length ? s.Substring(l * 18, Math.Min(18, s.Length - l * 18)) : ""));
                try { foreach (bool alt in new[] { false, true }) if (rom.Message(i, alt) != null) rom.SetMessage(i, alt, s); MessagesDone++; } catch (ArgumentException) { Miss("Mensagens que o GBA não aceita: {0}.", 1); }
            }
        }

        List<string> Report()
        {
            var o = new List<string> { Lang.T("Trazidos: {0} fases, {1} nomes, {2} mensagens, {3} tiles, {4} cores, {5} tiles do Mario e {6} imagens de camada 3.", Levels, NamesDone, MessagesDone, Tiles, Colors, Frames, Layers3) };
            if (codeTable >= 0) o.Add(Lang.T("ASM do hack que roda dentro do GBA: {0} blocos, {1} sprites, {2} blocos condicionais e {3} partes do SMW alteradas.", Coded, Owned, Conditional, SnesCode.Patched(hack).Count));
            Miss("Patches em partes do SMW que não têm lugar no SMA2: {0}.", SnesCode.Others(hack));
            o.AddRange(missing.Select(m => Lang.T(m.Key, m.Value))); o.AddRange(failed); return o;
        }
    }
}
