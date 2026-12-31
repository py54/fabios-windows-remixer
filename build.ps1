$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs = 'PresentationFramework','PresentationCore','WindowsBase','UIAutomationTypes','UIAutomationProvider' | % { "/r:$fw\WPF\$_.dll" }
$refs += 'System','System.Core','System.Xaml','System.Windows.Forms','System.Drawing','System.Management','System.IO.Compression','System.IO.Compression.FileSystem' | % { "/r:$fw\$_.dll" }
& "$fw\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /nowarn:0649,0169 /win32icon:logo.ico /resource:logo.png,logo.png /resource:wall.jpg,wall.jpg $refs /out:FabiosWindowsRemixer.exe Core.cs Main.cs Bars.cs Shell.cs Files.cs Update.cs Icons.cs
if ($LASTEXITCODE) { exit 1 }
