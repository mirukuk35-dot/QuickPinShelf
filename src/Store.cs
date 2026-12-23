using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace QuickPinShelf
{
    public sealed class PinItem
    {
        public readonly string Path;
        public bool Missing;
        /// <summary>ユーザーが付けた表示名（null なら実際のファイル／フォルダ名）。</summary>
        public string Alias;
        public PinItem(string path) { Path = path; }
        public string Name { get { return string.IsNullOrEmpty(Alias) ? OriginalName : Alias; } }
        public string OriginalName { get { return Store.DisplayName(Path); } }
        public PinItem Clone() { return new PinItem(Path) { Missing = Missing, Alias = Alias }; }
        public string Parent { get { return Store.ParentText(Path); } }
    }

    public sealed class AddResult
    {
        public int Added, Duplicates, Missing, Invalid;
        public string FirstAddedName;
        public int LastAddedIndex = -1;
    }

    /// <summary>登録リスト（UI 非依存。正規化・重複判定・追加・削除・スナップショット）。</summary>
    public sealed class Store
    {
        public readonly List<PinItem> Items = new List<PinItem>();
        readonly Func<string, bool> exists;

        public Store(Func<string, bool> exists) { this.exists = exists; }

        public static bool DefaultExists(string p)
        {
            try { return Directory.Exists(p) || File.Exists(p); } catch { return false; }
        }

        static readonly Regex DriveOnly = new Regex(@"^[A-Za-z]:$");

        /// <summary>入力文字列を比較・保存用の絶対パスへ正規化する。無効なら null。</summary>
        public static string Normalize(string raw)
        {
            if (raw == null) return null;
            string p = raw.Trim().Trim('"', '\'').Trim();
            if (p.Length == 0) return null;
            try
            {
                if (p.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                    p = new Uri(p).LocalPath;
                p = Environment.ExpandEnvironmentVariables(p);
                p = p.Replace('/', '\\');
                if (DriveOnly.IsMatch(p)) p += "\\";
                if (!System.IO.Path.IsPathRooted(p)) return null;
                if (p.Length >= 2 && p[1] == ':' && (p.Length == 2 || p[2] != '\\')) return null; // "C:foo" は相対
                if (p.StartsWith("\\") && !p.StartsWith("\\\\")) return null;                     // "\foo" は相対
                p = System.IO.Path.GetFullPath(p);
            }
            catch { return null; }
            // 末尾の区切りを除去（ドライブルート "C:\" は除く）
            while (p.Length > 3 && p.EndsWith("\\")) p = p.Substring(0, p.Length - 1);
            if (p.Length == 3 && p[1] == ':') p = char.ToUpperInvariant(p[0]) + p.Substring(1);
            return p;
        }

        public int IndexOf(string normalized)
        {
            for (int i = 0; i < Items.Count; i++)
                if (string.Equals(Items[i].Path, normalized, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        /// <summary>ユーザー操作（ドロップ／ペースト）による追加。存在しないパスは登録しない。</summary>
        public AddResult Add(IEnumerable<string> raws)
        {
            var r = new AddResult();
            foreach (var raw in raws)
            {
                string p = Normalize(raw);
                if (p == null) { if (raw != null && raw.Trim().Length > 0) r.Invalid++; continue; }
                if (IndexOf(p) >= 0) { r.Duplicates++; continue; }
                if (!exists(p)) { r.Missing++; continue; }
                Items.Add(new PinItem(p));
                r.Added++;
                r.LastAddedIndex = Items.Count - 1;
                if (r.FirstAddedName == null) r.FirstAddedName = DisplayName(p);
            }
            return r;
        }

        /// <summary>設定ファイルからの復元。存在しなくても保持し、欠落表示にする（存在確認は呼び出し側で非同期に）。</summary>
        public void Load(IEnumerable<string> paths)
        {
            Items.Clear();
            foreach (var raw in paths)
            {
                string p = Normalize(raw);
                if (p == null || IndexOf(p) >= 0) continue;
                Items.Add(new PinItem(p));
            }
        }

        public void RemoveAt(int i) { Items.RemoveAt(i); }

        /// <summary>並べ替え（from の項目を to の位置へ）。</summary>
        public bool Move(int from, int to)
        {
            if (from < 0 || from >= Items.Count) return false;
            to = Math.Max(0, Math.Min(Items.Count - 1, to));
            if (from == to) return false;
            var it = Items[from];
            Items.RemoveAt(from);
            Items.Insert(to, it);
            return true;
        }

        /// <summary>表示名を設定。空欄・元の名前と同じなら解除（元の名前へ復帰）。</summary>
        public static void SetAlias(PinItem it, string alias)
        {
            alias = alias == null ? null : alias.Trim();
            it.Alias = string.IsNullOrEmpty(alias) || alias == it.OriginalName ? null : alias;
        }

        /// <summary>元に戻す用の完全なスナップショット（表示名・欠落状態を含む）。</summary>
        public List<PinItem> Snapshot()
        {
            var l = new List<PinItem>(Items.Count);
            foreach (var it in Items) l.Add(it.Clone());
            return l;
        }

        public void RestoreItems(List<PinItem> snapshot)
        {
            Items.Clear();
            foreach (var it in snapshot) Items.Add(it.Clone());
        }

        /// <summary>パス → 表示名（表示名を付けた項目のみ）。</summary>
        public Dictionary<string, string> Aliases()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var it in Items) if (!string.IsNullOrEmpty(it.Alias)) d[it.Path] = it.Alias;
            return d;
        }

        public void ApplyAliases(Dictionary<string, string> names)
        {
            if (names == null) return;
            foreach (var it in Items)
            {
                string a;
                if (names.TryGetValue(it.Path, out a)) SetAlias(it, a);
            }
        }
        public void Clear() { Items.Clear(); }

        public List<string> Paths()
        {
            var l = new List<string>(Items.Count);
            foreach (var it in Items) l.Add(it.Path);
            return l;
        }

        public void Restore(List<string> snapshot)
        {
            var missing = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var it in Items) missing[it.Path] = it.Missing;
            Items.Clear();
            foreach (var p in snapshot)
            {
                var it = new PinItem(p);
                bool m;
                if (missing.TryGetValue(p, out m)) it.Missing = m;
                Items.Add(it);
            }
        }

        public static string DisplayName(string p)
        {
            string n = System.IO.Path.GetFileName(p.TrimEnd('\\'));
            if (string.IsNullOrEmpty(n) || p.Length <= 3) return p; // ドライブルート
            return n;
        }

        public static string ParentText(string p)
        {
            if (p.Length <= 3 && p.Length >= 2 && p[1] == ':') return L.T(K.Drive);
            string d = null;
            try { d = System.IO.Path.GetDirectoryName(p.TrimEnd('\\')); } catch { }
            return string.IsNullOrEmpty(d) ? L.T(K.Network) : d;
        }

        /// <summary>改行区切りのテキストからパス候補を取り出す。</summary>
        public static List<string> SplitText(string text)
        {
            var l = new List<string>();
            if (string.IsNullOrEmpty(text)) return l;
            foreach (var line in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                if (line.Trim().Length > 0) l.Add(line.Trim());
            return l;
        }
    }
}
