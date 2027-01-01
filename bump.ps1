# Raises the version by one: 1.0.99 goes to 1.1.0, and 1.99.99 to 2.0.0. With -From it only says what comes next.
param($From)
$f = "$PSScriptRoot\Core.cs"; $t = [IO.File]::ReadAllText($f)
if ($From) { $v = $From } else { $v = [regex]::Match($t, 'AssemblyVersion..([0-9.]+)').Groups[1].Value }
$a, $b, $c = $v.Split('.')[0..2] | % { [int]$_ }
if (++$c -gt 99) { $c = 0; if (++$b -gt 99) { $b = 0; $a++ } }
if (!$From) { [IO.File]::WriteAllText($f, ($t -replace '(Assembly(File)?Version..)[0-9.]+', "`${1}$a.$b.$c.0"), (New-Object Text.UTF8Encoding ([IO.File]::ReadAllBytes($f)[0] -eq 0xEF))) }
"$a.$b.$c"
