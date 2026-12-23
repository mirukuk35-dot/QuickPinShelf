using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace QuickPinShelf
{
    /// <summary>翻訳キー（ここに足したら、すべての言語ブロックにも足す。SelfTest が抜けを検出する）。</summary>
    public static class K
    {
        // ヘッダー
        public const string CountNone = "CountNone", CountOne = "CountOne", CountMany = "CountMany";
        public const string Pin = "Pin", Clear = "Clear";
        public const string TipOpacity = "TipOpacity", TipClear = "TipClear", TipPin = "TipPin";
        public const string TipCollapse = "TipCollapse", TipExpand = "TipExpand";
        // トースト
        public const string PinnedOn = "PinnedOn", PinnedOff = "PinnedOff", Opacity = "Opacity";
        public const string SaveFailed = "SaveFailed", NothingToAdd = "NothingToAdd";
        public const string AddedOne = "AddedOne", AddedMany = "AddedMany";
        public const string AlreadyOne = "AlreadyOne", AlreadyMany = "AlreadyMany";
        public const string NotFoundOne = "NotFoundOne", NotFoundMany = "NotFoundMany";
        public const string SumAdded = "SumAdded", SumExisting = "SumExisting", SumMissing = "SumMissing";
        public const string ClipboardReadFailed = "ClipboardReadFailed", ClipboardEmpty = "ClipboardEmpty";
        public const string NotFoundItem = "NotFoundItem", OpenFailed = "OpenFailed";
        public const string ParentOpenedItemMissing = "ParentOpenedItemMissing", ParentMissing = "ParentMissing";
        public const string PathCopied = "PathCopied", CopyFailed = "CopyFailed";
        public const string Removed = "Removed", ClearedAll = "ClearedAll", Undone = "Undone", Undo = "Undo";
        public const string LanguageChanged = "LanguageChanged";
        // メニュー
        public const string MenuOpen = "MenuOpen", MenuOpenParent = "MenuOpenParent", MenuCopyPath = "MenuCopyPath";
        public const string MenuRename = "MenuRename", MenuRemove = "MenuRemove";
        public const string MenuShowList = "MenuShowList", MenuCollapse = "MenuCollapse", DoubleClick = "DoubleClick";
        public const string MenuLanguage = "MenuLanguage", LangAuto = "LangAuto";
        // 表示名の編集
        public const string EditHint = "EditHint", NameReset = "NameReset", NameChanged = "NameChanged";
        // リスト
        public const string MissingSub = "MissingSub", MissingTip = "MissingTip";
        public const string DropHere = "DropHere", ReleaseToAdd = "ReleaseToAdd", EmptySub = "EmptySub";
        // フッターのヒント
        public const string HintReordering = "HintReordering", HintGrip = "HintGrip", HintItem = "HintItem", HintIdle = "HintIdle";
        // ドラッグ
        public const string CantDragMissing = "CantDragMissing", DragFailed = "DragFailed", DropReadFailed = "DropReadFailed";
        // Store / Config / Program
        public const string Drive = "Drive", Network = "Network";
        public const string CfgBrokenBackedUp = "CfgBrokenBackedUp", CfgBrokenReset = "CfgBrokenReset";
        public const string Fatal = "Fatal";
    }

    /// <summary>対応言語の定義。言語を足すときはここに 1 行＋下の Tables に 1 ブロック。</summary>
    public sealed class LangInfo
    {
        public readonly string Code;          // "ja" / "en" / "zh-CN"
        public readonly string NativeName;    // メニューに出す自言語での名前
        /// <summary>漢字だけの文字列を描くときに優先するフォント（その言語の字形）。収録が無い字は自動で別フォントへ。</summary>
        public readonly string HanFont;
        public LangInfo(string code, string nativeName, string hanFont)
        {
            Code = code; NativeName = nativeName; HanFont = hanFont;
        }
    }

    /// <summary>UI 文字列の管理（単体 exe に収めるため C# 内の辞書で持つ。サテライトアセンブリは使わない）。</summary>
    public static class L
    {
        public const string Auto = "auto";
        public const string Fallback = "en";

        // メニューの表示順。言語を足すときは: ここに 1 行 / Tables に 1 ブロック / 必要なら FromCulture に判定を追加
        public static readonly LangInfo[] Supported =
        {
            new LangInfo("en", "English", "Yu Gothic UI"),
            new LangInfo("ja", "日本語", "Yu Gothic UI"),
            new LangInfo("zh-CN", "简体中文", "Microsoft YaHei UI"),
            new LangInfo("zh-TW", "繁體中文", "Microsoft JhengHei UI"),
            new LangInfo("ko", "한국어", "Microsoft YaHei UI"),
        };

        static string current = Fallback;
        public static string Current { get { return current; } }

        public static LangInfo Info(string code)
        {
            foreach (var l in Supported) if (string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase)) return l;
            return null;
        }

        public static LangInfo CurrentInfo { get { return Info(current) ?? Supported[0]; } }

        /// <summary>設定値（"auto" / 言語コード）を正規化する。未知の値は "auto"。</summary>
        public static string NormalizeSetting(string setting)
        {
            if (string.IsNullOrEmpty(setting)) return Auto;
            var info = Info(setting.Trim());
            return info != null ? info.Code : Auto;
        }

        /// <summary>設定値から実際に使う言語コードを決める（"auto" は OS の表示言語から）。</summary>
        public static string Resolve(string setting, string uiCultureName)
        {
            var info = Info(NormalizeSetting(setting));
            return info != null ? info.Code : FromCulture(uiCultureName);
        }

        /// <summary>
        /// カルチャ名 → 対応言語。ja* → ja / ko* → ko / 繁体字圏の zh（TW・HK・MO・Hant）→ zh-TW /
        /// その他の zh* → zh-CN / それ以外 → en。繁体字の判定は簡体字より先に行う。
        /// </summary>
        public static string FromCulture(string cultureName)
        {
            if (string.IsNullOrEmpty(cultureName)) return Fallback;
            string c = cultureName.Trim().Replace('_', '-');
            var parts = c.Split('-');
            string lang = parts[0].ToLowerInvariant();
            if (lang == "zh")
            {
                // 文字体系の明示（Hans / Hant）を地域より優先する（例: zh-Hans-HK は簡体字）
                foreach (var part in parts)
                {
                    string q = part.ToUpperInvariant();
                    if (q == "HANS") return "zh-CN";
                    if (q == "HANT") return "zh-TW";
                }
                foreach (var part in parts)
                {
                    string q = part.ToUpperInvariant();
                    if (q == "HANT" || q == "TW" || q == "HK" || q == "MO") return "zh-TW";
                }
                return "zh-CN";
            }
            var exact = Info(c);
            if (exact != null) return exact.Code;
            foreach (var l in Supported)
                if (l.Code.Split('-')[0].Equals(lang, StringComparison.OrdinalIgnoreCase)) return l.Code;
            return Fallback;
        }

        public static void SetLanguage(string code)
        {
            var info = Info(code);
            current = info != null ? info.Code : Fallback;
        }

        public static void ApplySetting(string setting)
        {
            SetLanguage(Resolve(setting, CultureInfo.CurrentUICulture.Name));
        }

        /// <summary>現在の言語 → 英語 → キー名 の順で引く。</summary>
        public static string T(string key)
        {
            string s;
            Dictionary<string, string> t;
            if (Tables.TryGetValue(current, out t) && t.TryGetValue(key, out s)) return s;
            if (Tables.TryGetValue(Fallback, out t) && t.TryGetValue(key, out s)) return s;
            return key;
        }

        public static string F(string key, params object[] args)
        {
            try { return string.Format(CultureInfo.CurrentCulture, T(key), args); }
            catch (FormatException) { return T(key); }
        }

        public static string Count(int n)
        {
            return n <= 0 ? T(K.CountNone) : n == 1 ? T(K.CountOne) : F(K.CountMany, n);
        }

        /// <summary>{0} {1} … の番号集合（翻訳間で一致しているかのテスト用）。</summary>
        public static string Placeholders(string s)
        {
            var set = new SortedSet<int>();
            foreach (Match m in Regex.Matches(s ?? "", @"\{(\d+)[^}]*\}")) set.Add(int.Parse(m.Groups[1].Value));
            return string.Join(",", set);
        }

        // ============== 翻訳テーブル ==============

        public static readonly Dictionary<string, Dictionary<string, string>> Tables =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
        {
            { "en", new Dictionary<string, string>
            {
                { K.CountNone, "No items" }, { K.CountOne, "1 item" }, { K.CountMany, "{0} items" },
                { K.Pin, "On top" }, { K.Clear, "Clear" },
                { K.TipOpacity, "Opacity {0}% · click to change" }, { K.TipClear, "Remove all items" },
                { K.TipPin, "Keep the window on top" },
                { K.TipCollapse, "Collapse the list (or double-click the title bar)" }, { K.TipExpand, "Show the list" },
                { K.PinnedOn, "Pinned on top" }, { K.PinnedOff, "No longer on top" }, { K.Opacity, "Opacity {0}%" },
                { K.SaveFailed, "Can't save settings: {0}" }, { K.NothingToAdd, "No files or folders to add" },
                { K.AddedOne, "Added “{0}”" }, { K.AddedMany, "Added {0} items" },
                { K.AlreadyOne, "Already in the list" }, { K.AlreadyMany, "All {0} are already in the list" },
                { K.NotFoundOne, "Path not found" }, { K.NotFoundMany, "{0} paths not found" },
                { K.SumAdded, "Added {0}" }, { K.SumExisting, "Existing {0}" }, { K.SumMissing, "Not found {0}" },
                { K.ClipboardReadFailed, "Can't read the clipboard: {0}" }, { K.ClipboardEmpty, "No files or paths on the clipboard" },
                { K.NotFoundItem, "Not found: {0}" }, { K.OpenFailed, "Couldn't open: {0}" },
                { K.ParentOpenedItemMissing, "Item not found. Opened its folder instead" },
                { K.ParentMissing, "Its folder was not found either" },
                { K.PathCopied, "Path copied" }, { K.CopyFailed, "Can't copy: {0}" },
                { K.Removed, "Removed “{0}”" }, { K.ClearedAll, "Removed all {0} items" }, { K.Undone, "Restored" }, { K.Undo, "Undo" },
                { K.LanguageChanged, "Language: {0}" },
                { K.MenuOpen, "Open" }, { K.MenuOpenParent, "Open containing folder" }, { K.MenuCopyPath, "Copy path" },
                { K.MenuRename, "Rename" }, { K.MenuRemove, "Remove from list" },
                { K.MenuShowList, "Show list" }, { K.MenuCollapse, "Collapse list" }, { K.DoubleClick, "Double-click" },
                { K.MenuLanguage, "Language" }, { K.LangAuto, "Auto (system)" },
                { K.EditHint, "Enter to save · Esc to cancel · empty to reset" },
                { K.NameReset, "Original name restored" }, { K.NameChanged, "Display name changed" },
                { K.MissingSub, "Not found · {0}" }, { K.MissingTip, "Not found (it may have been moved or deleted)" },
                { K.DropHere, "Drop here / Ctrl+V" }, { K.ReleaseToAdd, "Release to add" }, { K.EmptySub, "Add files and folders" },
                { K.HintReordering, "Release to move · Esc to cancel" }, { K.HintGrip, "Drag to reorder" },
                { K.HintItem, "Click to open · drag to an app" }, { K.HintIdle, "Drop or Ctrl+V to add" },
                { K.CantDragMissing, "Not found, so it can't be dragged" }, { K.DragFailed, "Couldn't drag: {0}" },
                { K.DropReadFailed, "Can't read the dropped items: {0}" },
                { K.Drive, "Drive" }, { K.Network, "Network" },
                { K.CfgBrokenBackedUp, "Settings were damaged; backed up and reset" },
                { K.CfgBrokenReset, "Couldn't read settings; reset to defaults" },
                { K.Fatal, "An unexpected error occurred.\n\n{0}" },
            } },
            { "ja", new Dictionary<string, string>
            {
                { K.CountNone, "未登録" }, { K.CountOne, "1 件" }, { K.CountMany, "{0} 件" },
                { K.Pin, "最前面" }, { K.Clear, "クリア" },
                { K.TipOpacity, "不透明度 {0}% · クリックで切替" }, { K.TipClear, "すべて削除" },
                { K.TipPin, "常に最前面に表示" },
                { K.TipCollapse, "リストを折りたたむ（タイトルバーのダブルクリックでも可）" }, { K.TipExpand, "リストを表示" },
                { K.PinnedOn, "最前面に固定しました" }, { K.PinnedOff, "最前面の固定を解除しました" }, { K.Opacity, "不透明度 {0}%" },
                { K.SaveFailed, "設定を保存できません: {0}" }, { K.NothingToAdd, "登録できるファイルやフォルダがありません" },
                { K.AddedOne, "「{0}」を追加しました" }, { K.AddedMany, "{0} 件を追加しました" },
                { K.AlreadyOne, "すでに登録済みです" }, { K.AlreadyMany, "{0} 件とも登録済みです" },
                { K.NotFoundOne, "パスが見つかりません" }, { K.NotFoundMany, "{0} 件のパスが見つかりません" },
                { K.SumAdded, "追加 {0}" }, { K.SumExisting, "登録済み {0}" }, { K.SumMissing, "見つからない {0}" },
                { K.ClipboardReadFailed, "クリップボードを読み取れません: {0}" }, { K.ClipboardEmpty, "クリップボードにファイルやパスがありません" },
                { K.NotFoundItem, "見つかりません: {0}" }, { K.OpenFailed, "開けませんでした: {0}" },
                { K.ParentOpenedItemMissing, "項目は見つかりません。親フォルダを開きました" },
                { K.ParentMissing, "親フォルダも見つかりません" },
                { K.PathCopied, "パスをコピーしました" }, { K.CopyFailed, "コピーできません: {0}" },
                { K.Removed, "「{0}」を削除しました" }, { K.ClearedAll, "{0} 件をすべて削除しました" }, { K.Undone, "元に戻しました" }, { K.Undo, "元に戻す" },
                { K.LanguageChanged, "言語: {0}" },
                { K.MenuOpen, "開く" }, { K.MenuOpenParent, "親フォルダを開く" }, { K.MenuCopyPath, "パスをコピー" },
                { K.MenuRename, "表示名を変更" }, { K.MenuRemove, "一覧から削除" },
                { K.MenuShowList, "リストを表示" }, { K.MenuCollapse, "リストを折りたたむ" }, { K.DoubleClick, "ダブルクリック" },
                { K.MenuLanguage, "言語 (Language)" }, { K.LangAuto, "自動（システム）" },
                { K.EditHint, "Enter で確定 · Esc で取消 · 空欄で元の名前" },
                { K.NameReset, "元の名前に戻しました" }, { K.NameChanged, "表示名を変更しました" },
                { K.MissingSub, "見つかりません · {0}" }, { K.MissingTip, "見つかりません（移動または削除された可能性があります）" },
                { K.DropHere, "ここにドロップ / Ctrl+V" }, { K.ReleaseToAdd, "離すと登録します" }, { K.EmptySub, "ファイルやフォルダを登録できます" },
                { K.HintReordering, "離すとこの位置に移動 · Esc で取消" }, { K.HintGrip, "ドラッグで並べ替え" },
                { K.HintItem, "クリックで開く · ドラッグで他のアプリへ" }, { K.HintIdle, "ドロップ / Ctrl+V で追加" },
                { K.CantDragMissing, "見つからないためドラッグできません" }, { K.DragFailed, "ドラッグできませんでした: {0}" },
                { K.DropReadFailed, "ドロップされた項目を読み取れません: {0}" },
                { K.Drive, "ドライブ" }, { K.Network, "ネットワーク" },
                { K.CfgBrokenBackedUp, "壊れた設定を退避し、初期化しました" },
                { K.CfgBrokenReset, "設定を読み込めず、初期化しました" },
                { K.Fatal, "予期しないエラーが発生しました。\n\n{0}" },
            } },
            { "zh-CN", new Dictionary<string, string>
            {
                { K.CountNone, "未添加" }, { K.CountOne, "1 项" }, { K.CountMany, "{0} 项" },
                { K.Pin, "置顶" }, { K.Clear, "清空" },
                { K.TipOpacity, "不透明度 {0}% · 单击切换" }, { K.TipClear, "移除全部项目" },
                { K.TipPin, "窗口始终置顶" },
                { K.TipCollapse, "折叠列表（也可双击标题栏）" }, { K.TipExpand, "展开列表" },
                { K.PinnedOn, "已置顶" }, { K.PinnedOff, "已取消置顶" }, { K.Opacity, "不透明度 {0}%" },
                { K.SaveFailed, "无法保存设置：{0}" }, { K.NothingToAdd, "没有可添加的文件或文件夹" },
                { K.AddedOne, "已添加“{0}”" }, { K.AddedMany, "已添加 {0} 项" },
                { K.AlreadyOne, "已在列表中" }, { K.AlreadyMany, "{0} 项均已在列表中" },
                { K.NotFoundOne, "找不到路径" }, { K.NotFoundMany, "{0} 个路径不存在" },
                { K.SumAdded, "添加 {0}" }, { K.SumExisting, "已存在 {0}" }, { K.SumMissing, "不存在 {0}" },
                { K.ClipboardReadFailed, "无法读取剪贴板：{0}" }, { K.ClipboardEmpty, "剪贴板中没有文件或路径" },
                { K.NotFoundItem, "找不到：{0}" }, { K.OpenFailed, "无法打开：{0}" },
                { K.ParentOpenedItemMissing, "找不到该项目，已打开其所在文件夹" },
                { K.ParentMissing, "所在文件夹也不存在" },
                { K.PathCopied, "已复制路径" }, { K.CopyFailed, "无法复制：{0}" },
                { K.Removed, "已移除“{0}”" }, { K.ClearedAll, "已移除全部 {0} 项" }, { K.Undone, "已撤销" }, { K.Undo, "撤销" },
                { K.LanguageChanged, "语言：{0}" },
                { K.MenuOpen, "打开" }, { K.MenuOpenParent, "打开所在文件夹" }, { K.MenuCopyPath, "复制路径" },
                { K.MenuRename, "修改显示名称" }, { K.MenuRemove, "从列表中移除" },
                { K.MenuShowList, "展开列表" }, { K.MenuCollapse, "折叠列表" }, { K.DoubleClick, "双击" },
                { K.MenuLanguage, "语言 (Language)" }, { K.LangAuto, "自动（跟随系统）" },
                { K.EditHint, "Enter 确认 · Esc 取消 · 留空恢复原名" },
                { K.NameReset, "已恢复原名" }, { K.NameChanged, "已修改显示名称" },
                { K.MissingSub, "找不到 · {0}" }, { K.MissingTip, "找不到（可能已被移动或删除）" },
                { K.DropHere, "拖放到此处 / Ctrl+V" }, { K.ReleaseToAdd, "松开即可添加" }, { K.EmptySub, "可添加文件和文件夹" },
                { K.HintReordering, "松开以移动 · Esc 取消" }, { K.HintGrip, "拖动以排序" },
                { K.HintItem, "单击打开 · 拖到其他应用" }, { K.HintIdle, "拖放或 Ctrl+V 添加" },
                { K.CantDragMissing, "找不到该项目，无法拖动" }, { K.DragFailed, "无法拖动：{0}" },
                { K.DropReadFailed, "无法读取拖放的项目：{0}" },
                { K.Drive, "驱动器" }, { K.Network, "网络" },
                { K.CfgBrokenBackedUp, "设置已损坏，已备份并重置" },
                { K.CfgBrokenReset, "无法读取设置，已恢复默认" },
                { K.Fatal, "发生意外错误。\n\n{0}" },
            } },
            { "zh-TW", new Dictionary<string, string>
            {
                { K.CountNone, "未加入" }, { K.CountOne, "1 項" }, { K.CountMany, "{0} 項" },
                { K.Pin, "置頂" }, { K.Clear, "清除" },
                { K.TipOpacity, "不透明度 {0}% · 按一下切換" }, { K.TipClear, "移除所有項目" },
                { K.TipPin, "視窗保持在最上層" },
                { K.TipCollapse, "摺疊清單（也可按兩下標題列）" }, { K.TipExpand, "展開清單" },
                { K.PinnedOn, "已置頂" }, { K.PinnedOff, "已取消置頂" }, { K.Opacity, "不透明度 {0}%" },
                { K.SaveFailed, "無法儲存設定：{0}" }, { K.NothingToAdd, "沒有可加入的檔案或資料夾" },
                { K.AddedOne, "已加入「{0}」" }, { K.AddedMany, "已加入 {0} 個項目" },
                { K.AlreadyOne, "已在清單中" }, { K.AlreadyMany, "{0} 個項目都已在清單中" },
                { K.NotFoundOne, "找不到路徑" }, { K.NotFoundMany, "找不到 {0} 個路徑" },
                { K.SumAdded, "加入 {0}" }, { K.SumExisting, "已存在 {0}" }, { K.SumMissing, "找不到 {0}" },
                { K.ClipboardReadFailed, "無法讀取剪貼簿：{0}" }, { K.ClipboardEmpty, "剪貼簿中沒有檔案或路徑" },
                { K.NotFoundItem, "找不到：{0}" }, { K.OpenFailed, "無法開啟：{0}" },
                { K.ParentOpenedItemMissing, "找不到該項目，已開啟其所在資料夾" },
                { K.ParentMissing, "所在資料夾也不存在" },
                { K.PathCopied, "已複製路徑" }, { K.CopyFailed, "無法複製：{0}" },
                { K.Removed, "已移除「{0}」" }, { K.ClearedAll, "已移除全部 {0} 個項目" }, { K.Undone, "已復原" }, { K.Undo, "復原" },
                { K.LanguageChanged, "語言：{0}" },
                { K.MenuOpen, "開啟" }, { K.MenuOpenParent, "開啟所在資料夾" }, { K.MenuCopyPath, "複製路徑" },
                { K.MenuRename, "變更顯示名稱" }, { K.MenuRemove, "從清單中移除" },
                { K.MenuShowList, "展開清單" }, { K.MenuCollapse, "摺疊清單" }, { K.DoubleClick, "按兩下" },
                { K.MenuLanguage, "語言 (Language)" }, { K.LangAuto, "自動（依系統）" },
                { K.EditHint, "Enter 確認 · Esc 取消 · 留空還原名稱" },
                { K.NameReset, "已還原原始名稱" }, { K.NameChanged, "已變更顯示名稱" },
                { K.MissingSub, "找不到 · {0}" }, { K.MissingTip, "找不到（可能已被移動或刪除）" },
                { K.DropHere, "拖放至此 / Ctrl+V" }, { K.ReleaseToAdd, "放開即可加入" }, { K.EmptySub, "可加入檔案和資料夾" },
                { K.HintReordering, "放開以移動 · Esc 取消" }, { K.HintGrip, "拖曳以排序" },
                { K.HintItem, "按一下開啟 · 拖曳到其他應用程式" }, { K.HintIdle, "拖放或 Ctrl+V 加入" },
                { K.CantDragMissing, "找不到該項目，無法拖曳" }, { K.DragFailed, "無法拖曳：{0}" },
                { K.DropReadFailed, "無法讀取拖放的項目：{0}" },
                { K.Drive, "磁碟機" }, { K.Network, "網路" },
                { K.CfgBrokenBackedUp, "設定已損毀，已備份並重設" },
                { K.CfgBrokenReset, "無法讀取設定，已還原預設值" },
                { K.Fatal, "發生未預期的錯誤。\n\n{0}" },
            } },
            { "ko", new Dictionary<string, string>
            {
                { K.CountNone, "항목 없음" }, { K.CountOne, "1개" }, { K.CountMany, "{0}개" },
                { K.Pin, "맨 위" }, { K.Clear, "지우기" },
                { K.TipOpacity, "불투명도 {0}% · 클릭하여 변경" }, { K.TipClear, "모든 항목 제거" },
                { K.TipPin, "창을 항상 맨 위에 표시" },
                { K.TipCollapse, "목록 접기(제목 표시줄을 두 번 클릭해도 됨)" }, { K.TipExpand, "목록 표시" },
                { K.PinnedOn, "맨 위에 고정했습니다" }, { K.PinnedOff, "맨 위 고정을 해제했습니다" }, { K.Opacity, "불투명도 {0}%" },
                { K.SaveFailed, "설정을 저장할 수 없습니다: {0}" }, { K.NothingToAdd, "추가할 파일이나 폴더가 없습니다" },
                { K.AddedOne, "“{0}” 추가됨" }, { K.AddedMany, "{0}개 항목을 추가했습니다" },
                { K.AlreadyOne, "이미 목록에 있습니다" }, { K.AlreadyMany, "{0}개 모두 이미 목록에 있습니다" },
                { K.NotFoundOne, "경로를 찾을 수 없습니다" }, { K.NotFoundMany, "경로 {0}개를 찾을 수 없습니다" },
                { K.SumAdded, "추가 {0}" }, { K.SumExisting, "기존 {0}" }, { K.SumMissing, "없음 {0}" },
                { K.ClipboardReadFailed, "클립보드를 읽을 수 없습니다: {0}" }, { K.ClipboardEmpty, "클립보드에 파일이나 경로가 없습니다" },
                { K.NotFoundItem, "찾을 수 없음: {0}" }, { K.OpenFailed, "열 수 없습니다: {0}" },
                { K.ParentOpenedItemMissing, "항목을 찾을 수 없어 상위 폴더를 열었습니다" },
                { K.ParentMissing, "상위 폴더도 찾을 수 없습니다" },
                { K.PathCopied, "경로를 복사했습니다" }, { K.CopyFailed, "복사할 수 없습니다: {0}" },
                { K.Removed, "“{0}” 제거됨" }, { K.ClearedAll, "항목 {0}개를 모두 제거했습니다" }, { K.Undone, "되돌렸습니다" }, { K.Undo, "실행 취소" },
                { K.LanguageChanged, "언어: {0}" },
                { K.MenuOpen, "열기" }, { K.MenuOpenParent, "상위 폴더 열기" }, { K.MenuCopyPath, "경로 복사" },
                { K.MenuRename, "표시 이름 변경" }, { K.MenuRemove, "목록에서 제거" },
                { K.MenuShowList, "목록 표시" }, { K.MenuCollapse, "목록 접기" }, { K.DoubleClick, "두 번 클릭" },
                { K.MenuLanguage, "언어 (Language)" }, { K.LangAuto, "자동(시스템)" },
                { K.EditHint, "Enter 확인 · Esc 취소 · 비우면 원래 이름" },
                { K.NameReset, "원래 이름으로 되돌렸습니다" }, { K.NameChanged, "표시 이름을 변경했습니다" },
                { K.MissingSub, "찾을 수 없음 · {0}" }, { K.MissingTip, "찾을 수 없습니다(이동되었거나 삭제되었을 수 있음)" },
                { K.DropHere, "여기에 놓기 / Ctrl+V" }, { K.ReleaseToAdd, "놓으면 추가됩니다" }, { K.EmptySub, "파일과 폴더를 추가할 수 있습니다" },
                { K.HintReordering, "놓으면 이동 · Esc 취소" }, { K.HintGrip, "끌어서 순서 변경" },
                { K.HintItem, "클릭하여 열기 · 다른 앱으로 끌기" }, { K.HintIdle, "놓기 또는 Ctrl+V로 추가" },
                { K.CantDragMissing, "찾을 수 없어 끌 수 없습니다" }, { K.DragFailed, "끌 수 없습니다: {0}" },
                { K.DropReadFailed, "놓은 항목을 읽을 수 없습니다: {0}" },
                { K.Drive, "드라이브" }, { K.Network, "네트워크" },
                { K.CfgBrokenBackedUp, "설정이 손상되어 백업 후 초기화했습니다" },
                { K.CfgBrokenReset, "설정을 읽을 수 없어 초기화했습니다" },
                { K.Fatal, "예기치 않은 오류가 발생했습니다.\n\n{0}" },
            } },
        };

        /// <summary>K に定義された全キー（テスト用）。</summary>
        public static List<string> AllKeys()
        {
            var l = new List<string>();
            foreach (var f in typeof(K).GetFields())
                if (f.IsLiteral && f.FieldType == typeof(string)) l.Add((string)f.GetRawConstantValue());
            return l;
        }
    }
}
