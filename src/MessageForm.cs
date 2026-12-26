// Edita os textos das caixas de mensagem do jogo.
using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Sma2Editor
{
    public sealed class MessageForm : Form
    {
        sealed class Entry { public int Index; public bool Alt; public string Title; public override string ToString() { return Title; } }
        readonly ListBox list = new ListBox { Dock = DockStyle.Left, Width = 290, IntegralHeight = false };
        readonly TextBox box = new TextBox { Dock = DockStyle.Fill, Multiline = true, AcceptsReturn = true, WordWrap = false, Font = new Font("Consolas", 14f), ScrollBars = ScrollBars.Both };
        readonly RomFile rom; Entry open; string original;
        public bool Changed;

        public MessageForm(RomFile rom, string[] names)
        {
            this.rom = rom; Text = Lang.T("Mensagens do jogo"); Size = new Size(780, 480); StartPosition = FormStartPosition.CenterParent; Font = new Font("Segoe UI", 9f); MinimizeBox = false;
            for (int i = 0; i < RomFile.Messages; i++)
                foreach (bool alt in new[] { false, true })
                {
                    string text = rom.Message(i, alt); if (text == null) continue;
                    string first = text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l != "") ?? Lang.T("(vazia)");
                    list.Items.Add(new Entry { Index = i, Alt = alt, Title = (i + 1).ToString("00") + (alt ? "b " : "  ") + rom.MessageLevel(i, names) + first });
                }
            var hint = new Label { Dock = DockStyle.Top, Height = 58, Padding = new Padding(6), Text = Lang.T("Até 8 linhas de 24 letras. O jogo tem letras sem acento e alguns acentos (é, à, á, í, ó, ú, â, ê, ô, ç, ñ). Os itens com 'b' são a segunda versão da mesma mensagem.") };
            var save = new Button { Text = Lang.T("Aplicar"), Width = 100 }; var close = new Button { Text = Lang.T("Fechar"), Width = 100, DialogResult = DialogResult.Cancel };
            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 36, FlowDirection = FlowDirection.RightToLeft }; bottom.Controls.Add(close); bottom.Controls.Add(save);
            Controls.Add(box); Controls.Add(hint); Controls.Add(bottom); Controls.Add(list); CancelButton = close;
            save.Click += (s, e) => Apply();
            list.SelectedIndexChanged += (s, e) =>
            {
                if (list.SelectedItem == open) return;
                if (!Apply()) { list.SelectedItem = open; return; }
                Open((Entry)list.SelectedItem);
            };
            FormClosing += (s, e) => { if (!Apply()) e.Cancel = MessageBox.Show(this, Lang.T("Fechar e perder a mudança desta mensagem?"), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.No; };
            list.SelectedIndex = 0;
        }
        void Open(Entry e) { open = e; original = box.Text = rom.Message(e.Index, e.Alt).TrimEnd().Replace("\n", "\r\n"); original = box.Text; }
        bool Apply()
        {
            if (open == null || box.Text == original) return true;
            try { rom.SetMessage(open.Index, open.Alt, box.Text); original = box.Text; Changed = true; return true; }
            catch (Exception e) { MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return false; }
        }
    }
}
