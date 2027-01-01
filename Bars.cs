using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using IOPath = System.IO.Path;

namespace Remixer
{
    // The Dock and menu bar live in their own small process, so closing the main window frees its memory.
    public static class Bars
    {
        static MenuBar bar; static DockBar dock; static int tick; static bool full; public static bool ShowTaskbar; static KeyHook keys; static Native.WinEvent watch, front; static IntPtr watched;
        public static double DockHeight { get { return dock == null ? 80 : dock.PixelHeight / dock.Scale; } }
        public static string TimeFormat { get { return Opt.Is("clock", "24 hour") ? "HH:mm" : "h:mm tt"; } }
        public static void OpenStart() { if (Opt.Is("start", "Custom")) Pop.Toggle(() => StartMenu.One); else Native.WinKey('\0'); }
        public static void AddApp() { StartMenu.One.Adding = true; Pop.Toggle(() => StartMenu.One); }
        public static DockItem Pinned(string name) { return dock.Pinned(name); }
        public static void Nth(int n) { dock.Nth(n); }
        public static void AsAdmin(string what) { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(what) { UseShellExecute = true, Verb = "runas" }); } catch { } } // no to the question is an error too
        public static void OpenQuick() { Pop.Toggle(() => new QuickPanel()); }
        public static void OpenCalendar() { Pop.Toggle(() => new CalendarPop()); }
        public static void OpenFiles() { if (Opt.Is("files", "Custom")) Core.Open(Core.Exe, "--files"); else Core.Open("explorer.exe"); }
        public static void OpenTasks() { if (Opt.Is("tasks", "Custom")) Core.Open(Core.Exe, "--page=2"); else Core.Open("taskmgr.exe"); }
        public static void PowerItems(ContextMenu m)
        {
            m.Items.Add(Item("Lock", () => Native.LockWorkStation())); m.Items.Add(Item("Sleep", () => Native.SetSuspendState(false, false, false)));
            m.Items.Add(Item("Restart\u2026", () => { if (Confirm("Restart now?\n\nSave your work first.", "Restart")) Core.Run("shutdown.exe", "/r /t 0"); })); m.Items.Add(Item("Shut down\u2026", () => { if (Confirm("Shut down now?\n\nSave your work first.", "Shut down")) Core.Run("shutdown.exe", "/s /t 0"); }));
            m.Items.Add(Item("Sign out\u2026", () => { if (Confirm("Sign out now?\n\nSave your work first.", "Sign out")) Core.Run("shutdown.exe", "/l"); }));
        }
        // Another screen, size or scale. At another scale the bars are made again: measured, open ones kept their old size. So is the Start menu, because its size and its pictures are for the old screen.
        static double built; static void Fit() { if (built != Ui.Scale) Build(); else { bar.Place(); dock.Place(); } if (ask != null) ask.Place(); StartMenu.Forget(); StartMenu.Prepare(); LayDesk(); }
        static void Build()
        {
            if (bar != null) { Native.ReleaseTop(bar.Handle); bar.Close(); dock.Close(); }
            full = false; built = Ui.Scale; bar = new MenuBar(); dock = new DockBar(); bar.Offer(found != null); if (Opt.Is("bar", "Show")) bar.Show(); dock.Show();
        }
        static readonly List<IntPtr> hooks = new List<IntPtr>();
        // Windows tells us the instant the taskbar shows itself, so it goes away before it can be seen.
        static void Watch() { var tray = Native.FindWindow("Shell_TrayWnd", null); if (tray == IntPtr.Zero || tray == watched) return; watched = tray; Boot.Step(); LayDesk(); int pid, t = Native.GetWindowThreadProcessId(tray, out pid); if (watch == null) watch = (h, ev, w, o, c, th, tm) => { if (w == watched && o == 0 && !ShowTaskbar && !Tray.Busy) Core.HideTaskbar(); }; hooks.Add(Native.SetWinEventHook(0x8002, 0x8002, IntPtr.Zero, watch, pid, t, 0)); }

        public static int Run(Application app, string boot)
        {
            bool first; var m = new Mutex(true, Core.BarsMutex, out first); if (!first) return 0; if (boot != null) Boot.Begin(boot);
            if (Core.Look[0].Applied) Core.SetBarsAutostart(Core.Autostart); // after an update the way to start can be a new one
            var stop = new EventWaitHandle(false, EventResetMode.ManualReset, Core.BarsStop); stop.Reset();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            ThreadPool.RegisterWaitForSingleObject(stop, (s, t) => app.Dispatcher.BeginInvoke((Action)(() => app.Shutdown())), null, -1, true);
            var reload = new EventWaitHandle(false, EventResetMode.AutoReset, Core.BarsReload);
            ThreadPool.RegisterWaitForSingleObject(reload, (s, t) => app.Dispatcher.BeginInvoke((Action)(() => { Opt.Reread(); Core.OpenFolders(Opt.Is("files", "Custom")); Ui.Init(app); StartMenu.Forget(); Build(); tick = 0; StartMenu.Prepare(); })), null, -1, false);
            app.Exit += (s, e) => { ShowTaskbar = true; hooks.Add(sizes); foreach (var x in hooks) Native.UnhookWinEvent(x); // Windows calling into an app that is halfway gone makes it crash
                 keys.Set(false); // or Watch would hide the taskbar again as we bring it back
                 Native.ReleaseTop(bar.Handle); Core.RestoreTaskbar(); };
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { ShowTaskbar = true; Core.RestoreTaskbar(); };
            app.DispatcherUnhandledException += (s, e) => e.Handled = true;
            Core.Open(Core.Exe, "--guard " + System.Diagnostics.Process.GetCurrentProcess().Id); Core.HideTaskbar(); Updater.CleanUp(); Core.OpenFolders(Opt.Is("files", "Custom"));
            Watch(); Build(); Boot.Step(); keys = new KeyHook(app.Dispatcher); keys.DeskClick = DeskMenu; keys.Set(true); StartMenu.Prepare(); Ui.Rest(30);
            SystemEvents.DisplaySettingsChanged += (s, e) => app.Dispatcher.BeginInvoke((Action)Fit);
            // The Dock looks for updates and asks, but never in the middle of a game or while the main window is open.
            var upd = new DispatcherTimer { Interval = TimeSpan.FromMinutes(2) }; upd.Tick += (s, e) => { bool free = !full && Native.FindWindow(null, Core.AppName) == IntPtr.Zero; upd.Interval = free ? TimeSpan.FromMinutes(30) : TimeSpan.FromMinutes(10); if (free && !updated) ThreadPool.QueueUserWorkItem(_ => LookForUpdate(upd)); }; upd.Start();
            var idle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) }; idle.Tick += (s, e) => { bool f = full; ThreadPool.QueueUserWorkItem(_ => { try { More.HoldSpeed(); Boost.Look(f); } catch { } }); }; idle.Start(); try { Boost.PowerBack(); } catch { }
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }; timer.Tick += (s, e) => { Tick(); timer.Interval = TimeSpan.FromMilliseconds(full ? 1000 : 200); }; timer.Start(); Tick();
            // Windows says so the moment another window comes to the front, so the Dock leaves and returns at once with a game. The second look is for games that grow to full size a little later.
            front = (h, ev, w, o, c, th, tm) => { if (ev == 0xB) { KeepBelow(w); return; } Tick(); timer.Interval = TimeSpan.FromMilliseconds(200); }; hooks.Add(Native.SetWinEventHook(3, 3, IntPtr.Zero, front, 0, 0, 0)); hooks.Add(Native.SetWinEventHook(0xB, 0xB, IntPtr.Zero, front, 0, 0, 0)); // 0xB: you let go of a window you moved
            app.Run(); try { Boost.End(); } catch { } GC.KeepAlive(m); GC.KeepAlive(reload); m.Dispose(); if (restart) Boot.HandOver("--bars --updated"); return 0;
        }

        static void LookForUpdate(DispatcherTimer upd)
        {
            var i = Updater.Check(); bool ok = !Updater.Failed; upd.Dispatcher.BeginInvoke((Action)(() =>
            {
                if (!ok) { upd.Interval = TimeSpan.FromMinutes(10); return; } // no internet yet, as right after signing in: look again soon
                if (i == null) return; bool fresh = found == null || found.Version != i.Version; found = i; bar.Offer(true); if (fresh || Opt.Is("bar", "Hide")) AskUpdate(); // after "Not now" the button in the top bar is enough
            }));
        }
        static Updater.Info found; static AskWindow ask;
        public static void AskUpdate()
        {
            if (ask != null || found == null) return; var i = found; UpdateAsk card = null; Action shut = () => { ask.Close(); ask = null; };
            card = new UpdateAsk(i, () =>
            {
                card.Say("Downloading version " + i.Version + "\u2026", false); Boot.Begin("updating"); ThreadPool.QueueUserWorkItem(_ =>
                {
                    // Tick restarts the Dock.
                    try { Updater.Install(i, Boot.Fill); updated = true; } catch (OperationCanceledException) { card.Dispatcher.BeginInvoke(shut); } catch { Boot.Stop(); card.Dispatcher.BeginInvoke((Action)(() => card.Say("Couldn\u2019t update. Check the internet and try again.", true))); }
                });
            }, shut); ask = new AskWindow(card); if (!full) ask.Show();
        }

        // Windows moves the icons around for a moment after the screen changes, so this waits for it to finish, and looks once more.
        // Nothing stays under the top bar: a window that ends up there moves down, and gets lower if it no longer fits.
        static void KeepBelow(IntPtr h)
        {
            if (full || !Opt.Is("bar", "Show") || h == IntPtr.Zero || Native.IsIconic(h) || Native.IsZoomed(h) || !Native.IsWindowVisible(h)) return;
            int top = (int)Math.Round(28 * bar.Scale), style = Native.GetWindowLong(h, -16), pid; var r = Rect(h); int sw = Native.GetSystemMetrics(0), sh = Native.GetSystemMetrics(1);
            if ((style & 0xC00000) != 0xC00000 && (style & 0x40000) == 0 || r.T >= top || r.B <= 0 || r.R <= 0 || r.L >= sw || r.L <= 0 && r.T <= 0 && r.R >= sw && r.B >= sh) return; // no frame: a pop-up or a game
            Native.GetWindowThreadProcessId(h, out pid); if ((Native.PathOf(pid) ?? "").IndexOf("roblox", StringComparison.OrdinalIgnoreCase) >= 0) return; // never touched
            int tall = r.B - r.T; if ((style & 0x40000) != 0) tall = Math.Min(tall, Native.WorkArea.B - top); Native.SetWindowPos(h, IntPtr.Zero, r.L, top, r.R - r.L, tall, 0x4014);
        }

        static void DeskMenu(Native.POINT p) { Icons.Run(() => { Desk.Hit h = null; try { h = Desk.Under(p); } catch { } dock.Dispatcher.BeginInvoke((Action)(() => ShowDeskMenu(h, p))); }); }
        // Windows shows its own questions here, so this may take as long as you do.
        public static void Aside(Action a) { var t = new Thread(() => { try { a(); } catch { } }) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start(); }
        static void ShowDeskMenu(Desk.Hit h, Native.POINT p)
        {
            var m = new ContextMenu(); Action line = () => m.Items.Add(new Separator()); bool stopped;
            if (h != null)
            {
                int n = h.Files.Count; m.Items.Add(Item("Open", () => { if (n > 0) Core.Open(h.Files[0]); else Core.Open(h.Name.StartsWith("::") ? "shell:" + h.Name : h.Name); })); line();
                if (Desk.CanTakeOff(h)) m.Items.Add(Item(n > 1 ? "Remove these " + n + " from desktop" : "Remove from desktop", () => Aside(() => Desk.TakeOff(h))));
                if (n > 0) { m.Items.Add(Item("Copy", () => { var l = new System.Collections.Specialized.StringCollection(); l.AddRange(h.Files.ToArray()); try { Clipboard.SetFileDropList(l); } catch { } })); m.Items.Add(Item("Properties", () => FilesWindow.SHObjectProperties(IntPtr.Zero, 2, h.Files[0], null))); }
                if (n > 0) m.Items.Add(Item("Move to Recycle Bin", () => Aside(() => Native.FileOp(IntPtr.Zero, 3, h.Files, null, 0x40 | 0x4000, out stopped))));
            }
            else
            {
                m.Items.Add(Item("New folder", () => { var d = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); var f = IOPath.Combine(d, "New folder"); for (int i = 2; Directory.Exists(f) || File.Exists(f); i++) f = IOPath.Combine(d, "New folder (" + i + ")"); try { Directory.CreateDirectory(f); } catch { } }));
                m.Items.Add(Item("New text file", () => { var d = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); var f = IOPath.Combine(d, "New file.txt"); for (int i = 2; File.Exists(f) || Directory.Exists(f); i++) f = IOPath.Combine(d, "New file (" + i + ").txt"); try { using (new FileStream(f, FileMode.CreateNew)) { } } catch { } }));
                bool clip = false; try { clip = Clipboard.ContainsFileDropList(); } catch { }
                if (clip) m.Items.Add(Item("Paste", () =>
                {
                    List<string> from; bool move = false; try { from = Clipboard.GetFileDropList().Cast<string>().ToList(); var fx = Clipboard.GetData("Preferred DropEffect") as MemoryStream; move = fx != null && (fx.ReadByte() & 2) != 0; if (move) Clipboard.Clear(); } catch { return; }
                    Aside(() => Native.FileOp(IntPtr.Zero, move ? 1 : 2, from, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), 0x40 | 8, out stopped)); // 8: a second one gets its own name, nothing is replaced
                })); line();
                if (Desk.On) { foreach (var x in new[] { "Big", "Medium", "Small" }) { var s = x; m.Items.Add(Item((Opt.Is("cells", s) ? "\u2713  " : "     ") + s + " icons", () => { Opt.Set("cells", s); Icons.Run(() => Desk.Lay()); })); } line(); }
                m.Items.Add(Item("Wallpaper and desktop\u2026", () => Core.Open(Core.Exe, "--page=4"))); m.Items.Add(Item("Screen settings\u2026", () => SettingsWindow.Go("display"))); m.Items.Add(Item("Settings\u2026", () => SettingsWindow.Go("wifi")));
            }
            line(); m.Items.Add(Item("More options (Windows)", async () => { await System.Threading.Tasks.Task.Delay(120); Native.RightClick(p); })); dock.MenuAt(m, p);
        }

        static int turn; static bool onDesk, settling; // settling: Windows itself is moving icons, so that is not you
        static async void LayDesk() { int n = ++turn; settling = true; foreach (var ms in new[] { 1500, 4000 }) { await System.Threading.Tasks.Task.Delay(ms); if (n != turn || full) return; Icons.Run(() => { try { if (Desk.On) Desk.Lay(); } finally { Boot.Step(); } }); } settling = false; }
        static bool restart; static volatile bool updated;

        // Alt+Tab, Start and Search lie over everything for a moment. That is no game starting or ending, so all stays as it was.
        static readonly string[] passing = { "XamlExplorerHostIslandWindow", "MultitaskingViewFrame", "ForegroundStaging", "Windows.UI.Core.CoreWindow" };
        static bool IsFull(IntPtr fg)
        {
            var cls = Native.ClassOf(fg); if (passing.Contains(cls)) return full; if (cls == "Progman" || cls == "WorkerW" || cls == "" || fg == bar.Handle || fg == dock.Handle || Native.IsIconic(fg)) return false;
            // A maximised window with a title bar can also reach past every edge, but that is not full screen.
            if (Native.IsZoomed(fg) && (Native.GetWindowLong(fg, -16) & 0xC00000) == 0xC00000) return false;
            var r = Rect(fg); return r.L <= 0 && r.T <= 0 && r.R >= Native.GetSystemMetrics(0) && r.B >= Native.GetSystemMetrics(1) && r.L > -32000;
        }
        // Windows says so the moment the front window changes size, so leaving full screen brings the top bar back at once.
        static IntPtr seen, sizes; static Native.WinEvent resized;
        static void Follow(IntPtr fg)
        {
            if (sizes != IntPtr.Zero) Native.UnhookWinEvent(sizes); seen = fg; int pid, t = Native.GetWindowThreadProcessId(fg, out pid);
            if (resized == null) resized = (h, ev, w, o, c, th, tm) => { if (w == seen && o == 0 && IsFull(w) != full) Tick(); }; sizes = t == 0 ? IntPtr.Zero : Native.SetWinEventHook(0x800B, 0x800B, IntPtr.Zero, resized, pid, t, 0);
        }

        static void Tick()
        {
            var fg = Native.GetForegroundWindow(); var cls = Native.ClassOf(fg); int w = Native.GetSystemMetrics(0), h = Native.GetSystemMetrics(1);
            var r = Rect(fg); bool desk = cls == "Progman" || cls == "WorkerW" || cls == "" || fg == bar.Handle || fg == dock.Handle;
            bool nowFull = IsFull(fg), fresh = fg != seen || nowFull != full; if (fg != seen) Follow(fg);
            if (nowFull != full) { full = nowFull; keys.Set(!full); if (full) keys.OverDesktop(false); if (ask != null) { if (full) ask.Hide(); else ask.Show(); } dock.Away(full); if (Opt.Is("bar", "Show")) bar.Fade(!full); if (full) Ui.Rest(3); else { Ui.Busy(); Ui.Rest(20); LayDesk(); } }
            if (updated) { restart = true; Application.Current.Shutdown(); return; } if (full) return;
            // On the desktop, and as you leave it: an icon you dropped goes into its cell. Not while a mouse button is down.
            bool was = onDesk; onDesk = cls == "Progman" || cls == "WorkerW"; if (!settling && (was && !onDesk || onDesk && tick % 7 == 3) && System.Windows.Forms.Control.MouseButtons == System.Windows.Forms.MouseButtons.None) Icons.Run(() => { if (Desk.On) Desk.Lay(false); });
            if (!ShowTaskbar && !Tray.Busy) { var tray = Native.FindWindow("Shell_TrayWnd", null); if (Native.IsWindowVisible(tray)) Core.HideTaskbar(); }
            Native.POINT p; Native.GetCursorPos(out p); keys.OverDesktop(Opt.Is("menu", "Custom") && Native.OverDesktop(p));
            // Move out of the way when the front window covers the Dock. The bottom edge brings it back.
            bool covered = !desk && !Native.IsIconic(fg) && cls != "Windows.UI.Core.CoreWindow" && r.B > h - dock.PixelHeight && r.R > w / 2 - dock.PixelWidth / 2 && r.L < w / 2 + dock.PixelWidth / 2;
            var tuck = Opt.Get("tuck"); if (tuck == "Never") covered = false; else if (tuck == "Always") covered = true;
            dock.Slide(!covered || (p.Y >= h - 3 && p.X >= 0 && p.X < w && !ShowTaskbar) || dock.IsMouseOver || dock.MenuOpen);
            if (fresh) bar.Refresh(fg, desk); if (tick++ % 7 != 0) return; if (built != Ui.Scale) Fit(); // a new scale alone is not always reported
            Watch(); if (!desk && System.Windows.Forms.Control.MouseButtons == System.Windows.Forms.MouseButtons.None) KeepBelow(fg);
            if (tick % 49 == 1 && Opt.Is("bar", "Show") && Native.WorkArea.T < (int)Math.Round(28 * bar.Scale)) bar.Place(); // Windows forgot that the top bar needs room
            bar.Refresh(fg, desk); dock.Refresh();
        }
        static Native.RECT Rect(IntPtr h) { Native.RECT r; Native.GetWindowRect(h, out r); return r; }

        public static void SetTaskbar(bool show) { ShowTaskbar = show; if (show) Core.RestoreTaskbar(); else Core.HideTaskbar(); }
        public static void TurnOff()
        {
            try { Core.SetBarsAutostart(false); Core.OpenFolders(false); Registry.CurrentUser.DeleteSubKeyTree(Core.AppKey + "\\Backup\\bars", false); } catch { }
            Application.Current.Shutdown();
        }

        public static MenuItem Item(string t, Action a) { var i = new MenuItem { Header = t }; i.Click += (s, e) => a(); return i; }
        public static bool Confirm(string t, string yes, bool danger = false) { return Kit.Ask(Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive && !(w is BarWindow) && !(w is Pop)), t, false, yes, "Cancel", 0, danger) != null; } // not on a pop-up: those close when they lose the focus
    }

    public class BarWindow : Window
    {
        public IntPtr Handle; public double Scale { get { return Ui.Scale; } }
        public BarWindow()
        {
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Topmost = true; UseLayoutRounding = true; TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display); // sharp text at 100% scale
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI, Inter"); Title = GetType().Name;
            SourceInitialized += (s, e) =>
            {
                Handle = new WindowInteropHelper(this).Handle;
                Native.SetWindowLong(Handle, -20, Native.GetWindowLong(Handle, -20) | 0x08000000 | 0x80); Place();
                uint created = Native.RegisterWindowMessage("TaskbarCreated");
                HwndSource.FromHwnd(Handle).AddHook((IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) => { if (m == created) Place(); return IntPtr.Zero; });
            };
        }
        public virtual void Place() { }
        public void Raise() { Native.SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x13); }
        public void MenuAt(ContextMenu m, Native.POINT p) { m.Placement = System.Windows.Controls.Primitives.PlacementMode.AbsolutePoint; m.HorizontalOffset = p.X / Scale; m.VerticalOffset = p.Y / Scale; m.FontFamily = FontFamily; m.FontSize = 13; Native.ForceForeground(Handle); m.IsOpen = true; }
        protected void Popup(ContextMenu m, FrameworkElement at)
        {
            m.PlacementTarget = at; m.FontFamily = FontFamily; m.FontSize = 13; Native.SetForegroundWindow(Handle); m.IsOpen = true;
        }
    }

    // The update question in the top right corner. It never takes the keyboard away from what you are doing.
    public class AskWindow : BarWindow
    {
        public AskWindow(UpdateAsk card) { AllowsTransparency = true; Background = Brushes.Transparent; SizeToContent = SizeToContent.WidthAndHeight; Content = card; Title = "Remixer update"; SizeChanged += (s, e) => Place(); }
        public override void Place() { Left = Ui.ScreenW - ActualWidth - 10; Top = 36; Raise(); }
    }

    // Covers the old desktop while the new one is put together at sign-in, then fades away. It has a thread of its own, so its line keeps moving, and it leaves after 12 seconds whatever happens.
    public class Boot : BarWindow
    {
        const int Parts = 4; static int done; public static void Step() { Interlocked.Increment(ref done); } public static void Ready() { Interlocked.Exchange(ref done, Parts); }
        // "startup" is the loading screen. An update uses two: "updating" in the old version, up to Share, and "finishing" in the new one, for the rest.
        const double Share = 0.9; static double goal, drawn; static volatile bool gone, cancelled, finish; static Thread screen;
        public static void Begin(string kind)
        {
            if (kind == "startup" && !Opt.Is("boot", "Show")) return; gone = cancelled = finish = false; goal = drawn = 0;
            var t = new Thread(() => { try { new Boot(kind).Show(); Dispatcher.Run(); } catch { } }) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start(); screen = t;
        }
        // Setup has no second screen: this one goes on to 100% and waits for Okay.
        public static void Finish() { finish = true; screen.Join(); }
        // At 1 it waits for the bar: the Cancel button must be gone before the files change.
        public static void Fill(double part)
        {
            goal = part * Share; for (int i = 0; part >= 1 && i < 200 && !cancelled && drawn < Share - 0.002; i++) Thread.Sleep(50);
            if (cancelled) throw new OperationCanceledException();
        }
        public static void Stop() { gone = true; }
        // Starts the new version and stays until its screen covers this one, so the desktop never shows in between.
        public static void HandOver(string args)
        {
            for (int i = 0; i < 80 && drawn < Share - 0.01; i++) Thread.Sleep(100);
            Core.Open(Core.ExePath, args); for (int i = 0; i < 80 && !Native.IsWindowVisible(Native.FindWindow(null, "Remixer finishing")); i++) Thread.Sleep(100); Thread.Sleep(150);
        }
        readonly System.Diagnostics.Stopwatch time = System.Diagnostics.Stopwatch.StartNew(); double line; long fade; int left = int.MaxValue; bool complete;
        Boot(string kind)
        {
            bool setup = kind == "downloading", old = kind == "updating" || setup, update = kind != "startup"; double from = line = kind == "finishing" ? Share : 0; int wide = update ? 420 : 320;
            Title = "Remixer " + kind; Background = Ui.Bg; var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Width = wide }; Content = s; s.Children.Add(new Image { Source = Ui.Logo, Width = 96, Height = 96, Margin = new Thickness(0, 0, 0, 20) });
            var t = Ui.T(setup ? "Downloading" : update ? "Updating" : "Fabio\u2019s Windows Remixer", update ? 30 : 22, null, FontWeights.SemiBold); var d = Ui.T(update ? "Estimating the time left\u2026" : "Applying changes\u2026", 14, Ui.Dim); t.HorizontalAlignment = d.HorizontalAlignment = HorizontalAlignment.Center; d.Margin = new Thickness(0, 4, 0, 22); s.Children.Add(t); if (update) t.Margin = new Thickness(0, 0, 0, 22); else s.Children.Add(d);
            var fill = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = Ui.Accent, HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(6, wide * line) }; var bar = new Grid(); bar.Children.Add(new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = Ui.Track, Opacity = 0.5 }); bar.Children.Add(fill); s.Children.Add(bar);
            var pct = Ui.T(Math.Round(line * 100) + "%", 18, null, FontWeights.SemiBold); pct.HorizontalAlignment = HorizontalAlignment.Center; pct.Margin = new Thickness(0, 14, 0, 0); var button = new Button { Style = (Style)Application.Current.Resources["Small"], MinWidth = 110, HorizontalAlignment = HorizontalAlignment.Center };
            if (update) { s.Children.Add(pct); s.Children.Add(d); s.Children.Add(button); } Action<string> say = x => { button.Content = x; System.Windows.Automation.AutomationProperties.SetName(button, x); }; say("Cancel"); if (!old) button.Visibility = Visibility.Hidden;
            button.Click += (o, e) => { if (complete) fade = time.ElapsedMilliseconds; else { cancelled = gone = true; button.IsEnabled = false; } };
            var clock = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) }; clock.Tick += (o, e) =>
            {
                long ms = time.ElapsedMilliseconds; if (fade == 0)
                {
                    Raise(); if (complete) return; // until you press Okay
                    double to = finish ? 1 : old ? goal : from + (1 - from) * Math.Min(1, (Math.Min(done, Parts) + Math.Min(0.8, ms / 4000.0)) / Parts); double more = (to - line) * 0.08; line += update ? Math.Min(more, 0.008) : more; // an update never runs ahead of the real work, and never jumps
                    bool end = finish ? line > 0.985 : old ? gone : done >= Parts && line > 0.985 || ms > 12000; if (end && (!old || finish)) line = 1; fill.Width = Math.Max(6, wide * line); pct.Text = Math.Round(line * 100) + "%";
                    if (old && line >= Share - 0.002) { button.Visibility = Visibility.Hidden; if (setup) t.Text = "Installing"; } drawn = line; // in this order: see Fill
                    // The new version needs about 4 seconds to start. The number only goes down.
                    if (!old) left = (int)Math.Max(1, 4 - ms / 1000); else if (ms > 600 && line > 0.01) left = (int)Math.Min(left, Math.Ceiling((Share - line) / line * ms / 1000) + 4);
                    if (update && line >= 0.95) d.Text = "Finishing up\u2026"; else if (update && left < 36000) d.Text = "Estimated time left: " + (left < 60 ? left + "s" : left / 60 + "m " + left % 60 + "s");
                    if (end && update && (!old || finish)) { complete = true; t.Text = setup ? "All done!" : "Update complete!"; d.Text = setup ? Core.AppName + " is installed." : "You have the newest version."; say("Okay"); button.Style = (Style)Application.Current.Resources["Primary"]; button.IsDefault = true; button.Visibility = Visibility.Visible; clock.Interval = TimeSpan.FromMilliseconds(200); Native.ForceForeground(Handle); button.Focus(); }
                    else if (end) fade = ms; return;
                }
                clock.Interval = TimeSpan.FromMilliseconds(16); double see = Math.Min(1, 1 - (ms - fade) / 450.0); if (see > 0) { Native.SetLayeredWindowAttributes(Handle, 0, (byte)(255 * see), 2); return; } clock.Stop(); Close(); Dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
            }; clock.Start();
        }
        public override void Place() { Left = Top = 0; Width = Ui.ScreenW; Height = Ui.ScreenH; Native.SetWindowLong(Handle, -20, Native.GetWindowLong(Handle, -20) | 0x80000); Native.SetLayeredWindowAttributes(Handle, 0, 255, 2); Raise(); }
    }

    public class MenuBar : BarWindow
    {
        readonly TextBlock app, clock, batt; readonly Rectangle fill; readonly Button update;
        public void Offer(bool on) { update.Visibility = on ? Visibility.Visible : Visibility.Collapsed; }
        public MenuBar()
        {
            Height = 28; Background = Ui.Pick("#F5F5F7", "#1C1C1E");
            var d = new DockPanel { Margin = new Thickness(6, 0, 6, 0) }; Content = d;
            var logo = B(new Image { Source = Ui.Logo, Width = 18, Height = 18 }, Dock.Left, "Menu"); RenderOptions.SetBitmapScalingMode((Image)logo.Content, BitmapScalingMode.HighQuality); d.Children.Add(logo);
            logo.Click += (s, e) =>
            {
                var m = new ContextMenu();
                m.Items.Add(Bars.Item("About this PC", () => SettingsWindow.Go("about"))); m.Items.Add(Bars.Item("Settings\u2026", () => SettingsWindow.Go("wifi"))); m.Items.Add(Bars.Item("Open Windows Remixer", () => Core.Open(Core.Exe)));
                m.Items.Add(new Separator()); m.Items.Add(Bars.Item("Task Manager", Bars.OpenTasks)); m.Items.Add(Bars.Item("All open windows", () => Native.WinKey('\t'))); m.Items.Add(Bars.Item("Show the desktop", () => Native.WinKey('D'))); m.Items.Add(Bars.Item("Run\u2026", () => Native.WinKey('R'))); m.Items.Add(Bars.Item("Clipboard history", () => Native.WinKey('V')));
                m.Items.Add(new Separator()); Bars.PowerItems(m);
                Popup(m, logo);
            };
            app = new TextBlock { FontWeight = FontWeights.SemiBold, FontSize = 13, Foreground = Ui.Text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = 420, TextTrimming = TextTrimming.CharacterEllipsis };
            var c = B(clock = new TextBlock(), Dock.Right, "Calendar and notifications"); c.Click += (s, e) => Bars.OpenCalendar(); d.Children.Add(c);
            var q = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var x in new[] { "wifi", "sound" }) q.Children.Add(new Border { Child = Glyph.Of(x, 18, null, 2), Margin = new Thickness(0, 0, 9, 0) });
            q.Children.Add(batt = new TextBlock { Margin = new Thickness(0, 0, 6, 0) });
            var g = new Grid { Width = 25, Height = 12, VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(new Border { BorderBrush = Ui.Dim, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 3, 0) });
            g.Children.Add(new Rectangle { Width = 2, Height = 5, Fill = Ui.Dim, HorizontalAlignment = HorizontalAlignment.Right });
            g.Children.Add(fill = new Rectangle { Height = 8, RadiusX = 1.5, RadiusY = 1.5, Fill = Ui.Text, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 0, 0, 0) }); q.Children.Add(g);
            var qb = B(q, Dock.Right, "Wi-Fi, sound and battery"); qb.Click += (s, e) => Bars.OpenQuick(); d.Children.Add(qb); qb.MouseWheel += (s, e) => { int up = e.Delta; System.Threading.Tasks.Task.Run(() => Native.Tap((byte)(up > 0 ? 0xAF : 0xAE))); }; // like the wheel on the Windows speaker icon
            Button tray = null; tray = B(Glyph.Of("up", 16, null, 2), Dock.Right, "Hidden icons"); tray.Click += async (s, e) =>
            {
                var l = await System.Threading.Tasks.Task.Run(() => Tray.Shown()); Action<string> open = async n => { if (!await System.Threading.Tasks.Task.Run(() => Tray.Open(n)) && n == null) Bars.SetTaskbar(true); };
                if (l.Count == 0) { open(null); return; } var m = new ContextMenu(); foreach (var x in l) { var n = x; var t = n.Split('\n')[0].Trim(); m.Items.Add(Bars.Item(t.Length > 50 ? t.Substring(0, 50) + "\u2026" : t, () => open(n))); } m.Items.Add(new Separator()); m.Items.Add(Bars.Item("All hidden icons", () => open(null))); Popup(m, tray);
            }; if (Opt.Is("tray", "Show")) d.Children.Add(tray);
            var sb = B(Glyph.Of("search", 17, null, 2), Dock.Right, "Search"); sb.Click += (s, e) => { if (Opt.Is("start", "Custom")) Bars.OpenStart(); else Native.WinKey('S'); }; d.Children.Add(sb);
            update = B(new TextBlock { Text = "Update", FontWeight = FontWeights.SemiBold, Foreground = Ui.Accent }, Dock.Right, "Update ready"); update.Click += (s, e) => Bars.AskUpdate(); Offer(false); d.Children.Add(update);
            d.Children.Add(app);
        }
        Button B(object content, Dock side, string tip) { var b = new Button { Style = (Style)FindResource("Bar"), Content = content, ToolTip = tip }; System.Windows.Automation.AutomationProperties.SetName(b, tip); DockPanel.SetDock(b, side); return b; }
        // Fades instead of jumping when something goes full screen and back. Not a slide: with a screen above this one, the bar would pass over it.
        double see = 1; int way, last; DispatcherTimer fade;
        public void Fade(bool show)
        {
            if (show) { Show(); Raise(); } way = show ? 1 : -1; last = Environment.TickCount;
            if (fade == null) { fade = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) }; fade.Tick += (s, e) => { int now = Environment.TickCount; see = Math.Max(0, Math.Min(1, see + way * (now - last) / 150.0)); last = now; Look(); if (see != (way > 0 ? 1 : 0)) return; fade.Stop(); if (way < 0) Hide(); }; }
            fade.Start();
        }
        void Look() { Native.SetLayeredWindowAttributes(Handle, 0, (byte)(255 * see), 2); }
        public override void Place() { Left = 0; Top = 0; Width = Ui.ScreenW; Native.SetWindowLong(Handle, -20, Native.GetWindowLong(Handle, -20) | 0x80000); Look(); Native.ReserveTop(Handle, (int)Math.Round(28 * Scale)); Raise(); }
        public void Refresh(IntPtr fg, bool desk)
        {
            clock.Text = DateTime.Now.ToString("ddd MMM d   " + Bars.TimeFormat);
            if (!desk || app.Text == "") { int pid; Native.GetWindowThreadProcessId(fg, out pid); var p = desk ? null : Native.PathOf(pid); app.Text = p == null ? "Desktop" : p.Equals(Core.Exe, StringComparison.OrdinalIgnoreCase) ? Native.TitleOf(fg) : NameOf(p, fg); }
            else if (fg != Handle) app.Text = "Desktop";
            var s = System.Windows.Forms.SystemInformation.PowerStatus; double v = s.BatteryLifePercent;
            bool on = s.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online;
            batt.Text = v > 1 || Opt.Is("batt", "Hide") ? "" : Math.Round(v * 100) + "%" + (on ? " charging" : ""); fill.Width = v > 1 ? 0 : 18 * v; fill.Fill = v < 0.2 && !on ? Brushes.IndianRed : Ui.Text;
        }
        static readonly Dictionary<string, string> names = new Dictionary<string, string>();
        public static string NameOf(string path, IntPtr hwnd)
        {
            if (path.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)) return Native.TitleOf(hwnd);
            string n; if (names.TryGetValue(path, out n)) return n;
            try { n = System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileDescription; } catch { }
            return names[path] = string.IsNullOrWhiteSpace(n) ? IOPath.GetFileNameWithoutExtension(path) : n.Trim();
        }
    }

    // A Grid that screen readers can see.
    public class DockCell : Grid { protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() { return new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(this); } }
    public class DockItem
    {
        public string Name, Launch, Match; public bool Pinned, Custom; public Action Click;
        public FrameworkElement Icon; public Ellipse Dot; public Grid Cell; public double Size = 1, Target = 1;
        public List<IntPtr> Windows = new List<IntPtr>();
    }

    public class DockBar : BarWindow
    {
        public static double IconSize { get { return Opt.Is("dock", "Small") ? 36 : Opt.Is("dock", "Large") ? 58 : 46; } }
        readonly double Unit = IconSize, Grow = Opt.Is("grow", "Off") ? 0 : Opt.Is("grow", "Lots") ? 0.9 : 0.5; const double Gap = 8; const string DockKey = Core.AppKey + "\\Dock";
        readonly StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom };
        readonly Border shelf, label; readonly TextBlock labelText; readonly TranslateTransform slide = new TranslateTransform(); readonly Canvas over = new Canvas { IsHitTestVisible = false };
        readonly List<DockItem> items = new List<DockItem>(); Rectangle sep; string sig; bool shown = true, moving; double mouse = -1; public bool MenuOpen; DockItem hot;
        public double PixelWidth { get { return shelf.ActualWidth * Scale; } } public double PixelHeight { get { return (Unit + 28) * Scale; } }

        public DockBar()
        {
            AllowsTransparency = true; Background = Brushes.Transparent; Height = Unit * (1 + Grow) + 70; AllowDrop = true;
            var plate = new Border { CornerRadius = new CornerRadius(24), Background = new LinearGradientBrush(Tint("FFFFFF", "48484C"), Tint("ECECF1", "2A2A2D"), 90), BorderBrush = Ui.Pick("#F2FFFFFF", "#40FFFFFF"), BorderThickness = new Thickness(1), Height = Unit + 20, Margin = new Thickness(0, 0, 0, 6), VerticalAlignment = VerticalAlignment.Bottom };
            var inner = new Grid(); inner.Children.Add(plate); row.Margin = new Thickness(8, 0, 8, 0); inner.Children.Add(row);
            shelf = new Border { Child = inner, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom };
            label = new Border { CornerRadius = new CornerRadius(7), Background = Ui.Pick("#F7FFFFFF", "#F72E3240"), Padding = new Thickness(10, 4, 10, 5), Child = labelText = new TextBlock { FontSize = 13, Foreground = Ui.Text }, Visibility = Visibility.Collapsed }; over.Children.Add(label);
            var g = new Grid { RenderTransform = slide }; g.Children.Add(shelf); g.Children.Add(over); Content = g;
            shelf.MouseMove += (s, e) => { mouse = e.GetPosition(this).X; Aim(); };
            shelf.MouseLeave += (s, e) => { mouse = -1; Aim(); };
            plate.MouseRightButtonUp += (s, e) => { var m = new ContextMenu(); Common(m); Menu(m, plate); };
            PreviewMouseMove += (s, e) => { if (held == null) return; if (e.LeftButton == MouseButtonState.Released && e.MiddleButton == MouseButtonState.Released) { Drop1(); return; } double x = e.GetPosition(this).X; if (!dragging && Math.Abs(x - from) > 8) { dragging = true; held.Cell.Opacity = 0.55; CaptureMouse(); } if (dragging) { mouse = x; Carry(); Aim(); } };
            PreviewMouseUp += (s, e) => { if (dragging) e.Handled = true; Drop1(); }; LostMouseCapture += (s, e) => Drop1();
            DragOver += (s, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None; e.Handled = true; };
            Drop += (s, e) => { var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null) Dropped(f, e.GetPosition(this).X); };
        }
        static Color Tint(string light, string dark) { var a = Opt.Is("plate", "Clear") ? "73" : Opt.Is("plate", "Solid") ? "FF" : "D0"; return ((SolidColorBrush)Ui.Pick("#" + a + light, "#" + a + dark)).Color; }
        // Only as wide as it needs to be, with room for the icons to grow: a see-through window is drawn as a whole for every frame.
        double Row { get { return items.Count * (Unit + Gap) + (sep != null ? 13 : 0); } }
        public override void Place() { Width = Math.Min(Ui.ScreenW, Row + 360); Left = (Ui.ScreenW - Width) / 2; Top = Ui.ScreenH - Height; Raise(); }
        // A game or a video covers the screen: slides out first, then hides. Back again, the next look slides it in.
        bool away; public void Away(bool on) { away = on; if (!on) { Show(); Raise(); } else if (shown) Slide(false); else Hide(); }
        public void Slide(bool show)
        {
            if (show == shown) return; shown = show; if (show) Raise(); else { mouse = -1; Aim(); }
            var a = new DoubleAnimation(show ? 0 : 200, TimeSpan.FromMilliseconds(show ? 200 : 160)) { EasingFunction = new CubicEase { EasingMode = show ? EasingMode.EaseOut : EasingMode.EaseIn } }; a.Completed += (s, e) => { if (away && !shown) Hide(); }; slide.BeginAnimation(TranslateTransform.YProperty, a);
        }
        // ---- Drag an icon along the Dock with the left or the middle button. Start and the Recycle Bin keep their ends.
        DockItem held; double from; bool dragging; static string Id(DockItem i) { return i.Launch ?? i.Name; }
        void Carry()
        {
            int at = items.IndexOf(held), pins = items.Count(i => i.Pinned && i != trash && i != held), n = (int)Math.Floor((mouse - (Width / 2 - Row / 2)) / (Unit + Gap)); if (at < 0 || !held.Pinned && (n > pins || held.Launch == null)) return; // a running app stays put until you bring it to the pinned ones
            n = Math.Max(1, Math.Min(pins, n)); if (n == at) return; items.RemoveAt(at); items.Insert(n, held); row.Children.Remove(held.Cell); row.Children.Insert(row.Children.IndexOf(items[n - 1].Cell) + 1, held.Cell);
        }
        void Drop1()
        {
            if (held == null) return; var i = held; held = null; if (!dragging) return; dragging = false; ReleaseMouseCapture(); i.Cell.Opacity = 1; int end = sep == null ? items.Count : row.Children.IndexOf(sep);
            var order = items.Where(x => x != start && row.Children.IndexOf(x.Cell) < end).Select(Id).ToList(); if (!i.Pinned && order.Contains(Id(i))) Keep(i.Launch);
            using (var k = Registry.CurrentUser.CreateSubKey(Core.AppKey)) k.SetValue("DockOrder", order.Concat(k.GetValue("DockOrder") as string[] ?? new string[0]).Distinct().ToArray()); if (!IsMouseOver) mouse = -1; Refresh(); Aim();
        }
        void Menu(ContextMenu m, FrameworkElement at) { MenuOpen = true; m.Closed += (s, e) => MenuOpen = false; m.Placement = System.Windows.Controls.Primitives.PlacementMode.Top; Popup(m, at); }
        void Common(ContextMenu m)
        {
            m.Items.Add(Bars.Item("Add an app\u2026", Bars.AddApp)); m.Items.Add(Bars.Item(Bars.ShowTaskbar ? "Hide Windows taskbar" : "Show Windows taskbar", () => Bars.SetTaskbar(!Bars.ShowTaskbar)));
            m.Items.Add(Bars.Item("Change the style\u2026", () => Core.Open(Core.Exe, "--page=4"))); m.Items.Add(Bars.Item("Turn off glass desktop", Bars.TurnOff));
        }

        // Magnify the icons near the pointer; only runs while something is moving.
        void Aim()
        {
            double x = Width / 2 - Row / 2; hot = null; int si = sep == null ? -1 : row.Children.IndexOf(sep), n = 0;
            foreach (var i in items)
            {
                if (n++ == si) x += 13; double c = x + (Unit + Gap) / 2, d = Math.Abs(mouse - c); x += Unit + Gap;
                i.Target = mouse < 0 || d > 120 ? 1 : 1 + Grow * (Math.Cos(d / 120 * Math.PI) + 1) / 2; if (i.Cell.IsMouseOver && mouse >= 0) hot = i;
            }
            if (!moving) { moving = true; CompositionTarget.Rendering += Step; }
        }
        void Step(object s, EventArgs e)
        {
            bool more = false;
            foreach (var i in items) { double d = i.Target - i.Size; if (Math.Abs(d) < 0.004) i.Size = i.Target; else { i.Size += d * 0.35; more = true; } i.Icon.Width = i.Icon.Height = Unit * i.Size; i.Cell.Width = Unit * i.Size + Gap; }
            if (hot != null) { labelText.Text = hot.Name; label.Visibility = Visibility.Visible; label.Measure(new Size(400, 60)); var p = hot.Cell.TranslatePoint(new Point(hot.Cell.ActualWidth / 2, 0), over); Canvas.SetLeft(label, Math.Max(0, Math.Min(Width - label.DesiredSize.Width, p.X - label.DesiredSize.Width / 2))); Canvas.SetTop(label, p.Y - 36); }
            else label.Visibility = Visibility.Collapsed;
            if (!more) { moving = false; CompositionTarget.Rendering -= Step; }
        }

        static string PinDir { get { return IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft\\Internet Explorer\\Quick Launch\\User Pinned\\TaskBar"); } }
        // 1 = kept in the Dock, 0 = pinned in Windows but taken out of the Dock. The Windows pin itself stays.
        // Files go to the app or the Recycle Bin you let go over. Apps and folders are kept in the Dock, as before.
        void Dropped(string[] f, double x)
        {
            double at = Width / 2 - Row / 2; int n = 0, si = sep == null ? -1 : row.Children.IndexOf(sep); DockItem on = null; foreach (var i in items) { if (n++ == si) at += 13; if (x >= at && x < at + Unit + Gap) on = i; at += Unit + Gap; }
            bool stopped; if (on != null && on == trash) { Bars.Aside(() => Native.FileOp(IntPtr.Zero, 3, f, null, 0x40 | 0x4000, out stopped)); return; }
            var docs = f.Where(p => File.Exists(p) && !p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !p.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)).ToList(); bool app = on != null && on.Launch != null && !on.Launch.StartsWith(Store) && !Directory.Exists(on.Launch);
            if (app && docs.Count > 0) Core.Open(on.Launch, string.Join(" ", docs.Select(p => "\"" + p + "\""))); foreach (var p in app ? f.Except(docs) : f) Keep(p);
        }
        static void Keep(string p) { using (var k = Registry.CurrentUser.CreateSubKey(DockKey)) k.SetValue(p, 1); }
        public static void Remove(DockItem i) { using (var k = Registry.CurrentUser.CreateSubKey(DockKey)) if (i.Custom) k.DeleteValue(i.Launch, false); else k.SetValue(i.Launch, 0); }
        public DockItem Pinned(string name) { return items.FirstOrDefault(i => i.Pinned && i.Launch != null && string.Equals(i.Name, name, StringComparison.CurrentCultureIgnoreCase)); }
        const string Store = "shell:AppsFolder\\";
        // Its shortcut if it has one (that knows how to start it), otherwise the app itself.
        public static void Add(AppItem a)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(DockKey)) { var win = IOPath.Combine(PinDir, a.Name + ".lnk"); if (k.GetValue(win) != null && File.Exists(win)) { k.DeleteValue(win, false); return; } }
            foreach (var d in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms }) try { var f = Directory.GetFiles(Environment.GetFolderPath(d), "*.lnk", SearchOption.AllDirectories).FirstOrDefault(x => string.Equals(IOPath.GetFileNameWithoutExtension(x), a.Name, StringComparison.CurrentCultureIgnoreCase)); if (f != null) { Keep(f); return; } } catch { }
            using (var k = Registry.CurrentUser.CreateSubKey(DockKey + "\\Names")) k.SetValue(a.Id, a.Name); Keep(Store + a.Id);
        }
        // Microsoft.WindowsCalculator_8wekyb3d8bbwe!App runs from ...\WindowsApps\Microsoft.WindowsCalculator_11.0_x64__8wekyb3d8bbwe
        static bool SameStoreApp(DockItem i, string path) { if (!i.Launch.StartsWith(Store)) return false; var id = i.Launch.Substring(Store.Length).Split('!')[0]; int u = id.LastIndexOf('_'); return u > 0 && path.IndexOf("\\" + id.Substring(0, u) + "_", StringComparison.OrdinalIgnoreCase) >= 0 && path.IndexOf("__" + id.Substring(u + 1) + "\\", StringComparison.OrdinalIgnoreCase) >= 0; }

        readonly Dictionary<string, DockItem> cache = new Dictionary<string, DockItem>();
        DockItem FromFile(string path, bool custom)
        {
            DockItem i; if (cache.TryGetValue(path, out i)) { i.Custom = custom; return i; }
            if (path.StartsWith(Store)) { var id = path.Substring(Store.Length); return cache[path] = Make(new DockItem { Name = Core.Read(Registry.CurrentUser, DockKey + "\\Names", id) as string ?? id, Launch = path, Match = "store:" + id, Pinned = true, Custom = true }, Native.IconOf(path)); }
            string target = path, args = "", icon = "";
            if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) try
                {
                    var t = Type.GetTypeFromProgID("WScript.Shell"); var sh = Activator.CreateInstance(t); var l = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { path });
                    Func<string, string> get = n => Convert.ToString(l.GetType().InvokeMember(n, BindingFlags.GetProperty, null, l, null));
                    target = get("TargetPath"); args = get("Arguments"); icon = get("IconLocation").Split(',')[0];
                }
                catch { }
            var name = IOPath.GetFileNameWithoutExtension(path); if (name.Equals("File Explorer", StringComparison.OrdinalIgnoreCase)) target = IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            var match = IOPath.GetFileName(target).ToLowerInvariant(); int ps = args.IndexOf("--processStart", StringComparison.OrdinalIgnoreCase); // Discord and friends start through an updater
            if (ps >= 0) { var a = args.Substring(ps + 14).Trim(' ', '"').Split(' ')[0].Trim('"'); if (a != "") match = a.ToLowerInvariant(); }
            bool own = icon != "" && !string.Equals(Environment.ExpandEnvironmentVariables(icon), target, StringComparison.OrdinalIgnoreCase);
            var src = (!own && File.Exists(target) ? Native.IconOf(target) : null) ?? Native.IconOf(path);
            return cache[path] = Make(new DockItem { Name = name, Launch = path, Match = match, Pinned = true, Custom = custom }, src);
        }
        // Icon files have empty edges of any width. Without them every icon in the Dock is equally big.
        public static ImageSource Trim(ImageSource src)
        {
            var b = src as BitmapSource; if (b == null) return src; var f = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0); int w = f.PixelWidth, h = f.PixelHeight, l = w, t = h, r = -1, d = -1; var p = new byte[w * h * 4]; f.CopyPixels(p, w * 4, 0);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (p[(y * w + x) * 4 + 3] > 60) { if (x < l) l = x; if (x > r) r = x; if (y < t) t = y; if (y > d) d = y; } // fainter than that is a shadow
            if (r < 0 || r - l + 1 == w && d - t + 1 == h) return src; var cut = new CroppedBitmap(f, new Int32Rect(l, t, r - l + 1, d - t + 1)); cut.Freeze(); return cut;
        }
        DockItem Make(DockItem i, ImageSource src, FrameworkElement icon = null)
        {
            if (icon == null)
            {
                if (src != null) icon = new Viewbox { Child = new Border { Width = 46, Height = 46, Child = new Image { Source = Trim(src), Margin = new Thickness(3) } } }; // the same space as Tile
                else icon = new Border { CornerRadius = new CornerRadius(11), Background = Ui.Accent, Child = new TextBlock { Text = i.Name.Substring(0, 1).ToUpper(), FontSize = 20, Foreground = Ui.AccentText, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            }
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality); icon.Width = icon.Height = Unit; i.Icon = icon;
            // The cell reaches down to the edge of the screen, so a click there still hits the icon and not the desktop behind it.
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 11) }; s.Children.Add(icon); s.Children.Add(i.Dot = new Ellipse { Width = 4, Height = 4, Fill = Ui.Text, Margin = new Thickness(0, 4, 0, 0), Opacity = 0 });
            i.Cell = new DockCell { Width = Unit + Gap, Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)) }; i.Cell.Children.Add(s); System.Windows.Automation.AutomationProperties.SetName(i.Cell, i.Name);
            i.Cell.MouseDown += (o, e) => { if (i != start && i != trash && (e.ChangedButton == MouseButton.Left || e.ChangedButton == MouseButton.Middle)) { held = i; from = e.GetPosition(this).X; } };
            i.Cell.MouseUp += (o, e) => { if (e.ChangedButton == MouseButton.Middle && i.Launch != null) Start(i); }; // as on the Windows taskbar
            i.Cell.MouseLeftButtonUp += (o, e) => { if (i.Click != null) i.Click(); else Activate(i); };
            i.Cell.MouseRightButtonUp += (o, e) =>
            {
                var m = new ContextMenu();
                if (i.Windows.Count > 1) { foreach (var x in i.Windows) { var h = x; var t = Native.TitleOf(h) ?? ""; m.Items.Add(Bars.Item(t == "" ? i.Name : t.Length > 50 ? t.Substring(0, 50) + "\u2026" : t, () => Front(h))); } m.Items.Add(new Separator()); }
                if (i.Launch != null) m.Items.Add(Bars.Item(i.Windows.Count > 0 ? "Open another" : "Open", () => Start(i)));
                if (i.Launch != null && !i.Launch.StartsWith(Store) && !Directory.Exists(i.Launch)) { m.Items.Add(Bars.Item("Run as administrator", () => Bars.AsAdmin(i.Launch))); m.Items.Add(Bars.Item("Show in folder", () => { if (Opt.Is("files", "Custom")) Core.Open(Core.Exe, "--files \"" + i.Launch + "\""); else Core.Open("explorer.exe", "/select,\"" + i.Launch + "\""); })); }
                if (i == trash) m.Items.Add(Bars.Item("Empty Recycle Bin\u2026", () => { if (Bars.Confirm("Empty the Recycle Bin?\n\nEverything in it is deleted forever. This can\u2019t be undone.", "Empty", true)) Bars.Aside(() => Native.SHEmptyRecycleBin(IntPtr.Zero, null, 1)); })); // 1: Windows doesn't ask again
                if (i.Launch != null && !i.Pinned) m.Items.Add(Bars.Item("Keep in Dock", () => Keep(i.Launch)));
                if (i.Pinned && i.Launch != null) m.Items.Add(Bars.Item("Remove from Dock", () => Remove(i)));
                if (i.Windows.Count > 0) m.Items.Add(Bars.Item("Quit", () => { foreach (var h in i.Windows) Native.PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); }));
                if (m.Items.Count > 0) m.Items.Add(new Separator()); Common(m); Menu(m, i.Cell); e.Handled = true;
            };
            return i;
        }
        static void Start(DockItem i) { if (i.Launch.StartsWith(Store)) Core.Open("explorer.exe", i.Launch); else Core.Open(i.Launch); }
        void Activate(DockItem i)
        {
            if (i.Windows.Count == 0) { if (i == files) Bars.OpenFiles(); else Start(i); return; }
            int at = i.Windows.IndexOf(Native.GetForegroundWindow()); var h = i.Windows[(at + 1) % i.Windows.Count];
            if (at == 0 && i.Windows.Count == 1) Native.ShowWindow(h, 6); else Front(h); // the one in front goes down, as on the Windows taskbar
        }
        static void Front(IntPtr h) { if (Native.IsIconic(h)) Native.ShowWindow(h, 9); Native.ForceForeground(h); }
        // Win+1 to Win+9 follow the icons of this Dock, not the pins of the hidden taskbar.
        public void Nth(int n) { var i = items.Where(x => x != start && x != trash).ElementAtOrDefault(n - 1); if (i == null) return; if (i.Click != null) i.Click(); else Activate(i); }
        static FrameworkElement Tile(string c1, string c2, UIElement child)
        {
            return new Viewbox { Child = new Border { Width = 46, Height = 46, Child = new Border { Margin = new Thickness(3), CornerRadius = new CornerRadius(10), Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(c1), (Color)ColorConverter.ConvertFromString(c2), 90), Child = child } } };
        }
        DockItem start, trash;
        DockItem Start()
        {
            if (start != null) return start;
            if (Opt.Is("logo", "Remixer")) return start = Make(new DockItem { Name = "Start", Pinned = true, Click = Bars.OpenStart }, Ui.Logo);
            var g = new WinLogo(21, Brushes.White) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            start = Make(new DockItem { Name = "Start", Pinned = true, Click = () => { g.Play(true); Bars.OpenStart(); } }, null, Tile("#3FA9FF", "#0A66DA", g)); start.Cell.MouseEnter += (s, e) => g.Play(false); return start;
        }
        DockItem files;
        DockItem FilesItem()
        {
            if (files != null) return files;
            var p = new System.Windows.Shapes.Path { Data = Geometry.Parse("M0,3 A3,3 0 0 1 3,0 H9 L12,4 H23 A3,3 0 0 1 26,7 V18 A3,3 0 0 1 23,21 H3 A3,3 0 0 1 0,18 Z"), Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            return files = Make(new DockItem { Name = "Files", Pinned = true, Match = "files:" }, null, Tile("#63B3FF", "#2A6FE0", p));
        }
        // Our Settings app has its own icon while it is open.
        DockItem gear; DockItem Gear() { return gear ?? (gear = Make(new DockItem { Name = "Settings", Match = "settings:" }, null, Tile("#9A9AA2", "#5E5E66", Glyph.Of("sliders", 26, Brushes.White, 2)))); }
        DockItem Trash()
        {
            if (trash != null) return trash;
            var p = new System.Windows.Shapes.Path { Data = Geometry.Parse("M4,6 H20 M9,6 V4 H15 V6 M6,6 L7,20 H17 L18,6 M10,10 V16 M14,10 V16"), Width = 17.6, Height = 17.6, Stretch = Stretch.Uniform, Stroke = Brushes.DimGray, StrokeThickness = 1.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            return trash = Make(new DockItem { Name = "Recycle Bin", Pinned = true, Click = () => Core.Open("explorer.exe", "shell:RecycleBinFolder") }, null, Tile("#FFFFFF", "#D9DDE6", p));
        }

        public void Refresh()
        {
            var pins = new List<DockItem> { Start() }; bool own = Opt.Is("files", "Custom"); if (own) pins.Add(FilesItem());
            var kept = new List<string>(); var gone = new HashSet<string>(StringComparer.OrdinalIgnoreCase); using (var k = Registry.CurrentUser.OpenSubKey(DockKey)) if (k != null) foreach (var n in k.GetValueNames()) if (Core.Same(k.GetValue(n), 0)) gone.Add(n); else kept.Add(n);
            try { if (Directory.Exists(PinDir)) foreach (var f in new DirectoryInfo(PinDir).GetFiles("*.lnk").Where(f => !gone.Contains(f.FullName)).OrderBy(f => f.CreationTimeUtc)) { var i = FromFile(f.FullName, false); if (!(own && i.Match == "explorer.exe")) pins.Add(i); } } catch { }
            foreach (var n in kept) if (n.StartsWith(Store) || File.Exists(n) || Directory.Exists(n)) pins.Add(FromFile(n, true));
            var order = Core.Read(Registry.CurrentUser, Core.AppKey, "DockOrder") as string[]; if (order != null) pins = pins.OrderBy(p => { int n = Array.IndexOf(order, Id(p)); return p == start ? -1 : n < 0 ? int.MaxValue : n; }).ToList();
            foreach (var p in pins) p.Windows.Clear();
            var run = new List<DockItem>();
            foreach (var w in Native.AppWindows())
            {
                var path = Native.PathOf(w.Pid); if (path == null) continue; var file = IOPath.GetFileName(path).ToLowerInvariant(); if (own && w.Title.StartsWith("Files - ") && path.Equals(Core.Exe, StringComparison.OrdinalIgnoreCase)) file = "files:";
                if (file == "textinputhost.exe") continue; var app = file == "applicationframehost.exe" ? pins.FirstOrDefault(p => p.Launch != null && p.Launch.StartsWith(Store) && w.Title.EndsWith(p.Name, StringComparison.CurrentCultureIgnoreCase)) : pins.FirstOrDefault(p => p.Launch != null && SameStoreApp(p, path));
                if (app != null) { app.Windows.Add(w.Hwnd); continue; } if (file == "applicationframehost.exe") continue; // Store apps show up here once they are added
                if (w.Title == SettingsWindow.Name2 && path.Equals(Core.Exe, StringComparison.OrdinalIgnoreCase)) { var g = Gear(); g.Windows.Clear(); g.Windows.Add(w.Hwnd); run.Add(g); continue; }
                var i = pins.FirstOrDefault(p => p.Match == file) ?? run.FirstOrDefault(p => p.Match == file);
                if (i == null) { var key = "run:" + path; if (!cache.TryGetValue(key, out i)) i = cache[key] = Make(new DockItem { Name = MenuBar.NameOf(path, w.Hwnd), Launch = path, Match = file }, Native.IconOf(path)); i.Windows.Clear(); run.Add(i); }
                i.Windows.Add(w.Hwnd);
            }
            run = run.OrderBy(r => r.Name).ToList();
            var all = pins.Concat(run).ToList(); all.Add(Trash());
            int fit = Math.Max(4, (int)((Ui.ScreenW - 80) / (Unit + Gap))); while (all.Count > fit) all.RemoveAt(all.Count - 2);
            if (dragging) return; foreach (var i in all) i.Dot.Opacity = i.Windows.Count > 0 ? 0.8 : 0;
            var now = string.Join("|", all.Select(i => (i.Launch ?? i.Name) + i.Custom)); if (now == sig) return; sig = now;
            row.Children.Clear(); items.Clear(); sep = null; bool split = false;
            foreach (var i in all)
            {
                if (!split && (!i.Pinned || i == trash)) { split = true; row.Children.Add(sep = new Rectangle { Width = 1, Height = Unit - 6, Fill = Ui.Dim, Opacity = 0.4, Margin = new Thickness(6, 0, 6, 21), VerticalAlignment = VerticalAlignment.Bottom }); }
                row.Children.Add(i.Cell); items.Add(i);
            }
            Place(); Aim();
        }
    }
}
