# SMA2 Editor

Editor de fases para **Super Mario Advance 2** (GBA, versão USA), inspirado no Lunar Magic.
Há duas versões: um programa para Windows e uma página web para PC e celular.

*Level editor for Super Mario Advance 2 (GBA, USA version), inspired by Lunar Magic: a Windows program and a web page for PC and phone. Interface in English, Portuguese and Spanish.*

**A ROM do jogo não está incluída.** Você precisa da sua própria. / **The game ROM is not included.** You need your own.

## O que edita

- Blocos nas camadas 1 e 2, sprites, música, tempo, cores, fundos e tipo da fase
- Entradas, saídas, ponto médio, mensagens do jogo e nome da fase no mapa
- Exporta e importa fases, salva a fase como imagem, cria e aplica patches IPS
- Testa a fase: no emulador que você escolher (Windows) ou na própria página, com o EmulatorJS (web, precisa de internet)

## Usar

- **Windows:** rode `compilar.cmd`. Ele usa o compilador C# que já vem no Windows e cria `Sma2Editor.exe`.
- **Web:** abra `web/index.html` no navegador. A ROM fica só no seu aparelho.

## Desenvolver

| Pasta | Conteúdo |
|---|---|
| `src/` | Programa para Windows (C#, WinForms). `Gba.cs` é um pequeno emulador de GBA que desenha as fases com o código da própria ROM |
| `web/` | `nucleo.js` (núcleo) e `modelo.html` (tela). Depois de mudar algo, rode `python web/montar.py` para refazer `index.html` |
| `idiomas/` | `textos.tsv` tem todos os textos, uma coluna por idioma. `python idiomas/conferir.py` acha traduções que faltam |
| `testes/` | `testar.cmd "caminho\da\rom.gba"` testa as 512 fases; com `jogo` no fim, joga as fases editadas no emulador interno |

## Créditos

- Referência do formato: [sma2-disasm](https://github.com/KarisaAdvynia/sma2-disasm), de KarisaAdvynia
- Inspiração e ícone (com as cores clareadas): Lunar Magic, de FuSoYa
- Projeto de fã, sem ligação com a Nintendo
