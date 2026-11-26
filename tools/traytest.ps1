Add-Type @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public class W {
 [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc e, IntPtr l);
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
 [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint x,uint y,uint d,int e);
 public delegate bool EnumProc(IntPtr h, IntPtr l);
 public struct RECT { public int left, top, right, bottom; }
 public static List<int[]> Panels(int pid) {
   var list = new List<int[]>();
   EnumWindows((h,l) => {
     uint p; GetWindowThreadProcessId(h, out p);
     if ((int)p == pid && IsWindowVisible(h)) {
       RECT r; GetWindowRect(h, out r);
       int w=r.right-r.left,hh=r.bottom-r.top;
       if (w==596 && hh==522) list.Add(new int[]{r.left,r.top,w,hh});
     }
     return true;
   }, IntPtr.Zero);
   return list;
 }
}
"@
Add-Type -AssemblyName System.Windows.Forms

$fail = 0
function Check($n,$c,$d){ if($c){Write-Output "[PASS] $n  $d"}else{Write-Output "[FAIL] $n  $d";$script:fail++} }

Get-Process MouseLock -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 700
$proc = Start-Process "D:\app\MouseLock\MouseLock.exe" -PassThru
Start-Sleep -Milliseconds 2000
$pidv = $proc.Id

$panels = [W]::Panels($pidv)
Check "启动后面板可见" ($panels.Count -eq 1) "面板数 $($panels.Count)"

# 点 X 应该收进托盘而不是退出
$r = $panels[0]
$xClose = $r[0] + 18 + 560 - 26 - 22 + 13
$yClose = $r[1] + 18 + 20 + 13
[W]::SetCursorPos($xClose, $yClose) | Out-Null
Start-Sleep -Milliseconds 200
[W]::mouse_event(2,0,0,0,0); Start-Sleep -Milliseconds 60; [W]::mouse_event(4,0,0,0,0)
Start-Sleep -Milliseconds 1000

$alive = $null -ne (Get-Process MouseLock -ErrorAction SilentlyContinue)
$vis = ([W]::Panels($pidv)).Count
Check "点X后进程仍在（收托盘）" $alive "进程存活"
Check "点X后面板隐藏" ($vis -eq 0) "可见面板数 $vis"

# 单实例再启一次，应该把面板叫回来
Start-Process "D:\app\MouseLock\MouseLock.exe" | Out-Null
Start-Sleep -Milliseconds 1600
$cnt = (Get-Process MouseLock -ErrorAction SilentlyContinue).Count
$vis2 = ([W]::Panels($pidv)).Count
Check "单实例（不重复开进程）" ($cnt -eq 1) "进程数 $cnt"
Check "再次启动唤起面板" ($vis2 -ge 1) "可见面板数 $vis2"

Write-Output ""
if($fail -eq 0){ "=== 全部通过 ===" } else { "=== 失败 $fail 项 ===" }
