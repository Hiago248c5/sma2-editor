// Formato das fases do Super Mario Advance 2 (USA) e gravação na ROM. Sem dependência de janela.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;

namespace Sma2Editor
{
    /// Um bloco da lista de objetos. Num 0 = objeto estendido (Size é o tipo); saída de tela tem Exit = true.
    public sealed class LevelObject
    {
        public int Screen, X, Y, Num, Size;      // X 0-15; Y 0-31 (em fase vertical, Y>=16 é a metade direita)
        public bool Exit; public int ExitFlags, ExitDest;
        public int Tile;                         // só no bloco direto: o bloco 16x16 (0-FF) que enche o retângulo
        internal int Flag = -1;                  // só no transplante: sinal de que o bloco condicional depende
        /// Blocos diretos (25 = página 0, 26 = página 1). O jogo não usa estes números; quem os desenha é o código de Transplant.
        public static bool IsDirect(int num) { return num == 0x25 || num == 0x26; }
        /// Quantos bytes ocupa o item que começa com a, b, c.
        public static int Length(int a, int b, int c) { int num = (a & 0x60) >> 1 | b >> 4; return num == 0 && c == 0 || IsDirect(num) ? 4 : 3; }
        public LevelObject Clone() { return (LevelObject)MemberwiseClone(); }
        /// Nestes blocos uma metade do tamanho é o tipo: 1 = a metade baixa, 2 = a metade alta, 0 = nenhuma.
        public static int KindBits(int num) { return num == 0x0F || num == 0x12 || num == 0x13 || num == 0x15 || num == 0x1E ? 1 : num == 0x10 || num == 0x17 ? 2 : 0; }
        /// Muda largura e altura sem trocar o tipo. false = não mudou nada.
        public bool Resize(int dx, int dy)
        {
            int kind = KindBits(Num), before = Size; if (Num == 0) return false;
            if (Num == 0x21) Size = Clamp(Size + dx, 255);       // chão longo: o byte inteiro é a largura
            else Size = (kind == 2 ? Size >> 4 : Clamp((Size >> 4) + dy, 15)) << 4 | (kind == 1 ? Size & 15 : Clamp((Size & 15) + dx, 15));
            return Size != before;
        }
        static int Clamp(int v, int max) { return Math.Max(0, Math.Min(max, v)); }
    }

    public sealed class LevelSprite
    {
        public int Screen, X, Y, Id, Extra;      // mesmas regras de posição dos blocos
        public int Param;                        // 4º byte, só nos sprites de HasParam
        /// O jogo lê 4 bytes, e não 3, nestes sprites (rotina 080389B0).
        public static bool HasParam(int id) { return id == 0xF9 || id == 0xFA || id == 0xFC; }
        public LevelSprite Clone() { return (LevelSprite)MemberwiseClone(); }
    }

    /// Entrada secundária: onde Mario aparece ao vir de uma saída que aponta para este número.
    public sealed class SecondaryEntrance
    {
        public int Slot; public byte[] Data = new byte[4];       // posição Y e câmera, camada 2, tela e posição X, animação
        public SecondaryEntrance Clone() { return new SecondaryEntrance { Slot = Slot, Data = (byte[])Data.Clone() }; }
    }

    public sealed class Level
    {
        public const byte ObjectBackground = 0xFF;               // "fundo" que significa camada 2 feita de blocos
        public const int HeaderSize = 7, MaxScreens = 32;
        public int Number;
        public byte[] Header = new byte[HeaderSize];
        public byte SpriteHeader;
        public List<LevelObject> Objects = new List<LevelObject>();
        public List<LevelSprite> Sprites = new List<LevelSprite>();

        public byte Background; public uint Layer2Pointer;
        public byte[] Header2 = new byte[HeaderSize];            // o jogo ignora, mas guarda-se igual
        public List<LevelObject> Objects2;                       // null = a camada 2 é uma imagem de fundo
        public byte[] Main = new byte[5], Midway = new byte[4];  // tabelas de entrada
        public int MidwayLevel;                                  // 0 = o ponto médio volta para esta mesma fase
        public List<SecondaryEntrance> Entrances = new List<SecondaryEntrance>();

        public int Mode { get { return Header[1] & 31; } }
        public int Music { get { return Header[2] >> 4; } }
        public bool Upright { get { return (Main[4] & 0x20) != 0; } }      // fase vertical
        /// Nestes modos o jogo lê a camada 2 como lista de blocos (rotina 0800F5FE).
        public static bool ModeHasObjects2(int mode) { return mode >= 1 && mode <= 8 || mode == 0xF || mode == 0x1F; }

        public Level Clone()
        {
            var c = (Level)MemberwiseClone();
            c.Header = (byte[])Header.Clone(); c.Header2 = (byte[])Header2.Clone(); c.Main = (byte[])Main.Clone(); c.Midway = (byte[])Midway.Clone();
            c.Objects = Objects.Select(o => o.Clone()).ToList(); c.Sprites = Sprites.Select(s => s.Clone()).ToList();
            c.Objects2 = Objects2 == null ? null : Objects2.Select(o => o.Clone()).ToList();
            c.Entrances = Entrances.Select(e => e.Clone()).ToList();
            return c;
        }

