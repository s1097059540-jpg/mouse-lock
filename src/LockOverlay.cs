// ============================================================
//  MouseLock 2.0 — LockOverlay.cs
//  全屏锁定界面：遮罩层（渲染一次）+ 中央卡片（按需重绘）
// ============================================================
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// ---------------- 遮罩层 ----------------
class DimForm : LayeredForm
{
    public DimForm()
    {
        ShowInTaskbar = false;
        TopMost = true;
        Bounds = SystemInformation.VirtualScreen;
        Cursor = Cursors.Default;
    }

    protected override void RenderContent(Graphics g, int w, int h)
    {
        using (SolidBrush b = new SolidBrush(Color.FromArgb(234, 6, 8, 14)))
            g.FillRectangle(b, 0, 0, w, h);
    }

    // 吞掉遮罩上的所有点击，避免误触到背后的窗口
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0084) { m.Result = (IntPtr)1; return; }   // HTCLIENT
        base.WndProc(ref m);
    }
}

// ---------------- 中央卡片 ----------------
class CardForm : LayeredForm
{
    public const int PAD = 26;
    public const int CW = 500;
    public const int CH = 360;

    LockMode mode;
    Rectangle rBtn;
    bool btnHover, btnDown;
    int lastSec = -1, lastPct = -1;
    bool lastArm;
    Timer tick;

    public CardForm(LockMode m)
    {
        mode = m;
        ShowInTaskbar = false;
        TopMost = true;
        ClientSize = new Size(CW + PAD * 2, CH + PAD * 2);

        Rectangle wa = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(wa.Left + (wa.Width - Width) / 2,
                             wa.Top + (wa.Height - Height) / 2);

        rBtn = new Rectangle(PAD + 40, PAD + 214, CW - 80, 50);

        tick = new Timer();
        tick.Interval = 100;
        tick.Tick += delegate
        {
            Engine.BumpHeartbeat();      // 给看门狗报活：界面线程活着才会走到这里
            UpdateLive(false);
        };
        tick.Start();

        Engine.Changed += OnEngineChanged;
        UpdateLive(true);
    }

    void OnEngineChanged(object s, EventArgs e) { UpdateLive(true); }

    void UpdateLive(bool force)
    {
        if (!Engine.Active) return;
        int sec = Engine.RemainingSeconds;
        int pct = Engine.ArmDistance <= 0 ? 100
                : Math.Min(100, (int)(Engine.Armed * 100L / Engine.ArmDistance));
        bool arm = Engine.Armed >= Engine.ArmDistance;

        if (!force && sec == lastSec && pct == lastPct && arm == lastArm) return;
        lastSec = sec; lastPct = pct; lastArm = arm;
        Render();
    }

    // 解锁按钮的屏幕坐标（双锁模式下钩子只放行这块）
    public Rectangle ButtonScreenRect()
    {
        Rectangle r = rBtn;
        r.Offset(PointToScreen(Point.Empty));
        return r;
    }

    // ============================================================
    //  绘制
    // ============================================================
    protected override void RenderContent(Graphics g, int w, int h)
    {
        RectangleF card = new RectangleF(PAD, PAD, CW, CH);

        using (GraphicsPath sp = Theme.Round(
            new RectangleF(card.X, card.Y + 8, card.Width, card.Height), 26f))
            Theme.Shadow(g, sp, 18, 230);

        using (GraphicsPath cp = Theme.Round(card, 26f))
        {
            using (LinearGradientBrush b = new LinearGradientBrush(card,
                Color.FromArgb(255, 27, 31, 45), Color.FromArgb(255, 14, 16, 24), 90f))
                g.FillPath(b, cp);
            using (Pen p = new Pen(Color.FromArgb(255, 48, 54, 76), 1.2f))
                g.DrawPath(p, cp);
        }

        string title, sub;
        if (mode == LockMode.Mouse)
        {
            title = "鼠标已锁定";
            sub = "指针已钉在原位，擦鼠标不会误点";
        }
        else if (mode == LockMode.Keyboard)
        {
            title = "键盘已锁定";
            sub = "所有按键均已失效，可以放心擦拭键盘";
        }
        else
        {
            title = "键鼠已锁定";
            sub = "点击与按键均失效，适合整桌清洁";
        }

        DrawRing(g);
        DrawTitle(g, title, sub);
        DrawButton(g);
        DrawFooter(g);
    }

