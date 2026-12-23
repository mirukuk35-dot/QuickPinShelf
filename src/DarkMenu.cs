using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace QuickPinShelf
{
    /// <summary>メニュー項目の描画情報（グリフ・ショートカット表示・危険操作）。</summary>
    sealed class MenuSpec
    {
        public string Glyph, Shortcut;
        public bool Danger;
        public Font Font;   // 指定時はこのフォントで描く（言語名を各言語のフォントで出す等）
    }

    /// <summary>Zinc Dark のコンテキストメニュー（全項目をカスタム描画）。</summary>
    sealed class DarkMenu : IDisposable
    {
        readonly ToolStripDropDownMenu strip;
        readonly UiFonts fonts;
        readonly float s;
        readonly System.Collections.Generic.List<DarkMenu> children = new System.Collections.Generic.List<DarkMenu>();

        public DarkMenu(float scale, UiFonts fonts) : this(scale, fonts, new ContextMenuStrip()) { }

        DarkMenu(float scale, UiFonts fonts, ToolStripDropDownMenu dropDown)
        {
            s = scale;
            this.fonts = fonts;
            strip = dropDown;
            strip.Renderer = new Renderer(this);
            strip.ShowImageMargin = false;
            strip.ShowCheckMargin = false;
            strip.Font = fonts.Ui;
            strip.BackColor = Theme.Card;
            strip.ForeColor = Theme.Foreground;
            strip.Padding = new Padding(D(4), D(4), D(4), D(4));
            strip.DropShadowEnabled = false;
            strip.HandleCreated += delegate { Native.ApplyRoundedPopup(strip.Handle, Theme.Border); };
        }

        int D(float v) { return (int)Math.Round(v * s); }

        public ContextMenuStrip Strip { get { return (ContextMenuStrip)strip; } }

        public ToolStripMenuItem Add(string glyph, string text, string shortcut, bool danger, Action onClick, Font font = null)
        {
            var spec = new MenuSpec { Glyph = glyph, Shortcut = shortcut, Danger = danger, Font = font };
            var item = new ToolStripMenuItem(text) { Tag = spec, AutoSize = false };
            Font tf = font ?? fonts.For(fonts.Ui, text);
            int w = D(36) + TextRenderer.MeasureText(text, tf, Size.Empty, Theme.TextLeft).Width + D(28);
            if (!string.IsNullOrEmpty(shortcut))
                w += TextRenderer.MeasureText(shortcut, fonts.For(fonts.Small, shortcut), Size.Empty, Theme.TextLeft).Width + D(16);
            w = Math.Max(w, D(200));
            item.Size = new Size(w, D(32));
            // ドロップダウンは項目の推奨幅で縮むため、最小幅で固定してショートカット表示を切らさない
            int sw = w + strip.Padding.Horizontal + 2;
            if (sw > strip.MinimumSize.Width) strip.MinimumSize = new Size(sw, 0);
            if (onClick != null) item.Click += delegate { onClick(); };
            strip.Items.Add(item);
            return item;
        }

        /// <summary>サブメニューを追加し、その中身を組み立てるための DarkMenu を返す。</summary>
        public DarkMenu AddSubmenu(string glyph, string text)
        {
            var item = Add(glyph, text, null, false, null);
            item.Size = new Size(item.Width + D(16), item.Height);   // 右端の ›
            var child = new DarkMenu(s, fonts, new ToolStripDropDownMenu());
            item.DropDown = child.strip;
            children.Add(child);
            return child;
        }

        public void AddSeparator()
        {
            strip.Items.Add(new ToolStripSeparator { AutoSize = false, Height = D(9) });
        }

        public void Dispose()
        {
            foreach (var c in children) c.Dispose();
            strip.Dispose();
        }

        sealed class Renderer : ToolStripRenderer
        {
            readonly DarkMenu m;
            public Renderer(DarkMenu m) { this.m = m; }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                e.Graphics.Clear(Theme.Card);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                if (Native.IsWin11) return; // DWM が角丸と枠色を描く
                using (var p = new Pen(Theme.Border))
                    e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Selected || !e.Item.Enabled) return;
                var spec = e.Item.Tag as MenuSpec;
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var r = new Rectangle(0, 0, e.Item.Width, e.Item.Height);
                Theme.Fill(g, r, m.D(4), spec != null && spec.Danger ? Theme.DangerBg : Theme.Muted);
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                var spec = e.Item.Tag as MenuSpec;
                var g = e.Graphics;
                int h = e.Item.Height, w = e.Item.Width;
                bool sel = e.Item.Selected;
                Color fg = spec != null && spec.Danger && !sel ? Theme.Danger : Theme.Foreground;
                Color iconFg = spec != null && spec.Danger ? fg : (sel ? Theme.Foreground : Theme.MutedForeground);
                if (spec != null && spec.Glyph != null)
                    TextRenderer.DrawText(g, spec.Glyph, m.fonts.Icon, new Rectangle(m.D(8), 0, m.D(20), h), iconFg, Theme.TextCenter);
                int sw = 0;
                if (spec != null && !string.IsNullOrEmpty(spec.Shortcut))
                {
                    Font sf = m.fonts.For(m.fonts.Small, spec.Shortcut);
                    sw = TextRenderer.MeasureText(spec.Shortcut, sf, Size.Empty, Theme.TextLeft).Width;
                    // 右寄せ・NoPadding で右端 10px に揃える（測定と描画のフラグ・フォントを一致させる）
                    TextRenderer.DrawText(g, spec.Shortcut, sf, new Rectangle(w / 2, 0, w / 2 - m.D(10), h),
                        spec.Danger && sel ? Theme.Foreground : Theme.MutedForeground, Theme.TextRight);
                }
                int tx = m.D(36);
                Font tf = spec != null && spec.Font != null ? spec.Font : m.fonts.For(m.fonts.Ui, e.Text);
                TextRenderer.DrawText(g, e.Text, tf, new Rectangle(tx, 0, w - tx - sw - m.D(18), h), fg, Theme.TextLeft);
            }

            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
            {
                var r = new Rectangle(e.Item.Width - m.D(26), 0, m.D(18), e.Item.Height);
                TextRenderer.DrawText(e.Graphics, Glyph.ChevronRight, m.fonts.IconSmall, r,
                    e.Item.Selected ? Theme.Foreground : Theme.MutedForeground, Theme.TextCenter);
            }

            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                int y = e.Item.Height / 2;
                using (var b = new SolidBrush(Theme.Border))
                    e.Graphics.FillRectangle(b, m.D(4), y, e.Item.Width - m.D(8), 1);
            }
        }
    }
}
