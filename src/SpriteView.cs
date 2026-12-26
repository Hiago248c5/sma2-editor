// Desenha cada sprite deixando o próprio jogo criá-lo numa fase vazia e lendo o que ele põe na tela. Sem dependência de janela.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Sma2Editor
{
    /// Desenho de um sprite. (Left, Top) é o deslocamento em pixels a partir da célula onde ele foi colocado.
    public sealed class SpriteImage
    {
        public int Left, Top, Width, Height;
        public int[] Pixels;                                     // ARGB; 0 = transparente
    }

    public sealed class SpriteRenderer
    {
        const uint G = 0x03002340, StatePtr = G + 0x1C58, OamBuffer = 0x03002C28;
        const int Frames = 6, CellX = 8, CellY = 20;             // célula de teste, no meio da tela
        readonly LevelRenderer levels;
        string scene; Gba.State state; List<ulong> empty;

        public SpriteRenderer(LevelRenderer levels) { this.levels = levels; }

        static string SceneKey(Level lv) { return lv.Header[2] % 16 + "," + lv.Header[3] % 64 + "," + lv.Header[4] % 16 + "," + (lv.Header[0] >> 5); }
        // O jogo usa a paridade da posição para escolher variantes de alguns sprites.
        public static string Key(Level lv, LevelSprite s) { return SceneKey(lv) + ":" + s.Id + "," + s.Extra + "," + (s.X & 1) + "," + (s.Y & 1); }

        /// null = o sprite não tem desenho próprio (geradores, comandos de câmera...) ou não funciona sozinho.
        public SpriteImage Render(Level lv, LevelSprite s)
        {
            if (s.Id >= 0xEA) return null;
            var gba = levels.Machine; int x = CellX | s.X & 1, y = CellY | s.Y & 1;
            if (scene != SceneKey(lv)) { scene = null; state = levels.PrepareScene(lv); empty = Capture(gba, new byte[] { 0, 0xFF }); scene = SceneKey(lv); }
            var one = new Level(); one.Sprites.Add(new LevelSprite { Id = s.Id, Extra = s.Extra, X = x, Y = y });
            try
            {
                var list = Capture(gba, one.SpriteBytes());
                foreach (ulong o in empty) list.Remove(o);       // tira Mario e placar
                return Draw(gba, list, x * 16 - gba.R16(G + 0x8C4), y * 16 - gba.R16(G + 0x8C8));
            }
            catch (GbaException) { return null; }
        }

        List<ulong> Capture(Gba gba, byte[] sprites)
        {
            levels.StartScene(state, sprites);
            gba.RunFrames(Frames);
            var list = new List<ulong>();
            for (uint i = 0; i < 128; i++)
            {
                uint a = gba.R32(OamBuffer + i * 8); int y = (int)(a & 255);
                if ((a >> 8 & 3) == 2 || y >= 160 && y < 192) continue;
                list.Add(a | (ulong)gba.R16(OamBuffer + i * 8 + 4) << 32);
            }
            return list;
        }

        static readonly int[] Sizes = { 8, 8, 16, 16, 32, 32, 64, 64, 16, 8, 32, 8, 32, 16, 64, 32, 8, 16, 8, 32, 16, 32, 32, 64 };

        static SpriteImage Draw(Gba gba, List<ulong> list, int ox, int oy)
        {
            var parts = list.Select(o =>
            {
                int k = ((int)(o >> 14 & 3) * 4 + (int)(o >> 30 & 3)) * 2; if (k >= Sizes.Length) k = 0;
                int x = (int)(o >> 16 & 511), y = (int)(o & 255); if (x >= 256) x -= 512; if (y >= 192) y -= 256;
                return new { X = x - ox, Y = y - oy, W = Sizes[k], H = Sizes[k + 1], Tile = (int)(o >> 32 & 0x3FF), Bank = (int)(o >> 44 & 15), Pri = (int)(o >> 42 & 3), FX = (o >> 28 & 1) != 0 && (o >> 8 & 1) == 0, FY = (o >> 29 & 1) != 0 && (o >> 8 & 1) == 0 };
            }).Where(p => p.X + p.W > -112 && p.X < 112 && p.Y + p.H > -112 && p.Y < 80).ToList();
            if (parts.Count == 0) return null;
            var img = new SpriteImage { Left = parts.Min(p => p.X), Top = parts.Min(p => p.Y) };
            img.Width = parts.Max(p => p.X + p.W) - img.Left; img.Height = parts.Max(p => p.Y + p.H) - img.Top;
            img.Pixels = new int[img.Width * img.Height];
            bool linear = (gba.Io[0] & 0x40) != 0, any = false;
            // do fundo para a frente: prioridade maior e índice maior ficam atrás
            foreach (var p in Enumerable.Range(0, parts.Count).OrderByDescending(i => parts[i].Pri * 1000 + i).Select(i => parts[i]))
                for (int y = 0; y < p.H; y++)
                    for (int x = 0; x < p.W; x++)
                    {
                        int sx = p.FX ? p.W - 1 - x : x, sy = p.FY ? p.H - 1 - y : y;
                        int t = p.Tile + (sx >> 3) + (sy >> 3) * (linear ? p.W >> 3 : 32);
                        int c = gba.Vram[0x10000 + (t & 0x3FF) * 32 + (sy & 7) * 4 + ((sx & 7) >> 1)] >> ((sx & 1) * 4) & 15;
                        if (c == 0) continue;
                        any = true;
                        img.Pixels[(p.Y - img.Top + y) * img.Width + p.X - img.Left + x] = LevelRenderer.Color(gba.R16(0x02012E00 + (uint)(p.Bank * 16 + c) * 2));
                    }
            return any ? img : null;
        }
    }
}
