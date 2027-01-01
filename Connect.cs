using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;

namespace Remixer
{
    public class Net { public string Name, Profile; public byte[] Ssid; public int Signal, Auth, Cipher; public bool Secure, Saved, On; public Guid Card; }

    // Wi-Fi through the same Windows service the Windows menu uses.
    public static class Wifi
    {
        [DllImport("wlanapi.dll")] static extern int WlanOpenHandle(uint v, IntPtr r, out uint n, out IntPtr h);
        [DllImport("wlanapi.dll")] static extern int WlanCloseHandle(IntPtr h, IntPtr r);
        [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr p);
        [DllImport("wlanapi.dll")] static extern int WlanEnumInterfaces(IntPtr h, IntPtr r, out IntPtr l);
        [DllImport("wlanapi.dll")] static extern int WlanScan(IntPtr h, ref Guid g, IntPtr ssid, IntPtr ie, IntPtr r);
        [DllImport("wlanapi.dll")] static extern int WlanGetAvailableNetworkList(IntPtr h, ref Guid g, uint f, IntPtr r, out IntPtr l);
        [DllImport("wlanapi.dll")] static extern int WlanQueryInterface(IntPtr h, ref Guid g, int op, IntPtr r, out int size, out IntPtr d, IntPtr t);
        [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] static extern int WlanSetProfile(IntPtr h, ref Guid g, uint flags, string xml, string sec, bool overwrite, IntPtr r, out uint reason);
        [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] static extern int WlanDeleteProfile(IntPtr h, ref Guid g, string name, IntPtr r);
        [DllImport("wlanapi.dll")] static extern int WlanConnect(IntPtr h, ref Guid g, ref HOW p, IntPtr r);
        [DllImport("wlanapi.dll")] static extern int WlanDisconnect(IntPtr h, ref Guid g, IntPtr r);
        [StructLayout(LayoutKind.Sequential)] struct HOW { public int mode; [MarshalAs(UnmanagedType.LPWStr)] public string profile; public IntPtr ssid, bssids; public int bss; public uint flags; }

        public const int Hidden = 5; // Windows hides networks while Location is off
        static int With(Func<IntPtr, List<Guid>, int> job)
        {
            uint n; IntPtr h, l; int r; try { r = WlanOpenHandle(2, IntPtr.Zero, out n, out h); } catch (DllNotFoundException) { return -1; } if (r != 0) return -1;
            try
            {
                if (WlanEnumInterfaces(h, IntPtr.Zero, out l) != 0) return -1; var cards = new List<Guid>();
                for (int i = 0, c = Marshal.ReadInt32(l); i < c; i++) cards.Add((Guid)Marshal.PtrToStructure(l + 8 + i * 532, typeof(Guid)));
                WlanFreeMemory(l); return cards.Count == 0 ? -1 : job(h, cards);
            }
            finally { WlanCloseHandle(h, IntPtr.Zero); }
        }
        public static void Scan() { With((h, cards) => { foreach (var c in cards) { var g = c; WlanScan(h, ref g, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); } return 0; }); }

        // 0 = fine, -1 = no Wi-Fi in this PC, otherwise the Windows error.
        public static int List(out List<Net> nets)
        {
            var all = new List<Net>(); int code = With((h, cards) =>
            {
                int bad = 0;
                foreach (var c in cards)
                {
                    var g = c; IntPtr l; int r = WlanGetAvailableNetworkList(h, ref g, 0, IntPtr.Zero, out l); if (r != 0) { bad = r; continue; }
                    for (int i = 0, n = Marshal.ReadInt32(l); i < n; i++)
                    {
                        var p = l + 8 + i * 628; var ssid = new byte[Math.Min(32, Marshal.ReadInt32(p, 512))]; Marshal.Copy(p + 516, ssid, 0, ssid.Length); if (ssid.Length == 0) continue; int f = Marshal.ReadInt32(p, 620);
                        all.Add(new Net { Card = c, Profile = Marshal.PtrToStringUni(p), Ssid = ssid, Name = Encoding.UTF8.GetString(ssid), Signal = Marshal.ReadInt32(p, 604), Secure = Marshal.ReadInt32(p, 608) != 0, Auth = Marshal.ReadInt32(p, 612), Cipher = Marshal.ReadInt32(p, 616), On = (f & 1) != 0, Saved = (f & 2) != 0 });
                    }
                    WlanFreeMemory(l);
                }
                return all.Count > 0 ? 0 : bad;
            });
            // Windows lists a saved network twice: once as saved, once as seen.
            nets = all.GroupBy(n => n.Name).Select(g => { var b = g.OrderByDescending(n => n.On).ThenByDescending(n => n.Saved).First(); b.Signal = g.Max(n => n.Signal); return b; }).OrderByDescending(n => n.On).ThenByDescending(n => n.Saved).ThenByDescending(n => n.Signal).ToList(); return code;
        }
        static string Current(IntPtr h, Guid g)
        {
            int size; IntPtr d; if (WlanQueryInterface(h, ref g, 7, IntPtr.Zero, out size, out d, IntPtr.Zero) != 0) return null;
            try { if (Marshal.ReadInt32(d) != 1) return null; var b = new byte[Math.Min(32, Marshal.ReadInt32(d, 520))]; Marshal.Copy(d + 524, b, 0, b.Length); return Encoding.UTF8.GetString(b); } finally { WlanFreeMemory(d); }
        }

