Add-Type -AssemblyName System.Drawing, System.Windows.Forms
if (-not ("W32" -as [type])) {
Add-Type @"
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class W32 {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hh, bool repaint);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, uint d, UIntPtr e);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
  public static string Title(IntPtr h) { var sb = new StringBuilder(512); GetWindowText(h, sb, 512); return sb.ToString(); }
}
"@
}
[W32]::SetProcessDPIAware() | Out-Null

function Find-Window([string]$titleLike) {
  $found = [IntPtr]::Zero
  $cb = [W32+EnumProc]{ param($h, $l)
    if ([W32]::IsWindowVisible($h) -and ([W32]::Title($h) -like $titleLike)) { $script:__w = $h; return $false }
    return $true }
  $script:__w = [IntPtr]::Zero
  [W32]::EnumWindows($cb, [IntPtr]::Zero) | Out-Null
  return $script:__w
}

function Focus-Window([IntPtr]$h) {
  if ([W32]::GetForegroundWindow() -eq $h) { return $true }
  [W32]::ShowWindow($h, 9) | Out-Null           # restore
  [W32]::keybd_event(0x12, 0, 0, [UIntPtr]::Zero) # ALT down: lets us take foreground
  [W32]::SetForegroundWindow($h) | Out-Null
  [W32]::keybd_event(0x12, 0, 2, [UIntPtr]::Zero) # ALT up
  Start-Sleep -Milliseconds 400
  return ([W32]::GetForegroundWindow() -eq $h)
}

function Get-Rect([IntPtr]$h) {
  $r = New-Object W32+RECT
  [W32]::DwmGetWindowAttribute($h, 9, [ref]$r, 16) | Out-Null  # extended frame bounds
  return $r
}

function Save-Shot([IntPtr]$h, [string]$path) {
  $r = Get-Rect $h
  $w = $r.R - $r.L; $hh = $r.B - $r.T
  $bmp = New-Object System.Drawing.Bitmap $w, $hh
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($r.L, $r.T, 0, 0, $bmp.Size)
  $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
  $g.Dispose(); $bmp.Dispose()
  "saved $path ($w x $hh)"
}

function Save-WindowImage([IntPtr]$h, [string]$path) {
  # Renders the window itself (works when covered by other windows; no focus needed).
  $r = Get-Rect $h
  $wr = New-Object W32+RECT; $wr = $r
  $w = $r.R - $r.L; $hh = $r.B - $r.T
  $bmp = New-Object System.Drawing.Bitmap $w, $hh
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $hdc = $g.GetHdc(); [W32]::PrintWindow($h, $hdc, 2) | Out-Null; $g.ReleaseHdc($hdc)
  $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png); $g.Dispose(); $bmp.Dispose()
  "saved $path ($w x $hh)"
}

function Send([IntPtr]$h, [string]$keys) {
  if (-not (Focus-Window $h)) { throw "could not focus window" }
  [System.Windows.Forms.SendKeys]::SendWait($keys)
}
