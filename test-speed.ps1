# How long the Start button takes, from the click until the menu stands still, next to the last released version. Uses the helpers in test.ps1.
Add-Type -ReferencedAssemblies System.Drawing @"
using System; using System.Drawing; using System.Drawing.Imaging; using System.Diagnostics; using System.Runtime.InteropServices;
public static class Eye {
 [DllImport("user32.dll")] static extern void mouse_event(uint f,int x,int y,uint d,IntPtr e);
 static int Look(int x,int y,int w,int h) { using (var b=new Bitmap(w,h,PixelFormat.Format32bppRgb)) { using (var g=Graphics.FromImage(b)) g.CopyFromScreen(x,y,0,0,b.Size); var d=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb); var a=new int[w*h]; Marshal.Copy(d.Scan0,a,0,a.Length); b.UnlockBits(d); int k=17; foreach(var v in a) k=k*31+v; return k; } }
 // Clicks, then watches a piece of the screen: first change, last change, number of changes.
 public static int[] Click(int x,int y,int w,int h) { int last=Look(x,y,w,h), first=-1, end=0, n=0; mouse_event(2,0,0,0,IntPtr.Zero); mouse_event(4,0,0,0,IntPtr.Zero); var s=Stopwatch.StartNew(); while (s.ElapsedMilliseconds<5000 && (first<0 || s.ElapsedMilliseconds-end<600)) { int k=Look(x,y,w,h); if (k!=last) { last=k; end=(int)s.ElapsedMilliseconds; if (first<0) first=end; n++; } } return new[]{first,end,n}; }
}
"@
Add-Type 'using System; using System.Runtime.InteropServices; public static class E { [DllImport("psapi.dll")] public static extern bool EmptyWorkingSet(IntPtr h); }'
function StartSpeed($file, $name, $rested) {
    Start-Process $file '--bars'; Start-Sleep 14; $s = Ui 'Start' $T::Custom; if (!$s) { $s = Ui 'Search' $T::Button }; $r = $s.Current.BoundingRectangle; $all = @()
    foreach ($i in 1..6) { [W]::SetCursorPos([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2)) | Out-Null; Start-Sleep -m 900; if ($rested) { $dp = Get-Process -Id (Get-CimInstance Win32_Process -Filter "Name='$([IO.Path]::GetFileName($file))'" | ? CommandLine -match '--bars').ProcessId; [void][E]::EmptyWorkingSet($dp.Handle); Start-Sleep -m 300 }; $m = [Eye]::Click(300, 200, 400, 300); $all += , $m; if ($i -eq 1) { Shot "s-$name" | Out-Null }; [Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep -m $(if ($i -eq 5) { 9000 } else { 1200 }) }
    $id = (Get-CimInstance Win32_Process -Filter "Name='$([IO.Path]::GetFileName($file))'" | ? CommandLine -match '--bars').ProcessId; Start-Sleep 5; $p = Get-CimInstance Win32_PerfFormattedData_PerfProc_Process -Filter "IDProcess=$id"
    Write-Host "SPEED $name first change ms: $(($all | % { $_[0] }) -join ' ') | finished ms: $(($all | % { $_[1] }) -join ' ') | frames: $(($all | % { $_[2] }) -join ' ') | Dock memory $([int]($p.WorkingSetPrivate / 1MB)) MB"
    Get-CimInstance Win32_Process -Filter "Name='$([IO.Path]::GetFileName($file))'" | % { Stop-Process -Id $_.ProcessId -Force -ea 0 }; Start-Sleep 3; ($all | % { $_[1] } | sort)[3]
}
$old = "$env:TEMP\rxold"; mkdir $old -Force | Out-Null; Invoke-WebRequest 'https://github.com/py54/fabios-windows-remixer/releases/latest/download/FabiosWindowsRemixer.exe' -OutFile "$old\FabiosWindowsRemixer.exe" -UseBasicParsing
$was = StartSpeed "$old\FabiosWindowsRemixer.exe" 'released'
$now = StartSpeed $exe 'new'; Check "Start is quick ($now ms, released version $was ms)" ($now -gt 0 -and $now -le 200)
$cold = StartSpeed $exe 'rested' $true; Check "Start is quick after the Dock gave its memory back ($cold ms)" ($cold -gt 0 -and $cold -le 250)
# Scrolling 3000 files and moving over the Dock: how much processor time it costs, next to the released version. The limit is 30%.
$many = "$env:TEMP\rxmany"; mkdir $many -Force | Out-Null; 1..3000 | % { [IO.File]::WriteAllText("$many\file$_.txt", 'x') }
function Used($p, $act) { $p.Refresh(); $c = $p.TotalProcessorTime.TotalMilliseconds; & $act; Start-Sleep 1; $p.Refresh(); [int]($p.TotalProcessorTime.TotalMilliseconds - $c) }
function Scroll($file) {
    $p = Start-Process $file '--files', $many -PassThru; Start-Sleep 5; $p.Refresh(); $r = [Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle).Current.BoundingRectangle; [W]::SetCursorPos([int]($r.X + $r.Width * 0.6), [int]($r.Y + $r.Height * 0.6)) | Out-Null; Start-Sleep 1
    $n = 1..3 | % { Used $p { 1..60 | % { [W]::mouse_event(0x800, 0, 0, $(if ($_ -le 40) { [uint32]4294967176 } else { [uint32]120 }), 0); Start-Sleep -m 40 } } }; $p.Refresh()
    Write-Host "COST scroll $(Split-Path (Split-Path $file) -Leaf): $n ms, memory $([int]($p.PrivateMemorySize64 / 1MB)) MB"; Stop-Process -Id $p.Id -Force; $n
}
function DockMove($file) {
    Start-Process $file '--bars'; Start-Sleep 9; $p = Get-Process -Id (Get-CimInstance Win32_Process -Filter "Name='FabiosWindowsRemixer.exe'" | ? CommandLine -match '--bars').ProcessId; $b = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $n = 1..3 | % { Used $p { 1..160 | % { [W]::SetCursorPos([int]($b.Width / 2 + 120 * [math]::Sin($_ / 8)), $b.Height - 40) | Out-Null; Start-Sleep -m 20 } } }
    if ($file -eq $exe) { Shot "s-dock" | Out-Null }; Write-Host "COST dock $(Split-Path (Split-Path $file) -Leaf): $n ms"; Get-Process FabiosWindowsRemixer -ea 0 | Stop-Process -Force; Start-Sleep 2; $n
}
# Old and new in turns, because one start can differ by 40% from the next.
$o = @(Scroll "$old\FabiosWindowsRemixer.exe"); $w = @(Scroll $exe) + @(Scroll $exe); $o += @(Scroll "$old\FabiosWindowsRemixer.exe"); $a = [int]($o | measure -Average).Average; $c = [int]($w | measure -Average).Average; "scroll samples: old $($o.Count), new $($w.Count)"; Check "scrolling is not heavier ($c ms, was $a ms)" ($c -le $a * 1.3)
$o = @(DockMove "$old\FabiosWindowsRemixer.exe"); $w = @(DockMove $exe) + @(DockMove $exe); $o += @(DockMove "$old\FabiosWindowsRemixer.exe"); $a = [int]($o | measure -Average).Average; $c = [int]($w | measure -Average).Average; "dock samples: old $($o.Count), new $($w.Count)"; Check "Dock is not heavier ($c ms, was $a ms)" ($c -le $a * 1.3); Remove-Item $many -Recurse -Force
