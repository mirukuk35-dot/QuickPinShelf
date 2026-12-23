using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace QuickPinShelf
{
    /// <summary>shadcn/ui Zinc Dark のデザイントークン（色はここだけで定義する）。</summary>
    static class Theme
    {
        public static readonly Color Background = Hex(0x09090B);
        public static readonly Color Card = Hex(0x18181B);
        public static readonly Color Muted = Hex(0x27272A);     // hover / accent
        public static readonly Color Border = Hex(0x27272A);
        public static readonly Color Input = Hex(0x3F3F46);     // dashed drop zone / pressed
        public static readonly Color Ring = Hex(0x71717A);      // keyboard focus ring
        public static readonly Color Foreground = Hex(0xFAFAFA);
        public static readonly Color MutedForeground = Hex(0xA1A1AA);
        public static readonly Color Disabled = Hex(0x52525B);
        public static readonly Color DangerBg = Hex(0x7F1D1D);
        public static readonly Color Danger = Hex(0xEF4444);
        public static readonly Color Scroll = Hex(0x3F3F46);
        public static readonly Color ScrollHover = Hex(0x52525B);

        static Color Hex(int v) { return Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255); }

        static string _iconFamily;
        /// <summary>Win11: Segoe Fluent Icons / Win10: Segoe MDL2 Assets</summary>
        public static string IconFamily
        {
            get
            {
                if (_iconFamily != null) return _iconFamily;
                _iconFamily = "Segoe MDL2 Assets";
                using (var fc = new InstalledFontCollection())
                    foreach (var f in fc.Families)
                        if (f.Name == "Segoe Fluent Icons") { _iconFamily = f.Name; break; }
                return _iconFamily;
            }
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Fill(Graphics g, Rectangle r, float radius, Color c)
        {
            using (var p = Round(r, radius))
            using (var b = new SolidBrush(c))
                g.FillPath(b, p);
        }

        /// <summary>1px の枠線をピクセル境界に揃えて描く。</summary>
        public static void Stroke(Graphics g, Rectangle r, float radius, Color c, float[] dash = null)
        {
            var rf = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f);
            using (var p = Round(rf, radius))
            using (var pen = new Pen(c, 1f))
            {
                if (dash != null) pen.DashPattern = dash;
                g.DrawPath(pen, p);
            }
        }

        public const TextFormatFlags TextLeft = TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        public const TextFormatFlags TextCenter = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        public const TextFormatFlags TextRight = TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
    }

    /// <summary>アイコンフォントのグリフ（Segoe Fluent Icons / MDL2 共通コード）。</summary>
    static class Glyph
    {
        public const string Pin = "\uE718";
        public const string Pinned = "\uE840";
        public const string Delete = "\uE74D";
        public const string Add = "\uE710";
        public const string Warning = "\uE7BA";
        public const string Check = "\uE73E";
        public const string Copy = "\uE8C8";
        public const string Open = "\uE8A7";
        public const string FolderOpen = "\uE838";
        public const string Remove = "\uE711";
        public const string Folder = "\uE8B7";
        public const string Page = "\uE7C3";
        public const string Undo = "\uE7A7";
        public const string ChevronDown = "\uE70D";
        public const string ChevronRight = "\uE76C";
        public const string Rename = "\uE8AC";
        public const string Cancel = "\uE711";
        public const string Language = "\uE774";   // Globe
    }

    /// <summary>DPI ごとのフォントセット（ピクセル単位で作り、DPI 変更時に作り直す）。</summary>
    sealed class UiFonts : IDisposable
    {
        public readonly Font Title, Name, Path, Ui, UiStrong, Small, Icon, IconSmall, IconLarge;

        // CJK を描くための派生フォント（基準フォントのサイズ・太さを引き継ぎ、ファミリーだけ変える）
        sealed class Spec { public float Pt; public bool Strong; }
        readonly System.Collections.Generic.Dictionary<Font, Spec> specs = new System.Collections.Generic.Dictionary<Font, Spec>();
        readonly System.Collections.Generic.Dictionary<string, Font> derived = new System.Collections.Generic.Dictionary<string, Font>();
        readonly float scale;
        readonly LangInfo lang;

        public UiFonts(float scale, LangInfo lang)
        {
            this.scale = scale;
            this.lang = lang ?? L.Supported[0];
            Title = Make("Segoe UI Semibold", 9f, scale);
            Name = Make("Segoe UI Semibold", 9.5f, scale);
            Path = Make("Segoe UI", 8f, scale);
            Ui = Make("Segoe UI", 9f, scale);
            UiStrong = Make("Segoe UI Semibold", 9f, scale);
            Small = Make("Segoe UI", 8.5f, scale);
            Icon = Make(Theme.IconFamily, 9.5f, scale);
            IconSmall = Make(Theme.IconFamily, 8f, scale);
            IconLarge = Make(Theme.IconFamily, 14f, scale);
            specs[Title] = new Spec { Pt = 9f, Strong = true };
            specs[Name] = new Spec { Pt = 9.5f, Strong = true };
            specs[Path] = new Spec { Pt = 8f };
            specs[Ui] = new Spec { Pt = 9f };
            specs[UiStrong] = new Spec { Pt = 9f, Strong = true };
            specs[Small] = new Spec { Pt = 8.5f };
        }

        static readonly System.Collections.Generic.Dictionary<string, bool> installed = new System.Collections.Generic.Dictionary<string, bool>();

        static bool Has(string family)
        {
            bool b;
            if (installed.TryGetValue(family, out b)) return b;
            using (var f = new Font(family, 9f)) b = f.Name == family;
            installed[family] = b;
            return b;
        }

        static Font Make(string family, float pt, float scale, FontStyle style = FontStyle.Regular)
        {
            return new Font(family, pt * scale * 96f / 72f, style, GraphicsUnit.Pixel);
        }

        // ---- 文字種 ----
        enum Script { Latin, Cjk, Hangul }

        static bool IsHangul(char c)
        {
            return (c >= 0xAC00 && c <= 0xD7AF) || (c >= 0x1100 && c <= 0x11FF) || (c >= 0x3130 && c <= 0x318F);
        }

        static bool IsKana(char c) { return (c >= 0x3040 && c <= 0x30FF) || (c >= 0xFF66 && c <= 0xFF9F); }

        static bool IsCjk(char c)
        {
            // CJK 記号・かな / CJK 統合漢字 / 互換漢字 / 全角形
            return (c >= 0x3000 && c <= 0x30FF) || (c >= 0x3400 && c <= 0x9FFF) || (c >= 0xF900 && c <= 0xFAFF) ||
                   (c >= 0xFF00 && c <= 0xFFEF);
        }

        static Script Classify(char c) { return IsHangul(c) ? Script.Hangul : IsCjk(c) ? Script.Cjk : Script.Latin; }

        // ---- グリフ収録の確認（GDI GetGlyphIndices）。フォント×文字で結果をキャッシュ ----
        static readonly System.Collections.Generic.Dictionary<string, System.Collections.Generic.Dictionary<char, bool>> coverage =
            new System.Collections.Generic.Dictionary<string, System.Collections.Generic.Dictionary<char, bool>>();

        [System.Runtime.InteropServices.DllImport("gdi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern uint GetGlyphIndices(IntPtr hdc, string text, int c, [System.Runtime.InteropServices.Out] ushort[] indices, uint flags);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);

        static bool Covers(string family, string text)
        {
            System.Collections.Generic.Dictionary<char, bool> map;
            if (!coverage.TryGetValue(family, out map)) { map = new System.Collections.Generic.Dictionary<char, bool>(); coverage[family] = map; }
            var need = new System.Text.StringBuilder();
            foreach (char c in text)
                if (c > 0x7F && c != ' ' && !map.ContainsKey(c) && need.ToString().IndexOf(c) < 0) need.Append(c);
            if (need.Length > 0)
            {
                string q = need.ToString();
                var idx = new ushort[q.Length];
                bool ok = false;
                IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
                try
                {
                    using (var f = new Font(family, 12f))
                    {
                        IntPtr hf = f.ToHfont();
                        IntPtr old = SelectObject(dc, hf);
                        ok = GetGlyphIndices(dc, q, q.Length, idx, 1 /* GGI_MARK_NONEXISTING_GLYPHS */) != 0xFFFFFFFF;
                        SelectObject(dc, old);
                        DeleteObject(hf);
                    }
                }
                catch { ok = false; }
                finally { DeleteDC(dc); }
                for (int i = 0; i < q.Length; i++) map[q[i]] = ok && idx[i] != 0xFFFF;
            }
            foreach (char c in text) { bool b; if (map.TryGetValue(c, out b) && !b) return false; }
            return true;
        }

        /// <summary>CJK / ハングルの連続に使うフォントファミリーを、文字種と実際のグリフ収録から選ぶ。</summary>
        string PickFamily(string run, Script sc, string preferredHan)
        {
            string[] cand;
            if (sc == Script.Hangul) cand = new[] { "Malgun Gothic", "Gulim", "Microsoft YaHei UI" };
            else
            {
                bool kana = false;
                foreach (char c in run) if (IsKana(c)) { kana = true; break; }
                cand = kana
                    ? new[] { "Yu Gothic UI", "Meiryo UI", "Microsoft YaHei UI", "Microsoft JhengHei UI" }
                    // 漢字だけの連続: UI 言語の字形を優先し、収録が無ければ収録の広いフォントへ
                    : new[] { preferredHan, "Yu Gothic UI", "Microsoft YaHei UI", "Microsoft JhengHei UI", "SimSun" };
            }
            string first = null;
            foreach (var fam in cand)
            {
                if (string.IsNullOrEmpty(fam) || !Has(fam)) continue;
                if (first == null) first = fam;
                if (Covers(fam, run)) return fam;
            }
            return first;
        }

        Font Derived(Font baseFont, string family)
        {
            Spec sp;
            if (family == null || !specs.TryGetValue(baseFont, out sp)) return baseFont;
            string fam = family; FontStyle st = FontStyle.Regular;
            if (sp.Strong)
            {
                if (family == "Yu Gothic UI" && Has("Yu Gothic UI Semibold")) fam = "Yu Gothic UI Semibold";
                else if (family == "Malgun Gothic") st = FontStyle.Bold;
                else st = FontStyle.Bold;
            }
            string key = fam + "|" + sp.Pt + "|" + (int)st;
            Font f;
            if (!derived.TryGetValue(key, out f)) { f = Make(fam, sp.Pt, scale, st); derived[key] = f; }
            return f;
        }

        Font FontFor(Font baseFont, string run, Script sc, string preferredHan)
        {
            return sc == Script.Latin ? baseFont : Derived(baseFont, PickFamily(run, sc, preferredHan));
        }

        /// <summary>言語名（日本語 / 简体中文 / 한국어 など）を、その言語の字形で描くためのフォント。</summary>
        public Font NativeNameFont(LangInfo l)
        {
            string text = l.NativeName;
            Script sc = Script.Latin;
            foreach (char c in text) { var k = Classify(c); if (k != Script.Latin) { sc = k; break; } }
            return FontFor(Ui, text, sc, l.HanFont);
        }

        /// <summary>単一フォントで描く箇所（メニュー・入力欄・ツールチップ等）用。CJK を含めば適切な CJK フォント。</summary>
        public Font For(Font f, string text)
        {
            if (string.IsNullOrEmpty(text) || !specs.ContainsKey(f)) return f;
            Script sc = Script.Latin;
            var sb = new System.Text.StringBuilder();
            foreach (char c in text)
            {
                var k = Classify(c);
                if (k == Script.Latin) continue;
                if (sc == Script.Latin || k == Script.Hangul) sc = k;
                sb.Append(c);
            }
            return sc == Script.Latin ? f : FontFor(f, sb.ToString(), sc, lang.HanFont);
        }

        // ---- 多言語混植: 欧文=Segoe UI / かな・漢字・ハングル=文字種ごとの CJK フォントをランごとに描き分ける ----
        // （和文フォントは "\" を "¥" で描くため、パス区切りは常に欧文フォントで描く）

        struct Run { public string Text; public Font Font; public int Width; }

        const TextFormatFlags RunFlags = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine |
                                         TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

        System.Collections.Generic.List<Run> Runs(Font f, string text)
        {
            var list = new System.Collections.Generic.List<Run>();
            int i = 0;
            while (i < text.Length)
            {
                Script k = Classify(text[i]);
                int st = i;
                // 空白は直前のランに含める（ランの先頭空白は描画時に詰まるため）
                while (i < text.Length && (Classify(text[i]) == k || (i > st && text[i] == ' '))) i++;
                string t = text.Substring(st, i - st);
                var r = new Run { Text = t, Font = FontFor(f, t, k, lang.HanFont) };
                r.Width = Extent(r.Font, r.Text);
                list.Add(r);
            }
            return list;
        }

        // TextRenderer.MeasureText は NoPadding でも 1 呼び出しごとにフォント固有の余白 p が乗る。
        // p = 2·W("x") − W("xx") をフォントごとに求めて差し引き、描画と同じ幅を得る。
        readonly System.Collections.Generic.Dictionary<Font, int> overhang = new System.Collections.Generic.Dictionary<Font, int>();

        int Extent(Font f, string s)
        {
            int p;
            if (!overhang.TryGetValue(f, out p))
            {
                int w1 = TextRenderer.MeasureText("x", f, Size.Empty, RunFlags).Width;
                int w2 = TextRenderer.MeasureText("xx", f, Size.Empty, RunFlags).Width;
                p = Math.Max(0, 2 * w1 - w2);
                overhang[f] = p;
            }
            return Math.Max(0, TextRenderer.MeasureText(s, f, Size.Empty, RunFlags).Width - p);
        }

        static int Ascent(Font f)
        {
            var ff = f.FontFamily;
            return (int)Math.Round(f.Size * ff.GetCellAscent(f.Style) / ff.GetEmHeight(f.Style));
        }

        public int Measure(Font f, string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int w = 0;
            foreach (var r in Runs(f, text)) w += r.Width;
            return w;
        }

        public void Draw(IDeviceContext g, string text, Font f, Rectangle rect, Color color, TextFormatFlags flags)
        {
            if (string.IsNullOrEmpty(text) || rect.Width <= 0) return;
            if (!specs.ContainsKey(f)) { TextRenderer.DrawText(g, text, f, rect, color, flags); return; }
            var runs = Runs(f, text);
            if (runs.Count == 1) { TextRenderer.DrawText(g, text, runs[0].Font, rect, color, flags); return; }

            int total = 0;
            foreach (var r in runs) total += r.Width;
            int x = rect.X;
            if (total <= rect.Width)
            {
                if ((flags & TextFormatFlags.HorizontalCenter) != 0) x += (rect.Width - total) / 2;
                else if ((flags & TextFormatFlags.Right) != 0) x += rect.Width - total;
            }
            // ベースラインを揃える
            int maxAsc = 0, lineH = 0;
            foreach (var r in runs) { maxAsc = Math.Max(maxAsc, Ascent(r.Font)); }
            foreach (var r in runs) lineH = Math.Max(lineH, maxAsc - Ascent(r.Font) + r.Font.Height);
            int top = (flags & TextFormatFlags.VerticalCenter) != 0 ? rect.Y + (rect.Height - lineH) / 2 : rect.Y;

            int right = rect.Right;
            for (int i = 0; i < runs.Count; i++)
            {
                var r = runs[i];
                int y = top + maxAsc - Ascent(r.Font);
                if (x + r.Width <= right)
                {
                    TextRenderer.DrawText(g, r.Text, r.Font, new Point(x, y), color, RunFlags);
                    x += r.Width;
                    continue;
                }
                // はみ出すランは残り幅で末尾省略
                int rem = right - x;
                if (rem > 0)
                    TextRenderer.DrawText(g, r.Text, r.Font, new Rectangle(x, y, rem, r.Font.Height), color,
                        RunFlags | TextFormatFlags.EndEllipsis);
                break;
            }
        }

        public void Dispose()
        {
            foreach (var f in new[] { Title, Name, Path, Ui, UiStrong, Small, Icon, IconSmall, IconLarge }) f.Dispose();
            foreach (var f in derived.Values) f.Dispose();
        }
    }
}
