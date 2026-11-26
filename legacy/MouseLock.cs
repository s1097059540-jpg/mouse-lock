// ============================================================
//  MouseLock —— 临时冻结鼠标（物理鼠标 / 触摸板 / 滚轮 / 侧键）
//  擦鼠标时指针不动、不会误点击；按 ESC 恢复。
//
//  用法：
//    MouseLock.exe                 锁定，ESC 直接退出
//    MouseLock.exe --password 1234 锁定，ESC 后要输密码 1234 才退出
//    MouseLock.exe --minutes 5     5 分钟后自动解锁退出
//    MouseLock.exe --silent        不显示提示条
//    参数可组合，例如： --password 1234 --minutes 10
//
//  编译：csc /target:winexe /out:MouseLock.exe MouseLock.cs
// ============================================================
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Media;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class Native
{
    public const int WH_KEYBOARD_LL = 13;
    public const int WH_MOUSE_LL = 14;
    public const int WM_KEYDOWN = 0x0100;
    public const int WM_SYSKEYDOWN = 0x0104;
    public const int VK_ESCAPE = 0x1B;

    public delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int x; public int y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct MSLLHOOKSTRUCT
    {
        public POINT pt;
        public uint mouseData;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int left, top, right, bottom; }

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
    public static extern IntPtr GetModuleHandle(string lpModuleName);

    [DllImport("user32.dll")]
    public static extern bool SetCursorPos(int X, int Y);

    [DllImport("user32.dll")]
    public static extern bool ClipCursor(ref RECT lpRect);

    [DllImport("user32.dll")]
    public static extern bool ClipCursor(IntPtr lpRect);

    [DllImport("user32.dll")]
    public static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}

static class Program
{
    public const int WM_UNLOCK_REQ = 0x0400 + 1;   // WM_APP + 1

    static IntPtr kbHook = IntPtr.Zero;
    static IntPtr msHook = IntPtr.Zero;
    static Native.HookProc kbProc;         // 必须托管持有，否则 GC 回收后钩子悄悄失效
    static Native.HookProc msProc;

    internal static bool unlocked = false;
    internal static bool paused = false;    // 密码框打开期间临时放行鼠标
    internal static Point anchor;
    internal static BadgeForm badge;
    internal static string password = null; // null = 不需要密码
    internal static DateTime deadline = DateTime.MaxValue;
    internal static bool hasDeadline = false;
    internal static bool asking = false;
    internal static bool silent = false;
    internal static int heartbeat = 0;      // 界面线程活着的心跳，用于看门狗线程判断卡死

