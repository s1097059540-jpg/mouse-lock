// ============================================================
//  MouseLock 2.0 — MainForm.cs
//  控制面板：选模式、选时长、一键锁定
// ============================================================
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

class MainForm : LayeredForm
{
    // ---------- 布局常量 ----------
    const int PAD = 18;              // 窗口内留给投影的边距
    const int CARD_W = 560;
    const int CARD_H = 486;
    const float RADIUS = 22f;

    static readonly float CX = PAD + 30;                 // 内容左边
    static readonly float CW = CARD_W - 60;              // 内容宽度

    // ---------- 状态 ----------
    int hover = -1;
    LockMode mode = LockMode.Keyboard;
    int[] minutes = new int[] { 1, 3, 5, 10, 15, 30 };
    int minuteIdx = 2;                                    // 默认 5 分钟

    // 托盘快速锁定沿用面板里选好的时长
    public int SelectedSeconds { get { return Math.Min(1800, minutes[minuteIdx] * 60); } }
    string toast = "";
    Timer toastTimer;
    bool dragging;
    Point dragOffset;

    // ---------- 命中区 ----------
    Rectangle[] rMode = new Rectangle[3];
    Rectangle[] rChip = new Rectangle[6];
    Rectangle rStart;
    Rectangle rClose;
    RectangleF rHeader;

    public MainForm()
    {
        Text = "MouseLock";
        ClientSize = new Size(CARD_W + PAD * 2, CARD_H + PAD * 2);
        TopMost = false;

        Rectangle wa = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(wa.Left + (wa.Width - Width) / 2,
                             wa.Top + (wa.Height - Height) / 2 - 40);

        LoadSettings();
        BuildHitRects();
        BringToFrontNow();

        toastTimer = new Timer();
        toastTimer.Interval = 2600;
        toastTimer.Tick += delegate { toast = ""; toastTimer.Stop(); Render(); };

        Engine.Unlocked += OnEngineUnlocked;
    }

    void BuildHitRects()
    {
        float y;

        // 关闭按钮
        rClose = new Rectangle((int)(PAD + CARD_W - 26 - 22), PAD + 20, 26, 26);

        // 模式卡片
        y = PAD + 138;
        float gap = 12;
        float w = (CW - gap * 2) / 3f;
        for (int i = 0; i < 3; i++)
        {
            rMode[i] = new Rectangle((int)(CX + i * (w + gap)), (int)y, (int)w, 96);
        }

        // 时长 chip
        y = PAD + 278;
        float cgap = 8;
        float cw = (CW - cgap * 5) / 6f;
        for (int i = 0; i < 6; i++)
        {
            rChip[i] = new Rectangle((int)(CX + i * (cw + cgap)), (int)y, (int)cw, 38);
        }

        // 开始按钮
        rStart = new Rectangle((int)CX, (int)(PAD + 342), (int)CW, 54);

        rHeader = new RectangleF(PAD, PAD, CARD_W, 110);
    }

