// ============================================================
//  MouseLock 2.0 — Theme.cs
//  统一的视觉语言：配色、字体缓存、圆角路径、渐变与阴影
// ============================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

static class Theme
{
    // ---------------- 配色：深夜蓝紫 ----------------
    public static readonly Color BgDeep      = Color.FromArgb(255, 13, 15, 22);
    public static readonly Color BgCard      = Color.FromArgb(255, 20, 23, 33);
    public static readonly Color BgCardTop   = Color.FromArgb(255, 26, 30, 43);
    public static readonly Color BgPanel     = Color.FromArgb(255, 30, 34, 48);
    public static readonly Color BgPanelHot  = Color.FromArgb(255, 38, 44, 62);
    public static readonly Color BgInput     = Color.FromArgb(255, 17, 20, 29);

    public static readonly Color Line        = Color.FromArgb(255, 44, 49, 68);
    public static readonly Color LineSoft    = Color.FromArgb(255, 34, 38, 54);

    public static readonly Color TextMain    = Color.FromArgb(255, 238, 242, 250);
    public static readonly Color TextSub     = Color.FromArgb(255, 146, 158, 182);
    public static readonly Color TextFaint   = Color.FromArgb(255, 92, 102, 126);

    public static readonly Color Accent      = Color.FromArgb(255, 91, 140, 255);
    public static readonly Color Accent2     = Color.FromArgb(255, 167, 139, 250);
    public static readonly Color AccentGlow  = Color.FromArgb(80, 91, 140, 255);
    public static readonly Color Mint        = Color.FromArgb(255, 74, 222, 128);
    public static readonly Color Amber       = Color.FromArgb(255, 251, 191, 36);
    public static readonly Color Danger      = Color.FromArgb(255, 255, 107, 107);

    // ---------------- 字体缓存 ----------------
    static readonly Dictionary<string, Font> cache = new Dictionary<string, Font>();
    const string Family = "Microsoft YaHei UI";

    public static Font F(float size, FontStyle style)
    {
        string key = size.ToString("0.##") + "|" + (int)style;
        Font f;
        if (cache.TryGetValue(key, out f)) return f;
        try { f = new Font(Family, size, style, GraphicsUnit.Point); }
        catch { f = new Font(FontFamily.GenericSansSerif, size, style, GraphicsUnit.Point); }
        cache[key] = f;
        return f;
    }

    public static Font Bold(float s)   { return F(s, FontStyle.Bold); }
    public static Font Reg(float s)    { return F(s, FontStyle.Regular); }
    public static Font Semi(float s)   { return F(s, FontStyle.Bold); }

    static readonly Dictionary<string, Font> numCache = new Dictionary<string, Font>();
    // 等宽数字：倒计时不会因为位数变化而抖动
    public static Font Num(float size, FontStyle style)
    {
        string key = size.ToString("0.##") + "|" + (int)style;
        Font f;
        if (numCache.TryGetValue(key, out f)) return f;
        try { f = new Font("Consolas", size, style, GraphicsUnit.Point); }
        catch { f = new Font("Courier New", size, style, GraphicsUnit.Point); }
        numCache[key] = f;
        return f;
    }

    // ---------------- 图形工具 ----------------
    public static GraphicsPath Round(RectangleF r, float radius)
    {
        float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
        GraphicsPath p = new GraphicsPath();
        if (d <= 0.5f) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static GraphicsPath Round(Rectangle r, float radius)
    {
        return Round(new RectangleF(r.X, r.Y, r.Width, r.Height), radius);
    }

    // 只圆上面两个角（标题条用）
    public static GraphicsPath RoundTop(RectangleF r, float radius)
    {
        float d = radius * 2f;
        GraphicsPath p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddLine(r.Right, r.Bottom, r.X, r.Bottom);
        p.CloseFigure();
        return p;
    }

    public static Color Alpha(Color c, int a)
    {
        return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c.R, c.G, c.B);
    }