        /// Tudo que é gravado, em bytes: serve para saber se duas versões são iguais.
        public byte[] Fingerprint()
        {
            var o = new List<byte>(ObjectBytes()); o.AddRange(SpriteBytes()); o.Add(Background);
            o.AddRange(Objects2 != null ? Object2Bytes() : BitConverter.GetBytes(Layer2Pointer));
            o.AddRange(Main); o.AddRange(Midway); o.AddRange(BitConverter.GetBytes(MidwayLevel));
            foreach (var e in Entrances.OrderBy(q => q.Slot)) { o.AddRange(BitConverter.GetBytes(e.Slot)); o.AddRange(e.Data); }
            return o.ToArray();
        }

        public static Level Parse(int number, byte[] l1, byte[] spr)
        {
            var lv = new Level { Number = number };
            Array.Copy(l1, lv.Header, HeaderSize);
            lv.Objects = ParseObjects(l1);
            lv.SpriteHeader = spr[0];
            for (int p = 1; spr[p] != 0xFF; p += LevelSprite.HasParam(spr[p + 2]) ? 4 : 3)
                lv.Sprites.Add(new LevelSprite
                {
                    Param = LevelSprite.HasParam(spr[p + 2]) ? spr[p + 3] : 0,
                    Y = spr[p] >> 4 | (spr[p] & 1) << 4, Extra = spr[p] >> 2 & 3,
                    Screen = (spr[p + 1] & 15) | (spr[p] & 2) << 3, X = spr[p + 1] >> 4, Id = spr[p + 2]
                });
            return lv;
        }

        public static List<LevelObject> ParseObjects(byte[] l1)
        {
            var list = new List<LevelObject>();
            int p = HeaderSize, screen = 0;
            while (l1[p] != 0xFF)
            {
                int a = l1[p], b = l1[p + 1], c = l1[p + 2], num = (a & 0x60) >> 1 | b >> 4;
                p += 3;
                if ((a & 0x80) != 0) screen++;
                if (num == 0 && c == 0) { list.Add(new LevelObject { Exit = true, Screen = a & 0x1F, ExitFlags = b & 15, ExitDest = l1[p++] }); continue; }
                if (num == 0 && c == 1) { screen = a & 0x1F; continue; }
                list.Add(new LevelObject { Screen = screen, X = b & 15, Y = a & 0x1F, Num = num, Size = c, Tile = LevelObject.IsDirect(num) ? l1[p++] : 0 });
            }
            return list;
        }

        // Posição na fase, em células de 16x16. Em fase vertical os sprites guardam os eixos trocados.
        public static Point CellOf(LevelObject b, bool vertical)
        {
            return vertical ? new Point(b.X + (b.Y & 16), b.Screen * 16 + (b.Y & 15)) : new Point(b.Screen * 16 + b.X, b.Y);
        }
        public static Point CellOf(LevelSprite s, bool vertical)
        {
            return vertical ? new Point(s.Y, s.Screen * 16 + s.X) : new Point(s.Screen * 16 + s.X, s.Y);
        }
        public static void Place(LevelObject b, Point c, bool vertical)
        {
            if (vertical) { b.X = c.X & 15; b.Screen = c.Y >> 4; b.Y = (c.X & 16) | (c.Y & 15); }
            else { b.X = c.X & 15; b.Screen = c.X >> 4; b.Y = c.Y; }
        }
        public static void Place(LevelSprite s, Point c, bool vertical)
        {
            int along = vertical ? c.Y : c.X;
            s.Screen = along >> 4; s.X = along & 15; s.Y = vertical ? c.X : c.Y;
        }

        public byte[] ObjectBytes() { return Serialize(Header, Objects); }
        public byte[] Object2Bytes() { return Serialize(Header2, Objects2); }

        static byte[] Serialize(byte[] header, List<LevelObject> objects)
        {
            var o = new List<byte>(header);
            int screen = 0;
            foreach (var b in objects)
            {
                if (b.Exit) { o.Add((byte)b.Screen); o.Add((byte)b.ExitFlags); o.Add(0); o.Add((byte)b.ExitDest); continue; }
                int flag = 0;
                if (b.Screen == screen + 1) flag = 0x80;
                else if (b.Screen != screen) { o.Add((byte)b.Screen); o.Add(0); o.Add(1); }
                screen = b.Screen;
                int first = flag | (b.Num & 0x30) << 1 | b.Y;
                // 0xFF no primeiro byte seria lido como fim da fase: usa salto de tela no lugar do bit 7.
                if (first == 0xFF) { o.Add((byte)b.Screen); o.Add(0); o.Add(1); first = 0x7F; }
                o.Add((byte)first); o.Add((byte)(b.Num << 4 | b.X)); o.Add((byte)b.Size);
                if (LevelObject.IsDirect(b.Num)) o.Add((byte)b.Tile);
            }
            o.Add(0xFF);
            return o.ToArray();
        }

        public byte[] SpriteBytes()
        {
            var o = new List<byte> { SpriteHeader };
            foreach (var s in Sprites.OrderBy(q => q.Screen * 16 + q.X))      // fora desta ordem o jogo trava ao carregar
            {
                o.Add((byte)((s.Y & 15) << 4 | s.Extra << 2 | (s.Screen & 16) >> 3 | s.Y >> 4));
                o.Add((byte)(s.X << 4 | s.Screen & 15)); o.Add((byte)s.Id);
                if (LevelSprite.HasParam(s.Id)) o.Add((byte)s.Param);
            }
            o.Add(0xFF);
            return o.ToArray();
        }
    }

