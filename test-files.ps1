# The Files app, one feature at a time. Uses the helpers in test.ps1.
$ErrorActionPreference = 'Continue'; Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' IconsOnly 0; $d = "$env:TEMP\rxfiles"; # servers show no picture previews by default
 Remove-Item $d -Recurse -Force -ea 0; mkdir "$d\sub\inner", "$d\empty" -Force | Out-Null; 'a' > "$d\a.txt"; 'b' > "$d\b2.txt"; 'b' > "$d\b10.txt"; 'x' * 5000 > "$d\big.log"; 'deep' > "$d\sub\inner\deepfile.txt"; Copy-Item wall.jpg "$d\photo.jpg"
$auto = [Windows.Automation.AutomationElement]; function Prop($p, $v) { New-Object Windows.Automation.PropertyCondition $p, $v }
function Win { $f = Get-Process FabiosWindowsRemixer -ea 0 | ? MainWindowTitle -like 'Files - *' | select -First 1; if ($f) { $auto::FromHandle($f.MainWindowHandle) } }
function Rows { $w = Win; if (!$w) { return }; @($w.FindAll('Descendants', (Prop $auto::ControlTypeProperty $T::ListItem)) | % { $_.Current.Name }) }
function Pick($n) { $w = Win; if (!$w) { "no window for $n"; return }; $e = $w.FindFirst('Descendants', (New-Object Windows.Automation.AndCondition (Prop $auto::ControlTypeProperty $T::ListItem), (Prop $auto::NameProperty $n))); if (!$e) { "no row $n"; return }; $r = $e.Current.BoundingRectangle; Click ([int]($r.X + 60)) ([int]($r.Y + $r.Height / 2)); Start-Sleep -m 400 }
function Press($n) { $e = Ui $n $T::Button; if ($e) { $r = $e.Current.BoundingRectangle; Click ([int]($r.X + $r.Width / 2)) ([int]($r.Y + $r.Height / 2)); Start-Sleep -m 900 } else { "no button $n" } }
function RightClick($n) { Pick $n; [W]::mouse_event(8, 0, 0, 0, 0); [W]::mouse_event(16, 0, 0, 0, 0); Start-Sleep -m 900 }
function MenuPick($n) { $e = Ui $n $T::MenuItem; if ($e) { $r = $e.Current.BoundingRectangle; Click ([int]($r.X + 30)) ([int]($r.Y + $r.Height / 2)); Start-Sleep -m 900 } else { "no menu item $n"; Keys '{ESC}' } }
function Keys($k) { [Windows.Forms.SendKeys]::SendWait($k); Start-Sleep -m 900 }
function Wait($test) { for ($i = 0; $i -lt 20; $i++) { if (& $test) { return $true }; Start-Sleep -m 300 }; $false }
Start-Process $exe '--files', $d; Check 'files: opens the folder' (Wait { (Rows).Count -eq 7 }); "rows: $((Rows) -join ', ')"; Check 'files: folders first, b2 before b10' (((Rows) -join '|') -eq 'empty|sub|a.txt|b2.txt|b10.txt|big.log|photo.jpg'); Shot 'f1-list'
'n' > "$d\new.txt"; Check 'files: shows a new file by itself' (Wait { (Rows) -contains 'new.txt' }); Remove-Item "$d\new.txt"
Press 'Sort by size'; Check 'files: sort by size' ((Rows)[2] -eq 'photo.jpg'); Press 'Sort by name'
Pick 'a.txt'; Keys '{F2}'; Keys 'renamed'; Keys '{ENTER}'; Check 'files: rename' (Wait { (Test-Path "$d\renamed.txt") -and !(Test-Path "$d\a.txt") }); Start-Sleep 1; Keys '^z'; Check 'files: undo rename' (Wait { Test-Path "$d\a.txt" })
Pick 'a.txt'; Keys '^c'; Keys '^v'; Check 'files: copy and paste' (Wait { (Get-ChildItem $d -Filter 'a - Copy*').Count -eq 1 })
Pick 'a.txt'; Keys '^x'; Pick 'empty'; Keys '{ENTER}'; Keys '^v'; Check 'files: cut and paste' (Wait { (Test-Path "$d\empty\a.txt") -and !(Test-Path "$d\a.txt") }); Keys '^z'; Check 'files: undo move' (Wait { Test-Path "$d\a.txt" }); Keys '{BACKSPACE}'; Start-Sleep 1
# drag b2.txt onto the folder "sub"
$a = Ui 'b2.txt' $T::ListItem; $b2 = Ui 'sub' $T::ListItem; if ($a -and $b2) { $r = $a.Current.BoundingRectangle; $q = $b2.Current.BoundingRectangle; [W]::SetCursorPos([int]($r.X + 60), [int]($r.Y + 15)) | Out-Null; Start-Sleep -m 300; [W]::mouse_event(2, 0, 0, 0, 0); foreach ($i in 1..10) { [W]::SetCursorPos([int]($r.X + 60 + $i), [int]($r.Y + 15 + ($q.Y - $r.Y) * $i / 10)) | Out-Null; Start-Sleep -m 60 }; Start-Sleep -m 300; [W]::mouse_event(4, 0, 0, 0, 0) }
Check 'files: drag into a folder' (Wait { (Test-Path "$d\sub\b2.txt") -and !(Test-Path "$d\b2.txt") }); Start-Sleep 1; Keys '^z'; Check 'files: undo drag' (Wait { Test-Path "$d\b2.txt" })
Keys '^+n'; Keys 'made'; Keys '{ENTER}'; Check 'files: new folder' (Test-Path "$d\made")
RightClick 'sub'; Shot 'f2-menu'; MenuPick 'Compress to ZIP'; Check 'files: compress' (Wait { Test-Path "$d\sub.zip" }); Start-Sleep 1; RightClick 'sub.zip'; MenuPick 'Extract here'; Check 'files: extract' (Wait { Test-Path "$d\sub (2)\sub\inner\deepfile.txt" }); if (!(Test-Path "$d\sub (2)")) { Get-ChildItem $d | % Name }
RightClick 'big.log'; MenuPick ('More options' + [char]0x2026); Check 'files: full Windows menu' (Wait { [W]::FindWindow('#32768', [NullString]::Value) -ne [IntPtr]::Zero }); Shot 'f3-windows-menu'; Keys '{ESC}'; Keys '{ESC}'
Pick 'big.log'; Keys '%{ENTER}'; Check 'files: properties' (Wait { [W]::FindWindow('#32770', 'big Properties') -ne [IntPtr]::Zero -or [W]::FindWindow('#32770', 'big.log Properties') -ne [IntPtr]::Zero }); Shot 'f7-properties'; Keys '{ESC}'
Pick 'big.log'; Keys '{DELETE}'; Start-Sleep 1; Keys '{ENTER}'; Check 'files: to the Recycle Bin' (Wait { !(Test-Path "$d\big.log") })
Keys '^f'; Keys 'deepfile'; Keys '{ENTER}'; Check 'files: search inside folders' (Wait { (Rows) -contains 'deepfile.txt' }); Shot 'f4-search'; Keys '{ESC}'; Start-Sleep 1
Press 'Change view'; Start-Sleep 2; Check 'files: picture view' ((Rows) -contains 'photo.jpg'); Shot 'f5-tiles'; Press 'Change view'
Keys '^l'; Keys "$env:WINDIR"; Keys '{ENTER}'; Check 'files: type an address' (Wait { (Get-Process FabiosWindowsRemixer | ? MainWindowTitle -eq 'Files - Windows') }); Press 'Go to C:'; Check 'files: click the path' (Wait { (Rows) -contains 'Users' })
Keys '%{UP}'; Check 'files: This PC shows drives' (Wait { @(Rows | ? { $_ -like '*(C:)*' }).Count -gt 0 }); Shot 'f6-thispc'
$big = "$d\many"; mkdir $big | Out-Null; 1..5000 | % { [IO.File]::WriteAllText("$big\file$_.txt", 'x') }; Get-Process FabiosWindowsRemixer | ? MainWindowTitle -like 'Files - *' | Stop-Process; $sw = [Diagnostics.Stopwatch]::StartNew(); Start-Process $exe '--files', $big; $ok = Wait { (Rows).Count -gt 5 }; Check "files: 5000 files open ($($sw.ElapsedMilliseconds) ms)" $ok
Get-Process FabiosWindowsRemixer -ea 0 | ? MainWindowTitle -like 'Files - *' | Stop-Process; Remove-Item $d -Recurse -Force -ea 0