    [STAThread]
    static void Main(string[] args)
    {
        double minutes = 0;

        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            if (a == "--silent") silent = true;
            else if (a == "--password" && i + 1 < args.Length) { password = args[i + 1]; i++; }
            else if (a == "--minutes" && i + 1 < args.Length)
            {
                double.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out minutes);
                i++;
            }
        }

        if (minutes > 0) { deadline = DateTime.Now.AddMinutes(minutes); hasDeadline = true; }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        anchor = Cursor.Position;

        if (!InstallHooks())
        {
            MessageBox.Show("鼠标钩子没装上（可能被安全软件拦了）。\n这次没有锁定鼠标。",
                "MouseLock", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        ClipToPoint();
        AppDomain.CurrentDomain.ProcessExit += delegate { ReleaseClip(); RemoveHooks(); };

        badge = new BadgeForm();
        StartFailOpenWatchdog();
        Application.Run(badge);
        ReleaseClip();
        RemoveHooks();
    }

    // 救命线程：万一本程序界面线程卡死（钩子还在吞鼠标、但没人处理 ESC），
    // 4 秒内界面没有任何心跳就自动解锁并退出，绝不让用户彻底失去鼠标控制。
    static void StartFailOpenWatchdog()
    {
        System.Threading.Thread t = new System.Threading.Thread(delegate ()
        {
            int last = heartbeat;
            int still = 0;
            while (!unlocked)
            {
                System.Threading.Thread.Sleep(500);
                if (unlocked) return;
                int now = heartbeat;
                if (now == last) still++;
                else { still = 0; last = now; }
                if (still >= 8)   // 约 4 秒界面无响应
                {
                    unlocked = true;
                    ReleaseClip();
                    RemoveHooks();
                    try
                    {
                        if (badge != null && badge.IsHandleCreated && !badge.IsDisposed)
                            badge.BeginInvoke(new MethodInvoker(delegate { badge.Close(); }));
                    }
                    catch { }
                    Application.ExitThread();
                    return;
                }
            }
        });
        t.IsBackground = true;
        t.Start();
    }

    // ---------------- 钩子 ----------------

    static bool InstallHooks()
    {
        kbProc = KeyboardProc;
        msProc = MouseProc;
        IntPtr hMod = Native.GetModuleHandle(null);
        kbHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, kbProc, hMod, 0);
        msHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, msProc, hMod, 0);
        return kbHook != IntPtr.Zero && msHook != IntPtr.Zero;
    }

    static void RemoveHooks()
    {
        if (kbHook != IntPtr.Zero) { Native.UnhookWindowsHookEx(kbHook); kbHook = IntPtr.Zero; }
        if (msHook != IntPtr.Zero) { Native.UnhookWindowsHookEx(msHook); msHook = IntPtr.Zero; }
    }

    // 把光标锁死在一个点：连 SetCursorPos / 远程控制都推不动
    internal static void ClipToPoint()
    {
        Native.RECT r = new Native.RECT();
        r.left = anchor.X; r.top = anchor.Y;
        r.right = anchor.X + 1; r.bottom = anchor.Y + 1;
        try { Native.ClipCursor(ref r); } catch { }
    }

    internal static void ReleaseClip()
    {
        try { Native.ClipCursor(IntPtr.Zero); } catch { }
    }

    // 鼠标钩子：锁定时吞掉所有鼠标消息
    static IntPtr MouseProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && !unlocked && !paused)
            return (IntPtr)1;
        return Native.CallNextHookEx(msHook, nCode, wParam, lParam);
    }

    // 键盘钩子：只截 ESC，其他键一律放行（Ctrl+Alt+Del 永远拦不住，这也是一条退路）
    static IntPtr KeyboardProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && !unlocked && !paused)
        {
            int msg = wParam.ToInt32();
            if (msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN)
            {
                int vk = Marshal.ReadInt32(lParam);
                if (vk == Native.VK_ESCAPE)
                {
                    // 关键：绝不在钩子回调里开模态窗口，否则消息泵被堵死，钩子会被系统摘掉。
                    // 只投递一条消息，立刻返回。
                    if (!asking)
                    {
                        asking = true;
                        if (badge != null && badge.IsHandleCreated)
                            Native.PostMessage(badge.Handle, WM_UNLOCK_REQ, IntPtr.Zero, IntPtr.Zero);
                        else
                            Quit();
                    }
                    return (IntPtr)1;   // 吞掉 ESC，免得前台程序顺手退出全屏之类
                }
            }
        }
        return Native.CallNextHookEx(kbHook, nCode, wParam, lParam);
    }

    // 由消息泵调用：ESC 请求解锁
    internal static void OnUnlockRequest()
    {
        if (unlocked) return;

        if (password == null) { Quit(); return; }

        paused = true;
        ReleaseClip();
        Cursor.Show();

        bool ok = PasswordDialog.Ask(badge, password);

        paused = false;
        asking = false;

        if (ok)
        {
            Quit();
        }
        else
        {
            SetAnchorToCurrent();
            ClipToPoint();
            SystemSounds.Hand.Play();
            badge.Flash();
            badge.RefocusByKeyboard();
        }
    }

    internal static void SetAnchorToCurrent()
    {
        anchor = Cursor.Position;
        Native.SetCursorPos(anchor.X, anchor.Y);
    }

    internal static void Quit()
    {
        if (unlocked) return;
        unlocked = true;
        ReleaseClip();
        RemoveHooks();
        Cursor.Show();
        if (badge != null && badge.IsHandleCreated && !badge.IsDisposed)
        {
            try { badge.BeginInvoke(new MethodInvoker(delegate { badge.Close(); })); } catch { }
        }
        Application.ExitThread();
    }
}

