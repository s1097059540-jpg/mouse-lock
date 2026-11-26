// ============================================================
//  MouseLock 2.0 — Program.cs
//  程序入口：单实例、托盘常驻、控制面板
// ============================================================
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Threading;
using System.Windows.Forms;

static class Program
{
    public static NotifyIcon Tray;
    public static MainForm Panel;
    static Mutex single;
    static EventWaitHandle wakeEvent;
    static RegisteredWaitHandle wakeReg;

    [STAThread]
    static void Main(string[] args)
    {
        bool created;
        single = new Mutex(true, "MouseLock_2_SingleInstance_9f2c", out created);

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        try { Native.SetProcessDPIAware(); } catch { }

        // 已经在跑了：通知它把面板叫出来，然后自己退出
        if (!created)
        {
            SingleInstance.SignalExisting();
            return;
        }

        BuildTray();

        Panel = new MainForm();
        Panel.Show();
        Panel.Render();

        StartWakeListener();

        Application.Run();

        StopWakeListener();
        if (Tray != null) { Tray.Visible = false; Tray.Dispose(); }
        GC.KeepAlive(single);
    }

    // 命名事件：第二个实例一 Signal，这边就把面板唤起来。
    // 比找 MainWindowHandle 可靠——分层窗口没有标题栏，那个句柄常常是 0。
    static void StartWakeListener()
    {
        try
        {
            wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset,
                "MouseLock_2_Wake_9f2c");
            wakeReg = ThreadPool.RegisterWaitForSingleObject(wakeEvent,
                delegate
                {
                    try
                    {
                        if (Panel == null || Panel.IsDisposed) return;
                        Panel.BeginInvoke(new MethodInvoker(delegate { RestoreMain(); }));
                    }
                    catch { }
                },
                null, Timeout.Infinite, false);
        }
        catch { }
    }

    static void StopWakeListener()
    {
        try { if (wakeReg != null) wakeReg.Unregister(null); } catch { }
        try { if (wakeEvent != null) wakeEvent.Close(); } catch { }
    }

    // ---------------- 托盘 ----------------
    static void BuildTray()
    {
        Tray = new NotifyIcon();
        Tray.Icon = MakeIcon();
        Tray.Text = "MouseLock · 键鼠锁定";
        Tray.Visible = true;

        ContextMenuStrip menu = new ContextMenuStrip();
        menu.Renderer = new DarkMenu();
        menu.Font = new Font("Microsoft YaHei UI", 9f);
        menu.BackColor = Color.FromArgb(28, 32, 44);
        menu.ForeColor = Color.FromArgb(232, 238, 250);
        menu.ShowImageMargin = false;

        menu.Items.Add(Item("打开控制面板", delegate { RestoreMain(); }));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Item("鼠标锁定", delegate { QuickLock(LockMode.Mouse); }));
        menu.Items.Add(Item("键盘锁定", delegate { QuickLock(LockMode.Keyboard); }));
        menu.Items.Add(Item("键鼠双锁", delegate { QuickLock(LockMode.Both); }));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Item("开机自动启动", delegate { ToggleStartup(); }));
        menu.Items.Add(Item("打开程序所在文件夹", delegate
        {
            try
            {
                System.Diagnostics.Process.Start("explorer.exe",
                    System.IO.Path.GetDirectoryName(
                        System.Reflection.Assembly.GetExecutingAssembly().Location));
            }
            catch { }
        }));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Item("退出", delegate
        {
            if (Engine.Active) Engine.Unlock("exit");
            Application.Exit();
        }));

        Tray.ContextMenuStrip = menu;
        Tray.DoubleClick += delegate { RestoreMain(); };
    }

    static ToolStripMenuItem Item(string text, EventHandler h)
    {
        ToolStripMenuItem it = new ToolStripMenuItem(text);
        it.Click += h;
        it.ForeColor = Color.FromArgb(232, 238, 250);
        return it;
    }

    public static void RestoreMain()
    {
        if (Panel == null) return;
        if (Engine.Active) return;      // 锁定期间不弹面板

        Panel.Show();
        Panel.Render();
        Panel.BringToFrontNow();
    }

    // 托盘快速锁定：用当前面板里选好的时长
    static void QuickLock(LockMode mode)
    {
        if (Engine.Active) return;
        if (Panel == null) return;

        int secs = Panel.SelectedSeconds;
        Engine.Host = Panel;
        if (!Engine.Lock(mode, secs)) { Engine.Host = null; return; }

        Panel.Hide();
        LockOverlay.Show(mode);
    }

    // ---------------- 开机启动 ----------------
    public static string StartupLnk
    {
        get
        {
            return System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Startup),
                "MouseLock.lnk");
        }
    }

    static void ToggleStartup()
    {
        try
        {
            if (System.IO.File.Exists(StartupLnk))
            {
                System.IO.File.Delete(StartupLnk);
                Tray.ShowBalloonTip(2200, "MouseLock", "已关闭开机自动启动", ToolTipIcon.Info);
            }
            else
            {
                string exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
                MakeShortcut(StartupLnk, exe, "");
                Tray.ShowBalloonTip(2200, "MouseLock",
                    "已设为开机自动启动（启动后静默驻留托盘）", ToolTipIcon.Info);
            }
        }
        catch (Exception ex)
        {
            Tray.ShowBalloonTip(3000, "MouseLock", "设置失败：" + ex.Message, ToolTipIcon.Warning);
        }
    }

    // 用 WScript.Shell 创建 .lnk，不引入额外依赖
    public static void MakeShortcut(string lnkPath, string target, string arguments)
    {
        Type t = Type.GetTypeFromProgID("WScript.Shell");
        object shell = Activator.CreateInstance(t);
        object sc = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod,
            null, shell, new object[] { lnkPath });
        Type st = sc.GetType();

        st.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, sc,
            new object[] { target });
        st.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, sc,
            new object[] { System.IO.Path.GetDirectoryName(target) });
        st.InvokeMember("IconLocation", System.Reflection.BindingFlags.SetProperty, null, sc,
            new object[] { target + ",0" });
        st.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, sc,
            new object[] { "MouseLock · 键鼠锁定清洁工具" });
        if (!string.IsNullOrEmpty(arguments))
            st.InvokeMember("Arguments", System.Reflection.BindingFlags.SetProperty, null, sc,
                new object[] { arguments });

        st.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, sc, null);
        System.Runtime.InteropServices.Marshal.ReleaseComObject(sc);
        System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
    }

    // ---------------- 托盘图标：矢量绘制 ----------------
    static Icon MakeIcon()
    {
        using (Bitmap bmp = new Bitmap(32, 32))
        {
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.Clear(Color.Transparent);

                RectangleF r = new RectangleF(2, 2, 28, 28);
                using (GraphicsPath p = Theme.Round(r, 8f))
                using (LinearGradientBrush b = new LinearGradientBrush(
                    new PointF(r.Left, r.Top), new PointF(r.Right, r.Bottom),
                    Color.FromArgb(255, 91, 140, 255), Color.FromArgb(255, 167, 139, 250)))
                    g.FillPath(b, p);

                Theme.IconMouse(g, new RectangleF(11, 6, 10, 19),
                    Color.FromArgb(245, 255, 255, 255), 1.7f);
            }

            IntPtr h = bmp.GetHicon();
            using (Icon tmp = Icon.FromHandle(h))
                return (Icon)tmp.Clone();     // 复制一份，句柄随后释放
        }
    }
}

