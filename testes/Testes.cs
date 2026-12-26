// Testes do núcleo. Uso: testar.cmd "caminho\da\rom.gba" [primeira] [ultima]   ou   testar.cmd "rom.gba" jogo
// Não grava nada no disco: trabalha só em memória.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Sma2Editor;

static class Testes
{
    static int falhas;
    static void Ok(bool c, string nome) { if (!c) { falhas++; Console.WriteLine("FALHOU: " + nome); } }

    static int Main(string[] a)
    {
        var dados = File.ReadAllBytes(a[0]);
        int de = a.Length > 1 && a[1] != "jogo" ? int.Parse(a[1]) : 0, ate = a.Length > 2 ? int.Parse(a[2]) : RomFile.Levels;
        if (a.Length > 1 && a[1] == "jogo") { Jogo(dados); Console.WriteLine(falhas == 0 ? "Tudo certo (jogo)" : falhas + " falha(s)"); return falhas == 0 ? 0 : 1; }
        if (de == 0) { Ferramentas(dados); Gravacao(dados); }
        Varredura(dados, de, ate);
        Console.WriteLine(falhas == 0 ? "Tudo certo (" + de + " a " + (ate - 1) + ")" : falhas + " falha(s)");
        return falhas == 0 ? 0 : 1;
    }

    // O jogo tem de ler exatamente os blocos que o editor leu, e regravar não pode mudar a fase.
    static void Varredura(byte[] dados, int de, int ate)
    {
        var rom = new RomFile((byte[])dados.Clone()); var r = new LevelRenderer(rom);
        for (int i = de; i < ate; i++)
        {
            string n = "fase " + i.ToString("X3") + " ";
            var lv = rom.Read(i); var bytes = lv.ObjectBytes(); var img = r.Render(lv, true, true);
            var vistos = new List<int>();
            for (int p = Level.HeaderSize; bytes[p] != 0xFF; ) { vistos.Add(p); p += (bytes[p] & 0x60) == 0 && (bytes[p + 1] & 0xF0) == 0 && bytes[p + 2] == 0 ? 4 : 3; }
            Ok(vistos.SequenceEqual(r.SeenOffsets), n + "leitura igual à do jogo");
            if (!rom.RawObjects(i).SequenceEqual(bytes)) Ok(r.RenderRaw(i).Pixels.SequenceEqual(img.Pixels), n + "regravada igual");
            var sp = lv.SpriteBytes(); var lv2 = Level.Parse(i, bytes, sp);
            Ok(lv2.ObjectBytes().SequenceEqual(bytes) && lv2.SpriteBytes().SequenceEqual(sp), n + "ler e gravar é estável");
            Ok(sp.Length == rom.RawSprites(i).Length, n + "nenhum sprite perdido");
            Ok(lv.Objects2 == null || img.Cells2.Length == lv.Objects2.Count(o => !o.Exit) && (lv.Objects2.Count == 0 || img.Cells2.Any(c => c.Count > 0)), n + "blocos da camada 2 localizados");
        }
    }

