using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using IOPath = System.IO.Path;

namespace Remixer
{
    // A glass file browser. Copying, renaming and deleting all go through Windows itself, so the Recycle Bin and its warnings work as usual.
    public class FilesWindow : Window
    {
        // ToString is what typing the first letters of a name jumps to, and what screen readers say.
        class Item { public string Path, Name, Note; public bool Dir; public long Size; public DateTime When; public double Used = -1; public override string ToString() { return Name; } }
        const string Pc = ""; // the "This PC" page: every drive
        const string Saved = Core.AppKey + "\\Files"; const int GridMax = 600;
        readonly ListBox view; readonly TextBlock status, hint; readonly TextBox find, address; readonly StackPanel crumbs = new StackPanel { Orientation = Orientation.Horizontal }, quick = new StackPanel(), drives = new StackPanel(); readonly ScrollViewer crumbScroll; readonly DockPanel heads = new DockPanel { Margin = new Thickness(38, 2, 44, 4) }; readonly Button look;
        readonly Stack<string> back = new Stack<string>(), forward = new Stack<string>(); readonly Stack<Func<bool>> undo = new Stack<Func<bool>>(); readonly Dictionary<string, RadioButton> places = new Dictionary<string, RadioButton>(StringComparer.OrdinalIgnoreCase);
        string here, pick; List<Item> all = new List<Item>(); volatile int load; bool syncing, deep, tiles, desc; string sort; FileSystemWatcher watch; readonly DispatcherTimer changed = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };

