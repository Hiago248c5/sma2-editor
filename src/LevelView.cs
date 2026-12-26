// Monta a fase rodando o código da própria ROM e converte o resultado em imagem. Sem dependência de janela.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Sma2Editor
{
    /// Resultado de uma montagem: imagem dos blocos e quais células cada bloco ocupou.
    public sealed class LevelImage
    {
        public int Width, Height, Screens;                       // em pixels
        public bool Vertical, Vertical2, HasObjectLayer2;
        public int[] Pixels;
        public ushort[] Tiles;                                   // Map16 da camada 1, por célula
        public List<int>[] Cells, Cells2;                        // por bloco de cada camada (sem contar saídas): y * colunas + x
        public int Columns { get { return Width / 16; } }
    }

    public sealed class LevelRenderer
    {
        const uint G = 0x03002340, StatePtr = G + 0x1C58;
        const int ExtraRom = 0x10000;                            // área só do emulador para a fase em edição
        const uint HLevel = 0x0801CB02, HEntrance = 0x0801CD54, HAfterEntrance = 0x0801D150, HRoom = 0x0801D25E, HEnd = 0x0801D4E0, HObject = 0x0800F3EE, HObjectEnd = 0x0800F5FE, BackgroundTable = 0x080F3B38, HSprites = 0x0803708C;
        readonly Gba gba;
        readonly Gba.State ready;
        readonly int romLength;
        readonly RomFile rom;
        int wanted;
        bool park;                                               // para o jogo quando ele vai criar os sprites
        uint listStart, listStart2;
        Dictionary<int, int> offsetToIndex = new Dictionary<int, int>(), offsetToIndex2 = new Dictionary<int, int>();
        List<int>[] touched = new List<int>[0], touched2 = new List<int>[0]; List<int> target;
        public List<int> SeenOffsets = new List<int>();          // para os testes

        public LevelRenderer(RomFile rom)
        {
            this.rom = rom; romLength = rom.Data.Length;
            var copy = new byte[romLength + ExtraRom];
            rom.Data.CopyTo(copy, 0);
            gba = new Gba(copy);
            foreach (uint h in new[] { HLevel, HEntrance, HRoom, HObject, HObjectEnd, HSprites }) gba.HookMap[(h - RomFile.Base) >> 1] = true;
            gba.RunFrames(20);
            gba.W8(G + 0x56B8, 1); gba.W8(G + 0x886, 0);         // pula o menu de escolha e entra no Super Mario World
            if (!gba.RunUntil(() => gba.R8(G + 0x886) == 5, 400)) throw new GbaException(Lang.T("O jogo não chegou à tela de título."));
            gba.RunFrames(200);                                 // espera a tela de título assentar
            gba.Hook = OnHook;
            ready = gba.Save();
        }

        void OnHook(uint pc)
        {
            if (pc == HLevel) gba.W16(G + 0x87C, (ushort)wanted);
            else if (pc == HEntrance) gba.R[15] = HAfterEntrance;     // sem a cena de entrada de castelo/casa
            else if (pc == HRoom) gba.R[15] = HEnd;                   // idem, na variante que troca só os dados da fase
            else if (pc == HObjectEnd) target = null;
            else if (pc == HSprites) { if (park) gba.R[15] = Spin; }
            else
            {
                uint s = gba.R32(StatePtr);
                bool second = gba.R8(s + 0x1164) != 0;               // 1 = lista da camada 2
                int off = (int)(gba.R32(s + 0x1178) - (second ? listStart2 : listStart)), idx;
                if (!second) SeenOffsets.Add(off);
                target = (second ? offsetToIndex2 : offsetToIndex).TryGetValue(off, out idx) ? (second ? touched2 : touched)[idx] : null;
            }
        }

        /// Monta a fase como está em edição (sem precisar gravar na ROM).
        public LevelImage Render(Level lv, bool layer1, bool layer2)
        {
            Load(lv, new byte[] { lv.SpriteHeader, 0xFF });
            return Run(layer1, layer2);
        }

        /// Monta a fase com os bytes exatos que estão na ROM (usado nos testes).
        public LevelImage RenderRaw(int number)
        {
            Load(number, rom.RawObjects(number), new byte[] { rom.RawSprites(number)[0], 0xFF }, null);
            return Run(true, true);
        }

        void Load(Level lv, byte[] sprites)
        {
            Load(lv.Number, lv.ObjectBytes(), sprites, lv.Objects2 == null ? null : lv.Object2Bytes());
            if (lv.Layer2Pointer == 0) return;                   // fase montada à mão: fica o fundo da ROM
            RomFile.PutTables(gba.Rom, lv);
            if (lv.Objects2 == null) BitConverter.GetBytes(lv.Layer2Pointer).CopyTo(gba.Rom, rom.L2Table + lv.Number * 4);
        }

        /// Copia a ROM para o emulador com esta fase no lugar da original.
        void Load(int number, byte[] l1, byte[] sp, byte[] l2)
        {
            if (l1.Length + sp.Length + (l2 == null ? 0 : l2.Length) + 200 > ExtraRom) throw new InvalidOperationException(Lang.T("A fase ficou grande demais."));
            Array.Copy(rom.Data, 0, gba.Rom, 0, romLength);
            l1.CopyTo(gba.Rom, romLength); sp.CopyTo(gba.Rom, romLength + l1.Length);
            listStart = (uint)(RomFile.Base + romLength); listStart2 = listStart + (uint)(l1.Length + sp.Length);
            BitConverter.GetBytes(listStart).CopyTo(gba.Rom, rom.L1Table + number * 4);
            BitConverter.GetBytes(listStart + (uint)l1.Length).CopyTo(gba.Rom, rom.SpriteTable + number * 4);
            if (l2 != null) { l2.CopyTo(gba.Rom, romLength + l1.Length + sp.Length); BitConverter.GetBytes(listStart2).CopyTo(gba.Rom, rom.L2Table + number * 4); }
            wanted = number; target = null; SeenOffsets.Clear();
            offsetToIndex = MapOffsets(l1); offsetToIndex2 = l2 == null ? new Dictionary<int, int>() : MapOffsets(l2);
            touched = offsetToIndex.Select(o => new List<int>()).ToArray(); touched2 = offsetToIndex2.Select(o => new List<int>()).ToArray();
        }

        // Sempre sem sprites: não mudam os blocos, e alguns (bolha de lava sem lava embaixo) travam o jogo no carregamento.
        LevelImage Run(bool layer1, bool layer2)
        {
            gba.Load(ready);
            gba.OnEwramWrite = a => { if (target != null && a >= 0x2800 && a < 0x5E00) target.Add(a); };
            try
            {
                gba.W8(G + 0x886, 0x21);
                if (!gba.RunUntil(() => gba.R8(G + 0x886) == 0x23, 90)) throw new GbaException(Lang.T("O jogo travou ao montar esta fase."));
                gba.RunFrames(3);
            }
            finally { gba.OnEwramWrite = null; }
            return Compose(layer1, layer2);
        }

        /// Um bloco sozinho, com os gráficos e cores de lv. null = não existe neste tileset.
        public SpriteImage RenderBlock(Level lv, int num, int size)
        {
            var t = new Level { Number = 0x105, Header = (byte[])lv.Header.Clone() };
            t.Header[0] = (byte)(t.Header[0] & 0xE0 | 2); t.Header[1] = 0;      // 3 telas, modo horizontal simples
            t.Objects.Add(new LevelObject { Num = num, Size = size, Screen = 1, X = 4, Y = 10 });
            var img = Render(t, true, false); var c = img.Cells[0]; if (c.Count == 0) return null;
            int cols = img.Columns, back = img.Pixels[0], x0 = c.Min(v => v % cols), y0 = c.Min(v => v / cols);
            var o = new SpriteImage { Width = Math.Min(16, c.Max(v => v % cols) - x0 + 1) * 16, Height = Math.Min(16, c.Max(v => v / cols) - y0 + 1) * 16 };
            o.Pixels = new int[o.Width * o.Height];
            for (int y = 0; y < o.Height; y++) for (int x = 0; x < o.Width; x++) { int p = img.Pixels[(y0 * 16 + y) * img.Width + x0 * 16 + x]; if (p != back) o.Pixels[y * o.Width + x] = p; }
            return o;                                            // toda transparente = bloco invisível
        }

        // posição de cada bloco normal dentro dos bytes, na mesma ordem de Level.Objects sem as saídas
        static Dictionary<int, int> MapOffsets(byte[] l1)
        {
            var d = new Dictionary<int, int>();
            for (int p = Level.HeaderSize; l1[p] != 0xFF; )
            {
                bool ext = (l1[p] & 0x60) == 0 && (l1[p + 1] & 0xF0) == 0;
                if (ext && l1[p + 2] == 0) { p += 4; continue; }
                if (!(ext && l1[p + 2] == 1)) d[p] = d.Count;
                p += 3;
            }
            return d;
        }

        LevelImage Compose(bool layer1, bool layer2)
        {
            uint s = gba.R32(StatePtr);
            int mode = gba.R16(s + 4), flags = gba.R16(s + 0x1E);
            var img = new LevelImage { Screens = Math.Max(1, Math.Min((int)gba.R8(s + 0x1174), Level.MaxScreens)), Vertical = (flags & 1) != 0, Vertical2 = (flags & 2) != 0 };
            img.Width = img.Vertical ? 512 : img.Screens * 256;
            img.Height = img.Vertical ? img.Screens * 256 : 432;
            img.Pixels = new int[img.Width * img.Height];
            img.Tiles = new ushort[img.Columns * img.Height / 16];
            var pal = new int[256];
            for (int i = 0; i < 256; i++)
            {
                pal[i] = Color(gba.R16(0x02012C00 + (uint)i * 2));   // paleta final, antes do clareamento da tela
            }
            for (int i = 0; i < img.Pixels.Length; i++) img.Pixels[i] = pal[0];

            bool background = gba.R8(BackgroundTable + (uint)wanted) != 0xFF;     // 0xFF = camada 2 feita de blocos
            img.HasObjectLayer2 = !background && (mode >= 1 && mode <= 8 || mode == 0xF || mode == 0x1F);
            // com a camada 2 de blocos, a memória da fase é dividida ao meio
            int pages = img.Vertical ? 28 : 32; if (img.HasObjectLayer2) pages /= 2;
            if (layer2 && background) DrawBackground(img, pal);
            if (layer2 && img.HasObjectLayer2) DrawMap(img, pal, mode, 0x080D9224, 0x080D9324, img.Vertical2, false, s, pages);
            DrawMap(img, pal, mode, 0x080D91A4, 0x080D92A4, img.Vertical, true, s, pages, layer1);

            img.Cells = CellsOf(img, touched, 0x080D91A4, img.Vertical, mode, pages);
            img.Cells2 = CellsOf(img, touched2, 0x080D9224, img.Vertical2, mode, pages);
            return img;
        }

        // endereços de memória que cada bloco escreveu -> células da fase
        List<int>[] CellsOf(LevelImage img, List<int>[] writes, uint table, bool vertical, int mode, int pages)
        {
            var cell = new Dictionary<int, int>();
            uint lo = gba.R32(table + (uint)mode * 4);
            for (int n = 0; n < Math.Min(img.Screens, pages) && writes.Length > 0; n++)
            {
                uint p = gba.R32(lo + (uint)n * 4);
                for (int c = 0; c < (vertical ? 0x200 : 0x1B0); c++)
                {
                    int x = vertical ? (c & 15) + (c >> 8) * 16 : n * 16 + (c & 15), y = vertical ? n * 16 + (c >> 4 & 15) : c >> 4;
                    if (x < img.Columns && y < img.Height / 16) cell[(int)(p & 0x3FFFF) + c] = y * img.Columns + x;
                }
            }
            return writes.Select(t => t.Where(cell.ContainsKey).Select(a => cell[a]).Distinct().ToList()).ToArray();
        }

        internal static int Color(int v) { return 255 << 24 | (v & 31) * 255 / 31 << 16 | (v >> 5 & 31) * 255 / 31 << 8 | (v >> 10 & 31) * 255 / 31; }

        internal Gba Machine { get { return gba; } }

        /// Fase vazia com os gráficos e cores de lv, parada logo antes de o jogo criar os sprites.
        internal Gba.State PrepareScene(Level lv)
        {
            var t = new Level { Number = 0x105, Header = (byte[])lv.Header.Clone() };
            t.Header[0] = (byte)(t.Header[0] & 0xE0 | 3); t.Header[1] = 0x20;
            t.Objects.Add(new LevelObject { Y = 26, Num = 0x1A, Size = 0x0F });      // lava no fundo: a bolha de lava trava o jogo sem ela
            Load(t, new byte[] { 0, 0xFF });
            BitConverter.GetBytes((ushort)0xE7FE).CopyTo(gba.Rom, (int)(Spin - RomFile.Base));     // "b ." em Thumb
            gba.Load(ready); gba.W8(G + 0x886, 0x21); park = true;
            try { if (!gba.RunUntil(() => gba.R[15] == Spin, 60)) throw new GbaException(Lang.T("O jogo travou ao preparar os sprites.")); }
            finally { park = false; }
            return gba.Save();
        }

        /// Volta à fase vazia, com esta lista de sprites para o jogo criar.
        internal void StartScene(Gba.State scene, byte[] sprites)
        {
            int at = romLength + ExtraRom - 64;
            gba.Load(scene); sprites.CopyTo(gba.Rom, at);
            gba.W32(gba.R32(StatePtr) + 0x1194, (uint)(RomFile.Base + at));
            gba.R[15] = HSprites;
        }
        uint Spin { get { return (uint)(RomFile.Base + romLength + ExtraRom - 128); } }

        void DrawMap(LevelImage img, int[] pal, int mode, uint loTab, uint hiTab, bool vertical, bool store, uint s, int pages, bool draw = true)
        {
            uint lo = gba.R32(loTab + (uint)mode * 4), hi = gba.R32(hiTab + (uint)mode * 4);
            int size = vertical ? 0x200 : 0x1B0;
            for (int n = 0; n < Math.Min(img.Screens, pages); n++)
            {
                uint pl = gba.R32(lo + (uint)n * 4), ph = gba.R32(hi + (uint)n * 4);
                for (int c = 0; c < size; c++)
                {
                    int t = gba.R8(pl + (uint)c) | (gba.R8(ph + (uint)c) & 1) << 8;
                    int x = vertical ? (c & 15) + (c >> 8) * 16 : n * 16 + (c & 15), y = vertical ? n * 16 + (c >> 4 & 15) : c >> 4;
                    if (x * 16 >= img.Width || y * 16 >= img.Height) continue;
                    if (store) img.Tiles[y * img.Columns + x] = (ushort)t;
                    if (!draw) continue;
                    // os canos coloridos (133-139) trocam de cor a cada tela
                    uint def = t >= 0x133 && t <= 0x139 ? gba.R32(0x080D9808 + (uint)(n & 3) * 4) + (uint)(t - 0x133) * 8 : gba.R32(s + 0xE8 + (uint)t * 4);
                    DrawBlock(img, pal, x * 16, y * 16, def);
                }
            }
        }

        void DrawBackground(LevelImage img, int[] pal)
        {
            for (int y = 0; y < img.Height / 16; y++)
                for (int x = 0; x < img.Columns; x++)
                {
                    uint o = (uint)((x & 16) / 16 * 0x1B0 + y % 27 * 16 + (x & 15));
                    int t = gba.R8(0x02001800 + o) | gba.R8(0x02001C00 + o) << 8;
                    DrawBlock(img, pal, x * 16, y * 16, 0x080E0B58 + (uint)t * 8);
                }
        }

        void DrawBlock(LevelImage img, int[] pal, int x, int y, uint def)
        {
            for (int q = 0; q < 4; q++)
            {
                int e = gba.R16(def + (uint)q * 2), ox = x + (q >> 1) * 8, oy = y + (q & 1) * 8, bank = (e >> 12) * 16;
                int fx = (e & 0x400) != 0 ? 7 : 0, fy = (e & 0x800) != 0 ? 7 : 0, src = (e & 0x3FF) * 32;
                for (int j = 0; j < 8; j++)
                {
                    int row = src + (j ^ fy) * 4, dst = (oy + j) * img.Width + ox;
                    for (int i = 0; i < 8; i++)
                    {
                        int k = i ^ fx, v = gba.Vram[row + (k >> 1)] >> ((k & 1) * 4) & 15;
                        if (v != 0) img.Pixels[dst + i] = pal[bank + v];
                    }
                }
            }
        }
    }
}
