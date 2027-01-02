using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
[assembly: AssemblyTitle("Fabio's Windows Remixer")]
[assembly: AssemblyProduct("Fabio's Windows Remixer")]
[assembly: AssemblyCompany("Fabio")]
[assembly: AssemblyDescription("Speeds up Windows 11 and gives it a polished glass look")]
[assembly: AssemblyVersion("1.0.22.0")]
[assembly: AssemblyFileVersion("1.0.22.0")]

namespace Remixer
{
    public class RegOp
    {
        public string Path, Name; public object Value;
        public RegOp(string p, string n, object v) { Path = p; Name = n; Value = v; }
    }

    public class Tweak
    {
        public string Id, Title, Desc;
        public bool Admin, Recommended, Restart; // Restart: only works fully after one
        public RegOp[] Ops = new RegOp[0];
        public string[] Services = new string[0];
        public Func<bool> Check;
        public Action<RegistryKey> On, Off;
        public RegistryKey Root { get { return Admin ? Registry.LocalMachine : Registry.CurrentUser; } }
        string BackupPath { get { return Core.AppKey + "\\Backup\\" + Id; } }

        // We hold a backup, so we are the one who changed it and we can undo it.
        public bool Applied { get { using (var k = Root.OpenSubKey(BackupPath)) return k != null; } }

        public bool IsSet
        {
            get
            {
                try
                {
                    foreach (var o in Ops) { var now = Core.Read(Root, o.Path, o.Name); if (o.Value == null ? now != null : !Core.Same(now, o.Value)) return false; }
                    foreach (var s in Services)
                    {
                        var v = Core.Read(Registry.LocalMachine, Core.Svc + s, "Start");
                        if (v != null && (int)v != 4) return false;
                    }
                    return Check == null || Check();
                }
                catch { return false; }
            }
        }

        public void Apply()
        {
            bool fresh = !Applied;
            if (fresh)
            {
                using (var b = Root.CreateSubKey(BackupPath))
                {
                    for (int i = 0; i < Ops.Length; i++) b.SetValue("op" + i, Core.Pack(Core.Read(Root, Ops[i].Path, Ops[i].Name)));
                    foreach (var s in Services)
                    {
                        var st = Core.Read(Registry.LocalMachine, Core.Svc + s, "Start");
                        if (st == null) continue;
                        var d = Core.Read(Registry.LocalMachine, Core.Svc + s, "DelayedAutostart");
                        b.SetValue("svc:" + s, (int)st == 2 ? (d != null && (int)d == 1 ? "delayed-auto" : "auto") : (int)st == 4 ? "disabled" : "demand");
                    }
                }
            }
            foreach (var o in Ops) using (var k = Root.CreateSubKey(o.Path)) if (o.Value == null) k.DeleteValue(o.Name, false); else k.SetValue(o.Name, o.Value);
            foreach (var s in Services)
                if (Core.Read(Registry.LocalMachine, Core.Svc + s, "Start") != null) { Core.Run("sc.exe", "config " + s + " start= disabled"); Core.Run("sc.exe", "stop " + s); }
            if (On != null)
                try { using (var b = Root.OpenSubKey(BackupPath, true)) On(b); }
                catch { if (fresh && Ops.Length == 0) Root.DeleteSubKeyTree(BackupPath, false); throw; }
        }

        public void Revert()
        {
            using (var b = Root.OpenSubKey(BackupPath))
            {
                if (b == null) return;
                for (int i = 0; i < Ops.Length; i++)
                {
                    var old = Core.Unpack(b.GetValue("op" + i) as string);
                    using (var k = Root.CreateSubKey(Ops[i].Path))
                        if (old == null) k.DeleteValue(Ops[i].Name, false); else k.SetValue(Ops[i].Name, old);
                }
                foreach (var s in Services)
                {
                    var st = b.GetValue("svc:" + s) as string;
                    if (st == null) continue;
                    Core.Run("sc.exe", "config " + s + " start= " + st);
                    if (st == "auto" || st == "delayed-auto") Core.Run("sc.exe", "start " + s);
                }
                if (Off != null) Off(b);
            }
            Root.DeleteSubKeyTree(BackupPath, false);
        }
    }

    public class StartupItem
    {
        public string Name, Detail, Where; // Where: a key of Core.Approved, or "store:<path>"
        public bool Enabled;
        public bool Admin { get { return Where.StartsWith("hklm"); } }
        public string Hint;
    }

    public static class Core
    {
        public const string AppName = "Fabio's Windows Remixer";
        public const string AppKey = "Software\\FabiosWindowsRemixer";
        public const string Svc = "SYSTEM\\CurrentControlSet\\Services\\";
        const string CV = "Software\\Microsoft\\Windows\\CurrentVersion\\";
        const string Adv = CV + "Explorer\\Advanced";
        public static readonly string ExePath = Process.GetCurrentProcess().MainModule.FileName; // read once: an update renames the running file
        public static string Target; // Setup works on the app it installs, not on itself
        public static string Exe { get { return Target ?? ExePath; } }

