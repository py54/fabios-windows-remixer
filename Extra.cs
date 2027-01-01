using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;

namespace Remixer
{
    // The settings that used to open Windows' own Settings app.
    public static class More
    {
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool Block(int a, int b, int[] v, int f);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool Get(int a, int b, out int v, int f);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool Set(int a, int b, IntPtr v, int f);
        // Sticky keys and its family: a size, flags, and then numbers that stay as they are. Flag 1 is on, 2 is available, 4 is the shortcut.
        public const int Sticky = 0x3A, Filter = 0x32, Toggle = 0x34, MouseKeys = 0x36;
        static int[] Keys(int which) { var v = new int[which == Filter ? 6 : which == MouseKeys ? 7 : 2]; v[0] = v.Length * 4; return Block(which, v[0], v, 0) ? v : null; }
        public static bool Key(int which, int flag) { var v = Keys(which); return v != null && (v[1] & flag) != 0; }
        public static void Key(int which, int flag, bool on) { var v = Keys(which); if (v == null) return; v[1] = on ? v[1] | flag | 2 : v[1] & ~flag; Block(which + 1, v[0], v, 3); }
        public static int Read(int a) { int v; return Get(a, 0, out v, 0) ? v : -1; }
        public static void Write(int a, int v) { Set(a, 0, (IntPtr)v, 3); }
        public static bool Snapping { get { return Read(0x82) > 0; } set { Set(0x83, value ? 1 : 0, IntPtr.Zero, 3); } }

        // ---- Colour filters. Windows only switches them by its own shortcut, so the app presses that.
        const string Filters = "Software\\Microsoft\\ColorFiltering"; public static readonly string[] FilterNames = { "Grey", "Inverted", "Grey and inverted", "Red and green (weak green)", "Red and green (weak red)", "Blue and yellow" };
        static int Num(string key, string name, int none) { var v = Core.Read(Registry.CurrentUser, key, name); return v is int ? (int)v : none; }
        public static string ColourFilter
        {
            get { return Num(Filters, "Active", 0) == 0 ? "Off" : FilterNames[Math.Max(0, Math.Min(5, Num(Filters, "FilterType", 0)))]; }
            set
            {
                bool on = Num(Filters, "Active", 0) != 0; int want = Array.IndexOf(FilterNames, value); if (on) { Native.WinCtrl('C'); System.Threading.Thread.Sleep(500); } if (want < 0) return;
                using (var k = Registry.CurrentUser.CreateSubKey(Filters)) { k.SetValue("FilterType", want); k.SetValue("HotkeyEnabled", 1); } Native.WinCtrl('C');
            }
        }

        // ---- Night light. Windows keeps it as a list of bytes; anything that doesn't look as expected is left alone.
        const string Night = "Software\\Microsoft\\Windows\\CurrentVersion\\CloudStore\\Store\\DefaultAccount\\Current\\default$windows.data.bluelightreduction.bluelightreductionstate\\windows.data.bluelightreduction.bluelightreductionstate";
        static byte[] NightData { get { var d = Core.Read(Registry.CurrentUser, Night, "Data") as byte[]; return d != null && d.Length > 25 && (d[18] == 0x13 || d[18] == 0x15 && d[23] == 0x10 && d[24] == 0) ? d : null; } }
        public static bool HasNight { get { return NightData != null; } }
        public static byte[] NightFlip(byte[] old)
        {
            var d = old.ToList(); if (d[18] == 0x15) { d[18] = 0x13; d.RemoveRange(23, 2); } else { d[18] = 0x15; d.Insert(23, 0x10); d.Insert(24, 0); }
            for (int i = 10; i < 15; i++) if (d[i] != 0xFF) { d[i]++; break; } return d.ToArray(); // a newer time, or Windows ignores it
        }
        public static bool NightLight { get { var d = NightData; return d != null && d[18] == 0x15; } set { var d = NightData; if (d == null || (d[18] == 0x15) == value) return; using (var k = Registry.CurrentUser.OpenSubKey(Night, true)) k.SetValue("Data", NightFlip(d), RegistryValueKind.Binary); } }