    public sealed class RomFile
    {
        public const int Levels = 512, Base = 0x08000000;
        const int BackgroundTable = 0xF3B38, MainTable = 0xF3D44, SecondTable = 0xF4744, MidwayLevelTable = 0xF5354, MidwayTable = 0xF5754;
        const int MusicRef = 0xF044, SongRef = 0x3D84, MessageTable = 0xD7540, AltMessageTable = 0xD75D0;
        public const int Messages = 36, FirstExtraMusic = 10;
        const int L1Ref = 0x1C604, L2Ref = 0x1C60C, SprRef = 0x1C618, CutsceneL1 = 0xDDDC0, CutsceneL2 = 0xDDDF4;
        const uint Tag = 0x564C3253;             // "S2LV": marca os blocos gravados pelo editor
        public byte[] Data;
        public readonly int L1Table, L2Table; internal readonly int SpriteTable;

        public RomFile(byte[] data)
        {
            if (data.Length < 0x400000 || data.Length > 0x2000000 || data[0xAC] != 'A' || data[0xAD] != 'A' || data[0xAE] != '2' || data[0xAF] != 'E')
                throw new InvalidDataException(Lang.T("Esta não é a ROM do Super Mario Advance 2 versão USA (código AA2E)."));
            Data = data;
            L1Table = Ptr(L1Ref); L2Table = Ptr(L2Ref); SpriteTable = Ptr(SprRef);
            foreach (int t in new[] { L1Table, L2Table, SpriteTable })
                if (t < 0 || t + Levels * 4 > data.Length) throw new InvalidDataException(Lang.T("As tabelas de fases desta ROM não estão no lugar esperado."));
        }

        public uint U32(int o) { return BitConverter.ToUInt32(Data, o); }
        /// Lê um ponteiro da ROM; -1 se não apontar para dentro dela.
        public int Ptr(int o) { long p = (long)U32(o) - Base; return p >= 0 && p < Data.Length ? (int)p : -1; }
        internal void SetPtr(int o, int target) { BitConverter.GetBytes((uint)(target + Base)).CopyTo(Data, o); }

        public byte[] RawObjects(int level) { return Slice(Ptr(L1Table + level * 4), true); }
        public byte[] RawSprites(int level) { return Slice(Ptr(SpriteTable + level * 4), false); }
        public Level Read(int level)
        {
            var lv = Level.Parse(level, RawObjects(level), RawSprites(level));
            lv.Background = Data[BackgroundTable + level]; lv.Layer2Pointer = U32(L2Table + level * 4);
            for (int i = 0; i < 5; i++) lv.Main[i] = Data[MainTable + i * Levels + level];
            for (int i = 0; i < 4; i++) lv.Midway[i] = Data[MidwayTable + i * Levels + level];
            lv.MidwayLevel = Data[MidwayLevelTable + level * 2] | Data[MidwayLevelTable + level * 2 + 1] << 8;
            for (int s = level & 0x100; s < (level & 0x100) + 0x100; s++)
                if (Data[SecondTable + s] == (level & 0xFF) && SecondData(s).Any(b => b != 0)) lv.Entrances.Add(new SecondaryEntrance { Slot = s, Data = SecondData(s) });
            LoadLayer2(lv);
            return lv;
        }

        /// Grava os dados de tamanho fixo: fundo, entrada principal e ponto médio.
        internal static void PutTables(byte[] data, Level lv)
        {
            data[BackgroundTable + lv.Number] = lv.Background;
            for (int i = 0; i < 5; i++) data[MainTable + i * Levels + lv.Number] = lv.Main[i];
            for (int i = 0; i < 4; i++) data[MidwayTable + i * Levels + lv.Number] = lv.Midway[i];
            BitConverter.GetBytes((ushort)lv.MidwayLevel).CopyTo(data, MidwayLevelTable + lv.Number * 2);
        }

        /// Lê os blocos da camada 2, quando a fase usa blocos no lugar de um fundo.
        public void LoadLayer2(Level lv)
        {
            lv.Objects2 = null;
            if (lv.Background != Level.ObjectBackground || !Level.ModeHasObjects2(lv.Mode)) return;
            var raw = Slice((int)(lv.Layer2Pointer - Base), true);
            Array.Copy(raw, lv.Header2, Level.HeaderSize); lv.Objects2 = Level.ParseObjects(raw);
        }

        internal byte[] SecondData(int slot) { return Enumerable.Range(1, 4).Select(i => Data[SecondTable + i * Levels + slot]).ToArray(); }
        public bool HasEntrance(int slot) { return Data[SecondTable + slot] != 0 || SecondData(slot).Any(b => b != 0); }
        /// Fase onde cai uma entrada secundária.
        public int EntranceLevel(int slot) { return slot & 0x100 | Data[SecondTable + slot]; }

