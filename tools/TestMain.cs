// 看门狗自测：界面线程故意卡死 30 秒，验证 5 秒放行 + 程序自行退出
using System;
using System.Threading;
using System.Windows.Forms;

class TestMain
{
    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        try { Native.SetProcessDPIAware(); } catch { }

        Form host = new Form();
        host.ShowInTaskbar = false;
        host.WindowState = FormWindowState.Minimized;
        host.Show();

        Engine.Host = host;
        Engine.Unlocked += delegate (string reason)
        {
            Console.WriteLine("UNLOCKED reason=" + reason + " at " + DateTime.Now.ToString("HH:mm:ss.fff"));
        };

        if (!Engine.Lock(LockMode.Keyboard, 600)) { Console.WriteLine("LOCK_FAILED"); Environment.Exit(2); }
        Console.WriteLine("LOCKED at " + DateTime.Now.ToString("HH:mm:ss.fff"));

        LockOverlay.Show(LockMode.Keyboard);

        System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
        t.Interval = 300;
        t.Tick += delegate
        {
            t.Stop();
            Console.WriteLine("FREEZE at " + DateTime.Now.ToString("HH:mm:ss.fff"));
            Thread.Sleep(30000);
            Console.WriteLine("THAWED (不该走到这里)");
        };
        t.Start();

        Application.Run();
        Console.WriteLine("APP_RUN_EXITED");
    }
}