        // ---- Second screen
        [DllImport("user32.dll")] static extern int SetDisplayConfig(int a, IntPtr b, int c, IntPtr d, uint f); public static readonly string[] Ways = { "Only this screen", "Same on both", "One big desktop", "Only the other screen" };
        public static bool Screens(string way) { return SetDisplayConfig(0, IntPtr.Zero, 0, IntPtr.Zero, 0x80u | (1u << Array.IndexOf(Ways, way))) == 0; }

        // ---- Power mode
        [DllImport("powrprof.dll")] static extern int PowerGetEffectiveOverlayScheme(out Guid g); [DllImport("powrprof.dll")] static extern int PowerSetActiveOverlayScheme(Guid g);
        static readonly Dictionary<string, Guid> modes = new Dictionary<string, Guid> { { "Long battery life", new Guid("961cc777-2547-4f9d-8174-7d86181b8a7a") }, { "Balanced", Guid.Empty }, { "Best performance", new Guid("ded574b5-45a0-4f42-8737-46345c09c238") } };
        // Windows' Energy saver, which can also be on while plugged in. It overrules the power mode you chose: measured on a T490, the processor then stays near 1 GHz.
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibrary(string f); [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr m, string n);
        delegate int GetSetting([MarshalAs(UnmanagedType.HString)] string id, [MarshalAs(UnmanagedType.Interface)] out ISetting s, IntPtr z);
        [ComImport, Guid("40C037CC-D8BF-489E-8697-D66BAA3221BF"), InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
        interface ISetting { void A(); void B(); void C(); void D(); void E(); void F(); void G(); void H(); [PreserveSig] int SetValue([MarshalAs(UnmanagedType.HString)] string n, [MarshalAs(UnmanagedType.IInspectable)] object v); }
        // You chose Best performance, so Energy saver goes off while the PC is plugged in. The Dock looks every ten seconds.
        public static void HoldSpeed()
        {
            if (Native.GetPowerMode() != Native.BestPerformance || System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline || !Saving) return;
            Saving = false; using (var k = Registry.CurrentUser.OpenSubKey(Core.AppKey + "\\Backup\\power", true)) if (k != null) k.SetValue("saver", 1); // Undo turns it on again
        }
        delegate uint PowerNote(IntPtr context, uint type, IntPtr setting); [StructLayout(LayoutKind.Sequential)] struct NOTE { public PowerNote Call; public IntPtr Context; }
        [DllImport("powrprof.dll")] static extern uint PowerSettingRegisterNotification(ref Guid g, uint flags, ref NOTE n, out IntPtr h); [DllImport("powrprof.dll")] static extern uint PowerSettingUnregisterNotification(IntPtr h);
        public static bool Saving
        {
            get
            {
                int now = -1; var id = new Guid("550E8400-E29B-41D4-A716-446655440000"); var n = new NOTE { Call = (c, t, s) => { Interlocked.Exchange(ref now, Marshal.ReadInt32(s, 20)); return 0; } }; IntPtr h; // it answers with the state of now right away
                try { if (PowerSettingRegisterNotification(ref id, 2, ref n, out h) != 0) return false; for (int i = 0; i < 20 && now < 0; i++) Thread.Sleep(5); PowerSettingUnregisterNotification(h); GC.KeepAlive(n.Call); } catch (EntryPointNotFoundException) { } return now > 0;
            }
            // Windows gives apps no way for this, so it goes through the same part as the switch in Windows' own Settings. If that is ever gone, nothing happens and the page can still be opened.
            set
            {
                var t = new Thread(() =>
                {
                    try
                    {
                        var dll = LoadLibrary(Environment.SystemDirectory + "\\SettingsHandlers_OneCore_BatterySaver.dll"); var p = dll == IntPtr.Zero ? IntPtr.Zero : GetProcAddress(dll, "GetSetting"); ISetting s;
                        if (p == IntPtr.Zero || ((GetSetting)Marshal.GetDelegateForFunctionPointer(p, typeof(GetSetting)))("SystemSettings_PowerAndBattery_EnergySaverAlwaysOn", out s, IntPtr.Zero) != 0 || s == null) return;
                        s.SetValue("Value", value); for (int i = 0; i < 20 && Saving != value; i++) Thread.Sleep(100); GC.KeepAlive(s);
                    }
                    catch (Exception) { }
                }) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join(5000);
            }
        }
        public static void SavingRow(Panel g)
        {
            Button b = null; b = Kit.Small("Turn off", "Turn Energy saver off", async () => { b.IsEnabled = false; if (await Task.Run(() => { Saving = false; return Saving; })) { b.IsEnabled = true; Core.Open("ms-settings:batterysaver"); } else b.Content = "It\u2019s off"; });
            Kit.Row(g, "Energy saver holds your processor back", "Windows follows it instead of your power mode.", b); }
        public static IEnumerable<string> Modes { get { return modes.Keys; } }
        public static string Mode { get { try { Guid g; if (PowerGetEffectiveOverlayScheme(out g) == 0) return modes.Where(m => m.Value == g).Select(m => m.Key).FirstOrDefault() ?? "Balanced"; } catch { } return null; } set { PowerSetActiveOverlayScheme(modes[value]); if (value == "Best performance") Task.Run((Action)HoldSpeed); } }
        public static string Chosen { get { var g = Native.GetPowerMode(); return modes.Where(m => m.Value == g).Select(m => m.Key).FirstOrDefault() ?? "Balanced"; } } // Mode is what Windows really does

        // ---- What apps may use
        const string Consent = "Software\\Microsoft\\Windows\\CurrentVersion\\CapabilityAccessManager\\ConsentStore\\";
        public static bool Blocked(string what) { return Core.Read(Registry.LocalMachine, Consent + what, "Value") as string == "Deny"; }
        public static bool May(string what) { return !Blocked(what) && Core.Read(Registry.CurrentUser, Consent + what, "Value") as string != "Deny"; }
        public static void May(string what, bool yes) { foreach (var sub in new[] { "", "\\NonPackaged" }) using (var k = Registry.CurrentUser.CreateSubKey(Consent + what + sub)) k.SetValue("Value", yes ? "Allow" : "Deny"); }

        // ---- Proxy
        [DllImport("wininet.dll")] static extern bool InternetSetOption(IntPtr h, int o, IntPtr b, int l); public const string Net = "Software\\Microsoft\\Windows\\CurrentVersion\\Internet Settings";
        public static void Proxy(bool on, string server) { using (var k = Registry.CurrentUser.CreateSubKey(Net)) { k.SetValue("ProxyEnable", on ? 1 : 0); if (server != null) k.SetValue("ProxyServer", server); } InternetSetOption(IntPtr.Zero, 39, IntPtr.Zero, 0); InternetSetOption(IntPtr.Zero, 37, IntPtr.Zero, 0); }

        // ---- Printers
        [DllImport("winspool.drv", CharSet = CharSet.Unicode, EntryPoint = "SetDefaultPrinterW")] public static extern bool UsePrinter(string name);

        // ---- Mobile hotspot
        public static NetworkOperatorTetheringManager Hotspot() { var p = NetworkInformation.GetInternetConnectionProfile(); return p == null ? null : NetworkOperatorTetheringManager.CreateFromConnectionProfile(p); }

        // ---- Volume for each app
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IEnum { int A(); int GetDefaultAudioEndpoint(int flow, int role, out IDev d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDev { int Activate(ref Guid id, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IManager { int A(); int B(); int GetSessionEnumerator(out ISessions s); }
        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ISessions { int GetCount(out int n); int GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s); }
        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ISession { int GetState(out int s); int A(); int B(); int C(); int D(); int E(); int F(); int G(); int H(); int I(); int J(); int GetProcessId(out int pid); [PreserveSig] int IsSystemSounds(); }
        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IVol { int SetMasterVolume(float v, ref Guid g); int GetMasterVolume(out float v); }
        public class Player { public string Name, File; public double Now; public Action<double> Set; }
        public static List<Player> Players()
        {
            var l = new List<Player>(); try
            {
                var e = (IEnum)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))); IDev d; e.GetDefaultAudioEndpoint(0, 1, out d); var id = typeof(IManager).GUID; object o; d.Activate(ref id, 23, IntPtr.Zero, out o); ISessions all; ((IManager)o).GetSessionEnumerator(out all); int n; all.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    object x; all.GetSession(i, out x); int pid, state; ((ISession)x).GetState(out state); if (state == 2) continue; ((ISession)x).GetProcessId(out pid); string path = pid == 0 ? null : Native.PathOf(pid); if (pid != 0 && path == null) continue;
                    var name = ((ISession)x).IsSystemSounds() == 0 || pid == 0 ? "Windows sounds" : MenuBar.NameOf(path, IntPtr.Zero); float v; var vol = (IVol)x; vol.GetMasterVolume(out v); Action<double> set = to => { var g = Guid.Empty; vol.SetMasterVolume((float)(to / 100), ref g); };
                    var same = l.FirstOrDefault(p => p.Name == name); if (same != null) { var first = same.Set; same.Set = to => { first(to); set(to); }; } else l.Add(new Player { Name = name, File = path == null ? null : System.IO.Path.GetFileName(path), Now = v * 100, Set = set });
                }
            }
            catch { } return l.OrderBy(p => p.Name).ToList();
        }

