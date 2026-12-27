// Janela principal: menus, listas, cabeçalho, desfazer e arquivos.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows.Forms;

namespace Sma2Editor
{
    public sealed class MainForm : Form
    {
        const string CleanSha1 = "5101DDF223D1D918928FE1F306B63A42ADA14A5E";
        static readonly string ConfigFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Sma2Editor.cfg");

        /// Um campo da fase escolhido por lista. Get/Set trabalham com o número gravado.
        sealed class Field { public string Name; public string[] Options; public Func<Level, int> Get; public Action<Level, int> Set; public ComboBox Box; }
        sealed class Item
        {
            public int Num, Size; public bool Sprite;
            public string Code { get { return !Sprite && Num == 0 ? "E" + Size.ToString("X2") : Num.ToString("X2"); } }
            public string Title { get { return Sprite ? Names.Sprite(Num) : Names.Object(Num, Size); } }
            public override string ToString() { return Code + "  " + Title; }
        }
        sealed class Choice { public int Value; public string Text; public override string ToString() { return Text; } }

        readonly Canvas canvas = new Canvas { Dock = DockStyle.Fill };
        readonly TabControl tabs = new TabControl { Dock = DockStyle.Fill };
        readonly ListBox blockList = NewList(), spriteList = NewList(), markList = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false };
        readonly List<Item> allBlocks = new List<Item>(), allSprites = new List<Item>();
        readonly TextBox blockFilter = new TextBox { Dock = DockStyle.Top }, spriteFilter = new TextBox { Dock = DockStyle.Top };
        readonly CheckBox onlyFits = new CheckBox { Dock = DockStyle.Top, Height = 24, Text = Lang.T("Só os que combinam com os gráficos desta fase"), Checked = true };
        readonly ComboBox layerBox = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
        readonly Label spriteInfo = new Label { Dock = DockStyle.Bottom, Height = 54, Padding = new Padding(4) }, blockInfo = new Label { Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(4), Text = Lang.T("Clique num bloco e depois clique na fase para colocar.") };
        readonly ToolStripComboBox levelList = new ToolStripComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = 270, MaxDropDownItems = 30 };
        readonly ToolStripButton selectTool = new ToolStripButton(Lang.T("Selecionar")) { DisplayStyle = ToolStripItemDisplayStyle.Text }, placeTool = new ToolStripButton(Lang.T("+ Colocar")) { DisplayStyle = ToolStripItemDisplayStyle.Text };
        readonly System.Windows.Forms.Timer artTimer = new System.Windows.Forms.Timer { Interval = 120 };
        // detalhes da entrada ou saída escolhida
        readonly ComboBox animBox = Combo(), exitScreen = Combo(), exitKind = Combo(); readonly TextBox destBox = HexBox(); readonly Label destName = new Label { AutoSize = true, MaximumSize = new Size(290, 0) }, animLabel = Caption("Como Mario chega"), screenLabel = Caption("Tela onde fica a saída"), kindLabel = Caption("Leva para"), destLabel = Caption("Número (hex)");
        readonly Button goDest = new Button { Text = Lang.T("Abrir o destino"), AutoSize = true };
        readonly TextBox numBox = HexBox(), sizeBox = HexBox(), extraBox = HexBox(), paramBox = HexBox(), levelBox = HexBox();
        readonly Label sizeLabel = new Label { AutoSize = true };
        readonly ToolStripStatusLabel status = new ToolStripStatusLabel(Lang.T("Pronto")) { Spring = true, TextAlign = ContentAlignment.MiddleLeft }, info = new ToolStripStatusLabel();
        readonly List<Field> fields = new List<Field>();
        readonly List<Level> undo = new List<Level>(), redo = new List<Level>();
        readonly List<object> clipboard = new List<object>();
        bool clipboardVertical;
        RomFile rom; LevelRenderer renderer; Level level; ArtWorker art; volatile bool artReady;
        string[] names = new string[RomFile.Levels]; readonly Dictionary<int, HashSet<int>> spriteSets = new Dictionary<int, HashSet<int>>();
        public bool Restart; string path, emulator; bool fileDirty, levelDirty, loading, backedUp, layer1 = true, layer2 = true, layer3 = true; string noLayer3;

        static string T(string s, params object[] a) { return Lang.T(s, a); }
        static ListBox NewList() { return new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 38 }; }
        static ComboBox Combo() { return new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 280, MaxDropDownItems = 20 }; }
        static Label Caption(string t) { return new Label { Text = Lang.T(t), AutoSize = true, Margin = new Padding(3, 8, 3, 0) }; }
        static TextBox HexBox() { return new TextBox { Width = 32, MaxLength = 3, Margin = new Padding(1, 3, 2, 3), CharacterCasing = CharacterCasing.Upper }; }

        /// old: a janela que esta substitui ao trocar de idioma; a ROM aberta e as mudanças continuam.
        public MainForm(string open, MainForm old = null)
        {
            Text = "SMA2 Editor"; Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); Size = new Size(1240, 760); MinimumSize = new Size(800, 500); StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f); KeyPreview = true; AllowDrop = true;
            emulator = Config(0);
            if (string.IsNullOrEmpty(emulator) && File.Exists(@"C:\Program Files\mGBA\mGBA.exe")) emulator = @"C:\Program Files\mGBA\mGBA.exe";
            BuildPanels(); BuildMenus();
            canvas.SelectionChanged += ShowSelection; canvas.EditStarted += PushUndo; canvas.Edited += Rebuild;
            canvas.InsertRequested += Insert; canvas.Hover += t => status.Text = t;
            DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            DragDrop += (s, e) => { if (AskSave()) OpenRom(((string[])e.Data.GetData(DataFormats.FileDrop))[0]); };
            FormClosing += (s, e) => { if (!(Restart ? CommitLevel() : AskSave())) { e.Cancel = true; Restart = false; } };
            FormClosed += (s, e) => { artTimer.Stop(); if (art != null) art.Dispose(); };
            canvas.SpriteArt = SpriteArt; artTimer.Tick += (s, e) => { if (artReady) { artReady = false; canvas.Invalidate(); blockList.Invalidate(); spriteList.Invalidate(); } }; artTimer.Start();
            if (old != null) { StartPosition = FormStartPosition.Manual; Bounds = old.WindowState == FormWindowState.Normal ? old.Bounds : old.RestoreBounds; WindowState = old.WindowState; }
            Shown += (s, e) =>
            {
                if (open != null) OpenRom(open);
                else if (old != null && old.rom != null && Use(old.rom, old.path, old.level.Number)) { fileDirty = old.fileDirty; backedUp = old.backedUp; UpdateTitle(); }
            };
            UpdateTitle();
        }

        // ---------- montagem da janela ----------
        void BuildMenus()
        {
            var menu = new MenuStrip();
            var file = NewMenu(menu, "&Arquivo");
            Add(file, "&Abrir ROM...", Keys.Control | Keys.O, () => { if (!AskSave()) return; using (var d = new OpenFileDialog { Filter = T("ROM de GBA") + "|*.gba|" + T("Todos") + "|*.*" }) if (d.ShowDialog(this) == DialogResult.OK) OpenRom(d.FileName); });
            Add(file, "&Salvar", Keys.Control | Keys.S, () => SaveRom(false));
            Add(file, "Salvar &como...", Keys.Control | Keys.Shift | Keys.S, () => SaveRom(true));
            Add(file, "&Testar esta fase", Keys.F5, TestLevel);
            Add(file, "Salvar e testar o &jogo desde o início", Keys.Shift | Keys.F5, TestRom);
            Add(file, "Escolher &emulador...", Keys.None, () => ChooseEmulator());
            file.DropDownItems.Add(new ToolStripSeparator());
            Add(file, "E&xportar fase...", Keys.Control | Keys.E, ExportLevel);
            Add(file, "&Importar fase...", Keys.Control | Keys.I, ImportLevel);
            Add(file, "Salvar a &imagem da fase...", Keys.None, ExportImage);
            Add(file, "Criar &patch IPS...", Keys.None, CreateIps);
            Add(file, "Aplicar pa&tch IPS...", Keys.None, ApplyIps);
            Add(file, "Transplantar um &hack de SNES (experimental)...", Keys.None, TransplantHack);
            file.DropDownItems.Add(new ToolStripSeparator());
            Add(file, "Sai&r", Keys.None, Close);
            var edit = NewMenu(menu, "&Editar");
            Add(edit, "&Desfazer", Keys.Control | Keys.Z, () => Travel(undo, redo));
            Add(edit, "&Refazer", Keys.Control | Keys.Y, () => Travel(redo, undo));
            // Atalhos de texto (Ctrl+C, Delete...) ficam em ProcessCmdKey, para não atrapalhar as caixas de texto.
            Add(edit, "Recor&tar\tCtrl+X", Keys.None, () => { Copy(); Delete(); });
            Add(edit, "&Copiar\tCtrl+C", Keys.None, Copy);
            Add(edit, "C&olar\tCtrl+V", Keys.None, Paste);
            Add(edit, "&Apagar\tDelete", Keys.None, Delete);
            Add(edit, "Apagar t&udo\tCtrl+Delete", Keys.None, DeleteAll);
            Add(edit, "Selecionar &tudo\tCtrl+A", Keys.None, SelectAll);
            Add(edit, "Colocar por &número...\tInsert", Keys.None, InsertByNumber);
            edit.DropDownItems.Add(new ToolStripSeparator());
            Add(edit, "Trazer para a &frente\tShift + =", Keys.None, () => Order(2));
            Add(edit, "A&vançar\t=", Keys.None, () => Order(1));
            Add(edit, "Rec&uar\t-", Keys.None, () => Order(-1));
            Add(edit, "Enviar para &trás\tShift + -", Keys.None, () => Order(-2));
            var view = NewMenu(menu, "E&xibir");
            Check(view, "&Grade", Keys.Control | Keys.G, false, v => { canvas.ShowGrid = v; canvas.Invalidate(); });
            Check(view, "&Sprites", Keys.None, true, v => { canvas.ShowSprites = v; canvas.Invalidate(); });
            Check(view, "&Entradas e saídas", Keys.None, true, v => { canvas.ShowMarks = v; canvas.Invalidate(); });
            Check(view, "Camada &1", Keys.None, true, v => { layer1 = v; Rebuild(); });
            Check(view, "Camada &2 / fundo", Keys.None, true, v => { layer2 = v; Rebuild(); });
            Check(view, "Camada &3", Keys.None, true, v => { layer3 = v; Rebuild(); });
            Check(view, "&Tela do jogo", Keys.F3, false, v => { canvas.ShowScreen = v; canvas.Invalidate(); });
            Check(view, "&Números dos sprites", Keys.None, false, v => { canvas.ShowCodes = v; canvas.Invalidate(); });
            Add(view, "&Aumentar zoom\tCtrl + roda", Keys.Control | Keys.Oemplus, () => canvas.Zoom++);
            Add(view, "&Diminuir zoom", Keys.Control | Keys.OemMinus, () => canvas.Zoom--);
            var tools = NewMenu(menu, "&Ferramentas");
            Add(tools, "&Mensagens do jogo...", Keys.Control | Keys.M, EditMessages);
            Add(tools, "&Conferir fase", Keys.F7, CheckLevel);
            Add(tools, "&Nome da fase no mapa...", Keys.F2, RenameLevel);
            var options = NewMenu(menu, "&Opções"); var tongue = new ToolStripMenuItem(T("&Idioma") + (T("&Idioma") == "&Language" ? "" : " (Language)")); options.DropDownItems.Add(tongue);
            for (int i = -1; i < Lang.Codes.Length; i++)
            {
                string code = i < 0 ? "" : Lang.Codes[i]; var item = new ToolStripMenuItem(i < 0 ? T("Automático (o do Windows)") : Lang.Names[i]) { Checked = Lang.Chosen == code };
                item.Click += (s, e) => { if (Lang.Chosen == code || !CommitLevel()) return; SetConfig(1, code); Lang.Use(code); Restart = true; Close(); }; tongue.DropDownItems.Add(item);
            }
            var help = NewMenu(menu, "Aj&uda");
            Add(help, "&Controles", Keys.F1, () => MessageBox.Show(this, T("COLOCAR: clique num bloco ou sprite na lista da esquerda e depois clique na fase.\nCada clique coloca mais um. Esc volta para o modo Selecionar.\nO botão direito coloca o item da lista em qualquer modo.\n\nSELECIONAR: clique e arraste para mover. Ctrl + clique soma à seleção.\nArrastar no vazio seleciona uma área. O quadrado branco no canto muda o tamanho.\n\nSetas: mover    Shift + setas: mudar tamanho    Delete: apagar    = e -: avançar e recuar\nPage Up / Page Down: fase anterior / seguinte\nRoda: rolar    Shift + roda: rolar para o lado    Ctrl + roda: zoom\n\nA aba da esquerda decide o que você edita: blocos, sprites, dados da fase ou entradas e saídas.\nF5 abre o emulador direto nesta fase, sem salvar a ROM."), T("Controles")));

            var bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden };
            bar.Items.Add(new ToolStripLabel(T("Fase:")));
            levelBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; int n; if (Hex(levelBox.Text, 0x1FF, out n)) Go(n); else Warn("Digite uma fase de 000 a 1FF."); } };
            bar.Items.Add(new ToolStripControlHost(levelBox));
            Button(bar, "Ir", () => { int n; if (Hex(levelBox.Text, 0x1FF, out n)) Go(n); else Warn("Digite uma fase de 000 a 1FF."); });
            for (int i = 0; i < RomFile.Levels; i++) levelList.Items.Add(i.ToString("X3"));
            levelList.SelectedIndexChanged += (s, e) => { if (!loading && level != null && levelList.SelectedIndex != level.Number) Go(levelList.SelectedIndex); };
            bar.Items.Add(levelList);
            Button(bar, "◀", () => Step(-1)); Button(bar, "▶", () => Step(1));
            bar.Items.Add(new ToolStripSeparator());
            selectTool.Click += (s, e) => SetPlacing(false); placeTool.Click += (s, e) => SetPlacing(true); bar.Items.Add(selectTool); bar.Items.Add(placeTool);
            bar.Items.Add(new ToolStripSeparator());
            Button(bar, "Desfazer", () => Travel(undo, redo)); Button(bar, "Refazer", () => Travel(redo, undo));
            bar.Items.Add(new ToolStripSeparator());
            Button(bar, "Zoom −", () => canvas.Zoom--); Button(bar, "Zoom +", () => canvas.Zoom++);
            bar.Items.Add(new ToolStripSeparator());
            Button(bar, "Salvar", () => SaveRom(false)); Button(bar, "▶ Testar fase (F5)", TestLevel);
            var strip = new StatusStrip(); strip.Items.Add(status); strip.Items.Add(info);
            Controls.Add(bar); Controls.Add(menu); Controls.Add(strip); MainMenuStrip = menu;
        }
        static ToolStripMenuItem NewMenu(MenuStrip m, string t) { var i = new ToolStripMenuItem(T(t)); m.Items.Add(i); return i; }
        static void Add(ToolStripMenuItem m, string t, Keys k, Action a)
        {
            var parts = t.Split('\t'); var i = new ToolStripMenuItem(T(parts[0])); if (parts.Length > 1) i.ShortcutKeyDisplayString = parts[1];
            i.ShortcutKeys = k; i.Click += (s, e) => a(); m.DropDownItems.Add(i);
        }
        static void Check(ToolStripMenuItem m, string t, Keys k, bool on, Action<bool> a)
        {
            var i = new ToolStripMenuItem(T(t)) { Checked = on, CheckOnClick = true, ShortcutKeys = k }; i.CheckedChanged += (s, e) => a(i.Checked); m.DropDownItems.Add(i);
        }
        static void Button(ToolStrip b, string t, Action a) { var i = new ToolStripButton(T(t)) { DisplayStyle = ToolStripItemDisplayStyle.Text }; i.Click += (s, e) => a(); b.Items.Add(i); }

        void BuildPanels()
        {
            for (int i = 1; i < 0x40; i++)
            {
                if (i >= 0x22 && i < 0x2E) continue;             // não existem no jogo
                int kinds = i == 0x0F ? 6 : i == 0x10 ? 4 : i == 0x12 ? 10 : i == 0x13 ? 15 : LevelObject.KindBits(i) != 0 ? 2 : 1;
                for (int k = 0; k < kinds; k++) allBlocks.Add(new Item { Num = i, Size = LevelObject.KindBits(i) == 1 ? 0x10 | k : LevelObject.KindBits(i) == 2 ? k << 4 | 1 : i == 0x21 ? 0x0F : 0x11 });
            }
            for (int i = 0x10; i < 0x98; i++) allBlocks.Add(new Item { Size = i });
            for (int i = 0; i < 0xFF; i++) if (!Names.Unused(i)) allSprites.Add(new Item { Num = i, Sprite = true });
            foreach (var list in new[] { blockList, spriteList })
            {
                var l = list; l.DrawItem += DrawListItem; l.SelectedIndexChanged += (s, e) => { UpdatePlacing(); ShowItemInfo(); };
                l.MouseDown += (s, e) => { if (l.IndexFromPoint(e.Location) >= 0) SetPlacing(true); };
            }
            blockFilter.TextChanged += (s, e) => FillLists(); spriteFilter.TextChanged += (s, e) => FillLists(); onlyFits.CheckedChanged += (s, e) => FillLists();
            layerBox.Items.AddRange(new object[] { T("Camada 1 (principal)"), T("Camada 2 (blocos de trás)") }); layerBox.SelectedIndex = 0; layerBox.SelectedIndexChanged += (s, e) => { if (!loading) TabChanged(); };

            var pb = new TabPage(T("Blocos")); pb.Controls.AddRange(new Control[] { blockList, blockInfo, blockFilter, Search("Procurar bloco (nome ou número):"), layerBox });
            var ps = new TabPage(T("Sprites")); ps.Controls.AddRange(new Control[] { spriteList, spriteInfo, spriteFilter, Search("Procurar sprite (nome ou número):"), onlyFits });
            var ph = new TabPage(T("Fase")) { AutoScroll = true }; BuildHeader(ph);
            var pe = new TabPage(T("Entradas e saídas")); BuildMarks(pe);
            foreach (var p in new[] { pb, ps, ph, pe }) p.UseVisualStyleBackColor = true;
            tabs.TabPages.AddRange(new[] { pb, ps, ph, pe }); tabs.SelectedIndexChanged += (s, e) => TabChanged();

            var props = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 58, Padding = new Padding(4) };
            props.Controls.Add(sizeLabel); props.SetFlowBreak(sizeLabel, true);
            foreach (var p in new[] { Tuple.Create("Número", numBox), Tuple.Create("Tamanho", sizeBox), Tuple.Create("Extra", extraBox), Tuple.Create("Parâm.", paramBox) })
            {
                props.Controls.Add(new Label { Text = T(p.Item1), AutoSize = true, Margin = new Padding(0, 6, 0, 0) }); props.Controls.Add(p.Item2);
                p.Item2.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; ApplyProps(); } };
                p.Item2.Leave += (s, e) => ApplyProps();
            }
            var left = new Panel { Dock = DockStyle.Left, Width = 330 }; left.Controls.Add(tabs); left.Controls.Add(props); tabs.BringToFront();
            Controls.Add(canvas); Controls.Add(new Splitter { Dock = DockStyle.Left, Width = 5 }); Controls.Add(left);
            FillLists(); SetPlacing(false);
        }
        static Label Search(string t) { return new Label { Dock = DockStyle.Top, Height = 20, Text = T(t), TextAlign = ContentAlignment.BottomLeft }; }

        // ---------- listas com desenho ----------
        void FillLists() { Fill(blockList, allBlocks, blockFilter.Text, i => true); Fill(spriteList, allSprites, spriteFilter.Text, i => !onlyFits.Checked || Fits(i.Num)); }
        static void Fill(ListBox l, List<Item> all, string filter, Func<Item, bool> ok)
        {
            var old = l.SelectedItem; l.BeginUpdate(); l.Items.Clear();
            l.Items.AddRange(all.Where(i => ok(i) && System.Globalization.CultureInfo.CurrentCulture.CompareInfo.IndexOf(i.ToString(), filter.Trim(), System.Globalization.CompareOptions.IgnoreNonSpace | System.Globalization.CompareOptions.IgnoreCase) >= 0).ToArray());
            l.SelectedItem = old; if (l.SelectedIndex < 0 && l.Items.Count > 0) l.SelectedIndex = 0; l.EndUpdate();
        }
        /// O jogo original usa este sprite com o mesmo conjunto de gráficos, ou com tantos conjuntos que os gráficos são comuns a todos.
        bool Fits(int id)
        {
            HashSet<int> sets; if (level == null || id >= 0xCC && id < 0xDD || id >= 0xEA) return true;
            return spriteSets.TryGetValue(id, out sets) && (sets.Contains(level.Header[2] & 15) || sets.Count >= 7);
        }
        static Level Look(Level lv) { return new Level { Number = lv.Number, Header = (byte[])lv.Header.Clone() }; }
        SpriteImage SpriteArt(LevelSprite s)
        {
            SpriteImage img = null; if (art == null || level == null || s.Id >= 0xEA) return null;
            var look = Look(level); var one = s.Clone();
            art.Get(SpriteRenderer.Key(level, s), (l, r) => r.Render(look, one), out img); return img;
        }
        void DrawListItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var it = (Item)((ListBox)sender).Items[e.Index]; e.DrawBackground();
            var icon = new Rectangle(e.Bounds.X + 2, e.Bounds.Y + 2, 54, 34); SpriteImage img = null; bool known = false;
            using (var b = new SolidBrush(Color.FromArgb(120, 150, 190))) e.Graphics.FillRectangle(b, icon);
            if (level != null && art != null)
            {
                if (it.Sprite) { var s = new LevelSprite { Id = it.Num }; img = SpriteArt(s); known = img != null; }
                else
                {
                    int num = it.Num, size = num == 0 ? it.Size : LevelObject.KindBits(num) == 1 ? 0x20 | it.Size & 15 : LevelObject.KindBits(num) == 2 ? it.Size & 0xF0 | 2 : num == 0x21 ? 3 : 0x22; var look = Look(level);
                    known = art.Get("B" + (level.Header[0] >> 5) + "," + (level.Header[3] & 7) + "," + (level.Header[4] & 15) + "," + (level.Header[5] >> 4) + ":" + num + "," + size, (l, r) => l.RenderBlock(look, num, size), out img);
                }
            }
            if (img != null)
            {
                float z = Math.Min(2f, Math.Min((float)icon.Width / img.Width, (float)icon.Height / img.Height)); e.Graphics.InterpolationMode = z < 1 ? System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear : System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half; e.Graphics.DrawImage(Art.Of(img), icon.X + (icon.Width - img.Width * z) / 2, icon.Y + (icon.Height - img.Height * z) / 2, img.Width * z, img.Height * z); e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Default;
            }
            bool missing = known && img == null && !it.Sprite, unseen = img != null && !it.Sprite && Art.Empty(img);
            TextRenderer.DrawText(e.Graphics, it + (missing ? "\n" + T("(não existe neste tileset)") : unseen ? "\n" + T("(invisível)") : ""), Font, new Rectangle(icon.Right + 4, e.Bounds.Y, e.Bounds.Width - icon.Right - 4, e.Bounds.Height), missing ? SystemColors.GrayText : e.ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
        void ShowItemInfo()
        {
            var it = spriteList.SelectedItem as Item; if (it == null || level == null) return;
            HashSet<int> sets; string used = spriteSets.TryGetValue(it.Num, out sets) ? T("No jogo aparece com os gráficos:") + " " + string.Join(", ", sets.OrderBy(v => v).Select(v => v.ToString("X"))) : T("O jogo original não usa este sprite.");
            spriteInfo.Text = it.Title + "\n" + used + (Fits(it.Num) ? "" : "\n" + T("Nesta fase o desenho pode sair errado (veja a aba Fase)."));
        }

        // ---------- colocar ou selecionar ----------
        bool placing;
        void SetPlacing(bool on)
        {
            placing = on && tabs.SelectedIndex < 2; selectTool.Checked = !placing; placeTool.Checked = placing; UpdatePlacing();
            if (placing) status.Text = T("Clique na fase para colocar: {0}   (Esc para parar)", canvas.Placing);
        }
        Item Current { get { return (tabs.SelectedIndex == 1 ? spriteList : blockList).SelectedItem as Item; } }
        void UpdatePlacing()
        {
            var it = tabs.SelectedIndex < 2 ? Current : null;
            canvas.Placing = placing && it != null ? it.Title : null; canvas.Ghost = it != null && it.Sprite ? new LevelSprite { Id = it.Num } : null; canvas.Invalidate();
        }
        void TabChanged()
        {
            var mode = tabs.SelectedIndex == 1 ? EditMode.Sprites : tabs.SelectedIndex == 3 ? EditMode.Marks : tabs.SelectedIndex == 2 ? canvas.Mode == EditMode.Marks ? EditMode.Blocks : canvas.Mode : layerBox.SelectedIndex == 1 ? EditMode.Blocks2 : EditMode.Blocks;
            if (mode == EditMode.Blocks2 && (level == null || level.Objects2 == null))
            {
                loading = true; layerBox.SelectedIndex = 0; loading = false; mode = EditMode.Blocks;
                if (level != null) Warn("Nesta fase a camada 2 é uma imagem de fundo.\n\nPara colocar blocos nela, abra a aba Fase e escolha em Fundo: \"Blocos (camada 2 editável)\".");
            }
            if (mode != canvas.Mode) { canvas.Mode = mode; canvas.Selected.Clear(); }
            SetPlacing(placing && tabs.SelectedIndex < 2); if (tabs.SelectedIndex == 3) FillMarks(); ShowSelection(); canvas.Invalidate();
        }

        // ---------- dados da fase ----------
        void BuildHeader(TabPage page)
        {
            var t = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(4) };
            Def("Música", Names.Musics, 2, 4, 15); Def("Tempo", Names.Times, 3, 6, 3);
            Def("Número de telas", Enumerable.Range(1, 32).Select(i => i.ToString()).ToArray(), 0, 0, 31);
            Def("Tipo da fase", Enumerable.Range(0, 32).Select(Names.Mode).ToArray(), lv => lv.Mode, (lv, v) =>
            {
                bool had = lv.Objects2 != null; rom.SetMode(lv, v);
                if (Level.ModeHasObjects2(v) != had) rom.SetBackground(lv, had ? 0 : Level.ObjectBackground);     // o jogo precisa que os dois combinem
            });
            Def("Blocos (tileset)", Names.Tilesets, 4, 0, 15); Def("Gráficos dos sprites", Names.SpriteSets, 2, 0, 15);
            var backs = Names.Backgrounds.Concat(new[] { T("Blocos (camada 2 editável)") }).ToArray();
            Def("Fundo", backs, lv => lv.Background == Level.ObjectBackground ? backs.Length - 1 : lv.Background, (lv, v) => rom.SetBackground(lv, v == backs.Length - 1 ? Level.ObjectBackground : v));
            Def("Cor de trás", Names.BackColors.Concat(Enumerable.Range(8, 8).Select(i => T("Cor {0}", i))).ToArray(), 5, 4, 15);
            Def("Cores do fundo", Names.BackPalettes, 0, 5, 7); Def("Cores dos blocos", Numbers(8), 3, 0, 7); Def("Cores dos sprites", Numbers(8), 3, 3, 7);
            Def("Camada 3", Names.Layer3, lv => lv.Main[1] >> 6, (lv, v) => lv.Main[1] = (byte)(lv.Main[1] & 63 | v << 6));
            Def("Rolagem vertical", Numbers(8), 1, 5, 7);
            Def("Rolagem do fundo", Numbers(16), lv => lv.Main[0] >> 4, (lv, v) => lv.Main[0] = (byte)(lv.Main[0] & 15 | v << 4));
            Def("Memória de itens", Numbers(3), 4, 6, 3);
            Def("Memória de sprites", Numbers(0x13), lv => lv.SpriteHeader & 63, (lv, v) => lv.SpriteHeader = (byte)(lv.SpriteHeader & 0xC0 | v));
            Def("Sprites boiam na água", new[] { T("Não"), T("Sim") }, lv => lv.SpriteHeader >> 7, (lv, v) => lv.SpriteHeader = (byte)(lv.SpriteHeader & 0x7F | v << 7));
            foreach (var f in fields)
            {
                var field = f; f.Box = Combo(); f.Box.Width = 178; f.Box.DropDownWidth = 330;
                f.Box.MouseWheel += (s, e) => { if (!field.Box.DroppedDown) ((HandledMouseEventArgs)e).Handled = true; };      // rolar o painel não pode trocar valores
                f.Box.SelectedIndexChanged += (s, e) =>
                {
                    var c = field.Box.SelectedItem as Choice; if (loading || level == null || c == null || c.Value == field.Get(level)) return;
                    PushUndo(); field.Set(level, c.Value);
                    if (canvas.Mode == EditMode.Blocks2 && level.Objects2 == null) { canvas.Mode = EditMode.Blocks; canvas.Selected.Clear(); }
                    Rebuild(); if (level != null) { AfterLoad(); FillLists(); }
                };
                t.Controls.Add(new Label { Text = T(f.Name), AutoSize = true, Margin = new Padding(3, 6, 3, 3) }); t.Controls.Add(f.Box);
            }
            page.Controls.Add(t);
        }
        static string[] Numbers(int n) { return Enumerable.Range(0, n).Select(i => "").ToArray(); }
        void Def(string n, string[] o, Func<Level, int> get, Action<Level, int> set) { fields.Add(new Field { Name = n, Options = o, Get = get, Set = set }); }
        void Def(string n, string[] o, int b, int sh, int mask) { Def(n, o, lv => lv.Header[b] >> sh & mask, (lv, v) => lv.Header[b] = (byte)(lv.Header[b] & ~(mask << sh) | v << sh)); }

        /// Lê as 512 fases uma vez: nomes, exemplos para as listas e com quais gráficos cada sprite aparece.
        void Survey()
        {
            names = rom.LevelNames(); spriteSets.Clear(); var example = fields.Select(f => new Dictionary<int, string>()).ToList();
            for (int i = 0; i < RomFile.Levels; i++)
            {
                Level lv; try { lv = rom.Read(i); } catch (InvalidDataException) { continue; }
                foreach (var s in lv.Sprites) { HashSet<int> h; if (!spriteSets.TryGetValue(s.Id, out h)) spriteSets[s.Id] = h = new HashSet<int>(); h.Add(lv.Header[2] & 15); }
                if (names[i] == null) continue;
                for (int k = 0; k < fields.Count; k++) { int v = fields[k].Get(lv); if (!example[k].ContainsKey(v)) example[k][v] = names[i]; }
            }
            loading = true;
            for (int k = 0; k < fields.Count; k++)
            {
                var f = fields[k]; bool show = f.Name != "Número de telas" && f.Name != "Tempo" && f.Name != "Música" && f.Name != "Sprites boiam na água"; string ex; f.Box.Items.Clear();
                for (int v = 0; v < f.Options.Length; v++)
                    f.Box.Items.Add(new Choice { Value = v, Text = show ? (v + (f.Options[v] == "" ? "" : " - " + f.Options[v]) + (example[k].TryGetValue(v, out ex) ? "   " + T("(ex.: {0})", ex) : "   " + T("(o jogo não usa)"))) : f.Options[v] });
                if (f.Name == "Camada 3") noLayer3 = f.Box.Items[0].ToString();
            }
            for (int i = 0; i < RomFile.Levels; i++) levelList.Items[i] = i.ToString("X3") + "  " + names[i];
            loading = false;
        }

        // ---------- entradas e saídas ----------
        sealed class Mark { public object Target; public string Text; public override string ToString() { return Text; } }
        void BuildMarks(TabPage page)
        {
            var p = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 290, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(3) };
            var buttons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
            foreach (var b in new[] { Tuple.Create("+ Saída", (Action)AddExit), Tuple.Create("+ Entrada secundária", (Action)AddEntrance), Tuple.Create("Apagar", (Action)Delete) })
            { var q = b; var x = new Button { Text = T(q.Item1), AutoSize = true }; x.Click += (s, e) => q.Item2(); buttons.Controls.Add(x); }
            for (int i = 0; i < Names.Animations.Length; i++) animBox.Items.Add(Names.Animations[i]);
            for (int i = 0; i < 32; i++) exitScreen.Items.Add(T("Tela {0}", i));
            exitKind.Items.AddRange(new object[] { T("Uma fase (pelo início dela)"), T("Uma entrada secundária") });
            p.Controls.AddRange(new Control[] { buttons, animLabel, animBox, screenLabel, exitScreen, kindLabel, exitKind, destLabel, destBox, destName, goDest });
            page.Controls.Add(markList); page.Controls.Add(p);
            page.Controls.Add(new Label { Dock = DockStyle.Top, Height = 54, Padding = new Padding(3), Text = T("Arraste Início, Ponto médio e Entrada na fase para mudar onde Mario aparece. A saída vale para todos os canos e portas da tela dela.") });
            markList.SelectedIndexChanged += (s, e) =>
            {
                var m = markList.SelectedItem as Mark; if (loading || m == null) return;
                canvas.Selected.Clear(); canvas.Selected.Add(m.Target); ShowSelection(); canvas.Invalidate();
            };
            animBox.SelectedIndexChanged += (s, e) => EditMark(m =>
            {
                var n = m as SecondaryEntrance;
                if (n != null) n.Data[3] = (byte)animBox.SelectedIndex; else level.Main[1] = (byte)(level.Main[1] & ~0x38 | animBox.SelectedIndex << 3);
            });
            exitScreen.SelectedIndexChanged += (s, e) => EditMark(m => ((LevelObject)m).Screen = exitScreen.SelectedIndex);
            // o jogo usa o tipo da última saída para todas as saídas da fase
            exitKind.SelectedIndexChanged += (s, e) => EditMark(m => { foreach (var b in level.Objects.Where(q => q.Exit)) b.ExitFlags = b.ExitFlags & ~2 | exitKind.SelectedIndex << 1; });
            destBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; ApplyDest(); } }; destBox.Leave += (s, e) => ApplyDest();
            goDest.Click += (s, e) => { int n = Destination(canvas.Selected.FirstOrDefault()); if (n >= 0) Go(n); };
        }
        void EditMark(Action<object> change)
        {
            if (loading || level == null || canvas.Selected.Count != 1) return;
            PushUndo(); change(canvas.Selected.First()); FillMarks(); Rebuild();
        }
        /// Fase para onde o item leva; -1 se não leva a nenhuma.
        int Destination(object m)
        {
            var b = m as LevelObject; if (m == Canvas.Middle) return level.MidwayLevel == 0 ? level.Number : level.MidwayLevel & 0x1FF;
            if (b == null || !b.Exit) return -1;
            int n = level.Number & 0x100 | b.ExitDest; if ((b.ExitFlags & 2) == 0) return n;
            return level.Entrances.Any(e => e.Slot == n) ? level.Number : rom.EntranceLevel(n);
        }
        void ApplyDest()
        {
            if (loading || level == null || canvas.Selected.Count != 1 || !destBox.Enabled) return;
            var m = canvas.Selected.First(); var b = m as LevelObject; int n;
            if (!Hex(destBox.Text, 0x1FF, out n)) { ShowSelection(); return; }
            if (b != null && (n & 0x100) != (level.Number & 0x100)) { ShowSelection(); Warn(T("O jogo só liga fases da mesma metade: desta fase, use números de {0} a {1}.", (level.Number & 0x100).ToString("X3"), (level.Number & 0x100 | 0xFF).ToString("X3"))); return; }
            if (b != null) { if (b.ExitDest == (n & 255)) return; EditMark(q => b.ExitDest = n & 255); }
            else if (m == Canvas.Middle) { if (n == level.Number) n = 0; if (n != level.MidwayLevel) EditMark(q => level.MidwayLevel = n); }
        }
        void FillMarks()
        {
            if (level == null) return;
            bool was = loading; loading = true; markList.BeginUpdate(); markList.Items.Clear();
            markList.Items.Add(new Mark { Target = Canvas.Start, Text = T("Início da fase (vindo do mapa)") });
            if (canvas.HasMiddle) markList.Items.Add(new Mark { Target = Canvas.Middle, Text = T("Ponto médio") });
            foreach (var e in level.Entrances) markList.Items.Add(new Mark { Target = e, Text = T("Entrada secundária {0}", e.Slot.ToString("X3")) });
            foreach (var b in level.Objects.Where(q => q.Exit).OrderBy(q => q.Screen)) markList.Items.Add(new Mark { Target = b, Text = T("Tela {0}", b.Screen) + "  " + canvas.ExitText(b) });
            foreach (Mark m in markList.Items) if (canvas.Selected.Contains(m.Target)) { markList.SelectedItem = m; break; }
            markList.EndUpdate(); loading = was;
        }
        void ShowMark()
        {
            var m = canvas.Mode == EditMode.Marks && canvas.Selected.Count == 1 ? canvas.Selected.First() : null; var b = m as LevelObject; var e = m as SecondaryEntrance;
            bool was = loading; loading = true;
            animLabel.Visible = animBox.Visible = e != null || m == Canvas.Start;
            if (animBox.Visible) animBox.SelectedIndex = Math.Min(7, e != null ? e.Data[3] : level.Main[1] >> 3 & 7);
            screenLabel.Visible = exitScreen.Visible = kindLabel.Visible = exitKind.Visible = b != null;
            destLabel.Visible = destBox.Visible = destBox.Enabled = destName.Visible = goDest.Visible = b != null || m == Canvas.Middle;
            if (b != null) { exitScreen.SelectedIndex = b.Screen; exitKind.SelectedIndex = b.ExitFlags >> 1 & 1; destBox.Text = (level.Number & 0x100 | b.ExitDest).ToString("X3"); }
            destLabel.Text = T(b != null ? "Número (hex)" : "Recomeça na fase (hex)");
            if (m == Canvas.Middle) destBox.Text = Destination(m).ToString("X3");
            int to = Destination(m); if (to >= 0) destName.Text = T("Fase {0}", to.ToString("X3")) + "  " + names[to];
            markList.SelectedItem = markList.Items.Cast<Mark>().FirstOrDefault(q => q.Target == m);

            loading = was;
        }
        int ScreenInView() { var v = canvas.Image.Vertical; int px = v ? -canvas.AutoScrollPosition.Y + canvas.ClientSize.Height / 2 : -canvas.AutoScrollPosition.X + canvas.ClientSize.Width / 2; return Math.Max(0, Math.Min(canvas.Image.Screens - 1, px / (256 * canvas.Zoom))); }
        void AddExit()
        {
            if (level == null) return;
            var last = level.Objects.LastOrDefault(q => q.Exit); var used = level.Objects.Where(q => q.Exit).Select(q => q.Screen).ToList();
            int screen = ScreenInView(); if (used.Contains(screen)) screen = Enumerable.Range(0, canvas.Image.Screens).Where(s => !used.Contains(s)).DefaultIfEmpty(-1).First();
            if (screen < 0) { Warn("Todas as telas desta fase já têm uma saída."); return; }
            PushUndo(); var b = new LevelObject { Exit = true, Screen = screen, ExitFlags = last == null ? 0 : last.ExitFlags, ExitDest = last == null ? level.Number & 255 : last.ExitDest };
            level.Objects.Add(b); canvas.Selected.Clear(); canvas.Selected.Add(b); FillMarks(); Rebuild();
        }
        void AddEntrance()
        {
            if (level == null) return;
            int slot = rom.FreeEntrance(level); if (slot < 0) { Warn("Não há mais números livres de entrada secundária."); return; }
            PushUndo(); var e = new SecondaryEntrance { Slot = slot }; var at = rom.MainSpot(level);
            if (canvas.Image.Vertical) at.Y = ScreenInView() * 256 + (at.Y & 255); else at.X = ScreenInView() * 256 + (at.X & 255);
            rom.MoveEntrance(level, e, at); e.Data[1] = level.Main[2]; level.Entrances.Add(e); level.Entrances.Sort((a, b) => a.Slot - b.Slot);
            canvas.Selected.Clear(); canvas.Selected.Add(e); FillMarks(); Rebuild();
        }

        // ---------- fase ----------
        void OpenRom(string file)
        {
            try
            {
                UseWaitCursor = true; Cursor.Current = Cursors.WaitCursor;
                Use(new RomFile(File.ReadAllBytes(file)), file, 0x105);
            }
            catch (Exception e) { Warn(T("Não foi possível abrir a ROM.") + "\n\n" + e.Message); }
            finally { UseWaitCursor = false; }
        }
        bool Use(RomFile r, string file, int number)
        {
            try
            {
                var v = new LevelRenderer(r);
                rom = r; renderer = v; canvas.Rom = r; path = file; fileDirty = levelDirty = backedUp = false; level = null; clipboard.Clear();
                if (art != null) art.Dispose(); art = new ArtWorker(r, () => artReady = true); Survey();
            }
            catch (Exception e) { Warn(T("Não foi possível abrir a ROM.") + "\n\n" + e.Message); return false; }
            Go(number); return true;
        }
        void Step(int d) { if (level != null) Go((level.Number + d + RomFile.Levels) % RomFile.Levels); }

        void Go(int number)
        {
            if (rom == null || !CommitLevel()) return;
            try
            {
                var lv = rom.Read(number); var img = renderer.Render(lv, layer1, layer2, layer3);
                level = lv; undo.Clear(); redo.Clear(); canvas.Selected.Clear(); canvas.Level = lv; canvas.SetImage(img);
                if (canvas.Mode == EditMode.Blocks2) { canvas.Mode = EditMode.Blocks; layerBox.SelectedIndex = 0; }
                canvas.AutoScrollPosition = new Point(0, img.Vertical ? 0 : 10000);
                AfterLoad(); FillLists(); ShowItemInfo();
            }
            catch (Exception e) { Warn(T("Não foi possível abrir a fase {0}.", number.ToString("X3")) + "\n\n" + e.Message); }
            canvas.Focus();
        }
        void AfterLoad()
        {
            loading = true; var three = fields.First(f => f.Name == "Camada 3").Box; string first = Transplant.OwnLayer3(rom, level.Number) < 0 ? noLayer3 : "0 - " + T("Imagem do hack");
            if (three.Items[0].ToString() != first) three.Items[0] = new Choice { Value = 0, Text = first };
            foreach (var f in fields) { int v = f.Get(level); f.Box.SelectedIndex = v < f.Box.Items.Count ? v : -1; }
            levelList.SelectedIndex = level.Number; loading = false;
            levelBox.Text = level.Number.ToString("X3"); FillMarks(); ShowSelection(); UpdateTitle();
        }

        /// Remonta a fase depois de uma edição. Se o jogo não aceitar o resultado, volta ao estado anterior.
        void Rebuild()
        {
            if (level == null) return;
            try { canvas.SetImage(renderer.Render(level, layer1, layer2, layer3)); ShowSelection(); UpdateTitle(); }
            catch (Exception e)
            {
                if (undo.Count == 0) { Warn(e.Message); return; }
                Restore(undo[undo.Count - 1]); undo.RemoveAt(undo.Count - 1);
                Warn(T("Edição desfeita: o jogo não consegue montar a fase assim.") + "\n\n" + e.Message);
            }
        }

        void PushUndo()
        {
            undo.Add(level.Clone()); if (undo.Count > 200) undo.RemoveAt(0);
            redo.Clear(); levelDirty = true;
        }
        void Travel(List<Level> from, List<Level> to)
        {
            if (level == null) return;
            var now = level.Clone(); Level s = null;
            while (from.Count > 0 && (s == null || Same(s, now))) { s = from[from.Count - 1]; from.RemoveAt(from.Count - 1); }
            if (s == null || Same(s, now)) return;
            to.Add(now); levelDirty = true; Restore(s);
        }
        static bool Same(Level a, Level b) { return a.Fingerprint().SequenceEqual(b.Fingerprint()); }
        void Restore(Level s)
        {
            level = s.Clone(); canvas.Level = level; canvas.Selected.Clear();
            if (canvas.Mode == EditMode.Blocks2 && level.Objects2 == null) { canvas.Mode = EditMode.Blocks; loading = true; layerBox.SelectedIndex = 0; loading = false; }
            canvas.SetImage(renderer.Render(level, layer1, layer2, layer3)); AfterLoad(); FillLists();
        }

        /// Passa a fase aberta para a ROM em memória. O arquivo só muda ao salvar.
        bool CommitLevel()
        {
            if (level == null) return true;
            ApplyProps(); ApplyDest();                          // valor digitado e ainda não confirmado
            if (!levelDirty) return true;
            try
            {
                // só marca a ROM se a fase mudou mesmo (desfazer tudo não conta)
                if (!Same(level, rom.Read(level.Number)))
                {
                    int size = rom.Data.Length; rom.Write(level); fileDirty = true;
                    if (rom.Data.Length != size) renderer = new LevelRenderer(rom);     // o desenhista reserva a memória pelo tamanho da ROM
                }
                levelDirty = false; return true;
            }
            catch (Exception e) { Warn(T("A fase não foi gravada na memória.") + "\n\n" + e.Message); return false; }
        }

        // ---------- edição ----------
        void Insert(Point cell)
        {
            if (level == null || tabs.SelectedIndex > 1 || !canvas.Inside(cell)) return;
            var it = Current; if (it == null) return;
            PushUndo(); canvas.Selected.Clear();
            if (it.Sprite) { var s = new LevelSprite { Id = it.Num }; Level.Place(s, cell, canvas.Image.Vertical); level.Sprites.Add(s); canvas.Selected.Add(s); }
            else { var b = NewBlock(it); Level.Place(b, cell, canvas.Upright); canvas.Layer.Add(b); canvas.Selected.Add(b); }
            Rebuild();
        }
        static LevelObject NewBlock(Item it) { return new LevelObject { Num = it.Num, Size = it.Size }; }

        void Delete()
        {
            if (canvas.Selected.Count == 0) return;
            if (canvas.Selected.Contains(Canvas.Start) || canvas.Selected.Contains(Canvas.Middle)) { Warn("O início não pode ser apagado, só movido. O ponto médio some quando você apaga o bloco dele na aba Blocos."); return; }
            PushUndo(); canvas.Layer.RemoveAll(canvas.Selected.Contains); level.Sprites.RemoveAll(canvas.Selected.Contains); level.Entrances.RemoveAll(canvas.Selected.Contains); canvas.Selected.Clear(); if (canvas.Mode == EditMode.Marks) FillMarks(); Rebuild();
        }
        void SelectAll()
        {
            if (level == null || canvas.Mode == EditMode.Marks) return;
            canvas.Selected.Clear();
            if (canvas.SpriteMode) canvas.Selected.UnionWith(level.Sprites); else canvas.Selected.UnionWith(canvas.Layer.Where(b => !b.Exit));
            ShowSelection(); canvas.Invalidate();
        }
        void Copy()
        {
            if (canvas.Selected.Count == 0 || canvas.Mode == EditMode.Marks) return;
            clipboard.Clear(); clipboardVertical = canvas.SpriteMode ? canvas.Image.Vertical : canvas.Upright;
            // na ordem da fase, para manter quem fica na frente
            foreach (var b in canvas.Layer) if (canvas.Selected.Contains(b)) clipboard.Add(b.Clone());
            foreach (var s in level.Sprites) if (canvas.Selected.Contains(s)) clipboard.Add(s.Clone());
            status.Text = T("{0} item(ns) copiado(s)", clipboard.Count);
        }
        static Point CellOf(object o, bool v) { var b = o as LevelObject; return b != null ? Level.CellOf(b, v) : Level.CellOf((LevelSprite)o, v); }
        void Paste()
        {
            if (level == null || clipboard.Count == 0) return;
            // cola no canto superior esquerdo visível
            int px = 16 * canvas.Zoom, left = -canvas.AutoScrollPosition.X / px + 1, top = -canvas.AutoScrollPosition.Y / px + 1;
            var cells = clipboard.Select(o => CellOf(o, clipboardVertical)).ToList();
            int minX = cells.Min(c => c.X), minY = cells.Min(c => c.Y), w = cells.Max(c => c.X) - minX, h = cells.Max(c => c.Y) - minY;
            left = Math.Min(left, canvas.Image.Columns - 1 - w); top = Math.Min(top, canvas.Image.Height / 16 - 1 - h);
            if (left < 0 || top < 0) { Warn("O que foi copiado não cabe nesta fase."); return; }
            PushUndo(); tabs.SelectedIndex = clipboard[0] is LevelSprite ? 1 : 0; SetPlacing(false); canvas.Selected.Clear(); bool v = canvas.SpriteMode ? canvas.Image.Vertical : canvas.Upright;
            for (int i = 0; i < clipboard.Count; i++)
            {
                var to = new Point(cells[i].X - minX + left, cells[i].Y - minY + top); var b = clipboard[i] as LevelObject;
                if (b != null) { b = b.Clone(); Level.Place(b, to, v); canvas.Layer.Add(b); canvas.Selected.Add(b); }
                else { var s = ((LevelSprite)clipboard[i]).Clone(); Level.Place(s, to, v); level.Sprites.Add(s); canvas.Selected.Add(s); }
            }
            Rebuild();
        }
        void Nudge(int dx, int dy, bool resize)
        {
            if (canvas.Selected.Count == 0) return;
            var before = level.Clone();
            if (!(resize ? canvas.ResizeSelection(dx, dy) : canvas.MoveSelection(dx, dy))) return;
            undo.Add(before); redo.Clear(); levelDirty = true; Rebuild();
        }

        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (canvas.Focused)
            {
                bool shift = (k & Keys.Shift) != 0;
                switch (k & ~Keys.Shift)
                {
                    case Keys.Left: Nudge(-1, 0, shift); return true;
                    case Keys.Right: Nudge(1, 0, shift); return true;
                    case Keys.Up: Nudge(0, -1, shift); return true;
                    case Keys.Down: Nudge(0, 1, shift); return true;
                    case Keys.PageUp: Step(-1); return true;
                    case Keys.PageDown: Step(1); return true;
                    case Keys.Delete: Delete(); return true;
                    case Keys.Control | Keys.Delete: DeleteAll(); return true;
                    case Keys.Insert: InsertByNumber(); return true;
                    case Keys.Oemplus: case Keys.Add: Order(shift ? 2 : 1); return true;
                    case Keys.OemMinus: case Keys.Subtract: Order(shift ? -2 : -1); return true;
                    case Keys.Escape: SetPlacing(false); canvas.Selected.Clear(); ShowSelection(); canvas.Invalidate(); return true;
                    case Keys.Control | Keys.C: Copy(); return true;
                    case Keys.Control | Keys.X: Copy(); Delete(); return true;
                    case Keys.Control | Keys.V: Paste(); return true;
                    case Keys.Control | Keys.A: SelectAll(); return true;
                }
            }
            return base.ProcessCmdKey(ref m, k);
        }

        void ShowSelection()
        {
            loading = true;
            var one = canvas.Selected.Count == 1 ? canvas.Selected.First() : null; var b = one as LevelObject; var s = one as LevelSprite;
            if (b != null && b.Exit) b = null;
            numBox.Enabled = b != null || s != null; numBox.Text = b != null ? b.Num.ToString("X2") : s != null ? s.Id.ToString("X2") : "";
            sizeBox.Enabled = b != null; extraBox.Enabled = s != null; paramBox.Enabled = s != null && LevelSprite.HasParam(s.Id);
            sizeBox.Text = b != null ? b.Size.ToString("X2") : ""; extraBox.Text = s != null ? s.Extra.ToString() : ""; paramBox.Text = paramBox.Enabled ? s.Param.ToString("X2") : "";
            string t = b != null ? new Item { Num = b.Num, Size = b.Size }.ToString() : s != null ? new Item { Num = s.Id, Sprite = true }.ToString() : canvas.Mode == EditMode.Marks ? "" : canvas.Selected.Count == 0 ? T("Nada selecionado") : T("{0} selecionados", canvas.Selected.Count);
            sizeLabel.Text = t;
            if (level != null) info.Text = T("Fase {0}   {1} blocos   {2} sprites", level.Number.ToString("X3"), level.Objects.Count(q => !q.Exit), level.Sprites.Count);
            loading = false; if (level != null) ShowMark();
        }
        void ApplyProps()
        {
            if (loading || canvas.Selected.Count != 1 || canvas.Mode == EditMode.Marks) return;
            var b = canvas.Selected.First() as LevelObject; var s = canvas.Selected.First() as LevelSprite; int v, n, x = 0, p = 0;
            if (b != null)
            {
                // tipos especiais 00 e 01 são saída e salto de tela, não blocos
                if (!Hex(sizeBox.Text, 0xFF, out v) || !Hex(numBox.Text, 0x3F, out n) || n == 0 && v < 2 || LevelObject.IsDirect(n) && n != b.Num) { ShowSelection(); return; }
                if (v == b.Size && n == b.Num) return;
                PushUndo(); b.Size = v; b.Num = n;
            }
            else
            {
                if (!Hex(numBox.Text, 0xFE, out n) || !Hex(extraBox.Text, 3, out x) || paramBox.Enabled && !Hex(paramBox.Text, 0xFF, out p)) { ShowSelection(); return; }
                if (n == s.Id && x == s.Extra && p == s.Param) return;
                PushUndo(); s.Id = n; s.Extra = x; s.Param = p;
            }
            Rebuild();
        }

        // ---------- arquivo ----------
        bool AskSave()
        {
            if (rom == null || !CommitLevel()) return rom == null;
            if (!fileDirty) return true;
            var r = MessageBox.Show(this, T("Salvar as mudanças na ROM?"), "SMA2 Editor", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            return r == DialogResult.No || r == DialogResult.Yes && SaveRom(false);
        }
        static bool IsClean(string file)
        {
            if (!File.Exists(file)) return false;
            using (var h = SHA1.Create()) return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(file))).Replace("-", "") == CleanSha1;
        }
        bool SaveRom(bool ask)
        {
            if (rom == null || !CommitLevel()) return false;
            try
            {
                string to = path;
                if (ask || IsClean(path))
                {
                    if (!ask) MessageBox.Show(this, T("Esta é a ROM original. Para protegê-la, salve sua versão com outro nome."), "SMA2 Editor", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    using (var d = new SaveFileDialog { Filter = T("ROM de GBA") + "|*.gba", FileName = Path.GetFileNameWithoutExtension(path) + " (" + T("editada") + ").gba", InitialDirectory = Path.GetDirectoryName(Path.GetFullPath(path)) })
                    { if (d.ShowDialog(this) != DialogResult.OK) return false; to = d.FileName; }
                    if (IsClean(to)) { Warn("Esse arquivo é a ROM original. Escolha outro nome."); return false; }
                    backedUp = false;
                }
                // grava num arquivo temporário e só então troca, para uma falha não estragar a ROM
                string tmp = to + ".tmp";
                File.WriteAllBytes(tmp, rom.Data);
                if (!File.Exists(to)) File.Move(tmp, to);
                else File.Replace(tmp, to, backedUp ? null : to + ".bak");
                backedUp = true; path = to; fileDirty = false; UpdateTitle(); status.Text = T("Salvo em {0}", to);
                return true;
            }
            catch (Exception e) { Warn(T("A ROM não foi salva.") + "\n\n" + e.Message); return false; }
        }
        bool ChooseEmulator()
        {
            using (var d = new OpenFileDialog { Filter = T("Emulador") + "|*.exe", Title = T("Escolha o emulador de GBA") })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return false;
                emulator = d.FileName;
                SetConfig(0, emulator); return true;
            }
        }
        /// Guardados ao lado do programa: linha 0 = emulador, linha 1 = idioma.
        public static string Config(int line) { try { return File.ReadAllLines(ConfigFile).ElementAtOrDefault(line) ?? ""; } catch (Exception) { return ""; } }
        void SetConfig(int line, string value)
        {
            var l = new[] { Config(0), Config(1) }; l[line] = value;
            try { File.WriteAllLines(ConfigFile, l); } catch (Exception e) { Warn(T("Não deu para guardar a escolha.") + "\n\n" + e.Message); }
        }

        // ---------- ferramentas do Lunar Magic ----------
        string AskFile(FileDialog d, string kind, string pattern, string name = null)
        {
            using (d) { d.Filter = T(kind) + "|" + pattern; if (name != null) d.FileName = name; return d.ShowDialog(this) == DialogResult.OK ? d.FileName : null; }
        }
        string LevelName(string end) { return "SMA2 " + level.Number.ToString("X3") + end; }
        /// Mostra o motivo se a ação falhar, sem mudar a fase nem a ROM.
        void Try(string failure, Action a) { try { a(); } catch (Exception e) { Warn(T(failure) + "\n\n" + e.Message); } }
        void ExportLevel()
        {
            if (level == null || !CommitLevel()) return;
            string f = AskFile(new SaveFileDialog(), "Fase do SMA2", "*.sma2", LevelName(".sma2")); if (f == null) return;
            Try("O arquivo não foi salvo.", () => { File.WriteAllBytes(f, LevelFile.Save(level)); status.Text = T("Salvo em {0}", f); });
        }
        void ImportLevel()
        {
            if (level == null) return;
            string f = AskFile(new OpenFileDialog(), "Fase do SMA2", "*.sma2"); if (f == null) return;
            Try("A fase não foi importada.", () => { var lv = LevelFile.Load(File.ReadAllBytes(f), level); if (!Transplant.IsIn(rom) && lv.Objects.Concat(lv.Objects2 ?? new List<LevelObject>()).Any(b => LevelObject.IsDirect(b.Num))) throw new InvalidDataException(T("Esta fase tem blocos avulsos, que só funcionam numa ROM com transplante.")); PushUndo(); level = lv; canvas.Level = lv; canvas.Selected.Clear(); if (canvas.Mode == EditMode.Blocks2) { canvas.Mode = EditMode.Blocks; layerBox.SelectedIndex = 0; } Rebuild(); AfterLoad(); FillLists(); });
        }
        void ExportImage()
        {
            if (level == null) return;
            string f = AskFile(new SaveFileDialog(), "Imagem PNG", "*.png", LevelName(".png")); if (f == null) return;
            Try("O arquivo não foi salvo.", () => { using (var b = canvas.Picture()) b.Save(f, System.Drawing.Imaging.ImageFormat.Png); status.Text = T("Salvo em {0}", f); });
        }
        void CreateIps()
        {
            if (rom == null || !CommitLevel()) return;
            MessageBox.Show(this, T("O patch guarda só as suas mudanças, sem o jogo dentro.\nEscolha agora a ROM original, para comparar."), "SMA2 Editor", MessageBoxButtons.OK, MessageBoxIcon.Information);
            string from = AskFile(new OpenFileDialog(), "ROM de GBA", "*.gba"); if (from == null) return;
            string f = AskFile(new SaveFileDialog(), "Patch IPS", "*.ips", Path.GetFileNameWithoutExtension(path) + ".ips"); if (f == null) return;
            Try("O arquivo não foi salvo.", () => { var before = File.ReadAllBytes(from); new RomFile(before); File.WriteAllBytes(f, Ips.Create(before, rom.Data)); status.Text = T("Salvo em {0}", f); });
        }
        void ApplyIps()
        {
            if (rom == null || !AskSave()) return;
            string f = AskFile(new OpenFileDialog(), "Patch IPS", "*.ips"); if (f == null) return;
            Try("O patch não foi aplicado.", () => { if (Use(new RomFile(Ips.Apply(rom.Data, File.ReadAllBytes(f))), path, level.Number)) { fileDirty = true; UpdateTitle(); status.Text = T("Patch aplicado. A ROM no disco só muda quando você salvar."); } });
        }
        void TransplantHack()
        {
            if (rom == null || !AskSave()) return;
            string f = AskFile(new OpenFileDialog(), "ROM de SNES", "*.smc;*.sfc"); if (f == null) return;
            Try("O transplante não foi feito.", () =>
            {
                var target = new RomFile((byte[])rom.Data.Clone()); List<string> r; UseWaitCursor = true;
                try { r = Transplant.Run(target, File.ReadAllBytes(f), p => { status.Text = T("Transplantando... {0}%", p); status.GetCurrentParent().Refresh(); }); } finally { UseWaitCursor = false; }
                if (!Use(target, path, level.Number)) return;
                fileDirty = true; UpdateTitle(); status.Text = T("Transplante feito. A ROM no disco só muda quando você salvar.");
                MessageBox.Show(this, r[0] + (r.Count == 1 ? "" : "\n\n" + T("Não vieram ou mudaram:") + "\n" + string.Join("\n", r.Skip(1).Take(25))), T("Transplantar um hack de SNES (experimental)"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            });
        }
        void CheckLevel()
        {
            if (level == null || !CommitLevel()) return;
            var r = LevelTools.Check(rom, level, canvas.Image, Fits); MessageBox.Show(this, r[0] + "\n\n" + string.Join("\n", r.Skip(1)), T("Conferir fase {0}", level.Number.ToString("X3")), MessageBoxButtons.OK, r.Count == 2 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
        void RenameLevel()
        {
            if (level == null || !CommitLevel()) return;
            string old = rom.MapName(level.Number); if (old == "") { Warn("Esta fase não tem nome no mapa."); return; }
            string now = Ask("Nome da fase no mapa", "Até 19 letras: A a Z, 1 a 7 e ! . - , ? # '", old); if (now == null || now == old) return;
            Try("O nome não foi trocado.", () => { rom.SetMapName(level.Number, now); fileDirty = true; int n = level.Number; Survey(); loading = true; levelList.SelectedIndex = n; loading = false; AfterLoad(); });
        }
        string Ask(string title, string label, string value)
        {
            using (var f = new Form { Text = T(title), ClientSize = new Size(380, 104), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, Font = Font })
            {
                var box = new TextBox { Text = value, Bounds = new Rectangle(12, 34, 356, 24) }; var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Bounds = new Rectangle(184, 68, 88, 26) }; var no = new Button { Text = T("Cancelar"), DialogResult = DialogResult.Cancel, Bounds = new Rectangle(280, 68, 88, 26) };
                f.Controls.AddRange(new Control[] { new Label { Text = T(label), Bounds = new Rectangle(12, 10, 356, 20) }, box, ok, no }); f.AcceptButton = ok; f.CancelButton = no;
                return f.ShowDialog(this) == DialogResult.OK ? box.Text : null;
            }
        }
        void InsertByNumber()
        {
            if (level == null) return;
            if (tabs.SelectedIndex > 1) tabs.SelectedIndex = 0; bool sprite = tabs.SelectedIndex == 1;
            string t = Ask("Colocar por número", sprite ? "Número do sprite, em hexadecimal (00 a FE)" : "Número e tamanho do bloco, em hexadecimal (ex.: 14 2F)", ""); if (t == null) return;
            var p = t.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries); int n = 0, size = 0x11;
            if (p.Length < 1 || p.Length > (sprite ? 1 : 2) || !Hex(p[0], sprite ? 0xFE : 0x3F, out n) || p.Length == 2 && !Hex(p[1], 0xFF, out size) || !sprite && (n == 0 && size < 2 || LevelObject.IsDirect(n))) { Warn("Esse número não vale."); return; }
            // no meio da parte visível
            int z = 16 * canvas.Zoom; var cell = new Point(Math.Min(canvas.Image.Columns - 1, (canvas.ClientSize.Width / 2 - canvas.AutoScrollPosition.X) / z), Math.Min(canvas.Image.Height / 16 - 1, (canvas.ClientSize.Height / 2 - canvas.AutoScrollPosition.Y) / z));
            PushUndo(); SetPlacing(false); canvas.Selected.Clear();
            if (sprite) { var s = new LevelSprite { Id = n }; Level.Place(s, cell, canvas.Image.Vertical); level.Sprites.Add(s); canvas.Selected.Add(s); }
            else { var b = new LevelObject { Num = n, Size = size }; Level.Place(b, cell, canvas.Upright); canvas.Layer.Add(b); canvas.Selected.Add(b); }
            Rebuild();
        }
        void Order(int where)
        {
            if (level == null || canvas.Selected.Count == 0 || canvas.Mode == EditMode.Marks || canvas.SpriteMode) return;     // a ordem dos sprites é a posição deles
            var before = level.Clone(); LevelTools.Reorder(canvas.Layer, canvas.Selected, where); if (Same(before, level)) return;
            undo.Add(before); redo.Clear(); levelDirty = true; Rebuild();
        }
        /// Apaga tudo do que está sendo editado: os blocos da camada ou os sprites. Entradas e saídas ficam.
        void DeleteAll()
        {
            if (level == null || canvas.Mode == EditMode.Marks) return;
            SelectAll(); Delete();
        }

        void EditMessages()
        {
            if (rom == null || !CommitLevel()) return;
            using (var f = new MessageForm(rom, names)) { f.ShowDialog(this); if (f.Changed) { fileDirty = true; UpdateTitle(); } }
        }

        /// Abre o emulador direto na fase aberta, numa cópia temporária. Não salva nem muda a ROM do usuário.
        void TestLevel()
        {
            if (level == null || !CommitLevel()) return;
            if (string.IsNullOrEmpty(emulator) || !File.Exists(emulator)) if (!ChooseEmulator()) return;
            try
            {
                string file = null; var data = rom.TestRom(level.Number); string dir = Path.Combine(Path.GetTempPath(), "Sma2Editor"); Directory.CreateDirectory(dir);
                for (int i = 1; file == null; i++)
                    try { File.WriteAllBytes(Path.Combine(dir, "teste" + i + ".gba"), data); file = Path.Combine(dir, "teste" + i + ".gba"); }
                    catch (IOException) { if (i == 9) throw; }   // o emulador anterior ainda usa o arquivo
                Process.Start(new ProcessStartInfo(emulator, "\"" + file + "\"") { UseShellExecute = false });
                status.Text = T("Testando a fase {0}. A ROM salva não mudou.", level.Number.ToString("X3"));
            }
            catch (Exception e) { Warn(T("O teste não abriu.") + "\n\n" + e.Message); }
        }
        void TestRom()
        {
            if (rom == null) return;
            if (!CommitLevel() || (fileDirty || IsClean(path)) && !SaveRom(false)) return;
            if (string.IsNullOrEmpty(emulator) || !File.Exists(emulator)) if (!ChooseEmulator()) return;
            try { Process.Start(new ProcessStartInfo(emulator, "\"" + path + "\"") { UseShellExecute = false }); }
            catch (Exception e) { Warn(T("O emulador não abriu.") + "\n\n" + e.Message); }
        }

        void UpdateTitle() { Text = (path == null ? "" : (fileDirty || levelDirty ? "*" : "") + Path.GetFileName(path) + " - ") + "SMA2 Editor"; }
        static bool Hex(string s, int max, out int v) { return int.TryParse(s, System.Globalization.NumberStyles.AllowHexSpecifier, null, out v) && v >= 0 && v <= max; }
        void Warn(string t) { MessageBox.Show(this, T(t), "SMA2 Editor", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
}