        /// Um número de entrada secundária que ninguém usa, na mesma metade (000-0FF ou 100-1FF) da fase. -1 se não houver.
        public int FreeEntrance(Level current)
        {
            int page = current.Number & 0x100;
            var used = new HashSet<int>(current.Entrances.Select(e => e.Slot));
            for (int n = page; n < page + 0x100; n++)
                foreach (var b in n == current.Number ? current.Objects : Level.ParseObjects(RawObjects(n)))
                    if (b.Exit && (b.ExitFlags & 2) != 0) used.Add(page | b.ExitDest);
            for (int s = page + 0xFF; s > page; s--)
                if (!used.Contains(s) && Data[SecondTable + s] == 0 && SecondData(s).All(b => b == 0)) return s;
            return -1;
        }

        // ---------- posição das entradas ----------
        // O jogo só aceita as posições destas tabelas, mais a tela.
        int StartY(int i) { return Data[0xF21A2 + i] << 8 | Data[0xF2192 + i]; }
        int StartX(int i) { return Data[0xF21CA + i] << 8 | Data[0xF21B2 + i]; }
        int CameraY(int i) { return BitConverter.ToInt16(Data, 0xF2176 + i * 2) + 0x38; }

        static bool Upright(Level lv) { return (lv.Main[4] & 0x20) != 0; }
        Point Spot(bool vertical, int y, int x, int screen) { return vertical ? new Point(StartX(x) & 255, StartY(y) & 255 | screen << 8) : new Point(StartX(x) & 255 | screen << 8, StartY(y)); }

        /// Posição de Mario em pixels (canto de cima; os pés ficam 32 pixels abaixo).
        public Point MainSpot(Level lv) { return Spot(Upright(lv), lv.Main[0] & 15, lv.Main[1] & 3, lv.Main[4] & 31); }
        public Point EntranceSpot(Level lv, SecondaryEntrance e) { return Spot(Upright(lv), e.Data[0] & 15, e.Data[2] >> 5 & 3, e.Data[2] & 31); }
        public Point MidwaySpot(Level lv)
        {
            int x = lv.Midway[1] % 24;
            return Upright(lv) ? new Point(StartX(x), StartY(lv.Midway[0] & 15) & 255 | (lv.Main[4] & 31) << 8) : new Point(StartX(x) | (lv.Midway[2] >> 4) << 8, StartY(lv.Midway[0] & 15));
        }

        int Nearest(int count, Func<int, int> value, int target) { return Enumerable.Range(0, count).OrderBy(i => Math.Abs(value(i) - target)).First(); }
        void FindSpot(bool vertical, Point p, int xs, out int y, out int x, out int screen, out int camera)
        {
            screen = Math.Max(0, Math.Min(31, (vertical ? p.Y : p.X) >> 8));
            int ty = vertical ? p.Y - (screen << 8) : p.Y, tx = vertical ? p.X : p.X - (screen << 8);
            y = Nearest(16, i => vertical ? StartY(i) & 255 : StartY(i), ty);
            x = Nearest(xs, i => vertical || xs > 4 ? StartX(i) : StartX(i) & 255, tx);
            int want = Math.Max(0, Math.Min(248, (vertical ? StartY(y) & 255 : StartY(y)) - 104));
            camera = Nearest(7, i => CameraY(i) & 255, want);
        }
        public void MoveMain(Level lv, Point p)
        {
            int y, x, s, c; FindSpot(Upright(lv), p, 4, out y, out x, out s, out c);
            lv.Main[0] = (byte)(lv.Main[0] & 0xF0 | y); lv.Main[1] = (byte)(lv.Main[1] & 0xFC | x);
            lv.Main[3] = (byte)(lv.Main[3] & 0xF0 | c); lv.Main[4] = (byte)(lv.Main[4] & 0xE0 | s);
        }
        public void MoveEntrance(Level lv, SecondaryEntrance e, Point p)
        {
            int y, x, s, c; FindSpot(Upright(lv), p, 4, out y, out x, out s, out c);
            e.Data[0] = (byte)(c << 4 | y); e.Data[2] = (byte)(x << 5 | s);
        }
        public void MoveMidway(Level lv, Point p)
        {
            int y, x, s, c; bool v = Upright(lv);
            if (v) p.Y = p.Y & 255 | (lv.Main[4] & 31) << 8;     // em fase vertical o jogo usa a tela da entrada principal
            else p.X = Math.Min(p.X, 0xFFF);                     // só há 4 bits para a tela
            FindSpot(v, p, 4, out y, out x, out s, out c);
            lv.Midway[0] = (byte)(lv.Midway[0] & 0xF0 | y); lv.Midway[1] = (byte)x; lv.Midway[3] = (byte)(lv.Midway[3] & 0xF0 | c);
            if (!v) lv.Midway[2] = (byte)(s << 4 | lv.Midway[2] & 15);
        }

        /// Troca o modo e acerta o que depende dele (direção das entradas).
        public void SetMode(Level lv, int mode)
        {
            lv.Header[1] = (byte)(lv.Header[1] & 0xE0 | mode);
            lv.Main[4] = (byte)(lv.Main[4] & 0x9F | (Data[0xD9604 + mode] & 3) << 5);
        }