        // WPA2, WPA3 or open. Work and school networks that ask for a user name need the Windows page.
        public static bool CanJoin(Net n) { return !n.Secure || n.Auth == 7 || n.Auth == 4 || n.Auth == 9 || n.Auth == 10; }
        public static string Profile(Net n, string key)
        {
            var name = SecurityElement.Escape(n.Name); string auth = n.Auth == 9 ? "WPA3SAE" : n.Auth == 4 ? "WPAPSK" : n.Auth == 10 ? "OWE" : n.Secure ? "WPA2PSK" : "open", enc = n.Auth == 10 || n.Secure ? (n.Cipher == 2 ? "TKIP" : "AES") : "none"; bool hex = key != null && key.Length == 64 && key.All(Uri.IsHexDigit);
            return "<?xml version=\"1.0\"?><WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\"><name>" + name + "</name><SSIDConfig><SSID><hex>" + BitConverter.ToString(n.Ssid).Replace("-", "") + "</hex><name>" + name + "</name></SSID></SSIDConfig><connectionType>ESS</connectionType><connectionMode>auto</connectionMode><MSM><security><authEncryption><authentication>" + auth + "</authentication><encryption>" + enc + "</encryption><useOneX>false</useOneX></authEncryption>"
                + (string.IsNullOrEmpty(key) ? "" : "<sharedKey><keyType>" + (hex ? "networkKey" : "passPhrase") + "</keyType><protected>false</protected><keyMaterial>" + SecurityElement.Escape(key) + "</keyMaterial></sharedKey>") + "</security></MSM></WLANProfile>";
        }
        // null = connected, otherwise what went wrong in plain words.
        public static string Join(Net n, string key)
        {
            string say = null; int code = With((h, cards) =>
            {
                var g = n.Card; uint why; bool made = false;
                if (!n.Saved)
                {
                    var xml = Profile(n, key); int r = WlanSetProfile(h, ref g, 0, xml, null, true, IntPtr.Zero, out why); if (r == 5) r = WlanSetProfile(h, ref g, 2, xml, null, true, IntPtr.Zero, out why);
                    if (r != 0) { say = n.Secure ? "That password can\u2019t be right for this network." : "Windows couldn\u2019t save this network."; return r; } made = true;
                }
                var how = new HOW { mode = 0, profile = n.Saved ? n.Profile : n.Name, bss = 3 }; int c = WlanConnect(h, ref g, ref how, IntPtr.Zero);
                if (c == 0) for (int i = 0; i < 40; i++) { Thread.Sleep(500); if (Current(h, g) == n.Name) return 0; }
                if (made) WlanDeleteProfile(h, ref g, n.Name, IntPtr.Zero); // or Windows keeps trying the wrong password
                say = made && n.Secure ? "Couldn\u2019t connect. Check the password and try again." : "Couldn\u2019t connect. Move closer, or forget the network and join it again."; return 1;
            });
            return code == 0 ? null : say ?? "Wi-Fi isn\u2019t available right now.";
        }
        public static void Leave(Net n) { With((h, cards) => { var g = n.Card; return WlanDisconnect(h, ref g, IntPtr.Zero); }); }
        public static bool Forget(Net n) { return With((h, cards) => { var g = n.Card; return WlanDeleteProfile(h, ref g, n.Profile, IntPtr.Zero); }) == 0; }
    }

