using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Remixer
{
    // A simple glass file browser. Copying, renaming and deleting all go through Windows itself, so the Recycle Bin and its warnings work as usual.
    public class FilesWindow : Window
    {
        class Item { public string Path, Name; public bool Dir; public long Size; public DateTime When; }
        readonly ListBox view; readonly TextBlock where, status; readonly TextBox find; readonly Stack<string> back = new Stack<string>(), forward = new Stack<string>(); string here; List<Item> all = new List<Item>(); int load;
        readonly Dictionary<string, RadioButton> places = new Dictionary<string, RadioButton>(StringComparer.OrdinalIgnoreCase); bool syncing;

        static readonly Dictionary<string, string> glyph = new Dictionary<string, string> { { "Home", "home" }, { "Desktop", "desktop" }, { "Downloads", "download" }, { "Documents", "doc" }, { "Pictures", "picture" }, { "Music", "music" }, { "Videos", "video" } };
        public FilesWindow(string start)
        {
            Width = 960; Height = 620; MinWidth = 640; MinHeight = 400; WindowStartupLocation = WindowStartupLocation.CenterScreen; Icon = Ui.Logo; Grid main; StackPanel side; Chrome.Dress(this, 200, out side, out main);
            var u = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); side.Children.Add(Head("Places"));
            Place("Home", u); Place("Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)); Place("Downloads", System.IO.Path.Combine(u, "Downloads")); Place("Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)); Place("Pictures", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)); Place("Music", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)); Place("Videos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos));
            side.Children.Add(Head("Drives")); foreach (var d in DriveInfo.GetDrives()) try { if (d.IsReady) Place((d.VolumeLabel == "" ? "Drive" : d.VolumeLabel) + " (" + d.Name.TrimEnd('\\') + ")", d.Name); } catch { }
            foreach (var p in places.Values) { side.Children.Add(p); } Reorder(side);

            foreach (var h in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) main.RowDefinitions.Add(new RowDefinition { Height = h });
            var top = new DockPanel { Margin = new Thickness(20, 38, 20, 8) }; main.Children.Add(top);
            top.Children.Add(Btn("back", "Back", () => Step(back, forward))); top.Children.Add(Btn("next", "Forward", () => Step(forward, back))); top.Children.Add(Btn("up", "Up", () => { var p = Directory.GetParent(here); if (p != null) Go(p.FullName); }));
            find = new TextBox { Width = 170, FontSize = 14, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Ui.Text, CaretBrush = Ui.Text, Padding = new Thickness(10, 5, 10, 6) }; AutomationProperties.SetName(find, "Filter this folder"); var hint = Ui.T("Filter this folder", 14, Ui.Dim); hint.Margin = new Thickness(13, 0, 0, 0); hint.IsHitTestVisible = false; hint.VerticalAlignment = VerticalAlignment.Center;
            var fg = new Grid(); fg.Children.Add(hint); fg.Children.Add(find); var fb = new Border { Child = fg, Background = Ui.Card, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16) }; DockPanel.SetDock(fb, Dock.Right); top.Children.Add(fb); find.TextChanged += (s, e) => { hint.Visibility = find.Text == "" ? Visibility.Visible : Visibility.Hidden; Fill(); };
            var nf = Btn("plus", "New folder", NewFolder); nf.Margin = new Thickness(10, 0, 8, 0); DockPanel.SetDock(nf, Dock.Right); top.Children.Add(nf);
            where = new TextBlock { FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Ui.Text, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) }; top.Children.Add(where);
            view = new ListBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), SelectionMode = SelectionMode.Extended, ItemContainerStyle = (Style)FindResource("FileRow"), Margin = new Thickness(4) }; ScrollViewer.SetHorizontalScrollBarVisibility(view, ScrollBarVisibility.Disabled); VirtualizingStackPanel.SetIsVirtualizing(view, true); VirtualizingStackPanel.SetVirtualizationMode(view, VirtualizationMode.Standard);
            var f = new FrameworkElementFactory(typeof(Border)); f.AddHandler(LoadedEvent, new RoutedEventHandler((s, e) => { var b = (Border)s; var it = b.DataContext as Item; if (it != null) b.Child = Line(it); })); view.ItemTemplate = new DataTemplate { VisualTree = f };
            var card = new Border { Child = view, Background = Ui.Card, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(20), Margin = new Thickness(20, 4, 20, 0) }; Grid.SetRow(card, 2); main.Children.Add(card);
            status = Ui.T("", 13, Ui.Dim); status.Margin = new Thickness(26, 9, 20, 12); Grid.SetRow(status, 3); main.Children.Add(status);
            view.MouseDoubleClick += (s, e) => { if (Hit(e.OriginalSource) != null) OpenSelected(); }; view.PreviewMouseRightButtonDown += (s, e) => { var c = Hit(e.OriginalSource); if (c == null) view.UnselectAll(); else if (!c.IsSelected) { view.UnselectAll(); c.IsSelected = true; } }; view.MouseRightButtonUp += (s, e) => Menu();
            PreviewKeyDown += Keys; Deactivated += (s, e) => Ui.Rest(3); Activated += (s, e) => { if (here != null) Read(false); };
            Go(start != null && Directory.Exists(start) ? start : u);
        }
        static ListBoxItem Hit(object o) { var d = o as DependencyObject; while (d != null && !(d is ListBoxItem)) d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); return d as ListBoxItem; }
        TextBlock Head(string t) { var h = Ui.T(t, 12, Ui.Dim, FontWeights.SemiBold); h.Margin = new Thickness(14, 12, 0, 4); return h; }
        void Place(string n, string path) { if (string.IsNullOrEmpty(path) || !Directory.Exists(path) || places.ContainsKey(path)) return; var r = new RadioButton { Style = (Style)FindResource("Nav"), GroupName = "places", Content = Glyph.Row(new Border { Child = Glyph.Of(glyph.ContainsKey(n) ? glyph[n] : "drive", 18), Margin = new Thickness(3, 1, 10, 1) }, n) }; AutomationProperties.SetName(r, n); r.Checked += (s, e) => { if (!syncing) Go(path); }; places[path] = r; }
        // Folders go under "Places", drives under "Drives".
        void Reorder(StackPanel side) { var heads = side.Children.OfType<TextBlock>().ToList(); var drives = places.Where(p => p.Key.Length <= 3).Select(p => p.Value).ToList(); var rest = places.Values.Except(drives).ToList(); side.Children.Clear(); side.Children.Add(heads[0]); rest.ForEach(r => side.Children.Add(r)); side.Children.Add(heads[1]); drives.ForEach(r => side.Children.Add(r)); }
        Button Btn(string icon, string t, Action a) { var b = new Button { Style = (Style)FindResource("Small"), Content = Glyph.Of(icon, 18), ToolTip = t, Margin = new Thickness(0, 0, 6, 0) }; AutomationProperties.SetName(b, t); b.Click += (s, e) => a(); return b; }
        FrameworkElement Line(Item i)
        {
            var d = new DockPanel(); var img = new Image { Width = 24, Height = 24, Margin = new Thickness(0, 0, 12, 0) }; RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality); var x = System.IO.Path.GetExtension(i.Name).ToLowerInvariant(); bool own = i.Dir || new[] { ".exe", ".lnk", ".ico", ".url", ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp", ".mp4" }.Contains(x);
            Icons.Into(img, own ? i.Path + i.When.Ticks : "ext:" + x, i.Path, 48, i.Dir || x == ".exe" || x == ".lnk" ? 4 : 0); d.Children.Add(img);
            foreach (var t in new[] { i.Dir ? "" : Size(i.Size), i.When.ToString("MMM d, yyyy") }) { var b = Ui.T(t, 13, Ui.Dim); b.Width = 100; b.TextAlignment = TextAlignment.Right; b.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(b, Dock.Right); d.Children.Add(b); }
            d.Children.Add(new TextBlock { Text = i.Name, FontSize = 14, Foreground = Ui.Text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }); return d;
        }
        static string Size(long b) { return b < 1024 ? b + " B" : b < 1 << 20 ? (b / 1024.0).ToString("0") + " KB" : b < 1 << 30 ? (b / 1048576.0).ToString("0.0") + " MB" : (b / 1073741824.0).ToString("0.00") + " GB"; }

        void Step(Stack<string> from, Stack<string> to) { if (from.Count == 0) return; to.Push(here); here = from.Pop(); find.Text = ""; Read(true); }
        void Go(string p) { if (here != null && !string.Equals(here, p, StringComparison.OrdinalIgnoreCase)) { back.Push(here); forward.Clear(); } here = p; find.Text = ""; Read(true); }
        void Read(bool fresh)
        {
            var p = here; int n = ++load; var name = System.IO.Path.GetFileName(p.TrimEnd('\\')); if (name == "") name = p; where.Text = name; where.ToolTip = p; Title = "Files - " + name; syncing = true; foreach (var x in places) x.Value.IsChecked = string.Equals(x.Key, p, StringComparison.OrdinalIgnoreCase); syncing = false; if (fresh) { status.Text = "Opening\u2026"; view.ItemsSource = null; }
            var hiddenOk = Core.Same(Core.Read(Microsoft.Win32.Registry.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "Hidden"), 1);
            Task.Run(() => new DirectoryInfo(p).EnumerateFileSystemInfos().Where(f => (f.Attributes & FileAttributes.System) == 0 && (hiddenOk || (f.Attributes & FileAttributes.Hidden) == 0)).Select(f => { var d = f is DirectoryInfo; return new Item { Path = f.FullName, Name = f.Name, Dir = d, Size = d ? 0 : ((FileInfo)f).Length, When = f.LastWriteTime }; }).OrderByDescending(i => i.Dir).ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList())
                .ContinueWith(t => Dispatcher.BeginInvoke((Action)(() =>
                {
                    if (n != load) return; if (t.IsFaulted) { all = new List<Item>(); Fill(); status.Text = t.Exception.InnerException is UnauthorizedAccessException ? "Windows doesn\u2019t let you open this folder." : "This folder couldn\u2019t be opened."; return; }
                    if (!fresh && t.Result.Count == all.Count && t.Result.Zip(all, (a, b) => a.Path == b.Path && a.When == b.When).All(x => x)) return; all = t.Result; Fill();
                })));
        }
        void Fill() { var q = find.Text.Trim(); var l = q == "" ? all : all.Where(i => i.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList(); view.ItemsSource = l; status.Text = l.Count == 0 ? (q == "" ? "This folder is empty." : "Nothing here matches.") : l.Count + (l.Count == 1 ? " item" : " items"); }
        List<Item> Picked { get { return view.SelectedItems.Cast<Item>().ToList(); } }
        void OpenSelected() { var p = Picked; if (p.Count == 1 && p[0].Dir) { Go(p[0].Path); return; } foreach (var i in p.Take(10)) if (!i.Dir) try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(i.Path) { UseShellExecute = true, WorkingDirectory = here }); } catch (Exception e) { status.Text = "Couldn\u2019t open " + i.Name + ": " + e.Message; } }

        void Keys(object s, KeyEventArgs e)
        {
            var c = Keyboard.Modifiers == ModifierKeys.Control; bool typing = find.IsKeyboardFocused; e.Handled = true;
            if (c && e.Key == Key.F) find.Focus(); else if (e.Key == Key.F5) Read(true); else if (typing) { e.Handled = false; if (e.Key == Key.Escape) find.Text = ""; }
            else if (e.Key == Key.Enter) OpenSelected(); else if (e.Key == Key.Back) Step(back, forward); else if (e.Key == Key.Delete) Delete(); else if (e.Key == Key.F2) Rename(); else if (c && e.Key == Key.C) Copy(false); else if (c && e.Key == Key.X) Copy(true); else if (c && e.Key == Key.V) Paste(); else e.Handled = false;
        }
        void Menu()
        {
            var m = new ContextMenu(); int n = Picked.Count;
            if (n > 0) { m.Items.Add(Bars.Item("Open", OpenSelected)); m.Items.Add(Bars.Item("Copy", () => Copy(false))); m.Items.Add(Bars.Item("Cut", () => Copy(true))); if (n == 1) m.Items.Add(Bars.Item("Rename", Rename)); m.Items.Add(Bars.Item("Move to Recycle Bin", Delete)); m.Items.Add(new Separator()); }
            if (Clipboard.ContainsFileDropList()) m.Items.Add(Bars.Item("Paste", Paste)); m.Items.Add(Bars.Item("New folder", NewFolder)); m.Items.Add(Bars.Item("Open in Windows File Explorer", () => Core.Open("explorer.exe", "\"" + here + "\""))); m.IsOpen = true;
        }
        void Copy(bool cut) { var p = Picked; if (p.Count == 0) return; var l = new StringCollection(); l.AddRange(p.Select(i => i.Path).ToArray()); var d = new DataObject(); d.SetFileDropList(l); d.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(cut ? 2 : 5))); Clipboard.SetDataObject(d, true); status.Text = p.Count + (cut ? " ready to move." : " copied.") + " Paste it where you want it."; }
        void Paste()
        {
            if (!Clipboard.ContainsFileDropList()) return; var l = Clipboard.GetFileDropList().Cast<string>().ToList(); var fx = Clipboard.GetData("Preferred DropEffect") as MemoryStream; bool cut = fx != null && (fx.ReadByte() & 2) != 0;
            bool same = l.All(p => string.Equals(System.IO.Path.GetDirectoryName(p), here, StringComparison.OrdinalIgnoreCase)); if (cut && same) return; if (Shell(cut ? 1 : 2, l, here, 0x40 | 0x200 | (same ? 8 : 0)) && cut) Clipboard.Clear();
        }
        void Delete() { var p = Picked; if (p.Count > 0) Shell(3, p.Select(i => i.Path).ToList(), null, 0x40 | 0x4000); }
        void NewFolder() { var n = Ask("New folder", "New folder"); if (n == null) return; var p = System.IO.Path.Combine(here, n); try { if (Directory.Exists(p) || File.Exists(p)) status.Text = "There is already something called " + n + "."; else { Directory.CreateDirectory(p); Read(false); } } catch { status.Text = "That folder couldn\u2019t be made here."; } }
        void Rename() { var p = Picked; if (p.Count != 1) return; var n = Ask("Rename", p[0].Name); if (n == null || n == p[0].Name) return; Shell(4, new List<string> { p[0].Path }, System.IO.Path.Combine(here, n), 0x40); }
        string Ask(string title, string value)
        {
            var w = new Window { Owner = this, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Background = Brushes.Transparent, SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, FontFamily = FontFamily }; string r = null; var s = new StackPanel { Width = 320 }; s.Children.Add(Ui.T(title, 18, null, FontWeights.SemiBold));
            var b = new TextBox { Text = value, FontSize = 14, Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 12, 0, 6), Background = Ui.Card, Foreground = Ui.Text, CaretBrush = Ui.Text, BorderBrush = Ui.Track }; s.Children.Add(b); var err = Ui.T("", 13, Ui.Dim); s.Children.Add(err); var f = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
            var no = new Button { Style = (Style)FindResource("Small"), Content = "Cancel", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) }; var ok = new Button { Style = (Style)FindResource("Small"), Content = title == "Rename" ? "Rename" : "Create", IsDefault = true }; ok.Click += (o, e) => { var t = b.Text.Trim().TrimEnd('.'); if (t == "" || t.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0) { err.Text = "Names can\u2019t be empty or use \\ / : * ? \" < > |"; return; } r = t; w.Close(); }; f.Children.Add(no); f.Children.Add(ok); s.Children.Add(f);
            w.Content = new Border { Child = s, Background = Ui.Bg, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(24), Padding = new Thickness(24) }; w.Loaded += (o, e) => { b.Focus(); int dot = title == "Rename" ? value.LastIndexOf('.') : -1; b.Select(0, dot > 0 ? dot : value.Length); }; w.ShowDialog(); return r;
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