class BadgeForm : Form
{
    Timer tick;
    Timer watchdog;
    int flashLeft;

    public BadgeForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.FromArgb(10, 12, 20);
        DoubleBuffered = true;
        Text = "MouseLock";
        Cursor = Cursors.Default;
        Width = 588;
        Height = 148;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint, true);

        if (Program.silent)
        {
            Location = new Point(-4000, -4000);
            Opacity = 0.0;
        }
        else
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Left + (wa.Width - Width) / 2, wa.Top + 22);
            Opacity = 0.94;
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);

        tick = new Timer();
        tick.Interval = 60;
        tick.Tick += delegate
        {
            Program.heartbeat++;          // 给看门狗线程报活
            if (Program.hasDeadline && DateTime.Now >= Program.deadline) { Program.Quit(); return; }
            if (flashLeft > 0) { flashLeft--; Invalidate(); }
            else if (Program.hasDeadline) Invalidate();
        };
        tick.Start();

        // 备用逃生通道：Ctrl+Alt+Q 也能解锁（万一 ESC 那一路被别的软件抢了）
        Native.RegisterHotKey(Handle, 1, 0x0003 /*CTRL|ALT*/, 0x51 /*Q*/);

        if (Program.silent) return;

        // 兜底巡检：有些输入栈 / 远程工具直接改坐标，钩子看不到，这里发现偏了就拽回来
        watchdog = new Timer();
        watchdog.Interval = 20;
        watchdog.Tick += delegate
        {
            if (Program.unlocked || Program.paused) return;
            Program.ClipToPoint();      // 有些程序会重置裁剪区，定期重新上锁
            Point p = Cursor.Position;
            if (p.X != Program.anchor.X || p.Y != Program.anchor.Y)
                Native.SetCursorPos(Program.anchor.X, Program.anchor.Y);
        };
        watchdog.Start();
    }

    public void Flash() { flashLeft = 6; Invalidate(); }

    public void RefocusByKeyboard()
    {
        Activate();
        Native.SetCursorPos(Program.anchor.X, Program.anchor.Y);
        Program.ClipToPoint();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Program.WM_UNLOCK_REQ)
        {
            BeginInvoke(new MethodInvoker(Program.OnUnlockRequest));
            return;
        }
        if (m.Msg == 0x0312 && m.WParam.ToInt32() == 1)   // WM_HOTKEY：Ctrl+Alt+Q
        {
            if (!Program.asking) { Program.asking = true; Program.OnUnlockRequest(); }
            return;
        }
        if (m.Msg == 0x0084)          // WM_NCHITTEST：整块提示条对鼠标透明
        {
            m.Result = (IntPtr)(-1);  // HTTRANSPARENT
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        try { Native.UnregisterHotKey(Handle, 1); } catch { }
        base.OnFormClosed(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (Program.silent) return;

        Color edge = flashLeft > 0 ? Color.FromArgb(240, 90, 90)
                                   : Color.FromArgb(110, 80, 170, 255);

        using (GraphicsPath path = Round(new Rectangle(1, 1, Width - 3, Height - 3), 18))
        using (SolidBrush bg = new SolidBrush(Color.FromArgb(19, 23, 35)))
        using (Pen border = new Pen(edge, 1.5f))
        {
            g.FillPath(bg, path);
            g.DrawPath(border, path);
        }

        using (SolidBrush glow = new SolidBrush(Color.FromArgb(38, 90, 170, 255)))
            g.FillEllipse(glow, 16, 28, 44, 44);
        using (SolidBrush dot = new SolidBrush(Color.FromArgb(95, 175, 255)))
            g.FillEllipse(dot, 23, 35, 30, 30);

        using (Font f1 = new Font("Microsoft YaHei UI", 14.5f, FontStyle.Bold))
        using (Font f2 = new Font("Microsoft YaHei UI", 9.5f))
        using (Font f3 = new Font("Microsoft YaHei UI", 8.5f))
        using (SolidBrush white = new SolidBrush(Color.FromArgb(242, 246, 255)))
        using (SolidBrush dim = new SolidBrush(Color.FromArgb(148, 166, 200)))
        using (SolidBrush accent = new SolidBrush(Color.FromArgb(92, 180, 255)))
        {
            g.DrawString("鼠标已锁定", f1, white, 72, 20);
            g.DrawString(Program.password == null ? "按 ESC 恢复鼠标并退出（备用：Ctrl+Alt+Q）"
                                                  : "按 ESC 输入密码退出（备用：Ctrl+Alt+Q）",
                f2, accent, 74, 62);
            g.DrawString("指针钉在原位 · 点击 / 滚轮 / 移动全部拦截", f3, dim, 74, 86);

            if (Program.hasDeadline)
            {
                TimeSpan left = Program.deadline - DateTime.Now;
                if (left.TotalSeconds < 0) left = TimeSpan.Zero;
                g.DrawString(string.Format("自动解锁倒计时  {0:00}:{1:00}",
                    (int)left.TotalMinutes, left.Seconds), f3, dim, 74, 108);
            }
            else
            {
                g.DrawString("现在是擦鼠标的好时机", f3, dim, 74, 108);
            }

            if (flashLeft > 0)
                g.DrawString("密码不对", f3, new SolidBrush(Color.FromArgb(240, 110, 110)), 500, 108);
        }

        base.OnPaint(e);
    }

    static GraphicsPath Round(Rectangle r, int radius)
    {
        GraphicsPath p = new GraphicsPath();
        int d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.X + r.Width - d, r.Y, d, d, 270, 90);
        p.AddArc(r.X + r.Width - d, r.Y + r.Height - d, d, d, 0, 90);
        p.AddArc(r.X, r.Y + r.Height - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!Program.unlocked && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; return; }
        base.OnFormClosing(e);
    }

    protected override bool ShowWithoutActivation { get { return false; } }
}