        public static readonly List<Tweak> Speed = new List<Tweak> {
            new Tweak { Id="boost", Title="Game boost", Desc="While a game is in front, other apps give their memory back and step aside, and the processor runs at full speed. All of it ends with the game. Music and voice chat keep working. Needs the Dock.", Recommended=true, Ops=new[] {
                new RegOp(AppKey+"\\Style","boost","On") }, On=b => ReloadBars(), Off=b => ReloadBars() },
            new Tweak { Id="power", Title="Best performance power mode", Desc="Lets the processor run at full speed, and keeps Windows\u2019 Energy saver off while plugged in. Runs warmer and uses more battery.", Recommended=true,
                Check=() => Native.GetPowerMode() == Native.BestPerformance,
                On=b => { if (b.GetValue("mode") == null) b.SetValue("mode", Native.GetPowerMode().ToString()); Native.PowerSetActiveOverlayScheme(Native.BestPerformance); More.HoldSpeed(); },
                Off=b => { Guid g; if (Guid.TryParse(b.GetValue("mode") as string, out g)) try { Native.PowerSetActiveOverlayScheme(g); } catch { } if (b.GetValue("saver") != null) More.Saving = true; } },
            new Tweak { Id="dvr", Title="Stop background game recording", Desc="Xbox Game Bar stops capturing clips while you play.", Recommended=true, Ops=new[] {
                new RegOp("System\\GameConfigStore","GameDVR_Enabled",0), new RegOp(CV+"GameDVR","AppCaptureEnabled",0) } },
            new Tweak { Id="gamemode", Title="Windows Game Mode", Desc="Gives games priority over background work.", Recommended=true, Ops=new[] {
                new RegOp("Software\\Microsoft\\GameBar","AutoGameModeEnabled",1), new RegOp("Software\\Microsoft\\GameBar","AllowAutoGameMode",1) } },
            new Tweak { Id="glass", Title="Turn off see-through effects", Desc="Less blur for the graphics chip to draw.", Recommended=true, Ops=new[] {
                new RegOp(CV+"Themes\\Personalize","EnableTransparency",0) } },
            new Tweak { Id="tips", Title="Turn off tips, ads and auto-installed apps", Desc="Stops Windows from suggesting and quietly adding apps.", Recommended=true, Ops=
                new[] { "SilentInstalledAppsEnabled","SystemPaneSuggestionsEnabled","SoftLandingEnabled","SubscribedContent-338388Enabled","SubscribedContent-338389Enabled","SubscribedContent-338393Enabled","SubscribedContent-353694Enabled","SubscribedContent-353696Enabled" }
                .Select(n => new RegOp(CV+"ContentDeliveryManager", n, 0)).ToArray() },
            new Tweak { Id="search", Title="Keep Start search on this PC", Desc="No web results or search highlights.", Recommended=true, Ops=new[] {
                new RegOp(CV+"Search","BingSearchEnabled",0), new RegOp(CV+"SearchSettings","IsDynamicSearchBoxEnabled",0) } },
            new Tweak { Id="nags", Title="Stop Windows nagging", Desc="No \u201cfinish setting up\u201d screens, personal ads or suggestions in Start and File Explorer.", Recommended=true, Ops=new[] {
                new RegOp(CV+"AdvertisingInfo","Enabled",0), new RegOp(CV+"UserProfileEngagement","ScoobeSystemSettingEnabled",0), new RegOp(Adv,"Start_IrisRecommendations",0), new RegOp(Adv,"ShowSyncProviderNotifications",0) } },
            // Nothing can squeeze the memory of the core and drivers. Only a fresh start clears it, and with fast startup Shut down keeps it.
            new Tweak { Id="lean", Title="Lowest Windows memory", Desc="Shut down really clears the core of Windows, so starting takes a few seconds longer. Turns off five helper services; Windows\u2019 own troubleshooters stop working.", Recommended=true, Admin=true, Restart=true, Ops=new[] {
                new RegOp("SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Power","HiberbootEnabled",0) }, Services=new[] { "DPS","PcaSvc","InventorySvc","whesvc","TrkWks" } },
            new Tweak { Id="browserram", Title="Browser tabs never reload", Desc="Chrome keeps your tabs loaded and Edge rests them without reloading. Memory still shrinks with Keep idle apps small.", Admin=true, Ops=new[] {
                // null takes the value away: a memory limit throws tabs out, and they load again. Same order as 1.0.20, so its undo still fits.
                new RegOp("SOFTWARE\\Policies\\Google\\Chrome","TotalMemoryLimitMb",null), new RegOp("SOFTWARE\\Policies\\Google\\Chrome","HighEfficiencyModeEnabled",0),
                new RegOp("SOFTWARE\\Policies\\Microsoft\\Edge","TotalMemoryLimitMb",null), new RegOp("SOFTWARE\\Policies\\Microsoft\\Edge","SleepingTabsEnabled",1), new RegOp("SOFTWARE\\Policies\\Microsoft\\Edge","SleepingTabsTimeout",300) } },
            new Tweak { Id="widgets", Title="Turn off Widgets", Desc="Removes the news panel and the browser processes behind it.", Recommended=true, Admin=true, Restart=true, Ops=new[] {
                new RegOp("SOFTWARE\\Policies\\Microsoft\\Dsh","AllowNewsAndInterests",0) } },
            new Tweak { Id="browsers", Title="Close browsers fully", Desc="Edge and Chrome stop running after you close them. They will say \u201cmanaged\u201d in their menus.", Recommended=true, Admin=true, Ops=new[] {
                new RegOp("SOFTWARE\\Policies\\Microsoft\\Edge","StartupBoostEnabled",0), new RegOp("SOFTWARE\\Policies\\Microsoft\\Edge","BackgroundModeEnabled",0),
                new RegOp("SOFTWARE\\Policies\\Google\\Chrome","BackgroundModeEnabled",0) } },
            new Tweak { Id="services", Title="Turn off usage reporting and offline maps", Desc="Two Windows services that games never need.", Recommended=true, Admin=true, Services=new[] { "DiagTrack","MapsBroker" } },
            new Tweak { Id="ai", Title="Turn off Copilot, Recall and Click to Do", Desc="Windows\u2019 own AI helpers don\u2019t run or take pictures of your screen.", Recommended=true, Admin=true, Restart=true, Ops=new[] {
                new RegOp("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsCopilot","TurnOffWindowsCopilot",1), new RegOp("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsAI","DisableAIDataAnalysis",1), new RegOp("SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsAI","DisableClickToDo",1) } },
            new Tweak { Id="delivery", Title="Don\u2019t send updates to other PCs", Desc="Windows gets its updates only from Microsoft and keeps your internet free for your games.", Recommended=true, Admin=true, Ops=new[] {
                new RegOp("SOFTWARE\\Policies\\Microsoft\\Windows\\DeliveryOptimization","DODownloadMode",0) } },
            new Tweak { Id="index", Title="Stop reading files for search", Desc="Windows no longer goes through your files in the background. Its own search gets slower; search in our Files keeps working.", Admin=true, Services=new[] { "WSearch" } },
            new Tweak { Id="reopen", Title="Don\u2019t reopen apps after a restart", Desc="Windows starts clean, without the apps from last time.", Recommended=true, Ops=new[] {
                new RegOp("Software\\Microsoft\\Windows NT\\CurrentVersion\\Winlogon","RestartApps",0) } },
            new Tweak { Id="storebg", Title="Block Store apps in the background", Desc="Fewer processes, but alarms and messages from Store apps won\u2019t arrive while they\u2019re closed.", Admin=true, Ops=new[] {
                new RegOp("SOFTWARE\\Policies\\Microsoft\\Windows\\AppPrivacy","LetAppsRunInBackground",2) } },
            new Tweak { Id="svchost", Title="Group Windows services together", Desc="Cuts dozens of svchost processes after a restart. If one service crashes, its group goes too.", Admin=true, Restart=true, Ops=new[] {
                new RegOp("SYSTEM\\CurrentControlSet\\Control","SvcHostSplitThresholdInKB",(int)Math.Min(int.MaxValue, Native.Memory().ullTotalPhys/1024 + 1024*1024)) } },
        };

        static readonly string[] DebloatIds = { "tips", "nags", "search", "widgets", "services", "storebg" };
        public static List<Tweak> SpeedPage { get { return Speed.Where(t => !DebloatIds.Contains(t.Id)).ToList(); } }
        public static List<Tweak> DebloatPage { get { return Speed.Where(t => DebloatIds.Contains(t.Id)).ToList(); } }

        static int AccentAbgr() { string[] a; if (!Ui.Accents.TryGetValue(Opt.Get("colour"), out a)) a = Ui.Accents["Blue"]; int c = Convert.ToInt32(a[0].Substring(1), 16); return unchecked((int)0xFF000000) | (c & 0xFF) << 16 | (c & 0xFF00) | (c >> 16 & 0xFF); }
        public static readonly List<Tweak> Look = new List<Tweak> {
            new Tweak { Id="bars", Title="Glass desktop", Desc="A Dock, top bar, Start menu, quick settings and Files app in place of the Windows ones. Hides in full-screen games.", Recommended=true,
                Check=() => BarsRunning,
                On=b => { SetBarsAutostart(Autostart); StartBars(); }, Off=b => { SetBarsAutostart(false); OpenFolders(false); StopBars(); } },
            new Tweak { Id="wall", Title="Remix wallpaper", Desc="Soft colour waves. Your current wallpaper comes back when you undo.", Recommended=true,
                Check=() => string.Equals(Read(Registry.CurrentUser,"Control Panel\\Desktop","WallPaper") as string, WallFile, StringComparison.OrdinalIgnoreCase),
                On=b => { if (b.GetValue("old") == null) b.SetValue("old", Read(Registry.CurrentUser,"Control Panel\\Desktop","WallPaper") as string ?? "");
                    Directory.CreateDirectory(Path.GetDirectoryName(WallFile)); File.WriteAllBytes(WallFile, Resource("wall.jpg")); Native.SystemParametersInfo(20, 0, WallFile, 3); },
                Off=b => { Native.SystemParametersInfo(20, 0, b.GetValue("old") as string ?? "", 3); try { Directory.Delete(Path.GetDirectoryName(WallFile), true); } catch { } } },
            new Tweak { Id="desk", Title="Tidy desktop", Desc="The same number of icons on every screen, each in its own place. They stay there when you use a bigger screen.", Recommended=true,
                Check=() => Desk.On, On=Desk.TurnOn, Off=Desk.TurnOff },
            new Tweak { Id="taskbar", Title="Clean, centred taskbar", Desc="Hides the search box and Task View button. Handy without the Dock.", Recommended=true, Ops=new[] {
                new RegOp(Adv,"TaskbarAl",1), new RegOp(Adv,"ShowTaskViewButton",0), new RegOp(CV+"Search","SearchboxTaskbarMode",0) } },
            new Tweak { Id="titles", Title="Matching app windows", Desc="Title bars and borders of your other apps use your Remixer colour.", Ops=new[] {
                new RegOp("Software\\Microsoft\\Windows\\DWM","ColorPrevalence",1), new RegOp("Software\\Microsoft\\Windows\\DWM","AccentColor",AccentAbgr()) } },
            new Tweak { Id="light", Title="Light appearance", Desc="Bright windows and menus.", Ops=new[] {
                new RegOp(CV+"Themes\\Personalize","AppsUseLightTheme",1), new RegOp(CV+"Themes\\Personalize","SystemUsesLightTheme",1) } },
        };