        /// Troca o fundo. Com ObjectBackground, a camada 2 passa a ser de blocos (começa vazia se a fase não tinha).
        public void SetBackground(Level lv, int id)
        {
            bool vertical = (Data[0xD9604 + lv.Mode] & 1) != 0;
            if (id == Level.ObjectBackground)
            {
                if (!Level.ModeHasObjects2(lv.Mode)) SetMode(lv, vertical ? 7 : 1);     // sem colisão, como um fundo; 8 e 2 são os mesmos com colisão
                if (lv.Objects2 == null) lv.Objects2 = new List<LevelObject>();
                lv.Header2 = (byte[])lv.Header.Clone();
            }
            else
            {
                if (Level.ModeHasObjects2(lv.Mode)) SetMode(lv, vertical ? 0xA : 0);
                lv.Objects2 = null; lv.Layer2Pointer = Backgrounds[id];
            }
            lv.Background = (byte)id;
        }
        // imagens de fundo da ROM original, na ordem dos números de fundo
        static readonly uint[] Backgrounds = { 0x080E42D0, 0x080E4489, 0x080E4641, 0x080E4714, 0x080E4824, 0x080E4929, 0x080E4AD3, 0x080E4E42, 0x080E5044, 0x080E5054, 0x080E5190, 0x080E52BE, 0x080E52CE, 0x080E564E, 0x080E59D2, 0x080E5CD0, 0x080E5EC5, 0x080E61AA };

        byte[] Slice(int start, bool objects)
        {
            if (start < 0) throw new InvalidDataException(Lang.T("Ponteiro de fase inválido."));
            int p = start + (objects ? Level.HeaderSize : 1);
            while (true)
            {
                if (p + 4 >= Data.Length || p - start > 0x4000) throw new InvalidDataException(Lang.T("Dados da fase corrompidos (sem marca de fim)."));
                if (Data[p] == 0xFF) break;
                p += objects ? LevelObject.Length(Data[p], Data[p + 1], Data[p + 2]) : LevelSprite.HasParam(Data[p + 2]) ? 4 : 3;
            }
            var r = new byte[p + 1 - start];
            Array.Copy(Data, start, r, 0, r.Length);
            return r;
        }

        /// Grava a fase na ROM em memória. Reaproveita o lugar antigo só se couber e ninguém mais usar.
        public void Write(Level lv)
        {
            byte[] keep = (byte[])Data.Clone();
            try
            {
                Put(L1Table + lv.Number * 4, RawObjects(lv.Number), lv.ObjectBytes());
                Put(SpriteTable + lv.Number * 4, RawSprites(lv.Number), lv.SpriteBytes());
                if (lv.Objects2 == null) BitConverter.GetBytes(lv.Layer2Pointer).CopyTo(Data, L2Table + lv.Number * 4);
                else
                {
                    var before = Read(lv.Number); int slot = L2Table + lv.Number * 4;
                    if (before.Objects2 != null) { if (!before.Object2Bytes().SequenceEqual(lv.Object2Bytes())) Put(slot, Slice(Ptr(slot), true), lv.Object2Bytes()); }
                    else { var now = lv.Object2Bytes(); int at = Allocate(now.Length, slot); SetPtr(slot, at); now.CopyTo(Data, at); }
                }
                PutTables(Data, lv);
                foreach (var e in Read(lv.Number).Entrances.Where(q => lv.Entrances.All(n => n.Slot != q.Slot)))
                    for (int i = 0; i < 5; i++) Data[SecondTable + i * Levels + e.Slot] = 0;
                foreach (var e in lv.Entrances)
                {
                    Data[SecondTable + e.Slot] = (byte)lv.Number;
                    for (int i = 0; i < 4; i++) Data[SecondTable + (i + 1) * Levels + e.Slot] = e.Data[i];
                }
                if (lv.Music >= FirstExtraMusic) InstallExtraMusic();
            }
            catch { Data = keep; throw; }
        }

        IEnumerable<int> PointerSlots()
        {
            foreach (int t in new[] { L1Table, L2Table, SpriteTable })
                for (int i = 0; i < Levels; i++) yield return t + i * 4;
            foreach (int t in new[] { CutsceneL1, CutsceneL2 })
                for (int i = 0; i < 13; i++) yield return t + i * 4;
            foreach (int t in new[] { MessageTable, AltMessageTable })
                for (int i = 0; i < Messages; i++) yield return t + i * 4;
            yield return MusicRef; yield return SongRef;
        }

        // ---------- músicas ----------
        // O jogo tem 10 músicas de fase, mas o cabeçalho aceita 16: as 6 que sobram tocam músicas dos mapas.
        static readonly byte[] ExtraIds = { 0x13, 0x14, 0x15, 0x19, 0x1A, 0x1B };      // finais 6, 7 e 8 ligam o eco de caverna e castelo
        static readonly ushort[] ExtraSongs = { 0x03, 0x1C, 0x1E, 0x1D, 0x1B, 0x19 };
        public void InstallExtraMusic()
        {
            int music = Ptr(MusicRef), songs = Ptr(SongRef);
            if (Data[music + FirstExtraMusic] == ExtraIds[0]) return;
            var ids = new byte[16]; Array.Copy(Data, music, ids, 0, FirstExtraMusic); ExtraIds.CopyTo(ids, FirstExtraMusic);
            var list = new byte[64]; Array.Copy(Data, songs, list, 0, 0x13 * 2);
            for (int i = 0; i < 6; i++) BitConverter.GetBytes(ExtraSongs[i]).CopyTo(list, ExtraIds[i] * 2);
            int at = Allocate(ids.Length, MusicRef); ids.CopyTo(Data, at); SetPtr(MusicRef, at);
            at = Allocate(list.Length, SongRef); list.CopyTo(Data, at); SetPtr(SongRef, at);
        }