        // ---- Windows Update, only to look
        public class News { public List<string> Waiting = new List<string>(), Done = new List<string>(); }
        public static News Updates(bool search)
        {
            dynamic find = ((dynamic)Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session"))).CreateUpdateSearcher(); var r = new News();
            if (search) { dynamic u = find.Search("IsInstalled=0 and IsHidden=0").Updates; for (int i = 0; i < u.Count; i++) r.Waiting.Add((string)u.Item(i).Title); return r; }
            int n = Math.Min(12, (int)find.GetTotalHistoryCount()); if (n == 0) return r; dynamic h = find.QueryHistory(0, n); for (int i = 0; i < h.Count; i++) { var x = h.Item(i); r.Done.Add((string)x.Title + "|" + ((DateTime)x.Date).ToLocalTime().ToString("d MMM yyyy") + ((int)x.ResultCode == 2 ? "" : ", didn\u2019t work")); } return r;
        }
    }

    public partial class SettingsWindow
    {
        const string CV = "Software\\Microsoft\\Windows\\CurrentVersion\\", Adv = CV + "Explorer\\Advanced";
        void Flip(Panel g, string t, string d, Func<bool> get, Action<bool> set) { Kit.Row(g, t, d, Kit.Switch(t, get, set)); }
        // A yes or no that Windows keeps as a number. `none` is what it means when the number isn't there.
        void Flip(Panel g, string t, string d, string key, string name, bool none, int yes = 1, int no = 0)
        {
            Flip(g, t, d, () => { var v = Core.Read(Registry.CurrentUser, key, name); return v is int ? (int)v == yes : none; }, on => { using (var k = Registry.CurrentUser.CreateSubKey(key)) k.SetValue(name, on ? yes : no, RegistryValueKind.DWord); Task.Run(() => Native.Broadcast(null)); });
        }
        void Tool(Panel g, string t, string d, string file, string args = "") { Kit.Row(g, t, d, Kit.Small("Open", "Open " + t, () => Core.Open(file, args))); }

