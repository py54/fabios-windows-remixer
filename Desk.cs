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
        [ComImport, Guid("00000114-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IOleWindow { [PreserveSig] int GetWindow(out IntPtr h); }
        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IItem { void A(); void B(); [PreserveSig] int GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name); }
        // IFolderView2
        [ComImport, Guid("1AF3A467-214F-4298-908E-06B03E0B39F9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IView
        {
            void A(); void B(); void C(); [PreserveSig] int Item(int i, out IntPtr id); [PreserveSig] int ItemCount(uint flags, out int n); void F(); void G(); void H();
            [PreserveSig] int GetItemPosition(IntPtr id, out Native.POINT p); void J(); void K(); void L(); void M(); [PreserveSig] int SelectAndPositionItems(int n, [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IntPtr[] ids, [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] Native.POINT[] at, uint flags);
            void O(); void P(); void Q(); void R(); void S(); void T(); void U(); [PreserveSig] int SetCurrentFolderFlags(uint mask, uint flags); [PreserveSig] int GetCurrentFolderFlags(out uint flags);
            void X(); void Y(); void Z(); [PreserveSig] int GetItem(int i, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o); void A2(); void B2(); void C2(); void D2(); void E2(); [PreserveSig] int SetViewModeAndIconSize(int mode, int size); [PreserveSig] int GetViewModeAndIconSize(out int mode, out int size);
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeoutW(IntPtr h, uint m, IntPtr w, IntPtr l, uint flags, uint ms, out IntPtr r);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool WorkArea(int a, int b, out Native.RECT r, int f);

        const string Cells = Core.AppKey + "\\Desktop";
        const uint AutoArrange = 1, Snap = 4;
        static readonly object gate = new object(); static string laid, saved;
        class Spot { public IntPtr Id; public string Name; public Native.POINT At; }
        class Shape { public int Cols, Rows, X, Y, W, H, Icon, IconPx; }

        public static bool On { get { return Core.Read(Registry.CurrentUser, Core.AppKey + "\\Backup\\desk", "size") != null; } }

        static IView View()
        {
            object loc = 0, root = null, d, b, v; int h; ((IWindows)new ShellWindows()).FindWindowSW(ref loc, ref root, 8, out h, 1, out d); if (d == null) throw new InvalidOperationException("Windows shows no desktop.");
            var top = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837"); var iid = typeof(IBrowser).GUID; Marshal.ThrowExceptionForHR(((IProvider)d).QueryService(ref top, ref iid, out b)); Marshal.ThrowExceptionForHR(((IBrowser)b).QueryActiveShellView(out v)); return (IView)v;
        }
        static List<Spot> Read(IView v)
        {
            var l = new List<Spot>(); int n; v.ItemCount(2, out n); var iid = typeof(IItem).GUID;
            for (int i = 0; i < n; i++) { var s = new Spot(); object o; if (v.Item(i, out s.Id) != 0) continue; l.Add(s); v.GetItemPosition(s.Id, out s.At); if (v.GetItem(i, ref iid, out o) == 0) ((IItem)o).GetDisplayName(0x80018001, out s.Name); s.Name = s.Name ?? "?" + i; }
            return l;
        }
        static void Free(List<Spot> l) { foreach (var s in l) Marshal.FreeCoTaskMem(s.Id); }
        static long Tell(IView v, uint msg, int l) { IntPtr h, r; ((IOleWindow)v).GetWindow(out h); SendMessageTimeoutW(FindWindowEx(h, IntPtr.Zero, "SysListView32", null), msg, IntPtr.Zero, (IntPtr)l, 2, 3000, out r); return r.ToInt64(); }
        static void Put(IView v, List<Spot> l, List<Native.POINT> at) { if (l.Count > 0) v.SelectAndPositionItems(l.Count, l.Select(s => s.Id).ToArray(), at.ToArray(), 0x40000080); }

        // More icons than fit: the next smaller size is used, so none ends up on top of another.
        static Shape For(int icons)
        {
            var sizes = new[] { new[] { 8, 4 }, new[] { 12, 6 }, new[] { 16, 8 }, new[] { 20, 10 } }; int i = Opt.Is("cells", "Big") ? 0 : Opt.Is("cells", "Small") ? 2 : 1; while (i < 3 && sizes[i][0] * sizes[i][1] < icons) i++;
            Native.RECT a; WorkArea(0x30, 0, out a, 0); double k = Ui.Scale, dock = Core.BarsRunning ? (DockBar.IconSize + 34) * k : 0; var s = new Shape { Cols = sizes[i][0], Rows = sizes[i][1], X = a.L - Native.GetSystemMetrics(76), Y = a.T - Native.GetSystemMetrics(77) };
            s.W = (a.R - a.L) / s.Cols; s.H = (int)((a.B - a.T - dock) / s.Rows); s.Icon = (int)Math.Max(24, Math.Min(256, Math.Min(s.W * 0.6, s.H - 46 * k) / k)); s.IconPx = (int)(s.Icon * k); return s;
        }
        static string Sign(IView v, Shape s) { return s.Cols + "," + s.X + "," + s.Y + "," + s.W + "," + s.H + "," + Tell(v, 0x1033, 0); }
        static int[] CellOf(Shape s, Native.POINT p) { return new[] { (int)Math.Floor((p.X - s.X + s.IconPx / 2.0) / s.W), (int)Math.Floor((p.Y - s.Y + s.IconPx / 2.0) / s.H) }; }

        // Puts every icon in its own cell again. New ones get the first free cell.
        public static void Lay()
        {
            lock (gate)
            {
                var v = View(); var all = Read(v); try
                {
                    var s = For(all.Count); var free = new List<string>(); for (int c = 0; c < s.Cols; c++) for (int r = 0; r < s.Rows; r++) free.Add(c + "," + r);
                    var cell = new Dictionary<Spot, string>(); var order = all.OrderBy(x => x.At.X).ThenBy(x => x.At.Y).ToList();
                    using (var k = Registry.CurrentUser.CreateSubKey(Cells + "\\" + s.Cols))
                    {
                        foreach (var x in order) { var at = k.GetValue(x.Name) as string; if (at != null && free.Remove(at)) cell[x] = at; }
                        foreach (var x in order) if (!cell.ContainsKey(x) && free.Count > 0) { cell[x] = free[0]; k.SetValue(x.Name, free[0]); free.RemoveAt(0); }
                    }
                    v.SetCurrentFolderFlags(AutoArrange | Snap, 0); v.SetViewModeAndIconSize(1, s.Icon); Tell(v, 0x1035, s.H << 16 | s.W);
                    var l = cell.Keys.ToList(); Put(v, l, l.Select(x => { var p = cell[x].Split(','); return new Native.POINT { X = s.X + int.Parse(p[0]) * s.W + (s.W - s.IconPx) / 2, Y = s.Y + int.Parse(p[1]) * s.H + 2 }; }).ToList());
                    v.SetCurrentFolderFlags(Snap, Snap); laid = Sign(v, s); saved = null;
                }
                finally { Free(all); }
            }
        }

        // Remembers where you dragged things. If the screen or Windows changed the layout since, it is put right instead.
        public static void Save()
        {
            if (!On) return; lock (gate)
            {
                var v = View(); var all = Read(v); try
                {
                    var s = For(all.Count); if (laid == Sign(v, s))
                    {
                        var now = all.Select(x => new { x.Name, c = CellOf(s, x.At) }).Where(x => x.c[0] >= 0 && x.c[1] >= 0 && x.c[0] < s.Cols && x.c[1] < s.Rows).ToDictionary(x => x.Name, x => x.c[0] + "," + x.c[1]);
                        var text = string.Join("|", now.Select(x => x.Key + ">" + x.Value)); if (text == saved) return; saved = text;
                        Registry.CurrentUser.DeleteSubKeyTree(Cells + "\\" + s.Cols, false); using (var k = Registry.CurrentUser.CreateSubKey(Cells + "\\" + s.Cols)) foreach (var x in now) k.SetValue(x.Key, x.Value); return;
                    }
                }
                finally { Free(all); }
            }
            Lay();
        }

        // Every icon as "x|y|name", for the way back.
        public static string[] Spots() { var l = Read(View()); Free(l); return l.Select(s => s.At.X + "|" + s.At.Y + "|" + s.Name).ToArray(); }
        public static int IconSize { get { int m, s; View().GetViewModeAndIconSize(out m, out s); return s; } }

        public static void TurnOn(RegistryKey b)
        {
            if (b.GetValue("size") == null) { var v = View(); uint f; v.GetCurrentFolderFlags(out f); b.SetValue("flags", (int)(f & (AutoArrange | Snap))); b.SetValue("spots", Spots()); b.SetValue("size", IconSize); }
            Lay();
        }
        public static void TurnOff(RegistryKey b)
        {
            lock (gate) try
                {
                    var v = View(); v.SetCurrentFolderFlags(AutoArrange | Snap, 0); v.SetViewModeAndIconSize(1, (int)b.GetValue("size")); Tell(v, 0x1035, -1);
                    var was = (b.GetValue("spots") as string[] ?? new string[0]).Select(x => x.Split(new[] { '|' }, 3)).GroupBy(x => x[2]).ToDictionary(x => x.Key, x => new Native.POINT { X = int.Parse(x.First()[0]), Y = int.Parse(x.First()[1]) });
                    var all = Read(v); try { var l = all.Where(x => was.ContainsKey(x.Name)).ToList(); Put(v, l, l.Select(x => was[x.Name]).ToList()); } finally { Free(all); }
                    v.SetCurrentFolderFlags(AutoArrange | Snap, (uint)(int)b.GetValue("flags"));
                }
                catch (Exception) { } // no desktop to put back, so undo and uninstall must still go on
            Registry.CurrentUser.DeleteSubKeyTree(Cells, false);
        }
    }
}
