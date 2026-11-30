using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace MineManager
{
    internal static class Paths
    {
        public static string Win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        public static string Sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
        public static string ProgramFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        public static string ProgramFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        public static string CommonFiles = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        public static string AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        public static string LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        public static string UserProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        public static string Desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        public static string StartMenuCommon = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu);
        public static string StartMenuUser = Environment.GetFolderPath(Environment.SpecialFolder.StartMenu);
        public static string Documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

        public static string Combine(string a, string b)
        {
            if (string.IsNullOrEmpty(a)) return b;
            if (string.IsNullOrEmpty(b)) return a;
            return Path.Combine(a, b);
        }

        public static bool Exists(string p)
        {
            try { return !string.IsNullOrEmpty(p) && (File.Exists(p) || Directory.Exists(p)); }
            catch { return false; }
        }

        /// <summary>
        /// Resolves a bare executable name without letting CreateProcess search the
        /// application folder (binary planting). System32/Sysnative and absolute PATH
        /// entries are searched explicitly; a relative PATH entry is ignored.
        /// </summary>
        public static string Resolve(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return "";
            string appDir = "";
            try { appDir = Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory).TrimEnd('\\'); }
            catch { }
            try
            {
                if (Path.IsPathRooted(exe))
                {
                    string full = File.Exists(exe) ? Path.GetFullPath(exe) : "";
                    // An elevated process must never execute a file an unprivileged
                    // user can replace next to the portable EXE. This also covers
                    // the portable folder being synced or extracted by another user.
                    if (full.Length == 0 || Under(full, appDir)) return "";
                    return full;
                }
                // "sub\tool.exe" is not a bare name: resolving it through PATH
                // would silently execute a different file.
                if (exe.IndexOf('\\') >= 0 || exe.IndexOf('/') >= 0) return "";
                string name = Path.GetFileName(exe);
                List<string> dirs = new List<string>();
                dirs.Add(Sys);
                try
                {
                    if (!Environment.Is64BitProcess && Environment.Is64BitOperatingSystem)
                        dirs.Add(Path.Combine(Win, "Sysnative"));
                }
                catch { }
                dirs.Add(Win);
                dirs.Add(Path.Combine(LocalAppData, "Microsoft", "WindowsApps"));
                string path = Environment.GetEnvironmentVariable("PATH") ?? "";
                string[] parts = path.Split(';');
                for (int i = 0; i < parts.Length; i++)
                {
                    string d = parts[i].Trim().Trim('"');
                    if (d.Length == 0) continue;
                    try
                    {
                        if (!Path.IsPathRooted(d)) continue;
                        string fullDir = Path.GetFullPath(d);
                        if (Under(fullDir, appDir)) continue;
                        dirs.Add(fullDir);
                    }
                    catch { }
                }
                for (int i = 0; i < dirs.Count; i++)
                {
                    try
                    {
                        string p = Path.GetFullPath(Path.Combine(dirs[i], name));
                        if (!Under(p, appDir) && File.Exists(p)) return p;
                    }
                    catch { }
                }
            }
            catch { }
            return "";
        }

        private static bool Under(string path, string root)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(root)) return false;
            string p = path.TrimEnd('\\');
            string r = root.TrimEnd('\\');
            if (p.Equals(r, StringComparison.OrdinalIgnoreCase)) return true;
            return p.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase);
        }

        public static bool LooksLikeSystemPath(string path)
        {
            try
            {
                string p = path.TrimEnd('\\').ToLowerInvariant();
                string[] bad = new string[]
                {
                    Paths.Win.TrimEnd('\\').ToLowerInvariant(),
                    Paths.Win.TrimEnd('\\').ToLowerInvariant() + "\\system32",
                    Paths.Win.TrimEnd('\\').ToLowerInvariant() + "\\syswow64",
                    Paths.ProgramFiles.TrimEnd('\\').ToLowerInvariant(),
                    Paths.ProgramFilesX86.TrimEnd('\\').ToLowerInvariant(),
                    Paths.CommonFiles.TrimEnd('\\').ToLowerInvariant(),
                    Paths.AppData.TrimEnd('\\').ToLowerInvariant(),
                    Paths.LocalAppData.TrimEnd('\\').ToLowerInvariant(),
                    Paths.UserProfile.TrimEnd('\\').ToLowerInvariant(),
                    Paths.Documents.TrimEnd('\\').ToLowerInvariant(),
                    Paths.Desktop.TrimEnd('\\').ToLowerInvariant()
                };
                foreach (string b in bad) if (p == b) return true;
                return false;
            }
            catch { return true; }
        }
    }

    internal static class FileTools
    {
        /// <summary>Recursive folder size. Never throws.</summary>
        public static long DirSize(string root, out int files)
        {
            files = 0;
            long total = 0;
            if (!Directory.Exists(root)) return 0;
            Stack<string> stack = new Stack<string>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                string dir = stack.Pop();
                try
                {
                    FileAttributes attr = File.GetAttributes(dir);
                    if ((attr & FileAttributes.ReparsePoint) != 0) continue;
                }
                catch { continue; }

                try
                {
                    string[] fs = Directory.GetFiles(dir);
                    for (int i = 0; i < fs.Length; i++)
                    {
                        try
                        {
                            FileInfo fi = new FileInfo(fs[i]);
                            total += fi.Length;
                            files++;
                        }
                        catch { }
                    }
                }
                catch { }

                try
                {
                    string[] subs = Directory.GetDirectories(dir);
                    for (int i = 0; i < subs.Length; i++) stack.Push(subs[i]);
                }
                catch { }
            }
            return total;
        }

        /// <summary>Deletes everything inside a folder. Keeps the folder itself.</summary>
        public static long EmptyFolder(string root, out int deleted, out int errors)
        {
            int skipped;
            return EmptyFolder(root, DateTime.MinValue, out deleted, out errors, out skipped);
        }

        /// <summary>
        /// Deletes everything inside a folder, keeping the folder itself. Files that
        /// changed after the scan (modified later than <paramref name="scannedAtUtc"/>)
        /// are left alone: what was measured and approved is what gets deleted.
        /// </summary>
        public static long EmptyFolder(string root, DateTime scannedAtUtc, out int deleted,
            out int errors, out int skipped)
        {
            deleted = 0;
            errors = 0;
            skipped = 0;
            long freed = 0;
            if (!Directory.Exists(root)) return 0;
            bool checkTime = scannedAtUtc != DateTime.MinValue;

            List<string> dirs = new List<string>();
            Stack<string> stack = new Stack<string>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                string dir = stack.Pop();
                try
                {
                    FileAttributes attr = File.GetAttributes(dir);
                    if ((attr & FileAttributes.ReparsePoint) != 0) continue;
                }
                catch { continue; }
                dirs.Add(dir);

                try
                {
                    string[] fs = Directory.GetFiles(dir);
                    for (int i = 0; i < fs.Length; i++)
                    {
                        string f = fs[i];
                        try
                        {
                            if (checkTime)
                            {
                                try
                                {
                                    FileInfo fi = new FileInfo(f);
                                    if (fi.LastWriteTimeUtc > scannedAtUtc)
                                    {
                                        skipped++;
                                        continue;
                                    }
                                }
                                catch { }
                            }
                            long len = 0;
                            try { len = new FileInfo(f).Length; } catch { }
                            File.SetAttributes(f, FileAttributes.Normal);
                            File.Delete(f);
                            freed += len;
                            deleted++;
                        }
                        catch (Exception ex)
                        {
                            errors++;
                            // Only a sharing/lock violation is a candidate for deletion at
                            // boot. Access denied or a read-only volume is not; queueing
                            // those would hide the failure and grow the boot queue forever.
                            int code = ex.HResult & 0xFFFF;
                            if (ex is IOException && (code == 32 || code == 33))
                            {
                                if (!PendingFiles.Queue(f))
                                    AppLog.Warn("Could not queue locked file for deletion at boot: " + f);
                            }
                            else
                            {
                                AppLog.Warn("Could not delete " + f + " (" + ex.GetType().Name + ", " + code + ")");
                            }
                        }
                    }
                }
                catch { errors++; }

                try
                {
                    string[] subs = Directory.GetDirectories(dir);
                    for (int i = 0; i < subs.Length; i++) stack.Push(subs[i]);
                }
                catch { errors++; }
            }

            // deepest first
            for (int i = dirs.Count - 1; i >= 0; i--)
            {
                if (string.Equals(dirs[i].TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    continue;
                try { Directory.Delete(dirs[i], false); }
                catch { }
            }
            return freed;
        }

        public static long DeletePath(string path, out int errors)
        {
            errors = 0;
            try
            {
                if (File.Exists(path))
                {
                    long len = 0;
                    try { len = new FileInfo(path).Length; } catch { }
                    File.SetAttributes(path, FileAttributes.Normal);
                    File.Delete(path);
                    return len;
                }
                if (Directory.Exists(path))
                {
                    int d, e;
                    long freed = EmptyFolder(path, out d, out e);
                    errors += e;
                    try
                    {
                        File.SetAttributes(path, FileAttributes.Normal);
                        Directory.Delete(path, true);
                    }
                    catch { errors++; }
                    return freed;
                }
            }
            catch { errors++; }
            return 0;
        }

        public static long FilePatternSize(string dir, string pattern, out int count)
        {
            count = 0;
            long total = 0;
            try
            {
                if (!Directory.Exists(dir)) return 0;
                string[] fs = Directory.GetFiles(dir, pattern);
                for (int i = 0; i < fs.Length; i++)
                {
                    try { total += new FileInfo(fs[i]).Length; count++; } catch { }
                }
            }
            catch { }
            return total;
        }

        public static long DeletePattern(string dir, string pattern, out int errors)
        {
            int skipped;
            return DeletePattern(dir, pattern, DateTime.MinValue, out errors, out skipped);
        }

        /// <summary>Pattern delete with the same "changed since the scan" guard.</summary>
        public static long DeletePattern(string dir, string pattern, DateTime scannedAtUtc,
            out int errors, out int skipped)
        {
            errors = 0;
            skipped = 0;
            long freed = 0;
            bool checkTime = scannedAtUtc != DateTime.MinValue;
            try
            {
                if (!Directory.Exists(dir)) return 0;
                string[] fs = Directory.GetFiles(dir, pattern);
                for (int i = 0; i < fs.Length; i++)
                {
                    try
                    {
                        FileInfo fi = new FileInfo(fs[i]);
                        if (checkTime && fi.LastWriteTimeUtc > scannedAtUtc)
                        {
                            skipped++;
                            continue;
                        }
                        long len = fi.Length;
                        File.SetAttributes(fs[i], FileAttributes.Normal);
                        File.Delete(fs[i]);
                        freed += len;
                    }
                    catch { errors++; }
                }
            }
            catch { errors++; }
            return freed;
        }
    }
}