        void EasePage()
        {
            Head("Keyboard"); var g = Group();
            Flip(g, "Sticky keys", "Press Shift, Ctrl or Alt one after another instead of together.", () => More.Key(More.Sticky, 1), v => More.Key(More.Sticky, 1, v));
            Flip(g, "Ask about sticky keys after five times Shift", "Turn this off if it pops up while you play.", () => More.Key(More.Sticky, 4), v => More.Key(More.Sticky, 4, v));
            Flip(g, "Filter keys", "Ignores short or repeated key presses.", () => More.Key(More.Filter, 1), v => More.Key(More.Filter, 1, v));
            Flip(g, "Toggle keys", "A beep for Caps Lock, Num Lock and Scroll Lock.", () => More.Key(More.Toggle, 1), v => More.Key(More.Toggle, 1, v));
            Flip(g, "Move the mouse with the number pad", null, () => More.Key(More.MouseKeys, 1), v => More.Key(More.MouseKeys, 1, v)); Tool(g, "On-screen keyboard", null, "osk.exe");
            Head("Seeing"); g = Group(); Kit.Row(g, "Colour filter", "For colour blindness, or to rest your eyes.", Kit.Choose("Colour filter", More.ColourFilter, new[] { "Off" }.Concat(More.FilterNames), t => { Task.Run(() => { More.ColourFilter = t; }); }));
            Flip(g, "Animations", "Windows that slide and fade.", () => More.Read(0x1042) > 0, v => More.Write(0x1043, v ? 1 : 0)); Flip(g, "See-through effects", null, CV + "Themes\\Personalize", "EnableTransparency", true);
            Flip(g, "Hide scroll bars when you don\u2019t use them", null, "Control Panel\\Accessibility", "DynamicScrollbars", true); var w = new Dictionary<string, int> { { "Thin", 1 }, { "Medium", 3 }, { "Thick", 6 }, { "Very thick", 12 } };
            Kit.Row(g, "Text cursor", "The blinking line where you type.", Kit.Choose("Text cursor", Pc.Nearest(w, More.Read(0x2006)), w.Keys, t => More.Write(0x2007, w[t]))); Tool(g, "Magnifier", "Win and plus also opens it.", "magnify.exe"); Tool(g, "Narrator", "Reads the screen aloud.", "narrator.exe");
            Head("Hearing and time"); g = Group(); Flip(g, "Mono sound", "The same sound on both sides. Works after the next restart.", "Software\\Microsoft\\Multimedia\\Audio", "AccessibilityMonoMixState", false); var s = new Dictionary<string, int> { { "5 seconds", 5 }, { "7 seconds", 7 }, { "15 seconds", 15 }, { "30 seconds", 30 }, { "1 minute", 60 }, { "5 minutes", 300 } };
            Kit.Row(g, "Notifications stay for", null, Kit.Choose("Notifications stay for", Pc.Nearest(s, More.Read(0x2016)), s.Keys, t => More.Write(0x2017, s[t])));
            Rest("Text size", "ms-settings:easeofaccess-display", "Contrast themes", "ms-settings:easeofaccess-highcontrast", "Captions", "ms-settings:easeofaccess-closedcaptioning");
        }

