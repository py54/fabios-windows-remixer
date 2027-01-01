using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;

namespace Remixer
{
    // Looks at the newest GitHub release when the app opens. A new version replaces this file in place, so taskbar pins keep working.
    public static class Updater
    {
        public const string Repo = "py54/fabios-windows-remixer";
        const string Root = "https://github.com/" + Repo + "/releases/";
        public class Info { public Version Version; public string Hash; }
        public static Version Current { get { var v = Assembly.GetExecutingAssembly().GetName().Version; return new Version(v.Major, v.Minor, v.Build); } }

        static Stream Get(string url, int ms, out long size)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288;
            var r = (HttpWebRequest)WebRequest.Create(url); r.UserAgent = "FabiosWindowsRemixer"; r.Timeout = r.ReadWriteTimeout = ms;
            var a = r.GetResponse(); size = a.ContentLength; return a.GetResponseStream();
        }

        public static bool Failed;
        // Null means up to date, or that the check failed three times (then Failed is true).
        public static Info Check(bool any = false)
        {
            for (int i = 0; ; i++) try
            {
                long n; string s; using (var r = new StreamReader(Get(Root + "latest/download/version.txt", 6000, out n))) s = r.ReadToEnd();
                Failed = false; var p = s.Trim().Split(' '); var v = new Version(p[0]);
                return p.Length == 2 && p[1].Length == 64 && (any || v > Current) ? new Info { Version = v, Hash = p[1] } : null;
            }
            catch { if (i == 2) { Failed = true; return null; } Thread.Sleep(3000); }
        }

        public static void Install(Info i, Action<double> progress)
        {
            string exe = Core.Exe, fresh = exe + ".new", old = exe + ".old";
            try
            {
                long size, done = 0;
                using (var src = Get(Root + "download/v" + i.Version + "/FabiosWindowsRemixer.exe", 20000, out size))
                using (var dst = File.Create(fresh))
                {
                    var b = new byte[32768]; int n;
                    while ((n = src.Read(b, 0, b.Length)) > 0) { dst.Write(b, 0, n); done += n; if (size > 0) progress(0.95 * done / size); }
                }
                using (var sha = SHA256.Create()) using (var f = File.OpenRead(fresh))
                    if (!BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").Equals(i.Hash, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("The download was damaged.");
                progress(1); // the last moment to cancel
                if (File.Exists(old)) File.Delete(old);
                bool had = File.Exists(exe); if (had) File.Move(exe, old); // Setup also comes here, and then there may be none yet
                try { File.Move(fresh, exe); } catch { if (had) File.Move(old, exe); throw; }
            }
            catch { try { File.Delete(fresh); } catch { } throw; }
        }

        // The old file can only go once every copy of the old version has closed.
        public static void CleanUp()
        {
            ThreadPool.QueueUserWorkItem(_ => { for (int i = 0; i < 20; i++) try { if (!File.Exists(Core.Exe + ".old")) return; File.Delete(Core.Exe + ".old"); return; } catch { Thread.Sleep(500); } });
        }
    }
}