    // 把面板稳定地提到最前：分层窗口用 SetWindowPos 才可靠
    public void BringToFrontNow()
    {
        try
        {
            Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0,
                0x0001 | 0x0002);            // SWP_NOSIZE | SWP_NOMOVE
            Native.SetForegroundWindow(Handle);
            Native.SetWindowPos(Handle, new IntPtr(-2), 0, 0, 0, 0,
                0x0001 | 0x0002);            // 再降到 NOTOPMOST，不长期压住别的程序
        }
        catch { }
    }

    // ============================================================
    //  绘制
    // ============================================================
    protected override void RenderContent(Graphics g, int w, int h)
    {
        RectangleF card = new RectangleF(PAD, PAD, CARD_W, CARD_H);

        // 投影
        using (GraphicsPath sp = Theme.Round(
            new RectangleF(card.X, card.Y + 6, card.Width, card.Height), RADIUS))
            Theme.Shadow(g, sp, 14, 150);

        // 卡片底
        using (GraphicsPath cp = Theme.Round(card, RADIUS))
        {
            using (LinearGradientBrush b = new LinearGradientBrush(card,
                Color.FromArgb(255, 24, 27, 38), Color.FromArgb(255, 15, 17, 25), 90f))
                g.FillPath(b, cp);
            using (Pen p = new Pen(Color.FromArgb(255, 42, 47, 65), 1.2f))
                g.DrawPath(p, cp);
        }

        DrawHeader(g);
        DrawSectionLabel(g, "锁定模式", PAD + 120);
        DrawModeCards(g);
        DrawSectionLabel(g, "保底倒计时 · 到点自动解锁（最长 30 分钟）", PAD + 260);
        DrawChips(g);
        DrawStartButton(g);
        DrawFooter(g);
    }

    void DrawHeader(Graphics g)
    {
        float ix = CX, iy = PAD + 46, isz = 44;

        // 图标底座
        RectangleF irect = new RectangleF(ix, iy, isz, isz);
        using (GraphicsPath ip = Theme.Round(irect, 12))
        using (LinearGradientBrush b = new LinearGradientBrush(
            new PointF(irect.Left, irect.Top), new PointF(irect.Right, irect.Bottom),
            Theme.Accent, Theme.Accent2))
        {
            g.FillPath(b, ip);
        }
        // 内置鼠标图标
        Theme.IconMouse(g, new RectangleF(ix + 12, iy + 9, 20, 26),
            Color.FromArgb(235, 255, 255, 255), 1.7f);

        // 标题
        RectangleF rTitle = new RectangleF(ix + isz + 16, iy + 2, 320, 30);
        using (LinearGradientBrush b = new LinearGradientBrush(
            new RectangleF(rTitle.X, rTitle.Y, 180, 30),
            Color.FromArgb(255, 245, 248, 255), Color.FromArgb(255, 190, 200, 235), 0f))
            g.DrawString("MouseLock", Theme.Bold(19f), b, rTitle.X, rTitle.Y);

        Theme.Text(g, "锁定输入 · 安心清洁你的键鼠", Theme.Reg(9.5f),
            Theme.TextSub, ix + isz + 17, iy + 27);

        // 关闭
        bool hov = hover == 100;
        using (GraphicsPath cp = Theme.Round(rClose, 8))
        using (SolidBrush b = new SolidBrush(hov ? Color.FromArgb(255, 52, 40, 46)
                                                 : Color.FromArgb(0, 0, 0, 0)))
            g.FillPath(b, cp);
        Color xc = hov ? Theme.Danger : Color.FromArgb(255, 96, 106, 128);
        using (Pen p = new Pen(xc, 1.7f))
        {
            p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
            float mx = rClose.X + rClose.Width / 2f, my = rClose.Y + rClose.Height / 2f;
            g.DrawLine(p, mx - 4.5f, my - 4.5f, mx + 4.5f, my + 4.5f);
            g.DrawLine(p, mx + 4.5f, my - 4.5f, mx - 4.5f, my + 4.5f);
        }

        // 分隔线
        Theme.Hair(g, CX, PAD + 112, CX + CW, PAD + 112, Theme.LineSoft, 1f);
    }

    void DrawSectionLabel(Graphics g, string s, float y)
    {
        Theme.Text(g, s, Theme.Reg(8.8f), Theme.TextFaint, CX, y);
    }

    void DrawModeCards(Graphics g)
    {
        string[] names = new string[] { "鼠标锁定", "键盘锁定", "键鼠双锁" };
        string[] descs = new string[] { "指针钉死 · 防误点", "按键无效 · 防误触", "全部禁用 · 清整桌" };
        LockMode[] modes = new LockMode[] { LockMode.Mouse, LockMode.Keyboard, LockMode.Both };

        for (int i = 0; i < 3; i++)
        {
            Rectangle r = rMode[i];
            bool sel = mode == modes[i];
            bool hov = hover == i;

            Color bg = sel ? Color.FromArgb(46, 91, 140, 255)
                           : (hov ? Theme.BgPanelHot : Theme.BgPanel);

            using (GraphicsPath p = Theme.Round(r, 14))
            {
                if (sel)
                {
                    using (LinearGradientBrush b = new LinearGradientBrush(
                        new RectangleF(r.X, r.Y, r.Width, r.Height),
                        Color.FromArgb(58, 91, 140, 255), Color.FromArgb(34, 167, 139, 250), 90f))
                        g.FillPath(b, p);
                    using (Pen pen = new Pen(Theme.Accent, 1.6f))
                        g.DrawPath(pen, p);
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, p);
                    using (Pen pen = new Pen(hov ? Color.FromArgb(255, 58, 66, 90) : Theme.LineSoft, 1f))
                        g.DrawPath(pen, p);
                }
            }

            Color iconC = sel ? Theme.Accent : Color.FromArgb(255, 152, 164, 190);
            if (i == 0) Theme.IconMouse(g, new RectangleF(r.X + 14, r.Y + 13, 19, 24), iconC, 1.6f);
            if (i == 1) Theme.IconKeyboard(g, new RectangleF(r.X + 14, r.Y + 16, 23, 19), iconC, 1.6f);
            if (i == 2) Theme.IconLock(g, new RectangleF(r.X + 14, r.Y + 13, 21, 23), iconC, 1.6f);

            // 选中标记
            if (sel)
            {
                RectangleF dot = new RectangleF(r.Right - 25, r.Y + 13, 12, 12);
                using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, dot);
                Theme.IconCheck(g, new RectangleF(dot.X + 1.4f, dot.Y + 1.4f, 9.2f, 9.2f),
                    Color.White, 1.5f);
            }

            Theme.Text(g, names[i], Theme.Bold(12f), sel ? Theme.TextMain : Color.FromArgb(255, 208, 216, 234),
                r.X + 14, r.Y + 45);
            Theme.Text(g, descs[i], Theme.Reg(8.4f), sel ? Color.FromArgb(255, 170, 188, 242) : Theme.TextFaint,
                r.X + 14, r.Y + 69);
        }
    }

    void DrawChips(Graphics g)
    {
        for (int i = 0; i < 6; i++)
        {
            Rectangle r = rChip[i];
            bool sel = i == minuteIdx;
            bool hov = hover == 10 + i;

            using (GraphicsPath p = Theme.Round(r, 10))
            {
                if (sel)
                {
                    using (LinearGradientBrush b = new LinearGradientBrush(
                        new RectangleF(r.X, r.Y, r.Width, r.Height),
                        Color.FromArgb(255, 91, 140, 255), Color.FromArgb(255, 139, 120, 250), 0f))
                        g.FillPath(b, p);
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(hov ? Theme.BgPanelHot : Theme.BgInput))
                        g.FillPath(b, p);
                    using (Pen pen = new Pen(hov ? Color.FromArgb(255, 60, 68, 92) : Theme.LineSoft, 1f))
                        g.DrawPath(pen, p);
                }
            }

            string t = minutes[i] == 30 ? "30 分" : minutes[i] + " 分";
            Theme.Text(g, t, sel ? Theme.Bold(10.2f) : Theme.Reg(10f),
                sel ? Color.White : Color.FromArgb(255, 156, 168, 192),
                new RectangleF(r.X, r.Y, r.Width, r.Height),
                StringAlignment.Center, StringAlignment.Center);
        }
    }

    void DrawStartButton(Graphics g)
    {
        Rectangle r = rStart;
        bool hov = hover == 50;

        if (hov)
            using (GraphicsPath gp = Theme.Round(
                new RectangleF(r.X, r.Y + 3, r.Width, r.Height), 14))
                Theme.Glow(g, gp, Theme.Accent, 8, 90);

        using (GraphicsPath p = Theme.Round(r, 14))
        using (LinearGradientBrush b = new LinearGradientBrush(
            new RectangleF(r.X, r.Y, r.Width, r.Height),
            hov ? Color.FromArgb(255, 108, 154, 255) : Color.FromArgb(255, 91, 140, 255),
            hov ? Color.FromArgb(255, 178, 152, 255) : Color.FromArgb(255, 152, 128, 250), 0f))
        {
            g.FillPath(b, p);
            using (Pen pen = new Pen(Color.FromArgb(70, 255, 255, 255), 1f))
                g.DrawPath(pen, p);
        }

        string label = "开始 " + (mode == LockMode.Mouse ? "锁定鼠标"
                              : mode == LockMode.Keyboard ? "锁定键盘" : "双锁");
        Theme.Text(g, label, Theme.Bold(13.2f), Color.White,
            new RectangleF(r.X, r.Y - 1, r.Width, r.Height),
            StringAlignment.Center, StringAlignment.Center);

        // 底部一行小字：把时长提示挪出按钮，避免和主文案挤在一起
        Theme.Text(g, "保底 " + minutes[minuteIdx] + " 分钟自动解锁 · 可随时提前解除",
            Theme.Reg(8.4f), Color.FromArgb(150, 220, 230, 250),
            new RectangleF(CX, r.Bottom + 14, CW, 18),
            StringAlignment.Center, StringAlignment.Center);
    }

    void DrawFooter(Graphics g)
    {
        string s = toast.Length > 0 ? toast : "锁定期间 Ctrl+Alt+Del 始终可用，是最后一条退路";
        Color c = toast.Length > 0 ? Theme.Mint : Theme.TextFaint;
        Theme.Text(g, s, Theme.Reg(8.6f), c,
            new RectangleF(CX, PAD + 440, CW, 20),
            StringAlignment.Center, StringAlignment.Center);
    }

    // ============================================================
    //  交互
    // ============================================================
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (dragging)
        {
            Point sp = PointToScreen(e.Location);
            Location = new Point(sp.X - dragOffset.X, sp.Y - dragOffset.Y);
            Render();
            return;
        }

        int h = HitTest(e.Location);
        if (h != hover) { hover = h; Render(); }

        Cursor = (h >= 0) ? Cursors.Hand : Cursors.Default;
    }

    int HitTest(Point p)
    {
        if (rClose.Contains(p)) return 100;
        for (int i = 0; i < 3; i++) if (rMode[i].Contains(p)) return i;
        for (int i = 0; i < 6; i++) if (rChip[i].Contains(p)) return 10 + i;
        if (rStart.Contains(p)) return 50;
        if (rHeader.Contains(p)) return 200;
        return -1;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);

        if (e.Button != MouseButtons.Left) return;

        int h = HitTest(e.Location);

        if (h >= 0 && h < 3)
        {
            mode = h == 0 ? LockMode.Mouse : h == 1 ? LockMode.Keyboard : LockMode.Both;
            SaveSettings();
            Render();
            return;
        }
        if (h >= 10 && h < 16) { minuteIdx = h - 10; SaveSettings(); Render(); return; }
        if (h == 50) { StartLock(); return; }
        if (h == 100) { HideToTray(); return; }

        // 空白处 / 标题区 → 拖动窗口
        dragging = true;
        Point sp = PointToScreen(e.Location);
        dragOffset = new Point(sp.X - Left, sp.Y - Top);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        dragging = false;
    }

    // ============================================================
    //  锁定
    // ============================================================
    void StartLock()
    {
        int secs = minutes[minuteIdx] * 60;
        if (secs > 1800) secs = 1800;

        Engine.Host = this;
        if (!Engine.Lock(mode, secs))
        {
            Engine.Host = null;
            toast = "钩子安装失败，可能被安全软件拦截";
            toastTimer.Start();
            Render();
            return;
        }

        Hide();

        LockOverlay.Show(mode);
    }

    void OnEngineUnlocked(string reason)
    {
        try { LockOverlay.HideNow(); } catch { }

        Show();
        Activate();
        TopMost = true;
        TopMost = false;
        Render();

        toast = reason == "timeout" ? "保底时间到，已自动解锁"
              : reason == "watchdog" ? "程序异常，已安全放行"
              : "已解锁，恢复输入";
        toastTimer.Start();
        Render();
    }

    // 点 X 收到托盘，不退出程序——否则"常驻"就没意义了
    void HideToTray()
    {
        SaveSettings();
        Hide();
        if (Program.Tray != null)
        {
            try
            {
                Program.Tray.ShowBalloonTip(1800, "MouseLock",
                    "已最小化到托盘 · 双击图标可再次打开", ToolTipIcon.None);
            }
            catch { }
        }
    }

    // ============================================================
    //  配置持久化
    // ============================================================
    string SettingsPath
    {
        get { return System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.ini"); }
    }

    void LoadSettings()
    {
        try
        {
            if (!System.IO.File.Exists(SettingsPath)) return;
            string[] lines = System.IO.File.ReadAllLines(SettingsPath);
            foreach (string line in lines)
            {
                int eq = line.IndexOf('=');
                if (eq < 0) continue;
                string k = line.Substring(0, eq).Trim();
                string v = line.Substring(eq + 1).Trim();
                if (k == "mode")
                {
                    int m;
                    if (int.TryParse(v, out m) && m >= 1 && m <= 3) mode = (LockMode)m;
                }
                else if (k == "minuteIndex")
                {
                    int mi;
                    if (int.TryParse(v, out mi) && mi >= 0 && mi < 6) minuteIdx = mi;
                }
            }
        }
        catch { }
    }

    void SaveSettings()
    {
        try
        {
            System.IO.File.WriteAllText(SettingsPath,
                "mode=" + (int)mode + "\r\nminuteIndex=" + minuteIdx + "\r\n");
        }
        catch { }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        SaveSettings();
        base.OnFormClosing(e);
    }
}