    // Arquivo de fase, patch IPS, ordem dos blocos, conferência, nome no mapa e idioma.
    static void Ferramentas(byte[] dados)
    {
        var rom = new RomFile((byte[])dados.Clone());
        foreach (int i in Enumerable.Range(0, RomFile.Levels))
        {
            var lv = rom.Read(i); var volta = LevelFile.Load(LevelFile.Save(lv), rom.Read(i)); Ok(volta.Fingerprint().SequenceEqual(lv.Fingerprint()), "arquivo da fase " + i.ToString("X3"));
        }
        var arquivo = LevelFile.Save(rom.Read(0x105));
        foreach (var ruim in new[] { new byte[0], new byte[50], arquivo.Take(arquivo.Length - 1).ToArray(), arquivo.Take(40).ToArray() }) try { LevelFile.Load(ruim, rom.Read(0x105)); Ok(false, "recusa arquivo ruim"); } catch (InvalidDataException) { }

        Func<byte[], byte[], bool> ips = (a, b) => Ips.Apply(a, Ips.Create(a, b)).SequenceEqual(b);
        var grande = new byte[0x480000]; var g2 = (byte[])grande.Clone(); g2[0] = 1; g2[0x454F46] = 7; g2[g2.Length - 1] = 9;     // 0x454F46 em bytes é "EOF"
        var corrido = (byte[])grande.Clone(); for (int i = 1000; i < 200000; i++) corrido[i] = 5;
        Ok(ips(grande, grande) && ips(grande, g2) && ips(grande, corrido) && ips(new byte[10], new byte[40]), "patch IPS ida e volta");
        Ok(Ips.Apply(new byte[8], new byte[] { 80, 65, 84, 67, 72, 0, 0, 2, 0, 0, 0, 3, 6, 69, 79, 70 }).SequenceEqual(new byte[] { 0, 0, 6, 6, 6, 0, 0, 0 }), "patch IPS com repetição");
        foreach (var ruim in new[] { new byte[0], new byte[20], new byte[] { 80, 65, 84, 67, 72, 0, 0, 2, 0, 9, 1 } }) try { Ips.Apply(new byte[8], ruim); Ok(false, "recusa patch ruim"); } catch (InvalidDataException) { }

        Func<int, string> ordem = para => { var l = "abcde".ToList(); LevelTools.Reorder(l, new HashSet<object> { 'b', 'c' }, para); return new string(l.ToArray()); };
        Ok(ordem(1) == "adbce" && ordem(-1) == "bcade" && ordem(2) == "adebc" && ordem(-2) == "bcade", "ordem dos blocos");

        var fase = rom.Read(0x105); var r = new LevelRenderer(rom); fase.Objects.Add(new LevelObject { Exit = true, Screen = 31 });
        Ok(LevelTools.Check(rom, fase, r.Render(fase, true, true), i => true).Any(s => s.StartsWith("Tela 31")), "conferência acha saída fora da fase");

        var nomes = Enumerable.Range(0, RomFile.Levels).Select(rom.MapName).ToArray(); rom.SetMapName(0x105, "teste 1!");
        Ok(rom.MapName(0x105) == "TESTE 1!" && Enumerable.Range(0, RomFile.Levels).All(i => i == 0x105 || rom.MapName(i) == nomes[i]), "nome no mapa");
        rom.SetMapName(0x105, nomes[0x105]); Ok(rom.MapName(0x105) == nomes[0x105], "nome no mapa volta");

        var fio = System.Threading.Thread.CurrentThread; var antes = fio.CurrentUICulture;
        foreach (var c in new[] { "pt-BR|Salvar", "pt-PT|Salvar", "en-GB|Save", "es-MX|Guardar", "ja-JP|Save", "de-DE|Save" }) { fio.CurrentUICulture = new System.Globalization.CultureInfo(c.Split('|')[0]); Lang.Use(""); Ok(Lang.T("Salvar") == c.Split('|')[1], "idioma do sistema " + c); }
        Lang.Use("es-ES"); Ok(Lang.T("Salvar") == "Guardar" && Lang.Chosen == "es-ES", "idioma escolhido"); Lang.Use("xx"); Ok(Lang.Chosen == "", "idioma desconhecido é automático"); fio.CurrentUICulture = antes; Lang.Use("pt-BR");
    }