        // ---- Debloat: apps that come with Windows. Removing one only affects this account, and the Store can bring it back.
        public class Bloat { public string Id, Name; public bool Suggested; }
        static readonly string[] BloatList = { "+Microsoft.BingNews|News", "+Microsoft.News|News", "+Microsoft.BingSearch|Bing Search", "+Microsoft.GetHelp|Get Help", "+Microsoft.Getstarted|Tips", "+Microsoft.MicrosoftSolitaireCollection|Solitaire", "+Microsoft.MicrosoftOfficeHub|Microsoft 365", "+Microsoft.WindowsFeedbackHub|Feedback Hub", "+Microsoft.MixedReality.Portal|Mixed Reality Portal", "+Microsoft.Microsoft3DViewer|3D Viewer", "+Microsoft.549981C3F5F10|Cortana", "+Microsoft.Wallet|Pay", "+Microsoft.Windows.DevHome|Dev Home", "+Microsoft.Copilot|Copilot", "+king.com.CandyCrushSaga|Candy Crush", "+king.com.CandyCrushSodaSaga|Candy Crush Soda", "+MicrosoftCorporationII.MicrosoftFamily|Family",
            "Microsoft.BingWeather|Weather", "Microsoft.WindowsMaps|Maps", "Microsoft.People|People", "Microsoft.MSPaint|Paint 3D", "Microsoft.SkypeApp|Skype", "Microsoft.YourPhone|Phone Link", "Clipchamp.Clipchamp|Clipchamp", "Microsoft.Todos|Microsoft To Do", "Microsoft.PowerAutomateDesktop|Power Automate", "MicrosoftCorporationII.QuickAssist|Quick Assist", "Microsoft.ZuneVideo|Movies and TV", "microsoft.windowscommunicationsapps|Mail and Calendar", "Microsoft.OutlookForWindows|Outlook (new)", "Microsoft.Office.OneNote|OneNote for Windows 10", "Microsoft.XboxApp|Xbox Console Companion" };
        const string RemovedKey = AppKey + "\\Removed";
        // Windows' own list. The registry copy keeps leftovers. The script goes in encoded, so nothing in it needs quoting.
        static HashSet<string> Installed(string first = "")
        {
            var code = Convert.ToBase64String(Encoding.Unicode.GetBytes("$ProgressPreference='SilentlyContinue'; " + first + " (Get-AppxPackage).Name"));
            using (var p = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -OutputFormat Text -EncodedCommand " + code) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
            {
                var l = p.StandardOutput.ReadToEnd().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries); p.WaitForExit();
                if (l.Length == 0) throw new InvalidOperationException("Windows didn\u2019t list its apps."); return new HashSet<string>(l, StringComparer.OrdinalIgnoreCase);
            }
        }
        public static List<Bloat> ListBloat() { var all = Installed(); return BloatList.Select(x => new { p = x.TrimStart('+').Split('|'), s = x[0] == '+' }).Where(x => all.Contains(x.p[0])).Select(x => new Bloat { Id = x.p[0], Name = x.p[1], Suggested = x.s }).ToList(); }
        public static Dictionary<string, string> RemovedBloat() { var d = new Dictionary<string, string>(); using (var k = Registry.CurrentUser.OpenSubKey(RemovedKey)) if (k != null) foreach (var n in k.GetValueNames()) d[n] = (string)k.GetValue(n); return d; }
        public static void ForgetBloat(string id) { using (var k = Registry.CurrentUser.CreateSubKey(RemovedKey)) k.DeleteValue(id, false); }
        // Returns the names Windows wouldn't remove.
        public static List<string> RemoveBloat(List<Bloat> apps)
        {
            var still = Installed(string.Join(" ", apps.Select(a => "Get-AppxPackage -Name '" + a.Id + "' | Remove-AppxPackage;")));
            using (var k = Registry.CurrentUser.CreateSubKey(RemovedKey)) foreach (var a in apps) if (!still.Contains(a.Id)) k.SetValue(a.Id, a.Name);
            return apps.Where(a => still.Contains(a.Id)).Select(a => a.Name).ToList();
        }

        const string Cls = "Software\\Classes\\CLSID\\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}";
        public static readonly List<Tweak> Explorer = new List<Tweak> {
            new Tweak { Id="ext", Title="Show file endings", Desc="See .png, .exe and .zip after file names.", Ops=new[] { new RegOp(Adv,"HideFileExt",0) } },
            new Tweak { Id="hidden", Title="Show hidden files", Desc="Useful for things like the AppData folder.", Ops=new[] { new RegOp(Adv,"Hidden",1) } },
            new Tweak { Id="thispc", Title="Open to This PC", Desc="Start with your drives instead of Home.", Ops=new[] { new RegOp(Adv,"LaunchTo",1) } },
            new Tweak { Id="compact", Title="Compact rows", Desc="Fits more files on screen.", Ops=new[] { new RegOp(Adv,"UseCompactMode",1) } },
            new Tweak { Id="menu", Title="Full right-click menu", Desc="No more \u201cShow more options\u201d. Works after you sign in again.",
                Check=() => { using (var k = Registry.CurrentUser.OpenSubKey(Cls + "\\InprocServer32")) return k != null; },
                On=b => { using (var k = Registry.CurrentUser.CreateSubKey(Cls + "\\InprocServer32")) k.SetValue("", ""); }, Off=b => Registry.CurrentUser.DeleteSubKeyTree(Cls, false) },
        };
        public static IEnumerable<Tweak> Everything { get { return Speed.Concat(Look).Concat(Explorer); } }

