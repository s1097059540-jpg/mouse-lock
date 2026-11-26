// ============================================================
//  MouseLock 2.0 — LayeredForm.cs
//  分层窗口基类：整窗口自绘到 ARGB 位图，再用 UpdateLayeredWindow 推屏
//  → 真圆角、真投影、真半透明，圆角外自动鼠标穿透
// ============================================================
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

abstract class LayeredForm : Form
{
    protected Bitmap canvas;
    protected Graphics g;

    protected LayeredForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Color.Black;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        DoubleBuffered = true;
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= 0x00080000;   // WS_EX_LAYERED
            return cp;
        }
    }

    protected override bool ShowWithoutActivation { get { return false; } }

    // 子类只需要实现这个，往 g 上画
    protected abstract void RenderContent(Graphics g, int w, int h);

    public void Render()
    {
        if (!IsHandleCreated || IsDisposed) return;
        int w = Width, h = Height;
        if (w <= 0 || h <= 0) return;

        if (canvas == null || canvas.Width != w || canvas.Height != h)
        {
            if (g != null) g.Dispose();
            if (canvas != null) canvas.Dispose();
            canvas = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            g = Graphics.FromImage(canvas);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.CompositingQuality = CompositingQuality.HighQuality;
        }

        g.Clear(Color.Transparent);
        try { RenderContent(g, w, h); } catch { }
        Push();
    }

    void Push()
    {
        IntPtr screenDc = Native.GetDC(IntPtr.Zero);
        IntPtr memDc = Native.CreateCompatibleDC(screenDc);

        Native.BITMAPINFOHEADER bi = new Native.BITMAPINFOHEADER();
        bi.biSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
        bi.biWidth = canvas.Width;
        bi.biHeight = -canvas.Height;   // 负数 = 自上而下
        bi.biPlanes = 1;
        bi.biBitCount = 32;
        bi.biCompression = 0;

        IntPtr bits;
        IntPtr hBmp = Native.CreateDIBSection(memDc, ref bi, 0, out bits, IntPtr.Zero, 0);

        BitmapData bd = canvas.LockBits(new Rectangle(0, 0, canvas.Width, canvas.Height),
            ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        for (int y = 0; y < canvas.Height; y++)
            Native.CopyMemory((IntPtr)((long)bits + y * canvas.Width * 4),
                              (IntPtr)((long)bd.Scan0 + y * bd.Stride),
                              (UIntPtr)(canvas.Width * 4));
        canvas.UnlockBits(bd);

        IntPtr old = Native.SelectObject(memDc, hBmp);

        Native.POINT dst = new Native.POINT();
        dst.x = Left; dst.y = Top;
        Native.SIZE size = new Native.SIZE();
        size.cx = canvas.Width; size.cy = canvas.Height;
        Native.POINT src = new Native.POINT();
        Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION();
        blend.BlendOp = 0;
        blend.BlendFlags = 0;
        blend.SourceConstantAlpha = 255;
        blend.AlphaFormat = 1;   // AC_SRC_ALPHA

        Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2);

        Native.SelectObject(memDc, old);
        Native.DeleteObject(hBmp);
        Native.DeleteDC(memDc);
        Native.ReleaseDC(IntPtr.Zero, screenDc);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (g != null) { g.Dispose(); g = null; }
            if (canvas != null) { canvas.Dispose(); canvas = null; }
        }
        base.Dispose(disposing);
    }
}
