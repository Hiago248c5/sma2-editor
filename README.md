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

## Build

Run `compilar.cmd`. It uses the C# compiler that ships with Windows and creates `Sma2Editor.exe`.

| Folder | Contents |
|---|---|
| `src/` | Windows program (C#, WinForms). `Gba.cs` is a small GBA emulator that draws the levels by running the ROM's own code |
| `web/` | `nucleo.js` (core) and `modelo.html` (interface). After a change, run `python web/montar.py` to rebuild `index.html` |
| `idiomas/` | `textos.tsv` holds every text, one column per language. `python idiomas/conferir.py` finds missing translations |
| `testes/` | `testar.cmd "path\to\rom.gba"` tests all 512 levels. Add `jogo` at the end to play edited levels in the internal emulator |

Code comments are in Portuguese.

## Credits

- Format reference: [sma2-disasm](https://github.com/KarisaAdvynia/sma2-disasm) by KarisaAdvynia
- Inspiration and icon (with brightened colors): Lunar Magic by FuSoYa

## License

The code is under the [MIT License](LICENSE). The icon comes from Lunar Magic and is not covered by it.

This is a fan project, not affiliated with or endorsed by Nintendo.
