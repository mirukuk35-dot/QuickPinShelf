[English](README.md) | [日本語](README.ja.md) | **简体中文** | [繁體中文](README.zh-TW.md) | [한국어](README.ko.md)

# QuickPinShelf

一个在工作时放在屏幕边缘的小巧文件/文件夹启动器（Windows）。
把常用的文件夹和文件拖进来，单击即可打开，也可以直接拖到其他应用中。

- 单个 exe，无外部依赖（仅使用 .NET Framework 4.x 标准库）
- 不常驻后台：关闭窗口即完全退出。设置保存在 exe 同目录的 `config.json` 中
- shadcn/ui（Zinc Dark）风格的简洁深色界面，支持高 DPI
- 界面支持英语、日语、简体中文、繁体中文、韩语

## 主要功能

- **添加**：从文件资源管理器拖放，或按 Ctrl+V（文件，或按行分隔的路径文本）。自动跳过重复项和不存在的路径
- **打开**：单击后，文件夹在文件资源管理器中打开，文件用默认应用打开。如果该文件夹已经打开，会切换到已有的窗口或标签页（包括 Windows 11 的标签页），不会新增标签页
- **拖出**：把卡片拖到其他应用（文件资源管理器、浏览器上传框、聊天应用等）即可传递文件（仅复制或链接，绝不移动原文件）
- **排序**：拖动卡片左侧的手柄（⋮⋮），或按 Alt+↑↓
- **单独移除**：单击悬停时出现的 ×（可用“撤销”或 Ctrl+Z 恢复）
- **显示名称**：用于区分同名文件夹。右键 →“修改显示名称”或 F2（留空则恢复原名）
- **不碍事的显示方式**：双击标题栏或标题区可折叠列表；◐ 按钮可在 100% / 85% / 70% 之间切换不透明度
- **置顶**、已不存在项目的灰显、保存在屏幕外的窗口位置自动修正
- **界面语言**：默认跟随 Windows 显示语言；可在右键菜单 →“语言 (Language)”中切换

## 运行环境

- Windows 10 / 11
- .NET Framework 4.x（Windows 自带）

## 构建

无需 Visual Studio，使用 Windows 自带的 C# 编译器（`csc.exe`）构建。

```powershell
.\build\build.ps1                    # 生成 dist\QuickPinShelf.exe
.\build\build.ps1 -Test              # 同时运行自测（tests\SelfTest.cs）
.\build\build.ps1 -OutDir D:\Tools   # 构建后把 exe 复制到指定文件夹
```

如果每次都要复制到同一个文件夹，可在 `build\build.local.ps1`（不受 Git 管理）中写入下面一行，之后可省略 `-OutDir`：

```powershell
$OutDir = "D:\Tools\QuickPinShelf"
```

## 使用方法

| 操作 | 说明 |
|---|---|
| 拖放 / Ctrl+V | 添加文件和文件夹 |
| 单击 / Enter | 打开 |
| 拖动卡片主体 | 作为文件传给其他应用 |
| 拖动左侧 ⋮⋮ / Alt+↑↓ | 排序（拖动中按 Esc 取消） |
| × / Del | 从列表中移除（Ctrl+Z 撤销） |
| 右键 / Shift+F10 | 打开、打开所在文件夹、复制路径、修改显示名称、语言、移除 |
| F2 | 修改显示名称 |
| ↑↓ Home End | 移动选择，Ctrl+C 复制路径 |
| “⌄ N 项” / 双击标题区 | 折叠或展开列表 |
| ◐ / 右键标题区 | 切换不透明度、语言 |
| 置顶 / 清空 | 开关窗口置顶、移除全部项目 |

## 界面语言

| 设置 | 显示语言 |
|---|---|
| 自动（默认） | 根据 Windows 显示语言判断：日语 → 日本語，韩语 → 한국어，中文（台湾、香港、澳门、繁体）→ 繁體中文，其他中文 → 简体中文，其余 → English |
| English / 日本語 / 简体中文 / 繁體中文 / 한국어 | 固定为该语言 |

所有字符串都在 `src/I18n.cs` 中，全部包含在单个 exe 里（不使用附属程序集）。
添加语言时，在 `L.Supported` 中加一行、在 `L.Tables` 中加一个字典块，必要时在 `L.FromCulture` 中加判断规则。
如果某种语言缺少键，或 `{0}` 等占位符与英语不一致，自测会失败。

## 设置文件

`config.json`（与 exe 同目录）自动保存列表（顺序和显示名称）、窗口位置和大小、置顶、不透明度、折叠状态和界面语言。
如果文件损坏，会备份为 `config.json.broken-日期时间` 并以默认设置启动。

## 项目结构

| 路径 | 内容 |
|---|---|
| `src/MainForm.cs` | 整个界面的自绘与输入处理（拖出、排序、折叠等） |
| `src/I18n.cs` | 各语言的界面字符串、语言判断 |
| `src/Theme.cs` | 设计令牌、字体、多语言混排绘制 |
| `src/DarkMenu.cs` / `src/TipWindow.cs` | 深色右键菜单 / 工具提示 |
| `src/Store.cs` / `src/Config.cs` | 列表模型（规范化、去重、排序、显示名称）/ `config.json` 读写 |
| `src/ExplorerActivator.cs` | 查找、激活并切换到已打开的文件资源管理器标签页（Shell.Application / UI Automation） |
| `src/Native.cs` | DWM（深色标题栏、圆角）、Shell 图标、DPI |
| `build/` | 构建脚本、图标生成工具 |
| `tests/SelfTest.cs` | 列表、设置和翻译的自测 |

## 许可证

[MIT](LICENSE)
