# What the screen shows, into the log as "PIC name data" (tools/clean/pictures.py takes them out again), and the names of the windows on it.
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
Add-Type @'
using System; using System.Text; using System.Runtime.InteropServices; using System.Collections.Generic;
public static class Windows {
  delegate bool Each(IntPtr w, IntPtr l);
  [DllImport("user32")] static extern bool EnumWindows(Each e, IntPtr l); [DllImport("user32")] static extern bool EnumChildWindows(IntPtr p, Each e, IntPtr l);
  [DllImport("user32")] static extern bool IsWindowVisible(IntPtr w); [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr w, StringBuilder s, int n);
  [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr w); [DllImport("user32")] static extern bool PostMessage(IntPtr w, uint m, IntPtr a, IntPtr b);
  static string Name(IntPtr w) { var s = new StringBuilder(500); GetWindowText(w, s, 500); return s.ToString(); }
  public static string[] All() { var r = new List<string>(); EnumWindows((w, l) => { if (IsWindowVisible(w) && Name(w) != "") r.Add(Name(w)); return true; }, IntPtr.Zero); return r.ToArray(); }
  static IntPtr Find(string title) { IntPtr f = IntPtr.Zero; EnumWindows((w, l) => { if (IsWindowVisible(w) && Name(w) == title) { f = w; return false; } return true; }, IntPtr.Zero); return f; }
  // presses a button of a task dialog by its number: 100 the first of its own, 2 Cancel, 1 OK
  public static bool Press(string title, int id) { var w = Find(title); if (w == IntPtr.Zero) return false; SetForegroundWindow(w); return PostMessage(w, 0x466, (IntPtr)id, IntPtr.Zero); }
  public static bool Close(string title) { var w = Find(title); return w != IntPtr.Zero && PostMessage(w, 0x10, IntPtr.Zero, IntPtr.Zero); }
}
'@
function See([string]$name) {
  try {
    $b = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $p = New-Object Drawing.Bitmap $b.Width, $b.Height; $g = [Drawing.Graphics]::FromImage($p); $g.CopyFromScreen(0, 0, 0, 0, $p.Size)
    $m = New-Object IO.MemoryStream; $how = New-Object Drawing.Imaging.EncoderParameters 1; $how.Param[0] = New-Object Drawing.Imaging.EncoderParameter ([Drawing.Imaging.Encoder]::Quality, [long]70)
    $p.Save($m, ([Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'), $how); Write-Host "PIC $name $([Convert]::ToBase64String($m.ToArray()))"
  } catch { Write-Host "no picture of ${name}: $_" }
  Write-Host "windows at ${name}: $([Windows]::All() -join ' | ')"
}
(New-Object -ComObject Shell.Application).MinimizeAll(); Start-Sleep 1
$script:wrong = 0
function Must([bool]$so, [string]$what) { if ($so) { Write-Host "right  $what" } else { Write-Host "WRONG  $what"; $script:wrong++ } }
function Until([int]$seconds, [scriptblock]$that) { $t = [Diagnostics.Stopwatch]::StartNew(); while ($t.Elapsed.TotalSeconds -lt $seconds) { if (& $that) { return $true }; Start-Sleep -Milliseconds 300 }; $false }