    void DrawRing(Graphics g)
    {
        float cx = PAD + CW / 2f;
        float cy = PAD + 92f;
        float rad = 45f;
        RectangleF ring = new RectangleF(cx - rad, cy - rad, rad * 2, rad * 2);

        // 底环
        using (Pen bg = new Pen(Color.FromArgb(255, 34, 40, 56), 6.5f))
            g.DrawEllipse(bg, ring);

        // 进度环：剩余时间越少，弧越短
        double prog = 1.0 - Engine.ElapsedFraction;
        float sweep = (float)(359.4 * prog);
        if (sweep > 0.6f)
        {
            using (Pen p = new Pen(Theme.Accent, 6.5f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                g.DrawArc(p, ring, -90f, sweep);
            }
        }

        // 环内倒计时：换行显示，数字居中
        int sec = Engine.RemainingSeconds;
        string t = string.Format("{0:00}:{1:00}", sec / 60, sec % 60);
        Theme.Text(g, t, Theme.Num(17f, FontStyle.Bold),
            Color.FromArgb(255, 234, 240, 255),
            new RectangleF(cx - rad, cy - 17, rad * 2, 34),
            StringAlignment.Center, StringAlignment.Center);
    }

    void DrawTitle(Graphics g, string title, string sub)
    {
        Theme.Text(g, title, Theme.Bold(16.5f), Theme.TextMain,
            new RectangleF(PAD, PAD + 150, CW, 26),
            StringAlignment.Center, StringAlignment.Center);

        Theme.Text(g, sub, Theme.Reg(9.4f), Theme.TextSub,
            new RectangleF(PAD, PAD + 176, CW, 22),
            StringAlignment.Center, StringAlignment.Center);
    }

    void DrawButton(Graphics g)
    {
        bool arm = Engine.Armed >= Engine.ArmDistance;
        bool clickable = (mode != LockMode.Mouse) && arm;
        int pct = Engine.ArmDistance <= 0 ? 100
                : Math.Min(100, (int)(Engine.Armed * 100L / Engine.ArmDistance));

        Rectangle r = rBtn;

        if (clickable)
        {
            using (GraphicsPath gp = Theme.Round(new RectangleF(r.X, r.Y + 3, r.Width, r.Height), 14f))
                Theme.Glow(g, gp, Theme.Accent, 10, btnDown ? 60 : 115);

            using (GraphicsPath p = Theme.Round(r, 14f))
            using (LinearGradientBrush b = new LinearGradientBrush(
                new RectangleF(r.X, r.Y, r.Width, r.Height),
                btnHover ? Color.FromArgb(255, 110, 156, 255) : Color.FromArgb(255, 91, 140, 255),
                btnHover ? Color.FromArgb(255, 180, 154, 255) : Color.FromArgb(255, 152, 128, 250), 0f))
            {
                g.FillPath(b, p);
                using (Pen pen = new Pen(Color.FromArgb(60, 255, 255, 255), 1f))
                    g.DrawPath(pen, p);
            }

            string label = mode == LockMode.Both ? "点击解除双锁" : "点击解除键盘锁";
            Theme.Text(g, label, Theme.Bold(12.8f), Color.White,
                new RectangleF(r.X, r.Y - 1, r.Width, r.Height),
                StringAlignment.Center, StringAlignment.Center);
            return;
        }

        // 未就绪态
        using (GraphicsPath p = Theme.Round(r, 14f))
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 23, 27, 39)))
                g.FillPath(b, p);
            using (Pen pen = new Pen(Theme.Line, 1.2f))
                g.DrawPath(pen, p);
        }

        if (mode == LockMode.Mouse)
        {
            Theme.Text(g, "按  ESC  解除鼠标锁", Theme.Bold(12f),
                Color.FromArgb(255, 208, 218, 242),
                new RectangleF(r.X, r.Y - 1, r.Width, r.Height),
                StringAlignment.Center, StringAlignment.Center);
        }
        else
        {
            if (pct > 1)
            {
                RectangleF track = new RectangleF(r.X + 2, r.Y + 2,
                    (r.Width - 4) * pct / 100f, r.Height - 4);
                using (GraphicsPath tp = Theme.Round(track, 12f))
                using (LinearGradientBrush b = new LinearGradientBrush(
                    new RectangleF(r.X, r.Y, r.Width, r.Height),
                    Color.FromArgb(190, 91, 140, 255), Color.FromArgb(190, 167, 139, 250), 0f))
                    g.FillPath(b, tp);
            }
            string label = "先移动鼠标解锁 · " + pct + "%";
            Theme.Text(g, label, Theme.Bold(12f), Color.FromArgb(255, 214, 224, 248),
                new RectangleF(r.X, r.Y - 1, r.Width, r.Height),
                StringAlignment.Center, StringAlignment.Center);
        }
    }

    void DrawFooter(Graphics g)
    {
        string s;
        if (mode == LockMode.Mouse) s = "保底 " + Fmt(Engine.TotalSeconds) + " 后自动解锁";
        else s = "移动鼠标后点击按钮解锁 · 保底 " + Fmt(Engine.TotalSeconds) + " 自动解除";

        Theme.Text(g, s, Theme.Reg(8.6f), Theme.TextFaint,
            new RectangleF(PAD, PAD + 282, CW, 18),
            StringAlignment.Center, StringAlignment.Center);

        Theme.Text(g, "Ctrl + Alt + Del 始终可用", Theme.Reg(8.2f), Color.FromArgb(255, 66, 74, 94),
            new RectangleF(PAD, PAD + 306, CW, 16),
            StringAlignment.Center, StringAlignment.Center);
    }

    static string Fmt(int secs)
    {
        if (secs % 60 == 0) return (secs / 60) + " 分钟";
        return string.Format("{0} 分 {1} 秒", secs / 60, secs % 60);
    }

    // ============================================================
    //  交互
    // ============================================================
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool h = mode != LockMode.Mouse
                 && Engine.Armed >= Engine.ArmDistance
                 && rBtn.Contains(e.Location);
        if (h != btnHover) { btnHover = h; Cursor = h ? Cursors.Hand : Cursors.Default; Render(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (mode == LockMode.Mouse) return;
        if (!rBtn.Contains(e.Location)) return;
        if (Engine.Armed < Engine.ArmDistance) return;

        btnDown = true;
        Render();
        Engine.RequestUnlock("button");
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!btnDown) return;
        btnDown = false;
        Render();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (Engine.Active && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; return; }
        base.OnFormClosing(e);
    }

    public void StopTick()
    {
        try { tick.Stop(); tick.Dispose(); } catch { }
        try { Engine.Changed -= OnEngineChanged; } catch { }
    }
}

// ---------------- 组合管理 ----------------
static class LockOverlay
{
    static DimForm dim;
    static CardForm card;

    public static void Show(LockMode mode)
    {
        HideNow();

        dim = new DimForm();
        dim.Show();
        dim.Render();

        card = new CardForm(mode);
        card.Show();
        card.Render();

        if (mode == LockMode.Both) Engine.SetUnlockRect(card.ButtonScreenRect());
        else Engine.ClearUnlockRect();

        // 让卡片拿到焦点，避免锁定时焦点还在后台程序里
        try
        {
            Native.SetForegroundWindow(card.Handle);
            card.Activate();
        }
        catch { }
    }

    public static void HideNow()
    {
        Engine.ClearUnlockRect();

        if (card != null)
        {
            try { card.StopTick(); card.Hide(); card.Dispose(); } catch { }
            card = null;
        }
        if (dim != null)
        {
            try { dim.Hide(); dim.Dispose(); } catch { }
            dim = null;
        }
    }
}
