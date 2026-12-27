# SMA2 Editor

A level editor for **Super Mario Advance 2** (GBA, USA version), inspired by Lunar Magic.
It comes in two versions: a Windows program and a web page for PC and phone.

**The game ROM is not included.** You need your own copy of the USA version (game code AA2E). Nothing else has to be installed.

## Download

- **Windows:** get `Sma2Editor.exe` from the [latest release](https://github.com/Hiago248c5/sma2-editor/releases/latest) and run it. It is a single 64-bit file.
- **Web:** download [`web/index.html`](web/index.html) and open it in your browser. The ROM stays on your device.

The interface is in English, Portuguese and Spanish. It follows the system or browser language, and you can change it in the menu.

## What you can edit

- Blocks on layers 1 and 2, sprites, music, time, colors, backgrounds and level type
- Entrances, exits, midway point, game messages and the level name on the map
- Export and import levels, save a level as an image, create and apply IPS patches
- Test the level: in the GBA emulator you choose (Windows), or in the page itself with EmulatorJS (web, needs internet)

## Transplant a SNES hack (experimental)

> **Alpha.** The transplant is still experimental. Expect missing pieces, wrong graphics and levels that misbehave or cannot be finished. Keep a backup of your ROM and test the result.

Brings a Super Mario World (SNES, USA) hack made with Lunar Magic into the open SMA2 ROM. Both versions have it: **File** menu on Windows, **☰** on the web. The hack file is only read, and the ROM changes only when you save.

- **Comes over:** levels (layers 1, 2 and 3), sprites, entrances and exits, custom blocks and backgrounds, graphics, Mario, colors, level names and messages
- **Custom ASM runs too:** the output ROM carries the hack and a small 65816 interpreter that runs its code as is, with SMW's memory addresses swapped for the SMA2 ones. It covers GPS blocks, Pixi sprites, UberASM level code, Lunar Magic conditional blocks (layer 1), and changes to the original sprites and to how Mario is hurt or killed
- **Does not:** patches in parts of SMW that have no counterpart in SMA2 (the report counts them), HDMA and Mode 7 effects, SNES sound code and custom music, graphics that sprites load while playing, text drawn by ASM, custom shooters and generators; the overworld map; Luigi's graphics
- **Heavy level code** is spread over several frames: the game keeps its speed, but that code updates less often
- **Limits:** horizontal levels have 27 rows on the GBA, exits only reach the same half of the levels (000-0FF or 100-1FF), and a level has a limited number of free blocks and tiles; a layer 3 image has up to 256 different tiles, stays entirely in front of or behind the blocks, and does not combine with the rising tide; it hides while a message or the end-of-level score is on screen

When it finishes, a report lists what was left out or changed.

## Build

Run `compilar.cmd`. It uses the C# compiler that ships with Windows and creates `Sma2Editor.exe`.

| Folder | Contents |
|---|---|
| `src/` | Windows program (C#, WinForms). `Gba.cs` is a small GBA emulator that draws the levels by running the ROM's own code |
| `asm/` | 65816 interpreter and its hooks, in C and ARM assembly. The result is already in `src/SnesCode.cs`; after a change, run `sh montar.sh` there (needs devkitARM) |
| `web/` | `nucleo.js` (core), `transplante.js` (SNES transplant) and `modelo.html` (interface). After a change, run `python web/montar.py` to rebuild `index.html` |
| `idiomas/` | `textos.tsv` holds every text, one column per language. `python idiomas/conferir.py` finds missing translations |
| `testes/` | `testar.cmd "path\to\rom.gba"` tests all 512 levels. Add `jogo` at the end to play edited levels in the internal emulator, or `transplante "path\to\hack.smc"` to check a transplant. `rotinas.txt` is the source of the code the transplant adds to the ROM |

Code comments are in Portuguese.

## Credits

- Format reference: [sma2-disasm](https://github.com/KarisaAdvynia/sma2-disasm) by KarisaAdvynia
- Inspiration and icon (with brightened colors): Lunar Magic by FuSoYa
- Idea of the transplant: [Transplant](https://www.romhacking.net/utilities/1764/) by Smallhacker and [Transplant 2](https://www.romhacking.net/utilities/1918/) by Oquendo. No code from them is used

## License

The code is under the [MIT License](LICENSE). The icon comes from Lunar Magic and is not covered by it.

This is a fan project, not affiliated with or endorsed by Nintendo.