    public static Color Mix(Color a, Color b, double t)
    {
        t = Math.Max(0, Math.Min(1, t));
        return Color.FromArgb(
            (int)(a.A + (b.A - a.A) * t),
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));
    }

    // 主渐变：蓝 → 紫
    public static LinearGradientBrush AccentBrush(RectangleF r, float angle)
    {
        LinearGradientBrush b = new LinearGradientBrush(r, Accent, Accent2, angle);
        b.WrapMode = WrapMode.TileFlipXY;
        return b;
    }

    // 纵向面板渐变
    public static LinearGradientBrush PanelBrush(RectangleF r)
    {
        return new LinearGradientBrush(r, BgCardTop, BgCard, 90f);
    }

    public static void Text(Graphics g, string s, Font f, Color c, float x, float y)
    {
        using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, x, y);
    }

    public static void Text(Graphics g, string s, Font f, Color c, RectangleF r,
                            StringAlignment h, StringAlignment v)
    {
        using (StringFormat sf = new StringFormat())
        using (SolidBrush b = new SolidBrush(c))
        {
            sf.Alignment = h;
            sf.LineAlignment = v;
            sf.FormatFlags |= StringFormatFlags.NoWrap;
            sf.Trimming = StringTrimming.EllipsisCharacter;
            g.DrawString(s, f, b, r, sf);
        }
    }

    // 渐变文字
    public static void GradText(Graphics g, string s, Font f, RectangleF r, float angle)
    {
        using (LinearGradientBrush b = AccentBrush(r, angle))
            g.DrawString(s, f, b, r.X, r.Y);
    }

    public static void GradTextC(Graphics g, string s, Font f, RectangleF r, float angle)
    {
        using (StringFormat sf = new StringFormat())
        using (LinearGradientBrush b = AccentBrush(r, angle))
        {
            sf.Alignment = StringAlignment.Center;
            sf.LineAlignment = StringAlignment.Center;
            g.DrawString(s, f, b, r, sf);
        }
    }

    // 柔和投影（多层递减）
    public static void Shadow(Graphics g, GraphicsPath path, int blur, int alpha)
    {
        for (int i = blur; i >= 1; i--)
        {
            int a = (int)(alpha * (1.0 - (double)i / (blur + 1)) * 0.5);
            if (a <= 0) continue;
            using (Pen p = new Pen(Color.FromArgb(a, 0, 0, 0), i * 2f))
            using (GraphicsPath o = (GraphicsPath)path.Clone())
            {
                p.LineJoin = LineJoin.Round;
                g.DrawPath(p, o);
            }
        }
    }

    public static void Glow(Graphics g, GraphicsPath path, Color c, int blur, int alpha)
    {
        for (int i = blur; i >= 1; i--)
        {
            int a = (int)(alpha * (1.0 - (double)i / (blur + 1)));
            if (a <= 0) continue;
            using (Pen p = new Pen(Color.FromArgb(a, c.R, c.G, c.B), i * 1.6f))
            {
                p.LineJoin = LineJoin.Round;
                g.DrawPath(p, path);
            }
        }
    }

    public static void Hair(Graphics g, float x1, float y1, float x2, float y2, Color c, float w)
    {
        using (Pen p = new Pen(c, w)) g.DrawLine(p, x1, y1, x2, y2);
    }

    // 图标绘制：用纯几何路径，不依赖字体图标
    public static void IconMouse(Graphics g, RectangleF r, Color c, float w)
    {
        using (Pen p = new Pen(c, w)) { p.LineJoin = LineJoin.Round; }
        using (Pen p = new Pen(c, w))
        {
            p.LineJoin = LineJoin.Round;
            float rx = r.X + r.Width * 0.28f, rw = r.Width * 0.44f;
            float top = r.Y + r.Height * 0.06f, bot = r.Y + r.Height * 0.94f;
            GraphicsPath body = new GraphicsPath();
            body.AddArc(rx, top, rw, rw * 0.95f, 180, 180);
            body.AddArc(rx, bot - rw * 1.1f, rw, rw * 1.1f, 0, 180);
            body.CloseFigure();
            g.DrawPath(p, body);
            // 分隔线与滚轮
            g.DrawLine(p, rx, r.Y + r.Height * 0.42f, rx + rw, r.Y + r.Height * 0.42f);
            g.DrawLine(p, r.X + r.Width * 0.5f, r.Y + r.Height * 0.18f,
                          r.X + r.Width * 0.5f, r.Y + r.Height * 0.33f);
        }
    }

    public static void IconKeyboard(Graphics g, RectangleF r, Color c, float w)
    {
        using (Pen p = new Pen(c, w)) { p.LineJoin = LineJoin.Round; }
        using (Pen p = new Pen(c, w))
        {
            p.LineJoin = LineJoin.Round;
            RectangleF body = new RectangleF(r.X + r.Width * 0.03f, r.Y + r.Height * 0.2f,
                                             r.Width * 0.94f, r.Height * 0.6f);
            using (GraphicsPath path = Round(body, r.Height * 0.14f))
                g.DrawPath(p, path);

            // 两行键位：用短横线表示
            float dot = w * 1.15f;
            using (SolidBrush b = new SolidBrush(c))
            {
                for (int row = 0; row < 2; row++)
                {
                    float ky = body.Y + body.Height * (0.35f + row * 0.28f);
                    for (int i = 0; i < 4; i++)
                    {
                        float kx = body.X + body.Width * (0.17f + i * 0.22f);
                        g.FillEllipse(b, kx - dot / 2f, ky - dot / 2f, dot, dot);
                    }
                }
            }
        }
    }

    public static void IconClock(Graphics g, RectangleF r, Color c, float w)
    {
        using (Pen p = new Pen(c, w)) { p.LineJoin = LineJoin.Round; }
        using (Pen p = new Pen(c, w))
        {
            p.LineJoin = LineJoin.Round;
            g.DrawEllipse(p, r.X + w, r.Y + w, r.Width - w * 2, r.Height - w * 2);
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            g.DrawLine(p, cx, cy, cx, cy - r.Height * 0.26f);
            g.DrawLine(p, cx, cy, cx + r.Width * 0.2f, cy);
        }
    }

    public static void IconLock(Graphics g, RectangleF r, Color c, float w)
    {
        using (Pen p = new Pen(c, w)) { p.LineJoin = LineJoin.Round; }
        using (Pen p = new Pen(c, w))
        {
            p.LineJoin = LineJoin.Round;
            float bw = r.Width * 0.66f, bh = r.Height * 0.5f;
            float bx = r.X + (r.Width - bw) / 2f, by = r.Y + r.Height - bh - r.Height * 0.04f;
            using (GraphicsPath path = Round(new RectangleF(bx, by, bw, bh), r.Height * 0.12f))
                g.DrawPath(p, path);
            float sw = bw * 0.56f;
            g.DrawArc(p, r.X + (r.Width - sw) / 2f, r.Y + r.Height * 0.06f, sw, sw * 1.35f, 180, 180);
        }
    }

    public static void IconCheck(Graphics g, RectangleF r, Color c, float w)
    {
        using (Pen p = new Pen(c, w))
        {
            p.StartCap = LineCap.Round;
            p.EndCap = LineCap.Round;
            p.LineJoin = LineJoin.Round;
            GraphicsPath path = new GraphicsPath();
            path.AddLines(new PointF[] {
                new PointF(r.X + r.Width * 0.18f, r.Y + r.Height * 0.53f),
                new PointF(r.X + r.Width * 0.42f, r.Y + r.Height * 0.76f),
                new PointF(r.X + r.Width * 0.84f, r.Y + r.Height * 0.26f)
            });
            g.DrawPath(p, path);
        }
    }
}
