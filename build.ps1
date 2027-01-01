$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs = 'PresentationFramework','PresentationCore','WindowsBase','UIAutomationTypes','UIAutomationProvider','UIAutomationClient' | % { "/r:$fw\WPF\$_.dll" }
$refs += 'System','System.Core','System.Xaml','System.Windows.Forms','System.Drawing','System.Management','System.Data','Microsoft.CSharp','System.Xml','System.IO.Compression','System.IO.Compression.FileSystem' | % { "/r:$fw\$_.dll" }
# Bluetooth, the Wi-Fi switch and Store apps come from the parts of Windows 10 and 11 that ship with Windows itself
$refs += 'System.Runtime','System.Runtime.WindowsRuntime','System.Runtime.InteropServices.WindowsRuntime' | % { "/r:$fw\$_.dll" }
$refs += 'Foundation','Devices','Management','ApplicationModel','System','Storage','UI','Data','Networking' | % { "/r:$env:WINDIR\System32\WinMetadata\Windows.$_.winmd" }
& "$fw\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /nowarn:0649,0169 /win32icon:logo.ico /win32manifest:app.manifest /resource:logo.png,logo.png /resource:wall.jpg,wall.jpg /resource:TERMS.md,TERMS.md /resource:PRIVACY.md,PRIVACY.md $refs /out:FabiosWindowsRemixer.exe Core.cs Main.cs Bars.cs Shell.cs Files.cs Update.cs Icons.cs Connect.cs Settings.cs Extra.cs Desk.cs Setup.cs Boost.cs
if ($LASTEXITCODE) { exit 1 }
