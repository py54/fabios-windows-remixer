# Part 'scale': the screen gets another scale than the one Windows was signed in with, as when a bigger monitor is plugged in. Uses the helpers in test.ps1.
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class Dpi {
 [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint f, out int p, out int m); [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint f, ref int p, byte[] ps, ref int m, byte[] ms, IntPtr z);
 [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(byte[] b); [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(byte[] b);
 static readonly int[] all = { 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500 };
 static byte[] Head(int type, int size) { int p, m; GetDisplayConfigBufferSizes(2, out p, out m); var ps = new byte[p * 72]; var ms = new byte[m * 64]; QueryDisplayConfig(2, ref p, ps, ref m, ms, IntPtr.Zero); var b = new byte[size]; BitConverter.GetBytes(type).CopyTo(b, 0); BitConverter.GetBytes(size).CopyTo(b, 4); Array.Copy(ps, 0, b, 8, 12); return b; }
 static int[] Get() { var b = Head(-3, 32); if (DisplayConfigGetDeviceInfo(b) != 0) return null; return new[] { BitConverter.ToInt32(b, 20), BitConverter.ToInt32(b, 24), BitConverter.ToInt32(b, 28) }; }
 public static int Most { get { var g = Get(); return g == null ? 0 : all[Math.Min(11, g[2] - g[0])]; } }
 public static int Set(int percent) { var g = Get(); var b = Head(-4, 24); BitConverter.GetBytes(Array.IndexOf(all, percent) + g[0]).CopyTo(b, 20); return DisplayConfigSetDeviceInfo(b); }
 [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Rt, B; }
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r); [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(long p); [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint k);
 public static R At(int x, int y) { R r; GetWindowRect(GetAncestor(WindowFromPoint(((long)y << 32) | (uint)x), 2), out r); return r; }
}
"@
[void][Reflection.Assembly]::LoadFrom($exe); $N = [Remixer.Native]; $M = $T::MenuItem
function Box($title) { $r = New-Object Dpi+R; [void][Dpi]::GetWindowRect([W]::FindWindow([NullString]::Value, $title), [ref]$r); $r }
function Say($r) { "$($r.L),$($r.T) to $($r.Rt),$($r.B)" }
function Right($x, $y) { [W]::SetCursorPos($x, $y) | Out-Null; Start-Sleep 1; [W]::mouse_event(8, 0, 0, 0, 0); [W]::mouse_event(16, 0, 0, 0, 0); Start-Sleep 2 }
function Menu { $all = [Windows.Automation.AutomationElement]::RootElement.FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ControlTypeProperty, $M))); $r = @($all | % { $_.Current.BoundingRectangle } | ? { $_.Left -gt -30000 -and $_.Width -gt 0 -and $_.Width -lt 5000 }); if ($r) { [pscustomobject]@{ L = ($r | measure Left -Minimum).Minimum; T = ($r | measure Top -Minimum).Minimum; Rt = ($r | measure Right -Maximum).Maximum; B = ($r | measure Bottom -Maximum).Maximum } } }
# Every icon in the middle of one of the 12 columns. Gives the time it took, or -1.
function Settled($s) { $sw = [Diagnostics.Stopwatch]::StartNew(); while ($sw.ElapsedMilliseconds -lt 12000) { $c = $N::GetSystemMetrics(0) / 12; $half = [Remixer.Desk]::IconSize * $s / 2; $off = @([Remixer.Desk]::Spots() | ? { [math]::Abs((([int]$_.Split('|')[0] + $half) % $c) - $c / 2) -gt 6 }); if (!$off) { return $sw.ElapsedMilliseconds }; Write-Host "off the grid after $($sw.ElapsedMilliseconds) ms, size $([Remixer.Desk]::IconSize): $($off -join ' / ')"; Start-Sleep -m 700 }; -1 }
function Measure-Screen($pct) {
    $s = $pct / 100; $w = $N::GetSystemMetrics(0); $h = $N::GetSystemMetrics(1); $bar = Box 'MenuBar'; $dock = Box 'DockBar'; $top = $N::WorkArea.T; "$pct%: screen $w x $h, bar $(Say $bar), work area from $top, dock $(Say $dock)"; Shot "s-$pct"
    Check "$pct%: the top bar is as high as the room kept for it" ($bar.T -eq 0 -and [math]::Abs($bar.B - 28 * $s) -le 1 -and [math]::Abs($top - $bar.B) -le 1); Check "$pct%: the top bar is as wide as the screen" ($bar.L -eq 0 -and [math]::Abs($bar.Rt - $w) -le 2)
    Check "$pct%: the Dock is in the middle at the bottom" ([math]::Abs($dock.B - $h) -le 2 -and [math]::Abs($dock.L + $dock.Rt - $w) -le 4)
    $ms = Settled $s; Check "$pct%: the icons stand in their columns ($ms ms)" ($ms -ge 0); $q = @([Remixer.Desk]::Spots() | % { , $_.Split('|', 3) }); Check "$pct%: every icon is on the screen, in its own place" (@($q | ? { [int]$_[0] -lt 0 -or [int]$_[1] -lt $top -or [int]$_[0] + 32 * $s -gt $w -or [int]$_[1] + 32 * $s -gt $h }).Count -eq 0 -and @($q | % { "$($_[0]),$($_[1])" } | sort -Unique).Count -eq $q.Count)
    $f = $q | ? { $_[2] -like 'file2*' }; $half = [int]([Remixer.Desk]::IconSize * $s / 2); $x = [int]$f[0] + $half; $y = [int]$f[1] + $half; Right $x $y; Check "$pct%: a right click finds the icon" ($null -ne (Ui 'Remove from desktop' $M)); $m1 = Menu; Shot "s-$pct-icon"; "$pct%: clicked $x,$y, menu $(Say $m1)"
    Check "$pct%: its menu opens at the mouse" ([math]::Abs($m1.L - $x) -le 25 * $s -and [math]::Abs($m1.T - $y) -le 25 * $s); [Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep 1
    $x = $w - 40; $y = [int]($h * 0.62); Right $x $y; $m2 = Menu; Shot "s-$pct-corner"; "$pct%: clicked $x,$y, menu $(Say $m2)"; Check "$pct%: a menu at the edge is not cut off" ($m2 -and $m2.Rt -le $w -and $m2.B -le $h -and $m2.L -ge 0 -and $m2.T -ge 0); [Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep 1
    $e = Ui 'Start' $T::Group; if (!$e) { $e = [Windows.Automation.AutomationElement]::FromHandle([W]::FindWindow([NullString]::Value, 'DockBar')).FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty, 'Start'))) }; $r = $e.Current.BoundingRectangle; Click ([int]($r.X + $r.Width / 2)) ([int]($r.Y + $r.Height / 2)); Start-Sleep 2; $st = Box 'Remixer StartMenu'; Shot "s-$pct-start"; "$pct%: start $(Say $st)"
    Check "$pct%: Start is in the middle and fits" ((Seen 'Remixer StartMenu') -and [math]::Abs($st.L + $st.Rt - $w) -le 4 -and $st.T -ge 0 -and $st.B -le $h); [Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep 1
}
$big = [Remixer.Pc]::Screens() | ? { $_[0] -le 2560 } | sort { -$_[0] * 10000 - $_[1] } | select -First 1; [void][Remixer.Pc]::TryScreen($big[0], $big[1], $big[2], $false); Start-Sleep 5; "biggest screen here: $($big -join ' x '), up to $([Dpi]::Most)%"
$d = [Environment]::GetFolderPath('Desktop'); 1..9 | % { Set-Content "$d\file$_.txt" $_ }; Start-Process $exe '--bars'; Start-Sleep 9; $tw = [Remixer.Core]::Look | ? Id -eq 'desk'; $tw.Apply(); Start-Sleep 3; (New-Object -ComObject Shell.Application).MinimizeAll(); Start-Sleep 2; Get-Process 'SystemProperties*' -ea 0 | Stop-Process -Force
Measure-Screen 100
$pct = @(150, 125 | ? { $_ -le [Dpi]::Most })[0]; Check "this PC can change its scale ($pct%)" ($null -ne $pct)
if ($pct) { $p0 = Start-Process $exe "--settings=display" -PassThru; Start-Sleep 5; $r0 = Box "System Settings"
    "set: $([Dpi]::Set($pct))"; Start-Sleep 10; $r1 = Box "System Settings"; "open settings: $(Say $r0), then $(Say $r1)"; Shot "s-$pct-live"; Check "$pct%: an open window follows" ([math]::Abs(($r1.Rt - $r1.L) - ($r0.Rt - $r0.L) * $pct / 100) -le 20); $p0 | Stop-Process -Force; Start-Sleep 1; (New-Object -ComObject Shell.Application).MinimizeAll(); Start-Sleep 1; Measure-Screen $pct
    $p = Start-Process $exe '--settings=display' -PassThru; Start-Sleep 7; $r = Box 'System Settings'; Shot "s-$pct-settings"; "settings $(Say $r)"; Check "$pct%: Settings fits between the bars" ($r.T -ge 28 * $pct / 100 - 8 -and $r.B -le $N::GetSystemMetrics(1) -and $r.Rt - $r.L -gt 700 * $pct / 100); $p | Stop-Process -Force -ea 0
    "back: $([Dpi]::Set(100))"; Start-Sleep 10; Measure-Screen 100 }
Get-Process FabiosWindowsRemixer -ea 0 | Stop-Process -Force; Start-Sleep 1; $tw.Revert()
"$script:bad failed"
