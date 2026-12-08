using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Media;

namespace Taili
{
    class Theme
    {
        public string Name;
        public Color H1, H2, OnHeader, Paper, Paper2, Edge, Text, Sub, Line, Accent, Festival, TodayText;
        public Color Hover { get { return Color.FromArgb(30, Accent); } }

        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }

        public static readonly Theme[] All = {
            new Theme { Name = "朱砂红", H1 = C(0xD8573F), H2 = C(0xAF3626), OnHeader = Color.White, Paper = C(0xFCF9F3), Paper2 = C(0xEFE8DC),
                Edge = C(0xE2D8C8), Text = C(0x2F2A25), Sub = C(0x978D80), Line = C(0xE8E0D3), Accent = C(0xC8432E), Festival = C(0xC8432E), TodayText = Color.White },
            new Theme { Name = "黛青", H1 = C(0x3F7F78), H2 = C(0x2A5A55), OnHeader = Color.White, Paper = C(0xF7F9F6), Paper2 = C(0xE3EAE4),
                Edge = C(0xD4DED7), Text = C(0x26302E), Sub = C(0x86928E), Line = C(0xDDE5DF), Accent = C(0x2E8074), Festival = C(0xC9653A), TodayText = Color.White },
            new Theme { Name = "远山蓝", H1 = C(0x4D80C6), H2 = C(0x305C9C), OnHeader = Color.White, Paper = C(0xF8FAFD), Paper2 = C(0xE2E8F2),
                Edge = C(0xD3DCE9), Text = C(0x232A35), Sub = C(0x8590A0), Line = C(0xDDE4EE), Accent = C(0x3A6FB8), Festival = C(0xD0573E), TodayText = Color.White },
            new Theme { Name = "樱花粉", H1 = C(0xEFA0AF), H2 = C(0xD8728A), OnHeader = Color.White, Paper = C(0xFFF9F9), Paper2 = C(0xF4E5E8),
                Edge = C(0xEDD7DB), Text = C(0x3A2C30), Sub = C(0xA48F94), Line = C(0xF1E1E4), Accent = C(0xD65D7A), Festival = C(0xD65D7A), TodayText = Color.White },
            new Theme { Name = "暮夜", H1 = C(0x3A3F4D), H2 = C(0x252932), OnHeader = C(0xF2EDE4), Paper = C(0x2D313A), Paper2 = C(0x22252C),
                Edge = C(0x40454F), Text = C(0xE9E5DE), Sub = C(0x8E95A2), Line = C(0x3D424C), Accent = C(0xE3A857), Festival = C(0xE3A857), TodayText = C(0x22252C) },
        };
    }

    static class Gfx
    {
        public static readonly Color[] Palette = {
            Color.FromArgb(229, 83, 75), Color.FromArgb(236, 152, 40), Color.FromArgb(63, 168, 107),
            Color.FromArgb(61, 139, 217), Color.FromArgb(142, 107, 214), Color.FromArgb(138, 143, 152) };

        public static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = rad * 2;
            if (d <= 0.1f) { p.AddRectangle(r); return p; }
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static Color A(Color c, int a) { return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c.R, c.G, c.B); }

        public static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb(255, (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static StringFormat SF(StringAlignment h, StringAlignment v)
        {
            var f = new StringFormat(StringFormat.GenericTypographic);
            f.Alignment = h;
            f.LineAlignment = v;
            f.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
            f.Trimming = StringTrimming.EllipsisCharacter;
            return f;
        }

        public static Font MkFont(float px, FontStyle st, params string[] families)
        {
            foreach (string fam in families)
            {
                var f = new Font(fam, px, st, GraphicsUnit.Pixel);
                if (string.Equals(f.Name, fam, StringComparison.OrdinalIgnoreCase)) return f;
                f.Dispose();
            }
            return new Font(FontFamily.GenericSansSerif, px, st, GraphicsUnit.Pixel);
        }

        public static void Text(Graphics g, string s, Font f, Color c, RectangleF r, StringFormat sf)
        {
            using (var b = new SolidBrush(c)) g.DrawString(s, f, b, r, sf);
        }

        /// <summary>小闹钟图标。</summary>
        public static void DrawAlarm(Graphics g, float cx, float cy, Color c)
        {
            using (var pen = new Pen(c, 1.2f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawEllipse(pen, cx - 4.5f, cy - 4f, 9, 9);
                g.DrawLine(pen, cx, cy + 0.5f, cx, cy - 2f);
                g.DrawLine(pen, cx, cy + 0.5f, cx + 2f, cy + 1.5f);
                g.DrawLine(pen, cx - 5f, cy - 4.2f, cx - 3f, cy - 5.6f);
                g.DrawLine(pen, cx + 5f, cy - 4.2f, cx + 3f, cy - 5.6f);
            }
        }

        /// <summary>循环（重复）图标。</summary>
        public static void DrawRepeat(Graphics g, float cx, float cy, Color c)
        {
            using (var pen = new Pen(c, 1.2f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawArc(pen, cx - 4f, cy - 4f, 8, 8, 20, 290);
                float ax = cx + 3.76f, ay = cy - 1.37f;
                g.DrawLine(pen, ax, ay, ax + 1.6f, ay - 2.4f);
                g.DrawLine(pen, ax, ay, ax - 2.6f, ay - 1.2f);
            }
        }

        // ---------- 图标 ----------
        static Bitmap DrawCalendarBitmap(int size, string text, Color accent)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = size <= 24 ? TextRenderingHint.SingleBitPerPixelGridFit : TextRenderingHint.AntiAliasGridFit;
                float s = size;
                var r = new RectangleF(s * 0.05f, s * 0.1f, s * 0.9f, s * 0.86f);
                using (var p = RoundRect(r, s * 0.16f))
                {
                    g.FillPath(Brushes.White, p);
                    g.SetClip(p);
                    using (var b = new SolidBrush(accent)) g.FillRectangle(b, r.X, r.Y, r.Width, s * 0.3f);
                    g.ResetClip();
                    using (var pen = new Pen(Color.FromArgb(110, 0, 0, 0), Math.Max(1f, s / 32f))) g.DrawPath(pen, p);
                }
                if (size >= 32)
                {
                    using (var b = new SolidBrush(Color.FromArgb(200, 70, 70, 75)))
                    {
                        g.FillRectangle(b, s * 0.28f, s * 0.03f, s * 0.07f, s * 0.17f);
                        g.FillRectangle(b, s * 0.65f, s * 0.03f, s * 0.07f, s * 0.17f);
                    }
                }
                float fs = text.Length > 1 ? s * 0.5f : s * 0.56f;
                using (var f = MkFont(fs, FontStyle.Bold, "Segoe UI", "Microsoft YaHei UI", "Arial"))
                using (var sf = SF(StringAlignment.Center, StringAlignment.Center))
                using (var b = new SolidBrush(Color.FromArgb(45, 45, 48)))
                    g.DrawString(text, f, b, new RectangleF(0, s * 0.38f, s, s * 0.58f), sf);
            }
            return bmp;
        }

        public static Icon MakeIcon(int size, string text, Color accent)
        {
            using (var bmp = DrawCalendarBitmap(size, text, accent))
            {
                IntPtr h = bmp.GetHicon();
                Icon ic = (Icon)Icon.FromHandle(h).Clone();
                NativeMethods.DestroyIcon(h);
                return ic;
            }
        }

        /// <summary>生成多尺寸 PNG 格式的 .ico 文件（编译时嵌入 exe）。</summary>
        public static void SaveIco(string path)
        {
            int[] sizes = { 16, 24, 32, 48, 64, 256 };
            var pngs = new List<byte[]>();
            foreach (int s in sizes)
                using (var bmp = DrawCalendarBitmap(s, s >= 32 ? "历" : "8", Theme.All[0].H1))
                using (var ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    pngs.Add(ms.ToArray());
                }
            using (var fs = File.Create(path))
            using (var w = new BinaryWriter(fs))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    byte b = (byte)(sizes[i] >= 256 ? 0 : sizes[i]);
                    w.Write(b); w.Write(b); w.Write((byte)0); w.Write((byte)0);
                    w.Write((short)1); w.Write((short)32);
                    w.Write(pngs[i].Length); w.Write(offset);
                    offset += pngs[i].Length;
                }
                foreach (var p in pngs) w.Write(p);
            }
        }
    }

    static class Sound
    {
        static SoundPlayer player;

        public static void Play()
        {
            try
            {
                if (player == null)
                {
                    string media = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media");
                    foreach (string n in new[] { "Windows Notify Calendar.wav", "Alarm01.wav", "Windows Notify.wav" })
                    {
                        string p = Path.Combine(media, n);
                        if (File.Exists(p)) { player = new SoundPlayer(p); break; }
                    }
                }
                if (player != null) player.Play();
                else SystemSounds.Exclamation.Play();
            }
            catch { }
        }
    }
}
