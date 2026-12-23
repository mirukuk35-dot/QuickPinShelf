using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace QuickPinShelf
{
    // Win32 / DWM / Shell の最小限の P/Invoke
    static class Native
    {
        public const int WM_DPICHANGED = 0x02E0;
        const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19;
        const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        const int DWMWA_BORDER_COLOR = 34;
        const int DWMWA_CAPTION_COLOR = 35;
        const int DWMWA_TEXT_COLOR = 36;

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("user32.dll")]
        static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        static extern uint GetDpiForSystem();

        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        public const uint SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010;

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        public static bool IsWin11
        {
            get
            {
                var v = Environment.OSVersion.Version;
                return v.Major >= 10 && v.Build >= 22000;
            }
        }

        static int ColorRef(Color c) { return c.R | (c.G << 8) | (c.B << 16); }

        static void Set(IntPtr h, int attr, int value)
        {
            try { DwmSetWindowAttribute(h, attr, ref value, 4); } catch { }
        }

        /// <summary>ダークタイトルバー＋キャプション色・枠色を Zinc に合わせる。</summary>
        public static void ApplyDarkFrame(IntPtr h, Color caption, Color border, Color text)
        {
            int on = 1;
            int hr;
            try { hr = DwmSetWindowAttribute(h, DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, 4); } catch { return; }
            if (hr != 0) Set(h, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, 1);
            if (IsWin11)
            {
                Set(h, DWMWA_CAPTION_COLOR, ColorRef(caption));
                Set(h, DWMWA_BORDER_COLOR, ColorRef(border));
                Set(h, DWMWA_TEXT_COLOR, ColorRef(text));
            }
        }

        /// <summary>ポップアップ（メニュー等）を Win11 の角丸＋指定枠色にする。</summary>
        public static void ApplyRoundedPopup(IntPtr h, Color border)
        {
            if (!IsWin11) return;
            Set(h, DWMWA_WINDOW_CORNER_PREFERENCE, 3); // DWMWCP_ROUNDSMALL
            Set(h, DWMWA_BORDER_COLOR, ColorRef(border));
        }

        public static int WindowDpi(IntPtr h)
        {
            try { int d = (int)GetDpiForWindow(h); if (d > 0) return d; } catch { }
            return SystemDpi();
        }

        public static int SystemDpi()
        {
            try { int d = (int)GetDpiForSystem(); if (d > 0) return d; } catch { }
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) return (int)g.DpiX;
        }

        // ---- Shell icons ----
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO info, uint cb, uint flags);

        [DllImport("shell32.dll", EntryPoint = "#727")]
        static extern int SHGetImageList(int iImageList, ref Guid riid, out IntPtr ppv);

        [DllImport("comctl32.dll")]
        static extern IntPtr ImageList_GetIcon(IntPtr himl, int i, int flags);

        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr h);

        const uint SHGFI_SYSICONINDEX = 0x4000;

        /// <summary>シェルのファイル／フォルダアイコンを、px 以上の最小サイズのイメージリストから取得する。</summary>
        public static Bitmap ShellIcon(string path, int px)
        {
            try
            {
                var info = new SHFILEINFO();
                IntPtr r = SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf(typeof(SHFILEINFO)), SHGFI_SYSICONINDEX);
                if (r == IntPtr.Zero) return null;
                int list = px <= 16 ? 1 : px <= 32 ? 0 : px <= 48 ? 2 : 4; // SMALL / LARGE / EXTRALARGE / JUMBO
                Guid iid = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950"); // IImageList
                IntPtr himl;
                if (SHGetImageList(list, ref iid, out himl) != 0 || himl == IntPtr.Zero) return null;
                try
                {
                    IntPtr hIcon = ImageList_GetIcon(himl, info.iIcon, 1 /* ILD_TRANSPARENT */);
                    if (hIcon == IntPtr.Zero) return null;
                    try
                    {
                        using (var ic = Icon.FromHandle(hIcon)) return ic.ToBitmap();
                    }
                    finally { DestroyIcon(hIcon); }
                }
                finally { Marshal.Release(himl); }
            }
            catch { return null; }
        }
    }
}
