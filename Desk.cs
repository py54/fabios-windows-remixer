using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Remixer
{
    // Lays the icons of the real Windows desktop out in a fixed number of columns and rows, so it looks the same on every screen.
    // It stays Windows' own desktop: right click, dragging and files work as always, and it costs no memory.
    // shortcut: only the main screen, and right after changing the Windows text size it needs a new sign-in to measure right.
    public static class Desk
    {
        [ComImport, Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")] class ShellWindows { }
        [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface IWindows { void A(); void B(); void C(); void D(); void E(); void F(); void G(); void H(); [PreserveSig] int FindWindowSW([MarshalAs(UnmanagedType.Struct)] ref object loc, [MarshalAs(UnmanagedType.Struct)] ref object root, int kind, out int hwnd, int options, [MarshalAs(UnmanagedType.IDispatch)] out object d); }
        [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IProvider { [PreserveSig] int QueryService(ref Guid service, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
        [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IBrowser { void A(); void B(); void C(); void D(); void E(); void F(); void G(); void H(); void I(); void J(); void K(); void L(); [PreserveSig] int QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object view); }
        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IItem { void A(); void B(); [PreserveSig] int GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name); }
        // IFolderView2
        [ComImport, Guid("1AF3A467-214F-4298-908E-06B03E0B39F9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IView
        {
            void A(); void B(); void C(); [PreserveSig] int Item(int i, out IntPtr id); [PreserveSig] int ItemCount(uint flags, out int n); void F(); void G(); void H();
            [PreserveSig] int GetItemPosition(IntPtr id, out Native.POINT p); [PreserveSig] int GetSpacing(ref Native.POINT p); void K(); void L(); [PreserveSig] int SelectItem(int i, uint flags); [PreserveSig] int SelectAndPositionItems(int n, [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IntPtr[] ids, [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] Native.POINT[] at, uint flags);
            void O(); void P(); void Q(); void R(); void S(); void T(); void U(); [PreserveSig] int SetCurrentFolderFlags(uint mask, uint flags); [PreserveSig] int GetCurrentFolderFlags(out uint flags);
            void X(); void Y(); void Z(); [PreserveSig] int GetItem(int i, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o); void A2(); void B2(); void C2(); [PreserveSig] int GetSelectionState(IntPtr id, out uint state); void E2(); [PreserveSig] int SetViewModeAndIconSize(int mode, int size); [PreserveSig] int GetViewModeAndIconSize(out int mode, out int size);
        }

        const string Cells = Core.AppKey + "\\Desktop";
        const uint AutoArrange = 1, Snap = 4;
        static readonly object gate = new object();
        class Spot { public int Index; public string Path; public IntPtr Id; public string Name; public Native.POINT At; }
        class Shape
        {
            public int Cols, Rows, X, Y, W, H, Icon, IconPx;
            public Native.POINT At(string cell) { var p = cell.Split(','); return new Native.POINT { X = X + int.Parse(p[0]) * W + (W - IconPx) / 2, Y = Y + int.Parse(p[1]) * H + 2 }; }
            public override string ToString() { return Cols + "," + X + "," + Y + "," + W + "," + H; }
        }

        public static bool On { get { return Core.Read(Registry.CurrentUser, Core.AppKey + "\\Backup\\desk", "size") != null; } }

        static IView View()
        {
            object loc = 0, root = null, d, b, v; int h; ((IWindows)new ShellWindows()).FindWindowSW(ref loc, ref root, 8, out h, 1, out d); if (d == null) throw new InvalidOperationException("Windows shows no desktop.");
            var top = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837"); var iid = typeof(IBrowser).GUID; Marshal.ThrowExceptionForHR(((IProvider)d).QueryService(ref top, ref iid, out b)); Marshal.ThrowExceptionForHR(((IBrowser)b).QueryActiveShellView(out v)); return (IView)v;
        }
        static List<Spot> Read(IView v)
        {
            var l = new List<Spot>(); int n; v.ItemCount(2, out n); var iid = typeof(IItem).GUID;
            for (int i = 0; i < n; i++) { var s = new Spot { Index = i }; object o; if (v.Item(i, out s.Id) != 0) continue; l.Add(s); v.GetItemPosition(s.Id, out s.At); if (v.GetItem(i, ref iid, out o) == 0) { ((IItem)o).GetDisplayName(0x80018001, out s.Name); ((IItem)o).GetDisplayName(0x80058000, out s.Path); } s.Name = s.Name ?? "?" + i; }
            return l;
        }
        static void Free(List<Spot> l) { foreach (var s in l) Marshal.FreeCoTaskMem(s.Id); }
        static void Put(IView v, List<Spot> l, List<Native.POINT> at) { if (l.Count > 0) v.SelectAndPositionItems(l.Count, l.Select(s => s.Id).ToArray(), at.ToArray(), 0x40000080); }

        // More icons than fit: the next smaller size is used, so none ends up on top of another.
        static Shape For(int icons)
        {
            var sizes = new[] { new[] { 8, 4 }, new[] { 12, 6 }, new[] { 16, 8 }, new[] { 20, 10 } }; int i = Opt.Is("cells", "Big") ? 0 : Opt.Is("cells", "Small") ? 2 : 1; while (i < 3 && sizes[i][0] * sizes[i][1] < icons) i++;
            var a = Native.WorkArea; double k = Ui.Scale, dock = Core.BarsRunning ? (DockBar.IconSize + 34) * k : 0; var s = new Shape { Cols = sizes[i][0], Rows = sizes[i][1], X = a.L - Native.GetSystemMetrics(76), Y = a.T - Native.GetSystemMetrics(77) };
            s.W = (a.R - a.L) / s.Cols; s.H = (int)((a.B - a.T - dock) / s.Rows); s.Icon = (int)Math.Max(24, Math.Min(256, Math.Min(s.W * 0.6, s.H - 46 * k) / k)); s.IconPx = (int)(s.Icon * k); return s;
        }
        static bool Near(Native.POINT a, Native.POINT b) { return Math.Abs(a.X - b.X) < 4 && Math.Abs(a.Y - b.Y) < 4; }
        static double Far(Native.POINT a, Native.POINT b) { double x = a.X - b.X, y = a.Y - b.Y; return x * x + y * y; }

        // Puts every icon in its own cell. What you dragged goes to the free cell closest to where you dropped it, and so does anything new.
        // Windows would line them up on a grid of its own size, so its "Align icons to grid" is off and this does that job.
        // all: the screen or the size changed, so only the remembered cells count.
        public static void Lay(bool all = true)
        {
            lock (gate)
            {
                var v = View(); var icons = Read(v); try
                {
                    var s = For(icons.Count); all = all || Core.Read(Registry.CurrentUser, Cells, "for") as string != s.ToString(); var free = new List<string>(); for (int c = 0; c < s.Cols; c++) for (int r = 0; r < s.Rows; r++) free.Add(c + "," + r);
                    if (all) { v.SetCurrentFolderFlags(AutoArrange | Snap, 0); v.SetViewModeAndIconSize(1, s.Icon); }
                    var cell = new Dictionary<Spot, string>(); var order = icons.OrderBy(x => x.At.X).ThenBy(x => x.At.Y).ToList();
                    using (var k = Registry.CurrentUser.CreateSubKey(Cells + "\\" + s.Cols))
                    {
                        foreach (var x in order) { var at = k.GetValue(x.Name) as string; if (at != null && (all || Near(s.At(at), x.At)) && free.Remove(at)) cell[x] = at; }
                        foreach (var x in order) if (!cell.ContainsKey(x) && free.Count > 0) { cell[x] = all ? free[0] : free.OrderBy(f => Far(s.At(f), x.At)).First(); free.Remove(cell[x]); k.SetValue(x.Name, cell[x]); }
                    }
                    var move = cell.Keys.Where(x => all || !Near(s.At(cell[x]), x.At)).ToList(); Put(v, move, move.Select(x => s.At(cell[x])).ToList()); if (all) using (var k = Registry.CurrentUser.CreateSubKey(Cells)) k.SetValue("for", s.ToString()); // the app and the Dock both need to know
                }
                finally { Free(icons); }
            }
        }

        // ---- Our own right-click menu
        // What was clicked. Files has more than one when several are selected. A thing of Windows itself, such as the Recycle Bin, has only a Name.
        public class Hit { public string Name, Label; public List<string> Files = new List<string>(); }
        static bool OnDesktop(string p) { var d = p == null ? null : System.IO.Path.GetDirectoryName(p); return d != null && new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory }.Any(f => string.Equals(Environment.GetFolderPath(f), d, StringComparison.OrdinalIgnoreCase)); }
        // Null: the empty desktop.
        public static Hit Under(Native.POINT p)
        {
            lock (gate)
            {
                var v = View(); var all = Read(v); try
                {
                    double k = Ui.Scale; int m, size; v.GetViewModeAndIconSize(out m, out size); double px = size * k, x = p.X - Native.GetSystemMetrics(76), y = p.Y - Native.GetSystemMetrics(77);
                    var s = all.FirstOrDefault(i => Math.Abs(x - i.At.X - px / 2) <= px / 2 + 14 * k && y >= i.At.Y - 4 && y <= i.At.Y + px + 36 * k); if (s == null) return null;
                    Func<Spot, bool> picked = i => { uint st; return v.GetSelectionState(i.Id, out st) == 0 && (st & 1) != 0; }; if (!picked(s)) v.SelectItem(s.Index, 0x40000005);
                    // Your own folder can be an icon too, and its path is the real folder. Only what lies in the Desktop folder counts as a file here.
                    var h = new Hit { Name = s.Name, Label = System.IO.Path.GetFileNameWithoutExtension(s.Name) }; if (OnDesktop(s.Path)) { h.Files.Add(s.Path); h.Files.AddRange(all.Where(i => i != s && picked(i) && OnDesktop(i.Path)).Select(i => i.Path)); } return h;
                }
                finally { Free(all); }
            }
        }

        // ---- Off the desktop, but not deleted: files wait in a folder of ours, and things of Windows itself are switched off the way Windows does it.
        public static string Shelf { get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "FabiosWindowsRemixer\\Off the desktop"); } }
        const string Off = Core.AppKey + "\\OffDesktop", Hide = "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\HideDesktopIcons\\NewStartPanel";
        public static bool CanTakeOff(Hit h) { return h.Files.Count > 0 || h.Name.StartsWith("::{"); }
        public static void TakeOff(Hit h)
        {
            bool stopped; if (h.Files.Count > 0) { System.IO.Directory.CreateDirectory(Shelf); Native.FileOp(IntPtr.Zero, 1, h.Files, Shelf, 0x8 | 0x40, out stopped); return; }
            var id = h.Name.Substring(2); using (var k = Registry.CurrentUser.CreateSubKey(Off)) if (k.GetValue(id) == null) k.SetValue(id, Core.Pack(Core.Read(Registry.CurrentUser, Hide, id)));
            using (var k = Registry.CurrentUser.CreateSubKey(Hide)) k.SetValue(id, 1); Refresh();
        }
        static void Refresh() { Native.SHChangeNotify(0x8000000, 0x1000, IntPtr.Zero, IntPtr.Zero); }
        // What is off now: the file or the id, and its name.
        public static Dictionary<string, string> TakenOff()
        {
            var d = new Dictionary<string, string>(); if (System.IO.Directory.Exists(Shelf)) foreach (var f in System.IO.Directory.GetFileSystemEntries(Shelf)) d[f] = f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".url", StringComparison.OrdinalIgnoreCase) ? System.IO.Path.GetFileNameWithoutExtension(f) : System.IO.Path.GetFileName(f);
            using (var k = Registry.CurrentUser.OpenSubKey(Off)) if (k != null) foreach (var n in k.GetValueNames()) d[n] = Core.Read(Registry.ClassesRoot, "CLSID\\" + n, "") as string ?? "A Windows icon"; return d;
        }
        public static bool PutBack(string what)
        {
            if (!what.StartsWith("{")) { bool stopped; return Native.FileOp(IntPtr.Zero, 1, new[] { what }, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), 0x8 | 0x40, out stopped); }
            using (var k = Registry.CurrentUser.CreateSubKey(Off)) using (var h = Registry.CurrentUser.CreateSubKey(Hide)) { var old = Core.Unpack(k.GetValue(what) as string); if (old == null) h.DeleteValue(what, false); else h.SetValue(what, old); k.DeleteValue(what, false); } Refresh(); return true;
        }
        public static void PutAllBack() { foreach (var x in TakenOff().Keys) try { PutBack(x); } catch { } try { System.IO.Directory.Delete(Shelf); } catch { } } // only an empty folder goes

        // Every icon as "x|y|name", for the way back.
        public static string[] Spots() { var l = Read(View()); Free(l); return l.Select(s => s.At.X + "|" + s.At.Y + "|" + s.Name).ToArray(); }
        public static int IconSize { get { int m, s; View().GetViewModeAndIconSize(out m, out s); return s; } }

        public static void TurnOn(RegistryKey b)
        {
            if (b.GetValue("size") == null) { var v = View(); uint f; v.GetCurrentFolderFlags(out f); b.SetValue("flags", (int)(f & (AutoArrange | Snap))); var gap = new Native.POINT(); v.GetSpacing(ref gap); b.SetValue("gap", gap.X + "|" + gap.Y); b.SetValue("spots", Spots()); b.SetValue("size", IconSize); }
            Lay();
        }
        public static void TurnOff(RegistryKey b)
        {
            lock (gate) try
                {
                    var v = View(); v.SetCurrentFolderFlags(AutoArrange | Snap, 0); v.SetViewModeAndIconSize(1, (int)b.GetValue("size"));
                    var was = (b.GetValue("spots") as string[] ?? new string[0]).Select(x => x.Split(new[] { '|' }, 3)).GroupBy(x => x[2]).ToDictionary(x => x.Key, x => new Native.POINT { X = int.Parse(x.First()[0]), Y = int.Parse(x.First()[1]) });
                    // Windows spaces its own grid a little differently after a size change, so the places stretch along with it.
                    var gap = new Native.POINT(); v.GetSpacing(ref gap); var old = (b.GetValue("gap") as string ?? "0|0").Split('|').Select(int.Parse).ToArray(); double kx = old[0] > 0 && gap.X > 0 ? (double)gap.X / old[0] : 1, ky = old[1] > 0 && gap.Y > 0 ? (double)gap.Y / old[1] : 1;
                    var all = Read(v); try { var l = all.Where(x => was.ContainsKey(x.Name)).ToList(); Put(v, l, l.Select(x => new Native.POINT { X = (int)(was[x.Name].X * kx), Y = (int)(was[x.Name].Y * ky) }).ToList()); } finally { Free(all); }
                    v.SetCurrentFolderFlags(AutoArrange | Snap, (uint)(int)b.GetValue("flags"));
                }
                catch (Exception) { } // no desktop to put back, so undo and uninstall must still go on
            Registry.CurrentUser.DeleteSubKeyTree(Cells, false);
        }
    }
}
