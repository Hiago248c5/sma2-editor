// Área onde a fase é desenhada e editada com o mouse.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Sma2Editor
{
    public enum EditMode { Blocks, Blocks2, Sprites, Marks }

    /// Converte os desenhos do núcleo em imagens de janela, uma vez só.
    static class Art
    {
        static readonly ConditionalWeakTable<SpriteImage, Bitmap> made = new ConditionalWeakTable<SpriteImage, Bitmap>();
        public static bool Empty(SpriteImage s) { return s.Pixels.All(p => p == 0); }
        public static Bitmap Of(SpriteImage s)
        {
            return made.GetValue(s, i =>
            {
                var b = new Bitmap(i.Width, i.Height, PixelFormat.Format32bppArgb);
                var d = b.LockBits(new Rectangle(0, 0, i.Width, i.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                Marshal.Copy(i.Pixels, 0, d.Scan0, i.Pixels.Length); b.UnlockBits(d); return b;
            });
        }
    }

    public sealed class Canvas : ScrollableControl
    {
        public static readonly object Start = new object(), Middle = new object();     // entrada principal e ponto médio, como itens selecionáveis
        public Level Level; public LevelImage Image;
        public RomFile Rom; public EditMode Mode; public Func<LevelSprite, SpriteImage> SpriteArt;
        public bool SpriteMode { get { return Mode == EditMode.Sprites; } }
        public bool ShowScreen, ShowCodes, ShowGrid, ShowSprites = true, ShowMarks = true;
        public string Placing;                                   // nome do item que o próximo clique coloca; null = modo de seleção
        public LevelSprite Ghost;
        public readonly HashSet<object> Selected = new HashSet<object>();
        public event Action SelectionChanged, EditStarted, Edited;
        public event Action<Point> InsertRequested;
        public event Action<string> Hover;
        int zoom = 2; Bitmap bitmap;
        Point down, last, grab, mouse; bool banding, moving, resizing, started; Rectangle band;
        static readonly Font Small = new Font("Tahoma", 7f, FontStyle.Bold);

        public Canvas()
        {
            DoubleBuffered = true; AutoScroll = true; BackColor = Color.FromArgb(40, 42, 48);
            SetStyle(ControlStyles.Selectable | ControlStyles.ResizeRedraw, true); TabStop = true;
        }

        public int Zoom
        {
            get { return zoom; }
            set
            {
                int old = zoom; zoom = Math.Max(1, Math.Min(6, value)); if (old == zoom) return;
                int cx = (ClientSize.Width / 2 - AutoScrollPosition.X) / old, cy = (ClientSize.Height / 2 - AutoScrollPosition.Y) / old;
                UpdateSize(); AutoScrollPosition = new Point(cx * zoom - ClientSize.Width / 2, cy * zoom - ClientSize.Height / 2); Invalidate();
            }
        }

        public void SetImage(LevelImage img)
        {
            if (bitmap == null || bitmap.Width != img.Width || bitmap.Height != img.Height)
            {
                if (bitmap != null) bitmap.Dispose();
                bitmap = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppRgb);
            }
            var d = bitmap.LockBits(new Rectangle(0, 0, img.Width, img.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            Marshal.Copy(img.Pixels, 0, d.Scan0, img.Pixels.Length);
            bitmap.UnlockBits(d);
            Image = img; UpdateSize(); Invalidate();
        }
        void UpdateSize() { if (Image != null) AutoScrollMinSize = new Size(Image.Width * zoom, Image.Height * zoom); }

        // ---------- posição ----------
        Point ToCell(Point p) { return new Point(FloorDiv(p.X - AutoScrollPosition.X, 16 * zoom), FloorDiv(p.Y - AutoScrollPosition.Y, 16 * zoom)); }
        static int FloorDiv(int a, int b) { return a >= 0 ? a / b : -((b - 1 - a) / b); }
        Point CellOf(object o)
        {
            var b = o as LevelObject;
            return b != null ? Level.CellOf(b, Upright) : Level.CellOf((LevelSprite)o, Image.Vertical);
        }
        /// Direção da camada em edição: a camada 2 pode ser vertical numa fase horizontal.
        public bool Upright { get { return Mode == EditMode.Blocks2 ? Image.Vertical2 : Image.Vertical; } }
        public List<LevelObject> Layer { get { return Mode == EditMode.Blocks2 && Level.Objects2 != null ? Level.Objects2 : Level.Objects; } }
        List<int>[] LayerCells { get { return Mode == EditMode.Blocks2 ? Image.Cells2 : Image.Cells; } }
        IEnumerable<LevelObject> Blocks { get { return Layer.Where(b => !b.Exit); } }

        List<int> CellsOf(LevelObject b)
        {
            int i = Blocks.ToList().IndexOf(b);
            return i >= 0 && i < LayerCells.Length ? LayerCells[i] : new List<int>();
        }
        /// Retângulo do item, em células.
        Rectangle BoxOf(object o)
        {
            var p = CellOf(o); var b = o as LevelObject;
            var cells = b == null ? null : CellsOf(b);
            if (cells == null || cells.Count == 0) return new Rectangle(p, new Size(1, 1));
            int c = Image.Columns, x0 = cells.Min(v => v % c), x1 = cells.Max(v => v % c), y0 = cells.Min(v => v / c), y1 = cells.Max(v => v / c);
            return Rectangle.FromLTRB(x0, y0, x1 + 1, y1 + 1);
        }
        IEnumerable<object> Marks
        {
            get
            {
                foreach (var b in Level.Objects.Where(q => q.Exit)) yield return b;
                foreach (var e in Level.Entrances) yield return e;
                if (HasMiddle) yield return Middle;
                yield return Start;
            }
        }
        public bool HasMiddle { get { return Level.MidwayLevel != 0 || Level.Objects.Any(b => !b.Exit && (b.Num == 0x15 && (b.Size & 15) == 0 || b.Num == 0 && b.Size == 0x46)); } }
        Point SpotOf(object o)
        {
            var e = o as SecondaryEntrance;
            return e != null ? Rom.EntranceSpot(Level, e) : o == Middle ? Rom.MidwaySpot(Level) : Rom.MainSpot(Level);
        }
        /// Área clicável do item, em pixels da janela.
        Rectangle Area(object o)
        {
            var s = o as LevelSprite; var b = o as LevelObject; int ox = AutoScrollPosition.X, oy = AutoScrollPosition.Y;
            if (s != null)
            {
                var img = SpriteArt == null ? null : SpriteArt(s); var c = CellOf(s);
                return img == null ? Px(new Rectangle(c, new Size(1, 1))) : new Rectangle((c.X * 16 + img.Left) * zoom + ox, (c.Y * 16 + img.Top) * zoom + oy, img.Width * zoom, img.Height * zoom);
            }
            if (b != null && b.Exit)
            {
                var p = Px(Image.Vertical ? new Rectangle(0, b.Screen * 16, 1, 1) : new Rectangle(b.Screen * 16, 0, 1, 1));
                return new Rectangle(new Point(p.X + 3, p.Y + 3), TextRenderer.MeasureText(ExitText(b), Small));
            }
            if (b != null) return Px(BoxOf(b));
            var m = SpotOf(o); return new Rectangle(m.X * zoom + ox, m.Y * zoom + oy, 16 * zoom, 32 * zoom);
        }
        object HitAt(Point client)
        {
            if (Mode == EditMode.Marks) return Marks.LastOrDefault(m => Area(m).Contains(client));
            var hit = HitTest(ToCell(client)); if (hit != null || !SpriteMode) return hit;
            return Level.Sprites.LastOrDefault(s =>
            {
                var img = SpriteArt == null ? null : SpriteArt(s); var r = Area(s); if (img == null || !r.Contains(client)) return false;
                return img.Pixels[(client.Y - r.Y) / zoom * img.Width + (client.X - r.X) / zoom] != 0;
            });
        }
        public object HitTest(Point cell)
        {
            if (Image == null) return null;
            if (SpriteMode) return Level.Sprites.LastOrDefault(s => CellOf(s) == cell);
            if (cell.X < 0 || cell.Y < 0 || cell.X >= Image.Columns) return null;
            int id = cell.Y * Image.Columns + cell.X; var list = Blocks.ToList();
            for (int i = list.Count - 1; i >= 0; i--)
                if (i < LayerCells.Length && (LayerCells[i].Contains(id) || LayerCells[i].Count == 0 && CellOf(list[i]) == cell)) return list[i];
            return null;
        }
        Rectangle Px(Rectangle c) { int s = 16 * zoom; return new Rectangle(c.X * s + AutoScrollPosition.X, c.Y * s + AutoScrollPosition.Y, c.Width * s, c.Height * s); }

        /// Alça de redimensionar: canto inferior direito do único bloco selecionado.
        Rectangle Grip()
        {
            var b = Selected.Count == 1 ? Selected.First() as LevelObject : null;
            if (b == null || b.Exit || b.Num == 0) return Rectangle.Empty;
            var r = Px(BoxOf(b)); return new Rectangle(r.Right - 5, r.Bottom - 5, 10, 10);
        }

        // ---------- desenho ----------
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (bitmap == null || Image == null)
            {
                TextRenderer.DrawText(g, Lang.T("Abra a ROM do Super Mario Advance 2 (USA) em Arquivo > Abrir"), new Font("Segoe UI", 13f), ClientRectangle, Color.Gainsboro, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }
            g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
            var c = e.ClipRectangle; int sx = Math.Max(0, (c.X - AutoScrollPosition.X) / zoom), sy = Math.Max(0, (c.Y - AutoScrollPosition.Y) / zoom);
            var src = Rectangle.Intersect(new Rectangle(sx, sy, c.Width / zoom + 2, c.Height / zoom + 2), new Rectangle(0, 0, Image.Width, Image.Height));
            if (src.Width > 0 && src.Height > 0)
                g.DrawImage(bitmap, new Rectangle(src.X * zoom + AutoScrollPosition.X, src.Y * zoom + AutoScrollPosition.Y, src.Width * zoom, src.Height * zoom), src, GraphicsUnit.Pixel);
            g.PixelOffsetMode = PixelOffsetMode.Default;
            if (ShowGrid) DrawGrid(g, c);
            if (ShowSprites || SpriteMode) foreach (var s in Level.Sprites) DrawSprite(g, s);
            if (ShowMarks || Mode == EditMode.Marks) foreach (var m in Marks) DrawMark(g, m);
            foreach (var o in Selected) DrawSelection(g, o);
            if (Placing != null && !moving) DrawGhost(g);
            if (ShowScreen) DrawScreen(g);
            if (banding) using (var p = new Pen(Color.White) { DashStyle = DashStyle.Dash }) g.DrawRectangle(p, band);
        }
        /// O que cabe na tela do GBA (240x160), em volta do mouse.
        Rectangle GameScreen()
        {
            int x = Math.Max(0, Math.Min(Image.Width - 240, (mouse.X - AutoScrollPosition.X) / zoom - 120)), y = Math.Max(0, Math.Min(Image.Height - 160, (mouse.Y - AutoScrollPosition.Y) / zoom - 80));
            return new Rectangle(x * zoom + AutoScrollPosition.X, y * zoom + AutoScrollPosition.Y, 240 * zoom, 160 * zoom);
        }
        void DrawScreen(Graphics g) { var r = GameScreen(); using (var p = new Pen(Color.Black, 4)) g.DrawRectangle(p, r); using (var p = new Pen(Color.White, 2)) g.DrawRectangle(p, r); }
        /// A fase inteira em tamanho real, com os sprites.
        public Bitmap Picture()
        {
            var b = new Bitmap(bitmap); int z = zoom; var at = AutoScrollPosition;
            using (var g = Graphics.FromImage(b)) foreach (var s in ShowSprites ? Level.Sprites : new List<LevelSprite>()) { var img = SpriteArt(s); var c = CellOf(s); if (img != null) g.DrawImage(Art.Of(img), c.X * 16 + img.Left, c.Y * 16 + img.Top, img.Width, img.Height); }
            return b;
        }
        void DrawGrid(Graphics g, Rectangle clip)
        {
            int s = 16 * zoom, ox = AutoScrollPosition.X, oy = AutoScrollPosition.Y, w = Image.Width * zoom + ox, h = Image.Height * zoom + oy;
            using (var thin = new Pen(Color.FromArgb(60, 255, 255, 255))) using (var thick = new Pen(Color.FromArgb(200, 255, 220, 80)))
            {
                for (int i = 0, x = ox; x <= w; i++, x += s) if (x >= clip.Left && x <= clip.Right) g.DrawLine(i % 16 == 0 ? thick : thin, x, oy, x, h);
                for (int i = 0, y = oy; y <= h; i++, y += s) if (y >= clip.Top && y <= clip.Bottom) g.DrawLine(Image.Vertical && i % 16 == 0 ? thick : thin, ox, y, w, y);
            }
        }
        void DrawSprite(Graphics g, LevelSprite s)
        {
            var img = SpriteArt == null ? null : SpriteArt(s);
            if (img != null) { g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(Art.Of(img), Area(s)); g.PixelOffsetMode = PixelOffsetMode.Default; if (ShowCodes) TextRenderer.DrawText(g, s.Id.ToString("X2") + (s.Extra != 0 ? ":" + s.Extra : ""), Small, Area(s).Location, Color.White, Color.FromArgb(200, 40, 60)); }
            else
            {
                // sem desenho no jogo (geradores, comandos) ou ainda sendo desenhado
                var r = Px(new Rectangle(CellOf(s), new Size(1, 1)));
                using (var b = new SolidBrush(Color.FromArgb(200, 200, 40, 60))) g.FillRectangle(b, r);
                g.DrawRectangle(Pens.White, r.X, r.Y, r.Width - 1, r.Height - 1);
                TextRenderer.DrawText(g, s.Id.ToString("X2"), Small, r, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
        public string ExitText(LevelObject b) { return Lang.T((b.ExitFlags & 2) != 0 ? "Saída: entrada {0}" : "Saída: fase {0}", (Level.Number & 0x100 | b.ExitDest).ToString("X3")); }
        void DrawMark(Graphics g, object m)
        {
            var r = Area(m); var b = m as LevelObject; var e = m as SecondaryEntrance;
            if (b != null) { TextRenderer.DrawText(g, ExitText(b), Small, r.Location, Color.Black, Color.FromArgb(255, 220, 80)); return; }
            var color = e != null ? Color.FromArgb(150, 90, 220) : m == Middle ? Color.FromArgb(40, 160, 90) : Color.FromArgb(220, 50, 50);
            using (var f = new SolidBrush(Color.FromArgb(Mode == EditMode.Marks ? 170 : 90, color))) g.FillRectangle(f, r);
            using (var p = new Pen(color, 2)) g.DrawRectangle(p, r);
            string text = e != null ? Lang.T("Entrada {0}", e.Slot.ToString("X3")) : Lang.T(m == Middle ? "Ponto médio" : "Início");
            TextRenderer.DrawText(g, text, Small, new Point(r.X, r.Y - 14), Color.White, color);
        }
        void DrawGhost(Graphics g)
        {
            var r = Px(new Rectangle(ToCell(mouse), new Size(1, 1)));
            if (Ghost != null && SpriteArt != null)
            {
                Level.Place(Ghost, ToCell(mouse), Image.Vertical);
                if (Inside(ToCell(mouse))) { var img = SpriteArt(Ghost); if (img != null) { g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(Art.Of(img), Area(Ghost)); g.PixelOffsetMode = PixelOffsetMode.Default; } }
            }
            using (var p = new Pen(Color.Lime, 2)) g.DrawRectangle(p, r);
            TextRenderer.DrawText(g, "+ " + Placing, Small, new Point(r.Right + 4, r.Y), Color.White, Color.FromArgb(20, 110, 40));
        }
        void DrawSelection(Graphics g, object o)
        {
            var b = o as LevelObject;
            if (b != null && !b.Exit)
                using (var f = new SolidBrush(Color.FromArgb(90, 60, 150, 255)))
                    foreach (int v in CellsOf(b)) g.FillRectangle(f, Px(new Rectangle(v % Image.Columns, v / Image.Columns, 1, 1)));
            var r = Area(o);
            using (var p = new Pen(Color.Black, 3)) g.DrawRectangle(p, r);
            using (var p = new Pen(Color.FromArgb(255, 235, 60))) g.DrawRectangle(p, r);
            var h = Grip(); if (!h.IsEmpty) { g.FillRectangle(Brushes.White, h); g.DrawRectangle(Pens.Black, h); }
        }

        // ---------- mouse ----------
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            if (Image == null) return;
            down = mouse = e.Location; last = ToCell(down); started = false;
            bool insert = e.Button == MouseButtons.Right || e.Button == MouseButtons.Left && Placing != null && !Grip().Contains(down);
            if (insert)
            {
                if (Mode == EditMode.Marks) return;
                InsertRequested(last); moving = started = Selected.Count > 0; Invalidate(); return;     // ainda dá para arrastar antes de soltar
            }
            if (e.Button != MouseButtons.Left) return;
            if (Grip().Contains(down)) { resizing = true; return; }
            var hit = HitAt(down); bool ctrl = (ModifierKeys & Keys.Control) != 0 && Mode != EditMode.Marks;
            if (hit == null) { if (!ctrl) Selected.Clear(); if (Mode != EditMode.Marks) { banding = true; band = new Rectangle(down, Size.Empty); } }
            else if (ctrl) { if (!Selected.Remove(hit)) Selected.Add(hit); }
            else { if (!Selected.Contains(hit)) { Selected.Clear(); Selected.Add(hit); } moving = true; }
            if (moving && Mode == EditMode.Marks) { var r = Area(hit); grab = new Point(down.X - r.X, down.Y - r.Y); }
            SelectionChanged(); Invalidate();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (Image == null) return;
            var cell = ToCell(e.Location);
            if (ShowScreen || Placing != null && ToCell(mouse) != cell) Invalidate();
            mouse = e.Location;
            if (banding) { band = Rectangle.FromLTRB(Math.Min(down.X, e.X), Math.Min(down.Y, e.Y), Math.Max(down.X, e.X), Math.Max(down.Y, e.Y)); Invalidate(); return; }
            if (cell != last && (moving || resizing))
            {
                int dx = cell.X - last.X, dy = cell.Y - last.Y;
                if (!started) { started = true; EditStarted(); }
                if (moving && Mode == EditMode.Marks) { last = cell; MoveMark(Selected.First(), new Point((e.X - grab.X - AutoScrollPosition.X) / zoom, (e.Y - grab.Y - AutoScrollPosition.Y) / zoom), cell); Edited(); }
                else if (resizing ? ResizeSelection(dx, dy) : MoveSelection(dx, dy)) { last = cell; Edited(); }
            }
            if (!moving && !resizing)
            {
                Cursor = Grip().Contains(e.Location) ? Cursors.SizeNWSE : Placing != null ? Cursors.Cross : Cursors.Default;
                var hit = HitAt(e.Location); var b = hit as LevelObject; var s = hit as LevelSprite;
                Hover("X " + cell.X + "  Y " + cell.Y + (b != null && !b.Exit ? "   " + Lang.T(b.Num == 0 ? "Bloco especial {0}: " : "Bloco {0}: ", (b.Num == 0 ? b.Size : b.Num).ToString("X2")) + Names.Object(b.Num, b.Size)
                    : s != null ? "   " + Lang.T("Sprite {0}: ", s.Id.ToString("X2")) + Names.Sprite(s.Id) : "") + (Placing != null ? "      " + Lang.T("Clique na fase para colocar: {0}   (Esc para parar)", Placing) : ""));
            }
        }
        /// O jogo só aceita algumas posições; a marca vai para a mais próxima.
        void MoveMark(object m, Point p, Point cell)
        {
            var b = m as LevelObject; var e = m as SecondaryEntrance;
            if (b != null) b.Screen = Math.Max(0, Math.Min(31, (Image.Vertical ? cell.Y : cell.X) / 16));
            else if (e != null) Rom.MoveEntrance(Level, e, p);
            else if (m == Middle) Rom.MoveMidway(Level, p);
            else Rom.MoveMain(Level, p);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (banding)
            {
                banding = false;
                foreach (var o in SpriteMode ? Level.Sprites.Cast<object>() : Blocks.Cast<object>())
                    if (band.IntersectsWith(Area(o))) Selected.Add(o);
                SelectionChanged(); Invalidate();
            }
            moving = resizing = false;
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if ((ModifierKeys & Keys.Control) != 0) { Zoom += Math.Sign(e.Delta); return; }
            if ((ModifierKeys & Keys.Shift) != 0 || Image != null && !Image.Vertical && Image.Height * zoom <= ClientSize.Height)
                AutoScrollPosition = new Point(-AutoScrollPosition.X - e.Delta, -AutoScrollPosition.Y);
            else base.OnMouseWheel(e);
            Invalidate();
        }
        protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }

        /// Move tudo junto; se algum item sairia da fase, não move nada.
        public bool MoveSelection(int dx, int dy)
        {
            if (dx == 0 && dy == 0 || Selected.Count == 0 || Mode == EditMode.Marks) return false;
            var to = Selected.ToDictionary(o => o, o => { var p = CellOf(o); return new Point(p.X + dx, p.Y + dy); });
            if (to.Values.Any(p => !Inside(p))) return false;
            foreach (var t in to)
            {
                var b = t.Key as LevelObject;
                if (b != null) Level.Place(b, t.Value, Upright); else Level.Place((LevelSprite)t.Key, t.Value, Image.Vertical);
            }
            return true;
        }
        public bool Inside(Point p) { return p.X >= 0 && p.Y >= 0 && p.X < Image.Columns && p.Y < Image.Height / 16; }

        public bool ResizeSelection(int dx, int dy)
        {
            bool any = false;
            foreach (var b in Selected.OfType<LevelObject>().Where(q => !q.Exit)) any |= b.Resize(dx, dy);
            return any;
        }
    }
}
