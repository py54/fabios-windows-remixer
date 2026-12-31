# How long the Start button takes, from the click until the menu stands still, next to the last released version. Uses the helpers in test.ps1.
Add-Type -ReferencedAssemblies System.Drawing @"
using System; using System.Drawing; using System.Drawing.Imaging; using System.Diagnostics; using System.Runtime.InteropServices;
public static class Eye { public static string Log;
 [DllImport("user32.dll")] static extern void mouse_event(uint f,int x,int y,uint d,IntPtr e);
 static int Look(int x,int y,int w,int h) { using (var b=new Bitmap(w,h,PixelFormat.Format32bppRgb)) { using (var g=Graphics.FromImage(b)) g.CopyFromScreen(x,y,0,0,b.Size); var d=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb); var a=new int[w*h]; Marshal.Copy(d.Scan0,a,0,a.Length); b.UnlockBits(d); int k=17; foreach(var v in a) k=k*31+v; return k; } }
 // Clicks, then watches a piece of the screen: first change, last change, number of changes.
 public static int[] Click(int x,int y,int w,int h) { int last=Look(x,y,w,h), first=-1, end=0, n=0; Log=""; mouse_event(2,0,0,0,IntPtr.Zero); mouse_event(4,0,0,0,IntPtr.Zero); var s=Stopwatch.StartNew(); while (s.ElapsedMilliseconds<5000 && (first<0 || s.ElapsedMilliseconds-end<600)) { int k=Look(x,y,w,h); if (k!=last) { last=k; end=(int)s.ElapsedMilliseconds; Log+=end+" "; if (first<0) first=end; n++; } } return new[]{first,end,n}; }
}
"@
function StartSpeed($file, $name) {
    Start-Process $file '--bars'; Start-Sleep 14; $s = Ui 'Start' $T::Custom; if (!$s) { $s = Ui 'Search' $T::Button }; $r = $s.Current.BoundingRectangle; $all = @()
    foreach ($i in 1..6) { [W]::SetCursorPos([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2)) | Out-Null; Start-Sleep -m 900; $m = [Eye]::Click(300, 200, 400, 300); $all += , $m; if ($i -eq 1) { Shot "s-$name" | Out-Null } elseif ($i -lt 4) { Write-Host "TRACE $name $([Eye]::Log)" }; [Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep -m $(if ($i -eq 5) { 9000 } else { 1200 }) }
    $id = (Get-CimInstance Win32_Process -Filter "Name='$([IO.Path]::GetFileName($file))'" | ? CommandLine -match '--bars').ProcessId; Start-Sleep 5; $p = Get-CimInstance Win32_PerfFormattedData_PerfProc_Process -Filter "IDProcess=$id"
    Write-Host "SPEED $name first change ms: $(($all | % { $_[0] }) -join ' ') | finished ms: $(($all | % { $_[1] }) -join ' ') | frames: $(($all | % { $_[2] }) -join ' ') | Dock memory $([int]($p.WorkingSetPrivate / 1MB)) MB"
    Get-CimInstance Win32_Process -Filter "Name='$([IO.Path]::GetFileName($file))'" | % { Stop-Process -Id $_.ProcessId -Force -ea 0 }; Start-Sleep 3; ($all | % { $_[1] } | sort)[3]
}
$old = "$env:TEMP\rxold"; mkdir $old -Force | Out-Null; Invoke-WebRequest 'https://github.com/py54/fabios-windows-remixer/releases/latest/download/FabiosWindowsRemixer.exe' -OutFile "$old\FabiosWindowsRemixer.exe" -UseBasicParsing
$was = StartSpeed "$old\FabiosWindowsRemixer.exe" 'released'
foreach ($m in 'cur', 'cache', 'none') { $env:RX_POP = $m; $now = StartSpeed $exe $m }; $env:RX_POP = ''; Check "Start is quick ($now ms, released version $was ms)" ($now -gt 0 -and $now -le 400)
