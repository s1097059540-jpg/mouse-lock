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
 [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte sc, uint f, UIntPtr ex);
 [DllImport("user32.dll")] public static extern bool GetCursorPos(out P p);
 public delegate bool EnumProc(IntPtr h, IntPtr l);
 public struct RECT { public int left, top, right, bottom; }
 public struct P { public int x, y; }
 public static List<IntPtr> Wins(int pid) {
   var list = new List<IntPtr>();
   EnumWindows((h,l) => {
     uint p; GetWindowThreadProcessId(h, out p);
     if ((int)p == pid && IsWindowVisible(h)) {
       RECT r; GetWindowRect(h, out r);
       if ((r.right-r.left) > 100 && (r.bottom-r.top) > 100) list.Add(h);
     }
     return true;
   }, IntPtr.Zero);
   return list;
 }
 public static int[] Rect(IntPtr h) { RECT r; GetWindowRect(h, out r); return new int[]{r.left,r.top,r.right-r.left,r.bottom-r.top}; }
}
"@
Add-Type -AssemblyName System.Windows.Forms

$fail = 0
function Check($name, $cond, $detail) {
    if ($cond) { Write-Output "[PASS] $name  $detail" }
    else { Write-Output "[FAIL] $name  $detail"; $script:fail++ }
}

function LockAndGet([int]$pidv, [string]$mode) {
    $wins = [W]::Wins($pidv)
    $main = $null
    foreach ($h in $wins) { $r = [W]::Rect($h); if ($r[2] -eq 596 -and $r[3] -eq 522) { $main = $r } }
    if ($main -eq $null) { return $null }
    $mx = $main[0] + 90
    if ($mode -eq 'kb') { $mx = $main[0] + 290 }
    if ($mode -eq 'both') { $mx = $main[0] + 420 }
    [W]::SetCursorPos($mx, $main[1] + 18 + 138 + 45) | Out-Null
    Start-Sleep -Milliseconds 160
    [W]::mouse_event(2,0,0,0,0); Start-Sleep -Milliseconds 60; [W]::mouse_event(4,0,0,0,0)
    Start-Sleep -Milliseconds 350
    [W]::SetCursorPos($main[0] + 298, $main[1] + 18 + 342 + 27) | Out-Null
    Start-Sleep -Milliseconds 160
    [W]::mouse_event(2,0,0,0,0); Start-Sleep -Milliseconds 60; [W]::mouse_event(4,0,0,0,0)
    Start-Sleep -Milliseconds 1300
    foreach ($h in [W]::Wins($pidv)) {
        $rr = [W]::Rect($h)
        if ($rr[2] -eq 552 -and $rr[3] -eq 412) { return $rr }
    }
    return $null
}

# ---------- 启动 ----------
Get-Process MouseLock -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 700
$proc = Start-Process "D:\app\MouseLock\MouseLock.exe" -PassThru
Start-Sleep -Milliseconds 2000
$pidv = $proc.Id
Check "启动" ([W]::Wins($pidv).Count -ge 1) "进程存活，有可见窗口"

# ---------- 测试 1：键盘锁定 ----------
$card = LockAndGet $pidv 'kb'
Check "键盘锁定生效" ($card -ne $null) "卡片出现"

if ($card -ne $null) {
    $p1 = New-Object W+P; [W]::GetCursorPos([ref]$p1) | Out-Null
    [W]::SetCursorPos(1400, 780) | Out-Null
    Start-Sleep -Milliseconds 200
    $p2 = New-Object W+P; [W]::GetCursorPos([ref]$p2) | Out-Null
    Check "键盘锁下鼠标可自由移动" (($p2.x -eq 1400) -and ($p2.y -eq 780)) "实际 $($p2.x),$($p2.y)"

    # 移动累积 + 点击解锁
    for ($i = 0; $i -lt 22; $i++) {
        [W]::SetCursorPos(500 + $i * 26, 380 + $i * 13) | Out-Null
        Start-Sleep -Milliseconds 26
    }
    Start-Sleep -Milliseconds 350
    [W]::SetCursorPos($card[0] + 276, $card[1] + 265) | Out-Null
    Start-Sleep -Milliseconds 300
    [W]::mouse_event(2,0,0,0,0); Start-Sleep -Milliseconds 70; [W]::mouse_event(4,0,0,0,0)
    Start-Sleep -Milliseconds 1400
    $still = $false
    foreach ($h in [W]::Wins($pidv)) { $rr=[W]::Rect($h); if ($rr[2] -eq 552) { $still = $true } }
    Check "鼠标点击可解除键盘锁" (-not $still) "卡片已消失"
    Check "解锁后面板恢复" ([W]::Wins($pidv).Count -ge 1) "面板可见"
}

# ---------- 测试 2：鼠标锁定 + ESC ----------
$card2 = LockAndGet $pidv 'mouse'
Check "鼠标锁定生效" ($card2 -ne $null) "卡片出现"
if ($card2 -ne $null) {
    $q1 = New-Object W+P; [W]::GetCursorPos([ref]$q1) | Out-Null
    [W]::SetCursorPos(1500, 900) | Out-Null
    Start-Sleep -Milliseconds 250
    $q2 = New-Object W+P; [W]::GetCursorPos([ref]$q2) | Out-Null
    Check "鼠标锁下指针被钉住" (($q2.x -eq $q1.x) -and ($q2.y -eq $q1.y)) "起点 $($q1.x),$($q1.y) 之后 $($q2.x),$($q2.y)"

    [W]::keybd_event(0x1B, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 70
    [W]::keybd_event(0x1B, 0, 2, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 1400
    $still2 = $false
    foreach ($h in [W]::Wins($pidv)) { $rr=[W]::Rect($h); if ($rr[2] -eq 552) { $still2 = $true } }
    Check "ESC 可解除鼠标锁" (-not $still2) "卡片已消失"
}

# ---------- 测试 3：单实例 ----------
$before = (Get-Process MouseLock -ErrorAction SilentlyContinue).Count
Start-Process "D:\app\MouseLock\MouseLock.exe" | Out-Null
Start-Sleep -Milliseconds 1500
$after = (Get-Process MouseLock -ErrorAction SilentlyContinue).Count
Check "单实例" ($after -eq $before) "进程数 $before -> $after"

Write-Output ""
if ($fail -eq 0) { Write-Output "=== 全部通过 ===" } else { Write-Output "=== 失败 $fail 项 ===" }