    // Lets `await` wait for the calls that come with Windows. The compiler can't match the ones .NET brings for this.
    public static class Waiting
    {
        static Task<T> Done<T>(TaskCompletionSource<T> t, Windows.Foundation.AsyncStatus s, Func<T> get, Exception e) { try { if (s == Windows.Foundation.AsyncStatus.Completed) t.TrySetResult(get()); else t.TrySetException(e ?? new OperationCanceledException()); } catch (Exception x) { t.TrySetException(x); } return t.Task; }
        public static System.Runtime.CompilerServices.TaskAwaiter<T> GetAwaiter<T>(this Windows.Foundation.IAsyncOperation<T> o) { var t = new TaskCompletionSource<T>(); o.Completed = (a, s) => Done(t, s, a.GetResults, a.ErrorCode); return t.Task.GetAwaiter(); }
        public static System.Runtime.CompilerServices.TaskAwaiter<T> GetAwaiter<T, P>(this Windows.Foundation.IAsyncOperationWithProgress<T, P> o) { var t = new TaskCompletionSource<T>(); o.Completed = (a, s) => Done(t, s, a.GetResults, a.ErrorCode); return t.Task.GetAwaiter(); }
    }

    // The Wi-Fi and Bluetooth switches. null = this PC doesn't have it.
    public static class Radios
    {
        static async Task<Radio> Find(RadioKind k) { if (await Radio.RequestAccessAsync() != RadioAccessStatus.Allowed) return null; foreach (var r in await Radio.GetRadiosAsync()) if (r.Kind == k) return r; return null; }
        public static async Task<bool?> IsOn(bool wifi) { try { var r = await Find(wifi ? RadioKind.WiFi : RadioKind.Bluetooth); return r == null ? (bool?)null : r.State == RadioState.On; } catch { return null; } }
        public static async Task<bool> Set(bool wifi, bool on) { try { var r = await Find(wifi ? RadioKind.WiFi : RadioKind.Bluetooth); return r != null && await r.SetStateAsync(on ? RadioState.On : RadioState.Off) == RadioAccessStatus.Allowed; } catch { return false; } }
    }

    public class Gadget { public string Id, Name; public bool On; public DeviceInformation Info; }
    public static class Blue
    {
        const string Classic = "System.Devices.Aep.ProtocolId:=\"{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}\"", Low = "System.Devices.Aep.ProtocolId:=\"{bb7bb05e-5972-42b5-94fc-76eaa7084d49}\"", Yes = "System.StructuredQueryType.Boolean#True", No = "System.StructuredQueryType.Boolean#False";
        static readonly string[] Ask = { "System.Devices.Aep.IsConnected" };
        static Gadget Of(DeviceInformation i) { object on; i.Properties.TryGetValue(Ask[0], out on); return new Gadget { Id = i.Id, Name = i.Name, On = on is bool && (bool)on, Info = i }; }
        public static async Task<List<Gadget>> Paired()
        {
            var l = new List<Gadget>(); foreach (var i in await DeviceInformation.FindAllAsync("(" + Classic + " OR " + Low + ") AND System.Devices.Aep.IsPaired:=" + Yes, Ask, DeviceInformationKind.AssociationEndpoint)) if (!string.IsNullOrWhiteSpace(i.Name)) l.Add(Of(i));
            return l.GroupBy(x => x.Name).Select(g => g.OrderByDescending(x => x.On).First()).OrderByDescending(x => x.On).ThenBy(x => x.Name).ToList();
        }
        // Looks for new devices until the returned action is called.
        public static Action Look(Action<Gadget> found)
        {
            var w = DeviceInformation.CreateWatcher("(" + Classic + " OR " + Low + ") AND System.Devices.Aep.IsPaired:=" + No, Ask, DeviceInformationKind.AssociationEndpoint);
            w.Added += (s, i) => { if (!string.IsNullOrWhiteSpace(i.Name)) found(Of(i)); }; w.Updated += (s, i) => { }; w.Start(); return () => { try { w.Stop(); } catch { } };
        }
        // ask(text, wantsCode) shows a question and gives back null for no, "" for yes or the typed code.
        public static async Task<string> Pair(Gadget g, Func<string, bool, string> ask)
        {
            var c = g.Info.Pairing.Custom; Windows.Foundation.TypedEventHandler<DeviceInformationCustomPairing, DevicePairingRequestedEventArgs> on = (s, e) =>
            {
                var wait = e.GetDeferral();
                try
                {
                    if (e.PairingKind == DevicePairingKinds.ProvidePin) { var t = ask("Type the code that " + g.Name + " shows, or the one from its manual (often 0000).", true); if (t != null) e.Accept(t); }
                    else if (e.PairingKind == DevicePairingKinds.ConfirmPinMatch) { if (ask("Does " + g.Name + " show this code?\n\n" + e.Pin, false) != null) e.Accept(); }
                    else if (e.PairingKind == DevicePairingKinds.DisplayPin) { e.Accept(); ThreadPool.QueueUserWorkItem(_ => ask("Type this code on " + g.Name + ", then press Enter there:\n\n" + e.Pin, false)); }
                    else e.Accept();
                }
                finally { wait.Complete(); }
            };
            c.PairingRequested += on;
            try { var r = await c.PairAsync(DevicePairingKinds.ConfirmOnly | DevicePairingKinds.ConfirmPinMatch | DevicePairingKinds.DisplayPin | DevicePairingKinds.ProvidePin); return r.Status == DevicePairingResultStatus.Paired || r.Status == DevicePairingResultStatus.AlreadyPaired ? null : "Couldn\u2019t add " + g.Name + ". Put it in pairing mode, keep it close and try again."; }
            finally { c.PairingRequested -= on; }
        }
        public static async Task<bool> Remove(Gadget g) { var r = await g.Info.Pairing.UnpairAsync(); return r.Status == DeviceUnpairingResultStatus.Unpaired || r.Status == DeviceUnpairingResultStatus.AlreadyUnpaired; }
    }

