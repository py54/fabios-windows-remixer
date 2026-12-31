using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Remixer
{
    // Rows and buttons that every window shares.
    public static class Kit
    {
        public static StackPanel Group(Panel to) { var s = new StackPanel(); to.Children.Add(new Border { Background = Ui.Card, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Child = s, Margin = new Thickness(0, 0, 0, 16) }); return s; }
        // Things with Tag "left" go in front of the text, the rest behind it.
        public static void Row(Panel g, string t, string d, params FrameworkElement[] more)
        {
            if (g.Children.Count > 0) g.Children.Add(new Border { Height = 1, Background = Ui.Track, Opacity = 0.35, Margin = new Thickness(18, 0, 18, 0) });
            var dp = new DockPanel { Margin = new Thickness(18, 11, 14, 11), MinHeight = 32 };
            foreach (var r in more.Where(x => x != null).Reverse()) { r.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(r, r.Tag as string == "left" ? Dock.Left : Dock.Right); dp.Children.Add(r); }
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; s.Children.Add(Ui.T(t, 14, null, FontWeights.SemiBold)); if (!string.IsNullOrEmpty(d)) { var dt = Ui.T(d, 13, Ui.Dim); dt.Margin = new Thickness(0, 1, 0, 0); s.Children.Add(dt); }
            dp.Children.Add(s); g.Children.Add(dp);
        }
        public static Button Small(string text, string name, Action a) { var b = new Button { Style = (Style)Application.Current.FindResource("Small"), Content = text, Margin = new Thickness(12, 0, 0, 0) }; AutomationProperties.SetName(b, name); b.Click += (s, e) => a(); return b; }
        // A button that shows what is chosen now and opens a list to change it.
        public static Button Choose(string name, string now, IEnumerable<string> options, Action<string> pick)
        {
            Button b = null; b = Small(now + "  \u25BE", name + ": " + now, () => { var m = new ContextMenu { PlacementTarget = b, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom }; foreach (var x in options) { var o = x; m.Items.Add(Bars.Item(o, () => { b.Content = o + "  \u25BE"; AutomationProperties.SetName(b, name + ": " + o); pick(o); })); } m.IsOpen = true; }); return b;
        }
        public static string Picture(Window owner) { var d = new OpenFileDialog { Title = "Choose a wallpaper", Filter = "Pictures|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff" }; return d.ShowDialog(owner) == true ? d.FileName : null; }
        public static CheckBox Switch(string name, Func<bool> get, Action<bool> set) { var c = new CheckBox { Style = (Style)Application.Current.FindResource("Toggle"), IsChecked = get(), Margin = new Thickness(12, 0, 0, 0) }; AutomationProperties.SetName(c, name); c.Click += (s, e) => { try { set(c.IsChecked == true); } catch { } c.IsChecked = get(); }; return c; }
        // Asks something in a window of our own. Gives null for no, otherwise "" or the typed text. After `seconds` it counts as no.
        public static string Ask(Window owner, string text, bool typed, string yes = "OK", string no = "Cancel", int seconds = 0)
        {
            string r = null; var w = new Window { Owner = owner, Title = "Settings question", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Background = Brushes.Transparent, SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, FontFamily = owner.FontFamily };
            var s = new StackPanel { Width = 320 }; s.Children.Add(Ui.T(text, 15)); TextBox b = null; if (typed) { b = new TextBox { FontSize = 14, Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 12, 0, 0), Background = Ui.Card, Foreground = Ui.Text, CaretBrush = Ui.Text, BorderBrush = Ui.Track }; s.Children.Add(b); }
            var f = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) }; var n = Small(no, no, w.Close); n.IsCancel = true; var y = Small(yes, yes, () => { r = typed ? b.Text.Trim() : ""; w.Close(); }); y.IsDefault = true; f.Children.Add(n); f.Children.Add(y); s.Children.Add(f);
            w.Content = new Border { Child = s, Background = Ui.Bg, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(24), Padding = new Thickness(24) };
            if (seconds > 0) { var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; n.Content = no + " (" + seconds + ")"; t.Tick += (o, e) => { n.Content = no + " (" + --seconds + ")"; if (seconds <= 0) w.Close(); }; w.Closed += (o, e) => t.Stop(); t.Start(); }
            if (typed) w.Loaded += (o, e) => b.Focus(); w.ShowDialog(); return r;
        }
    }

    // "Do you want to update right now?", used by the app and by the Dock.
    public class UpdateAsk : Border
    {
        readonly TextBlock note; readonly StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        public UpdateAsk(Updater.Info i, Action yes, Action no)
        {
            Width = 320; Background = Ui.Solid; BorderBrush = Ui.Track; BorderThickness = new Thickness(1); CornerRadius = new CornerRadius(20); Padding = new Thickness(20, 16, 20, 18); var s = new StackPanel(); Child = s;
            s.Children.Add(Ui.T("Do you want to update right now?", 15, null, FontWeights.SemiBold)); s.Children.Add(note = Ui.T("Version " + i.Version + " is ready. It takes a few seconds.", 13, Ui.Dim)); note.Margin = new Thickness(0, 3, 0, 0);
            var y = new Button { Style = (Style)Application.Current.FindResource("Primary"), Content = "Update now" }; AutomationProperties.SetName(y, "Update now"); y.Click += (o, e) => yes(); buttons.Children.Add(y); buttons.Children.Add(Kit.Small("Not now", "Not now", no)); s.Children.Add(buttons);
        }
        public void Say(string text, bool canPress) { note.Text = text; buttons.IsEnabled = canPress; }
    }

    // What the Settings pages read and change. All of it is per user and needs no admin.
    public static class Pc
    {
        // ---- Screen
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string device; public short spec, driver, size, extra; public int fields, x, y, orientation, output; public short color, duplex, yres, tt, collate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string form; public short log; public int bits, w, h, flags, hz, icm, icmIntent, media, dither, r1, r2, pw, ph;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string d, int i, ref MODE m);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettings(ref MODE m, int flags);
        [DllImport("user32.dll", EntryPoint = "ChangeDisplaySettingsW")] static extern int ResetDisplay(IntPtr m, int flags);
        static MODE New() { return new MODE { size = (short)Marshal.SizeOf(typeof(MODE)) }; }
        public static int[] Screen { get { var m = New(); EnumDisplaySettings(null, -1, ref m); return new[] { m.w, m.h, m.hz }; } }
        public static List<int[]> Screens() { var l = new List<int[]>(); var m = New(); for (int i = 0; EnumDisplaySettings(null, i, ref m); i++) if (m.bits == 32 && m.w >= 800 && m.h >= 600) l.Add(new[] { m.w, m.h, m.hz }); return l; }
        // Tried out first; only KeepScreen makes it stay after a restart.
        public static bool TryScreen(int w, int h, int hz, bool keep) { var m = New(); EnumDisplaySettings(null, -1, ref m); m.w = w; m.h = h; m.hz = hz; m.fields = 0x80000 | 0x100000 | 0x400000; return ChangeDisplaySettings(ref m, keep ? 1 : 0) == 0; }
        public static void OldScreen() { ResetDisplay(IntPtr.Zero, 0); }

        // ---- Mouse and keyboard
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool Get(int a, int b, out int v, int f);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool Set(int a, int b, IntPtr v, int f);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool Three(int a, int b, int[] v, int f);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        static int Read(int a) { int v; return Get(a, 0, out v, 0) ? v : -1; }
        public static double PointerSpeed { get { return Read(0x70) * 5; } set { Set(0x71, 0, (IntPtr)Math.Max(1, (int)Math.Round(value / 5)), 3); } }
        public static int WheelLines { get { return Read(0x68); } set { Set(0x69, value, IntPtr.Zero, 3); } }
        public static bool LeftHanded { get { return GetSystemMetrics(23) != 0; } set { Set(0x21, value ? 1 : 0, IntPtr.Zero, 3); } }
        public static bool Precision { get { var a = new int[3]; Three(3, 0, a, 0); return a[2] != 0; } set { Three(4, 0, value ? new[] { 6, 10, 1 } : new[] { 0, 0, 0 }, 3); } }
        public static double KeyRepeat { get { return Math.Round(Read(0x0A) * 100 / 31.0); } set { Set(0x0B, (int)Math.Round(value * 31 / 100), IntPtr.Zero, 3); } }
        public static int KeyDelay { get { return Read(0x16); } set { Set(0x17, value, IntPtr.Zero, 3); } }

        // ---- Screen off and sleep, in minutes. 0 = never.
        [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr r, out IntPtr g);
        [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr r, IntPtr s, ref Guid sub, ref Guid set, out uint v);
        [DllImport("powrprof.dll")] static extern uint PowerReadDCValueIndex(IntPtr r, IntPtr s, ref Guid sub, ref Guid set, out uint v);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
        public static int Idle(bool sleep, bool plugged)
        {
            IntPtr s; if (PowerGetActiveScheme(IntPtr.Zero, out s) != 0) return -1; var sub = new Guid(sleep ? "238c9fa8-0aad-41ed-83f4-97be242c8f20" : "7516b95f-f776-4464-8c53-06167f40cc99"); var set = new Guid(sleep ? "29f6c1db-86da-48c5-9fdb-f2b67b1f44da" : "3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e"); uint v;
            var r = plugged ? PowerReadACValueIndex(IntPtr.Zero, s, ref sub, ref set, out v) : PowerReadDCValueIndex(IntPtr.Zero, s, ref sub, ref set, out v); LocalFree(s); return r != 0 ? -1 : (int)Math.Min(v / 60, 100000);
        }
        public static void SetIdle(bool sleep, bool plugged, int minutes) { Core.Run("powercfg.exe", "/change " + (sleep ? "standby" : "monitor") + "-timeout-" + (plugged ? "ac" : "dc") + " " + minutes); }

        // ---- Recycle Bin and this PC
        [StructLayout(LayoutKind.Sequential)] struct BIN { public int size; public long bytes, items; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string root, ref BIN b);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr h, string root, int flags);
        public static long[] Bin() { var b = new BIN { size = Marshal.SizeOf(typeof(BIN)) }; return SHQueryRecycleBin(null, ref b) == 0 ? new[] { b.items, b.bytes } : new long[] { 0, 0 }; }
        public static void EmptyBin(IntPtr h) { SHEmptyRecycleBin(h, null, 0); } // Windows asks first
        [DllImport("kernel32.dll")] static extern bool GetPhysicallyInstalledSystemMemory(out long kb);
        public static string Ram { get { long kb; double usable = Native.Memory().ullTotalPhys / 1073741824.0; return (GetPhysicallyInstalledSystemMemory(out kb) ? (kb / 1048576.0).ToString("0.#") + " GB (" + usable.ToString("0.0") + " GB usable)" : usable.ToString("0.0") + " GB"); } }
        public static string Size(double b) { return b < 1048576 ? (b / 1024).ToString("0") + " KB" : b < 1073741824 ? (b / 1048576).ToString("0") + " MB" : (b / 1073741824).ToString("0.0") + " GB"; }
        public static string Edition()
        {
            const string p = "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion"; Func<string, string> v = n => Convert.ToString(Core.Read(Registry.LocalMachine, p, n)); int b; int.TryParse(v("CurrentBuild"), out b);
            var name = v("ProductName"); if (b >= 22000) name = name.Replace("Windows 10", "Windows 11"); return name + " " + v("DisplayVersion") + " (" + b + "." + v("UBR") + ")"; // Windows 11 still calls itself 10 here
        }
        public static string Ask(string cls, string field) { try { using (var q = new System.Management.ManagementObjectSearcher("SELECT " + field + " FROM " + cls)) foreach (var o in q.Get()) return Convert.ToString(o[field]).Trim(); } catch { } return "Unknown"; }

        // ---- Installed apps
        public class App { public string Name, Info, Command, Args, Package, Dir; public double Bytes; public DateTime When; }
        public static List<App> Apps()
        {
            var l = new List<App>(); const string u = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall";
            foreach (var root in new[] { RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64), RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32), Registry.CurrentUser })
                using (var k = root.OpenSubKey(u)) if (k != null) foreach (var n in k.GetSubKeyNames()) try
                            {
                                using (var a = k.OpenSubKey(n))
                                {
                                    var name = a.GetValue("DisplayName") as string; var cmd = a.GetValue("UninstallString") as string; if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(cmd) || Core.Same(a.GetValue("SystemComponent"), 1) || a.GetValue("ParentKeyName") != null) continue;
                                    var app = new App { Name = name.Trim(), Info = string.Join("  \u00b7  ", new[] { a.GetValue("Publisher") as string, a.GetValue("DisplayVersion") as string }.Where(x => !string.IsNullOrWhiteSpace(x))), Bytes = Convert.ToDouble(a.GetValue("EstimatedSize") ?? 0) * 1024 };
                                    app.Dir = (a.GetValue("InstallLocation") as string ?? "").Trim(' ', '"'); DateTime.TryParseExact(a.GetValue("InstallDate") as string ?? "", "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out app.When);
                                    if (Core.Same(a.GetValue("WindowsInstaller"), 1)) { app.Command = "msiexec.exe"; app.Args = "/x" + n; } else { string args; app.Command = Split(cmd, out args); app.Args = args; }
                                    l.Add(app);
                                }
                            }
                            catch { }
            try { l.AddRange(StoreApps()); } catch { }
            return l.GroupBy(a => a.Name).Select(g => g.First()).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        // "C:\Program Files\X\un.exe" /S, with or without the quotes.
        public static string Split(string cmd, out string args)
        {
            cmd = Environment.ExpandEnvironmentVariables(cmd.Trim()); int end; if (cmd.StartsWith("\"") && (end = cmd.IndexOf('"', 1)) > 0) { args = cmd.Substring(end + 1).Trim(); return cmd.Substring(1, end - 1); }
            end = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); if (end < 0) { args = ""; return cmd; } args = cmd.Substring(end + 4).Trim(); return cmd.Substring(0, end + 4);
        }
        static List<App> StoreApps()
        {
            var l = new List<App>(); foreach (var p in new Windows.Management.Deployment.PackageManager().FindPackagesForUser("")) try
                {
                    if (p.IsFramework || p.IsResourcePackage || p.SignatureKind == Windows.ApplicationModel.PackageSignatureKind.System) continue; var n = p.DisplayName; if (string.IsNullOrWhiteSpace(n) || n.StartsWith("ms-resource")) continue;
                    var v = p.Id.Version; string dir = null; var when = default(DateTime); try { dir = p.InstalledLocation.Path; when = p.InstalledDate.LocalDateTime; } catch { } l.Add(new App { Dir = dir, When = when, Name = n, Info = p.PublisherDisplayName + "  \u00b7  " + v.Major + "." + v.Minor + "." + v.Build, Package = p.Id.FullName });
                }
                catch { }
            return l;
        }
        // Many apps don't say how big they are, so their folder is added up. Not for a folder that holds more than the app.
        public static double Measure(string dir, Func<bool> stop)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir) || dir.TrimEnd('\\').Split('\\').Length < 3) return 0; double sum = 0; var todo = new Stack<DirectoryInfo>(); todo.Push(new DirectoryInfo(dir));
            while (todo.Count > 0 && !stop()) try { foreach (var x in todo.Pop().EnumerateFileSystemInfos()) { if ((x.Attributes & FileAttributes.ReparsePoint) != 0) continue; var f = x as FileInfo; if (f != null) sum += f.Length; else todo.Push((DirectoryInfo)x); } } catch { } return sum;
        }
        public static async Task<string> Remove(App a)
        {
            if (a.Package != null) { var r = await new Windows.Management.Deployment.PackageManager().RemovePackageAsync(a.Package); return r.ExtendedErrorCode == null ? a.Name + " is uninstalled." : "Windows wouldn\u2019t remove " + a.Name + "."; }
            await Task.Run(() => { using (var p = Process.Start(new ProcessStartInfo(a.Command, a.Args) { UseShellExecute = true })) if (p != null) p.WaitForExit(); }); return "The uninstaller of " + a.Name + " has finished.";
        }
    }

    // Speakers and microphones, and which one Windows uses.
    public static class Sound
    {
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IEnum { int EnumAudioEndpoints(int flow, int state, out IList l); int GetDefaultAudioEndpoint(int flow, int role, out IDev d); }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IList { int GetCount(out int n); int Item(int i, out IDev d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDev { int Activate(ref Guid id, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); int OpenPropertyStore(int mode, out IStore s); int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id); }
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IStore { int GetCount(out int n); int GetAt(int i, out KEY k); int GetValue(ref KEY k, out VAR v); }
        [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IPolicy { int A(); int B(); int C(); int D(); int E(); int F(); int G(); int H(); int I(); int J(); int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role); }
        [StructLayout(LayoutKind.Sequential)] struct KEY { public Guid id; public int pid; }
        [StructLayout(LayoutKind.Sequential)] struct VAR { public short type, a, b, c; public IntPtr p, q; }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref VAR v);
        static IEnum All() { return (IEnum)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))); }
        // name -> id; the one in use comes back in `now`
        public static Dictionary<string, string> List(bool mic, out string now)
        {
            var r = new Dictionary<string, string>(); now = null; try
            {
                var e = All(); IDev d; string cur = null, id; if (e.GetDefaultAudioEndpoint(mic ? 1 : 0, 1, out d) == 0) d.GetId(out cur); IList l; int n; if (e.EnumAudioEndpoints(mic ? 1 : 0, 1, out l) != 0) return r; l.GetCount(out n);
                for (int i = 0; i < n; i++) { l.Item(i, out d); d.GetId(out id); IStore s; d.OpenPropertyStore(0, out s); var k = new KEY { id = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 }; VAR v; s.GetValue(ref k, out v); var name = v.type == 31 ? Marshal.PtrToStringUni(v.p) : "Device " + (i + 1); PropVariantClear(ref v); while (r.ContainsKey(name)) name += " "; r[name] = id; if (id == cur) now = name; }
            }
            catch { } return r;
        }
        public static void Use(string id) { var p = (IPolicy)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9"))); foreach (var role in new[] { 0, 1, 2 }) p.SetDefaultEndpoint(id, role); }
    }

    // Our own Settings app.
    public class SettingsWindow : Window
    {
        public const string Name2 = "System Settings", Message = "FabiosWindowsRemixerSettings";
        static readonly string[] Keys = { "wifi", "bluetooth", "display", "sound", "notifications", "power", "storage", "look", "apps", "accounts", "time", "mouse", "privacy", "update", "about" };
        static readonly string[] Titles = { "Wi-Fi and internet", "Bluetooth and devices", "Display", "Sound", "Notifications", "Power and battery", "Storage", "Customize", "Apps", "Accounts", "Time and language", "Mouse and keyboard", "Privacy and security", "Windows Update", "About this PC" };
        static readonly string[] Icons2 = { "wifi", "bluetooth", "desktop", "sound", "bell", "bolt", "drive", "style", "grid", "person", "clock", "mouse", "lock", "undo", "pc" };
        static readonly string[] Tints = { "#0A84FF", "#0A6CFF", "#5E5CE6", "#E0357A", "#E5484D", "#23A047", "#7C7C82", "#1E9AAE", "#0A84FF", "#7C7C82", "#E8860C", "#7C7C82", "#23A047", "#0A84FF", "#7C7C82" };
        public static void Go(string key) { if (key == "look") Core.Open(Core.Exe, "--page=4"); else Core.Open(Core.Exe, "--settings=" + key); }

        readonly StackPanel list = new StackPanel { Margin = new Thickness(28, 0, 18, 24) }; readonly TextBlock title, status; readonly List<RadioButton> navs = new List<RadioButton>(); Action stopLooking; int page = -1;
        public SettingsWindow(string key)
        {
            Title = Name2; Icon = Ui.Logo; Width = 940; Height = Math.Min(680, SystemParameters.WorkArea.Height); MinWidth = 720; MinHeight = 480; MaxHeight = SystemParameters.WorkArea.Height + 14; WindowStartupLocation = WindowStartupLocation.CenterScreen; StackPanel side; Grid main; Chrome.Dress(this, 250, out side, out main);
            SourceInitialized += (s, e) => { uint pg = Native.RegisterWindowMessage(Message); HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook((IntPtr w, int msg, IntPtr wp, IntPtr lp, ref bool done) => { if (msg == pg && (int)wp >= 0 && (int)wp < navs.Count) navs[(int)wp].IsChecked = true; return IntPtr.Zero; }); };
            var hint = Ui.T("Find a setting", 14, Ui.Dim); hint.IsHitTestVisible = false; hint.Margin = new Thickness(14, 0, 0, 0); hint.VerticalAlignment = VerticalAlignment.Center; var find = new TextBox { FontSize = 14, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Ui.Text, CaretBrush = Ui.Text, Padding = new Thickness(10, 7, 10, 7) }; AutomationProperties.SetName(find, "Find a setting");
            var fg = new Grid(); fg.Children.Add(hint); fg.Children.Add(find); side.Children.Add(new Border { Child = fg, Background = Ui.Card, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Margin = new Thickness(2, 0, 2, 10) });
            for (int i = 0; i < Keys.Length; i++) { int n = i; var row = Glyph.Row(Glyph.Tile(Icons2[i], Tints[i]), Titles[i]); ((TextBlock)row.Children[1]).MaxWidth = 170; var r = new RadioButton { Style = (Style)FindResource("Nav"), GroupName = "settings", Content = row }; AutomationProperties.SetName(r, Titles[i]); r.Checked += (s, e) =>
                {
                    if (Keys[n] == "look") { Go("look"); Dispatcher.BeginInvoke((Action)(() => navs[Math.Max(0, page)].IsChecked = true)); } // all of that is on one page of the app
                    else if (n != page) Show(n);
                }; navs.Add(r); side.Children.Add(r); }
            find.TextChanged += (s, e) =>
            {
                var q = find.Text.Trim(); hint.Visibility = find.Text == "" ? Visibility.Visible : Visibility.Collapsed; Func<string, bool> hit = x => x.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0;
                for (int i = 0; i < Keys.Length; i++) navs[i].Visibility = q == "" || hit(Titles[i]) || Link.All.Any(l => l.Key == Keys[i] && (hit(l.Name) || hit(l.Words))) ? Visibility.Visible : Visibility.Collapsed;
            };
            find.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) { var f = navs.FirstOrDefault(x => x.Visibility == Visibility.Visible); if (f != null) f.IsChecked = true; } };
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); main.RowDefinitions.Add(new RowDefinition()); main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            title = Ui.T("", 28, null, FontWeights.Bold); title.Margin = new Thickness(28, 30, 120, 16); main.Children.Add(title); var sc = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }; Grid.SetRow(sc, 1); main.Children.Add(sc);
            status = Ui.T("", 13, Ui.Dim); status.Margin = new Thickness(30, 8, 20, 12); Grid.SetRow(status, 2); main.Children.Add(status);
            Closed += (s, e) => { if (stopLooking != null) stopLooking(); }; navs[Math.Max(0, Array.IndexOf(Keys, key ?? ""))].IsChecked = true;
        }
        public static int IndexOf(string key) { return Math.Max(0, Array.IndexOf(Keys, key ?? "")); }

        // ---- Building blocks
        void Head(string s) { var t = Ui.T(s, 14, Ui.Dim, FontWeights.SemiBold); t.Margin = new Thickness(18, 2, 0, 7); list.Children.Add(t); }
        StackPanel Group() { return Kit.Group(list); }
        void Slide(Panel g, string name, Func<double> get, Action<double> set) { var x = Hardware.Slider(name, get, set, 320); x.Margin = new Thickness(18, 10, 18, 10); g.Children.Add(x); }
        // The few things only Windows itself can change.
        void Rest(params string[] nameAndUri) { Head("Only in Windows itself"); var g = Group(); for (int i = 0; i < nameAndUri.Length; i += 2) { var uri = nameAndUri[i + 1]; Kit.Row(g, nameAndUri[i], null, Kit.Small("Open", "Open " + nameAndUri[i], () => Core.Open(uri))); } }
        // Reads something slow in the background and shows it if the page is still open.
        void Later<T>(Func<T> read, Action<T> show) { int p = page; Task.Run(read).ContinueWith(t => Dispatcher.BeginInvoke((Action)(() => { if (p != page) return; if (t.IsFaulted) status.Text = "Windows didn\u2019t answer. Open this page again to retry."; else show(t.Result); }))); }
        static string Minutes(int m) { return m == 0 ? "Never" : m < 60 ? m + " min" : m == 60 ? "1 hour" : m % 60 == 0 ? m / 60 + " hours" : m + " min"; }

        void Show(int p)
        {
            if (stopLooking != null) { stopLooking(); stopLooking = null; } page = p; title.Text = Titles[p]; status.Text = ""; list.Children.Clear();
            switch (Keys[p])
            {
                case "wifi": Group().Children.Add(new WifiView(true)); Rest("Ethernet", "ms-settings:network-ethernet", "VPN", "ms-settings:network-vpn", "Mobile hotspot", "ms-settings:network-mobilehotspot", "Aeroplane mode", "ms-settings:network-airplanemode", "Proxy", "ms-settings:network-proxy"); break;
                case "bluetooth": BluetoothPage(); break;
                case "display": DisplayPage(); break;
                case "sound": SoundPage(); break;
                case "notifications": NotificationsPage(); break;
                case "power": PowerPage(); break;
                case "storage": StoragePage(); break;
                case "apps": AppsPage(); break;
                case "accounts": { var g = Group(); Kit.Row(g, Environment.UserName, "Signed in on " + Environment.MachineName); Rest("Your picture and details", "ms-settings:yourinfo", "Password, PIN and fingerprint", "ms-settings:signinoptions", "Email and accounts", "ms-settings:emailandaccounts", "Family and other people", "ms-settings:otherusers", "Backup", "ms-settings:backup"); break; }
                case "time": TimePage(); break;
                case "mouse": MousePage(); break;
                case "privacy": Rest("Windows Security", "windowsdefender:", "Camera", "ms-settings:privacy-webcam", "Microphone", "ms-settings:privacy-microphone", "Location", "ms-settings:privacy-location", "General privacy", "ms-settings:privacy-general", "Diagnostics", "ms-settings:privacy-feedback", "Find my device", "ms-settings:findmydevice", "Device encryption", "ms-settings:deviceencryption"); break;
                case "update": { var g = Group(); Kit.Row(g, Pc.Edition(), "Your version of Windows"); Rest("Check for updates", "ms-settings:windowsupdate", "Update history", "ms-settings:windowsupdate-history", "Recovery", "ms-settings:recovery", "Activation", "ms-settings:activation"); break; }
                default: AboutPage(); break;
            }
        }

        void BluetoothPage()
        {
            var g = Group(); var power = new CheckBox { Style = (Style)FindResource("Toggle"), IsEnabled = false }; AutomationProperties.SetName(power, "Bluetooth"); Kit.Row(g, "Bluetooth", null, power); int p = page; Head("Your devices"); var mine = Group(); Kit.Row(mine, "Looking\u2026", null); Head("Add a device"); var near = Group();
            Action load = null; Action<Gadget> add = null; Button start = null;
            Func<string, bool, string> ask = (t, typed) => (string)Dispatcher.Invoke((Func<string>)(() => Kit.Ask(this, t, typed)));
            load = async () =>
            {
                var on = await Radios.IsOn(false); if (p != page) return; mine.Children.Clear(); near.Children.Clear();
                if (on == null) { Kit.Row(mine, "This PC has no Bluetooth", null); Kit.Row(near, "Not available", null); return; }
                power.IsEnabled = true; power.IsChecked = on == true; if (on == false) { Kit.Row(mine, "Bluetooth is off", "Turn it on to see your devices."); Kit.Row(near, "Bluetooth is off", null); return; }
                List<Gadget> l = null; string bad = null; try { l = await Blue.Paired(); } catch (Exception e) { bad = e.Message; } if (p != page) return;
                if (bad != null) Kit.Row(mine, "Couldn\u2019t read your devices", bad); else if (l.Count == 0) Kit.Row(mine, "Nothing added yet", null);
                else foreach (var x in l) { var d = x; Kit.Row(mine, d.Name, d.On ? "Connected" : "Not connected. It connects by itself when you turn it on.", Kit.Small("Remove", "Remove " + d.Name, async () => { if (!Bars.Confirm("Remove " + d.Name + "?\n\nYou can add it again later.")) return; bool ok = false; try { ok = await Blue.Remove(d); } catch { } status.Text = ok ? d.Name + " is removed." : "Windows couldn\u2019t remove " + d.Name + "."; if (p == page) load(); })); }
                Kit.Row(near, "Look for new devices", "Put the device in pairing mode first.", start = Kit.Small("Look", "Look for new devices", () =>
                {
                    start.IsEnabled = false; start.Content = "Looking\u2026"; var seen = new HashSet<string>(); if (stopLooking != null) stopLooking();
                    try { stopLooking = Blue.Look(d => Dispatcher.BeginInvoke((Action)(() => { if (p == page && seen.Add(d.Name)) add(d); }))); } catch { status.Text = "Windows didn\u2019t let the app look for devices."; }
                }));
            };
            add = d => { Button b = null; b = Kit.Small("Add", "Add " + d.Name, async () => { b.IsEnabled = false; b.Content = "Adding\u2026"; string r; try { r = await Blue.Pair(d, ask); } catch (Exception e) { r = "Couldn\u2019t add " + d.Name + ": " + e.Message; } status.Text = r ?? d.Name + " is added."; if (p != page) return; if (r == null) { if (stopLooking != null) { stopLooking(); stopLooking = null; } load(); } else { b.IsEnabled = true; b.Content = "Add"; } }); Kit.Row(near, d.Name, null, b); };
            power.Click += async (s, e) => { bool want = power.IsChecked == true; power.IsEnabled = false; status.Text = want ? "Turning Bluetooth on\u2026" : "Turning Bluetooth off\u2026"; bool ok = await Radios.Set(false, want); await Task.Delay(700); if (p != page) return; status.Text = ok ? "" : "Windows didn\u2019t let the app switch Bluetooth."; load(); };
            load(); Rest("Printers and scanners", "ms-settings:printers", "Cameras", "ms-settings:camera", "Phone Link", "ms-settings:mobile-devices", "AutoPlay", "ms-settings:autoplay", "USB", "ms-settings:usb");
        }
        void DisplayPage()
        {
            var now = Pc.Screen; var all = Pc.Screens(); Func<int, int, string> name = (w, h) => w + " \u00d7 " + h;
            var sizes = all.GroupBy(m => name(m[0], m[1])).OrderByDescending(x => x.First()[0] * x.First()[1]).ToList(); var rates = all.Where(m => m[0] == now[0] && m[1] == now[1]).Select(m => m[2]).Distinct().OrderByDescending(x => x).ToList();
            var g = Group(); Kit.Row(g, "Resolution", "The biggest one is usually the sharpest.", Kit.Choose("Resolution", name(now[0], now[1]), sizes.Select(x => x.Key), t => { var m = sizes.First(x => x.Key == t).OrderByDescending(x => x[2]).First(); Try(m[0], m[1], m[2]); }));
            Kit.Row(g, "Refresh rate", "Higher looks smoother and uses more battery.", Kit.Choose("Refresh rate", now[2] + " Hz", rates.Select(r => r + " Hz"), t => Try(now[0], now[1], int.Parse(t.Split(' ')[0]))));
            Kit.Row(g, "Text and app size", Math.Round(Ui.Scale * 100) + "% now", Kit.Small("Open in Windows", "Open text and app size", () => Core.Open("ms-settings:display"))); Slide(g, "Brightness", () => Hardware.Brightness, v => Hardware.Brightness = v); Rest("Night light", "ms-settings:nightlight", "Second screen", "ms-settings:display", "Graphics for each app", "ms-settings:display-advancedgraphics");
        }
        // If the picture goes black you can't press anything, so the old one comes back by itself.
        void Try(int w, int h, int hz)
        {
            if (!Pc.TryScreen(w, h, hz, false)) { status.Text = "This screen can\u2019t show that."; Show(page); return; }
            if (Kit.Ask(this, "Keep this picture?\n\nIt goes back by itself if you don\u2019t answer.", false, "Keep", "Go back", 15) != null) Pc.TryScreen(w, h, hz, true); else Pc.OldScreen(); Show(page);
        }

        void SoundPage()
        {
            var g = Group(); Slide(g, "Volume", () => Hardware.Volume, v => Hardware.Volume = v); Slide(g, "Microphone", () => Hardware.Mic, v => Hardware.Mic = v); var d = Group(); Kit.Row(d, "Looking for speakers\u2026", null);
            Later(() => { string a, b; var o = Sound.List(false, out a); var i = Sound.List(true, out b); return new { o, i, a, b }; }, r =>
            {
                d.Children.Clear(); Action<string, string, Dictionary<string, string>, string> row = (t, none, l, now) => { if (l.Count == 0) Kit.Row(d, t, none); else Kit.Row(d, t, null, Kit.Choose(t, now ?? "Choose", l.Keys, n => { try { Sound.Use(l[n]); status.Text = "Now using " + n.Trim() + "."; } catch { status.Text = "Windows didn\u2019t switch to " + n.Trim() + "."; } Show(page); })); };
                row("Play sound through", "No speakers found.", r.o, r.a); row("Listen with", "No microphone found.", r.i, r.b);
            });
            Rest("Volume for each app", "ms-settings:apps-volume", "All sound devices", "ms-settings:sound-devices");
        }

        const string Push = "Software\\Microsoft\\Windows\\CurrentVersion\\PushNotifications";
        void NotificationsPage()
        {
            var g = Group(); Kit.Row(g, "Notifications", "From apps and other senders.", Kit.Switch("Notifications", () => !Core.Same(Core.Read(Registry.CurrentUser, Push, "ToastEnabled"), 0), on => { using (var k = Registry.CurrentUser.CreateSubKey(Push)) k.SetValue("ToastEnabled", on ? 1 : 0); }));
            Rest("Choose for each app", "ms-settings:notifications", "Do not disturb", "ms-settings:quiethours");
        }

        void PowerPage()
        {
            var b = System.Windows.Forms.SystemInformation.PowerStatus; var g = Group(); if (b.BatteryLifePercent <= 1) Kit.Row(g, "Battery", Math.Round(b.BatteryLifePercent * 100) + "%" + (b.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online ? ", plugged in" : b.BatteryLifeRemaining > 0 ? ", about " + b.BatteryLifeRemaining / 3600 + " h " + b.BatteryLifeRemaining / 60 % 60 + " min left" : "")); else Kit.Row(g, "Battery", "This PC has none.");
            Head("When you\u2019re away"); g = Group(); var steps = new[] { 1, 2, 3, 5, 10, 15, 20, 30, 45, 60, 120, 180, 300, 0 };
            foreach (var sleep in new[] { false, true }) foreach (var ac in new[] { false, true }) { bool s = sleep, a = ac; int v = Pc.Idle(s, a); if (v < 0) continue; Kit.Row(g, s ? "Sleep after" : "Turn the screen off after", a ? "Plugged in" : "On battery", Kit.Choose((s ? "Sleep" : "Screen off") + (a ? ", plugged in" : ", on battery"), Minutes(v), steps.Select(Minutes), t => { var m = steps.First(x => Minutes(x) == t); Task.Run(() => Pc.SetIdle(s, a, m)); status.Text = "Saved."; })); }
            Rest("Power mode and battery saver", "ms-settings:powersleep", "Battery use for each app", "ms-settings:batterysaver-usagedetails");
        }

        void StoragePage()
        {
            var g = Group(); foreach (var x in DriveInfo.GetDrives()) try
                {
                    if (!x.IsReady) continue; var d = x; double used = 1 - (double)d.TotalFreeSpace / d.TotalSize; var bar = new Grid { Width = 180, Height = 8 }; bar.Children.Add(new Border { CornerRadius = new CornerRadius(4), Background = Ui.Track, Opacity = 0.6 }); bar.Children.Add(new Border { CornerRadius = new CornerRadius(4), Background = used > 0.9 ? Brushes.IndianRed : Ui.Accent, HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(8, 180 * used) });
                    Kit.Row(g, (d.VolumeLabel == "" ? "Drive" : d.VolumeLabel) + " (" + d.Name.TrimEnd('\\') + ")", Pc.Size(d.TotalFreeSpace) + " free of " + Pc.Size(d.TotalSize), bar, Kit.Small("Open", "Open drive " + d.Name, () => Core.Open(Core.Exe, "--files " + d.Name + "\\")));
                }
                catch { }
            g = Group(); var bin = g; Later(() => Pc.Bin(), b => Kit.Row(bin, "Recycle Bin", b[0] == 0 ? "Empty" : b[0] + (b[0] == 1 ? " item, " : " items, ") + Pc.Size(b[1]), b[0] == 0 ? null : Kit.Small("Empty", "Empty the Recycle Bin", () => { Pc.EmptyBin(new WindowInteropHelper(this).Handle); Show(page); })));
            Rest("Clean up temporary files", "ms-settings:storagesense", "Where new things are saved", "ms-settings:savelocations");
        }

        void AppsPage()
        {
            var find = new TextBox { FontSize = 14, Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 12), Background = Ui.Card, Foreground = Ui.Text, CaretBrush = Ui.Text, BorderBrush = Ui.Track }; AutomationProperties.SetName(find, "Find an app"); list.Children.Add(find); var all = new List<Pc.App>(); Action fill = () => { };
            var top = Group(); Kit.Row(top, "Sort by", null, Kit.Choose("Sort by", Opt.Get("appsort"), new[] { "Biggest first", "Smallest first", "Name", "Newest first" }, t => { Opt.Set("appsort", t); fill(); })); var g = Group(); Kit.Row(g, "Looking at your apps\u2026", null);
            Rest("Default apps", "ms-settings:defaultapps", "Optional features", "ms-settings:optionalfeatures"); Head("Startup"); Kit.Row(Group(), "Apps that start with Windows", null, Kit.Small("Open", "Open startup apps", () => Core.Open(Core.Exe, "--page=1"))); int mine = page;
            fill = () =>
            {
                g.Children.Clear(); var l = all.Where(a => a.Name.IndexOf(find.Text.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0); double most = Math.Max(1, all.Select(a => a.Bytes).DefaultIfEmpty(0).Max());
                if (Opt.Is("appsort", "Biggest first")) l = l.OrderByDescending(a => a.Bytes); else if (Opt.Is("appsort", "Smallest first")) l = l.OrderBy(a => a.Bytes == 0 ? double.MaxValue : a.Bytes); else if (Opt.Is("appsort", "Newest first")) l = l.OrderByDescending(a => a.When);
                foreach (var x in l)
                {
                    var a = x; var size = Ui.T(a.Bytes > 0 ? Pc.Size(a.Bytes) : "\u2013", 15, null, FontWeights.SemiBold); size.Width = 78; size.TextAlignment = TextAlignment.Right; var bar = new Grid { Width = 80, Height = 6, Margin = new Thickness(12, 0, 0, 0) };
                    bar.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = Ui.Track, Opacity = 0.5 }); if (a.Bytes > 0) bar.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = Ui.Accent, HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(4, 80 * a.Bytes / most) });
                    Kit.Row(g, a.Name, a.Info + (a.When.Year > 2000 ? "  \u00b7  " + a.When.ToString("d MMM yyyy") : ""), bar, size, Kit.Small("Uninstall", "Uninstall " + a.Name, async () => { if (!Bars.Confirm("Uninstall " + a.Name + "?")) return; status.Text = "Uninstalling " + a.Name + "\u2026"; string r; try { r = await Pc.Remove(a); } catch (Exception e) { r = "That didn\u2019t work: " + e.Message; } if (page == Array.IndexOf(Keys, "apps")) Show(page); status.Text = r; }));
                }
                if (g.Children.Count == 0) Kit.Row(g, "No app matches", null); status.Text = all.Count + " apps, " + Pc.Size(all.Sum(a => a.Bytes)) + " together";
            };
            Later(() => Pc.Apps(), found =>
            {
                all = found; fill(); var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }; wait.Tick += (s, e) => { wait.Stop(); fill(); }; find.TextChanged += (s, e) => { wait.Stop(); wait.Start(); };
                var unknown = found.Where(a => a.Bytes == 0).ToList(); if (unknown.Count == 0) return; status.Text += ". Measuring the rest\u2026";
                new System.Threading.Thread(() => { foreach (var a in unknown) { if (page != mine) return; a.Bytes = Pc.Measure(a.Dir, () => page != mine); } Dispatcher.BeginInvoke((Action)(() => { if (page == mine && all == found) fill(); })); }) { IsBackground = true, Priority = System.Threading.ThreadPriority.Lowest }.Start();
            });
        }

        void TimePage()
        {
            var g = Group(); var zones = TimeZoneInfo.GetSystemTimeZones(); TimeZoneInfo.ClearCachedData(); var now = TimeZoneInfo.Local; Kit.Row(g, DateTime.Now.ToString("dddd d MMMM, ") + DateTime.Now.ToString(Bars.TimeFormat), null);
            Kit.Row(g, "Time zone", now.DisplayName, Kit.Choose("Time zone", "Change", zones.Select(z => z.DisplayName), t => { var z = zones.First(x => x.DisplayName == t); Task.Run(() => Core.Run("tzutil.exe", "/s \"" + z.Id + "\"")).ContinueWith(_ => Dispatcher.BeginInvoke((Action)(() => { if (Keys[page] == "time") Show(page); status.Text = "Time zone saved."; }))); }));
            Kit.Row(g, "Clock in the top bar", null, Kit.Choose("Clock", Opt.Get("clock"), new[] { "12 hour", "24 hour" }, t => { Opt.Set("clock", t); Core.ReloadBars(); })); Rest("Set the time automatically", "ms-settings:dateandtime", "Language and region", "ms-settings:regionlanguage", "Typing", "ms-settings:typing", "Speech", "ms-settings:speech");
        }

        void MousePage()
        {
            var g = Group(); Slide(g, "Pointer speed", () => Pc.PointerSpeed, v => Pc.PointerSpeed = v); Kit.Row(g, "Speed up when you move fast", "Windows calls this pointer precision. Many players turn it off.", Kit.Switch("Pointer precision", () => Pc.Precision, v => Pc.Precision = v));
            Kit.Row(g, "Swap left and right buttons", "For left-handed use.", Kit.Switch("Swap mouse buttons", () => Pc.LeftHanded, v => Pc.LeftHanded = v)); Kit.Row(g, "Lines for each scroll step", null, Kit.Choose("Lines", Pc.WheelLines < 0 ? "A page" : Pc.WheelLines + "", new[] { "1", "2", "3", "5", "7", "10" }, t => Pc.WheelLines = int.Parse(t)));
            Head("Keyboard"); g = Group(); Slide(g, "Key repeat", () => Pc.KeyRepeat, v => Pc.KeyRepeat = v); var d = new[] { "Short", "Medium", "Long", "Longest" }; Kit.Row(g, "Wait before a key repeats", null, Kit.Choose("Key delay", d[Math.Max(0, Math.Min(3, Pc.KeyDelay))], d, t => Pc.KeyDelay = Array.IndexOf(d, t))); Rest("Touchpad", "ms-settings:devices-touchpad", "Pointer size and colour", "ms-settings:easeofaccess-mousepointer", "Accessibility", "ms-settings:easeofaccess");
        }

        void AboutPage()
        {
            var g = Group(); Kit.Row(g, "Looking\u2026", null); Later(() => new[] { "Name", Environment.MachineName, "Processor", Pc.Ask("Win32_Processor", "Name"), "Memory", Pc.Ram, "Graphics", Pc.Ask("Win32_VideoController", "Name"), "Model", Pc.Ask("Win32_ComputerSystem", "Manufacturer") + " " + Pc.Ask("Win32_ComputerSystem", "Model"), "Windows", Pc.Edition(), "On since", (DateTime.Now - TimeSpan.FromMilliseconds(Native.GetTickCount64())).ToString("d MMMM, HH:mm") }, r =>
            {
                g.Children.Clear(); for (int i = 0; i < r.Length; i += 2) Kit.Row(g, r[i], r[i + 1]);
                Kit.Row(g, "Copy all of this", null, Kit.Small("Copy", "Copy the details", () => { try { Clipboard.SetText(string.Join("\r\n", Enumerable.Range(0, r.Length / 2).Select(i => r[i * 2] + ": " + r[i * 2 + 1]))); status.Text = "Copied."; } catch { } }));
            });
            Rest("Rename this PC", "ms-settings:about", "Recovery", "ms-settings:recovery", "Troubleshoot", "ms-settings:troubleshoot");
        }
    }
}
