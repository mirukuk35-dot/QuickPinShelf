**English** | [日本語](README.ja.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [한국어](README.ko.md)

# QuickPinShelf

A tiny file and folder launcher for Windows that you keep at the edge of the screen while you work.
Drop in the folders and files you use often, click to open them, or drag them straight into another app.

- Single exe with no external dependencies (only the .NET Framework 4.x class library)
- Nothing stays resident: closing the window exits completely. Settings are saved to `config.json` next to the exe
- Minimal dark UI in the style of shadcn/ui (Zinc Dark), high-DPI aware
- UI in English, Japanese, Simplified Chinese, Traditional Chinese and Korean

## Features

- **Add**: drag and drop from File Explorer, or press Ctrl+V (files, or paths separated by line breaks). Duplicates and paths that don't exist are skipped
- **Open**: click to open folders in File Explorer and files in their default app. If the folder is already open, the existing window or tab (including Windows 11 tabs) is brought to the front instead of opening a new tab
- **Drag out**: drag a card into another app (File Explorer, a browser upload field, a chat app, …) to hand over the file (copy or link only — the original is never moved)
- **Reorder**: drag the grip (⋮⋮) on the left edge of a card, or press Alt+↑/↓
- **Remove one item**: click the × that appears on hover (restore with Undo or Ctrl+Z)
- **Display name**: give an item a custom name to tell same-named folders apart. Right-click → Rename, or F2 (leave it empty to go back to the original name)
- **Stay out of the way**: double-click the title bar or header to collapse the list; use the ◐ button to switch opacity between 100% / 85% / 70%
- **Always on top**, dimmed display for items that no longer exist, and automatic recovery of windows saved off-screen
- **Language**: follows the Windows display language by default; change it from the right-click menu → Language

## Requirements

- Windows 10 / 11
- .NET Framework 4.x (included with Windows)

## Build

Visual Studio is not required. The build uses the C# compiler that ships with Windows (`csc.exe`).

```powershell
.\build\build.ps1                    # builds dist\QuickPinShelf.exe
.\build\build.ps1 -Test              # also runs the self test (tests\SelfTest.cs)
.\build\build.ps1 -OutDir D:\Tools   # also copies the exe to the given folder
```

To always copy to the same folder, put this line in `build\build.local.ps1` (ignored by Git) and omit `-OutDir`:

```powershell
$OutDir = "D:\Tools\QuickPinShelf"
```

## Usage

| Action | What it does |
|---|---|
| Drag and drop / Ctrl+V | Add files and folders |
| Click / Enter | Open |
| Drag the card body | Hand the file to another app |
| Drag the ⋮⋮ grip / Alt+↑↓ | Reorder (Esc cancels while dragging) |
| × / Del | Remove from the list (Ctrl+Z to undo) |
| Right-click / Shift+F10 | Open, open containing folder, copy path, rename, language, remove |
| F2 | Rename (display name) |
| ↑↓ Home End | Move the selection; Ctrl+C copies the path |
| "⌄ N items" / double-click the header | Collapse or expand the list |
| ◐ / right-click the header | Change opacity, language |
| On top / Clear | Toggle always-on-top, remove all items |

## Languages

| Setting | Language |
|---|---|
| Auto (default) | Chosen from the Windows display language: Japanese → 日本語, Korean → 한국어, Chinese (Taiwan / Hong Kong / Macao / Traditional) → 繁體中文, other Chinese → 简体中文, anything else → English |
| English / 日本語 / 简体中文 / 繁體中文 / 한국어 | Fixed to that language |

All strings live in `src/I18n.cs`, so they stay inside the single exe (no satellite assemblies).
To add a language, add one line to `L.Supported`, one dictionary block to `L.Tables`, and a rule to `L.FromCulture` if needed.
The self test fails if any language is missing a key or uses different `{0}` placeholders from English.

## Settings file

`config.json` (next to the exe) stores the list (order and display names), window position and size, always-on-top, opacity, collapsed state and language.
If the file is damaged, it is backed up as `config.json.broken-<date>` and the app starts with defaults.

## Project layout

| Path | Contents |
|---|---|
| `src/MainForm.cs` | Custom-drawn UI and input handling (drag out, reorder, collapse, …) |
| `src/I18n.cs` | UI strings for every language, language detection |
| `src/Theme.cs` | Design tokens, fonts, mixed-script text rendering |
| `src/DarkMenu.cs` / `src/TipWindow.cs` | Dark context menu / tooltip |
| `src/Store.cs` / `src/Config.cs` | List model (normalization, duplicates, order, display names) / reading and writing `config.json` |
| `src/ExplorerActivator.cs` | Finds, activates and switches to open File Explorer tabs (Shell.Application / UI Automation) |
| `src/Native.cs` | DWM (dark title bar, rounded corners), shell icons, DPI |
| `build/` | Build script, icon generator |
| `tests/SelfTest.cs` | Self test for the list, settings and translations |

## License

[MIT](LICENSE)
