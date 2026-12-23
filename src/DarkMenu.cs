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
    }

    /// <summary>Zinc Dark のコンテキストメニュー（全項目をカスタム描画）。</summary>
    sealed class DarkMenu : IDisposable
    {
        readonly ContextMenuStrip strip;
        readonly UiFonts fonts;
        readonly float s;

        public DarkMenu(float scale, UiFonts fonts)
        {
            s = scale;
            this.fonts = fonts;
            strip = new ContextMenuStrip();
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

        public ContextMenuStrip Strip { get { return strip; } }

        public void Add(string glyph, string text, string shortcut, bool danger, Action onClick)
        {
            var spec = new MenuSpec { Glyph = glyph, Shortcut = shortcut, Danger = danger };
            var item = new ToolStripMenuItem(text) { Tag = spec, AutoSize = false };
            int w = D(36) + TextRenderer.MeasureText(text, fonts.For(fonts.Ui, text), Size.Empty, Theme.TextLeft).Width + D(28);
            if (!string.IsNullOrEmpty(shortcut))
                w += TextRenderer.MeasureText(shortcut, fonts.Small, Size.Empty, Theme.TextLeft).Width + D(8);
            w = Math.Max(w, D(200));
            item.Size = new Size(w, D(32));
            // ドロップダウンは項目の推奨幅で縮むため、最小幅で固定してショートカット表示を切らさない
            int sw = w + strip.Padding.Horizontal + 2;
            if (sw > strip.MinimumSize.Width) strip.MinimumSize = new Size(sw, 0);
            item.Click += delegate { onClick(); };
            strip.Items.Add(item);
        }

        public void AddSeparator()
        {
            strip.Items.Add(new ToolStripSeparator { AutoSize = false, Height = D(9) });
        }

        public void Dispose() { strip.Dispose(); }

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
                    sw = TextRenderer.MeasureText(spec.Shortcut, m.fonts.Small, Size.Empty, Theme.TextLeft).Width;
                    // 右寄せ・NoPadding で右端 10px に揃える（測定と描画のフラグを一致させる）
                    TextRenderer.DrawText(g, spec.Shortcut, m.fonts.Small, new Rectangle(w / 2, 0, w / 2 - m.D(10), h),
                        spec.Danger && sel ? Theme.Foreground : Theme.MutedForeground, Theme.TextRight);
                }
                int tx = m.D(36);
                TextRenderer.DrawText(g, e.Text, m.fonts.For(m.fonts.Ui, e.Text), new Rectangle(tx, 0, w - tx - sw - m.D(18), h), fg, Theme.TextLeft);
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