        void NetMore()
        {
            Head("More"); var g = Group(); int p = page; CheckBox air = null; bool flying = false;
            air = Kit.Switch("Aeroplane mode", () => flying, v => flying = v); air.Click += async (s, e) => { bool on = !flying; await Radios.Set(true, on); await Radios.Set(false, on); };
            Radios.IsOn(true).ContinueWith(a => Radios.IsOn(false).ContinueWith(b => Dispatcher.BeginInvoke((Action)(() => { if (p == page) air.IsChecked = flying = a.Result != true && b.Result != true && (a.Result != null || b.Result != null); }))));
            Kit.Row(g, "Aeroplane mode", "Turns Wi-Fi and Bluetooth off.", air); var hot = Group(); Kit.Row(hot, "Mobile hotspot", "Looking\u2026");
            Later(() => { try { var m = More.Hotspot(); if (m == null) return null; var c = m.GetCurrentAccessPointConfiguration(); return new[] { c.Ssid, c.Passphrase, m.TetheringOperationalState == TetheringOperationalState.On ? "on" : "" }; } catch { return null; } }, r =>
            {
                hot.Children.Clear(); if (r == null) { Kit.Row(hot, "Mobile hotspot", "This PC has no connection it can share right now."); return; } CheckBox c = null; c = Kit.Switch("Mobile hotspot", () => r[2] == "on", v => { });
                c.Click += async (s, e) => { bool want = r[2] != "on"; c.IsEnabled = false; status.Text = want ? "Starting the hotspot\u2026" : "Stopping the hotspot\u2026"; try { var m = More.Hotspot(); var done = want ? await m.StartTetheringAsync() : await m.StopTetheringAsync(); if (done.Status == TetheringOperationStatus.Success) { r[2] = want ? "on" : ""; status.Text = ""; } else status.Text = "Windows couldn\u2019t do that: " + done.Status + "."; } catch { status.Text = "This PC can\u2019t do that right now."; } c.IsEnabled = true; c.IsChecked = r[2] == "on"; };
                Kit.Row(hot, "Mobile hotspot", "Name: " + r[0] + "   Password: " + r[1], c);
            });
            g = Group(); Flip(g, "Use a proxy", (Core.Read(Registry.CurrentUser, More.Net, "ProxyServer") as string) ?? "No address yet.", () => Core.Same(Core.Read(Registry.CurrentUser, More.Net, "ProxyEnable"), 1), v => More.Proxy(v, null));
            Kit.Row(g, "Proxy address", "Only if someone gave you one.", Kit.Small("Change", "Change the proxy address", () => { var t = Kit.Ask(this, "Proxy address\n\nLike proxy.school.com:8080", true, "Save"); if (!string.IsNullOrEmpty(t)) { More.Proxy(Core.Same(Core.Read(Registry.CurrentUser, More.Net, "ProxyEnable"), 1), t); Show(page); } }));
            g = Group(); foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(x => x.OperationalStatus == OperationalStatus.Up && x.NetworkInterfaceType != NetworkInterfaceType.Loopback)) { var ip = n.GetIPProperties().UnicastAddresses.Select(a => a.Address).FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork); if (ip != null) Kit.Row(g, n.Name, "Connected.  Address " + ip + (n.Speed > 0 ? ",  " + n.Speed / 1000000 + " Mbit/s" : "")); } if (g.Children.Count == 0) Kit.Row(g, "Not connected", null);
            Rest("Ethernet", "ms-settings:network-ethernet", "VPN", "ms-settings:network-vpn");
        }