        // ---------- textos ----------
        static readonly Dictionary<int, char> Text = BuildText();
        static Dictionary<int, char> BuildText()
        {
            var d = new Dictionary<int, char>();
            Action<int, string> add = (at, s) => { for (int i = 0; i < s.Length; i++) d[at + i] = s[i]; };
            add(0, "ABCDEFGHIJKLMNOPQRSTUVWXYZ!.-,"); add(0x1E, "? "); add(0x20, "ÉäöüßâàçéèêîôùáíñóúÃ¿"); d.Remove(0x33); add(0x33, "¿¡ºªÄÖÜÁÍÑÓÚ");
            add(0x40, "abcdefghijklmnopqrstuvwxyz#()"); d[0x5E] = '·'; add(0x64, "1234567'"); d[0x6F] = '+';
            return d;
        }
        public string Message(int index, bool alt)
        {
            int p = Ptr((alt ? AltMessageTable : MessageTable) + index * 4); if (p < 0) return null;
            var s = new StringBuilder();
            for (int lines = 0; lines < 8; p++)
            {
                char c; s.Append(Text.TryGetValue(Data[p] & 127, out c) ? c.ToString() : "{" + (Data[p] & 127).ToString("X2") + "}");
                if (Data[p] >= 128) { lines++; s.Append('\n'); }
            }
            return s.ToString();
        }
        /// "Fase - " de onde a mensagem aparece, se o jogo a liga a uma fase.
        public string MessageLevel(int index, string[] names)
        {
            if (index >= 0x23) return "";
            int main = Data[0xD6374 + index] & 127, level = main <= 0x24 ? main : main - 0x24 + 0x100;
            return main == 0 || names[level] == null ? "" : names[level] + " - ";
        }
        /// Fase (numeração do mapa) nos 7 bits de baixo; bit 7 = segunda mensagem da fase.
        internal int MessagePlace(int index) { return index < 0x23 ? Data[0xD6374 + index] : 0x7F; }
        /// Grava uma mensagem de até 8 linhas de 24 letras. Lança ArgumentException com o motivo se não couber.
        public void SetMessage(int index, bool alt, string text)
        {
            var o = new List<byte>(); var lines = text.Replace("\r", "").TrimEnd('\n').Split('\n');
            if (lines.Length > 8) throw new ArgumentException(Lang.T("A mensagem tem {0} linhas. O máximo é 8.", lines.Length));
            for (int i = 0; i < 8; i++)
            {
                string l = i < lines.Length ? lines[i].TrimEnd() : ""; int start = o.Count; if (l == "") l = " ";
                for (int k = 0; k < l.Length; k++)
                {
                    int code;
                    if (l[k] == '{' && k + 3 < l.Length && l[k + 3] == '}' && int.TryParse(l.Substring(k + 1, 2), System.Globalization.NumberStyles.AllowHexSpecifier, null, out code) && code < 128) k += 3;
                    else
                    {
                        if (!Text.ContainsValue(l[k])) throw new ArgumentException(Lang.T("O jogo não tem a letra {0} (linha {1}).", l[k], i + 1));
                        code = Text.First(q => q.Value == l[k]).Key;
                    }
                    o.Add((byte)code);
                }
                if (o.Count - start > 24) throw new ArgumentException(Lang.T("A linha {0} tem {1} letras. O máximo é 24.", i + 1, o.Count - start));
                o[o.Count - 1] |= 128;
            }
            int slot = (alt ? AltMessageTable : MessageTable) + index * 4, p = Ptr(slot), end = p;
            for (int n = 0; n < 8; end++) if (Data[end] >= 128) n++;
            Put(slot, Data.Skip(p).Take(end - p).ToArray(), o.ToArray());
        }

