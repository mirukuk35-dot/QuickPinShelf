using System;
using System.Drawing;
using System.Windows.Forms;

namespace QuickPinShelf
{
    /// <summary>
    /// フルパス表示用の軽量ツールチップ。アクティブ化せず、マウスも透過するので
    /// 本体ウィンドウのホバー状態を壊さない（WinForms ToolTip.Show は MouseLeave を誘発するため不使用）。
    /// </summary>
    sealed class TipWindow : Form
    {
        string text = "";
        Font font;
        float s = 1f;

        public TipWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Card;
            AutoScaleMode = AutoScaleMode.None;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00000008; // NOACTIVATE | TOOLWINDOW | TOPMOST
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.ApplyRoundedPopup(Handle, Theme.Border);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0084) { m.Result = (IntPtr)(-1); return; } // WM_NCHITTEST → HTTRANSPARENT
            base.WndProc(ref m);
        }

        /// <summary>screenPt の右下に表示（画面外にはみ出さないよう調整）。</summary>
        public void ShowAt(string t, Font f, float scale, Point screenPt)
        {
            text = t; font = f; s = scale;
            int padX = (int)Math.Round(8 * s), padY = (int)Math.Round(5 * s);
            var wa = Screen.FromPoint(screenPt).WorkingArea;
            int maxW = Math.Max(100, Math.Min(wa.Width - 16, (int)Math.Round(480 * s)));
            var sz = TextRenderer.MeasureText(t, f, new Size(maxW - padX * 2, 0),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            var b = new Rectangle(screenPt.X, screenPt.Y, Math.Min(maxW, sz.Width + padX * 2), sz.Height + padY * 2);
            if (b.Right > wa.Right) b.X = wa.Right - b.Width;
            if (b.Bottom > wa.Bottom) b.Y = screenPt.Y - b.Height - (int)Math.Round(28 * s);
            if (b.X < wa.Left) b.X = wa.Left;
            Bounds = b;
            if (!Visible) Show(); else Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Card);
            if (!Native.IsWin11)
                using (var p = new Pen(Theme.Border)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            if (font == null) return;
            int padX = (int)Math.Round(8 * s), padY = (int)Math.Round(5 * s);
            TextRenderer.DrawText(g, text, font, new Rectangle(padX, padY, Width - padX * 2, Height - padY * 2), Theme.Foreground,
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }
}