        void PrinterRows()
        {
            Head("Printers"); var g = Group(); Kit.Row(g, "Looking\u2026", null); Later(() => new { all = System.Drawing.Printing.PrinterSettings.InstalledPrinters.Cast<string>().ToList(), now = new System.Drawing.Printing.PrinterSettings().PrinterName }, r =>
            {
                g.Children.Clear(); foreach (var x in r.all) { var n = x; Kit.Row(g, n, n == r.now ? "Used by default" : null, n == r.now ? null : Kit.Small("Use by default", "Use " + n + " by default", () => { if (More.UsePrinter(n)) Show(page); else status.Text = "Windows didn\u2019t accept that printer."; })); }
                Tool(g, r.all.Count == 0 ? "No printers yet" : "Add a printer", null, "rundll32.exe", "printui.dll,PrintUIEntry /il");
            });
            g = Group(); Flip(g, "Open USB sticks and discs by themselves", "Windows calls this AutoPlay.", CV + "Explorer\\AutoplayHandlers", "DisableAutoplay", true, 0, 1);
            Rest("Cameras", "ms-settings:camera", "Phone Link", "ms-settings:mobile-devices", "USB", "ms-settings:usb");
        }

        void MixerRows()
        {
            Head("Volume for each app"); var g = Group(); Kit.Row(g, "Looking\u2026", null);
            Later(() => More.Players(), l => { g.Children.Clear(); if (l.Count == 0) Kit.Row(g, "No app is playing sound", "Start some music and open this page again."); foreach (var x in l) { var a = x; Slide(g, a.Name, () => a.Now, v => a.Set(v)); } }); Rest("All sound devices", "ms-settings:sound-devices");
        }

