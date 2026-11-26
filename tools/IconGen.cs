// 生成多尺寸 .ico（16/20/24/32/40/48/64/128/256），供 EXE 与快捷方式使用
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;

class IconGen
{
    static void Main(string[] args)
    {
        string outPath = args[0];
        int[] sizes = new int[] { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
        List<byte[]> pngs = new List<byte[]>();

        foreach (int s in sizes)
        {
            using (Bitmap bmp = Render(s))
            using (MemoryStream ms = new MemoryStream())
            {
                bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                pngs.Add(ms.ToArray());
            }
        }

        using (FileStream fs = new FileStream(outPath, FileMode.Create))
        using (BinaryWriter w = new BinaryWriter(fs))
        {
            w.Write((ushort)0);        // reserved
            w.Write((ushort)1);        // type = icon
            w.Write((ushort)sizes.Length);

            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                int s = sizes[i];
                w.Write((byte)(s >= 256 ? 0 : s));   // width
                w.Write((byte)(s >= 256 ? 0 : s));   // height
                w.Write((byte)0);                    // palette
                w.Write((byte)0);                    // reserved
                w.Write((ushort)1);                  // planes
                w.Write((ushort)32);                 // bpp
                w.Write((uint)pngs[i].Length);
                w.Write((uint)offset);
                offset += pngs[i].Length;
            }
            foreach (byte[] p in pngs) w.Write(p);
        }

        Console.WriteLine("icon written: " + outPath);
    }

    static GraphicsPath Round(RectangleF r, float rad)
    {
        float d = rad * 2f;
        GraphicsPath p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static Bitmap Render(int s)
    {
        Bitmap bmp = new Bitmap(s, s);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);

            float pad = Math.Max(0.5f, s * 0.035f);
            RectangleF r = new RectangleF(pad, pad, s - pad * 2, s - pad * 2);

            using (GraphicsPath p = Round(r, Math.Max(1.5f, s * 0.235f)))
            using (LinearGradientBrush b = new LinearGradientBrush(
                new PointF(r.Left, r.Top), new PointF(r.Right, r.Bottom),
                Color.FromArgb(91, 140, 255), Color.FromArgb(167, 139, 250)))
                g.FillPath(b, p);

            // 顶部高光，让圆角有体积感
            using (GraphicsPath p = Round(r, Math.Max(1.5f, s * 0.235f)))
            using (LinearGradientBrush b = new LinearGradientBrush(
                new RectangleF(r.X, r.Y, r.Width, r.Height * 0.55f),
                Color.FromArgb(56, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                g.FillPath(b, p);

            // 鼠标轮廓
            float mx = s * 0.335f, my = s * 0.175f;
            float mw = s * 0.33f, mh = s * 0.65f;
            float lw = Math.Max(1.0f, s * 0.058f);
            using (Pen pen = new Pen(Color.FromArgb(250, 255, 255, 255), lw))
            {
                pen.LineJoin = LineJoin.Round;
                GraphicsPath body = new GraphicsPath();
                // 上半部：半圆
                body.AddArc(mx, my, mw, mw, 180, 180);
                // 两侧直边
                body.AddLine(mx + mw, my + mw / 2f, mx + mw, my + mh - mw / 2f);
                // 下半部：半圆收口
                body.AddArc(mx, my + mh - mw, mw, mw, 0, 180);
                body.AddLine(mx, my + mh - mw / 2f, mx, my + mw / 2f);
                body.CloseFigure();
                g.DrawPath(pen, body);

                if (s >= 24)
                {
                    // 左右键分隔线 + 滚轮
                    g.DrawLine(pen, mx, my + mh * 0.44f, mx + mw, my + mh * 0.44f);
                    if (s >= 32)
                        g.DrawLine(pen, mx + mw / 2f, my + mh * 0.12f,
                                        mx + mw / 2f, my + mh * 0.31f);
                }
            }
        }
        return bmp;
    }
}