        // 19 letras por nome; a última tem o bit 15 ligado
        static int NameAt(byte[] d, int level) { int i = level < 0x100 ? level : level - 0x100 + 0x24; return level == 0 || level == 0x100 || level < 0x100 && i > 0x24 || i > 0x5C ? -1 : 0xF7054 + d[0xF6312 + i * 2] * 38; }
        /// Nome da fase no mapa; "" se ela não tem.
        public string MapName(int level)
        {
            int at = NameAt(Data, level); var s = new StringBuilder(); if (at < 0) return "";
            for (int k = 0; k < 19; k++)
            {
                int tile = BitConverter.ToUInt16(Data, at + k * 2) & 0x3FF; char c;
                s.Append(tile >= 0x100 && Text.TryGetValue(tile - 0x100, out c) ? c : ' ');
            }
            return string.Join(" ", s.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
        }
        public void SetMapName(int level, string name)
        {
            name = name.Trim().ToUpperInvariant(); int at = NameAt(Data, level); const string allowed = "ABCDEFGHIJKLMNOPQRSTUVWXYZ!.-,? #'1234567";
            if (MapName(level) == "") throw new ArgumentException(Lang.T("Esta fase não tem nome no mapa."));
            if (name.Length < 1 || name.Length > 19) throw new ArgumentException(Lang.T("O nome precisa ter de 1 a 19 letras."));
            foreach (char c in name) if (allowed.IndexOf(c) < 0) throw new ArgumentException(Lang.T("O mapa não tem a letra {0}. Use A a Z, 1 a 7 e ! . - , ? # '", c));
            for (int k = 0; k < 19; k++)
            {
                int tile = k >= name.Length ? 0 : 0x1100 | Text.First(q => q.Value == name[k]).Key | (k == name.Length - 1 ? 0x8000 : 0);
                BitConverter.GetBytes((ushort)tile).CopyTo(Data, at + k * 2);
            }
        }

        /// Nome da fase no mapa do jogo, para cada fase; as salas internas recebem o nome da fase de onde se chega nelas.
        public string[] LevelNames()
        {
            string suffix = " " + Lang.T("(sala)"); var names = new string[Levels]; var queue = new Queue<int>();
            for (int i = 1; i < 0x5D; i++)
            {
                int level = i <= 0x24 ? i : i - 0x24 + 0x100; string name = MapName(level);
                if (name != "") { names[level] = name; queue.Enqueue(level); }
            }
            while (queue.Count > 0)
            {
                int from = queue.Dequeue(); string room = names[from].EndsWith(suffix) ? names[from] : names[from] + suffix; Level lv;
                try { lv = Read(from); } catch (InvalidDataException) { continue; }
                foreach (var e in lv.Objects.Where(o => o.Exit))
                {
                    int to = from & 0x100 | e.ExitDest; if ((lv.Objects.Last(o => o.Exit).ExitFlags & 2) != 0) to = EntranceLevel(to);
                    if (names[to] == null) { names[to] = room; queue.Enqueue(to); }
                }
            }
            return names;
        }

        // ---------- teste rápido ----------
        /// Cópia da ROM que abre direto nesta fase, sem tela de título nem mapa.
        public byte[] TestRom(int level)
        {
            const uint G = 0x03002340;
            var rom = new RomFile((byte[])Data.Clone());
            int main = level < 0x100 ? Math.Min(level, 0x24) : Math.Min(level - 0x100 + 0x24, 0x5C);
            int modes = rom.Ptr(0x554), states = rom.Ptr(0x440);
            // 1) depois de 20 quadros de preparação, entra no Super Mario World
            var a = new Thumb(); a.Op(0xB500); a.Load(0, rom.U32(modes)); a.LoadHere(3, 5); a.Op(0x469E, 0x4700);
            a.Load(1, 0x0203FFF0); a.Op(0x7808, 0x3001, 0x7008, 0x2814, 0xD105); a.Load(1, G + 0x56B8); a.Op(0x2001, 0x7008); a.Load(1, G + 0x886); a.Op(0x2000, 0x7008, 0xBC01, 0x4700);
            rom.SetPtr(modes, rom.Code(a));
            // 2) no lugar da abertura e do mapa, carrega a fase com 5 vidas (sair ou morrer recomeça)
            var b = new Thumb(); b.Load(3, G); b.Op(0x6A1A, 0x329C, 0x2004, 0x8010, 0x3248, 0x2001, 0x7010);     // vidas e "arquivo iniciado" (sem isto o jogo congela)
             b.Load(0, 0x1C58); b.Op(0x181A, 0x6812); b.Load(0, 0x114B); b.Op(0x1812, 0x2000, 0x7010);
            b.Load(1, G + 0x899); b.Op(0x200F, 0x7008); b.Load(1, G + 0x89D); b.Op(0x2010, 0x7008); b.Load(1, G + 0x886); b.Op(0x2021, 0x7008, 0x4770);
            int again = rom.Code(b);
            rom.SetPtr(states + 5 * 4, again); rom.SetPtr(states + 0x1C * 4, again);
            // 3) na primeira sala, troca o número da fase, a fase do mapa e a metade (000 ou 100)
            var c = new Thumb(); c.Load(3, G); c.Op(0x4698); c.Load(1, 0x87C); c.Op(0x4441); c.Load(0, 0x1C58); c.Op(0x4440, 0x6800); c.Load(2, 0x114B); c.Op(0x1880, 0x7800, 0x2800, 0xD107);
            c.Load(0, (uint)level); c.Op(0x8008, 0x6A1A, 0x32A0); c.Load(0, (uint)main); c.Op(0x8010, 0x323E); c.Load(0, (uint)(level >> 8)); c.Op(0x7010);
            c.Op(0x2400); c.Load(0, 0x0801CB0D); c.Op(0x4700);
            int hook = rom.Code(c);
            new byte[] { 0x01, 0x4B, 0x18, 0x47, 0xC0, 0x46 }.CopyTo(rom.Data, 0x1CB02); rom.SetPtr(0x1CB08, hook);
            return rom.Data;
        }
        int Code(Thumb t) { var c = t.Bytes(0); int at = Allocate(c.Length, -1); t.Bytes((uint)(at + Base)).CopyTo(Data, at); reserved.Add(at); return at + 1; }
        readonly HashSet<int> reserved = new HashSet<int>();

        void Put(int slot, byte[] old, byte[] now)
        {
            if (old.SequenceEqual(now)) return;
            int at = Ptr(slot);
            bool shared = PointerSlots().Any(s => { int p = Ptr(s); return s != slot && p >= at && p < at + old.Length; });
            if (shared || now.Length > old.Length) { at = Allocate(now.Length, slot); SetPtr(slot, at); }
            now.CopyTo(Data, at);
        }

        /// Espaço novo: depois do último dado que não é do editor. Blocos antigos sem uso são reciclados.
        int Allocate(int size, int slot)
        {
            var targets = new HashSet<int>(PointerSlots().Where(s => s != slot).Select(Ptr)); targets.UnionWith(reserved);
            var blocks = new List<int[]>();       // início, fim, em uso
            for (int p = 0x300000; p + 12 <= Data.Length; p += 4)
            {
                if (U32(p) != Tag) continue;
                uint len = U32(p + 4);
                if (len != ~U32(p + 8) || len > 0x4000 || p + 12 + len > Data.Length) continue;
                blocks.Add(new[] { p, Align(p + 12 + (int)len), targets.Contains(p + 12) ? 1 : 0 });       // sem pular o miolo: a sobra de um bloco velho pode ter blocos em uso por cima
            }
            int foreign = Data.Length - 1;
            while (foreign >= 0)
            {
                if (Data[foreign] == 0 || Data[foreign] == 0xFF) { foreign--; continue; }
                var over = blocks.Find(q => foreign >= q[0] && foreign < q[1]); if (over == null) break;
                foreign = over[0] - 1;
            }
            int need = Align(12 + size), at = Align(foreign + 1 + 64);
            foreach (var b in blocks.Where(q => q[2] == 1 && q[1] > at).OrderBy(q => q[0]))
            {
                if (b[0] - at >= need) break;
                at = b[1];
            }
            if (at + need > Data.Length)
            {
                if (Data.Length >= 0x2000000) throw new InvalidOperationException(Lang.T("Não há mais espaço na ROM."));
                Array.Resize(ref Data, Data.Length * 2);
            }
            Array.Clear(Data, at, need);
            BitConverter.GetBytes(Tag).CopyTo(Data, at);
            BitConverter.GetBytes((uint)size).CopyTo(Data, at + 4);
            BitConverter.GetBytes(~(uint)size).CopyTo(Data, at + 8);
            return at + 12;
        }
        static int Align(int v) { return (v + 3) & ~3; }

        /// Dados fixos no fim da ROM, sem a marca do editor: Allocate nunca os recicla. O último byte não pode ser 0 nem FF.
        internal int Append(byte[] block)
        {
            int end = Data.Length; while (end > 0 && (Data[end - 1] == 0 || Data[end - 1] == 0xFF)) end--;
            int at = Align(end + 64);
            if (at + block.Length > 0x2000000) throw new InvalidOperationException(Lang.T("Não há mais espaço na ROM."));
            int size = Data.Length; while (at + block.Length > size) size *= 2;
            if (size != Data.Length) Array.Resize(ref Data, size);
            block.CopyTo(Data, at); return at;
        }
        /// Grava uma entrada secundária inteira: a fase onde cai e os 4 bytes de posição.
        internal void SetEntrance(int slot, int level, byte[] e)
        {
            Data[SecondTable + slot] = (byte)level;
            for (int i = 0; i < 4; i++) Data[SecondTable + (i + 1) * Levels + slot] = e[i];
        }
        /// Número de fundo do jogo para uma imagem de fundo dele; -1 se não for uma delas.
        internal static int BackgroundOf(uint pointer) { return Array.IndexOf(Backgrounds, pointer); }
        internal static uint BackgroundPointer(int id) { return Backgrounds[id]; }
    }