static class PasswordDialog
{
    public static bool Ask(IWin32Window owner, string expected)
    {
        using (Form dlg = new Form())
        {
            dlg.Text = "解锁鼠标";
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.StartPosition = FormStartPosition.CenterScreen;
            dlg.MinimizeBox = false;
            dlg.MaximizeBox = false;
            dlg.ShowInTaskbar = true;
            dlg.TopMost = true;
            dlg.ClientSize = new Size(326, 146);
            dlg.BackColor = Color.FromArgb(24, 28, 40);
            dlg.ForeColor = Color.White;

            Label lb = new Label();
            lb.Text = "输入密码解锁：";
            lb.AutoSize = true;
            lb.Location = new Point(18, 18);
            lb.ForeColor = Color.FromArgb(210, 220, 240);
            dlg.Controls.Add(lb);

            TextBox tb = new TextBox();
            tb.UseSystemPasswordChar = true;
            tb.Location = new Point(20, 48);
            tb.Width = 284;
            dlg.Controls.Add(tb);

            Button ok = new Button();
            ok.Text = "解锁";
            ok.DialogResult = DialogResult.OK;
            ok.Location = new Point(140, 96);
            ok.Width = 76;
            dlg.Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.DialogResult = DialogResult.Cancel;
            cancel.Location = new Point(228, 96);
            cancel.Width = 76;
            dlg.Controls.Add(cancel);

            dlg.AcceptButton = ok;
            dlg.CancelButton = cancel;
            dlg.ActiveControl = tb;
            dlg.Shown += delegate { tb.Focus(); };

            if (dlg.ShowDialog(owner) != DialogResult.OK) return false;
            return tb.Text == expected;
        }
    }
}
