using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Remixer
{
    // Gives a game the room of everything around it. The game itself is never opened, changed or closed: anti-cheat could take that the wrong way.
    public static class Boost
    {
        static readonly string[] browsers = { "msedge.exe", "chrome.exe", "opera.exe", "firefox.exe", "brave.exe" }; // Windows sometimes lists these as games
        // The games Windows itself has noticed, by file name.
        static HashSet<string> Games()
        {
            var s = new HashSet<string>(StringComparer.OrdinalIgnoreCase); using (var all = Registry.CurrentUser.OpenSubKey("System\\GameConfigStore\\Children")) if (all != null) foreach (var n in all.GetSubKeyNames()) using (var k = all.OpenSubKey(n)) { var p = k.GetValue("MatchedExeFullPath") as string; if (!string.IsNullOrEmpty(p)) s.Add(p.Substring(p.LastIndexOf('\\') + 1)); }
            s.ExceptWith(browsers); return s;
        }
        static bool IsGame(HashSet<string> games, string name) { return name != null && (games.Contains(name) || name.StartsWith("Roblox", StringComparison.OrdinalIgnoreCase)); }
        static string Front(List<Native.Proc> all) { int pid; Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out pid); return all.Where(p => p.Pid == pid).Select(p => p.Name).FirstOrDefault(); }
        static int Mine { get { return Native.SessionOf(Process.GetCurrentProcess().Id); } }

        // "Free up": background apps of this account hand back what they don't need right now; Windows reads it back when they do. Never the app in front, and never a game.
        public static double FreeUp()
        {
            double was = Native.Memory().ullAvailPhys; int mine = Mine; var all = Native.Processes(); var front = Front(all); var games = Games();
            foreach (var p in all) if (p.Session == mine && p.Name != front && !IsGame(games, p.Name)) Native.Squeeze(p.Pid);
            System.Threading.Thread.Sleep(1500); return Math.Max(0, Native.Memory().ullAvailPhys - was);
        }

        // An app that did next to nothing since the last time, and isn't in front, gives its memory back.
        static Dictionary<int, long> worked = new Dictionary<int, long>(); static string wasFront; static long at;
        static void Shrink(List<Native.Proc> all, string front, HashSet<string> games)
        {
            int mine = Mine; var next = new Dictionary<int, long>(); long now = DateTime.UtcNow.Ticks, little = (now - at) / 100; // 1% of one processor core, in the same unit as Time
            foreach (var p in all)
            {
                long was; next[p.Pid] = p.Time; if (p.Session != mine || p.Full < 20 << 20 || p.Name == front || p.Name == wasFront || IsGame(games, p.Name)) continue;
                if (worked.TryGetValue(p.Pid, out was) && p.Time - was < little) Native.Squeeze(p.Pid);
            }
            worked = next; wasFront = front; at = now;
        }

        // ---- Game boost
        [StructLayout(LayoutKind.Sequential)] struct THROTTLE { public uint Version, Control, State; }
        [DllImport("kernel32.dll")] static extern bool SetProcessInformation(IntPtr h, int what, ref THROTTLE t, int size);
        [DllImport("kernel32.dll")] static extern bool GetProcessInformation(IntPtr h, int what, ref THROTTLE t, int size);
        // Efficiency mode, like in Task Manager: the processor and the graphics chip share one heat budget, so what background apps leave goes to the game. An app that set it itself keeps its own choice.
        static bool Calm(int pid, bool on)
        {
            var h = Native.OpenProcess(0x1200, false, pid); if (h == IntPtr.Zero) return false;
            try { var t = new THROTTLE { Version = 1 }; if (on && (!GetProcessInformation(h, 4, ref t, 12) || t.Control != 0)) return false; t.Control = t.State = on ? 1u : 0u; return SetProcessInformation(h, 4, ref t, 12); } finally { Native.CloseHandle(h); }
        }
        static readonly HashSet<int> calm = new HashSet<int>(), left = new HashSet<int>(); static bool on; static int turn; static readonly object one = new object();
        const string Best = "Best performance", Kept = "PowerModeBeforeGame", KeptSaver = "EnergySaverBeforeGame";

        // The Dock calls this every 10 seconds, on a background thread.
        public static void Look(bool full)
        {
            bool boost = Opt.Is("boost", "On"), small = Opt.Is("idle", "On"); if (!boost && !small && !on) return;
            lock (one)
            {
                var all = Native.Processes(); var front = Front(all); var games = Games();
                if (!boost || front == null || browsers.Contains(front, StringComparer.OrdinalIgnoreCase) || !full && !IsGame(games, front)) { if (on) End(); if (small && ++turn % 3 == 0) Shrink(all, front, games); return; }
                if (!on)
                {
                    on = true; var mode = More.Mode; if (mode != null && mode != Best) { using (var k = Registry.CurrentUser.CreateSubKey(Core.AppKey)) { k.SetValue(Kept, More.Chosen); if (More.Saving) k.SetValue(KeptSaver, 1); } More.Mode = Best; }
                }
                Shrink(all, front, games); int mine = Mine; var loud = new HashSet<string>(More.Players().Where(p => p.File != null).Select(p => p.File), StringComparer.OrdinalIgnoreCase); var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                foreach (var p in all)
                {
                    bool keep = p.Name == front || loud.Contains(p.Name); if (keep && calm.Remove(p.Pid)) Calm(p.Pid, false); // music and voice chat stay at full speed
                    if (keep || p.Session != mine || calm.Contains(p.Pid) || left.Contains(p.Pid) || IsGame(games, p.Name) && !p.Name.StartsWith("RobloxStudio", StringComparison.OrdinalIgnoreCase)) continue; // Studio behind a game is a background app
                    var path = Native.PathOf(p.Pid); if (path != null && path != Core.ExePath && !path.StartsWith(win, StringComparison.OrdinalIgnoreCase) && Calm(p.Pid, true)) calm.Add(p.Pid); else left.Add(p.Pid);
                }
            }
        }
        public static void End()
        {
            lock (one) { foreach (var p in calm) Calm(p, false); calm.Clear(); left.Clear(); on = false; PowerBack(); }
        }
        // Also runs after a crash of the Dock, so the power mode never stays changed.
        public static void PowerBack()
        {
            var was = Core.Read(Registry.CurrentUser, Core.AppKey, Kept) as string; if (was == null) return; if (More.Mode == Best) More.Mode = was; using (var k = Registry.CurrentUser.CreateSubKey(Core.AppKey)) { k.DeleteValue(Kept, false); if (k.GetValue(KeptSaver) != null) { More.Saving = true; k.DeleteValue(KeptSaver, false); } }
        }
    }
}
