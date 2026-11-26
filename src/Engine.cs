// ============================================================
//  MouseLock 2.0 — Engine.cs
//  锁定状态机：低级键鼠钩子、光标钉死、保底倒计时、看门狗逃生
// ============================================================
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

enum LockMode { None = 0, Mouse = 1, Keyboard = 2, Both = 3 }

static class Engine
{
    // ---------------- 状态 ----------------
    public static LockMode Mode = LockMode.None;
    public static DateTime Deadline = DateTime.MaxValue;
    public static int TotalSeconds = 600;
    public static Point Anchor = Point.Empty;
    public static bool Paused;
    public static int Armed;                  // 已累计的鼠标移动距离（逻辑像素）
    public const int ArmDistance = 140;       // 需要先移动这么远才允许点击解锁
    public static int LastSecond = -1;

    public static Form Host;
    public static event EventHandler Changed;
    public static event Action<string> Unlocked;

    // ---------------- 钩子 ----------------
    static IntPtr kbHook = IntPtr.Zero;
    static IntPtr msHook = IntPtr.Zero;
    static Native.HookProc kbProc;
    static Native.HookProc msProc;

    // ---------------- 线程 ----------------
    static Thread guardThread;
    static volatile bool guardRunning;
    static volatile int heartbeat;

    // ---------------- 解锁按钮命中区（屏幕坐标） ----------------
    static Rectangle unlockRect = Rectangle.Empty;
    static volatile bool hasUnlockRect;

    public static bool Active { get { return Mode != LockMode.None; } }

    public static int RemainingSeconds
    {
        get
        {
            double s = (Deadline - DateTime.Now).TotalSeconds;
            if (s < 0) s = 0;
            return (int)Math.Ceiling(s);
        }
    }

    public static double ElapsedFraction
    {
        get
        {
            if (TotalSeconds <= 0) return 1;
            double elapsed = TotalSeconds - (Deadline - DateTime.Now).TotalSeconds;
            double f = elapsed / TotalSeconds;
            return Math.Max(0, Math.Min(1, f));
        }
    }

    public static void BumpHeartbeat() { heartbeat++; }

    public static void SetUnlockRect(Rectangle r)
    {
        unlockRect = r;
        hasUnlockRect = r.Width > 2;
    }

    public static void ClearUnlockRect() { hasUnlockRect = false; }

    public static void RaiseChanged()
    {
        EventHandler h = Changed;
        if (h != null) { try { h(null, EventArgs.Empty); } catch { } }
    }

