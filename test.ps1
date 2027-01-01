# Runs the app on real Windows, takes pictures and checks that undo restores everything.
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @"
using System; using System.Runtime.InteropServices; using System.Text;
public static class W {
 [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y); [DllImport("user32.dll")] public static extern void mouse_event(uint f,int x,int y,uint d,IntPtr e);
 [DllImport("user32.dll")] public static extern void keybd_event(byte k,byte s,uint f,IntPtr e);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string c,string t); [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h,int i); [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h,int x,int y,int w,int t,bool r);
}
"@
Get-Process 'SystemProperties*' -ea 0 | Stop-Process -Force # GitHub's Windows sometimes opens with a message about its paging file, on top of everything
[W]::SetProcessDPIAware() | Out-Null; mkdir shots -Force | Out-Null; $script:bad = 0; $exe = (Resolve-Path FabiosWindowsRemixer.exe).Path; $k = 'HKCU:\Software\FabiosWindowsRemixer'
function Shot($n) { $b = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $i = New-Object Drawing.Bitmap $b.Width, $b.Height; $g = [Drawing.Graphics]::FromImage($i); try { $g.CopyFromScreen(0, 0, 0, 0, $i.Size) } catch { "shot failed: $_" }; $i.Save("$pwd\shots\$n.png"); "$n $($b.Width)x$($b.Height)" }
function Check($n, $ok) { if ($ok) { "PASS $n" } else { "FAIL $n"; $script:bad++ } }
function Click($x, $y) { [W]::SetCursorPos($x, $y) | Out-Null; Start-Sleep -m 300; [W]::mouse_event(2, 0, 0, 0, 0); [W]::mouse_event(4, 0, 0, 0, 0) }
function Bars { @(Get-CimInstance Win32_Process -Filter "Name='FabiosWindowsRemixer.exe'" | ? CommandLine -match '--bars').Count }
function Ui($name, $type) { $r = [Windows.Automation.AutomationElement]::RootElement; $c = New-Object Windows.Automation.AndCondition (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty, $name)), (New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::ControlTypeProperty, $type)); for ($i = 0; $i -lt 20; $i++) { $e = $r.FindFirst('Descendants', $c); if ($e) { return $e }; Start-Sleep -m 300 } }
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes; $T = [Windows.Automation.ControlType]
function Seen($t) { $h = [W]::FindWindow([NullString]::Value, $t); $h -ne [IntPtr]::Zero -and [W]::IsWindowVisible($h) } # Start stays in memory, hidden
function Nav($n) { $e = Ui $n $T::RadioButton; if ($e) { $e.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select() } else { Check "page $n" $false }; Start-Sleep 2 }
function Flip($n) { $e = Ui $n $T::CheckBox; if ($e) { $e.SetFocus(); Start-Sleep 1; $r = $e.Current.BoundingRectangle; Click ([int]($r.X + $r.Width / 2)) ([int]($r.Y + $r.Height / 2)); Start-Sleep 5 } else { Check "switch $n" $false } }
# GitHub's own window sometimes lies over the Dock, and then the Dock rightly slides away.
[W]::MoveWindow([W]::FindWindow('CASCADIA_HOSTING_WINDOW_CLASS', [NullString]::Value), 0, 40, 1000, 560, $true) | Out-Null
if ($env:PART -eq 'settings') { . ./test-settings.ps1; exit $script:bad }
if ($env:PART -in 'tasks', 'desk', 'dock', 'menu', 'start') { . ./test-desk.ps1; exit $script:bad }
if ($env:PART -eq 'files') { . ./test-full.ps1; . ./test-speed.ps1; . ./test-files.ps1; "$script:bad failed"; exit $script:bad }
$tray = [W]::FindWindow('Shell_TrayWnd', $null); "tray $tray, explorer $(@(Get-Process explorer -ea 0).Count)"
if ($env:PART -eq 'app') {
Shot '00-before'; $wall0 = (Get-ItemProperty 'HKCU:\Control Panel\Desktop').WallPaper; $dvr0 = (Get-ItemProperty 'HKCU:\System\GameConfigStore' -ea 0).GameDVR_Enabled

$p = Start-Process $exe -PassThru; Start-Sleep 7; Check 'app opens' (!$p.HasExited); Shot '01-speed'
Check 'nothing on at first' (!(Test-Path "$k\Backup"))
Flip 'Stop background game recording'; Check 'switch turns on' ((Get-ItemProperty 'HKCU:\System\GameConfigStore' -ea 0).GameDVR_Enabled -eq 0)
Flip 'Stop background game recording'; Check 'switch turns back off' ((Get-ItemProperty 'HKCU:\System\GameConfigStore' -ea 0).GameDVR_Enabled -eq $dvr0)
Flip 'Keep browsers near 1 GB'; Check 'browser limit turns on' ((Get-ItemProperty 'HKLM:\SOFTWARE\Policies\Google\Chrome' -ea 0).TotalMemoryLimitMb -eq 1024)
function Later { $e = Ui 'Later' $T::Button; if ($e) { $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 1 }; $null -ne $e }
$fast = 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power'; $fast0 = (Get-ItemProperty $fast -ea 0).HiberbootEnabled; $dps0 = (Get-Service DPS).StartType; Flip 'Lowest Windows memory'; Check 'restart: asks after a switch that needs it' ($null -ne (Ui 'Restart now' $T::Button)); Shot '01c-restart'; Check 'restart: Later closes it' (Later); Check 'lowest memory: turns on' ((Get-ItemProperty $fast).HiberbootEnabled -eq 0 -and (Get-Service DPS).StartType -eq 'Disabled' -and !$p.HasExited)
Nav 'Debloat'; Shot '01b-debloat'; Flip 'Turn off Widgets'; Later | Out-Null; Check 'admin switch turns on' ((Get-ItemProperty 'HKLM:\SOFTWARE\Policies\Microsoft\Dsh' -ea 0).AllowNewsAndInterests -eq 0)
$hub = 'Microsoft.WindowsFeedbackHub'; if (Get-AppxPackage $hub) { Start-Sleep 4; $e = Ui 'Remove Feedback Hub' $T::Button; if ($e) { $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 2; [Windows.Forms.SendKeys]::SendWait('{ENTER}'); for ($i = 0; $i -lt 30 -and (Get-AppxPackage $hub); $i++) { Start-Sleep 1 } }; Check 'debloat removes an app' (!(Get-AppxPackage $hub)); Start-Sleep 2; Shot '01c-removed' } else { 'no Feedback Hub here, removal not tested' }
Nav 'Startup apps'; Shot '02-startup'; Nav 'Customize'; Shot '05-customize'
Flip 'Glass desktop'; Start-Sleep 5; Check 'dock process runs' ((Bars) -eq 1); Flip 'Remix wallpaper'; Shot '06-desktop'
$p.CloseMainWindow() | Out-Null; Start-Sleep 3; $b = [Windows.Forms.Screen]::PrimaryScreen.Bounds; [W]::SetCursorPos(300, 300) | Out-Null; Start-Sleep 1; Shot '07-glass'
if ($tray -ne 0) { $seen = 0; 1..30 | % { [W]::SetCursorPos([int]($b.Width * $_ / 31), $b.Height - 1) | Out-Null; Start-Sleep -m 150; $a = [W]::GetWindowLong($tray, -20); if ([W]::IsWindowVisible($tray) -and !($a -band 0x80000)) { $seen++ } }; Check "taskbar stays away at the bottom edge ($seen)" ($seen -eq 0); Shot '08-edge' }
Start-Process $exe '--files', "$env:USERPROFILE"; Start-Sleep 5; Shot '09-files'; $f = Get-Process FabiosWindowsRemixer | ? MainWindowTitle -like 'Files - *'; Check 'files opens' ($f -ne $null); if ($f) { Stop-Process -Id $f.Id }
[W]::keybd_event(0x5B, 0, 0, 0); [W]::keybd_event(0x5B, 0, 2, 0); Start-Sleep 1; Shot '10-winkey-injected'; [Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep 1
$s = Ui 'Search' $T::Button; if (!$s) { $s = Ui 'Search' $T::Text }; if ($s) { $r = $s.Current.BoundingRectangle; Click ([int]($r.X + 8)) ([int]($r.Y + 6)); Start-Sleep 5; Shot '11-start'; [Windows.Forms.SendKeys]::SendWait('edge'); Start-Sleep 2; Shot '12-search'; [Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep 1 } else { Check 'top bar search' $false }
Click ($b.Width - 60) 12; Start-Sleep 3; Shot '13-calendar'; [Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep 1; Click ($b.Width - 190) 12; Start-Sleep 3; Shot '14-quick'; [Windows.Forms.SendKeys]::SendWait('{ESC}')
New-Item "$k\Style" -Force | Out-Null; Set-ItemProperty "$k\Style" theme Dark; Set-ItemProperty "$k\Style" colour Violet
$p = Start-Process $exe '--page=5' -PassThru; Start-Sleep 6; Shot '15-undo-dark'
$u = Ui 'Undo everything' $T::Button; if ($u) { $u.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 20; Check 'restart: asks after undo too' (Later); Start-Sleep 2 }; Shot '16-undone'; Check "undo: services and fast startup back ($dps0, $fast0)" ((Get-Service DPS).StartType -eq $dps0 -and (Get-ItemProperty $fast -ea 0).HiberbootEnabled -eq $fast0)
Check 'undo: no backups left' (!(Get-ChildItem "$k\Backup" -ea 0) -and !(Get-ChildItem 'HKLM:\Software\FabiosWindowsRemixer\Backup' -ea 0)); Check 'undo: dock closed' ((Bars) -eq 0); Check 'undo: wallpaper back' ((Get-ItemProperty 'HKCU:\Control Panel\Desktop').WallPaper -eq $wall0)
Check 'undo: browser limit gone' ($null -eq (Get-ItemProperty 'HKLM:\SOFTWARE\Policies\Google\Chrome' -ea 0).TotalMemoryLimitMb); Check 'undo: widgets back' ($null -eq (Get-ItemProperty 'HKLM:\SOFTWARE\Policies\Microsoft\Dsh' -ea 0).AllowNewsAndInterests); if ($tray -ne 0) { Check 'undo: taskbar back' ([W]::IsWindowVisible($tray)) }
Get-Process FabiosWindowsRemixer -ea 0 | Stop-Process -Force
}
if ($env:PART -eq 'keys') {
# The Dock gets killed the hard way: the taskbar must come back. Then uninstall from a copy, because it deletes its own file.
$u = "$env:TEMP\rx\FabiosWindowsRemixer.exe"; mkdir "$env:TEMP\rx" -Force | Out-Null; Copy-Item $exe $u -Force
Start-Process $u '--bars'; Start-Sleep 5; Get-CimInstance Win32_Process -Filter "Name='FabiosWindowsRemixer.exe'" | ? CommandLine -match '--bars' | % { Stop-Process -Id $_.ProcessId -Force }; Start-Sleep 3
Check 'dock killed: taskbar restored' ($null -eq (Get-ItemProperty $k -ea 0).TaskbarState); if ($tray -ne 0) { Check 'dock killed: taskbar visible' ([W]::IsWindowVisible($tray) -and !([W]::GetWindowLong($tray, -20) -band 0x80000)) }
# The Windows key. The app ignores fake key presses, so this uses a copy that accepts ours.
$v = "$env:TEMP\rxkey"; mkdir $v -Force | Out-Null; Copy-Item *.cs, build.ps1, logo.*, wall.jpg $v; $src = [IO.File]::ReadAllText("$v\Shell.cs"); $new = $src.Replace('if ((flags & 0x10) != 0) return', 'if ((flags & 0x10) != 0 && (long)Marshal.ReadIntPtr(l, 16) != 0x7E57) return'); Check 'key test copy made' ($src -ne $new)
[IO.File]::WriteAllText("$v\Shell.cs", $new); Push-Location $v; ./build.ps1; Pop-Location; $x = [IntPtr]0x7E57; Start-Process "$v\FabiosWindowsRemixer.exe" '--bars'; Start-Sleep 6
function WinTap($c = 0) { [W]::keybd_event(0x5B, 0, 0, $x); if ($c) { [W]::keybd_event($c, 0, 0, $x); [W]::keybd_event($c, 0, 2, $x) }; [W]::keybd_event(0x5B, 0, 2, $x); Start-Sleep 3 }
WinTap; Check 'Windows key opens Start' (Seen 'Remixer StartMenu'); Shot '17-winkey'; [Windows.Forms.SendKeys]::SendWait('edge'); Start-Sleep 2; Shot '18-search'; WinTap; Check 'Windows key closes Start' (!(Seen 'Remixer StartMenu'))
WinTap 0x41; Check 'Win+A opens quick settings' (Seen 'Remixer QuickPanel'); WinTap 0x53; Check 'Win+S opens search' (Seen 'Remixer StartMenu'); [Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep 1
WinTap 0x4E; Check 'Win+N opens our calendar' (Seen 'Remixer CalendarPop'); [Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep 1
WinTap 0x49; Start-Sleep 2; Check 'Win+I opens our Settings' (Seen 'System Settings')
WinTap 0x45; Start-Sleep 2; $nf = @(Get-Process FabiosWindowsRemixer | ? MainWindowTitle -like 'Files - *').Count; Check 'Win+E opens Files' ($nf -gt 0); $fw = (Get-Process FabiosWindowsRemixer | ? MainWindowTitle -like 'Files - *' | select -First 1).MainWindowHandle; WinTap 0x31; Check 'Win+1 goes to the first app in our Dock' (([W]::GetWindowLong($fw, -16) -band 0x20000000) -ne 0); Get-Process FabiosWindowsRemixer -ea 0 | Stop-Process -Force; Start-Sleep 1
New-Item "$k\Backup\bars" -Force | Out-Null; if (!(Test-Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run')) { New-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Force | Out-Null }; Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' FabiosWindowsRemixer x; Start-Process $u '--bars'; Start-Sleep 5
$q = Start-Process $u '--uninstall --quiet' -PassThru -Wait; Start-Sleep 6; Check 'uninstall: finished' ($q.ExitCode -eq 0); Check 'uninstall: dock closed' ((Bars) -eq 0); Check 'uninstall: settings gone' (!(Test-Path $k)); Check 'uninstall: no autostart' ($null -eq (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run').FabiosWindowsRemixer); Check 'uninstall: app deleted' (!(Test-Path $u))
}
if ($env:PART -eq 'update') {
# A second account that is signed in: only the Speed page row and the sign-out itself.
$pw = 'Rx!' + [guid]::NewGuid().ToString('N').Substring(0, 11); net user rxguest $pw /add | Out-Null; net localgroup 'Remote Desktop Users' rxguest /add | Out-Null
Set-ItemProperty 'HKLM:\System\CurrentControlSet\Control\Terminal Server' fDenyTSConnections 0; New-Item 'HKCU:\Software\Microsoft\Terminal Server Client' -Force | Out-Null; Set-ItemProperty 'HKCU:\Software\Microsoft\Terminal Server Client' AuthenticationLevelOverride 0 -Type DWord
cmdkey /generic:TERMSRV/127.0.0.2 /user:rxguest /pass:$pw | Out-Null; Start-Process mstsc '/v:127.0.0.2 /w:800 /h:600'; for ($i = 0; $i -lt 20 -and !(quser 2>$null | Select-String rxguest); $i++) { Start-Sleep 1 }
$p = Start-Process $exe -PassThru; Start-Sleep 7; Shot '20-free'
if (quser 2>$null | Select-String rxguest) { $e = Ui 'Sign out rxguest' $T::Button; for ($i = 0; $i -lt 3 -and !$e; $i++) { Nav 'Debloat'; Nav 'Speed'; $e = Ui 'Sign out rxguest' $T::Button }; Check 'other account is listed' ($null -ne $e); if ($e) { $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 2; [Windows.Forms.SendKeys]::SendWait('{ENTER}'); for ($i = 0; $i -lt 25 -and (quser 2>$null | Select-String rxguest); $i++) { Start-Sleep 1 }; Check 'other account is signed out' (!(quser 2>$null | Select-String rxguest)) } } else { Shot '21-mstsc'; 'could not sign a second account in here, sign-out not tested' }
Get-Process mstsc, FabiosWindowsRemixer -ea 0 | Stop-Process -Force; cmdkey /delete:TERMSRV/127.0.0.2 | Out-Null
$next = '1.0.0', '1.0.12', '1.0.99', '1.99.99' | % { ./bump.ps1 -From $_ }; Check "versions: what comes next ($next)" ("$next" -eq '1.0.1 1.0.13 1.1.0 2.0.0')
# The Dock asks before it updates: a copy that thinks it is version 1.0.0 and checks after 5 seconds.
$z = "$env:TEMP\rxupd"; mkdir $z -Force | Out-Null; Copy-Item *.cs, build.ps1, logo.*, wall.jpg $z; $t1 = [IO.File]::ReadAllText("$z\Core.cs") -replace 'Version\("[\d.]+"\)', 'Version("1.0.0.0")'; [IO.File]::WriteAllText("$z\Core.cs", $t1); $t2 = [IO.File]::ReadAllText("$z\Bars.cs").Replace('TimeSpan.FromMinutes(2)', 'TimeSpan.FromSeconds(5)').Replace('TimeSpan.FromMinutes(10)', 'TimeSpan.FromSeconds(5)'); [IO.File]::WriteAllText("$z\Bars.cs", $t2)
$t3 = [IO.File]::ReadAllText("$z\Update.cs").Replace('var a = r.GetResponse();', 'if (File.Exists(Core.Exe + ".offline")) throw new WebException(); var a = r.GetResponse();'); [IO.File]::WriteAllText("$z\Update.cs", $t3); Set-Content "$z\FabiosWindowsRemixer.exe.offline" 1 # no internet at first
Push-Location $z; ./build.ps1; Pop-Location; $v0 = (Get-Item "$z\FabiosWindowsRemixer.exe").VersionInfo.FileVersion; Start-Process "$z\FabiosWindowsRemixer.exe" '--bars'; Start-Sleep 15; $v1 = (Get-Item "$z\FabiosWindowsRemixer.exe").VersionInfo.FileVersion; Check 'no update without internet' ($v1 -eq $v0); Remove-Item "$z\FabiosWindowsRemixer.exe.offline"
$q = Ui 'Not now' $T::Button; Check 'update: the Dock asks first' ($null -ne $q); Shot '22-ask'; $v1 = (Get-Item "$z\FabiosWindowsRemixer.exe").VersionInfo.FileVersion; Check 'update: nothing happens without a yes' ($v1 -eq $v0)
if ($q) { $r = $q.Current.BoundingRectangle; Click ([int]($r.X + $r.Width / 2)) ([int]($r.Y + $r.Height / 2)); Start-Sleep 7; Shot '23-later'; Check 'update: Not now closes the question' (!(Seen 'Remixer update')); $e = Ui 'Update ready' $T::Button; Check 'update: a button stays at the top right' ($null -ne $e); if ($e) { $r = $e.Current.BoundingRectangle; Click ([int]($r.X + $r.Width / 2)) ([int]($r.Y + $r.Height / 2)); $e = Ui 'Update now' $T::Button; $r = $e.Current.BoundingRectangle; Click ([int]($r.X + $r.Width / 2)) ([int]($r.Y + $r.Height / 2)) } }
for ($i = 0; $i -lt 60 -and $v1 -eq $v0; $i++) { Start-Sleep 1; $v1 = (Get-Item "$z\FabiosWindowsRemixer.exe" -ea 0).VersionInfo.FileVersion; if (!$v1) { $v1 = $v0 } }; "updated after $i s"; Start-Sleep 12
Check "dock updates after a yes ($v0 to $v1)" ($v0 -eq '1.0.0.0' -and $v1 -ne $v0); Check 'dock runs again after the update' ((Bars) -eq 1); if ($tray -ne 0) { Check 'taskbar still hidden after the update' (![W]::IsWindowVisible($tray)) }; Get-Process FabiosWindowsRemixer -ea 0 | Stop-Process -Force
# The Updating screen, from this version to this version: the same copy gets its update from a small server on this machine.
$srv = "$env:TEMP\rxsrv"; $nv = (Get-Item $exe).VersionInfo.FileVersion -replace '\.0$'; mkdir "$srv\latest\download", "$srv\download\v$nv" -Force | Out-Null; Copy-Item $exe "$srv\download\v$nv"; Set-Content "$srv\latest\download\version.txt" "$nv $((Get-FileHash $exe).Hash)"; $py = Start-Process python "-m http.server 8123 --bind 127.0.0.1 --directory `"$srv`"" -PassThru -WindowStyle Hidden
$t4 = $t3.Replace('"https://github.com/" + Repo + "/releases/"', '"http://127.0.0.1:8123/"'); Check 'update screen: test copy made' ($t4 -ne $t3); [IO.File]::WriteAllText("$z\Update.cs", $t4); Start-Sleep 1; Remove-Item "$z\FabiosWindowsRemixer.exe*"; Push-Location $z; ./build.ps1; Pop-Location; Start-Process "$z\FabiosWindowsRemixer.exe" '--bars'
$e = $null; for ($i = 0; $i -lt 15 -and !$e; $i++) { Start-Sleep 1; $e = Ui 'Update now' $T::Button }; Check 'update screen: asked' ($null -ne $e); if ($e) { $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
$b = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $seen = @(); $shot = 0; $big = $false; $sw = [Diagnostics.Stopwatch]::StartNew(); while ($sw.Elapsed.TotalSeconds -lt 30) { $now = 'none'; foreach ($n in 'updating', 'finishing') { $h = [W]::FindWindow([NullString]::Value, "Remixer $n"); if ($h -ne [IntPtr]::Zero -and [W]::IsWindowVisible($h)) { $now = $n; try { $w = [Windows.Automation.AutomationElement]::FromHandle($h); $r = $w.Current.BoundingRectangle; $big = $r.Width -ge $b.Width -and $r.Height -ge $b.Height; $now = "$n $($w.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) | % { $_.Current.Name } | ? { $_ -match '^\d+%$' })" } catch { } } }; $seen += $now; if ($shot -eq 0 -and $now -match 'updating [3-6]\d%') { $shot = 1; Shot '24-updating' }; if (($seen -match 'finishing') -and $now -eq 'none') { break }; Start-Sleep -m 60 }
$first = [array]::IndexOf($seen, @($seen -ne 'none')[0]); $run = @($seen[$first..($seen.Count - 2)]); $pc = @($run | ? { $_ -match '(\d+)%' } | % { [int]([regex]::Match($_, '(\d+)%').Groups[1].Value) }); "update screen: $(@($run | select -Unique) -join ', ')"
Check 'update screen: fills the whole screen' $big; Check 'update screen: the percent goes up' (@($pc | select -Unique).Count -gt 6 -and "$pc" -eq "$($pc | sort)" -and $pc[0] -lt 30); Check 'update screen: ends at 100%' ($pc.Count -and $pc[-1] -eq 100); Check 'update screen: the desktop never shows in between' (!($run -eq 'none') -and ($run -match 'finishing')); Start-Sleep 3; Check 'update screen: the Dock is back' ((Bars) -eq 1 -and (Seen 'DockBar')); Shot '25-updated'; Stop-Process -Id $py.Id -Force; Get-Process FabiosWindowsRemixer -ea 0 | Stop-Process -Force
}
"$script:bad failed"; exit $script:bad