    static void Gravacao(byte[] dados)
    {
        var rom = new RomFile((byte[])dados.Clone());
        for (int i = 0; i < RomFile.Levels; i++)
        {
            var q = rom.Read(i);     // algumas fases têm saltos de tela redundantes; essas encolhem ao regravar
            if (q.ObjectBytes().SequenceEqual(rom.RawObjects(i)) && q.SpriteBytes().SequenceEqual(rom.RawSprites(i))) rom.Write(q);
        }
        Ok(rom.Data.SequenceEqual(dados), "gravar sem mudar não altera a ROM");

        // cresce uma fase: só ela muda
        var antes = Enumerable.Range(0, RomFile.Levels).Select(i => rom.RawObjects(i).Concat(rom.RawSprites(i)).ToArray()).ToArray();
        var lv = rom.Read(0x105);
        for (int i = 0; i < 40; i++) lv.Objects.Add(new LevelObject { Screen = i % 20, X = 5, Y = 31, Num = 0x3F, Size = 0x11 });   // inclui o caso do byte 0xFF
        lv.Sprites.Add(new LevelSprite { Screen = 0, X = 3, Y = 10, Id = 0x0F });
        lv.Sprites.Add(new LevelSprite { Screen = 0, X = 2, Y = 10, Id = 0xFC, Param = 0x7F });
        rom.Write(lv);
        var volta = rom.Read(0x105);
        Ok(volta.ObjectBytes().SequenceEqual(lv.ObjectBytes()) && volta.SpriteBytes().SequenceEqual(lv.SpriteBytes()), "fase aumentada volta igual");
        Ok(volta.Objects.Count == lv.Objects.Count && volta.Sprites.Count(s => s.Id == 0xFC && s.Param == 0x7F) == 1, "contagem de itens");
        Ok(Enumerable.Range(0, RomFile.Levels).All(i => i == 0x105 || antes[i].SequenceEqual(rom.RawObjects(i).Concat(rom.RawSprites(i)))), "outras fases intactas");
        Ok(Enumerable.Range(0, 0x300000).Count(i => rom.Data[i] != dados[i]) <= 8, "só os ponteiros mudam na área original");

        // editar muitas vezes não consome a ROM
        int fim0 = Fim(rom.Data);
        for (int i = 0; i < 60; i++) { lv.Objects.Add(new LevelObject { Screen = 1, X = 5, Y = 5, Num = 5, Size = 0 }); rom.Write(lv); }
        Ok(Fim(rom.Data) - fim0 < 2000 && rom.Data.Length == dados.Length, "espaço reaproveitado");

        // fases que dividem os mesmos dados: mudar uma não muda a outra
        var grupo = Enumerable.Range(0, RomFile.Levels).GroupBy(i => rom.Ptr(rom.L1Table + i * 4)).First(q => q.Count() > 1).Take(2).ToArray();
        var outra = rom.RawObjects(grupo[1]); var um = rom.Read(grupo[0]); um.Header[0] ^= 0x20; rom.Write(um);
        Ok(outra.SequenceEqual(rom.RawObjects(grupo[1])) && !outra.SequenceEqual(rom.RawObjects(grupo[0])), "dados compartilhados");

        // todas aumentadas ao mesmo tempo
        var tudo = new RomFile((byte[])dados.Clone()); var esperado = new List<byte[]>();
        for (int i = 0; i < RomFile.Levels; i++) { var q = tudo.Read(i); for (int k = 0; k < 9; k++) q.Objects.Add(new LevelObject { X = k, Y = 3, Num = 5 }); tudo.Write(q); esperado.Add(q.ObjectBytes()); }
        Ok(Enumerable.Range(0, RomFile.Levels).All(i => tudo.RawObjects(i).SequenceEqual(esperado[i])), "512 fases aumentadas");

        // a ROM gravada carrega no código do jogo, pelos ponteiros reais
        var g = new Gba(rom.Data); const uint G = 0x03002340;
        g.HookMap[0x1CB02 >> 1] = g.HookMap[0x1CD54 >> 1] = true;
        g.Hook = pc => { if (pc == 0x0801CD54) g.R[15] = 0x0801D150; else if (g.R8(G + 0x886) == 0x21) g.W16(G + 0x87C, 0x105); };
        g.RunFrames(20); g.W8(G + 0x56B8, 1); g.W8(G + 0x886, 0); g.RunFrames(300); g.W8(G + 0x886, 0x21);
        Ok(g.RunUntil(() => g.R8(G + 0x886) == 0x23, 120), "jogo carrega a ROM gravada");
        var img = new LevelRenderer(rom).Render(rom.Read(0x105), true, true); bool igual = true;
        for (int s = 0; s < img.Screens; s++) for (int c = 0; c < 0x1B0; c++) igual &= (img.Tiles[(c >> 4) * img.Columns + s * 16 + (c & 15)] & 255) == g.Ewram[0x2800 + s * 0x1B0 + c];
        Ok(igual, "fase no jogo igual à do editor");
        Ok(g.R32(g.R32(G + 0x1C58) + 0x1194) == rom.U32(rom.SpriteTable + 0x105 * 4), "jogo usa os sprites gravados");
        try { new RomFile(new byte[0x400000]); Ok(false, "recusa ROM errada"); } catch (InvalidDataException) { }
    }
    const uint G = 0x03002340;
    static uint S(Gba g) { return g.R32(G + 0x1C58); }
    static int Tempo(Gba g) { return g.R8(S(g) + 0x116A) * 100 + g.R8(S(g) + 0x116B) * 10 + g.R8(S(g) + 0x116C); }
    static bool Espera(Gba g, int estado, int quadros) { for (int i = 0; i < quadros; i++) { if (g.R8(G + 0x886) == estado) return true; g.RunFrames(1); } return false; }
    static Gba Abrir(RomFile rom, int fase, string nome)
    {
        var g = new Gba(rom.TestRom(fase)); Ok(Espera(g, 0x24, 400), nome + ": chega ao jogo"); Ok(g.R16(S(g) + 0x8EE) == fase, nome + ": fase certa"); return g;
    }