        // Your own picture takes the place of the Remix one, so that switch goes off first.
        public static bool SetWallpaper(string file) { var remix = Look.First(t => t.Id == "wall"); if (remix.Applied) remix.Revert(); return Native.SystemParametersInfo(20, 0, file, 3); }
        // The last few you used, then the ones that come with Windows.
        public static List<string> Wallpapers()
        {
            var l = Enumerable.Range(0, 5).Select(i => Read(Registry.CurrentUser, CV + "Explorer\\Wallpapers", "BackgroundHistoryPath" + i) as string).ToList();
            try { l.AddRange(Directory.GetFiles(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Web\\Wallpaper"), "*.jpg", SearchOption.AllDirectories)); } catch { }
            return l.Where(f => !string.IsNullOrEmpty(f) && File.Exists(f)).Distinct(StringComparer.OrdinalIgnoreCase).Take(12).ToList();
        }
        static string WallFile { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FabiosWindowsRemixer\\wallpaper.jpg"); } }

        public static byte[] Resource(string n)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(n)) { var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); }
        }
        public static object Read(RegistryKey root, string path, string name) { using (var k = root.OpenSubKey(path)) return k == null ? null : k.GetValue(name); }
        public static bool Same(object a, object b) { return a != null && a.ToString() == b.ToString(); }
        public static string Pack(object v) { return v == null ? "none" : v is int ? "d:" + v : "s:" + v; }
        public static object Unpack(string s) { return s == null || s == "none" ? null : s.StartsWith("d:") ? (object)int.Parse(s.Substring(2)) : s.Substring(2); }
        public static void Run(string f, string a)
        {
            try { using (var p = Process.Start(new ProcessStartInfo(f, a) { UseShellExecute = false, CreateNoWindow = true })) p.WaitForExit(20000); } catch { }
        }
        public static void Open(string f, string a = "")
        {
            try { Process.Start(new ProcessStartInfo(f, a) { UseShellExecute = true }); } catch { }
        }

        // ---- Dock and menu bar process
        public const string BarsMutex = "FabiosWindowsRemixerBars", BarsStop = "FabiosWindowsRemixerStop", BarsReload = "FabiosWindowsRemixerReload";
        public static void ReloadBars() { EventWaitHandle e; if (EventWaitHandle.TryOpenExisting(BarsReload, out e)) { e.Set(); e.Dispose(); } }
        public static bool BarsRunning { get { Mutex m; if (!Mutex.TryOpenExisting(BarsMutex, out m)) return false; m.Dispose(); return true; } }
        // Your choice on the Customize page. On unless you turn it off.
        public static bool Autostart
        {
            get { return Opt.Is("autostart", "On") && IsApproved(Registry.CurrentUser, "hkcu", "FabiosWindowsRemixer"); }
            set { Opt.Set("autostart", value ? "On" : "Off"); if (value) SetStartup("hkcu", "FabiosWindowsRemixer", true); if (Look[0].Applied) SetBarsAutostart(value); }
        }
        static readonly string[] Waits = { "StartupDelayInMSec", "WaitForIdleState" };
        public static void SetBarsAutostart(bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(CV + "Run"))
                if (on) k.SetValue("FabiosWindowsRemixer", "\"" + Exe + "\" --bars --boot"); else k.DeleteValue("FabiosWindowsRemixer", false);
            // Windows holds startup apps back for a while, and you would look at the old desktop until then. What was set before comes back with "off".
            using (var mine = Registry.CurrentUser.CreateSubKey(AppKey)) using (var k = Registry.CurrentUser.CreateSubKey(CV + "Explorer\\Serialize")) foreach (var n in Waits)
                {
                    var was = mine.GetValue("Was" + n) as string; if (on) { if (was == null) mine.SetValue("Was" + n, Pack(k.GetValue(n))); k.SetValue(n, 0); continue; }
                    if (was == null) continue; var old = Unpack(was); if (old == null) k.DeleteValue(n, false); else k.SetValue(n, old); mine.DeleteValue("Was" + n, false);
                }
        }
        // A double click on a folder, a drive, This PC or your own folder opens our Files, anywhere in Windows. Only for this account, and not if another app already took that place.
        static readonly string[][] Opens = { new[] { "Directory", "\"%1\"" }, new[] { "Drive", "\"%1\\\"" }, new[] { "CLSID\\{20D04FE0-3AEA-1069-A2D8-08002B30309D}", "::pc" }, new[] { "CLSID\\{59031A47-3F72-44A7-89C5-5595FE6B30EE}", "" } };
        public static void OpenFolders(bool on)
        {
            bool changed = false; foreach (var o in Opens) try
                {
                    var path = "Software\\Classes\\" + o[0] + "\\shell"; bool ours = Read(Registry.CurrentUser, path + "\\open", "Remixer") != null; var run = "\"" + Exe + "\" --files " + o[1];
                    if (on ? ours && Read(Registry.CurrentUser, path + "\\open\\command", "") as string == run : !ours) continue;
                    using (var k = Registry.CurrentUser.CreateSubKey(path))
                    {
                        if (on && !ours) { using (var x = k.OpenSubKey("open")) if (x != null) continue; }
                        if (on) using (var x = k.CreateSubKey("open")) using (var c = x.CreateSubKey("command")) { if (!ours) x.SetValue("Remixer", Pack(k.GetValue(""))); c.SetValue("", run); k.SetValue("", "open"); }
                        else { var old = Unpack(Read(Registry.CurrentUser, path + "\\open", "Remixer") as string); k.DeleteSubKeyTree("open", false); if (old == null) k.DeleteValue("", false); else k.SetValue("", old); }
                        changed = true;
                    }
                }
                catch (Exception) { } // a folder that opens in Windows Explorer is no reason to stop the Dock
            if (changed) Native.SHChangeNotify(0x8000000, 0, IntPtr.Zero, IntPtr.Zero);
        }
        public static void StartBars()
        {
            if (BarsRunning) return;
            Open(Exe, "--bars");
            for (int i = 0; i < 40 && !BarsRunning; i++) Thread.Sleep(100);
        }
        public static void StopBars()
        {
            EventWaitHandle e; if (EventWaitHandle.TryOpenExisting(BarsStop, out e)) { e.Set(); e.Dispose(); }
            for (int i = 0; i < 40 && BarsRunning; i++) Thread.Sleep(100);
            RestoreTaskbar();
        }
        // Windows slides the taskbar back in at the bottom edge, so hiding it isn't enough: it is also made fully see-through and click-through.
        public static void HideTaskbar()
        {
            var tray = Native.FindWindow("Shell_TrayWnd", null); if (tray == IntPtr.Zero) return;
            using (var k = Registry.CurrentUser.CreateSubKey(AppKey))
            {
                if (k.GetValue("TaskbarState") == null) k.SetValue("TaskbarState", Native.GetTaskbarState());
                int ex = Native.GetWindowLong(tray, -20); if (k.GetValue("TaskbarStyle") == null) k.SetValue("TaskbarStyle", ex);
                if ((ex & 0x80020) != 0x80020) Native.SetWindowLong(tray, -20, ex | 0x80020); Native.SetLayeredWindowAttributes(tray, 0, 0, 2);
            }
            if (Native.GetTaskbarState() != 1) Native.SetTaskbarState(1);
            Native.ShowWindow(tray, 0);
        }
        public static void RestoreTaskbar()
        {
            var tray = Native.FindWindow("Shell_TrayWnd", null);
            using (var k = Registry.CurrentUser.CreateSubKey(AppKey))
            {
                var ex = k.GetValue("TaskbarStyle"); if (ex != null && tray != IntPtr.Zero) { Native.SetLayeredWindowAttributes(tray, 0, 255, 2); Native.SetWindowLong(tray, -20, (int)ex); k.DeleteValue("TaskbarStyle", false); }
                if (tray != IntPtr.Zero && !Native.IsWindowVisible(tray)) Native.ShowWindow(tray, 5);
                var v = k.GetValue("TaskbarState"); if (v == null) return;
                Native.SetTaskbarState((int)v); k.DeleteValue("TaskbarState", false);
            }
        }

        // Runs beside the Dock. If the Dock is ever killed, this gives the taskbar back.
        public static int Guard(int pid)
        {
            Native.Trim(); try { using (var p = Process.GetProcessById(pid)) p.WaitForExit(); } catch (ArgumentException) { }
            if (!BarsRunning) { Boost.PowerBack(); if (Read(Registry.CurrentUser, AppKey, "TaskbarState") != null) RestoreTaskbar(); }
            return 0;
        }

