// Ferramentas sobre fases e ROMs, sem dependência de janela: arquivo de fase, patch IPS, ordem e conferência.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Sma2Editor
{
    /// Uma fase num arquivo .sma2, para guardar ou levar a outra ROM. As entradas secundárias ficam de fora: seus números são da ROM inteira.
    public static class LevelFile
    {
        static readonly byte[] Magic = Encoding.ASCII.GetBytes("SMA2FASE1");
        public static byte[] Save(Level lv)
        {
            var o = new List<byte>(Magic); var rest = new List<byte> { lv.Background };
            rest.AddRange(BitConverter.GetBytes(lv.Layer2Pointer)); rest.AddRange(lv.Main); rest.AddRange(lv.Midway); rest.AddRange(BitConverter.GetBytes((ushort)lv.MidwayLevel));
            foreach (var part in new[] { lv.ObjectBytes(), lv.SpriteBytes(), lv.Objects2 == null ? new byte[0] : lv.Object2Bytes(), rest.ToArray() })
            { o.AddRange(BitConverter.GetBytes((ushort)part.Length)); o.AddRange(part); }
            return o.ToArray();
        }
        /// Lê o arquivo como a fase de número dado, mantendo as entradas secundárias dela.
        public static Level Load(byte[] file, Level into)
        {
            var parts = new List<byte[]>(); int p = Magic.Length;
            if (file.Length < p || !file.Take(p).SequenceEqual(Magic)) throw new InvalidDataException(Lang.T("Este arquivo não é uma fase salva por este editor."));
            while (p + 2 <= file.Length && parts.Count < 4) { int n = file[p] | file[p + 1] << 8; if (p + 2 + n > file.Length) break; parts.Add(file.Skip(p + 2).Take(n).ToArray()); p += 2 + n; }
            if (parts.Count < 4 || p != file.Length || parts[3].Length != 16 || !Ends(parts[0], true) || !Ends(parts[1], false) || parts[2].Length > 0 && !Ends(parts[2], true)) throw new InvalidDataException(Lang.T("O arquivo da fase está incompleto ou estragado."));
            var lv = Level.Parse(into.Number, parts[0], parts[1]); var r = parts[3];
            lv.Background = r[0]; lv.Layer2Pointer = BitConverter.ToUInt32(r, 1); lv.Main = r.Skip(5).Take(5).ToArray(); lv.Midway = r.Skip(10).Take(4).ToArray(); lv.MidwayLevel = r[14] | r[15] << 8;
            if (parts[2].Length > 0) { lv.Objects2 = Level.ParseObjects(parts[2]); lv.Header2 = parts[2].Take(Level.HeaderSize).ToArray(); }
            lv.Entrances = into.Entrances.Select(e => e.Clone()).ToList(); return lv;
        }
        /// A lista termina exatamente no fim dos bytes.
        static bool Ends(byte[] d, bool objects)
        {
            int p = objects ? Level.HeaderSize : 1;
            while (p < d.Length && d[p] != 0xFF)
            {
                if (p + 3 >= d.Length) return false;
                p += (objects ? (d[p] & 0x60) == 0 && (d[p + 1] & 0xF0) == 0 && d[p + 2] == 0 : LevelSprite.HasParam(d[p + 2])) ? 4 : 3;
            }
            return p == d.Length - 1;
        }
    }

    public static class Ips
    {
        public static byte[] Create(byte[] before, byte[] now)
        {
            var o = new List<byte>(Encoding.ASCII.GetBytes("PATCH")); int last = now.Length - 1;
            Func<int, bool> differs = i => now[i] != (i < before.Length ? before[i] : 0) || i == last && now.Length > before.Length;     // o último byte garante o tamanho novo
            for (int i = 0; i < now.Length; i++)
            {
                if (!differs(i)) continue;
                int start = i == 0x454F46 ? i - 1 : i, end = i + 1;                       // este endereço em bytes é "EOF", que terminaria o patch
                while (end < now.Length && end - start < 0xFFFF && (differs(end) || end + 4 < now.Length && differs(end + 4))) end++;
                if (start > 0xFFFFFF) throw new InvalidOperationException(Lang.T("As mudanças passam do limite de 16 MB do formato IPS."));
                o.Add((byte)(start >> 16)); o.Add((byte)(start >> 8)); o.Add((byte)start); o.Add((byte)((end - start) >> 8)); o.Add((byte)(end - start));
                for (int k = start; k < end; k++) o.Add(now[k]);
                i = end - 1;
            }
            o.AddRange(Encoding.ASCII.GetBytes("EOF")); return o.ToArray();
        }
        public static byte[] Apply(byte[] rom, byte[] patch)
        {
            var bad = new InvalidDataException(Lang.T("Este arquivo não é um patch IPS válido."));
            if (patch.Length < 8 || Encoding.ASCII.GetString(patch, 0, 5) != "PATCH") throw bad;
            var d = (byte[])rom.Clone(); int p = 5;
            while (true)
            {
                if (p + 3 > patch.Length) throw bad;
                int at = patch[p] << 16 | patch[p + 1] << 8 | patch[p + 2]; p += 3; if (at == 0x454F46) return d;
                if (p + 2 > patch.Length) throw bad;
                int n = patch[p] << 8 | patch[p + 1]; bool run = n == 0; p += 2;
                if (run) { if (p + 3 > patch.Length) throw bad; n = patch[p] << 8 | patch[p + 1]; p += 2; }
                if (p + (run ? 1 : n) > patch.Length) throw bad;
                if (at + n > d.Length) Array.Resize(ref d, at + n);
                for (int k = 0; k < n; k++) d[at + k] = patch[run ? p : p + k];
                p += run ? 1 : n;
            }
        }
    }

    public static class LevelTools
    {
        /// Muda quem fica na frente. where: 2 = na frente de tudo, 1 = um passo à frente, -1 = um passo atrás, -2 = atrás de tudo.
        public static void Reorder<X>(List<X> list, ICollection<object> chosen, int where)
        {
            if (Math.Abs(where) == 2)
            {
                var mine = list.Where(b => chosen.Contains(b)).ToList(); list.RemoveAll(b => chosen.Contains(b));
                list.InsertRange(where > 0 ? list.Count : 0, mine); return;
            }
            for (int k = 1; k < list.Count; k++)
            {
                int i = where > 0 ? list.Count - 1 - k : k, to = i + where;
                if (chosen.Contains(list[i]) && !chosen.Contains(list[to])) { var x = list[i]; list[i] = list[to]; list[to] = x; }
            }
        }

        /// Resumo e problemas da fase, em frases prontas. A primeira linha é sempre o resumo.
        public static List<string> Check(RomFile rom, Level lv, LevelImage img, Func<int, bool> fits)
        {
            var o = new List<string>(); var blocks = lv.Objects.Where(b => !b.Exit).ToList(); var exits = lv.Objects.Where(b => b.Exit).ToList();
            o.Add(Lang.T("{0} blocos, {1} sprites, {2} saídas, {3} bytes.", blocks.Count, lv.Sprites.Count, exits.Count, lv.ObjectBytes().Length + lv.SpriteBytes().Length));
            var doors = new SortedSet<int>();
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i]; bool enter = b.Num == 0x0F && (b.Size & 15) == 1 || b.Num == 0x10 && b.Size >> 4 == 1 || b.Num == 0 && (b.Size == 0x47 || b.Size == 0x90);
                if (enter && img.Cells[i].Count > 0) { int c = img.Cells[i].Min(); doors.Add((img.Vertical ? c / img.Columns : c % img.Columns) / 16); }
            }
            foreach (int s in doors) if (exits.All(e => e.Screen != s)) o.Add(Lang.T("Tela {0}: tem cano ou porta de entrar, mas nenhuma saída.", s));
            foreach (var g in exits.GroupBy(e => e.Screen).OrderBy(g => g.Key))
            {
                var e = g.Last(); int slot = lv.Number & 0x100 | e.ExitDest;
                if (g.Count() > 1) o.Add(Lang.T("Tela {0}: há mais de uma saída; só a última vale.", g.Key));
                if (g.Key >= img.Screens) o.Add(Lang.T("Tela {0}: a saída fica depois do fim da fase.", g.Key));
                if ((exits.Last().ExitFlags & 2) != 0 && lv.Entrances.All(q => q.Slot != slot) && !rom.HasEntrance(slot)) o.Add(Lang.T("Tela {0}: a saída leva à entrada secundária {1}, que não existe.", g.Key, slot.ToString("X3")));
            }
            int far = blocks.Count(b => b.Screen >= img.Screens); if (far > 0) o.Add(Lang.T("{0} bloco(s) depois do fim da fase.", far));
            far = lv.Sprites.Count(s => s.Screen >= img.Screens); if (far > 0) o.Add(Lang.T("{0} sprite(s) depois do fim da fase.", far));
            if (lv.Sprites.Count > 128) o.Add(Lang.T("Há {0} sprites. O jogo só cria os primeiros 128.", lv.Sprites.Count));
            foreach (int id in lv.Sprites.Select(s => s.Id).Distinct().Where(i => !fits(i))) o.Add(Lang.T("Sprite {0} ({1}): pode sair com o desenho errado nesta fase.", id.ToString("X2"), Names.Sprite(id)));
            if (o.Count == 1) o.Add(Lang.T("Nenhum problema encontrado."));
            return o;
        }
    }
}