    // Joga de verdade as ROMs editadas no emulador interno.
    static void Jogo(byte[] dados)
    {
        // músicas: as 10 do jogo e as 6 extras
        var esperadas = new[] { 5, 7, 6, 0x15, 9, 0x17, 0x16, 0xA, 0x1A, 0x21, 3, 0x1C, 0x1E, 0x1D, 0x1B, 0x19 };
        System.Threading.Tasks.Parallel.For(0, 16, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 }, m =>
        {
            var rom = new RomFile((byte[])dados.Clone()); var lv = rom.Read(0x105); lv.Header[2] = (byte)(lv.Header[2] & 15 | m << 4); rom.Write(lv);
            var g = Abrir(rom, 0x105, "música " + m); g.RunFrames(30); int toca = g.R16(0x03000028); Ok(toca == esperadas[m], "música " + m + " (toca " + toca.ToString("X") + ")");
        });

        // tudo de uma vez: início, entrada secundária, saída, sprite, camada 2, mensagem
        var r = new RomFile((byte[])dados.Clone()); var a = r.Read(0x105); int slot = r.FreeEntrance(a);
        r.MoveMain(a, new System.Drawing.Point(384, 300)); var inicio = r.MainSpot(a);
        var e = new SecondaryEntrance { Slot = slot }; r.MoveEntrance(a, e, new System.Drawing.Point(1264, 260)); a.Entrances.Add(e); var lugar = r.EntranceSpot(a, e);
        Ok(Math.Abs(inicio.X - 384) <= 72 && Math.Abs(lugar.X - 1264) <= 72, "posições próximas do pedido");
        a.Objects.RemoveAll(o => o.Exit); for (int t = 0; t < 20; t++) a.Objects.Add(new LevelObject { Exit = true, Screen = t, ExitFlags = 2, ExitDest = slot & 255 });
        a.Sprites.Clear(); var goomba = new LevelSprite { Id = 0x0F }; Level.Place(goomba, new System.Drawing.Point(inicio.X / 16 + 6, 10), false); a.Sprites.Add(goomba);
        r.Write(a); r.SetMessage(8, false, "Oi!\nMensagem nova."); Ok(r.Message(8, false).StartsWith("Oi!\nMensagem nova.\n"), "mensagem");
        Ok(r.Read(0x105).Fingerprint().SequenceEqual(a.Fingerprint()), "tudo volta igual da ROM");
        for (int i = 0; i < RomFile.Levels; i++) if (i != 0x105) Ok(r.Read(i).Fingerprint().SequenceEqual(new RomFile(dados).Read(i).Fingerprint()), "fase " + i.ToString("X3") + " intacta");
        var j = Abrir(r, 0x105, "edição"); Ok(j.R16(0x03003FD0) == inicio.X && Math.Abs(j.R16(0x03003FD4) - inicio.Y) <= 24, "Mario no início novo (" + j.R16(0x03003FD0) + "," + j.R16(0x03003FD4) + " x " + inicio + ")");
        j.RunFrames(10); Ok(Enumerable.Range(0, 12).Any(i => j.R8(0x030036F8 + (uint)i * 0x64 + 0x1C) != 0 && j.R8(0x030036F8 + (uint)i * 0x64 + 0x1A) == 0x0F), "goomba vivo no jogo");
        j.W8(S(j) + 0x114B, 1); j.W8(G + 0x89A, 0); j.W8(G + 0x886, 0x20); j.RunFrames(3); Ok(Espera(j, 0x24, 400), "saída carrega"); Ok(j.R16(S(j) + 0x8EE) == 0x105 && j.R16(0x03003FD0) == lugar.X && Math.Abs(j.R16(0x03003FD4) - lugar.Y) <= 24, "entrada secundária (" + j.R16(0x03003FD0) + "," + j.R16(0x03003FD4) + " x " + lugar + ")");
        { int x0 = j.R16(0x03003FD0), t0 = Tempo(j); j.Io[0x130] = 0xEF; j.RunFrames(90); j.Io[0x130] = 0xFF; Ok(j.R16(0x03003FD0) > x0 + 20 && Tempo(j) < t0, "Mario anda e o tempo corre (x " + x0 + " para " + j.R16(0x03003FD0) + ", tempo " + t0 + " para " + Tempo(j) + ")"); }
        j.W16(0x03003FD4, 440); int f = 0; while (j.R8(G + 0x886) == 0x24 && f++ < 600) { j.RunFrames(1); } Ok(f < 600 && Espera(j, 0x24, 900) && j.R16(S(j) + 0x8EE) == 0x105, "morrer recomeça a fase (estado " + j.R8(G + 0x886).ToString("X") + ")");

