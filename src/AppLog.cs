using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace MineManager
{
    /// <summary>
    /// Persistent operation log. The in-app console is a ring buffer that disappears
    /// with the window; this file keeps the record on disk (who ran what, exit codes
    /// and failures) so a system tool can be audited afterwards.
    ///
    /// Never throws: a broken or read-only log directory must not break a cleanup or
    /// a repair. Writes are serialised and the file rotates at 4 MB.
    /// </summary>
    internal static class AppLog
    {
        private const long MaxBytes = 4L * 1024L * 1024L;
        private static readonly object Gate = new object();
        private static string _dir;

        public static string DirectoryPath
        {
            get
            {
                if (_dir != null) return _dir;
                try
                {
                    string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    _dir = Path.Combine(local, "MineManager", "logs");
                }
                catch
                {
                    try { _dir = Path.Combine(Path.GetTempPath(), "MineManager-logs"); }
                    catch { _dir = ""; }
                }
                return _dir;
            }
        }

        public static string FilePath
        {
            get
            {
                string d = DirectoryPath;
                return d.Length == 0 ? "" : Path.Combine(d, "MineManager.log");
            }
        }

        /// <summary>Creates the directory and writes the first line of this session.</summary>
        public static void Init()
        {
            try
            {
                if (DirectoryPath.Length == 0) return;
                Directory.CreateDirectory(DirectoryPath);
                Write("INFO", "MineManager " + typeof(AppLog).Assembly.GetName().Version + " started");
                Write("INFO", "user=" + Environment.UserDomainName + "\\" + Environment.UserName +
                    " elevated=" + SafeElevated() + " ots=" + SafeOts());
            }
            catch { }
        }

        private static string SafeElevated()
        {
            try { return ProcRunner.IsElevated() ? "yes" : "no"; }
            catch { return "?"; }
        }

        private static string SafeOts()
        {
            try { return SecurityContext.OverTheShoulder ? "yes" : "no"; }
            catch { return "?"; }
        }

        public static void Info(string message) { Write("INFO", message); }

        public static void Warn(string message) { Write("WARN", message); }

        public static void Error(string message) { Write("ERROR", message); }

        public static void Exception(string context, Exception ex)
        {
            if (ex == null) { Error(context); return; }
            Write("ERROR", context + ": " + ex.GetType().Name + ": " + ex.Message);
            try
            {
                string trace = ex.StackTrace;
                if (!string.IsNullOrEmpty(trace)) Write("ERROR", "  " + OneLine(trace));
            }
            catch { }
        }

        public static void Write(string level, string message)
        {
            try
            {
                string dir = DirectoryPath;
                if (dir.Length == 0) return;
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "MineManager.log");
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "\t" +
                    (level == null ? "INFO" : level) + "\t" + OneLine(message) + Environment.NewLine;
                lock (Gate)
                {
                    Rotate(file);
                    File.AppendAllText(file, line, new UTF8Encoding(false));
                }
            }
            catch { }
        }

        private static string OneLine(string text)
        {
            if (text == null) return "";
            return text.Replace("\r\n", " | ").Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        private static void Rotate(string file)
        {
            try
            {
                FileInfo fi = new FileInfo(file);
                if (!fi.Exists || fi.Length < MaxBytes) return;
                string old = file + ".1";
                if (File.Exists(old)) File.Delete(old);
                File.Move(file, old);
            }
            catch { }
        }

        public static void OpenFolder()
        {
            try
            {
                string dir = DirectoryPath;
                if (dir.Length == 0) return;
                Directory.CreateDirectory(dir);
                string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                ProcessStartInfo psi = new ProcessStartInfo(explorer, "\"" + dir + "\"");
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex) { AppLog.Exception("Opening the log folder failed", ex); }
        }
    }
}