    // The Wi-Fi list, used by the top bar and by Settings.
    public class WifiView : StackPanel
    {
        readonly StackPanel rows = new StackPanel(); readonly TextBlock say = Ui.T("", 13, Ui.Dim); readonly CheckBox power = new CheckBox { Style = (Style)Application.Current.FindResource("Toggle"), Visibility = Visibility.Collapsed }; readonly bool wide;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) }; string shown, asking; bool working, reading; int scan;
        public WifiView(bool wide)
        {
            this.wide = wide; AutomationProperties.SetName(power, "Wi-Fi"); var head = new DockPanel { Margin = new Thickness(18, 11, 14, 8) }; DockPanel.SetDock(power, Dock.Right); head.Children.Add(power); var t = Ui.T("Wi-Fi", 16, null, FontWeights.SemiBold); t.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(t); Children.Add(head);
            say.Margin = new Thickness(18, 0, 14, 8); say.Text = "Looking for networks\u2026"; Children.Add(say); Children.Add(rows);
            power.Click += async (s, e) => { bool on = power.IsChecked == true; power.IsEnabled = false; if (!await Radios.Set(true, on)) say.Text = "Windows didn\u2019t let the app switch Wi-Fi."; power.IsEnabled = true; shown = asking = null; Power(); Read(); };
            timer.Tick += (s, e) => Read(); Loaded += (s, e) => { scan = 0; Power(); Read(); timer.Start(); }; Unloaded += (s, e) => timer.Stop();
        }
        async void Power() { var on = await Radios.IsOn(true); power.Visibility = on == null ? Visibility.Collapsed : Visibility.Visible; power.IsChecked = on == true; }
        void Read()
        {
            if (working || reading || asking != null) return; reading = true; bool look = scan++ % 4 == 0; List<Net> l = null;
            Task.Run(() => { if (look) Wifi.Scan(); return Wifi.List(out l); }).ContinueWith(t => Dispatcher.BeginInvoke((Action)(() => { reading = false; if (!working && asking == null) Show(t.IsFaulted ? 1 : t.Result, l ?? new List<Net>()); })));
        }
        void Show(int code, List<Net> l)
        {
            var now = code + string.Join("|", l.Select(n => n.Name + n.On + n.Saved + n.Signal / 34)); if (now == shown) return; shown = now; rows.Children.Clear();
            say.Text = code == -1 ? "This PC has no Wi-Fi." : code == Wifi.Hidden ? "Windows hides Wi-Fi networks from apps while Location is off." : power.Visibility == Visibility.Visible && power.IsChecked != true ? "Wi-Fi is off." : l.Count == 0 ? "No networks found yet." : ""; say.Visibility = say.Text == "" ? Visibility.Collapsed : Visibility.Visible;
            if (code == Wifi.Hidden) Kit.Row(rows, "Location", "Turn it on to see networks here.", Kit.Small("Turn on", "Turn on Location", () => { More.May("location", true); if (More.Blocked("location")) Core.Open("ms-settings:privacy-location"); }));
            foreach (var x in l) Line(x);
        }
        void Line(Net n)
        {
            Button forget = !n.Saved || !wide ? null : Kit.Small("Forget", "Forget " + n.Name, () => { if (Bars.Confirm("Forget " + n.Name + "?\n\nYou\u2019ll need its password to join again.", "Forget", true)) Do("Forgetting " + n.Name + "\u2026", () => Wifi.Forget(n) ? null : "Windows didn\u2019t let the app forget this network."); });
            Button act = n.On ? Kit.Small("Disconnect", "Disconnect " + n.Name, () => Do("Disconnecting\u2026", () => { Wifi.Leave(n); Thread.Sleep(700); return null; })) : Kit.Small("Connect", "Connect " + n.Name, () => Go(n));
            var icon = new Border { Child = Glyph.Of("wifi", 20, n.On ? Ui.Accent : Ui.Text), Opacity = n.Signal > 66 ? 1 : n.Signal > 33 ? 0.7 : 0.45, Margin = new Thickness(0, 0, 12, 0), ToolTip = "Signal " + n.Signal + "%", Tag = "left" };
            Kit.Row(rows, n.Name, n.On ? "Connected" : n.Saved ? "Saved" : n.Secure ? "Needs a password" : "Open, no password", icon, forget, act);
        }
        void Go(Net n)
        {
            if (working) return; if (!Wifi.CanJoin(n) && !n.Saved) { Core.Open("ms-availablenetworks:"); return; } // work or school sign-in, or very old security
            if (n.Saved || !n.Secure || n.Auth == 10) { Do("Connecting to " + n.Name + "\u2026", () => Wifi.Join(n, null)); return; }
            asking = n.Name; shown = null; rows.Children.Clear(); say.Visibility = Visibility.Visible; say.Text = "Password for " + n.Name;
            var box = new PasswordBox { FontSize = 14, Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(18, 0, 14, 10), Background = Ui.Card, Foreground = Ui.Text, CaretBrush = Ui.Text, BorderBrush = Ui.Track, MaxLength = 64 }; AutomationProperties.SetName(box, "Password for " + n.Name); rows.Children.Add(box);
            var f = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 0, 12) }; rows.Children.Add(f);
            Action join = () => { if (box.Password.Length < 8) { say.Text = "Wi-Fi passwords have at least 8 characters."; return; } var key = box.Password; asking = null; Do("Connecting to " + n.Name + "\u2026", () => Wifi.Join(n, key)); };
            f.Children.Add(Kit.Small("Connect", "Connect to " + n.Name, join)); f.Children.Add(Kit.Small("Cancel", "Cancel", () => { asking = null; Read(); })); box.KeyDown += (s, e) => { if (e.Key == Key.Enter) join(); }; box.Focus();
        }
        async void Do(string doing, Func<string> job)
        {
            if (working) return; working = true; rows.IsEnabled = false; say.Visibility = Visibility.Visible; say.Text = doing; string r; try { r = await Task.Run(job); } catch (Exception e) { r = e.Message; }
            working = false; rows.IsEnabled = true; shown = null; List<Net> l = null; int code = await Task.Run(() => Wifi.List(out l)); Show(code, l); if (r != null) { say.Visibility = Visibility.Visible; say.Text = r; }
        }
    }

    // Wi-Fi under the top bar.
    public class NetPop : Pop
    {
        public NetPop() : base(360, 420)
        {
            SizeToContent = SizeToContent.Height; Height = double.NaN; Left = SystemParameters.PrimaryScreenWidth - Width - 4; Top = 22; Glass.VerticalAlignment = VerticalAlignment.Top; Glass.Padding = new Thickness(4, 8, 4, 14);
            var s = new StackPanel(); Glass.Child = s; s.Children.Add(new ScrollViewer { Content = new WifiView(false), MaxHeight = 420, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
            var b = Pill("Wi-Fi settings", () => { Shut(); SettingsWindow.Go("wifi"); }); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(16, 8, 0, 0); s.Children.Add(b);
        }
    }
}