        // camada 2 de blocos numa fase que tinha imagem de fundo, e a volta
        r = new RomFile((byte[])dados.Clone()); a = r.Read(0x105); r.SetBackground(a, Level.ObjectBackground); a.Objects2.Add(new LevelObject { X = 6, Y = 14, Num = 0x0D, Size = 0x33 }); r.Write(a);
        Ok(r.Read(0x105).Objects2.Count == 1, "camada 2 gravada"); j = Abrir(r, 0x105, "camada 2"); j.RunFrames(120); Ok(j.R8(G + 0x886) == 0x24, "camada 2 roda");
        // os blocos de fundo não seguram o Mario; o tipo de fase com colisão segura
        Func<int, int> cai = modo =>
        {
            var q = new RomFile((byte[])dados.Clone()); var fs = q.Read(0x105); fs.Objects.RemoveAll(o => !o.Exit); fs.Sprites.Clear(); q.SetBackground(fs, Level.ObjectBackground); Ok(fs.Mode == 1, "camada 2 nova começa sem colisão");
            for (int x = 0; x < 2; x++) fs.Objects2.Add(new LevelObject { Screen = x, X = 0, Y = 20, Num = 0x0D, Size = 0x5F }); q.SetMode(fs, modo); q.MoveMain(fs, new System.Drawing.Point(128, 200)); q.Write(fs);
            var g = Abrir(q, 0x105, "colisão " + modo); int y0 = g.R16(0x03003FD4); g.RunFrames(45); return g.R16(0x03003FD4) - y0;
        };
        int livre = cai(1), preso = cai(2); Console.WriteLine("queda: sem colisão " + livre + ", com colisão " + preso); Ok(livre > preso + 32, "colisão da camada 2");
        r.SetBackground(a, 3); r.Write(a); Ok(r.Read(0x105).Objects2 == null && r.Read(0x105).Background == 3, "volta para imagem"); Abrir(r, 0x105, "imagem de fundo");
        foreach (int n in new[] { 0x013, 0x1CB, 0x02A }) Abrir(new RomFile((byte[])dados.Clone()), n, "fase " + n.ToString("X3"));
    }
    static int Fim(byte[] d) { int i = d.Length - 1; while (i > 0 && (d[i] == 0 || d[i] == 0xFF)) i--; return i; }
}
