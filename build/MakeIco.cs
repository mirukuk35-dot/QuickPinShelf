using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

// アプリアイコン: Zinc の角丸タイルに「棚に並んだカード」3枚（先頭のみ白＝ピン留め）
class MakeIco
{
    static Bitmap DrawIcon(int size)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            float s = size / 256f;
            var bg = new RectangleF(8 * s, 8 * s, 240 * s, 240 * s);
            using (var p = Round(bg, 52 * s)) using (var b = new SolidBrush(Color.FromArgb(24, 24, 27))) g.FillPath(b, p);
            using (var p = Round(bg, 52 * s)) using (var pen = new Pen(Color.FromArgb(63, 63, 70), Math.Max(1f, 8 * s))) g.DrawPath(pen, p);
            Color[] cols = { Color.FromArgb(250, 250, 250), Color.FromArgb(82, 82, 91), Color.FromArgb(63, 63, 70) };
            for (int i = 0; i < 3; i++)
            {
                var r = new RectangleF(52 * s, (58 + i * 52) * s, 152 * s, 38 * s);
                using (var p = Round(r, 12 * s)) using (var b = new SolidBrush(cols[i])) g.FillPath(b, p);
            }
            // 先頭カードの左に黒い点（ピン）
            using (var b = new SolidBrush(Color.FromArgb(9, 9, 11)))
                g.FillEllipse(b, 66 * s, 66 * s, 22 * s, 22 * s);
        }
        return bmp;
    }

    static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath(); float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }

    static void Main()
    {
        int[] sizes = { 256, 64, 48, 32, 24, 20, 16 };
        var pngs = new byte[sizes.Length][];
        for (int i = 0; i < sizes.Length; i++)
            using (var bmp = DrawIcon(sizes[i])) using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); pngs[i] = ms.ToArray(); }
        using (var fs = new FileStream("icon.ico", FileMode.Create))
        using (var bw = new BinaryWriter(fs))
        {
            bw.Write((short)0); bw.Write((short)1); bw.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                byte dim = (byte)(sizes[i] >= 256 ? 0 : sizes[i]);
                bw.Write(dim); bw.Write(dim); bw.Write((byte)0); bw.Write((byte)0);
                bw.Write((short)1); bw.Write((short)32); bw.Write(pngs[i].Length); bw.Write(offset);
                offset += pngs[i].Length;
            }
            for (int i = 0; i < sizes.Length; i++) bw.Write(pngs[i]);
        }
        Console.WriteLine("icon.ico generated");
    }
}