        // ---- Uninstall: put everything back first, then remove the app.
        public const string UninstallKey = CV + "Uninstall\\FabiosWindowsRemixer";
        public static void ListInWindows()
        {
            using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", AppName); k.SetValue("DisplayIcon", Exe); k.SetValue("DisplayVersion", FileVersionInfo.GetVersionInfo(Exe).ProductVersion); k.SetValue("InstallLocation", Path.GetDirectoryName(Exe)); k.SetValue("Publisher", "Fabio");
                k.SetValue("UninstallString", "\"" + Exe + "\" --uninstall"); k.SetValue("QuietUninstallString", "\"" + Exe + "\" --uninstall --quiet"); k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1);
            }
        }
        // In Start and, if wanted, on the desktop. Setup makes them, Uninstall takes them away.
        static readonly Environment.SpecialFolder[] Spots = { Environment.SpecialFolder.Programs, Environment.SpecialFolder.DesktopDirectory };
        static string Link(Environment.SpecialFolder f) { return Path.Combine(Environment.GetFolderPath(f), AppName + ".lnk"); }
        public static void Shortcuts(bool desktop)
        {
            dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            foreach (var f in Spots) if (desktop || f != Environment.SpecialFolder.DesktopDirectory) { dynamic l = sh.CreateShortcut(Link(f)); l.TargetPath = Exe; l.WorkingDirectory = Path.GetDirectoryName(Exe); l.Save(); }
        }
        public static void CloseWindows()
        {
            int me = Process.GetCurrentProcess().Id;
            foreach (var w in Native.AppWindows()) if (w.Pid != me && string.Equals(Native.PathOf(w.Pid), Exe, StringComparison.OrdinalIgnoreCase)) Native.PostMessage(w.Hwnd, 0x10, IntPtr.Zero, IntPtr.Zero);
        }
        // Null means it worked and the caller should close now. Otherwise nothing was removed, so it can be tried again.
        public static string Uninstall()
        {
            var note = Commit(new List<Tweak>(), Everything.Where(t => t.Applied).ToList(), new List<StartupItem>());
            var left = Everything.Where(t => t.Applied).Select(t => t.Title).ToList();
            if (left.Count > 0) return "Not uninstalled yet. Still to put back: " + string.Join(", ", left) + ". " + note;
            SetBarsAutostart(false); OpenFolders(false); StopBars(); Desk.PutAllBack();
            Registry.CurrentUser.DeleteSubKeyTree(AppKey, false); Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
            CloseWindows(); foreach (var f in Spots) try { File.Delete(Link(f)); } catch { }
            var dir = Path.GetDirectoryName(Exe); bool ours = Path.GetFileName(dir).Equals("FabiosWindowsRemixer", StringComparison.OrdinalIgnoreCase); // rmdir only takes an empty folder
            // A running file can't delete itself, so Windows does it a moment after we close.
            Process.Start(new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 4 >nul & del /q \"" + Exe + "\" \"" + Exe + ".old\"" + (ours ? " & rmdir \"" + dir + "\"" : "")) { UseShellExecute = false, CreateNoWindow = true });
            return null;
        }

        // ---- Applying changes. Admin ones run in one elevated copy of this app, so there is a single prompt.
        public static string Commit(List<Tweak> on, List<Tweak> off, List<StartupItem> startup)
        {
            int bad = 0; var failed = new List<string>();
            foreach (var t in off.Where(x => !x.Admin)) try { t.Revert(); } catch { failed.Add(t.Title); }
            foreach (var t in on.Where(x => !x.Admin)) try { t.Apply(); } catch { failed.Add(t.Title); }
            foreach (var s in startup.Where(x => !x.Admin)) try { SetStartup(s.Where, s.Name, s.Enabled); } catch { failed.Add(s.Name); }
            var args = new List<string>();
            args.AddRange(off.Where(x => x.Admin).Select(x => "off:" + x.Id));
            args.AddRange(on.Where(x => x.Admin).Select(x => "on:" + x.Id));
            args.AddRange(startup.Where(x => x.Admin).Select(x => "st:" + x.Where + ":" + (x.Enabled ? 1 : 0) + ":" + Convert.ToBase64String(Encoding.UTF8.GetBytes(x.Name))));
            string note = null;
            if (args.Count > 0)
            {
                try
                {
                    using (var p = Process.Start(new ProcessStartInfo(Exe, "--admin " + string.Join(" ", args)) { UseShellExecute = true, Verb = "runas" })) { p.WaitForExit(); bad += p.ExitCode; }
                }
                catch { note = on.Concat(off).All(t => t.Admin) && startup.All(s => s.Admin) ? "Nothing changed. Windows needs your OK on the admin prompt." : "Done, except the admin ones, which need your OK on the prompt."; }
            }
            // Every open window has to answer, and slow ones take seconds, so the switch doesn't wait. Not a background thread: an uninstall must finish it.
            new Thread(() => { Native.Broadcast("ImmersiveColorSet"); Native.Broadcast("TraySettings"); Native.Broadcast("Policy"); }).Start();
            if (bad > 0) failed.Add(bad + " admin");
            if (failed.Count > 0) return "Everything is done except: " + string.Join(", ", failed) + (note != null ? ", and the admin changes" : "") + ".";
            return note;
        }

        public static int AdminMain(IEnumerable<string> args)
        {
            int bad = 0;
            foreach (var a in args)
                try
                {
                    var p = a.Split(new[] { ':' }, 4);
                    if (p[0] == "on") Speed.First(t => t.Admin && t.Id == p[1]).Apply();
                    else if (p[0] == "off") Speed.First(t => t.Admin && t.Id == p[1]).Revert();
                    else if (p[0] == "cache") { if (!Native.EmptyCache()) bad++; }
                    else if (p[0] == "signout") { if (!Native.SignOut(int.Parse(p[1]))) bad++; }
                    else if (p[0] == "st") SetStartup(p[1], Encoding.UTF8.GetString(Convert.FromBase64String(p[3])), p[2] == "1");
                }
                catch { bad++; }
            return bad;
        }

        // ---- Startup apps, using the same on/off switches as Task Manager
        const string App = CV + "Explorer\\StartupApproved\\";
        static readonly Dictionary<string, string> Approved = new Dictionary<string, string> { { "hkcu", App + "Run" }, { "hklm", App + "Run" }, { "hklm32", App + "Run32" }, { "folder", App + "StartupFolder" }, { "hklmfolder", App + "StartupFolder" } };
        const string StoreRoot = "Software\\Classes\\Local Settings\\Software\\Microsoft\\Windows\\CurrentVersion\\AppModel\\SystemAppData";
        static readonly string[] CanStop = { "onedrive", "discord", "steam", "epicgames", "spotify", "edgeautolaunch", "googlechromeautolaunch", "teams", "skype", "adobe", "opera", "brave", "riot", "eadm", "ea app", "ubisoft", "battle.net", "copilot", "phonelink", "yourphone", "docker", "canva", "figma", "notion", "zoom", "whatsapp", "telegram", "lunar", "overwolf", "medal", "muse", "itunes", "cortana", "lghub", "gog" };
        static readonly string[] Keep = { "securityhealth", "rtkaud", "realtek", "synaptics", "lenovo", "igfx", "tphk", "fingerprint" };

        public static List<StartupItem> ListStartup()
        {
            var l = new List<StartupItem>();
            Action<RegistryKey, string, string> run = (root, path, where) =>
            {
                using (var k = root.OpenSubKey(path)) if (k != null) foreach (var n in k.GetValueNames())
                    if (n != "" && n != "FabiosWindowsRemixer") l.Add(new StartupItem { Name = n, Detail = Convert.ToString(k.GetValue(n)), Where = where, Enabled = IsApproved(root, where, n) });
            };
            run(Registry.CurrentUser, CV + "Run", "hkcu");
            run(Registry.LocalMachine, CV + "Run", "hklm");
            run(Registry.LocalMachine, "SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Run", "hklm32");
            Action<Environment.SpecialFolder, RegistryKey, string> folder = (f, root, where) =>
            {
                var d = Environment.GetFolderPath(f); if (d == "" || !Directory.Exists(d)) return;
                foreach (var p in Directory.GetFiles(d)) if (!p.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase))
                    l.Add(new StartupItem { Name = Path.GetFileName(p), Detail = p, Where = where, Enabled = IsApproved(root, where, Path.GetFileName(p)) });
            };
            folder(Environment.SpecialFolder.Startup, Registry.CurrentUser, "folder");
            folder(Environment.SpecialFolder.CommonStartup, Registry.LocalMachine, "hklmfolder");
            try
            {
                using (var r = Registry.CurrentUser.OpenSubKey(StoreRoot)) if (r != null) foreach (var pkg in r.GetSubKeyNames())
                    using (var pk = r.OpenSubKey(pkg)) foreach (var task in pk.GetSubKeyNames())
                        using (var tk = pk.OpenSubKey(task))
                        {
                            var st = tk.GetValue("State") as int?; if (st == null || st > 2) continue;
                            var name = pkg.Split('_')[0]; name = name.Substring(name.LastIndexOf('.') + 1);
                            l.Add(new StartupItem { Name = name, Detail = "Microsoft Store app", Where = "store:" + pkg + "\\" + task, Enabled = st == 2 });
                        }
            }
            catch { }
            foreach (var i in l)
            {
                var s = (i.Name + " " + i.Detail).ToLowerInvariant();
                i.Hint = Keep.Any(s.Contains) ? "Keep on" : CanStop.Any(s.Contains) ? "Fine to turn off" : null;
            }
            return l.OrderByDescending(x => x.Enabled).ThenBy(x => x.Hint == "Fine to turn off" ? 0 : x.Hint == null ? 1 : 2).ThenBy(x => x.Name).ToList();
        }
        static bool IsApproved(RegistryKey root, string where, string name) { var b = Read(root, Approved[where], name) as byte[]; return b == null || b.Length == 0 || (b[0] & 1) == 0; }
        public static void SetStartup(string where, string name, bool on)
        {
            if (where.StartsWith("store:")) { using (var k = Registry.CurrentUser.OpenSubKey(StoreRoot + "\\" + where.Substring(6), true)) k.SetValue("State", on ? 2 : 1); return; }
            var b = new byte[12]; b[0] = (byte)(on ? 2 : 3);
            if (!on) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(b, 4);
            using (var k = (where.StartsWith("hklm") ? Registry.LocalMachine : Registry.CurrentUser).CreateSubKey(Approved[where])) k.SetValue(name, b, RegistryValueKind.Binary);
        }

        // ---- Other accounts still signed in. Windows only lets an admin sign them out.
        public static string SignOut(int session)
        {
            try { using (var p = Process.Start(new ProcessStartInfo(Exe, "--admin signout:" + session) { UseShellExecute = true, Verb = "runas" })) { p.WaitForExit(); return p.ExitCode == 0 ? null : "Windows couldn\u2019t sign that account out."; } }
            catch { return "Nothing changed. Windows needs your OK on the admin prompt."; }
        }

        // ---- Everything that runs, for our own Task Manager. One question to Windows for all of it, so looking costs next to nothing.
        public class Running { public string Key, Name, File; public long Bytes; public double Cpu; public bool System, Other; public List<int> Pids = new List<int>(); public string Path; }
        static Dictionary<int, long> spent = new Dictionary<int, long>(); static long asked; static readonly Dictionary<string, string> called = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); static readonly object looking = new object();
        public static List<Running> ListRunning()
        {
            lock (looking)
            {
                var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows); int mine = Native.SessionOf(Process.GetCurrentProcess().Id); long now = Stopwatch.GetTimestamp(); double took = (now - asked) * 1e7 / Stopwatch.Frequency * Environment.ProcessorCount;
                var shown = new HashSet<string>(Native.AppWindows().Select(w => Native.PathOf(w.Pid) ?? ""), StringComparer.OrdinalIgnoreCase); var d = new Dictionary<string, Running>(); var next = new Dictionary<int, long>();
                foreach (var p in Native.Processes())
                {
                    if (p.Pid == 0) continue; var path = Native.PathOf(p.Pid); bool other = p.Session != mine && p.Session != 0;
                    // Notepad and the like live in the Windows folder too, but with a window they are yours to close. These three hold up the desktop and Store apps.
                    bool sys = p.Session != mine || path == null || path.StartsWith(win, StringComparison.OrdinalIgnoreCase) && (!shown.Contains(path) || new[] { "explorer.exe", "applicationframehost.exe", "textinputhost.exe" }.Contains(p.Name.ToLowerInvariant()));
                    var key = (path ?? p.Name).ToLowerInvariant() + (other ? "|" + p.Session : sys ? "|" : ""); Running r;
                    if (!d.TryGetValue(key, out r))
                    {
                        string name = null; if (path != null && !called.TryGetValue(path, out name)) { try { name = FileVersionInfo.GetVersionInfo(path).FileDescription; } catch { } called[path] = name; }
                        if (p.Name.Equals("svchost.exe", StringComparison.OrdinalIgnoreCase)) name = "Windows services"; d[key] = r = new Running { Key = key, Path = path, File = p.Name, System = sys, Other = other, Name = string.IsNullOrWhiteSpace(name) ? p.Name.Replace(".exe", "") : name.Trim() };
                    }
                    long before; r.Pids.Add(p.Pid); r.Bytes += p.Bytes; next[p.Pid] = p.Time; if (asked != 0 && spent.TryGetValue(p.Pid, out before) && p.Time > before) r.Cpu += (p.Time - before) * 100 / took;
                }
                spent = next; asked = now; return d.Values.ToList();
            }
        }
        // The files Windows keeps in memory. Needs admin.
        public static string EmptyCache()
        {
            try { using (var p = Process.Start(new ProcessStartInfo(Exe, "--admin cache") { UseShellExecute = true, Verb = "runas" })) { p.WaitForExit(); return p.ExitCode == 0 ? null : "Windows didn\u2019t allow that."; } }
            catch { return "Nothing changed. Windows needs your OK on the admin prompt."; }
        }
        // For an app that didn't close when asked.
        public static bool End(Running r)
        {
            bool all = true; foreach (var id in r.Pids) try { using (var p = Process.GetProcessById(id)) if (string.Equals(Native.PathOf(id), r.Path, StringComparison.OrdinalIgnoreCase)) p.Kill(); } catch (ArgumentException) { } catch { all = false; } return all;
        }

        // ---- Apps running right now
        public class AppGroup { public string Name, File, Path; public long Bytes; public List<int> Pids = new List<int>(); }
        public static List<AppGroup> ListApps()
        {
            var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var me = Process.GetCurrentProcess(); var d = new Dictionary<string, AppGroup>();
            int mine = Native.SessionOf(me.Id);
            foreach (var pid in Native.ProcessIds())
            {
                if (pid == me.Id || Native.SessionOf(pid) != mine) continue;
                long bytes; var path = Native.PathOf(pid, out bytes);
                if (path == null || path.StartsWith(win, StringComparison.OrdinalIgnoreCase) || path.Equals(Exe, StringComparison.OrdinalIgnoreCase)) continue;
                AppGroup g; var key = path.ToLowerInvariant();
                if (!d.TryGetValue(key, out g))
                {
                    string desc = null; try { desc = FileVersionInfo.GetVersionInfo(path).FileDescription; } catch { }
                    d[key] = g = new AppGroup { Path = path, File = Path.GetFileName(path), Name = string.IsNullOrWhiteSpace(desc) ? Path.GetFileNameWithoutExtension(path) : desc.Trim() };
                }
                g.Pids.Add(pid); g.Bytes += bytes;
            }
            return d.Values.Where(g => g.Bytes > 5 << 20).OrderByDescending(g => g.Bytes).ToList();
        }
        // Asks each window to close first. Anything still showing a window (say, a save prompt) is left alone.
        public static List<string> CloseApps(List<AppGroup> apps)
        {
            var pids = new HashSet<int>(apps.SelectMany(a => a.Pids));
            foreach (var w in Native.AppWindows()) if (pids.Contains(w.Pid)) Native.PostMessage(w.Hwnd, 0x10, IntPtr.Zero, IntPtr.Zero);
            for (int i = 0; i < 16; i++) { Thread.Sleep(250); if (!Native.AppWindows().Any(w => pids.Contains(w.Pid))) break; }
            var open = new HashSet<int>(Native.AppWindows().Select(w => w.Pid)); var left = new List<string>();
            foreach (var a in apps)
            {
                if (a.Pids.Any(open.Contains)) { left.Add(a.Name); continue; }
                foreach (var id in a.Pids) try { using (var p = Process.GetProcessById(id)) if (string.Equals(Native.PathOf(id), a.Path, StringComparison.OrdinalIgnoreCase)) p.Kill(); } catch { }
            }
            return left;
        }
    }

    public static class Native
    {
        public static readonly Guid BestPerformance = new Guid("ded574b5-45a0-4f42-8737-46345c09c238");
        [DllImport("powrprof.dll")] static extern uint PowerGetActualOverlayScheme(out Guid g);
        [DllImport("powrprof.dll", EntryPoint = "PowerSetActiveOverlayScheme")] static extern uint SetOverlay(Guid g);
        public static void PowerSetActiveOverlayScheme(Guid g) { if (SetOverlay(g) != 0) throw new InvalidOperationException(); }
        public static Guid GetPowerMode() { Guid g; try { return PowerGetActualOverlayScheme(out g) == 0 ? g : Guid.Empty; } catch { return Guid.Empty; } }
        [DllImport("powrprof.dll")] public static extern bool SetSuspendState(bool hib, bool force, bool noWake);
        [DllImport("user32.dll")] public static extern bool LockWorkStation();

        [StructLayout(LayoutKind.Sequential)] public class MEMSTAT { public uint dwLength = 64, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, a, b, c, d, e; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] MEMSTAT m);
        public static MEMSTAT Memory() { var m = new MEMSTAT(); GlobalMemoryStatusEx(m); return m; }
        [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr h, IntPtr min, IntPtr max);
        // Hands memory we aren't using back to Windows. It comes back by itself when needed.
        public static void Trim() { GC.Collect(); GC.WaitForPendingFinalizers(); SetProcessWorkingSetSize((IntPtr)(-1), (IntPtr)(-1), (IntPtr)(-1)); }
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        static long li, lt;
        public static int Cpu() { long i, k, u; GetSystemTimes(out i, out k, out u); long t = k + u, dt = t - lt, di = i - li; bool first = lt == 0; lt = t; li = i; return first || dt <= 0 ? 0 : (int)Math.Max(0, Math.Min(100, 100 - di * 100 / dt)); }
        [DllImport("kernel32.dll")] static extern bool K32EnumProcesses([Out] int[] ids, int cb, out int used);
        public static int[] ProcessIds() { var a = new int[4096]; int n; return K32EnumProcesses(a, a.Length * 4, out n) ? a.Take(n / 4).ToArray() : new int[0]; }
        public static int ProcessCount() { return ProcessIds().Length; }
        public struct Proc { public int Pid, Session; public string Name; public long Bytes, Full, Time; }
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int what, IntPtr buf, int size, out int need);
        // Bytes is the same number Task Manager shows. The offsets are those of 64-bit Windows, and Windows 11 has no other.
        public static List<Proc> Processes()
        {
            var l = new List<Proc>(); int size = 1 << 20, need; var b = Marshal.AllocHGlobal(size); try
            {
                while (NtQuerySystemInformation(5, b, size, out need) == unchecked((int)0xC0000004)) { Marshal.FreeHGlobal(b); b = IntPtr.Zero; size = need + 65536; b = Marshal.AllocHGlobal(size); }
                for (var p = b; ;)
                {
                    int len = Marshal.ReadInt16(p, 56); l.Add(new Proc { Bytes = Marshal.ReadInt64(p, 8), Full = Marshal.ReadInt64(p, 144), Time = Marshal.ReadInt64(p, 40) + Marshal.ReadInt64(p, 48), Name = len == 0 ? "Idle" : Marshal.PtrToStringUni(Marshal.ReadIntPtr(p, 64), len / 2), Pid = (int)Marshal.ReadInt64(p, 80), Session = Marshal.ReadInt32(p, 100) });
                    int step = Marshal.ReadInt32(p); if (step == 0) break; p += step;
                }
            }
            finally { Marshal.FreeHGlobal(b); } return l;
        }
        [DllImport("kernel32.dll")] static extern bool ProcessIdToSessionId(int pid, out int s);
        public static int SessionOf(int pid) { int s; return ProcessIdToSessionId(pid, out s) ? s : -1; }
        public class Session { public int Id, Programs; public long Bytes; public string Name; }
        [StructLayout(LayoutKind.Sequential)] struct WTS { public int id; public IntPtr name; public int state; }
        [DllImport("wtsapi32.dll")] static extern bool WTSEnumerateSessionsW(IntPtr server, int zero, int version, out IntPtr list, out int count);
        [DllImport("wtsapi32.dll")] static extern bool WTSQuerySessionInformationW(IntPtr server, int id, int what, out IntPtr text, out int bytes);
        [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr p);
        [DllImport("wtsapi32.dll")] static extern bool WTSLogoffSession(IntPtr server, int id, bool wait);
        public static List<Session> OtherSessions()
        {
            var l = new List<Session>(); IntPtr p; int n, me = SessionOf(Process.GetCurrentProcess().Id); if (!WTSEnumerateSessionsW(IntPtr.Zero, 0, 1, out p, out n)) return l;
            for (int i = 0; i < n; i++)
            {
                var s = (WTS)Marshal.PtrToStructure(p + i * Marshal.SizeOf(typeof(WTS)), typeof(WTS)); IntPtr t; int b; if (s.id == me || !WTSQuerySessionInformationW(IntPtr.Zero, s.id, 5, out t, out b)) continue;
                var user = Marshal.PtrToStringUni(t); WTSFreeMemory(t); if (!string.IsNullOrEmpty(user)) { var theirs = Process.GetProcesses().Where(x => x.SessionId == s.id).ToList(); l.Add(new Session { Id = s.id, Name = user, Programs = theirs.Count, Bytes = theirs.Sum(x => Math.Min(x.WorkingSet64, x.PrivateMemorySize64)) }); } // ProcessIdToSessionId needs admin for other accounts
            }
            WTSFreeMemory(p); return l;
        }
        public static bool SignOut(int id) { return OtherSessions().Any(s => s.Id == id) && WTSLogoffSession(IntPtr.Zero, id, true); }
        [DllImport("kernel32.dll")] public static extern ulong GetTickCount64();
        public static int DaysOn { get { return (int)(GetTickCount64() / 86400000); } }
        [StructLayout(LayoutKind.Sequential)] struct PMC { public int cb, faults; public IntPtr peakWs, ws, qpp, qp, qpnp, qnp, pagefile, peakPagefile; }
        [DllImport("kernel32.dll")] static extern bool K32GetProcessMemoryInfo(IntPtr h, out PMC c, int cb);

        [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint a, bool i, int pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr h, int f, StringBuilder s, ref int n);
        [DllImport("kernel32.dll")] static extern bool SetSystemFileCacheSize(IntPtr min, IntPtr max, int flags);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("advapi32.dll")] static extern bool OpenProcessToken(IntPtr p, int access, out IntPtr t);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValue(string s, string n, out long l);
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PRIV { public int n; public long id; public int on; }
        [DllImport("advapi32.dll")] static extern bool AdjustTokenPrivileges(IntPtr t, bool off, ref PRIV p, int z, IntPtr a, IntPtr b);
        public static bool EmptyCache()
        {
            IntPtr t; if (!OpenProcessToken(GetCurrentProcess(), 0x28, out t)) return false; var p = new PRIV { n = 1, on = 2 }; LookupPrivilegeValue(null, "SeIncreaseQuotaPrivilege", out p.id); AdjustTokenPrivileges(t, false, ref p, 0, IntPtr.Zero, IntPtr.Zero); CloseHandle(t);
            return SetSystemFileCacheSize((IntPtr)(-1), (IntPtr)(-1), 0);
        }
        [DllImport("kernel32.dll")] static extern bool K32EmptyWorkingSet(IntPtr h);
        public static void Squeeze(int pid) { var h = OpenProcess(0x1100, false, pid); if (h == IntPtr.Zero) return; K32EmptyWorkingSet(h); CloseHandle(h); }
        [StructLayout(LayoutKind.Sequential)] struct PERF { public int size; public IntPtr commit, limit, peak, phys, avail, cache, kernel, paged, nonpaged, page; public int handles, processes, threads; }
        [DllImport("kernel32.dll")] static extern bool K32GetPerformanceInfo(out PERF p, int size);
        // What the core of Windows and the drivers hold. It belongs to no process.
        public static double Kernel() { PERF p; return K32GetPerformanceInfo(out p, Marshal.SizeOf(typeof(PERF))) ? (double)(long)p.kernel * (long)p.page : 0; }
        public static string PathOf(int pid) { long b; return PathOf(pid, out b); }
        public static string PathOf(int pid, out long bytes)
        {
            bytes = 0; var h = OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return null;
            var s = new StringBuilder(1024); int n = 1024; bool ok = QueryFullProcessImageNameW(h, 0, s, ref n); PMC m; if (K32GetProcessMemoryInfo(h, out m, Marshal.SizeOf(typeof(PMC)))) bytes = (long)m.pagefile; CloseHandle(h); return ok ? s.ToString() : null;
        }

        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        public delegate bool EnumProc(IntPtr h, IntPtr p);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc e, IntPtr p);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint c);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct OP { public IntPtr hwnd; public uint func; public string from, to; public ushort flags; [MarshalAs(UnmanagedType.Bool)] public bool aborted; public IntPtr map; public string title; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperationW(ref OP o);
        // Windows moves, copies (func 1, 2) or deletes (3), with its own questions and admin prompt.
        public static bool FileOp(IntPtr owner, int func, IEnumerable<string> from, string to, int flags, out bool stopped)
        {
            stopped = false; if (IntPtr.Size != 8) return false; var o = new OP { hwnd = owner, func = (uint)func, from = string.Join("\0", from) + "\0\0", to = to == null ? null : to + "\0\0", flags = (ushort)flags };
            int r = SHFileOperationW(ref o); stopped = o.aborted; return r == 0 && !stopped;
        }
        [DllImport("shell32.dll")] public static extern void SHChangeNotify(int what, uint flags, IntPtr a, IntPtr b);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint kind);
        public static bool OverDesktop(POINT p) { var c = ClassOf(GetAncestor(WindowFromPoint(p), 2)); return c == "Progman" || c == "WorkerW"; }
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, uint d, IntPtr extra);
        public const int Ours = 0x7E57; // marks a click the app passes on, so its own hook lets it through
        public static void RightClick(POINT p) { SetCursorPos(p.X, p.Y); mouse_event(8, 0, 0, 0, (IntPtr)Ours); mouse_event(16, 0, 0, 0, (IntPtr)Ours); }
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool GetWorkArea(int a, int b, out RECT r, int f);
        public static RECT WorkArea { get { RECT r; GetWorkArea(0x30, 0, out r, 0); return r; } }
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, uint f); [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int kind, out uint x, out uint y);
        public static uint MainDpi { get { uint x, y; return GetDpiForMonitor(MonitorFromPoint(new POINT(), 1), 0, out x, out y) == 0 ? x : 96; } }
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string t);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int hh, uint f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SystemParametersInfo(int a, int b, string c, int d);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, string l, uint f, uint t, out IntPtr r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string s);
        [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint f);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int k);
        public static bool ModifierDown() { return GetAsyncKeyState(0x10) < 0 || GetAsyncKeyState(0x11) < 0 || GetAsyncKeyState(0x12) < 0; }
        public static bool CtrlShift() { return GetAsyncKeyState(0x10) < 0 && GetAsyncKeyState(0x11) < 0; }
        // Lets go of the Windows key without the Windows Start menu reacting: an unused key in between makes it look like a shortcut.
        public static void EndWinQuietly(byte vk) { keybd_event(0xE8, 0, 0, IntPtr.Zero); keybd_event(0xE8, 0, 2, IntPtr.Zero); keybd_event(vk, 0, 3, IntPtr.Zero); }
        [DllImport("user32.dll")] static extern bool AttachThreadInput(int a, int b, bool on);
        [DllImport("kernel32.dll")] static extern int GetCurrentThreadId();
        public static void ForceForeground(IntPtr h)
        {
            if (SetForegroundWindow(h) && GetForegroundWindow() == h) return; int pid, t = GetWindowThreadProcessId(GetForegroundWindow(), out pid), me = GetCurrentThreadId();
            if (t != 0 && t != me && AttachThreadInput(me, t, true)) { SetForegroundWindow(h); AttachThreadInput(me, t, false); }
        }
        public delegate void WinEvent(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint a, uint b, IntPtr m, WinEvent p, int pid, int thread, uint f); [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] static extern void keybd_event(byte k, byte s, uint f, IntPtr e);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);
        public static void Broadcast(string s) { IntPtr r; SendMessageTimeout((IntPtr)0xffff, 0x1A, IntPtr.Zero, s, 2, 1000, out r); }
        public static void RoundCorners(IntPtr h) { try { int v = 2; DwmSetWindowAttribute(h, 33, ref v, 4); } catch { } }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SHEmptyRecycleBin(IntPtr h, string drive, uint flags);
        public static void Tap(byte key) { keybd_event(key, 0, 0, IntPtr.Zero); keybd_event(key, 0, 2, IntPtr.Zero); } // sound and music keys
        public static void WinCtrl(char c) { foreach (var k in new byte[] { 0x5B, 0x11, (byte)c }) keybd_event(k, 0, 0, IntPtr.Zero); foreach (var k in new byte[] { (byte)c, 0x11, 0x5B }) keybd_event(k, 0, 2, IntPtr.Zero); }
        public static void WinKey(char c) { keybd_event(0x5B, 0, 0, IntPtr.Zero); if (c != 0) { keybd_event((byte)c, 0, 0, IntPtr.Zero); keybd_event((byte)c, 0, 2, IntPtr.Zero); } keybd_event(0x5B, 0, 2, IntPtr.Zero); }
        public static string ClassOf(IntPtr h) { var s = new StringBuilder(256); GetClassName(h, s, 256); return s.ToString(); }
        public static string TitleOf(IntPtr h) { var s = new StringBuilder(256); GetWindowText(h, s, 256); return s.ToString(); }

        public class Win { public IntPtr Hwnd; public int Pid; public string Title; }
        public static List<Win> AppWindows()
        {
            var l = new List<Win>();
            EnumWindows((h, _) =>
            {
                if (!IsWindowVisible(h) || GetWindow(h, 4) != IntPtr.Zero || (GetWindowLong(h, -20) & 0x80) != 0) return true;
                int cloaked = 0; try { DwmGetWindowAttribute(h, 14, out cloaked, 4); } catch { }
                var t = TitleOf(h); var c = ClassOf(h);
                if (cloaked != 0 || t == "" || c == "Progman" || c == "WorkerW") return true;
                int pid; GetWindowThreadProcessId(h, out pid); l.Add(new Win { Hwnd = h, Pid = pid, Title = t }); return true;
            }, IntPtr.Zero);
            return l;
        }

        [StructLayout(LayoutKind.Sequential)] public struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint msg, edge; public RECT rc; public IntPtr lParam; }
        [DllImport("shell32.dll")] public static extern IntPtr SHAppBarMessage(uint m, ref APPBARDATA d);
        static APPBARDATA Abd(IntPtr h) { var d = new APPBARDATA(); d.cbSize = Marshal.SizeOf(typeof(APPBARDATA)); d.hWnd = h; return d; }
        public static int GetTaskbarState() { var d = Abd(FindWindow("Shell_TrayWnd", null)); return (int)SHAppBarMessage(4, ref d); }
        public static void SetTaskbarState(int s) { var d = Abd(FindWindow("Shell_TrayWnd", null)); d.lParam = (IntPtr)s; SHAppBarMessage(10, ref d); }
        public static void ReserveTop(IntPtr h, int px)
        {
            var d = Abd(h); d.msg = 0x8001; SHAppBarMessage(0, ref d);
            d.edge = 1; d.rc = new RECT { L = 0, T = 0, R = GetSystemMetrics(0), B = px };
            SHAppBarMessage(2, ref d); d.rc.B = d.rc.T + px; SHAppBarMessage(3, ref d);
        }
        public static void ReleaseTop(IntPtr h) { var d = Abd(h); SHAppBarMessage(1, ref d); }

        // Large icons for the Dock
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; }
        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE s, int flags, out IntPtr hbm); }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string p, IntPtr ctx, [MarshalAs(UnmanagedType.LPStruct)] Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory f);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        public static System.Windows.Media.ImageSource IconOf(string path, int px = 128, int flags = 4)
        {
            IntPtr hbm = IntPtr.Zero;
            try
            {
                IShellItemImageFactory f; SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out f);
                if (f.GetImage(new SIZE { W = px, H = px }, flags, out hbm) != 0) return null;
                var b = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(hbm, IntPtr.Zero, System.Windows.Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                b.Freeze(); if (HasPixels(b)) return b;
            }
            catch { }
            finally { if (hbm != IntPtr.Zero) DeleteObject(hbm); }
            if (path.StartsWith("shell:")) return null;
            try
            {
                using (var ic = System.Drawing.Icon.ExtractAssociatedIcon(path))
                {
                    var b = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(ic.Handle, System.Windows.Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                    b.Freeze(); return HasPixels(b) ? b : null;
                }
            }
            catch { return null; }
        }
        static bool HasPixels(System.Windows.Media.Imaging.BitmapSource b)
        {
            var c = new System.Windows.Media.Imaging.FormatConvertedBitmap(b, System.Windows.Media.PixelFormats.Bgra32, null, 0);
            var p = new byte[c.PixelWidth * c.PixelHeight * 4]; c.CopyPixels(p, c.PixelWidth * 4, 0);
            for (int i = 3; i < p.Length; i += 4) if (p[i] > 8) return true;
            return false;
        }
    }
}
