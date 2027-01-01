using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace Remixer
{
    // Setup is the app itself under another name: with "Setup" in its file name it installs the newest version from GitHub.
    // The same window, without the last step, greets someone who opens the app without Setup.
    public class SetupWindow : Window
    {
        public static bool IsSetup { get { return Path.GetFileName(Core.ExePath).IndexOf("Setup", StringComparison.OrdinalIgnoreCase) >= 0; } }
        public static bool New { get { using (var k = Registry.CurrentUser.OpenSubKey(Core.AppKey)) return k == null; } }
        public bool Agreed;
        static void Agree() { using (var k = Registry.CurrentUser.CreateSubKey(Core.AppKey)) k.SetValue("Terms", "2027-01-01"); }

        // The terms and the privacy policy, the same files that are on GitHub.
        public static StackPanel Papers()
        {
            var s = new StackPanel { Margin = new Thickness(18, 14, 18, 16) };
            foreach (var f in new[] { "TERMS.md", "PRIVACY.md" }) foreach (var raw in Encoding.UTF8.GetString(Core.Resource(f)).Split('\n').Select(x => x.Trim('\r', ' ', '\uFEFF')).Where(x => x != ""))
                {
                    bool top = raw.StartsWith("# "), head = raw.StartsWith("## "), dot = raw.StartsWith("- "); var text = raw.TrimStart('#', ' '); if (dot) text = "\u2022  " + raw.Substring(2);
                    var t = Ui.T(text, top ? 20 : 14, null, top || head ? FontWeights.SemiBold : FontWeights.Normal); t.Margin = new Thickness(0, top && s.Children.Count > 0 ? 34 : head ? 16 : top ? 0 : 5, 0, 0); s.Children.Add(t);
                }
            return s;
        }

        readonly bool install; readonly StackPanel steps, page = new StackPanel { Margin = new Thickness(0, 0, 14, 0) }; readonly ScrollViewer sc; readonly TextBlock title = Ui.T("", 26, null, FontWeights.SemiBold), note = Ui.T("", 13, Ui.Dim);
        readonly Button next, back; readonly DockPanel yes = new DockPanel { Margin = new Thickness(0, 12, 0, 0) }; readonly string[] names; int at; bool ok, shortcut = true;

        public SetupWindow(bool install)
        {
            this.install = install; Title = Core.AppName + (install ? " Setup" : " Welcome"); Icon = Ui.Logo; Width = 900; Height = 660; MinWidth = 720; MinHeight = 480; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            names = install ? new[] { "What it does", "Terms and privacy", "Install" } : new[] { "What it does", "Terms and privacy" };
            Grid main; Chrome.Dress(this, 220, out steps, out main); var d = new DockPanel { Margin = new Thickness(28, 40, 14, 22) }; main.Children.Add(d);
            DockPanel.SetDock(title, Dock.Top); title.Margin = new Thickness(0, 0, 0, 16); d.Children.Add(title);
            var foot = new DockPanel { Margin = new Thickness(0, 14, 14, 0) }; DockPanel.SetDock(foot, Dock.Bottom); d.Children.Add(foot);
            next = new Button { Style = (Style)Application.Current.Resources["Primary"], MinWidth = 120, IsDefault = true }; next.Click += (s, e) => Next(); DockPanel.SetDock(next, Dock.Right); foot.Children.Add(next);
            back = Kit.Small("Back", "Back", () => Show(at - 1)); back.Margin = new Thickness(12, 0, 10, 0); DockPanel.SetDock(back, Dock.Right); foot.Children.Add(back); note.VerticalAlignment = VerticalAlignment.Center; foot.Children.Add(note);
            var c = Kit.Switch("I accept the terms and the privacy policy", () => ok, v => { ok = v; next.IsEnabled = v; }); c.Margin = new Thickness(0, 0, 12, 0); DockPanel.SetDock(c, Dock.Left); yes.Children.Add(c); var l = Ui.T("I accept the terms and the privacy policy", 14, null, FontWeights.SemiBold); l.VerticalAlignment = VerticalAlignment.Center; yes.Children.Add(l); DockPanel.SetDock(yes, Dock.Bottom); d.Children.Add(yes);
            sc = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; AutomationProperties.SetName(sc, "Text"); d.Children.Add(sc); Show(0);
        }

        void Show(int n)
        {
            at = n; title.Text = names[n]; note.Text = ""; page.Children.Clear(); steps.Children.Clear(); sc.ScrollToTop(); steps.Children.Add(new Image { Source = Ui.Logo, Width = 56, Height = 56, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(10, 14, 0, 18) });
            for (int i = 0; i < names.Length; i++) { var t = Ui.T(i + 1 + "   " + names[i], 14, i == n ? Ui.Text : Ui.Dim, i == n ? FontWeights.SemiBold : FontWeights.Normal); t.Margin = new Thickness(12, 8, 0, 8); steps.Children.Add(t); }
            back.Visibility = n == 0 ? Visibility.Hidden : Visibility.Visible; yes.Visibility = n == 1 ? Visibility.Visible : Visibility.Collapsed; next.IsEnabled = n != 1 || ok; Say(n == 2 ? "Install" : n == 1 && !install ? "Open the app" : "Next");
            if (n == 0) About(); else if (n == 1) Kit.Group(page).Children.Add(Papers()); else Place();
        }
        void Say(string s) { next.Content = s; AutomationProperties.SetName(next, s); }

        void About()
        {
            var g = Kit.Group(page); Kit.Row(g, "It changes how Windows looks and works", "It can add a Dock, a top bar and its own Start, Files and Settings, and turn off things that slow Windows down.");
            Kit.Row(g, "Nothing changes until you turn it on", "Every switch is off at first. Changes for the whole PC need admin rights, and Windows asks you each time.");
            g = Kit.Group(page); Kit.Row(g, "Good to know before you start", "Save your work and keep a backup of important files. This is a free app without a warranty.");
            Kit.Row(g, "The Windows taskbar hides while the Dock is on", "It comes back when you turn the Dock off. The Dock then also starts with Windows, unless you turn that off.");
            Kit.Row(g, "It can close apps and delete files, but only when you press the button", "Windows apps you remove and files you clean up don\u2019t come back with Undo or Uninstall.");
            Kit.Row(g, "It listens for its own shortcuts while the Dock is on", "Like the Windows key and a right-click on the desktop. It doesn\u2019t save what you type.");
            g = Kit.Group(page); Kit.Row(g, "It doesn\u2019t collect data about you", "No account, no ads, no tracking. It only asks GitHub if there is a new version, and GitHub sees your internet address then.");
            Kit.Row(g, "You can remove it at any time", "Uninstall turns everything off and puts your old look and settings back.");
        }

        // An app that is already there gets replaced where it is, so its pins keep working.
        static string Where()
        {
            var now = Core.Read(Registry.CurrentUser, Core.UninstallKey, "DisplayIcon") as string; return now != null && File.Exists(now) ? now : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs\\FabiosWindowsRemixer\\FabiosWindowsRemixer.exe");
        }
        void Place()
        {
            var w = Where(); var g = Kit.Group(page); Kit.Row(g, File.Exists(w) ? "Replaces the one you have" : "Where it goes", Path.GetDirectoryName(w)); Kit.Row(g, "Always the newest version", "Setup downloads it from GitHub now, about 1 MB, and checks that it arrived whole.");
            g = Kit.Group(page); Kit.Row(g, "Shortcut on the desktop", null, Kit.Switch("Shortcut on the desktop", () => shortcut, v => shortcut = v)); Kit.Row(g, "You also find it in Start", "And in Windows\u2019 list of installed apps, where you can uninstall it.");
        }

        async void Next()
        {
            if (at < names.Length - 1) { Show(at + 1); return; }
            if (!install) { Agree(); Agreed = true; Close(); return; }
            IsEnabled = false; note.Text = ""; Core.Target = Where(); bool desk = shortcut; Boot.Begin("downloading");
            var bad = await Task.Run(() =>
            {
                try
                {
                    var i = Updater.Check(true); Boot.Fill(0); if (i == null) return "Couldn\u2019t download it. Check the internet and try again.";
                    Directory.CreateDirectory(Path.GetDirectoryName(Core.Exe)); Updater.Install(i, Boot.Fill);
                }
                catch (OperationCanceledException) { return "Nothing was installed."; }
                catch (Exception e) { return "That didn\u2019t work: " + e.Message; }
                Agree(); Core.StopBars(); Core.CloseWindows(); try { Core.ListInWindows(); Core.Shortcuts(desk); } catch { } // the app works without them
                Boot.Finish(); return null;
            });
            if (bad == null) { Core.Open(Core.Exe); Close(); return; }
            Boot.Stop(); Core.Target = null; IsEnabled = true; note.Text = bad; Say("Try again"); Activate();
        }
    }
}
