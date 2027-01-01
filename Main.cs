using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Remixer
{
    public static class Program
    {
        public const string UninstallAsk = "Uninstall Fabio's Windows Remixer?\n\nThis turns everything off, puts your Windows look and settings back, and deletes the app.";
        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--admin") return Core.AdminMain(args.Skip(1));
            if (args.Length > 1 && args[0] == "--guard") return Core.Guard(int.Parse(args[1]));
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            // No 3D device: it saves memory and leaves the graphics chip to your game. Measured on GitHub's machine (no real graphics chip): scrolling Files took a third less processor time this way.
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
            Ui.Init(app);
            if (SetupWindow.IsSetup) return app.Run(new SetupWindow(true));
            if (args.Length > 0 && args[0] == "--uninstall")
            {
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown; bool quiet = args.Contains("--quiet"); if (!quiet && !Bars.Confirm(UninstallAsk, "Uninstall", true)) return 1;
                var r = Core.Uninstall(); if (!quiet) Kit.Ask(null, r ?? "Uninstalled\n\nWindows is back to how it was.", false, "Okay", null); return r == null ? 0 : 1;
            }
            if (args.Length > 0 && args[0] == "--bars") return Bars.Run(app, args.Contains("--updated") ? "finishing" : args.Contains("--boot") ? "startup" : null);
            if (args.Length > 0 && args[0] == "--files") { app.DispatcherUnhandledException += (s, e) => { e.Handled = true; MessageBox.Show(e.Exception.Message, "Files"); }; return app.Run(new FilesWindow(args.Skip(1).FirstOrDefault(), args.Skip(2).FirstOrDefault())); }

            if (args.Length > 0 && args[0].StartsWith("--settings"))
            {
                var key = args[0].Contains("=") ? args[0].Substring(args[0].IndexOf('=') + 1) : "wifi"; var w = Native.FindWindow(null, SettingsWindow.Name2);
                if (w != IntPtr.Zero) { if (Native.IsIconic(w)) Native.ShowWindow(w, 9); Native.PostMessage(w, Native.RegisterWindowMessage(SettingsWindow.Message), (IntPtr)SettingsWindow.IndexOf(key), IntPtr.Zero); Native.SetForegroundWindow(w); return 0; }
                app.DispatcherUnhandledException += (s, e) => { e.Handled = true; MessageBox.Show(e.Exception.Message, "Settings"); }; return app.Run(new SettingsWindow(key));
            }

            if (args.Contains("--updated")) Boot.Begin("finishing");
            bool first; var m = new Mutex(true, "FabiosWindowsRemixerMain", out first);
            if (!first && args.Contains("--updated")) { try { first = m.WaitOne(8000); } catch (AbandonedMutexException) { first = true; } }
            if (!first) { var h = Native.FindWindow(null, Core.AppName); if (h != IntPtr.Zero) { if (Native.IsIconic(h)) Native.ShowWindow(h, 9); int pg; if (args.Length > 0 && args[0].StartsWith("--page=") && int.TryParse(args[0].Substring(7), out pg)) Native.PostMessage(h, Native.RegisterWindowMessage("FabiosWindowsRemixerPage"), (IntPtr)pg, IntPtr.Zero); Native.SetForegroundWindow(h); } return 0; }
            if (SetupWindow.New && !args.Contains("--updated")) { app.ShutdownMode = ShutdownMode.OnExplicitShutdown; var hello = new SetupWindow(false); hello.ShowDialog(); if (!hello.Agreed) return 0; app.ShutdownMode = ShutdownMode.OnMainWindowClose; }
            Updater.CleanUp();
            // If the Dock was ever killed the hard way, give the taskbar back.
            if (!Core.BarsRunning) { try { Core.RestoreTaskbar(); } catch { } if (Core.Look[0].Applied) Core.StartBars(); }
            try { Core.ListInWindows(); } catch { }
            // Keep start-with-Windows pointing at this file, even if it was moved.
            if (Core.Look[0].Applied) Core.SetBarsAutostart(Core.Autostart);
            app.DispatcherUnhandledException += (s, e) => { e.Handled = true; MessageBox.Show(e.Exception.Message, Core.AppName); };
            var win = new MainWindow(args.FirstOrDefault()); app.MainWindow = win; win.ContentRendered += (s, e) =>
            {
                Boot.Ready();
                // An update can change what a switch does. One that is on gets the new values once; Windows asks for your OK.
                var stale = args.Contains("--updated") ? Core.Everything.Where(t => t.Id == "browserram" && t.Applied && !t.IsSet).ToList() : new List<Tweak>();
                if (stale.Count > 0) Core.Commit(stale, new List<Tweak>(), new List<StartupItem>());
            }; app.Run(win);
            GC.KeepAlive(m); return 0;
        }
    }

    public static class Ui
    {
        public static bool Dark;
        public static Brush Bg, Side, Card, Line, Text, Dim, Accent, AccentText, Track, Hover, Solid, Raised;
        public static BitmapImage Logo;
        public static readonly Dictionary<string, string[]> Accents = new Dictionary<string, string[]> { { "Blue", new[] { "#0071E3", "#1F7FEE" } }, { "Teal", new[] { "#0A7C74", "#12857C" } }, { "Green", new[] { "#1E7F3C", "#238A44" } }, { "Violet", new[] { "#7A45D9", "#8457E3" } }, { "Pink", new[] { "#C72C6B", "#D63A79" } }, { "Red", new[] { "#C9302C", "#D93F3B" } }, { "Orange", new[] { "#B8500C", "#C25A12" } }, { "Graphite", new[] { "#5A5A60", "#6C6C72" } } };
        static Brush B(string s) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(s); b.Freeze(); return b; }
        public static Brush Pick(string light, string dark) { return B(Dark ? dark : light); }

        static Color C(string s) { return (Color)ColorConverter.ConvertFromString(s); }
        static Brush Sheen(string top, string bottom) { var b = new LinearGradientBrush(C(top), C(bottom), 90); b.Freeze(); return b; }
        static Brush Wash()
        {
            var g = new DrawingGroup(); var all = new RectangleGeometry(new Rect(0, 0, 100, 100));
            g.Children.Add(new GeometryDrawing(new SolidColorBrush(C(Dark ? "#1C1C1F" : "#F2F2F7")), null, all));
            Action<string, double, double, double> glow = (c, x, y, r) => { var k = C(c); g.Children.Add(new GeometryDrawing(new RadialGradientBrush(k, Color.FromArgb(0, k.R, k.G, k.B)) { Center = new Point(x, y), GradientOrigin = new Point(x, y), RadiusX = r, RadiusY = r }, null, all)); };
            string t = Dark ? "38" : "30"; glow("#" + t + ((SolidColorBrush)Accent).Color.ToString().Substring(3), 0.0, 1.0, 0.8); glow("#" + t + "8E7BFF", 1.0, 0.0, 0.75);
            // Painted once into a small picture. Working out the glows again for every frame made scrolling heavy.
            var v = new DrawingVisual(); using (var c = v.RenderOpen()) { c.PushTransform(new ScaleTransform(2.56, 2.56)); c.DrawDrawing(g); } var pic = new RenderTargetBitmap(256, 256, 96, 96, PixelFormats.Pbgra32); pic.Render(v); pic.Freeze();
            var b = new ImageBrush(pic) { Stretch = Stretch.Fill }; b.Freeze(); return b;
        }

        public static void Init(Application app)
        {
            var v = Core.Read(Registry.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize", "AppsUseLightTheme");
            Dark = Opt.Is("theme", "Dark") || (!Opt.Is("theme", "Light") && v is int && (int)v == 0);
            // Glass: see-through white panels over a soft wash of the icon's colours. Painted here, so it costs nothing and never turns black.
             Side = Pick("#80FFFFFF", "#26000000"); Card = Sheen(Dark ? "#1CFFFFFF" : "#F5FFFFFF", Dark ? "#12FFFFFF" : "#D9FFFFFF"); Line = Pick("#14000000", "#1FFFFFFF"); Solid = Pick("#F9F9FB", "#2C2C2E"); Raised = Pick("#FFFFFF", "#636366");
            Text = Pick("#1D1D1F", "#F5F5F7"); Dim = Pick("#5E5E63", "#AEAEB2"); var ac = Accents.ContainsKey(Opt.Get("colour")) ? Accents[Opt.Get("colour")] : Accents["Blue"]; Accent = Pick(ac[0], ac[1]); AccentText = Pick("#FFFFFF", "#FFFFFF"); Track = Pick("#C4C4CA", "#55555A"); Hover = Pick("#12000000", "#1FFFFFFF");
            Bg = Wash();
            Logo = new BitmapImage(); Logo.BeginInit(); Logo.StreamSource = new MemoryStream(Core.Resource("logo.png")); Logo.CacheOption = BitmapCacheOption.OnLoad; Logo.EndInit(); Logo.Freeze();
            var x = Styles; foreach (var p in new Dictionary<string, Brush> { { "@Accent", Accent }, { "@AText", AccentText }, { "@Track", Track }, { "@Text", Text }, { "@Hover", Hover }, { "@Dim", Dim }, { "@Solid", Solid }, { "@Raised", Raised } }.OrderByDescending(k => k.Key.Length)) x = x.Replace(p.Key, p.Value.ToString());
            app.Resources = (ResourceDictionary)XamlReader.Parse(x);
        }

        // Of the main screen, right now. WPF's own SystemParameters keep the scale you signed in with, so a screen you plug in later came out wrong.
        public static double Scale { get { return Native.MainDpi / 96.0; } }
        public static double ScreenW { get { return Native.GetSystemMetrics(0) / Scale; } } public static double ScreenH { get { return Native.GetSystemMetrics(1) / Scale; } }
        public static double WorkW { get { var a = Native.WorkArea; return (a.R - a.L) / Scale; } } public static double WorkH { get { var a = Native.WorkArea; return (a.B - a.T) / Scale; } }

        // Hands memory back when nothing of the app is in use. What comes back is still in RAM, so the next click costs a few milliseconds.
        static DispatcherTimer rest;
        public static void Rest(double seconds)
        {
            if (rest == null) { rest = new DispatcherTimer(DispatcherPriority.ApplicationIdle); rest.Tick += (s, e) => { rest.Stop(); Native.Trim(); }; }
            rest.Stop(); rest.Interval = TimeSpan.FromSeconds(seconds); rest.Start();
        }
        public static void Busy() { if (rest != null) rest.Stop(); }
        // A window that isn't in front gives its memory back after ten seconds.
        public static void Idle(Window w) { w.Deactivated += (s, e) => Rest(10); w.Activated += (s, e) => Busy(); }

        public static TextBlock T(string s, double size, Brush c = null, FontWeight? w = null)
        {
            return new TextBlock { Text = s, FontSize = size, Foreground = c ?? Text, FontWeight = w ?? FontWeights.Normal, TextWrapping = TextWrapping.Wrap };
        }

        const string Styles = @"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
<Style x:Key='Toggle' TargetType='CheckBox'><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'><Border x:Name='f' BorderThickness='2' BorderBrush='Transparent' CornerRadius='16' Padding='1'><Grid Width='44' Height='26'><Border CornerRadius='13' Background='@Track'/><Border x:Name='on' CornerRadius='13' Background='@Accent' Opacity='0'/><Ellipse x:Name='k' Width='22' Height='22' HorizontalAlignment='Left' Margin='2,0' Fill='White'><Ellipse.RenderTransform><TranslateTransform/></Ellipse.RenderTransform></Ellipse></Grid></Border><ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'><Trigger.EnterActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='k' Storyboard.TargetProperty='(UIElement.RenderTransform).(TranslateTransform.X)' To='18' Duration='0:0:0.2'><DoubleAnimation.EasingFunction><CubicEase EasingMode='EaseOut'/></DoubleAnimation.EasingFunction></DoubleAnimation><DoubleAnimation Storyboard.TargetName='on' Storyboard.TargetProperty='Opacity' To='1' Duration='0:0:0.2'><DoubleAnimation.EasingFunction><CubicEase EasingMode='EaseOut'/></DoubleAnimation.EasingFunction></DoubleAnimation></Storyboard></BeginStoryboard></Trigger.EnterActions><Trigger.ExitActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='k' Storyboard.TargetProperty='(UIElement.RenderTransform).(TranslateTransform.X)' To='0' Duration='0:0:0.2'><DoubleAnimation.EasingFunction><CubicEase EasingMode='EaseOut'/></DoubleAnimation.EasingFunction></DoubleAnimation><DoubleAnimation Storyboard.TargetName='on' Storyboard.TargetProperty='Opacity' To='0' Duration='0:0:0.2'><DoubleAnimation.EasingFunction><CubicEase EasingMode='EaseOut'/></DoubleAnimation.EasingFunction></DoubleAnimation></Storyboard></BeginStoryboard></Trigger.ExitActions></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='f' Property='BorderBrush' Value='@Accent'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Nav' TargetType='RadioButton'><Setter Property='Foreground' Value='@Text'/><Setter Property='FontSize' Value='14'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'><Border x:Name='b' CornerRadius='10' Padding='8,6' Margin='0,1' Background='Transparent' BorderThickness='1' BorderBrush='Transparent'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='@Hover'/></Trigger><Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='Background' Value='@Accent'/><Setter Property='Foreground' Value='@AText'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='@Text'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Primary' TargetType='Button'><Setter Property='Background' Value='@Accent'/><Setter Property='Foreground' Value='@AText'/><Setter Property='FontSize' Value='14'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='b' CornerRadius='19' Padding='20,8,20,9' Background='{TemplateBinding Background}' BorderThickness='1' BorderBrush='Transparent'><ContentPresenter HorizontalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.88'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.7'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='@Text'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter TargetName='b' Property='Opacity' Value='0.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Small' TargetType='Button'><Setter Property='Foreground' Value='@Text'/><Setter Property='FontSize' Value='13'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='b' CornerRadius='15' Padding='14,5,14,6' Background='@Hover' BorderThickness='1' BorderBrush='Transparent'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='@Track'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.7'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='@Accent'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Win' TargetType='Button'><Setter Property='Foreground' Value='@Text'/><Setter Property='FontSize' Value='13'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='b' Width='36' Height='30' CornerRadius='9' Margin='2,0' Background='#01808080'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='@Hover'/></Trigger><MultiTrigger><MultiTrigger.Conditions><Condition Property='IsMouseOver' Value='True'/><Condition Property='Tag' Value='close'/></MultiTrigger.Conditions><Setter TargetName='b' Property='Background' Value='#E5484D'/><Setter Property='Foreground' Value='White'/></MultiTrigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.7'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='Background' Value='@Hover'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Seg' TargetType='RadioButton'><Setter Property='Foreground' Value='@Text'/><Setter Property='FontSize' Value='13'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'><Border x:Name='b' CornerRadius='8' Padding='12,4,12,5' Background='#01808080' BorderThickness='1' BorderBrush='Transparent'><ContentPresenter VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='@Hover'/></Trigger><Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='Background' Value='@Raised'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='@Accent'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Tile' TargetType='Button'><Setter Property='Foreground' Value='@Text'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='b' CornerRadius='16' Padding='5,8' Background='Transparent' BorderThickness='1' BorderBrush='Transparent'><ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'/></Border>
 <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='@Hover'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='@Accent'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Big' TargetType='ToggleButton'><Setter Property='Foreground' Value='@Text'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToggleButton'><Border x:Name='b' CornerRadius='18' Padding='15,9' Margin='4' Background='@Hover' BorderThickness='1' BorderBrush='Transparent'><ContentPresenter/></Border>
 <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='@Track'/></Trigger><Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='Background' Value='@Accent'/><Setter Property='Foreground' Value='@AText'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='@Text'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='FileRow' TargetType='ListBoxItem'><Setter Property='HorizontalContentAlignment' Value='Stretch'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'><Border x:Name='b' CornerRadius='12' Padding='12,6' Background='Transparent' BorderThickness='1' BorderBrush='Transparent'><ContentPresenter/></Border>
 <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='@Hover'/></Trigger><Trigger Property='IsSelected' Value='True'><Setter TargetName='b' Property='Background' Value='@Hover'/><Setter TargetName='b' Property='BorderBrush' Value='@Accent'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Part' TargetType='RepeatButton'><Setter Property='Focusable' Value='False'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'><Border Height='8' CornerRadius='4' Background='{TemplateBinding Background}'/></Border></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Slide' TargetType='Slider'><Setter Property='Height' Value='26'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Slider'><Track x:Name='PART_Track'><Track.DecreaseRepeatButton><RepeatButton Style='{StaticResource Part}' Background='@Accent' Command='Slider.DecreaseLarge'/></Track.DecreaseRepeatButton><Track.IncreaseRepeatButton><RepeatButton Style='{StaticResource Part}' Background='@Track' Command='Slider.IncreaseLarge'/></Track.IncreaseRepeatButton><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Ellipse Width='20' Height='20' Fill='White' Stroke='@Track' StrokeThickness='1'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ContextMenu'><Setter Property='HasDropShadow' Value='True'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ContextMenu'><Border Background='@Solid' BorderBrush='@Track' BorderThickness='1' CornerRadius='12' Padding='5'><ScrollViewer MaxHeight='480' VerticalScrollBarVisibility='Auto' Focusable='False'><StackPanel IsItemsHost='True'/></ScrollViewer></Border></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='MenuItem'><Setter Property='Foreground' Value='@Text'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='MenuItem'><Border x:Name='b' CornerRadius='8' Padding='12,6,24,6' Background='Transparent'><ContentPresenter ContentSource='Header'/></Border><ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='b' Property='Background' Value='@Accent'/><Setter Property='Foreground' Value='@AText'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Bar' TargetType='Button'><Setter Property='Foreground' Value='@Text'/><Setter Property='FontSize' Value='13'/><Setter Property='Focusable' Value='False'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='b' CornerRadius='5' Padding='9,0' Margin='1,3' Background='Transparent'><ContentPresenter VerticalAlignment='Center'/></Border>
 <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#22808080'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ScrollBar'><Setter Property='Width' Value='10'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='@Track' CornerRadius='3' Margin='2,2'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></ControlTemplate></Setter.Value></Setter></Style>
</ResourceDictionary>";
    }

    public class MainWindow : Window
    {
        readonly StackPanel list = new StackPanel { Margin = new Thickness(28, 0, 18, 20) };
        readonly TextBlock title, sub, status, procs, mem, cpu, procNote;
        readonly Button go; readonly Grid stats; readonly DispatcherTimer timer;
        Action commit; int page = -1; bool busy;
        readonly List<RadioButton> navs = new List<RadioButton>();

        public MainWindow(string start)
        {
            Title = Core.AppName; Icon = Ui.Logo; Width = 920; Height = 660; MinWidth = 760; MinHeight = 520;
            MaxHeight = Ui.WorkH + 14; if (Height > Ui.WorkH) Height = Ui.WorkH;
            WindowStartupLocation = WindowStartupLocation.CenterScreen; WindowStyle = WindowStyle.None; Background = Ui.Bg;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI, Inter"); UseLayoutRounding = true;
            System.Windows.Shell.WindowChrome.SetWindowChrome(this, new System.Windows.Shell.WindowChrome { CaptionHeight = 44, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(0) });
            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle; Native.RoundCorners(h); uint pg = Native.RegisterWindowMessage("FabiosWindowsRemixerPage");
                HwndSource.FromHwnd(h).AddHook((IntPtr w, int msg, IntPtr wp, IntPtr lp, ref bool done) => { if (msg == pg && !busy && (int)wp >= 0 && (int)wp < navs.Count) { if ((int)wp == page && find != null) Show(page); else navs[(int)wp].IsChecked = true; } return IntPtr.Zero; });
            };

            var root = new Grid(); root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(224) }); root.ColumnDefinitions.Add(new ColumnDefinition());
            var side = new Border { Background = Ui.Side, Padding = new Thickness(12, 10, 12, 14) }; root.Children.Add(side);
            var sp = new DockPanel { LastChildFill = false }; side.Child = sp;
            var caps = Chrome.Caps(this, root);
            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 14, 0, 18) };
            brand.Children.Add(new Image { Source = Ui.Logo, Width = 44, Height = 44 }); RenderOptions.SetBitmapScalingMode(brand.Children[0], BitmapScalingMode.HighQuality);
            var bt = new StackPanel { Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            bt.Children.Add(Ui.T("Fabio\u2019s", 12, Ui.Dim)); bt.Children.Add(Ui.T("Windows Remixer", 14, null, FontWeights.SemiBold)); brand.Children.Add(bt);
            DockPanel.SetDock(brand, Dock.Top); sp.Children.Add(brand);
            var hint = Ui.T("Search", 14, Ui.Dim); hint.IsHitTestVisible = false; hint.Margin = new Thickness(14, 0, 0, 0); hint.VerticalAlignment = VerticalAlignment.Center; box = new TextBox { FontSize = 14, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Ui.Text, CaretBrush = Ui.Text, Padding = new Thickness(10, 6, 10, 6) }; AutomationProperties.SetName(box, "Search the app");
            var look = new Grid(); look.Children.Add(hint); look.Children.Add(box); var lb = new Border { Child = look, Background = Ui.Card, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(17), Margin = new Thickness(0, 0, 0, 10) }; DockPanel.SetDock(lb, Dock.Top); sp.Children.Add(lb);
            box.TextChanged += (s, e) => { hint.Visibility = box.Text == "" ? Visibility.Visible : Visibility.Collapsed; if (busy) return; if (box.Text.Trim() != "") Search(box.Text.Trim()); else if (find != null) Show(page); };
            var names = new[] { "Speed", "Startup apps", "Task Manager", "Settings", "Customize", "Undo", "Debloat" }; var icons = new[] { "bolt", "power", "rows", "sliders", "style", "undo", "trash" };
            navs.AddRange(new RadioButton[names.Length]);
            foreach (int i in new[] { 0, 6, 1, 2, 4, 3, 5 }) // page numbers are used by --page, so Debloat keeps the last one
            {
                int n = i; var row = Glyph.Row(new Border { Child = Glyph.Of(icons[i], 18), Margin = new Thickness(3, 2, 11, 2) }, names[i]);
                var r = new RadioButton { Style = (Style)FindResource("Nav"), Content = row, GroupName = "nav" }; AutomationProperties.SetName(r, names[i]);
                r.Checked += (s, e) =>
                {
                    if (n == Settings) { SettingsWindow.Go("wifi"); Dispatcher.BeginInvoke((Action)(() => navs[Math.Max(0, page)].IsChecked = true)); return; } // a window of its own, so this one stays where it was
                    if (!busy && (n != page || find != null)) Show(n);
                };
                r.Click += (s, e) => { if (find != null && n == page) Show(n); }; navs[n] = r; DockPanel.SetDock(r, Dock.Top); sp.Children.Add(r);
            }

            version = Ui.T("Version " + Updater.Current, 12, Ui.Dim); version.Margin = new Thickness(10, 0, 0, 0); DockPanel.SetDock(version, Dock.Bottom); sp.Children.Add(version);

            var main = new Grid(); Grid.SetColumn(main, 1); root.Children.Add(main);
            foreach (var h in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) main.RowDefinitions.Add(new RowDefinition { Height = h });
            var head = new StackPanel { Margin = new Thickness(28, 26, 28, 16) }; head.Children.Add(title = Ui.T("", 28, null, FontWeights.Bold)); head.Children.Add(sub = Ui.T("", 14, Ui.Dim)); sub.Margin = new Thickness(0, 4, 0, 0); main.Children.Add(head);
            stats = new Grid { Margin = new Thickness(28, 0, 28, 16) }; Grid.SetRow(stats, 1); main.Children.Add(stats);
            procs = Stat(0, "Processes", false, out procNote); TextBlock x; mem = Stat(1, "Memory in use", false, out x); memNote = x; cpu = Stat(2, "Processor", true, out x); x.Text = "right now";
            scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }; Grid.SetRow(scroll, 2); main.Children.Add(scroll);
            var foot = new Border { BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(28, 14, 28, 14) }; Grid.SetRow(foot, 3); main.Children.Add(foot);
            var fg = new DockPanel(); foot.Child = fg; go = new Button { Style = (Style)FindResource("Primary") }; DockPanel.SetDock(go, Dock.Right); fg.Children.Add(go);
            fg.Children.Add(status = Ui.T("", 13, Ui.Dim)); status.VerticalAlignment = VerticalAlignment.Center; status.Margin = new Thickness(0, 0, 16, 0);
            go.Click += (s, e) => { if (commit != null) commit(); };
            Grid.SetColumn(caps, 1); root.Children.Add(caps); shell.Children.Add(root); Content = shell;
            Loaded += (s, e) => { if (!checkedOnce) LookForUpdate(); };
            // Also while the app stays open, so a new version shows up without opening it again.
            updates.Tick += (s, e) => LookForUpdate(); updates.Start();
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) }; timer.Tick += (s, e) => { if (WindowState != WindowState.Minimized && stats.IsVisible) Tick(); if (WindowState != WindowState.Minimized && page == 2 && find == null && !busy) Tasks(); }; timer.Start(); Tick();
            Ui.Idle(this);
            int p; navs[start != null && start.StartsWith("--page=") && int.TryParse(start.Substring(7), out p) ? p : 0].IsChecked = true;
        }
        readonly DispatcherTimer updates = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
        void LookForUpdate()
        {
            if (offer != null || busy) return; Updater.Info i = null; Task.Run(() => i = Updater.Check()).ContinueWith(t => Dispatcher.BeginInvoke((Action)(() =>
            {
                version.Text = "Version " + Updater.Current + "\n" + (i != null ? i.Version + " is ready" : Updater.Failed ? "Couldn\u2019t check for updates" : "Up to date"); if (i != null) { offer = i; Offer(true); }
            })));
        }
        const int Settings = 3; readonly ScrollViewer scroll; readonly TextBox box; string find; Updater.Info offer; FrameworkElement offered;
        // The question in the top right corner. After "Not now" a small button stays there.
        void Offer(bool ask)
        {
            if (offered != null) shell.Children.Remove(offered);
            if (ask) offered = new UpdateAsk(offer, () => { if (busy) return; shell.Children.Remove(offered); GetUpdate(offer); }, () => Offer(false)) { Margin = new Thickness(0, 46, 14, 0) };
            else { offered = Kit.Small("Update ready", "Update ready", () => Offer(true)); offered.Margin = new Thickness(0, 7, 138, 0); System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(offered, true); }
            offered.HorizontalAlignment = HorizontalAlignment.Right; offered.VerticalAlignment = VerticalAlignment.Top; shell.Children.Add(offered);
        }
        TextBlock memNote; readonly TextBlock version; readonly Grid shell = new Grid();

        async void GetUpdate(Updater.Info i)
        {
            busy = true; Boot.Begin("updating");
            try
            {
                await Task.Run(() => { Updater.Install(i, Boot.Fill); if (Core.BarsRunning) Core.StopBars(); Boot.HandOver("--updated"); }); Application.Current.Shutdown();
            }
            catch (OperationCanceledException) { busy = false; Offer(false); }
            catch { Boot.Stop(); busy = false; version.Text += "\nCouldn\u2019t update. Check the internet."; Offer(false); }
        }

        TextBlock Stat(int col, string label, bool byCpu, out TextBlock note)
        {
            stats.ColumnDefinitions.Add(new ColumnDefinition());
            var s = new StackPanel(); var v = Ui.T("", 24, null, FontWeights.SemiBold); s.Children.Add(Ui.T(label, 13, Ui.Dim)); s.Children.Add(v); s.Children.Add(note = Ui.T("", 12, Ui.Dim));
            var b = new Border { Background = Ui.Card, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Margin = new Thickness(col == 0 ? 0 : 6, 0, col == 2 ? 0 : 6, 0) }; s.Margin = new Thickness(12, 4, 12, 4);
            var open = new Button { Style = (Style)FindResource("Tile"), Content = s, HorizontalContentAlignment = HorizontalAlignment.Left, ToolTip = "See what uses it" }; AutomationProperties.SetName(open, label); open.Click += (o, e) => { if (busy) return; cpuFirst = byCpu; if (page == 2 && find == null) Show(2); else if (page == 2) box.Text = ""; else navs[2].IsChecked = true; }; b.Child = open;
            Grid.SetColumn(b, col); stats.Children.Add(b); return v;
        }
        void Tick()
        {
            var m = Native.Memory(); int n = Native.ProcessCount(); double tot = m.ullTotalPhys / 1073741824.0, used = tot - m.ullAvailPhys / 1073741824.0;
            procs.Text = n.ToString(); mem.Text = used.ToString("0.0") + " GB"; memNote.Text = "of " + tot.ToString("0.0") + " GB"; cpu.Text = Native.Cpu() + "%";
            var was = Core.Read(Registry.CurrentUser, Core.AppKey, "ProcessesBefore"); procNote.Text = was is int ? was + " before the first speed-up" : "running right now";
        }

        // button == null hides the footer button.
        void Head(string t, string s, bool showStats, string button)
        {
            title.Text = t; sub.Text = s; stats.Visibility = showStats ? Visibility.Visible : Visibility.Collapsed; list.Children.Clear(); status.Text = ""; go.IsEnabled = true;
            go.Content = button; go.Visibility = button == null ? Visibility.Collapsed : Visibility.Visible;
            list.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
        }
        StackPanel Group() { return Kit.Group(list); }
        void Row(StackPanel g, string t, string d, params FrameworkElement[] right) { Kit.Row(g, t, d, right); }
        new TextBlock Tag(string s) { var t = Ui.T(s, 13, Ui.Dim); t.Margin = new Thickness(14, 0, 10, 0); return t; }

        bool restart; // the change that runs now needs one
        void AskRestart() { restart = false; if (Kit.Ask(this, "For these changes to be in effect, please restart.\n\nSave your work first.", false, "Restart now", "Later") != null) Core.Run("shutdown.exe", "/r /t 0"); }
        async void Work(string doing, Func<string> job, string done, Action after = null)
        {
            busy = true; go.IsEnabled = false; list.IsHitTestVisible = false; status.Text = doing; string r;
            try { r = await Task.Run(job); } catch (Exception e) { r = "That didn\u2019t work: " + e.Message; }
            busy = false; list.IsHitTestVisible = true; go.IsEnabled = true; int p = navs.FindIndex(n => n.IsChecked == true);
            if (p != page || after == null) Show(p); else after(); status.Text = r ?? done; if (restart && r == null) AskRestart(); restart = false;
        }

        // A switch works the moment it is flipped, and always shows what is really set.
        CheckBox Switch(string name, Func<bool> isOn, TextBlock tag, Func<bool, string> label, Func<bool, string> change, Func<bool, string> done)
        {
            var c = new CheckBox { Style = (Style)FindResource("Toggle") }; AutomationProperties.SetName(c, name);
            Action sync = () => { bool on = isOn(); c.IsChecked = on; tag.Text = label(on); }; sync();
            c.Click += (s, e) => { if (busy) { c.IsChecked = !(c.IsChecked == true); return; } bool want = c.IsChecked == true; Work(want ? "Turning on\u2026" : "Turning off\u2026", () => change(want), done(want), sync); };
            return c;
        }

        // While you search, only what matches is built.
        bool Hit(params string[] words) { return find == null || words.Any(w => w != null && w.IndexOf(find, StringComparison.CurrentCultureIgnoreCase) >= 0); }
        void Title2(string s) { if (find != null) return; var t = Ui.T(s, 14, Ui.Dim, FontWeights.SemiBold); t.Margin = new Thickness(18, 2, 0, 7); list.Children.Add(t); }
        void Pick(StackPanel g, string title, string desc, string key, params string[] options)
        {
            if (!Hit(title, desc, key == "colour" ? "color accent" : null)) return; var w = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0) };
            foreach (var x in options)
            {
                var o = x; var r = new RadioButton { Style = (Style)FindResource("Seg"), Content = o, GroupName = key, IsChecked = Opt.Is(key, o) }; AutomationProperties.SetName(r, title + ": " + o);
                if (key == "colour") { r.ToolTip = o; r.Content = new Ellipse { Width = 18, Height = 18, Fill = (Brush)new BrushConverter().ConvertFromString(Ui.Accents[o][Ui.Dark ? 1 : 0]), Stroke = Brushes.White, StrokeThickness = 2 }; }
                r.Checked += (s, e) => { Opt.Set(key, o); Restyle(key == "colour" || key == "theme"); if (key == "cells") Task.Run(() => { if (Desk.On) Desk.Lay(); }); }; w.Children.Add(r);
            }
            w.Margin = new Thickness(0); Row(g, title, desc, new Border { Child = w, Background = Ui.Hover, CornerRadius = new CornerRadius(10), Padding = new Thickness(2), Margin = new Thickness(10, 0, 0, 0) });
        }
        // Colour and theme touch every control, so the window is swapped for a fresh one in the same place.
        void Restyle(bool window)
        {
            Core.ReloadBars(); if (!window) { status.Text = "Saved."; return; }
            Ui.Init(Application.Current); var n = new MainWindow("--page=4") { checkedOnce = true, WindowStartupLocation = WindowStartupLocation.Manual, Left = Left, Top = Top, Width = ActualWidth, Height = ActualHeight }; n.version.Text = version.Text; if (offer != null) { n.offer = offer; n.Offer(false); } Application.Current.MainWindow = n; double at = scroll.VerticalOffset; n.Loaded += (s, e) => n.scroll.ScrollToVerticalOffset(at); n.Show(); timer.Stop(); updates.Stop(); Close();
        }
        bool checkedOnce;

        void TweakPage(List<Tweak> all, bool speed)
        {
            var g = Group(); var none = new List<StartupItem>();
            foreach (var x in all.Where(t => Hit(t.Title, t.Desc)))
            {
                var t = x; var tag = Tag("");
                if (t.IsSet && !t.Applied) { Row(g, t.Title, t.Desc, Tag("Windows already does this")); continue; }
                Row(g, t.Title, t.Desc, tag, Switch(t.Title, () => t.Applied, tag, on => on ? "On" : t.Admin ? "Off, needs admin" : "Off",
                    want => { if (speed && want) Baseline(); restart = t.Restart; return want ? Core.Commit(new List<Tweak> { t }, new List<Tweak>(), none) : Core.Commit(new List<Tweak>(), new List<Tweak> { t }, none); },
                    want => want ? t.Title + " is on." : t.Title + " is off. Back to how it was."));
            }
            status.Text = "Flip a switch and it happens right away. Flip it back to undo it.";
            commit = () =>
            {
                var on = all.Where(t => t.Recommended && !t.IsSet).ToList(); if (on.Count == 0) { status.Text = "All of these are already on."; return; }
                Work(speed ? "Speeding things up\u2026" : "Remixing\u2026", () => { if (speed) Baseline(); restart = on.Any(t => t.Restart); return Core.Commit(on, new List<Tweak>(), none); }, speed ? "Done. Restart your laptop to get the full effect." : "Remixed.");
            };
        }
        static void Baseline() { if (Core.Read(Registry.CurrentUser, Core.AppKey, "ProcessesBefore") == null) using (var k = Registry.CurrentUser.CreateSubKey(Core.AppKey)) k.SetValue("ProcessesBefore", Native.ProcessCount()); }

        // What really gives memory back: other accounts, apps that start by themselves, apps left open, and a restart.
        void FreeRows()
        {
            if (More.Saving) { Title2("Processor"); More.SavingRow(Group()); } Title2("Free up memory"); var g = Group(); Row(g, "Looking at what uses it\u2026", null);
            Task.Run(() => new { others = Native.OtherSessions(), start = Core.ListStartup().Where(i => i.Enabled && i.Hint != "Keep on").ToList(), apps = Core.ListApps() }).ContinueWith(t => Dispatcher.BeginInvoke((Action)(() =>
            {
                if (page != 0 || find != null || !list.Children.Contains((UIElement)g.Parent)) return; g.Children.Clear(); if (t.IsFaulted) { Row(g, "Couldn\u2019t look at what uses it", "Open this page again to retry."); return; }
                foreach (var x in t.Result.others)
                {
                    var o = x; Row(g, o.Name + " is still signed in", o.Programs + " programs run in the background for that account, using about " + (o.Bytes / 1048576).ToString("N0") + " MB.", Act("Sign out", "Sign out " + o.Name, () =>
                    { if (!busy && Bars.Confirm("Sign out " + o.Name + "?\n\nAnything that account has open closes. Work it didn\u2019t save is lost.", "Sign out", true)) Work("Signing out " + o.Name + "\u2026", () => Core.SignOut(o.Id), o.Name + " is signed out."); }));
                }
                var a = t.Result.apps.Take(3).Select(x => x.Name + " " + (x.Bytes / 1048576).ToString("N0") + " MB").ToArray(); if (a.Length > 0) Row(g, "Close what you\u2019re not using", "Biggest now: " + string.Join(", ", a), Act("Choose", "Choose apps to close", () => navs[2].IsChecked = true));
                int n = t.Result.start.Count; if (n > 0) Row(g, n + (n == 1 ? " app starts" : " apps start") + " with Windows", string.Join(", ", t.Result.start.Take(5).Select(x => x.Name.Replace(".lnk", ""))) + (n > 5 ? " and more" : ""), Act("Choose", "Choose startup apps", () => navs[1].IsChecked = true));
                int d = Native.DaysOn; if (d >= 3) Row(g, "Your PC has been on for " + d + " days", "A restart clears what apps leave behind.", Act("Restart", "Restart the PC", () => { if (Bars.Confirm("Restart now?\n\nSave your work first.", "Restart")) Core.Run("shutdown.exe", "/r /t 0"); }));
                if (g.Children.Count == 0) Row(g, "Nothing to clear", "Nothing extra is running.");
            })));
        }

        void DebloatPage()
        {
            Head("Debloat", "Take out what Windows adds and you never asked for.", false, "Turn on recommended"); TweakPage(Core.DebloatPage, true);
            Title2("Apps that came with Windows"); var g = Group(); Row(g, "Looking\u2026", null); var mine = g;
            Task.Run(() => Core.ListBloat()).ContinueWith(t => Dispatcher.BeginInvoke((Action)(() => { if (page != 6 || !list.Children.Contains((UIElement)mine.Parent)) return; mine.Children.Clear(); if (t.IsFaulted) Row(mine, "Couldn\u2019t read the list", "Open this page again to retry."); else BloatRows(mine, t.Result); })));
        }
        void BloatRows(StackPanel g, List<Core.Bloat> apps)
        {
            var sug = apps.Where(a => a.Suggested).ToList();
            Action<List<Core.Bloat>> remove = l => { if (busy || !Bars.Confirm("Remove " + string.Join(", ", l.Select(a => a.Name)) + "?\n\nYou can get them back from the Microsoft Store.", "Remove", true)) return; Work("Removing\u2026", () => { var bad = Core.RemoveBloat(l); return bad.Count == 0 ? null : "Windows wouldn\u2019t remove " + string.Join(", ", bad) + "."; }, l.Count == 1 ? l[0].Name + " is removed." : "Removed " + l.Count + " apps."); };
            if (apps.Count == 0) Row(g, "All clean", "None of the usual extra apps are installed.");
            if (sug.Count > 1) Row(g, "Remove the " + sug.Count + " nobody misses", string.Join(", ", sug.Select(a => a.Name)), Act("Remove all", "Remove all suggested apps", () => remove(sug)));
            foreach (var x in apps) { var a = x; Row(g, a.Name, a.Suggested ? null : "Keep this if you use it.", Act("Remove", "Remove " + a.Name, () => remove(new List<Core.Bloat> { a }))); }
            var gone = Core.RemovedBloat().Where(r => apps.All(a => a.Id != r.Key)).ToList(); if (gone.Count == 0) return; Title2("Removed"); g = Group();
            foreach (var x in gone) { var r = x; Row(g, r.Value, null, Act("Get it back", "Get back " + r.Value, () => { Core.ForgetBloat(r.Key); Core.Open("ms-windows-store://search/?query=" + Uri.EscapeDataString(r.Value)); })); }
        }
        Button Act(string text, string name, Action a) { return Kit.Small(text, name, a); }
        void UninstallRow()
        {
            var b = new Button { Style = (Style)FindResource("Small"), Content = "Uninstall" }; AutomationProperties.SetName(b, "Uninstall");
            b.Click += (s, e) => { if (busy || !Bars.Confirm(Program.UninstallAsk, "Uninstall", true)) return; bool gone = false; Work("Putting everything back\u2026", () => { var r = Core.Uninstall(); gone = r == null; if (gone) Dispatcher.BeginInvoke((Action)(() => Application.Current.Shutdown())); return r; }, "Uninstalled."); };
            Row(Group(), "Uninstall the app", "Undoes everything first, then deletes the app.", b);
        }

        // Everything in the app that matches, ready to use right here, and the pages of Settings that do.
        void Search(string q)
        {
            scroll.ScrollToTop(); find = q; Head("Search", "What matches \u201c" + q + "\u201d.", false, null); var g = Group();
            for (int i = 0; i < navs.Count; i++) { int n = i; var name = AutomationProperties.GetName(navs[i]); if (Hit(name, n == 2 ? "memory ram processor close apps game time" : n == 4 ? "style desktop wallpaper theme" : null)) Row(g, name, null, Act("Open", "Open " + name, () => { if (n == page) Show(n); else navs[n].IsChecked = true; })); }
            Customize(); TweakPage(Core.Speed, true); status.Text = "";
            g = Group(); foreach (var x in Link.All.Where(l => l.Key != "look" && Hit(l.Name, l.Words))) { var l = x; Row(g, l.Name, "In Settings", Act("Open", "Open " + l.Name, l.Open)); }
            foreach (var b in list.Children.OfType<Border>().Where(b => b.Child is StackPanel && ((StackPanel)b.Child).Children.Count == 0).ToList()) list.Children.Remove(b);
            if (list.Children.Count == 0) list.Children.Add(Ui.T("Nothing matches. Try another word.", 14, Ui.Dim));
        }

        void Customize()
        {
            Wallpapers(); Title2("Desktop"); TweakPage(Core.Look, false); var g = Group(); Pick(g, "Right-click menu on the desktop", "Hold Shift for the one from Windows.", "menu", "Custom", "Windows");
            Pick(g, "Desktop icons", "Big fits 8 by 4, Medium 12 by 6, Small 16 by 8. Needs Tidy desktop.", "cells", "Big", "Medium", "Small");
            var off = find == null ? Desk.TakenOff() : new Dictionary<string, string>(); if (off.Count > 0) { Title2("Removed from the desktop"); g = Group(); foreach (var x in off) { var o = x; Row(g, o.Value, null, Act("Put back", "Put back " + o.Value, () => Work("Putting it back\u2026", () => Desk.PutBack(o.Key) ? null : "Windows couldn\u2019t put that back.", o.Value + " is on the desktop again."))); } }
            Title2("When the computer starts"); g = Group(); if (Hit("Start with Windows", "startup boot auto start")) Row(g, "Start with Windows", "The Dock and top bar are there as soon as you sign in. Needs Glass desktop.", Kit.Switch("Start with Windows", () => Core.Autostart, on => Core.Autostart = on)); Pick(g, "Loading screen", "Covers the Windows desktop until yours is ready.", "boot", "Show", "Hide");
            Title2("Colours"); g = Group(); if (Hit("Dark mode", "For Windows and your apps.")) Row(g, "Dark mode", "For Windows and your apps.", Kit.Switch("Dark mode", () => Hardware.DarkMode, on => { Hardware.DarkMode = on; Restyle(Opt.Is("theme", "Match Windows")); })); Pick(g, "Colour", null, "colour", Ui.Accents.Keys.ToArray()); Pick(g, "Light or dark", null, "theme", "Match Windows", "Light", "Dark"); Pick(g, "Clock", null, "clock", "12 hour", "24 hour");
            Title2("Dock and top bar"); g = Group(); Pick(g, "Dock size", null, "dock", "Small", "Medium", "Large"); Pick(g, "Icons grow when you point", null, "grow", "Off", "A bit", "Lots"); Pick(g, "Dock slides away", null, "tuck", "Never", "When covered", "Always"); Pick(g, "Dock glass", null, "plate", "Clear", "Frosted", "Solid"); Pick(g, "Start logo", null, "logo", "Windows", "Remixer"); Pick(g, "Top bar", null, "bar", "Show", "Hide"); Pick(g, "Battery number", null, "batt", "Show", "Hide");
            Title2("Use the custom or the Windows one"); g = Group(); Pick(g, "Start menu", "Also opens with the Windows key.", "start", "Custom", "Windows"); Pick(g, "Files", "Also opens with Win+E.", "files", "Custom", "Windows"); Pick(g, "Settings app", "Opens with Win+I.", "settings", "Custom", "Windows"); Pick(g, "Task Manager app", "Opens with Ctrl+Shift+Esc.", "tasks", "Custom", "Windows"); Pick(g, "Keyboard shortcuts", "Win+N for our calendar, Win+1 to Win+9 for our Dock.", "keys", "Custom", "Windows"); Pick(g, "Hidden icons button", "The arrow in the top bar.", "tray", "Show", "Hide");
            Title2("Windows File Explorer"); TweakPage(Core.Explorer, false);
            if (Hit("Themes", "Windows colours", "Lock screen", "Fonts")) Kit.Backup(Group(), "Themes", "ms-settings:themes", "Windows colours", "ms-settings:colors", "Lock screen", "ms-settings:lockscreen", "Fonts", "ms-settings:fonts");
        }
        void Wallpapers()
        {
            if (!Hit("Wallpaper", "background picture")) return; Title2("Wallpaper"); var g = Group(); Action<string> use = f => { if (!busy) Work("Changing the wallpaper\u2026", () => Core.SetWallpaper(f) ? null : "Windows couldn\u2019t use that picture.", "Wallpaper changed."); };
            Row(g, "Wallpaper", "Click one, or use any picture on this PC.", Act("Choose a picture", "Choose a wallpaper", () => { var f = Kit.Picture(this); if (f != null) use(f); })); var w = new WrapPanel { Margin = new Thickness(12, 0, 8, 10) }; g.Children.Add(w);
            // The buttons are there at once, so nothing jumps. Their pictures, small copies only, come one by one in the background.
            var all = new List<KeyValuePair<string, Border>>(); foreach (var x in Core.Wallpapers()) { var f = x; var pic = new Border { Width = 128, Height = 74, CornerRadius = new CornerRadius(10), Background = Ui.Hover }; var b = new Button { Style = (Style)FindResource("Tile"), Content = pic }; AutomationProperties.SetName(b, "Wallpaper " + System.IO.Path.GetFileName(f)); b.Click += (s, e) => use(f); w.Children.Add(b); all.Add(new KeyValuePair<string, Border>(f, pic)); }
            Task.Run(() => { foreach (var x in all) try { var f = x.Key; var pic = x.Value; var p = new BitmapImage(); p.BeginInit(); p.UriSource = new Uri(f); p.DecodePixelWidth = 200; p.CacheOption = BitmapCacheOption.OnLoad; p.EndInit(); p.Freeze(); Dispatcher.BeginInvoke((Action)(() => { pic.Background = new ImageBrush(p) { Stretch = Stretch.UniformToFill }; })); } catch { } });
        }

        // ---- Our own Task Manager. The rows stay and only their numbers change, and nothing moves while you point at the list.
        class Line { public FrameworkElement Box; public TextBlock Info, Cpu, Mem; public Core.Running R; }
        bool cpuFirst, asking; readonly Dictionary<string, Line> lines = new Dictionary<string, Line>(); StackPanel apps, parts; TextBlock rest;
        void TaskPage()
        {
            Head("Task Manager", "Everything that runs now. Close what you don\u2019t need before you play.", true, null); lines.Clear(); status.Text = "Looking at what\u2019s running\u2026";
            parts = Group(); Row(Group(), "Free up memory now", "Apps you\u2019re not using give back what they don\u2019t need. They can be slow for a second when you go back to them.", Act("Free up", "Free up memory", () => { double got = -1; if (!busy) Work("Freeing up memory\u2026", () => { got = Boost.FreeUp(); return null; }, null, () => { Tasks(); Dispatcher.BeginInvoke((Action)(() => { if (got >= 0) status.Text = got < 1048576 ? "There was nothing to free up." : Pc.Size(got) + " is free again."; })); }); }));
            Row(Group(), "Keep idle apps small", "Apps you left open and don\u2019t use, like a browser behind your game, give their memory back by themselves. Games are never touched. Works while the Dock is on.", Kit.Switch("Keep idle apps small", () => Opt.Is("idle", "On"), v => { Opt.Set("idle", v ? "On" : "Off"); Core.ReloadBars(); }));
            Row(Group(), "Empty Windows\u2019 file cache", "Windows keeps files you used in memory. It fills up again as you use the PC. Needs admin.", Act("Empty", "Empty the file cache", () => { if (!busy) Work("Emptying the cache\u2026", Core.EmptyCache, "The file cache is empty.", Tasks); }));
            Row(Group(), "Biggest first", null, Kit.Choose("Sort by", cpuFirst ? "Processor" : "Memory", new[] { "Memory", "Processor" }, t => { cpuFirst = t == "Processor"; Tasks(); }));
            apps = Group(); rest = Ui.T("", 13, Ui.Dim); rest.Margin = new Thickness(18, 0, 18, 12); list.Children.Add(rest); Row(Group(), "The one from Windows", "With graphs, services and more.", Act("Open", "Open the Windows Task Manager", () => Core.Open("taskmgr.exe"))); Tasks();
        }
        void Tasks()
        {
            if (asking) return; asking = true; Task.Run(() => Core.ListRunning()).ContinueWith(t => Dispatcher.BeginInvoke((Action)(() =>
            {
                asking = false; if (page != 2 || find != null) return; if (t.IsFaulted) { status.Text = "Windows didn\u2019t answer. It tries again by itself."; return; } if (status.Text.StartsWith("Looking")) status.Text = "If an app asks you to save, it stays open until you do.";
                Parts(t.Result); if (apps.IsMouseOver && apps.Children.Count > 0) { foreach (var r in t.Result) { Line l; if (lines.TryGetValue(r.Key, out l)) Fill(l, r); } return; }
                var top = t.Result.OrderByDescending(r => cpuFirst ? r.Cpu : 0).ThenByDescending(r => r.Bytes).Take(40).ToList(); var small = t.Result.Except(top).ToList(); rest.Text = small.Count == 0 ? "" : small.Count + " small ones use " + Pc.Size(small.Sum(r => r.Bytes)) + " together.";
                for (int i = 0; i < top.Count; i++) { Line l; if (!lines.TryGetValue(top[i].Key, out l)) lines[top[i].Key] = l = Make(top[i]); Fill(l, top[i]); if (i < apps.Children.Count && apps.Children[i] == l.Box) continue; apps.Children.Remove(l.Box); apps.Children.Insert(i, l.Box); }
                while (apps.Children.Count > top.Count) apps.Children.RemoveAt(apps.Children.Count - 1); foreach (var k in lines.Keys.Except(top.Select(r => r.Key)).ToList()) lines.Remove(k);
            })));
        }
        Line Make(Core.Running r)
        {
            var l = new Line { R = r, Cpu = Tag(""), Mem = Tag("") }; l.Cpu.Width = 52; l.Mem.Width = 76; l.Cpu.TextAlignment = l.Mem.TextAlignment = TextAlignment.Right; l.Mem.Margin = new Thickness(0, 0, 10, 0); var s = new StackPanel(); l.Box = s; bool ours = string.Equals(r.Path, Core.Exe, StringComparison.OrdinalIgnoreCase);
            var b = Act("Close", "Close " + r.Name, () => { if (!busy) CloseIt(l.R); }); b.Width = 72; if (r.System || ours) b.Visibility = Visibility.Hidden; // Windows needs its own to keep going
            Row(s, r.Name, " ", l.Cpu, l.Mem, b); l.Info = (TextBlock)((StackPanel)((DockPanel)s.Children[0]).Children.OfType<StackPanel>().Last()).Children[1]; return l;
        }
        static void Fill(Line l, Core.Running r) { l.R = r; l.Cpu.Text = (r.Cpu < 0.05 ? "0" : r.Cpu.ToString("0.0")) + "%"; l.Mem.Text = (r.Bytes / 1048576.0).ToString("N0") + " MB"; l.Info.Text = r.File + (r.Pids.Count > 1 ? "  \u00b7  " + r.Pids.Count + " processes" : "") + (r.Other ? "  \u00b7  another account" : r.System ? "  \u00b7  part of Windows" : ""); }
        void CloseIt(Core.Running r)
        {
            bool stuck = false; Work("Closing " + r.Name + "\u2026", () => { stuck = Core.CloseApps(new List<Core.AppGroup> { new Core.AppGroup { Name = r.Name, Path = r.Path, Pids = r.Pids } }).Count > 0; return stuck ? r.Name + " is still open. Check it for a save prompt." : null; }, r.Name + " is closed.", () =>
            {
                Tasks(); if (stuck && Bars.Confirm(r.Name + " didn\u2019t close.\n\nEnd it now? Work you didn\u2019t save in it is lost.", "End it", true)) Core.End(r);
            });
        }
        // Where the memory goes, as one bar.
        void Parts(List<Core.Running> all)
        {
            var m = Native.Memory(); double total = m.ullTotalPhys, free = m.ullAvailPhys, mine = all.Where(r => !r.System).Sum(r => (double)r.Bytes), win = all.Where(r => r.System).Sum(r => (double)r.Bytes), core = Native.Kernel(), other = Math.Max(0, total - free - mine - win - core);
            var names = new[] { "Your apps", "Windows", "Windows core and drivers", "Shared by apps, and graphics", "Free" }; var size = new[] { mine, win, core, other, free }; var tint = new[] { Ui.Accent, Ui.Pick("#E8860C", "#E8860C"), Ui.Pick("#B8690A", "#F0A84A"), Ui.Pick("#7C7C82", "#8E8E93"), Ui.Track };
            var bar = new Grid { Height = 12, Margin = new Thickness(18, 16, 18, 10) }; var key = new WrapPanel { Margin = new Thickness(18, 0, 18, 12) }; parts.Children.Clear();
            for (int i = 0; i < size.Length; i++) { bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(1, size[i]), GridUnitType.Star) }); var b = new Border { Background = tint[i], CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, i < size.Length - 1 ? 2 : 0, 0) }; Grid.SetColumn(b, i); bar.Children.Add(b); var one = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 16, 2) }; one.Children.Add(new Ellipse { Width = 9, Height = 9, Fill = tint[i], VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }); one.Children.Add(Ui.T(names[i] + " " + Pc.Size(size[i]), 13)); key.Children.Add(one); }
            parts.Children.Add(bar); parts.Children.Add(key);
        }

        void Show(int p)
        {
            if (p != page || find != null) scroll.ScrollToTop(); find = null; box.Text = ""; page = p; var none = new List<Tweak>();
            if (p == 0) { Head("Speed", "Make Windows lighter so games run smoother.", true, "Turn on recommended"); FreeRows(); Title2("Lighter Windows"); TweakPage(Core.SpeedPage, true); }
            else if (p == 6) DebloatPage();
            else if (p == 4)
            {
                Head("Customize", "Make it yours. Changes show up right away.", false, "Reset style"); Customize();
                status.Text = Core.BarsRunning ? "Drag any app or folder onto the Dock to keep it there. Drag its icons to move them." : "Turn on Glass desktop to see the Dock."; commit = () => { bool auto = Core.Autostart; Opt.Reset(); if (!auto) Core.Autostart = false; Restyle(true); Task.Run(() => { if (Desk.On) Desk.Lay(); }); };
            }
            else if (p == 1)
            {
                Head("Startup apps", "These open by themselves when you sign in. Turn off the ones you don\u2019t need.", false, null);
                var items = Core.ListStartup(); if (items.Count == 0) { list.Children.Add(Ui.T("Nothing opens at startup.", 14, Ui.Dim)); return; }
                var g = Group(); status.Text = "Turning one off doesn\u2019t uninstall it. You can still open it yourself.";
                foreach (var x in items)
                {
                    var i = x; var name = i.Name.EndsWith(".lnk") ? i.Name.Substring(0, i.Name.Length - 4) : i.Name; var tag = Tag("");
                    Row(g, name, i.Hint == "Keep on" ? "Your laptop uses this. Best left on." : i.Hint, tag, Switch(name, () => i.Enabled, tag, on => (on ? "On" : "Off") + (i.Admin ? ", needs admin" : ""),
                        want => { i.Enabled = want; Core.Commit(none, none, new List<StartupItem> { i }); var now = Core.ListStartup().FirstOrDefault(k => k.Where == i.Where && k.Name == i.Name); i.Enabled = now != null && now.Enabled; return i.Enabled == want ? null : "Nothing changed. Windows needs your OK on the admin prompt."; },
                        want => name + (want ? " will open when you sign in." : " won\u2019t open when you sign in.")));
                }
            }
            else if (p == 2) TaskPage();
            else
            {
                Head("Undo", "Changed your mind? This puts back everything the Remixer changed, and nothing else.", false, "Undo everything");
                var ours = Core.Everything.Where(t => t.Applied).ToList();
                if (ours.Count == 0) { go.Visibility = Visibility.Collapsed; var off = Ui.T("Nothing to undo. Everything is off right now.", 14, Ui.Dim); off.Margin = new Thickness(0, 0, 0, 16); list.Children.Add(off); UninstallRow(); return; }
                var g = Group(); foreach (var t in ours) Row(g, t.Title, null, Tag("On")); status.Text = "To undo just one, flip its switch off on its own page."; UninstallRow();
                commit = () => Work("Putting things back\u2026", () => { restart = ours.Any(t => t.Restart); var r = Core.Commit(none, ours, new List<StartupItem>()); Desk.PutAllBack(); if (!Core.Speed.Any(t => t.Applied)) using (var k = Registry.CurrentUser.CreateSubKey(Core.AppKey)) k.DeleteValue("ProcessesBefore", false); return r; }, "All back to how it was.");
            }
        }
    }
}