static class SingleInstance
{
    // 通知已运行的实例：把面板叫出来
    public static void SignalExisting()
    {
        try
        {
            EventWaitHandle e;
            if (EventWaitHandle.TryOpenExisting("MouseLock_2_Wake_9f2c", out e))
            {
                using (e) { e.Set(); }
                return;
            }
        }
        catch { }

        // 事件不存在（极少见）：退回到找窗口
        try
        {
            System.Diagnostics.Process[] ps = System.Diagnostics.Process.GetProcessesByName(
                System.IO.Path.GetFileNameWithoutExtension(
                    System.Reflection.Assembly.GetExecutingAssembly().Location));

            foreach (System.Diagnostics.Process p in ps)
            {
                IntPtr hwnd = p.MainWindowHandle;
                if (hwnd != IntPtr.Zero)
                {
                    Native.ShowWindow(hwnd, 9);
                    Native.SetForegroundWindow(hwnd);
                    return;
                }
            }
        }
        catch { }
    }
}

// 深色右键菜单渲染
class DarkMenu : ToolStripProfessionalRenderer
{
    public DarkMenu() : base(new DarkColors()) { }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Selected ? Color.White : Color.FromArgb(226, 232, 246);
        base.OnRenderItemText(e);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using (Pen p = new Pen(Color.FromArgb(52, 58, 80)))
            e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
    }
}

class DarkColors : ProfessionalColorTable
{
    public override Color MenuItemSelected { get { return Color.FromArgb(48, 62, 96); } }
    public override Color MenuItemSelectedGradientBegin { get { return Color.FromArgb(48, 62, 96); } }
    public override Color MenuItemSelectedGradientEnd { get { return Color.FromArgb(48, 62, 96); } }
    public override Color MenuItemBorder { get { return Color.FromArgb(48, 62, 96); } }
    public override Color MenuBorder { get { return Color.FromArgb(52, 58, 80); } }
    public override Color ToolStripDropDownBackground { get { return Color.FromArgb(28, 32, 44); } }
    public override Color ImageMarginGradientBegin { get { return Color.FromArgb(28, 32, 44); } }
    public override Color ImageMarginGradientMiddle { get { return Color.FromArgb(28, 32, 44); } }
    public override Color ImageMarginGradientEnd { get { return Color.FromArgb(28, 32, 44); } }
    public override Color SeparatorDark { get { return Color.FromArgb(44, 50, 68); } }
    public override Color SeparatorLight { get { return Color.FromArgb(44, 50, 68); } }
}
