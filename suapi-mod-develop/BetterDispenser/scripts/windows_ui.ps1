Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class WUi {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, uint d, UIntPtr e);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr e);
  [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint mapType);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
  [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool attach);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")] public static extern void SwitchToThisWindow(IntPtr h, bool altTab);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
  public static bool ForceForeground(IntPtr h) {
    IntPtr fg = GetForegroundWindow();
    if (fg == h) return true;
    uint dummy; uint fgThread = GetWindowThreadProcessId(fg, out dummy);
    uint cur = GetCurrentThreadId();
    AttachThreadInput(cur, fgThread, true);
    ShowWindow(h, 9); BringWindowToTop(h); SwitchToThisWindow(h, true); SetForegroundWindow(h);
    AttachThreadInput(cur, fgThread, false);
    System.Threading.Thread.Sleep(150);
    return GetForegroundWindow() == h;
  }
  public static void Click(int x, int y, bool right) {
    SetCursorPos(x, y); System.Threading.Thread.Sleep(120);
    mouse_event(right ? 0x0008u : 0x0002u, 0, 0, 0, UIntPtr.Zero); System.Threading.Thread.Sleep(60);
    mouse_event(right ? 0x0010u : 0x0004u, 0, 0, 0, UIntPtr.Zero);
  }
  public static void Key(byte vk, bool down) {
    byte scan = (byte)MapVirtualKey(vk, 0);
    keybd_event(vk, scan, down ? 0u : 2u, UIntPtr.Zero);
  }
}
"@
[WUi]::SetProcessDPIAware() | Out-Null
function Get-GameProcess { Get-Process -Name 'Survivalcraft_SuAPI','Survivalcraft' -ErrorAction SilentlyContinue | Select-Object -First 1 }
function Focus-Game {
  $p = Get-GameProcess
  if (-not $p) { throw 'game not running' }
  $h = $p.MainWindowHandle
  if ($h -eq [IntPtr]::Zero) { $p.Refresh(); $h = $p.MainWindowHandle }
  if (-not [WUi]::ForceForeground($h)) {
    [WUi]::Key(0x12, $true); [WUi]::Key(0x12, $false); Start-Sleep -Milliseconds 100
    [WUi]::ForceForeground($h) | Out-Null
  }
  Start-Sleep -Milliseconds 300
  return $p
}
function Click-Game([int]$x,[int]$y,[switch]$Right) { [WUi]::Click($x,$y,[bool]$Right); Start-Sleep -Milliseconds 350 }
function Press-Key([byte]$vk) { [WUi]::Key($vk,$true); Start-Sleep -Milliseconds 80; [WUi]::Key($vk,$false); Start-Sleep -Milliseconds 200 }
function Save-Screen([string]$path) {
  $b=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds
  $bmp=New-Object System.Drawing.Bitmap $b.Width,$b.Height
  $g=[System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($b.X,$b.Y,0,0,(New-Object System.Drawing.Size $b.Width,$b.Height))
  $bmp.Save($path,[System.Drawing.Imaging.ImageFormat]::Png)
  $g.Dispose(); $bmp.Dispose()
  Write-Output "saved $path $($b.Width)x$($b.Height)"
}
function Game-Info {
  $p=Get-Process -Name 'Survivalcraft*' -ErrorAction SilentlyContinue
  if($p){ $p | ForEach-Object { $r=New-Object WUi+RECT; [WUi]::GetWindowRect($_.MainWindowHandle,[ref]$r)|Out-Null; "{0} pid={1} hwnd={2} title='{3}' rect={4},{5},{6},{7}" -f $_.ProcessName,$_.Id,$_.MainWindowHandle,$_.MainWindowTitle,$r.Left,$r.Top,$r.Right,$r.Bottom } }
}