    /// Montador mínimo de código Thumb: instruções prontas mais uma lista de constantes no fim.
    sealed class Thumb
    {
        readonly List<int> ops = new List<int>(); readonly List<uint> pool = new List<uint>(); readonly List<int[]> loads = new List<int[]>(); int here = -1, hereIndex;
        public void Op(params int[] o) { ops.AddRange(o); }
        /// ldr rN, =valor
        public void Load(int reg, uint value) { loads.Add(new[] { ops.Count, reg, pool.Count }); pool.Add(value); ops.Add(0); }
        /// ldr rN, =endereço (Thumb) da instrução de índice dado neste mesmo trecho
        public void LoadHere(int reg, int index) { here = pool.Count; hereIndex = index; Load(reg, 0); }
        public byte[] Bytes(uint address)
        {
            var o = new List<int>(ops); if (o.Count % 2 != 0) o.Add(0x46C0);
            foreach (var l in loads) o[l[0]] = 0x4800 | l[1] << 8 | (o.Count * 2 + l[2] * 4 - ((l[0] * 2 + 4) & ~3)) / 4;
            if (here >= 0) pool[here] = address + (uint)hereIndex * 2 + 1;
            return o.SelectMany(v => BitConverter.GetBytes((ushort)v)).Concat(pool.SelectMany(BitConverter.GetBytes)).ToArray();
        }
    }
}