        public FilesWindow(string start)
        {
            Width = Math.Min(1040, SystemParameters.WorkArea.Width - 20); Height = Math.Min(660, SystemParameters.WorkArea.Height - 20); MinWidth = 760; MinHeight = 400; WindowStartupLocation = WindowStartupLocation.CenterScreen; Icon = Ui.Logo; Grid main; StackPanel side; Chrome.Dress(this, 200, out side, out main);
            sort = Core.Read(Registry.CurrentUser, Saved, "sort") as string ?? "Name"; desc = Core.Same(Core.Read(Registry.CurrentUser, Saved, "desc"), 1); tiles = Core.Same(Core.Read(Registry.CurrentUser, Saved, "tiles"), 1);
            var u = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); var std = new StackPanel(); side.Children.Add(Head("Places")); side.Children.Add(std); side.Children.Add(quick); side.Children.Add(drives);
            Place(std, "Home", u, "home"); Place(std, "Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "desktop"); Place(std, "Downloads", IOPath.Combine(u, "Downloads"), "download"); Place(std, "Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "doc");
            Place(std, "Pictures", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "picture"); Place(std, "Music", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "music"); Place(std, "Videos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "video"); Place(std, "OneDrive", Environment.GetEnvironmentVariable("OneDrive"), "cloud"); Place(std, "This PC", Pc, "pc");
            SideLists();

            foreach (var h in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) main.RowDefinitions.Add(new RowDefinition { Height = h });
            var top = new DockPanel { Margin = new Thickness(20, 38, 20, 8) }; main.Children.Add(top);
            top.Children.Add(Btn("back", "Back", () => Step(back, forward))); top.Children.Add(Btn("next", "Forward", () => Step(forward, back))); top.Children.Add(Btn("up", "Up", Up));
            find = Box("Search"); hint = Ui.T("Search", 14, Ui.Dim); hint.Margin = new Thickness(13, 0, 0, 0); hint.IsHitTestVisible = false; hint.VerticalAlignment = VerticalAlignment.Center; var fg = new Grid { Width = 180 }; fg.Children.Add(hint); fg.Children.Add(find); var fb = Pill(fg); DockPanel.SetDock(fb, Dock.Right); top.Children.Add(fb);
            find.TextChanged += (s, e) => { hint.Visibility = find.Text == "" ? Visibility.Visible : Visibility.Hidden; if (deep) { deep = false; Read(true); } else Fill(); };
            look = Btn(tiles ? "rows" : "grid", "Change view", Flip); look.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(look, Dock.Right); top.Children.Add(look);
            Button nf = null; nf = Btn("plus", "New", () => { var m = new ContextMenu { PlacementTarget = nf, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom }; NewItems(m); m.IsOpen = true; }); nf.Margin = new Thickness(10, 0, 6, 0); DockPanel.SetDock(nf, Dock.Right); top.Children.Add(nf);
            address = Box("Address"); address.Visibility = Visibility.Collapsed; address.LostKeyboardFocus += (s, e) => address.Visibility = Visibility.Collapsed;
            crumbScroll = new ScrollViewer { Content = crumbs, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, VerticalAlignment = VerticalAlignment.Center }; var cg = new Grid { Background = Brushes.Transparent }; cg.Children.Add(crumbScroll); cg.Children.Add(address); cg.MouseLeftButtonUp += (s, e) => EditAddress(); var cb = Pill(cg); top.Children.Add(cb);

            Grid.SetRow(heads, 1); main.Children.Add(heads); Heads();
            view = new ListBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), SelectionMode = SelectionMode.Extended, ItemContainerStyle = (Style)FindResource("FileRow"), Margin = new Thickness(4), AllowDrop = true, FocusVisualStyle = null }; AutomationProperties.SetName(view, "Files"); ScrollViewer.SetHorizontalScrollBarVisibility(view, ScrollBarVisibility.Disabled); VirtualizingStackPanel.SetIsVirtualizing(view, true); VirtualizingStackPanel.SetVirtualizationMode(view, (Environment.GetEnvironmentVariable("RX_T") ?? "").Contains("rec") ? VirtualizationMode.Recycling : VirtualizationMode.Standard);
            var f = new FrameworkElementFactory(typeof(Border)); // Rows are reused while scrolling, so a row is filled again when it gets another file.
            Action<Border> fill = b => { var it = b.DataContext as Item; if (it != null && b.Tag != it) { b.Tag = it; b.Child = Tiled ? Tile(it) : Line(it); } };
            f.AddHandler(LoadedEvent, new RoutedEventHandler((s, e) => { var b = (Border)s; if (b.Tag == null) b.DataContextChanged += (o, a) => fill(b); fill(b); })); view.ItemTemplate = new DataTemplate { VisualTree = f };
            var card = new Border { Child = view, Background = Ui.Card, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(20), Margin = new Thickness(20, 0, 20, 0) }; Grid.SetRow(card, 2); main.Children.Add(card);
            status = Ui.T("", 13, Ui.Dim); status.Margin = new Thickness(26, 9, 20, 12); Grid.SetRow(status, 3); main.Children.Add(status);

            view.MouseDoubleClick += (s, e) => { if (e.ChangedButton == MouseButton.Left && Hit(e.OriginalSource) != null) OpenSelected(); }; view.SelectionChanged += (s, e) => Count();
            view.PreviewMouseRightButtonDown += (s, e) => { var c = Hit(e.OriginalSource); if (c == null) view.UnselectAll(); else if (!c.IsSelected) { view.UnselectAll(); c.IsSelected = true; } }; view.MouseRightButtonUp += (s, e) => Menu();
            DragOut(); DropInto(view, e => { var c = Hit(e.OriginalSource); var i = c == null ? null : c.DataContext as Item; return i != null && i.Dir ? i.Path : deep || here == Pc ? null : here; });
            PreviewKeyDown += Keys; PreviewMouseDown += (s, e) => { if (e.ChangedButton == MouseButton.XButton1) Step(back, forward); else if (e.ChangedButton == MouseButton.XButton2) Step(forward, back); };
            StateChanged += (s, e) => { if (WindowState == WindowState.Minimized) Ui.Rest(1); }; Activated += (s, e) => { if (here != null) Read(false); }; changed.Tick += (s, e) => { changed.Stop(); Read(false); }; Closed += (s, e) => { if (watch != null) watch.Dispose(); };
            try { start = string.IsNullOrEmpty(start) ? null : IOPath.GetFullPath(start); } catch { start = null; } Go(start != null && Directory.Exists(start) ? start : u);
        }

        // ---- Pieces of the window
        static ListBoxItem Hit(object o) { var d = o as DependencyObject; while (d != null && !(d is ListBoxItem)) d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); return d as ListBoxItem; }
        static T Inside<T>(DependencyObject d) where T : DependencyObject { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { var c = VisualTreeHelper.GetChild(d, i); var r = c as T ?? Inside<T>(c); if (r != null) return r; } return null; }
        TextBlock Head(string t) { var h = Ui.T(t, 12, Ui.Dim, FontWeights.SemiBold); h.Margin = new Thickness(14, 12, 0, 4); return h; }
        static Border Pill(UIElement c) { return new Border { Child = c, Background = Ui.Card, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), MinHeight = 33 }; }
        static TextBox Box(string name) { var b = new TextBox { FontSize = 14, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Ui.Text, CaretBrush = Ui.Text, Padding = new Thickness(10, 5, 10, 6) }; AutomationProperties.SetName(b, name); return b; }
        Button Btn(string icon, string t, Action a) { var b = new Button { Style = (Style)FindResource("Small"), Content = Glyph.Of(icon, 18), ToolTip = t, Margin = new Thickness(0, 0, 6, 0) }; AutomationProperties.SetName(b, t); b.Click += (s, e) => a(); return b; }
        void Place(Panel to, string n, string path, string icon, Action unpin = null)
        {
            if (path == null || places.ContainsKey(path) || path != Pc && path.Length > 3 && !Directory.Exists(path)) return; var r = new RadioButton { Style = (Style)FindResource("Nav"), GroupName = "places", Content = Glyph.Row(new Border { Child = Glyph.Of(icon, 18), Margin = new Thickness(3, 1, 10, 1) }, n), ToolTip = path == Pc ? null : path }; AutomationProperties.SetName(r, n);
            r.Checked += (s, e) => { if (!syncing) Go(path); }; r.Click += (s, e) => { if (deep || find.Text != "") Go(path); }; places[path] = r; to.Children.Add(r); if (path == Pc) return; DropInto(r, e => path);
            r.MouseRightButtonUp += (s, e) => { var m = new ContextMenu(); m.Items.Add(Bars.Item("Open in new window", () => NewWindow(path))); if (unpin != null) m.Items.Add(Bars.Item("Unpin", unpin)); m.IsOpen = true; e.Handled = true; };
        }
        // Drives, and the folders pinned in Windows File Explorer. Both can be slow, so they load behind the scenes.
        void SideLists()
        {
            foreach (var p in places.Where(x => quick.Children.Contains(x.Value) || drives.Children.Contains(x.Value)).Select(x => x.Key).ToList()) places.Remove(p); quick.Children.Clear(); drives.Children.Clear();
            Icons.Run(() =>
            {
                var l = new List<string[]>(); foreach (var i in QuickAccess()) { var p = (string)Com(i, "Path"); if (l.Count < 10 && p.Length > 3 && Directory.Exists(p)) l.Add(new[] { (string)Com(i, "Name"), p }); }
                Dispatcher.BeginInvoke((Action)(() => { quick.Children.Clear(); foreach (var x in l) { var p = x[1]; if (!places.ContainsKey(p)) { if (quick.Children.Count == 0) quick.Children.Add(Head("Quick access")); Place(quick, x[0], p, "folder", () => Pin(p, false)); } } Mark(); }));
            });
            Task.Run(() => Drives()).ContinueWith(t => Dispatcher.BeginInvoke((Action)(() => { drives.Children.Clear(); drives.Children.Add(Head("Drives")); foreach (var d in t.Result) Place(drives, d.Name, d.Path, "drive"); Mark(); })));
        }
        // Talks to the Windows shell. No object means a new one.
        static object Com(object o, string name, params object[] a) { return o == null ? Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")) : o.GetType().InvokeMember(name, System.Reflection.BindingFlags.InvokeMethod | System.Reflection.BindingFlags.GetProperty, null, o, a); }
        static List<object> QuickAccess() { var items = Com(Com(Com(null, null), "NameSpace", "shell:::{679f85cb-0220-4080-b29b-5540cc05aab6}"), "Items"); int n = (int)Com(items, "Count"); return Enumerable.Range(0, n).Select(i => Com(items, "Item", i)).ToList(); }
        static List<Item> Drives() { var l = new List<Item>(); foreach (var d in DriveInfo.GetDrives()) try { if (d.IsReady) l.Add(new Item { Path = d.Name, Name = (d.VolumeLabel == "" ? "Drive" : d.VolumeLabel) + " (" + d.Name.TrimEnd('\\') + ")", Dir = true, Size = d.TotalSize, Used = 1 - (double)d.TotalFreeSpace / d.TotalSize, Note = Size(d.TotalFreeSpace) + " free of " + Size(d.TotalSize) }); } catch { } return l; }
        void Pin(string p, bool on)
        {
            Icons.Run(() =>
            {
                if (on) Com(Com(Com(Com(null, null), "NameSpace", IOPath.GetDirectoryName(p)), "ParseName", IOPath.GetFileName(p)), "InvokeVerb", "pintohome");
                else foreach (var i in QuickAccess()) if (string.Equals((string)Com(i, "Path"), p, StringComparison.OrdinalIgnoreCase)) { Com(i, "InvokeVerb", "unpinfromhome"); break; }
                System.Threading.Thread.Sleep(600); Dispatcher.BeginInvoke((Action)SideLists);
            });
        }
        void Mark() { syncing = true; foreach (var x in places) x.Value.IsChecked = string.Equals(x.Key, here, StringComparison.OrdinalIgnoreCase); syncing = false; }
        void Crumbs()
        {
            crumbs.Children.Clear(); var parts = new List<string[]>(); if (here == Pc) parts.Add(new[] { "This PC", Pc }); else for (var d = new DirectoryInfo(here); d != null; d = d.Parent) parts.Insert(0, new[] { d.Name.TrimEnd('\\'), d.FullName });
            foreach (var x in parts)
            {
                var p = x[1]; bool last = x == parts[parts.Count - 1]; if (crumbs.Children.Count > 0) { var c = Glyph.Of("next", 11, Ui.Dim); crumbs.Children.Add(c); }
                var b = new Button { Style = (Style)FindResource("Bar"), Content = x[0], Height = 29, FontSize = 14, FontWeight = last ? FontWeights.SemiBold : FontWeights.Normal, ToolTip = p == Pc ? null : p }; AutomationProperties.SetName(b, "Go to " + x[0]); b.Click += (s, e) => Go(p); if (p != Pc) DropInto(b, e => p); crumbs.Children.Add(b);
            }
            crumbScroll.ScrollToRightEnd();
        }
        void EditAddress() { address.Text = here; address.Background = Ui.Solid; address.Visibility = Visibility.Visible; address.Focus(); address.SelectAll(); }
        async void GoTyped()
        {
            var t = Environment.ExpandEnvironmentVariables(address.Text.Trim().Trim('"')); view.Focus(); if (t == "") return; if (t.Length == 2 && t[1] == ':') t += "\\"; string p = null; int kind = 0;
            await Task.Run(() => { try { p = IOPath.GetFullPath(IOPath.Combine(here == Pc ? "C:\\" : here, t)); kind = Directory.Exists(p) ? 1 : File.Exists(p) ? 2 : 0; } catch { } });
            if (kind == 1) Go(p); else if (kind == 2) Launch(p, null); else status.Text = "There\u2019s nothing at " + t + ".";
        }
        void Heads()
        {
            heads.Children.Clear(); foreach (var x in new[] { "Size", "Type", "Date", "Name" })
            {
                var n = x; var s = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = n == "Name" ? HorizontalAlignment.Left : HorizontalAlignment.Right }; s.Children.Add(new TextBlock { Text = n, FontSize = 12 }); if (sort == n) s.Children.Add(new Border { Child = Glyph.Of("up", 11, Ui.Dim), Margin = new Thickness(3, 0, 0, 0), RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(desc ? 180 : 0) });
                var b = new Button { Style = (Style)FindResource("Bar"), Foreground = Ui.Dim, Height = 24, Content = s, HorizontalContentAlignment = HorizontalAlignment.Right }; AutomationProperties.SetName(b, "Sort by " + n.ToLower()); if (n == "Name") b.HorizontalAlignment = HorizontalAlignment.Left; else { b.Width = Wide(n); DockPanel.SetDock(b, Dock.Right); }
                b.Click += (o, e) => { if (sort == n) desc = !desc; else { sort = n; desc = n == "Date" || n == "Size"; } using (var k = Registry.CurrentUser.CreateSubKey(Saved)) { k.SetValue("sort", sort); k.SetValue("desc", desc ? 1 : 0); } Heads(); Fill(); }; heads.Children.Add(b);
            }
        }
        static double Wide(string column) { return column == "Size" ? 84 : column == "Type" ? 140 : 110; }
        bool Tiled { get { return tiles && !deep && here != Pc && all.Count <= GridMax; } }
        void Flip() { tiles = !tiles; using (var k = Registry.CurrentUser.CreateSubKey(Saved)) k.SetValue("tiles", tiles ? 1 : 0); look.Content = Glyph.Of(tiles ? "rows" : "grid", 18); Fill(); if (tiles && !Tiled) status.Text = "This one shows as a list."; }

        static readonly HashSet<string> pictures = new HashSet<string> { ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp", ".mp4", ".mov", ".mkv", ".heic", ".pdf" }, ownIcon = new HashSet<string> { ".exe", ".lnk", ".ico", ".url" };
        Image Picture(Item i, double size)
        {
            var img = new Image { Width = size, Height = size }; RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality); var x = IOPath.GetExtension(i.Name).ToLowerInvariant(); bool thumb = pictures.Contains(x), own = i.Dir || thumb || ownIcon.Contains(x); int px = (int)(size * Ui.Scale);
            Icons.Into(img, px + (own ? i.Path + i.When.Ticks : "ext:" + x), i.Path, px, thumb ? 0 : 4); return img;
        }
        FrameworkElement Line(Item i)
        {
            var d = new DockPanel { Opacity = cut.Contains(i.Path) ? 0.45 : 1 }; var img = Picture(i, 24); img.Margin = new Thickness(0, 0, 12, 0); d.Children.Add(img);
            if (i.Used >= 0)
            {
                var n = Ui.T(i.Note, 13, Ui.Dim); n.Width = 190; n.TextAlignment = TextAlignment.Right; n.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(n, Dock.Right); d.Children.Add(n);
                var bar = new Grid { Width = 160, Height = 8, VerticalAlignment = VerticalAlignment.Center }; bar.Children.Add(new Border { CornerRadius = new CornerRadius(4), Background = Ui.Track, Opacity = 0.6 }); bar.Children.Add(new Border { CornerRadius = new CornerRadius(4), Background = i.Used > 0.9 ? Brushes.IndianRed : Ui.Accent, HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(8, 160 * i.Used) }); DockPanel.SetDock(bar, Dock.Right); d.Children.Add(bar);
            }
            else foreach (var c in new[] { "Size", "Type", "Date" }) { var b = Ui.T(c == "Size" ? (i.Dir ? "" : Size(i.Size)) : c == "Type" ? Kind(i) : i.When.ToString("MMM d, yyyy"), 13, Ui.Dim); b.Width = Wide(c); b.TextWrapping = TextWrapping.NoWrap; b.TextTrimming = TextTrimming.CharacterEllipsis; b.TextAlignment = TextAlignment.Right; b.Padding = new Thickness(8, 0, 0, 0); b.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(b, Dock.Right); d.Children.Add(b); }
            var name = new TextBlock { FontSize = 14, Foreground = Ui.Text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Text = i.Name, ToolTip = deep ? i.Path : null }; if (deep && i.Note != "") name.Inlines.Add(new System.Windows.Documents.Run("   " + i.Note) { Foreground = Ui.Dim, FontSize = 12 }); d.Children.Add(name); return d;
        }
        FrameworkElement Tile(Item i) { var s = new StackPanel { Width = 104, Opacity = cut.Contains(i.Path) ? 0.45 : 1, ToolTip = i.Name + (i.Dir ? "" : "\n" + Size(i.Size)) }; s.Children.Add(Picture(i, 72)); s.Children.Add(new TextBlock { Text = i.Name, FontSize = 13, Foreground = Ui.Text, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, Height = 36, Margin = new Thickness(0, 6, 0, 0) }); return s; }
        static string Size(long b) { return b < 1024 ? b + " B" : b < 1 << 20 ? (b / 1024.0).ToString("0") + " KB" : b < 1 << 30 ? (b / 1048576.0).ToString("0.0") + " MB" : (b / 1073741824.0).ToString(b < 100L << 30 ? "0.0" : "0") + " GB"; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct INFO { public IntPtr icon; public int index; public uint attr; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string type; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfoW(string p, uint attr, ref INFO i, int cb, uint flags);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int StrCmpLogicalW(string a, string b);
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> kinds = new System.Collections.Concurrent.ConcurrentDictionary<string, string>();
        static string Kind(Item i) { return i.Dir ? "Folder" : kinds.GetOrAdd(IOPath.GetExtension(i.Name).ToLowerInvariant(), x => { var n = new INFO(); SHGetFileInfoW("x" + x, 0x80, ref n, Marshal.SizeOf(typeof(INFO)), 0x410); return string.IsNullOrEmpty(n.type) ? "File" : n.type; }); }

        // ---- Moving around
        void Up() { if (deep) { Go(here); return; } if (here == Pc) return; var p = Directory.GetParent(here.Length > 3 ? here.TrimEnd('\\') : here); Go(p != null ? p.FullName : Pc); }
        void Step(Stack<string> from, Stack<string> to) { if (from.Count == 0) return; to.Push(here); here = from.Pop(); Clear(); Read(true); }
        void Go(string p) { if (here != null && !string.Equals(here, p, StringComparison.OrdinalIgnoreCase)) { back.Push(here); forward.Clear(); } here = p; Clear(); Read(true); }
        void Clear() { deep = false; all = new List<Item>(); find.Text = ""; }
        void NewWindow(string p) { Core.Open(Core.Exe, "--files \"" + (p.EndsWith("\\") ? p + "\\" : p) + "\""); }
        static Item From(FileSystemInfo f) { var d = f is DirectoryInfo; return new Item { Path = f.FullName, Name = f.Name, Dir = d, Size = d ? 0 : ((FileInfo)f).Length, When = f.LastWriteTime }; }
        static Func<FileSystemInfo, bool> Shown() { var hidden = Core.Same(Core.Read(Registry.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "Hidden"), 1); return f => (f.Attributes & FileAttributes.System) == 0 && (hidden || (f.Attributes & FileAttributes.Hidden) == 0); }
        void Read(bool fresh)
        {
            if (deep && !fresh) return; var p = here; int n = ++load; var name = p == Pc ? "This PC" : IOPath.GetFileName(p.TrimEnd('\\')); if (name == "") name = p; Title = "Files - " + name;
            if (fresh) { Icons.Turn++; Mark(); Crumbs(); Watch(); status.Text = "Opening\u2026"; view.ItemsSource = null; }
            var ok = Shown(); Task.Run(() => p == Pc ? Drives() : new DirectoryInfo(p).EnumerateFileSystemInfos().Where(ok).Select(From).ToList())
                .ContinueWith(t => Dispatcher.BeginInvoke((Action)(() =>
                {
                    if (n != load) return; if (t.IsFaulted) { all = new List<Item>(); Fill(); status.Text = t.Exception.InnerException is UnauthorizedAccessException ? "Windows doesn\u2019t let you open this folder." : "This folder couldn\u2019t be opened."; return; }
                    if (!fresh && pick == null && t.Result.Count == all.Count && t.Result.Zip(all, (a, b) => a.Path == b.Path && a.When == b.When && a.Size == b.Size && a.Note == b.Note).All(x => x)) return; all = t.Result; Fill();
                })));
        }
        // New downloads and changes made by other apps show up by themselves.
        void Watch() { if (watch != null) watch.Dispose(); watch = null; if (here == Pc) return; try { watch = new FileSystemWatcher(here); FileSystemEventHandler h = (s, e) => Dispatcher.BeginInvoke((Action)(() => { if (!changed.IsEnabled) changed.Start(); })); watch.Created += h; watch.Deleted += h; watch.Changed += h; watch.Renamed += (s, e) => h(s, e); watch.EnableRaisingEvents = true; } catch { } }
        void Fill()
        {
            var q = deep ? "" : find.Text.Trim(); var l = q == "" ? all.ToList() : all.Where(i => i.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList();
            if (here != Pc) l.Sort((a, b) => { if (a.Dir != b.Dir) return a.Dir ? -1 : 1; int c = sort == "Size" ? a.Size.CompareTo(b.Size) : sort == "Date" ? a.When.CompareTo(b.When) : sort == "Type" ? string.Compare(Kind(a), Kind(b), StringComparison.CurrentCultureIgnoreCase) : 0; if (c == 0) c = StrCmpLogicalW(a.Name, b.Name); return desc ? -c : c; });
            // Keep the selection and the place in the list when the folder only changed a little.
            var keep = pick != null ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) { pick } : new HashSet<string>(Picked.Select(i => i.Path), StringComparer.OrdinalIgnoreCase); var sv = Inside<ScrollViewer>(view); double at = sv == null || view.ItemsSource == null ? 0 : sv.VerticalOffset;
            var panel = Tiled ? typeof(WrapPanel) : typeof(VirtualizingStackPanel); if (view.ItemsPanel.VisualTree == null || view.ItemsPanel.VisualTree.Type != panel) { view.ItemsSource = null; view.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(panel)); at = 0; }
            heads.Visibility = here == Pc ? Visibility.Collapsed : Visibility.Visible; view.ItemsSource = l; Item first = null; if (keep.Count > 0) foreach (var i in l) if (keep.Contains(i.Path)) { view.SelectedItems.Add(i); first = first ?? i; }
            if (pick != null && first != null) { view.ScrollIntoView(first); pick = null; } else if (sv != null) sv.ScrollToVerticalOffset(at); Count();
        }
        void Count()
        {
            int n = view.Items.Count; var p = Picked; var end = here == Pc ? "" : deep ? " found" : ""; if (p.Count > 0) { long b = p.Where(i => !i.Dir && i.Used < 0).Sum(i => i.Size); status.Text = p.Count + " of " + n + " selected" + (b > 0 ? "  \u00b7  " + Size(b) : ""); }
            else status.Text = n == 0 ? (find.Text == "" ? "This folder is empty." : deep ? "Nothing found." : "Nothing here matches. Press Enter to look inside folders too.") : n + (n == 1 ? " item" : " items") + end + (find.Text != "" && !deep ? "  \u00b7  Press Enter to look inside folders too." : "");
        }
        // Searches this folder and everything in it. Leaving the folder stops it.
        void Search()
        {
            var q = find.Text.Trim(); if (q == "") return; if (here == Pc) { status.Text = "Open a drive or folder first, then search."; return; }
            var root = here; deep = true; int n = ++load; Icons.Turn++; all = new List<Item>(); Fill(); status.Text = "Searching\u2026"; var ok = Shown();
            Task.Run(() =>
            {
                var hits = new List<Item>(); var todo = new Queue<string>(); todo.Enqueue(root); var sw = System.Diagnostics.Stopwatch.StartNew(); int sent = 0;
                Action<bool> send = done => { var copy = hits.ToList(); sent = copy.Count; Dispatcher.BeginInvoke((Action)(() => { if (n != load) return; all = copy; Fill(); if (!done) status.Text = "Searching\u2026 " + copy.Count + " found so far"; else if (copy.Count >= 1000) status.Text = "Showing the first 1000."; })); };
                while (todo.Count > 0 && n == load && hits.Count < 1000)
                {
                    var d = todo.Dequeue(); try { foreach (var f in new DirectoryInfo(d).EnumerateFileSystemInfos()) { if (!ok(f)) continue; if (f is DirectoryInfo && (f.Attributes & FileAttributes.ReparsePoint) == 0) todo.Enqueue(f.FullName); if (f.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0) { var i = From(f); i.Note = d.Length > root.Length ? d.Substring(root.Length).TrimStart('\\') : ""; hits.Add(i); } } } catch { }
                    if (sw.ElapsedMilliseconds > 500 && hits.Count > sent) { send(false); sw.Restart(); }
                }
                send(true);
            });
        }

        // ---- Drag and drop. Same rules as Windows: the same drive moves, another drive copies, Ctrl copies, Shift moves.
        void DragOut()
        {
            Point from = new Point(); ListBoxItem grabbed = null, single = null;
            view.PreviewMouseLeftButtonDown += (s, e) => { grabbed = Hit(e.OriginalSource); from = e.GetPosition(view); single = null; if (grabbed != null && grabbed.IsSelected && Picked.Count > 1 && Keyboard.Modifiers == ModifierKeys.None && e.ClickCount == 1) { single = grabbed; e.Handled = true; } }; // keep the whole selection while it is dragged
            view.PreviewMouseLeftButtonUp += (s, e) => { if (single != null) { view.UnselectAll(); single.IsSelected = true; single.Focus(); } grabbed = single = null; };
            view.PreviewMouseMove += (s, e) =>
            {
                if (grabbed == null || e.LeftButton != MouseButtonState.Pressed || here == Pc) return; var d = e.GetPosition(view) - from; if (Math.Abs(d.X) < 6 && Math.Abs(d.Y) < 6) return;
                if (!grabbed.IsSelected) grabbed.IsSelected = true; grabbed = single = null; var p = Picked; if (p.Count == 0) return; var o = new DataObject(); o.SetFileDropList(Names(p)); try { DragDrop.DoDragDrop(view, o, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link); } catch { } Read(false);
            };
        }
        void DropInto(FrameworkElement el, Func<DragEventArgs, string> target)
        {
            el.AllowDrop = true; Func<DragEventArgs, DragDropEffects> kind = e =>
            {
                var to = target(e); var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (to == null || f == null || f.Length == 0 || f.Any(p => string.Equals(p, to, StringComparison.OrdinalIgnoreCase))) return DragDropEffects.None;
                var want = (e.KeyStates & DragDropKeyStates.ControlKey) != 0 ? DragDropEffects.Copy : (e.KeyStates & DragDropKeyStates.ShiftKey) != 0 || string.Equals(IOPath.GetPathRoot(f[0]), IOPath.GetPathRoot(to), StringComparison.OrdinalIgnoreCase) ? DragDropEffects.Move : DragDropEffects.Copy;
                if (want == DragDropEffects.Move && f.All(p => string.Equals(IOPath.GetDirectoryName(p), to.Length > 3 ? to.TrimEnd('\\') : to, StringComparison.OrdinalIgnoreCase))) return DragDropEffects.None; return (e.AllowedEffects & want) != 0 ? want : e.AllowedEffects & DragDropEffects.Copy;
            };
            el.DragOver += (s, e) => { e.Effects = kind(e); e.Handled = true; };
            // The app that is being dragged from waits for this to return, so the real work starts right after. We do the moving, so it is told "copy" and never deletes anything itself.
            el.Drop += (s, e) => { var k = kind(e); var to = target(e); var f = e.Data.GetData(DataFormats.FileDrop) as string[]; e.Effects = k == DragDropEffects.None ? k : DragDropEffects.Copy; e.Handled = true; if (k != DragDropEffects.None) Dispatcher.BeginInvoke((Action)(() => Send(f.ToList(), to, k == DragDropEffects.Move))); };
        }

        // ---- What you can do with files
        static StringCollection Names(List<Item> p) { var l = new StringCollection(); l.AddRange(p.Select(i => i.Path).ToArray()); return l; }
        List<Item> Picked { get { return view.SelectedItems.Cast<Item>().ToList(); } }
        void OpenSelected() { var p = Picked; if (p.Count == 1 && p[0].Dir) { Go(p[0].Path); return; } foreach (var i in p.Take(10)) if (!i.Dir) Launch(i.Path, null); }
        void Launch(string path, string args) { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path, args ?? "") { UseShellExecute = true, WorkingDirectory = here == Pc ? "" : here }); } catch (Exception e) { status.Text = "Couldn\u2019t open " + IOPath.GetFileName(path) + ": " + e.Message; } }

        void Keys(object s, KeyEventArgs e)
        {
            var m = Keyboard.Modifiers; bool c = m == ModifierKeys.Control, cs = m == (ModifierKeys.Control | ModifierKeys.Shift), alt = m == ModifierKeys.Alt, none = m == ModifierKeys.None; var k = e.Key == Key.System ? e.SystemKey : e.Key; e.Handled = true;
            if (address.IsKeyboardFocused) { if (k == Key.Enter) GoTyped(); else if (k == Key.Escape) view.Focus(); else e.Handled = false; return; }
            if (c && k == Key.F) { find.Focus(); find.SelectAll(); } else if (c && k == Key.L || alt && k == Key.D || none && k == Key.F4) EditAddress(); else if (none && k == Key.F5) Read(true); else if (c && k == Key.N) NewWindow(here); else if (c && k == Key.W) Close(); else if (cs && k == Key.N) NewFolder();
            else if (alt && k == Key.Left) Step(back, forward); else if (alt && k == Key.Right) Step(forward, back); else if (alt && k == Key.Up) Up();
            else if (find.IsKeyboardFocused) { if (k == Key.Enter) Search(); else if (k == Key.Escape) { find.Text = ""; view.Focus(); } else if (k == Key.Down && view.Items.Count > 0) { view.SelectedIndex = 0; view.UpdateLayout(); var i = view.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem; if (i != null) i.Focus(); } else e.Handled = false; }
            else if (none && k == Key.Enter) OpenSelected(); else if (alt && k == Key.Enter) Properties(); else if (none && k == Key.Back) Step(back, forward); else if (none && k == Key.Delete) Delete(false); else if (m == ModifierKeys.Shift && k == Key.Delete) Delete(true); else if (none && k == Key.F2) Rename();
            else if (c && k == Key.C) Copy(false); else if (c && k == Key.X) Copy(true); else if (c && k == Key.V) Paste(here); else if (cs && k == Key.C) CopyPath(); else if (c && k == Key.Z) Undo(); else e.Handled = false;
        }
        void NewItems(ContextMenu m) { m.Items.Add(Bars.Item("New folder", NewFolder)); m.Items.Add(Bars.Item("New text file", NewText)); m.Items.Add(Bars.Item("New window", () => NewWindow(here))); }
        void Menu()
        {
            var m = new ContextMenu(); var p = Picked; int n = p.Count; Action<string, Action> add = (t, a) => m.Items.Add(Bars.Item(t, a)); Action line = () => m.Items.Add(new Separator()); bool pc = here == Pc, files = false; try { files = Clipboard.ContainsFileDropList(); } catch { }
            if (n > 0)
            {
                var i = p[0]; add("Open", OpenSelected); if (n == 1 && i.Dir) add("Open in new window", () => NewWindow(i.Path)); if (n == 1 && !i.Dir) add("Open with\u2026", () => Core.Open("rundll32.exe", "shell32.dll,OpenAs_RunDLL " + i.Path)); if (n == 1 && deep) add("Show in its folder", () => { pick = i.Path; Go(IOPath.GetDirectoryName(i.Path)); }); line();
                if (!pc) { add("Cut", () => Copy(true)); add("Copy", () => Copy(false)); } add("Copy as path", CopyPath); if (n == 1 && i.Dir && files) add("Paste into this folder", () => Paste(i.Path));
                if (!pc) { line(); if (n == 1) add("Rename", Rename); add("Move to Recycle Bin", () => Delete(false)); if (n == 1 && IOPath.GetExtension(i.Name).Equals(".zip", StringComparison.OrdinalIgnoreCase)) add("Extract here", () => Extract(i.Path)); if (!deep) add("Compress to ZIP", Compress); }
                line(); if (n == 1 && i.Dir && !pc) add("Pin to sidebar", () => { Pin(i.Path, true); status.Text = "Pinned " + i.Name + ". It\u2019s in Quick access in Windows too."; }); add("Properties", Properties); add("More options\u2026", Native32);
            }
            else if (!pc)
            {
                if (files) add("Paste", () => Paste(here)); if (undo.Count > 0) add("Undo", Undo); if (m.Items.Count > 0) line(); NewItems(m); line(); add("Select all", view.SelectAll); add("Open in Terminal", Terminal); add("Open in Windows File Explorer", () => Core.Open("explorer.exe", "\"" + here + "\"")); add("Properties", Properties);
            }
            else return; m.IsOpen = true;
        }
        void Terminal() { bool wt = File.Exists(IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft\\WindowsApps\\wt.exe")); Launch(wt ? "wt.exe" : "powershell.exe", wt ? "-d ." : null); }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool SHObjectProperties(IntPtr h, uint what, string path, string page);
        void Properties() { var p = Picked; if (p.Count == 0 && here == Pc) return; SHObjectProperties(new WindowInteropHelper(this).Handle, 2, p.Count > 0 ? p[0].Path : here, null); }
        void CopyPath() { var p = Picked; try { Clipboard.SetText(p.Count == 0 ? here : string.Join("\r\n", p.Select(i => "\"" + i.Path + "\""))); status.Text = "Path copied."; } catch { status.Text = "Another app is using the clipboard. Try again."; } }
        readonly HashSet<string> cut = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Copy(bool move)
        {
            var p = Picked; if (p.Count == 0 || here == Pc) return; var d = new DataObject(); d.SetFileDropList(Names(p)); d.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(move ? 2 : 5))); try { Clipboard.SetDataObject(d, true); } catch { status.Text = "Another app is using the clipboard. Try again."; return; }
            cut.Clear(); if (move) foreach (var i in p) cut.Add(i.Path); Fill(); status.Text = p.Count + (move ? " ready to move." : " copied.") + " Paste it where you want it.";
        }
        void Paste(string to)
        {
            if (to == Pc || deep && to == here) return; try
            {
                if (!Clipboard.ContainsFileDropList()) return; var l = Clipboard.GetFileDropList().Cast<string>().ToList(); var fx = Clipboard.GetData("Preferred DropEffect") as MemoryStream; bool move = fx != null && (fx.ReadByte() & 2) != 0;
                if (Send(l, to, move) && move) { Clipboard.Clear(); cut.Clear(); Fill(); }
            }
            catch (ExternalException) { status.Text = "Another app is using the clipboard. Try again."; }
        }
        bool Send(List<string> l, string to, bool move)
        {
            bool same = l.All(p => string.Equals(IOPath.GetDirectoryName(p), to.Length > 3 ? to.TrimEnd('\\') : to, StringComparison.OrdinalIgnoreCase)); if (move && same) return false;
            // Undo is only offered when nothing in the new place could have been replaced or merged.
            var pairs = l.Select(p => new[] { p, IOPath.Combine(to, IOPath.GetFileName(p.TrimEnd('\\'))) }).ToList(); bool clean = pairs.All(p => !Exists(p[1])); if (!Shell(move ? 1 : 2, l, to, 0x40 | 0x200 | (same ? 8 : 0))) return false;
            if (move && clean) undo.Push(() => { foreach (var g in pairs.GroupBy(p => IOPath.GetDirectoryName(p[0]))) { if (g.Any(p => Exists(p[0]) || !Exists(p[1])) || !Shell(1, g.Select(p => p[1]).ToList(), g.Key, 0x40 | 0x200)) return false; } return true; });
            status.Text = (move ? "Moved " : "Copied ") + (l.Count == 1 ? IOPath.GetFileName(l[0]) : l.Count + " items") + "." + (move && clean ? " Ctrl+Z undoes it." : ""); return true;
        }
        static bool Exists(string p) { return File.Exists(p) || Directory.Exists(p); }
        void Undo() { if (undo.Count == 0) { status.Text = "Nothing to undo."; return; } bool ok = undo.Pop()(); status.Text = ok ? "Undone." : "That can\u2019t be undone any more. Something changed since."; }
        void Delete(bool forever) { var p = Picked; if (p.Count > 0 && here != Pc && Shell(3, p.Select(i => i.Path).ToList(), null, forever ? 0 : 0x40 | 0x4000)) { if (deep) { var gone = new HashSet<string>(p.Select(i => i.Path)); all = all.Where(i => !gone.Contains(i.Path)).ToList(); Fill(); } status.Text = (p.Count == 1 ? p[0].Name : p.Count + " items") + (forever ? " deleted." : " moved to the Recycle Bin."); } }
        void NewFolder() { Make("New folder", "New folder", p => Directory.CreateDirectory(p)); }
        void NewText() { Make("New text file", "New file.txt", p => { using (new FileStream(p, FileMode.CreateNew)) { } }); }
        void Make(string title, string name, Action<string> make) { if (here == Pc || deep) { status.Text = "Open a folder first."; return; } var n = Ask(title, IOPath.GetFileName(Free(IOPath.Combine(here, name)))); if (n == null) return; var p = IOPath.Combine(here, n); if (Exists(p)) { status.Text = "There is already something called " + n + "."; return; } try { make(p); pick = p; Read(false); } catch { status.Text = "That couldn\u2019t be made here."; } }
        void Rename()
        {
            var p = Picked; if (p.Count != 1 || here == Pc) return; var n = Ask("Rename", p[0].Name); if (n == null || n == p[0].Name) return; string old = p[0].Path, now = IOPath.Combine(IOPath.GetDirectoryName(old), n);
            pick = now; if (!Shell(4, new List<string> { old }, now, 0x40)) { pick = null; return; } if (deep) Search(); undo.Push(() => !Exists(old) && Exists(now) && Shell(4, new List<string> { now }, old, 0x40)); status.Text = "Renamed. Ctrl+Z undoes it.";
        }
        // "Name (2)" when the name is taken.
        static string Free(string p) { if (!Exists(p)) return p; string d = IOPath.GetDirectoryName(p), n = IOPath.GetFileNameWithoutExtension(p), x = IOPath.GetExtension(p); for (int i = 2; ; i++) { var t = IOPath.Combine(d, n + " (" + i + ")" + x); if (!Exists(t)) return t; } }

        async void Compress()
        {
            var p = Picked.Select(i => i.Path).ToList(); if (p.Count == 0) return; var to = Free(IOPath.Combine(here, (p.Count == 1 ? (Directory.Exists(p[0]) ? IOPath.GetFileName(p[0]) : IOPath.GetFileNameWithoutExtension(p[0])) : "Archive") + ".zip")); string bad = null; status.Text = "Compressing\u2026 You can keep working.";
            await Task.Run(() => { try { using (var z = ZipFile.Open(to, ZipArchiveMode.Create)) foreach (var x in p) Pack(z, x, IOPath.GetFileName(x)); } catch (Exception e) { bad = e.Message; try { File.Delete(to); } catch { } } });
            if (bad == null) { pick = IOPath.GetDirectoryName(to).Equals(here.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) ? to : null; Read(false); } status.Text = bad == null ? "Made " + IOPath.GetFileName(to) + "." : "Couldn\u2019t compress that: " + bad;
        }
        static void Pack(ZipArchive z, string path, string name)
        {
            if (!Directory.Exists(path)) { z.CreateEntryFromFile(path, name); return; } if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return;
            var inside = Directory.GetFileSystemEntries(path); if (inside.Length == 0) z.CreateEntry(name + "/"); foreach (var x in inside) Pack(z, x, name + "/" + IOPath.GetFileName(x));
        }
        async void Extract(string zip)
        {
            var to = Free(IOPath.Combine(IOPath.GetDirectoryName(zip), IOPath.GetFileNameWithoutExtension(zip))); string bad = null; status.Text = "Extracting\u2026 You can keep working."; await Task.Run(() => { try { ZipFile.ExtractToDirectory(zip, to); } catch (Exception e) { bad = e.Message; } });
            Read(false); status.Text = bad == null ? "Extracted to " + IOPath.GetFileName(to) + "." : "Couldn\u2019t extract all of it: " + bad;
        }

        // ---- The full Windows menu for the picked files: Send to, Share, Scan, and whatever your other apps add.
        [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellFolder { void ParseDisplayName(); void EnumObjects(); void BindToObject(); void BindToStorage(); void CompareIDs(); void CreateViewObject(); void GetAttributesOf(); [PreserveSig] int GetUIObjectOf(IntPtr h, uint n, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] items, ref Guid id, IntPtr zero, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
        [ComImport, Guid("000214E4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IContextMenu { [PreserveSig] int QueryContextMenu(IntPtr menu, uint at, uint first, uint last, uint flags); [PreserveSig] int InvokeCommand(ref INVOKE i); [PreserveSig] int GetCommandString(IntPtr id, uint what, IntPtr zero, IntPtr text, uint size); }
        [ComImport, Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IContextMenu3 { void Query(); void Invoke(); void Text(); [PreserveSig] int HandleMenuMsg(uint m, IntPtr w, IntPtr l); [PreserveSig] int HandleMenuMsg2(uint m, IntPtr w, IntPtr l, out IntPtr r); }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct INVOKE { public int size; public uint mask; public IntPtr hwnd, verb; [MarshalAs(UnmanagedType.LPStr)] public string args, dir; public int show; public uint hot; public IntPtr icon; [MarshalAs(UnmanagedType.LPStr)] public string title; public IntPtr verbW; [MarshalAs(UnmanagedType.LPWStr)] public string argsW, dirW, titleW; public int x, y; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHParseDisplayName(string p, IntPtr ctx, out IntPtr pidl, uint a, IntPtr b);
        [DllImport("shell32.dll")] static extern int SHBindToParent(IntPtr pidl, ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object folder, out IntPtr last);
        [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu(); [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr m); [DllImport("user32.dll")] static extern int TrackPopupMenuEx(IntPtr m, uint f, int x, int y, IntPtr h, IntPtr z);
        void Native32()
        {
            var p = Picked; if (p.Count == 0) return; var dir = IOPath.GetDirectoryName(p[0].Path); p = p.Where(i => IOPath.GetDirectoryName(i.Path) == dir).ToList(); var full = new List<IntPtr>(); var last = new List<IntPtr>(); object folder = null, o = null; var h = new WindowInteropHelper(this).Handle; var menu = IntPtr.Zero; HwndSourceHook hook = null; string after = null;
            try
            {
                var fid = typeof(IShellFolder).GUID; foreach (var i in p) { IntPtr a, b; if (SHParseDisplayName(i.Path, IntPtr.Zero, out a, 0, IntPtr.Zero) != 0) continue; full.Add(a); if (SHBindToParent(a, ref fid, out folder, out b) == 0) last.Add(b); }
                var id = typeof(IContextMenu).GUID; if (last.Count == 0 || ((IShellFolder)folder).GetUIObjectOf(h, (uint)last.Count, last.ToArray(), ref id, IntPtr.Zero, out o) != 0) { status.Text = "Windows has no menu for this."; return; }
                var cm = (IContextMenu)o; var cm3 = o as IContextMenu3; menu = CreatePopupMenu(); cm.QueryContextMenu(menu, 0, 1, 0x7FFF, 0x14u | (Keyboard.Modifiers == ModifierKeys.Shift ? 0x100u : 0u));
                hook = (IntPtr w, int m, IntPtr wp, IntPtr lp, ref bool done) => { if (cm3 != null && (m == 0x117 || m == 0x2B || m == 0x2C || m == 0x120)) { IntPtr r; if (cm3.HandleMenuMsg2((uint)m, wp, lp, out r) == 0) { done = true; return r; } } return IntPtr.Zero; }; HwndSource.FromHwnd(h).AddHook(hook);
                Native.POINT at; Native.GetCursorPos(out at); int c = TrackPopupMenuEx(menu, 0x100, at.X, at.Y, h, IntPtr.Zero); if (c <= 0) return;
                var text = Marshal.AllocHGlobal(512); try { Marshal.WriteInt16(text, 0); if (cm.GetCommandString((IntPtr)(c - 1), 4, IntPtr.Zero, text, 256) == 0) after = Marshal.PtrToStringUni(text); } finally { Marshal.FreeHGlobal(text); }
                if (after == "rename") return; var v = new INVOKE { mask = 0x4000 | 0x20000000, hwnd = h, verb = (IntPtr)(c - 1), verbW = (IntPtr)(c - 1), dirW = dir, show = 1, x = at.X, y = at.Y }; v.size = Marshal.SizeOf(typeof(INVOKE)); cm.InvokeCommand(ref v);
            }
            catch (Exception e) { status.Text = "The Windows menu couldn\u2019t open: " + e.Message; }
            finally { if (hook != null) HwndSource.FromHwnd(h).RemoveHook(hook); if (menu != IntPtr.Zero) DestroyMenu(menu); foreach (var a in full) Marshal.FreeCoTaskMem(a); if (o != null) Marshal.ReleaseComObject(o); Read(false); }
            if (after == "rename") Rename();
        }

        string Ask(string title, string value)
        {
            var w = new Window { Owner = this, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Background = Brushes.Transparent, SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, FontFamily = FontFamily }; string r = null; var s = new StackPanel { Width = 320 }; s.Children.Add(Ui.T(title, 18, null, FontWeights.SemiBold));
            var b = new TextBox { Text = value, FontSize = 14, Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 12, 0, 6), Background = Ui.Card, Foreground = Ui.Text, CaretBrush = Ui.Text, BorderBrush = Ui.Track }; s.Children.Add(b); var err = Ui.T("", 13, Ui.Dim); s.Children.Add(err); var f = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
            var no = new Button { Style = (Style)FindResource("Small"), Content = "Cancel", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) }; var ok = new Button { Style = (Style)FindResource("Small"), Content = title == "Rename" ? "Rename" : "Create", IsDefault = true }; ok.Click += (o, e) => { var t = b.Text.Trim().TrimEnd('.'); if (t == "" || t.IndexOfAny(IOPath.GetInvalidFileNameChars()) >= 0) { err.Text = "Names can\u2019t be empty or use \\ / : * ? \" < > |"; return; } r = t; w.Close(); }; f.Children.Add(no); f.Children.Add(ok); s.Children.Add(f);
            w.Content = new Border { Child = s, Background = Ui.Bg, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(24), Padding = new Thickness(24) }; w.Loaded += (o, e) => { b.Focus(); int dot = title == "New folder" || title == "Rename" && Directory.Exists(IOPath.Combine(here, value)) ? -1 : value.LastIndexOf('.'); b.Select(0, dot > 0 ? dot : value.Length); }; w.ShowDialog(); return r;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct OP { public IntPtr hwnd; public uint func; public string from, to; public ushort flags; [MarshalAs(UnmanagedType.Bool)] public bool aborted; public IntPtr map; public string title; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperationW(ref OP o);
        bool Shell(int func, List<string> from, string to, int flags)
        {
            if (IntPtr.Size != 8) return false; var o = new OP { hwnd = new WindowInteropHelper(this).Handle, func = (uint)func, from = string.Join("\0", from) + "\0\0", to = to == null ? null : to + "\0\0", flags = (ushort)flags };
            int r = SHFileOperationW(ref o); Read(false); if (r != 0 && !o.aborted) status.Text = "Windows couldn\u2019t finish that. Nothing was forced."; return r == 0 && !o.aborted;
        }
    }

    // Shared frame: Windows buttons on the right, glass sidebar on the left.
    public static class Chrome
    {
        public static void Dress(Window w, double sideWidth, out StackPanel side, out Grid main)
        {
            w.WindowStyle = WindowStyle.None; w.Background = Ui.Bg; w.FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI, Inter"); w.UseLayoutRounding = true;
            System.Windows.Shell.WindowChrome.SetWindowChrome(w, new System.Windows.Shell.WindowChrome { CaptionHeight = 32, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(0) }); w.SourceInitialized += (s, e) => Native.RoundCorners(new WindowInteropHelper(w).Handle);
            var root = new Grid(); root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(sideWidth) }); root.ColumnDefinitions.Add(new ColumnDefinition()); side = new StackPanel(); root.Children.Add(new Border { Background = Ui.Side, Padding = new Thickness(10, 26, 10, 10), Child = new ScrollViewer { Content = side, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } });
            main = new Grid(); Grid.SetColumn(main, 1); root.Children.Add(main); var c = Caps(w, root); Grid.SetColumn(c, 1); root.Children.Add(c); w.Content = root;
        }
        public static StackPanel Caps(Window w, FrameworkElement root)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 6, 0) };
            Func<string, string, Action, Button> cap = (g, n, a) => { var b = new Button { Style = (Style)Application.Current.FindResource("Win"), ToolTip = n, Content = Glyph.Of(g, 19, null, 1.7) }; AutomationProperties.SetName(b, n); System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(b, true); b.Click += (s, e) => a(); p.Children.Add(b); return b; };
            cap("min", "Minimise", () => w.WindowState = WindowState.Minimized); cap("max", "Maximise", () => w.WindowState = w.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized); cap("close", "Close", w.Close).Tag = "close";
            w.StateChanged += (s, e) => { bool big = w.WindowState == WindowState.Maximized; root.Margin = new Thickness(big ? 7 : 0); }; return p;
        }
    }
}
