using System;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("SMA2 Editor")]
[assembly: AssemblyVersion("1.1.0.0")]

namespace Sma2Editor
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (s, e) => MessageBox.Show(Lang.T("Erro inesperado: {0}\n\nA ROM no disco não foi alterada por este erro.", e.Exception.Message), "SMA2 Editor", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Lang.Use(MainForm.Config(1));
            var form = new MainForm(args.Length > 0 ? args[0] : null);
            for (Application.Run(form); form.Restart; Application.Run(form)) form = new MainForm(null, form);     // trocar de idioma refaz a janela
        }
    }
}