        void MorePage()
        {
            Head("Gaming"); var g = Group(); Flip(g, "Game Mode", "Windows holds back other work while you play.", "Software\\Microsoft\\GameBar", "AutoGameModeEnabled", true);
            Flip(g, "Recording and screenshots of games", "Turned off, games can run a little better.", on => { }, CV + "GameDVR"); Flip(g, "Controller button opens the Game Bar", null, "Software\\Microsoft\\GameBar", "UseNexusForGameBarEnabled", true);
            Head("Windows side by side"); g = Group(); Flip(g, "Snap windows", "Drag a window to an edge and it fills that half.", () => More.Snapping, v => More.Snapping = v); Flip(g, "Suggest what goes next to it", null, Adv, "SnapAssist", true);
            Flip(g, "Layouts when you point at the big-window button", null, Adv, "EnableSnapAssistFlyout", true); Flip(g, "Layouts when you drag to the top", null, Adv, "EnableSnapBar", true); Flip(g, "Shake a window to put the others down", null, Adv, "DisallowShaking", false, 0, 1);
            Head("Clipboard"); g = Group(); Flip(g, "Clipboard history", "Win+V shows what you copied before.", "Software\\Microsoft\\Clipboard", "EnableClipboardHistory", false); Kit.Row(g, "Empty the clipboard", null, Kit.Small("Empty", "Empty the clipboard", () => { try { Clipboard.Clear(); status.Text = "The clipboard is empty."; } catch { status.Text = "Another app is using the clipboard. Try again."; } }));
            Links("Windows tools", "Control Panel", "control.exe", "Mouse", "main.cpl", "Sound", "mmsys.cpl", "Network adapters", "ncpa.cpl", "Power plans", "powercfg.cpl", "Programs and features", "appwiz.cpl", "Region", "intl.cpl", "System properties", "sysdm.cpl", "Device Manager", "devmgmt.msc", "Disk Management", "diskmgmt.msc", "Services", "services.msc", "Event Viewer", "eventvwr.msc", "Registry Editor", "regedit.exe", "Terminal", "wt.exe");
            Rest("Captures", "ms-settings:gaming-gamedvr", "Windows taskbar", "ms-settings:taskbar", "Windows Start menu", "ms-settings:personalization-start", "Project to this PC", "ms-settings:project", "Remote Desktop", "ms-settings:remotedesktop", "For developers", "ms-settings:developers");
        }
        // Windows keeps recording in two places.
        void Flip(Panel g, string t, string d, Action<bool> also, string dvr)
        {
            Flip(g, t, d, () => !Core.Same(Core.Read(Registry.CurrentUser, dvr, "AppCaptureEnabled"), 0), on => { using (var k = Registry.CurrentUser.CreateSubKey(dvr)) k.SetValue("AppCaptureEnabled", on ? 1 : 0); using (var k = Registry.CurrentUser.CreateSubKey("System\\GameConfigStore")) k.SetValue("GameDVR_Enabled", on ? 1 : 0); });
        }

        void PrivacyPage()
        {
            Head("Apps may use"); var g = Group(); foreach (var x in new[] { "Camera|webcam", "Microphone|microphone", "Location|location", "Notifications|userNotificationListener", "Contacts|contacts", "Calendar|appointments", "Your account details|userAccountInformation" }) { var p = x.Split('|'); Flip(g, p[0], More.Blocked(p[1]) ? "Turned off for the whole PC." : null, () => More.May(p[1]), v => More.May(p[1], v)); }
            Head("What Windows does with your data"); g = Group(); Flip(g, "Ads picked for you", "Apps see a number that says it is you.", CV + "AdvertisingInfo", "Enabled", true); Flip(g, "Tips and ads based on how you use the PC", null, CV + "Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", true);
            Flip(g, "Websites see your languages", null, "Control Panel\\International\\User Profile", "HttpAcceptLanguageOptOut", true, 0, 1); Flip(g, "Remember which apps you open", "For lists like most used.", Adv, "Start_TrackProgs", true); Flip(g, "Learn from what you type", null, "Software\\Microsoft\\InputPersonalization", "RestrictImplicitTextCollection", true, 0, 1);
            g = Group(); Tool(g, "Windows Security", "Virus protection and firewall.", "windowsdefender:"); Rest("Diagnostics", "ms-settings:privacy-feedback", "Find my device", "ms-settings:findmydevice", "Device encryption", "ms-settings:deviceencryption");
        }

