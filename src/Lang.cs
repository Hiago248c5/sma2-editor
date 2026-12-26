// Textos em vários idiomas. A chave é o texto em português; as traduções ficam em idiomas/textos.tsv, dentro do programa.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Sma2Editor
{
    public static class Lang
    {
        public static readonly string[] Codes, Names;            // na ordem das colunas do arquivo
        static readonly Dictionary<string, string[]> texts = new Dictionary<string, string[]>();
        static int column;
        public static string Chosen { get; private set; }        // "" = automático

        static Lang()
        {
            Codes = new[] { "pt-BR" }; Names = new[] { "Português (Brasil)" }; Chosen = "";
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("textos.tsv"))
            {
                if (s == null) return;                           // nos testes: tudo em português
                var rows = new StreamReader(s).ReadToEnd().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split('\t').Select(c => c.Replace("\\n", "\n")).ToArray()).ToList();
                Codes = rows[0]; Names = rows[1];
                foreach (var r in rows.Skip(2)) texts[r[0]] = r;
            }
        }
        /// Usa o idioma pedido; se vazio ou desconhecido, o do sistema; se não houver tradução para ele, inglês dos EUA.
        public static void Use(string code)
        {
            column = Array.IndexOf(Codes, code); Chosen = column < 0 ? "" : code; if (column >= 0) return;
            string system = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            column = Array.FindIndex(Codes, c => c.Split('-')[0] == system); if (column < 0) column = Math.Max(0, Array.IndexOf(Codes, "en-US"));
        }
        public static string T(string text, params object[] args)
        {
            string[] r; if (column > 0 && text != null && texts.TryGetValue(text, out r)) text = r[column];
            return args.Length == 0 ? text : string.Format(text, args);
        }
    }
}