    // ============================================================
    //  开始锁定
    // ============================================================
    public static bool Lock(LockMode mode, int seconds)
    {
        if (Active) return false;
        if (seconds < 10) seconds = 10;
        if (seconds > 1800) seconds = 1800;   // 保底上限 30 分钟

        Mode = mode;
        TotalSeconds = seconds;
        Deadline = DateTime.Now.AddSeconds(seconds);
        Anchor = Native.CursorPoint();
        Armed = 0;
        Paused = false;
        LastSecond = -1;
        heartbeat = 0;

        kbProc = new Native.HookProc(KeyboardProc);
        msProc = new Native.HookProc(MouseProc);
        IntPtr hMod = Native.GetModuleHandle(null);
        kbHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, kbProc, hMod, 0);
        msHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, msProc, hMod, 0);

        if (kbHook == IntPtr.Zero || msHook == IntPtr.Zero)
        {
            RemoveHooks();
            Mode = LockMode.None;
            return false;
        }

        if (mode == LockMode.Mouse) ClipToPoint();

        StartGuard();
        return true;
    }

    // ============================================================
    //  解锁
    // ============================================================
    public static void RequestUnlock(string reason)
    {
        Form host = Host;
        if (host == null) { Unlock(reason); return; }
        try
        {
            if (host.IsHandleCreated)
                host.BeginInvoke(new MethodInvoker(delegate { Unlock(reason); }));
            else
                Unlock(reason);
        }
        catch { Unlock(reason); }
    }

    public static void Unlock(string reason)
    {
        if (!Active) return;
        Mode = LockMode.None;
        StopGuard();
        RemoveHooks();
        ReleaseClip();
        ClearUnlockRect();
        ClearStuckModifiers();
        Paused = false;

        Action<string> h = Unlocked;
        if (h != null) { try { h(reason); } catch { } }
    }

    // ============================================================
    //  钩子安装 / 卸载
    // ============================================================
    static void RemoveHooks()
    {
        if (kbHook != IntPtr.Zero)
        {
            try { Native.UnhookWindowsHookEx(kbHook); } catch { }
            kbHook = IntPtr.Zero;
        }
        if (msHook != IntPtr.Zero)
        {
            try { Native.UnhookWindowsHookEx(msHook); } catch { }
            msHook = IntPtr.Zero;
        }
    }

    // ============================================================
    //  鼠标钩子
    // ============================================================
    static IntPtr MouseProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0 || !Active || Paused)
            return Native.CallNextHookEx(msHook, nCode, wParam, lParam);

        int msg = wParam.ToInt32();

        // 鼠标锁定：全部吞掉，指针由 guard 线程钉死
        if (Mode == LockMode.Mouse) return (IntPtr)1;

        // 键盘锁定：鼠标完全正常，只是先累计移动量用于解锁
        if (Mode == LockMode.Keyboard)
        {
            if (msg == 0x0200) AccumulateMove(lParam);
            return Native.CallNextHookEx(msHook, nCode, wParam, lParam);
        }

        // 双锁：指针可动，所有点击/滚轮无效，只有解锁按钮放行
        if (msg == 0x0200) AccumulateMove(lParam);

        if (msg == Native.WM_LBUTTONDOWN || msg == Native.WM_LBUTTONUP)
        {
            Native.MSLLHOOKSTRUCT hs = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(
                lParam, typeof(Native.MSLLHOOKSTRUCT));
            if (hasUnlockRect && unlockRect.Contains(hs.pt.x, hs.pt.y))
                return Native.CallNextHookEx(msHook, nCode, wParam, lParam);
        }

        return (IntPtr)1;
    }

    static void AccumulateMove(IntPtr lParam)
    {
        if (Armed >= ArmDistance) return;
        Native.MSLLHOOKSTRUCT hs = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(
            lParam, typeof(Native.MSLLHOOKSTRUCT));
        int dx = hs.pt.x - lastPt.x;
        int dy = hs.pt.y - lastPt.y;
        lastPt = hs.pt;
        int d = Math.Abs(dx) + Math.Abs(dy);
        if (d > 300) d = 0;      // 光标被瞬间挪走，不算移动
        AddArmed(d);
    }

    // 统一累计入口：钩子与看守线程轮询都走这里
    static void AddArmed(int d)
    {
        if (d <= 0) return;
        int before = Armed;
        Armed += d;
        if (Armed > ArmDistance) Armed = ArmDistance;
        if (before < ArmDistance && Armed >= ArmDistance) RaiseChanged();
    }

    static Native.POINT lastPt;

    // ============================================================
    //  键盘钩子
    // ============================================================
    static IntPtr KeyboardProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0 || !Active || Paused)
            return Native.CallNextHookEx(kbHook, nCode, wParam, lParam);

        int msg = wParam.ToInt32();
        bool down = (msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN);

        // 鼠标锁定：键盘正常放行，只把 ESC 变成解锁键
        if (Mode == LockMode.Mouse)
        {
            if (down && Marshal.ReadInt32(lParam) == Native.VK_ESCAPE)
            {
                RequestUnlock("esc");
                return (IntPtr)1;
            }
            return Native.CallNextHookEx(kbHook, nCode, wParam, lParam);
        }

        // 键盘锁定 / 双锁：所有按键一律吞掉
        // （Ctrl+Alt+Del 属于系统安全序列，任何钩子都拦不住，是最后一条退路）
        return (IntPtr)1;
    }

    // ============================================================
    //  光标钉死 + 保底倒计时（独立线程）
    // ============================================================
    static void StartGuard()
    {
        if (guardRunning) return;
        guardRunning = true;
        Native.GetCursorPos(out lastPt);
        guardThread = new Thread(delegate ()
        {
            int still = 0;
            int lastBeat = heartbeat;
            Native.POINT lastPos;
            Native.GetCursorPos(out lastPos);

            while (guardRunning)
            {
                Thread.Sleep(25);
                if (!guardRunning) break;

                if (!Active) break;

                // 保底倒计时：时间到无条件解锁，不依赖界面线程是否还活着
                if (DateTime.Now >= Deadline)
                {
                    HardRelease("timeout");
                    break;
                }

                if (Mode == LockMode.Mouse && !Paused) ClipToPoint();

                // 轮询累计位移：钩子看不到的移动（远程工具 / 直接改坐标）也要算进去，
                // 这样"必须先移动鼠标"这条解锁条件是可靠的
                if (Mode != LockMode.Mouse && !Paused)
                {
                    Native.POINT now;
                    if (Native.GetCursorPos(out now))
                    {
                        int dx = now.x - lastPos.x;
                        int dy = now.y - lastPos.y;
                        if (dx != 0 || dy != 0)
                        {
                            int d = Math.Abs(dx) + Math.Abs(dy);
                            if (d <= 300) AddArmed(d);   // 跳过瞬移
                            lastPos = now;
                        }
                    }
                }

                // 看门狗：界面 5 秒没有心跳说明界面线程卡死，立刻放行
                int nowBeat = heartbeat;
                if (nowBeat == lastBeat) still++;
                else { still = 0; lastBeat = nowBeat; }
                if (still >= 200)     // 200 * 25ms = 5s
                {
                    HardRelease("watchdog");
                    break;
                }
            }
            guardRunning = false;
        });
        guardThread.IsBackground = true;
        guardThread.Priority = ThreadPriority.AboveNormal;
        guardThread.Start();
    }

    static void StopGuard()
    {
        guardRunning = false;
        guardThread = null;
    }

    // 从 guard 线程执行：先保证系统恢复可用，再处理界面
    static void HardRelease(string reason)
    {
        Mode = LockMode.None;
        RemoveHooks();
        ReleaseClip();
        ClearUnlockRect();
        ClearStuckModifiers();
        Paused = false;

        guardRunning = false;

        Form host = Host;
        bool posted = false;
        try
        {
            if (host != null && host.IsHandleCreated && !host.IsDisposed)
            {
                host.BeginInvoke(new MethodInvoker(delegate
                {
                    System.Threading.Interlocked.Exchange(ref releaseAck, 1);
                    Action<string> h = Unlocked;
                    if (h != null) { try { h(reason); } catch { } }
                }));
                posted = true;
            }
        }
        catch { posted = false; }

        if (!posted)
        {
            Thread.Sleep(1500);
            Environment.Exit(0);
        }
        else
        {
            // 界面线程要是真死了，回调永远不执行：等 3 秒仍无确认就自行退出，
            // 绝不留一个没人管的常驻进程
            Monitor.Enter(exitLock);
            try
            {
                int t = 0;
                while (Interlocked.CompareExchange(ref releaseAck, 1, 1) != 1 && t < 30)
                {
                    Thread.Sleep(100);
                    t++;
                }
            }
            finally { Monitor.Exit(exitLock); }

            if (Interlocked.CompareExchange(ref releaseAck, 1, 1) != 1)
                Environment.Exit(0);
        }
    }

    static int releaseAck;
    static readonly object exitLock = new object();

    // ============================================================
    //  光标裁剪
    // ============================================================
    public static void ClipToPoint()
    {
        Native.RECT r = new Native.RECT();
        r.left = Anchor.X;
        r.top = Anchor.Y;
        r.right = Anchor.X + 1;
        r.bottom = Anchor.Y + 1;
        try { Native.ClipCursor(ref r); } catch { }
        Native.POINT p;
        if (Native.GetCursorPos(out p) && (p.x != Anchor.X || p.y != Anchor.Y))
            Native.SetCursorPos(Anchor.X, Anchor.Y);
    }

    public static void ReleaseClip()
    {
        try { Native.ClipCursor(IntPtr.Zero); } catch { }
    }

    // 解锁后清掉可能卡住的修饰键，否则系统会一直以为 Ctrl/Win 被按住
    public static void ClearStuckModifiers()
    {
        int[] keys = new int[] {
            Native.VK_SHIFT, Native.VK_CONTROL, Native.VK_MENU,
            0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5,       // 左右 Shift/Ctrl/Alt
            Native.VK_LWIN, Native.VK_RWIN, 0x5D      // Win / Apps
        };
        try
        {
            for (int i = 0; i < keys.Length; i++)
            {
                if ((Native.GetAsyncKeyState(keys[i]) & 0x8000) != 0)
                    Native.keybd_event((byte)keys[i], 0, Native.KEYEVENTF_KEYUP, UIntPtr.Zero);
            }
        }
        catch { }
    }
}