        void UpdatePage()
        {
            var g = Group(); Kit.Row(g, Pc.Edition(), "Your version of Windows"); var act = Group(); Kit.Row(act, "Activation", "Looking\u2026"); Later(() => Pc.Ask("SoftwareLicensingProduct WHERE PartialProductKey IS NOT NULL AND ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f'", "LicenseStatus"), s => { act.Children.Clear(); Kit.Row(act, "Activation", s == "1" ? "Windows is activated." : s == "Unknown" ? "Windows didn\u2019t say." : "Windows is not activated."); });
            var w = Group(); Button look = null; Action<List<string>> show = l => { w.Children.Clear(); Kit.Row(w, l == null ? "Look for updates" : l.Count == 0 ? "No updates are waiting" : l.Count + (l.Count == 1 ? " update is" : " updates are") + " waiting", l == null ? "This can take a minute." : l.Count > 0 ? "Windows installs them by itself." : null, look); if (l != null) foreach (var x in l) Kit.Row(w, x, null); };
            look = Kit.Small("Check now", "Check for updates now", () => { look = Kit.Small("Checking\u2026", "Checking for updates", () => { }); look.IsEnabled = false; show(null); Later(() => More.Updates(true), r => { look = null; show(r.Waiting); }); }); show(null);
            Head("Installed lately"); var h = Group(); Kit.Row(h, "Looking\u2026", null); Later(() => More.Updates(false), r => { h.Children.Clear(); if (r.Done.Count == 0) Kit.Row(h, "Nothing yet", null); foreach (var x in r.Done) { int i = x.LastIndexOf('|'); Kit.Row(h, x.Substring(0, i), x.Substring(i + 1)); } });
            Head("Repair"); g = Group(); Kit.Row(g, "Start the repair menu", "Restarts the PC into the blue repair screen.", Kit.Small("Restart", "Restart into the repair menu", () => { if (Bars.Confirm("Restart into the repair menu?\n\nSave your work first. \u201cContinue\u201d there brings Windows back.", "Restart")) try { Process.Start(new ProcessStartInfo("shutdown.exe", "/r /o /t 0") { UseShellExecute = true, Verb = "runas" }); } catch { } }));
            Rest("Install updates now", "ms-settings:windowsupdate", "Reset this PC", "ms-settings:recovery", "Activation", "ms-settings:activation");
        }

        void AccountsPage()
        {
            var g = Group(); Kit.Row(g, Environment.UserName, "Signed in on " + Environment.MachineName, Kit.Small("Sign out", "Sign out", () => { if (Bars.Confirm("Sign out now?\n\nSave your work first.", "Sign out")) Core.Run("shutdown.exe", "/l"); }), Kit.Small("Lock", "Lock", () => Native.LockWorkStation()));
            Head("Everyone on this PC"); var l = Group(); Kit.Row(l, "Looking\u2026", null); Later(() => { using (var q = new System.Management.ManagementObjectSearcher("SELECT Name, FullName FROM Win32_UserAccount WHERE LocalAccount=TRUE AND Disabled=FALSE")) return q.Get().Cast<System.Management.ManagementBaseObject>().Select(o => o["Name"] + "|" + o["FullName"]).ToList(); }, r => { l.Children.Clear(); foreach (var x in r) { var p = x.Split('|'); Kit.Row(l, p[0], p[1] == "" ? null : p[1]); } });
            Rest("Your picture and details", "ms-settings:yourinfo", "Password, PIN and fingerprint", "ms-settings:signinoptions", "Email and accounts", "ms-settings:emailandaccounts", "Add someone", "ms-settings:otherusers", "Backup", "ms-settings:backup");
        }
    }
}
