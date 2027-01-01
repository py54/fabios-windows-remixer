using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace Remixer
{
    // Every choice on the Style page. Stored as plain text in the registry.
    public static class Opt
    {
        const string Key = Core.AppKey + "\\Style";
        public static readonly Dictionary<string, string> Default = new Dictionary<string, string> { { "colour", "Blue" }, { "theme", "Match Windows" }, { "dock", "Medium" }, { "grow", "A bit" }, { "tuck", "When covered" }, { "bar", "Show" }, { "start", "Custom" }, { "files", "Custom" }, { "clock", "12 hour" }, { "plate", "Frosted" }, { "logo", "Windows" }, { "batt", "Show" }, { "settings", "Custom" }, { "tasks", "Custom" }, { "menu", "Custom" }, { "autostart", "On" }, { "boot", "Show" }, { "appsort", "Biggest first" }, { "cells", "Medium" }, { "keys", "Custom" }, { "tray", "Show" }, { "idle", "Off" }, { "boost", "Off" } };
        // Kept in memory: the keyboard hook and the Dock ask many times a second.
        static readonly ConcurrentDictionary<string, string> known = new ConcurrentDictionary<string, string>();
        public static string Get(string n) { return known.GetOrAdd(n, k => Core.Read(Registry.CurrentUser, Key, k) as string ?? Default[k]); }
        public static void Set(string n, string v) { using (var k = Registry.CurrentUser.CreateSubKey(Key)) k.SetValue(n, v); known.Clear(); }
        public static void Reset() { Registry.CurrentUser.DeleteSubKeyTree(Key, false); known.Clear(); }
        public static void Reread() { known.Clear(); }
        public static bool Is(string n, string v) { return Get(n) == v; }
    }

    // Icons load on one background thread so nothing on screen waits for them.
    public static class Icons
    {
        static readonly BlockingCollection<Action> work = new BlockingCollection<Action>(); static readonly ConcurrentDictionary<string, ImageSource> cache = new ConcurrentDictionary<string, ImageSource>();
        static Icons() { var t = new Thread(() => { foreach (var a in work.GetConsumingEnumerable()) try { a(); } catch { } }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }; t.SetApartmentState(ApartmentState.STA); t.Start(); }
        public static void Run(Action a) { work.Add(a); }
        // Files raises this when it leaves a folder, so icons still waiting for the old folder are skipped.
        public static volatile int Turn;
        public static void Into(Image img, string key, string path, int px, int flags)
        {
            int turn = Turn;
            ImageSource s; if (cache.TryGetValue(key, out s)) { img.Source = s; return; }
            img.Tag = key; work.Add(() => { if (turn != Turn) return; ImageSource r; if (!cache.TryGetValue(key, out r)) { r = Native.IconOf(path, px, flags); if (cache.Count > 1500) cache.Clear(); if (r != null) cache[key] = r; } img.Dispatcher.BeginInvoke((Action)(() => { if ((string)img.Tag == key) img.Source = r; })); });
        }
    }

    public class Link
    {
        public string Name, Key, Words; Link(string n, string k, string w) { Name = n; Key = k; Words = w; }
        public void Open() { SettingsWindow.Go(Key); }
        public static readonly Link[] All = {
            new Link("Wi-Fi","wifi","internet network"), new Link("Bluetooth and devices","bluetooth","headphones mouse controller printer"), new Link("Display","display","screen resolution scale brightness night light"),
            new Link("Sound","sound","volume speaker microphone"), new Link("Power and battery","power","sleep"), new Link("Notifications","notifications","do not disturb"),
            new Link("Wallpaper and themes","look","background colours lock screen"), new Link("Installed apps","apps","uninstall remove"), new Link("Default apps","apps","browser"),
            new Link("Storage","storage","disk space clean"), new Link("Touchpad","mouse","gestures scroll"), new Link("Mouse","mouse","pointer speed double click"), new Link("Cursor","mouse","mouse pointer size colour style trails"), new Link("Clean up storage","storage","storage cleaner temporary files cache junk"), new Link("Accessibility","ease","magnifier narrator contrast captions ease of access"), new Link("Gaming","more","game bar captures"), new Link("Control Panel","more","old settings device manager multitasking clipboard remote desktop"), new Link("Language and keyboard","time","typing"),
            new Link("Date and time","time","clock time zone"), new Link("Your account","accounts","profile picture"), new Link("Sign-in options","accounts","password pin fingerprint"), new Link("Privacy and security","privacy","permissions camera"),
            new Link("Windows Update","update","updates"), new Link("Accessibility","ease","sticky keys filter magnifier narrator colour blind mono animations"), new Link("Printers","bluetooth","print scanner"), new Link("Clipboard and gaming","more","snap game mode record clipboard history"), new Link("Proxy and hotspot","wifi","aeroplane airplane"), new Link("About this PC","about","specs name version") };
    }

    // The small icons of Discord, Steam and the like live on the Windows taskbar. It is shown for a moment, still fully see-through, because Windows empties it while it is hidden or slid away.
    public static class Tray
    {
        public static volatile bool Busy;
        static T Peek<T>(Func<List<AutomationElement>, T> use)
        {
            var h = Native.FindWindow("Shell_TrayWnd", null); if (h == IntPtr.Zero) return default(T); Busy = true;
            try
            {
                if (!Bars.ShowTaskbar) { Native.SetTaskbarState(2); Native.ShowWindow(h, 8); } var l = new List<AutomationElement>();
                for (int i = 0; i < 40 && l.Count == 0; i++) { try { l = AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ClassNameProperty, "SystemTray.NormalButton")).Cast<AutomationElement>().ToList(); } catch { } if (l.Count == 0) Thread.Sleep(50); }
                return use(l);
            }
            finally { Busy = false; if (!Bars.ShowTaskbar) Core.HideTaskbar(); }
        }
        // The ones Windows keeps on the taskbar itself. The rest is in its list of hidden icons.
        public static List<string> Shown() { return Peek(l => l.Where(x => x.Current.AutomationId == "NotifyItemIcon").Select(x => x.Current.Name).Where(n => n != "").ToList()) ?? new List<string>(); }
        // Without a name it opens the hidden ones, in Windows' own list, where left and right clicks both work.
        public static bool Open(string name)
        {
            return Peek(l =>
            {
                var b = l.FirstOrDefault(x => name == null ? x.Current.AutomationId == "SystemTrayIcon" : x.Current.Name == name); if (b == null) return false; ((InvokePattern)b.GetCurrentPattern(InvokePattern.Pattern)).Invoke(); Thread.Sleep(300); return true;
            });
        }
    }

    // Volume and brightness
    public static class Hardware
    {
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IEnum { int NotUsed(); int GetDefaultAudioEndpoint(int flow, int role, out IDevice d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDevice { int Activate(ref Guid id, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IVolume { int A(); int B(); int C(); int D(); int SetMasterVolumeLevelScalar(float v, ref Guid g); int E(); int GetMasterVolumeLevelScalar(out float v); int F(); int G(); int H(); int I(); int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid g); }
        static IVolume Vol(int flow = 0) { var e = (IEnum)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))); IDevice d; e.GetDefaultAudioEndpoint(flow, 1, out d); var id = typeof(IVolume).GUID; object o; d.Activate(ref id, 23, IntPtr.Zero, out o); return (IVolume)o; }
        public static double Volume
        {
            get { try { float v; Vol().GetMasterVolumeLevelScalar(out v); return v * 100; } catch { return -1; } }
            set { try { var g = Guid.Empty; var v = Vol(); v.SetMasterVolumeLevelScalar((float)(value / 100), ref g); if (value > 0) v.SetMute(false, ref g); } catch { } }
        }
        public static double Mic
        {
            get { try { float v; Vol(1).GetMasterVolumeLevelScalar(out v); return v * 100; } catch { return -1; } }
            set { try { var g = Guid.Empty; Vol(1).SetMasterVolumeLevelScalar((float)(value / 100), ref g); } catch { } }
        }
        public static double Brightness
        {
            get { try { using (var q = new System.Management.ManagementObjectSearcher("root\\wmi", "SELECT CurrentBrightness FROM WmiMonitorBrightness")) foreach (var o in q.Get()) return Convert.ToDouble(o["CurrentBrightness"]); } catch { } return -1; }
            set { try { using (var q = new System.Management.ManagementObjectSearcher("root\\wmi", "SELECT * FROM WmiMonitorBrightnessMethods")) foreach (System.Management.ManagementObject o in q.Get()) { o.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)value }); return; } } catch { } }
        }
        const string Themes = "Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize";
        public static bool DarkMode
        {
            get { var v = Core.Read(Registry.CurrentUser, Themes, "AppsUseLightTheme"); return v is int && (int)v == 0; }
            set { using (var k = Registry.CurrentUser.CreateSubKey(Themes)) { k.SetValue("AppsUseLightTheme", value ? 0 : 1); k.SetValue("SystemUsesLightTheme", value ? 0 : 1); } Native.Broadcast("ImmersiveColorSet"); }
        }

        // A labelled slider that reads its value in the background. It hides itself if this PC doesn't have the control.
        public static FrameworkElement Slider(string name, Func<double> get, Action<double> set, double width)
        {
            var d = new DockPanel { Margin = new Thickness(0, 6, 0, 6) }; var pct = Ui.T("", 13, Ui.Dim); pct.Width = 42; pct.TextAlignment = TextAlignment.Right; DockPanel.SetDock(pct, Dock.Right); d.Children.Add(pct); var l = Glyph.Row(new Border { Child = Glyph.Of(name == "Volume" ? "sound" : name == "Microphone" ? "mic" : name == "Pointer speed" ? "mouse" : name == "Key repeat" ? "keys" : "sun", 19, Ui.Text), Margin = new Thickness(0, 0, 9, 0) }, name); ((TextBlock)l.Children[1]).Foreground = Ui.Text; ((TextBlock)l.Children[1]).FontSize = 14; l.Width = name.Length > 10 ? 140 : 112; l.VerticalAlignment = pct.VerticalAlignment = VerticalAlignment.Center; d.Children.Add(l);
            var s = new Slider { Minimum = 0, Maximum = 100, Width = width, Style = (Style)Application.Current.FindResource("Slide"), IsMoveToPointEnabled = true, IsEnabled = false }; AutomationProperties.SetName(s, name); d.Children.Add(s); bool ready = false, writing = false; double want = -1;
            s.ValueChanged += (o, e) => { pct.Text = Math.Round(s.Value) + "%"; if (!ready) return; want = s.Value; if (writing) return; writing = true; Task.Run(() => { while (want >= 0) { var v = want; want = -1; set(v); } writing = false; }); };
            Task.Run(get).ContinueWith(t => d.Dispatcher.BeginInvoke((Action)(() => { if (t.Result < 0) { d.Visibility = Visibility.Collapsed; return; } s.Value = t.Result; pct.Text = Math.Round(t.Result) + "%"; s.IsEnabled = ready = true; }))); return d;
        }
    }

    // A glass pop-up that closes when you click somewhere else or press Esc.
    public class Pop : Window
    {
        protected readonly Border Glass; readonly Grid root = new Grid(); bool closing;
        // True for a window that is only hidden, so it opens at once the next time.
        protected bool Stays;
        static readonly Dictionary<Type, Pop> open = new Dictionary<Type, Pop>(); static readonly Dictionary<Type, DateTime> closed = new Dictionary<Type, DateTime>();
        protected Pop(double w, double h)
        {
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; Topmost = true; Title = "Remixer " + GetType().Name; FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI, Inter"); UseLayoutRounding = true;
            Width = w + 32; Height = Math.Min(h + 32, SystemParameters.PrimaryScreenHeight - 60);
            // A soft shadow made of rings. A real blur is slow to draw.
            var dark = new byte[] { 34, 25, 17, 11, 6, 3 }; for (int i = 0; i < dark.Length; i++) root.Children.Add(new Border { Margin = new Thickness(14 - i * 2, 16 - i * 2, 14 - i * 2, 12 - i * 2), CornerRadius = new CornerRadius(28 + i * 2), BorderThickness = new Thickness(2.5), BorderBrush = new SolidColorBrush(Color.FromArgb(dark[i], 0, 0, 0)), IsHitTestVisible = false });
            Glass = new Border { Margin = new Thickness(16), CornerRadius = new CornerRadius(26), Background = Ui.Bg, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), Padding = new Thickness(20) };
            root.Children.Add(Glass); Content = root;
            Deactivated += (s, e) => Shut(); PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Shut(); };
        }
        protected virtual void Opening() { }
        protected virtual void Hidden() { }
        protected virtual void Shown() { }
        // No fade or slide: measured, that took seven times as long to be ready.
        void Enter()
        {
            closing = false; Ui.Busy(); Opening(); Show(); Activate(); Native.ForceForeground(new WindowInteropHelper(this).Handle); Shown();
        }
        public void Shut() { if (closing || !IsVisible) return; closing = true; open.Remove(GetType()); closed[GetType()] = DateTime.UtcNow; if (Stays) { Hide(); Hidden(); } else Close(); Ui.Rest(20); }
        public static void Toggle<T>(Func<T> make) where T : Pop
        {
            Pop p; if (open.TryGetValue(typeof(T), out p)) { p.Shut(); return; }
            DateTime t; if (closed.TryGetValue(typeof(T), out t) && (DateTime.UtcNow - t).TotalMilliseconds < 250) return; // the same click just closed it
            var w = make(); open[typeof(T)] = w; w.Enter();
        }
        protected static Button Pill(string text, Action a) { var b = new Button { Style = (Style)Application.Current.FindResource("Small"), Content = text, Margin = new Thickness(0, 0, 8, 0) }; b.Click += (s, e) => a(); return b; }
    }

    public class AppItem { public string Name, Id; }

    public class StartMenu : Pop
    {
        static List<AppItem> apps = new List<AppItem>(); static DateTime read; const string Used = Core.AppKey + "\\Used";
        // One Start menu for as long as the Dock runs. It is made ahead of time, so the Windows key only has to show it.
        static StartMenu one; public static StartMenu One { get { return one ?? (one = new StartMenu()); } }
        public static void Forget() { if (one == null) return; var o = one; one = null; o.Close(); }
        public static void Prepare() { Load(() => Application.Current.Dispatcher.BeginInvoke((Action)(() => { if (one != null) return; var w = One; w.ShowActivated = false; w.Left = w.Top = -20000; w.Show(); w.UpdateLayout(); w.Hide(); w.ShowActivated = true; Boot.Step(); }), DispatcherPriority.ApplicationIdle)); }
        public bool Adding; readonly TextBlock hint; readonly TextBox box; readonly StackPanel body = new StackPanel(), home = new StackPanel(), often = new StackPanel(); readonly ScrollViewer scroll; Action first; string shownApps, shownOften;
        public static void Load(Action after = null)
        {
            if ((DateTime.UtcNow - read).TotalSeconds < 60) return; read = DateTime.UtcNow;
            Icons.Run(() =>
            {
                // The same list the Windows Start menu uses, Store apps included.
                var t = Type.GetTypeFromProgID("Shell.Application"); var sh = Activator.CreateInstance(t); Func<object, string, BindingFlags, object[], object> call = (o, n, f, a) => o.GetType().InvokeMember(n, f, null, o, a);
                var items = call(call(sh, "NameSpace", BindingFlags.InvokeMethod, new object[] { "shell:AppsFolder" }), "Items", BindingFlags.InvokeMethod, null); int c = (int)call(items, "Count", BindingFlags.GetProperty, null); var l = new List<AppItem>();
                for (int i = 0; i < c; i++) { var o = call(items, "Item", BindingFlags.InvokeMethod, new object[] { i }); l.Add(new AppItem { Name = (string)call(o, "Name", BindingFlags.GetProperty, null), Id = (string)call(o, "Path", BindingFlags.GetProperty, null) }); }
                apps = l.Where(x => !string.IsNullOrEmpty(x.Name) && !x.Id.StartsWith("http")).OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList(); if (after != null) after();
            });
        }
        public StartMenu() : base(640, 620)
        {
            Stays = true; var d = new DockPanel(); Glass.Child = d;
            hint = Ui.T("", 15, Ui.Dim); hint.IsHitTestVisible = false; hint.Margin = new Thickness(18, 0, 0, 0); hint.VerticalAlignment = VerticalAlignment.Center;
            box = new TextBox { FontSize = 15, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Ui.Text, CaretBrush = Ui.Text, Padding = new Thickness(14, 10, 14, 10), VerticalContentAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(box, "Search apps and settings");
            var g = new Grid(); g.Children.Add(hint); g.Children.Add(box); var sb = new Border { Child = g, Background = Ui.Card, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(22), Margin = new Thickness(0, 0, 0, 14) }; DockPanel.SetDock(sb, Dock.Top); d.Children.Add(sb);
            var foot = new DockPanel { Margin = new Thickness(4, 14, 0, 0), LastChildFill = false }; DockPanel.SetDock(foot, Dock.Bottom); d.Children.Add(foot);
            var who = Ui.T(Environment.UserName, 14, null, FontWeights.SemiBold); who.VerticalAlignment = VerticalAlignment.Center; foot.Children.Add(who);
            Button power = null; power = Pill("Power", () => { var m = new ContextMenu { PlacementTarget = power, Placement = System.Windows.Controls.Primitives.PlacementMode.Top }; Bars.PowerItems(m); m.IsOpen = true; }); power.Margin = new Thickness(0);
            foreach (var b in new[] { power, Pill("Settings", () => { Shut(); SettingsWindow.Go("wifi"); }), Pill("Files", () => { Shut(); Bars.OpenFiles(); }) }) { DockPanel.SetDock(b, Dock.Right); foot.Children.Add(b); }
            d.Children.Add(scroll = new ScrollViewer { Content = home, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
            box.TextChanged += (s, e) => { hint.Visibility = box.Text == "" ? Visibility.Visible : Visibility.Collapsed; Fill(); }; box.KeyDown += (s, e) => { if (e.Key == Key.Enter && first != null) first(); };
            Fill();
        }
        protected override void Opening()
        {
            Left = (SystemParameters.PrimaryScreenWidth - Width) / 2; Top = Math.Max(20, SystemParameters.PrimaryScreenHeight - Height - Bars.DockHeight - 4);
            hint.Text = Adding ? "Choose an app to add to the Dock" : "Search apps and settings"; Fill(); Load(() => Dispatcher.BeginInvoke((Action)Fill));
        }
        // Only a window that is on screen can take the keyboard. Before that, the app you clicked last time kept it and typing did nothing.
        protected override void Shown() { Keyboard.Focus(box); }
        protected override void Hidden() { Adding = false; box.Text = ""; scroll.ScrollToTop(); }
        void Launch(AppItem a)
        {
            if (Adding) { DockBar.Add(a); Shut(); return; }
            if (a.Id.StartsWith("windows.immersivecontrolpanel", StringComparison.OrdinalIgnoreCase) && Opt.Is("settings", "Custom")) { Shut(); SettingsWindow.Go("wifi"); return; }
            Shut(); using (var k = Registry.CurrentUser.CreateSubKey(Used)) { var n = k.GetValue(a.Id); k.SetValue(a.Id, (n is int ? (int)n : 0) + 1); } Core.Open("explorer.exe", "shell:AppsFolder\\" + a.Id);
        }
        static readonly int Px = (int)Math.Round(40 * Ui.Scale);
        Button Tile(AppItem a)
        {
            var img = new Image { Width = 40, Height = 40 }; RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.LowQuality); Icons.Into(img, "app:" + a.Id, "shell:AppsFolder\\" + a.Id, Px, 4); // already the right size, so drawing it is cheap
            var s = new StackPanel { Width = 82 }; s.Children.Add(img); s.Children.Add(new TextBlock { Text = a.Name, FontSize = 12, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center, MaxHeight = 33, Margin = new Thickness(0, 6, 0, 0) });
            var b = new Button { Style = (Style)FindResource("Tile"), Content = s, Height = 98, ToolTip = a.Name }; AutomationProperties.SetName(b, a.Name); b.Click += (o, e) => Launch(a);
            b.MouseRightButtonUp += (o, e) => { var pin = Bars.Pinned(a.Name); var m = new ContextMenu { PlacementTarget = b }; m.Items.Add(Bars.Item("Open", () => { Adding = false; Launch(a); })); m.Items.Add(pin == null ? Bars.Item("Keep in Dock", () => DockBar.Add(a)) : Bars.Item("Remove from Dock", () => DockBar.Remove(pin))); m.Items.Add(new Separator()); m.Items.Add(Bars.Item("Run as administrator", () => { Shut(); Bars.AsAdmin("shell:AppsFolder\\" + a.Id); })); m.Items.Add(Bars.Item("Uninstall\u2026", () => { Shut(); SettingsWindow.Go("apps"); })); m.IsOpen = true; e.Handled = true; }; return b;
        }
        void Section(StackPanel to, string t, IEnumerable<AppItem> l) { var h = Ui.T(t, 13, Ui.Dim, FontWeights.SemiBold); h.Margin = new Thickness(8, 0, 0, 4); to.Children.Add(h); var w = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) }; foreach (var a in l) w.Children.Add(Tile(a)); to.Children.Add(w); }
        void Fill()
        {
            first = null; var q = box.Text.Trim();
            if (q == "")
            {
                scroll.Content = home; if (apps.Count == 0) { home.Children.Clear(); home.Children.Add(Ui.T("Loading your apps\u2026", 14, Ui.Dim)); shownApps = null; return; }
                // Only what changed is built again.
                var now = string.Join("|", apps.Select(x => x.Id)); if (now != shownApps) { shownApps = now; shownOften = null; home.Children.Clear(); home.Children.Add(often); Section(home, "All apps", apps); }
                var top = new List<AppItem>(); using (var k = Registry.CurrentUser.OpenSubKey(Used)) if (k != null) top = apps.Where(x => k.GetValue(x.Id) is int).OrderByDescending(x => (int)k.GetValue(x.Id)).Take(6).ToList();
                now = string.Join("|", top.Select(x => x.Id)); if (now != shownOften) { shownOften = now; often.Children.Clear(); if (top.Count > 0) Section(often, "Often used", top); }
                return;
            }
            body.Children.Clear(); scroll.Content = body; scroll.ScrollToTop();
            Func<string, bool> hit = s => CultureInfo.CurrentCulture.CompareInfo.IndexOf(s, q, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
            var found = apps.Where(a => hit(a.Name)).OrderBy(a => a.Name.StartsWith(q, StringComparison.CurrentCultureIgnoreCase) ? 0 : 1).Take(30).ToList(); var links = Link.All.Where(l => hit(l.Name) || hit(l.Words)).Take(6).ToList();
            Action<string, Action> line = (t, go) => { var b = new Button { Style = (Style)FindResource("Tile"), Content = new TextBlock { Text = t, FontSize = 14, Margin = new Thickness(6, 2, 0, 2), TextTrimming = TextTrimming.CharacterEllipsis }, HorizontalContentAlignment = HorizontalAlignment.Left }; AutomationProperties.SetName(b, t); b.Click += (s, e) => go(); body.Children.Add(b); };
            var sum = Adding ? null : Sum(q); if (sum != null) { Action copy = () => { try { Clipboard.SetText(sum); } catch { } Shut(); }; line("= " + sum + "   (click to copy)", copy); first = copy; }
            if (found.Count > 0) { Section(body, "Apps", found); first = () => Launch(found[0]); } if (Adding) { if (found.Count == 0) body.Children.Add(Ui.T("No app matches \u201c" + q + "\u201d.", 14, Ui.Dim)); return; }
            if (links.Count > 0)
            {
                var h = Ui.T("Settings", 13, Ui.Dim, FontWeights.SemiBold); h.Margin = new Thickness(8, 0, 0, 4); body.Children.Add(h);
                foreach (var x in links) { var l = x; var b = new Button { Style = (Style)FindResource("Tile"), Content = new TextBlock { Text = l.Name, FontSize = 14, Margin = new Thickness(6, 2, 0, 2) }, HorizontalContentAlignment = HorizontalAlignment.Left }; b.Click += (s, e) => { Shut(); l.Open(); }; body.Children.Add(b); }
                if (first == null) first = () => { Shut(); links[0].Open(); };
            }
            var h2 = Ui.T("More", 13, Ui.Dim, FontWeights.SemiBold); h2.Margin = new Thickness(8, 8, 0, 4); body.Children.Add(h2); var run = Runs(q); if (run != null) { Action go = () => { Shut(); Core.Open(run); }; line("Open " + run, go); if (first == null) first = go; }
            Action files = () => { Shut(); Core.Open(Core.Exe, "--files \"" + Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "\" \"" + q.Replace("\"", "").TrimEnd('\\') + "\""); }; line("Search your files for \u201c" + q + "\u201d", files); if (first == null) first = files;
            line("Search the web for \u201c" + q + "\u201d", () => { Shut(); Core.Open("https://www.google.com/search?q=" + Uri.EscapeDataString(q)); });
        }
        // 12*3 gives 36. Null if it isn't a sum.
        public static string Sum(string q)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(q, @"^[\d\s.,()+\-*/]*\d[\d\s.,()+\-*/]*$") || !System.Text.RegularExpressions.Regex.IsMatch(q, @"\d\s*\)*\s*[+\-*/]")) return null;
            try { var t = System.Text.RegularExpressions.Regex.Replace(q.Replace(',', '.'), @"\d+(\.\d+)?", m => m.Value.Contains(".") ? m.Value : m.Value + ".0"); using (var d = new System.Data.DataTable { Locale = CultureInfo.InvariantCulture }) { var v = Convert.ToDouble(d.Compute(t, null), CultureInfo.InvariantCulture); return double.IsNaN(v) || double.IsInfinity(v) ? null : Math.Round(v, 10).ToString("0.##########"); } } catch { return null; }
        }
        // A folder or file you typed, or a tool such as regedit.
        static string Runs(string q)
        {
            try { var p = Environment.ExpandEnvironmentVariables(q.Trim('"')); if (System.IO.Path.IsPathRooted(p)) return System.IO.File.Exists(p) || System.IO.Directory.Exists(p) ? p : null; if (p.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0) return null; foreach (var d in new[] { Environment.SystemDirectory, Environment.GetFolderPath(Environment.SpecialFolder.Windows) }) foreach (var e in new[] { "", ".exe", ".msc", ".cpl" }) if (System.IO.File.Exists(System.IO.Path.Combine(d, p + e))) return p + e; } catch { } return null;
        }
    }

    public class QuickPanel : Pop
    {
        public QuickPanel() : base(340, 330)
        {
            SizeToContent = SizeToContent.Height; Height = double.NaN; Left = SystemParameters.PrimaryScreenWidth - Width - 4; Top = 22; var s = new StackPanel(); Glass.Child = s; Glass.VerticalAlignment = VerticalAlignment.Top;
            var u = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(-4, 0, -4, 8) }; s.Children.Add(u);
            Big(u, "wifi", "Wi-Fi", "Networks", null, () => { Shut(); Toggle(() => new NetPop()); }); Big(u, "bluetooth", "Bluetooth", "Devices", null, () => { Shut(); SettingsWindow.Go("bluetooth"); });
            Big(u, "moon", "Dark mode", null, () => Hardware.DarkMode, () => Hardware.DarkMode = !Hardware.DarkMode); var best = Core.Speed[0];
            Big(u, "bolt", "Full speed", null, () => best.Applied, () => { if (best.Applied) best.Revert(); else best.Apply(); });
            Big(u, "crop", "Screenshot", "Pick an area", null, () => { Shut(); Core.Open("ms-screenclip:"); }); Big(u, "lock", "Lock", "Sign-in screen", null, () => { Shut(); Native.LockWorkStation(); });
            Big(u, "pc", "Project", "Second screen", null, () => { Shut(); Core.Open("DisplaySwitch.exe"); }); Big(u, "video", "Cast", "To a TV", null, () => { Shut(); Native.WinKey('K'); });
            if (More.HasNight) Big(u, "sun", "Night light", null, () => More.NightLight, () => More.NightLight = !More.NightLight); Big(u, "cloud", "Hotspot", "Share internet", null, () => { Shut(); SettingsWindow.Go("wifi"); });
            var play = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 4) }; play.Children.Add(Pill("Back", () => Native.Tap(0xB1))); play.Children.Add(Pill("Play", () => Native.Tap(0xB3))); play.Children.Add(Pill("Next", () => Native.Tap(0xB0))); play.Children.Add(Pill("Mute", () => Native.Tap(0xAD))); s.Children.Add(play);
            s.Children.Add(Hardware.Slider("Volume", () => Hardware.Volume, v => Hardware.Volume = v, 150)); s.Children.Add(Hardware.Slider("Brightness", () => Hardware.Brightness, v => Hardware.Brightness = v, 150));
            var f = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) }; f.Children.Add(Pill("All settings", () => { Shut(); SettingsWindow.Go("wifi"); })); f.Children.Add(Pill("Change the style", () => { Shut(); Core.Open(Core.Exe, "--page=4"); })); s.Children.Add(f);
        }
        void Big(Panel p, string icon, string name, string sub, Func<bool> on, Action a)
        {
            var t = new StackPanel(); t.Children.Add(new TextBlock { Text = name, FontSize = 14, FontWeight = FontWeights.SemiBold }); var st = new TextBlock { FontSize = 12, Opacity = 0.85, Text = sub ?? "" }; t.Children.Add(st);
            var b = new System.Windows.Controls.Primitives.ToggleButton { Style = (Style)FindResource("Big"), Content = Glyph.Row(new Border { Child = Glyph.Of(icon, 20), Margin = new Thickness(0, 0, 11, 0) }, ""), IsChecked = on != null && on() }; ((StackPanel)b.Content).Children.Add(t); if (on != null) st.Text = on() ? "On" : "Off"; AutomationProperties.SetName(b, name);
            b.Click += (s, e) => { try { a(); } catch { } b.IsChecked = on != null && on(); if (on != null) st.Text = on() ? "On" : "Off"; }; p.Children.Add(b);
        }
    }

    // What waits in the Windows notification list, read only when you open it.
    public static class Toasts
    {
        public class Note { public uint Id; public string App, AppId, Title, Text; public DateTime When; }
        // Null: Windows doesn't let desktop apps read them.
        public static async Task<List<Note>> All()
        {
            var from = UserNotificationListener.Current; if (await from.RequestAccessAsync() == UserNotificationListenerAccessStatus.Denied) return null; var l = new List<Note>();
            foreach (var n in await from.GetNotificationsAsync(NotificationKinds.Toast)) try
                {
                    var b = n.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric); var t = b == null ? new List<string>() : b.GetTextElements().Select(x => x.Text).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
                    var o = new Note { Id = n.Id, When = n.CreationTime.LocalDateTime, App = "Windows", Title = t.FirstOrDefault() ?? "New notification", Text = string.Join("\n", t.Skip(1)) }; try { o.AppId = n.AppInfo.AppUserModelId; o.App = n.AppInfo.DisplayInfo.DisplayName; } catch { } l.Add(o);
                }
                catch { }
            return l.OrderByDescending(x => x.When).ToList();
        }
        public static void Remove(uint id) { try { UserNotificationListener.Current.RemoveNotification(id); } catch { } }
        public static void Clear() { try { UserNotificationListener.Current.ClearNotifications(); } catch { } }
    }

    public class CalendarPop : Pop
    {
        DateTime month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1); readonly System.Windows.Controls.Primitives.UniformGrid grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 7 }; readonly TextBlock head = Ui.T("", 15, null, FontWeights.SemiBold);
        public CalendarPop() : base(360, 400)
        {
            SizeToContent = SizeToContent.Height; Height = double.NaN; Glass.VerticalAlignment = VerticalAlignment.Top; Left = SystemParameters.PrimaryScreenWidth - Width - 4; Top = 22; var s = new StackPanel(); Glass.Child = s;
            var now = Ui.T(DateTime.Now.ToString(Bars.TimeFormat), 34, null, FontWeights.SemiBold); s.Children.Add(now); s.Children.Add(Ui.T(DateTime.Now.ToString("dddd, MMMM d"), 14, Ui.Dim));
            var top = new DockPanel { Margin = new Thickness(0, 16, 0, 8), LastChildFill = false }; head.VerticalAlignment = VerticalAlignment.Center; top.Children.Add(head);
            foreach (var x in new[] { 1, -1 }) { int n = x; var b = Pill(n > 0 ? "Next" : "Back", () => { month = month.AddMonths(n); Fill(); }); b.Margin = new Thickness(6, 0, 0, 0); DockPanel.SetDock(b, Dock.Right); top.Children.Add(b); }
            s.Children.Add(top); s.Children.Add(grid); Fill();
            var nt = new DockPanel { Margin = new Thickness(0, 16, 0, 6), LastChildFill = false }; var nh = Ui.T("Notifications", 15, null, FontWeights.SemiBold); nh.VerticalAlignment = VerticalAlignment.Center; nt.Children.Add(nh); clear = Pill("Clear all", () => { Toasts.Clear(); Notes(new List<Toasts.Note>()); }); clear.Margin = new Thickness(0); clear.Visibility = Visibility.Collapsed; DockPanel.SetDock(clear, Dock.Right); nt.Children.Add(clear); s.Children.Add(nt);
            s.Children.Add(new ScrollViewer { Content = notes, MaxHeight = Math.Max(120, Math.Min(300, SystemParameters.PrimaryScreenHeight - 560)), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }); Read();
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; t.Tick += (o, e) => now.Text = DateTime.Now.ToString(Bars.TimeFormat); t.Start(); Closed += (o, e) => t.Stop();
        }
        readonly StackPanel notes = new StackPanel(); readonly Button clear;
        async void Read() { List<Toasts.Note> l = null; try { l = await Toasts.All(); } catch { } Notes(l); }
        void Notes(List<Toasts.Note> l)
        {
            notes.Children.Clear(); clear.Visibility = l != null && l.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (l == null) { notes.Children.Add(Ui.T("Windows doesn\u2019t let the app read them. Allow it and open this again.", 13, Ui.Dim)); var b = Pill("Allow", () => { Shut(); More.May("userNotificationListener", true); }); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 8, 0, 0); notes.Children.Add(b); return; }
            if (l.Count == 0) { notes.Children.Add(Ui.T("Nothing new.", 13, Ui.Dim)); return; }
            foreach (var x in l)
            {
                var n = x; var t = new StackPanel(); t.Children.Add(Ui.T(n.App + "  \u00b7  " + n.When.ToString(n.When.Date == DateTime.Today ? Bars.TimeFormat : "ddd d MMM"), 12, Ui.Dim)); t.Children.Add(Ui.T(n.Title, 14, null, FontWeights.SemiBold)); if (n.Text != "") t.Children.Add(Ui.T(n.Text, 13));
                var open = new Button { Style = (Style)FindResource("Tile"), Content = t, HorizontalContentAlignment = HorizontalAlignment.Left }; AutomationProperties.SetName(open, n.Title); open.Click += (s, e) => { Toasts.Remove(n.Id); Shut(); if (n.AppId != null) Core.Open("explorer.exe", "shell:AppsFolder\\" + n.AppId); };
                var gone = new Button { Style = (Style)FindResource("Win"), Content = Glyph.Of("close", 16), VerticalAlignment = VerticalAlignment.Top }; AutomationProperties.SetName(gone, "Dismiss " + n.Title); gone.Click += (s, e) => { Toasts.Remove(n.Id); l.Remove(n); Notes(l); };
                var row = new DockPanel(); DockPanel.SetDock(gone, Dock.Right); row.Children.Add(gone); row.Children.Add(open); notes.Children.Add(row);
            }
        }
        void Fill()
        {
            head.Text = month.ToString("MMMM yyyy"); grid.Children.Clear(); var f = CultureInfo.CurrentCulture.DateTimeFormat; int start = (int)f.FirstDayOfWeek;
            for (int i = 0; i < 7; i++) { var d = Ui.T(f.ShortestDayNames[(start + i) % 7], 12, Ui.Dim); d.HorizontalAlignment = HorizontalAlignment.Center; d.Margin = new Thickness(0, 0, 0, 4); grid.Children.Add(d); }
            for (int i = 0; i < ((int)month.DayOfWeek - start + 7) % 7; i++) grid.Children.Add(new Border());
            for (int i = 1; i <= DateTime.DaysInMonth(month.Year, month.Month); i++) { bool today = new DateTime(month.Year, month.Month, i) == DateTime.Today; grid.Children.Add(new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Background = today ? Ui.Accent : null, Child = new TextBlock { Text = i.ToString(), FontSize = 13, Foreground = today ? Ui.AccentText : Ui.Text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } }); }
        }
    }

    // The Windows key opens our Start menu. Shortcuts such as Win+D still work, and the hook is removed during full-screen games.
    public class KeyHook
    {
        delegate IntPtr Proc(int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, Proc p, IntPtr m, uint t); [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h); [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int c, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);
        readonly Proc keep; IntPtr hook; readonly Dispatcher ui; Dispatcher mine; bool win, other, mask, wanted; int eaten;
        public KeyHook(Dispatcher d) { ui = d; keep = Hit; var ready = new ManualResetEvent(false); var t = new Thread(() => { mine = Dispatcher.CurrentDispatcher; ready.Set(); Dispatcher.Run(); }) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start(); ready.WaitOne(); }
        public void Set(bool on) { if (on == wanted) return; wanted = on; mine.BeginInvoke((Action)(() => { if (on && hook == IntPtr.Zero) hook = SetWindowsHookEx(13, keep, GetModuleHandle(null), 0); else if (!on && hook != IntPtr.Zero) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; win = false; } })); }
        // Right clicks on the desktop open our own menu. The hook is only there while the pointer is over the desktop, so games and other apps never notice it.
        IntPtr mouse; bool overDesk, took; Proc keepMouse; public Action<Native.POINT> DeskClick;
        public void OverDesktop(bool on) { if (on == overDesk) return; overDesk = on; mine.BeginInvoke((Action)(() => { if (on && mouse == IntPtr.Zero) mouse = SetWindowsHookEx(14, keepMouse = keepMouse ?? Click, GetModuleHandle(null), 0); else if (!on && mouse != IntPtr.Zero) { UnhookWindowsHookEx(mouse); mouse = IntPtr.Zero; took = false; } })); }
        IntPtr Click(int code, IntPtr w, IntPtr l)
        {
            int m = (int)w; if (code < 0 || m != 0x204 && m != 0x205 || (long)Marshal.ReadIntPtr(l, 24) == Native.Ours) return CallNextHookEx(mouse, code, w, l);
            var p = new Native.POINT { X = Marshal.ReadInt32(l), Y = Marshal.ReadInt32(l, 4) }; if (m == 0x204) took = !Native.ModifierDown() && Native.OverDesktop(p); // with Shift, Ctrl or Alt you get the one from Windows
            if (!took) return CallNextHookEx(mouse, code, w, l); if (m == 0x205) { took = false; ui.BeginInvoke(DeskClick, p); } return (IntPtr)1;
        }
        IntPtr Hit(int code, IntPtr w, IntPtr l)
        {
            if (code < 0) return CallNextHookEx(hook, code, w, l);
            int vk = Marshal.ReadInt32(l), flags = Marshal.ReadInt32(l, 8); if ((flags & 0x10) != 0) return CallNextHookEx(hook, code, w, l);
            bool down = (flags & 0x80) == 0;
            if (vk == 0x5B || vk == 0x5C)
            {
                if (down) { if (!win) { win = true; other = mask = false; } }
                else
                {
                    win = false; bool start = !other && Opt.Is("start", "Custom");
                    if (start || mask) { if (start) ui.BeginInvoke((Action)Bars.OpenStart); Native.EndWinQuietly((byte)vk); return (IntPtr)1; }
                }
            }
            else if (!down && vk == eaten) { eaten = 0; return (IntPtr)1; }
            else if (down && win)
            {
                bool lone = !other; other = true; Action a = null;
                if (vk == eaten) return (IntPtr)1;
                if (lone && !Native.ModifierDown()) { if (vk == 'E' && Opt.Is("files", "Custom")) a = Bars.OpenFiles; else if ((vk == 'S' || vk == 'Q') && Opt.Is("start", "Custom")) a = Bars.OpenStart; else if (vk == 'A') a = Bars.OpenQuick; else if (vk == 'N' && Opt.Is("keys", "Custom")) a = Bars.OpenCalendar; else if (vk >= '1' && vk <= '9' && Opt.Is("keys", "Custom")) a = () => Bars.Nth(vk - '0'); else if (vk == 'I' && Opt.Is("settings", "Custom")) a = () => SettingsWindow.Go("wifi"); }
                if (a != null) { mask = true; eaten = vk; ui.BeginInvoke(a); return (IntPtr)1; }
            }
            else if (down && vk == 0x1B && Native.CtrlShift() && Opt.Is("tasks", "Custom")) { if (vk != eaten) { eaten = vk; ui.BeginInvoke((Action)Bars.OpenTasks); } return (IntPtr)1; }
            return CallNextHookEx(hook, code, w, l);
        }
    }
}
