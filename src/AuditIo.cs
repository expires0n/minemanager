using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace MineManager
{
    /// <summary>
    /// Small, shared plumbing for the read-first audit tools: exact-value undo
    /// records, timestamped file/key backups and safe command-line quoting.
    /// Nothing here changes the machine by itself.
    /// </summary>
    internal static class AuditIo
    {
        public static string RiskText(string risk)
        {
            if (risk == "high") return L.T("High");
            if (risk == "warn") return L.T("Warning");
            return L.T("Info");
        }

        public static string DataDir
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "MineManager");
                try { Directory.CreateDirectory(dir); } catch { }
                return dir;
            }
        }

        public static string BackupDir
        {
            get
            {
                string dir = Path.Combine(DataDir, "backups");
                try { Directory.CreateDirectory(dir); } catch { }
                return dir;
            }
        }

        public static string Stamp()
        {
            return DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
        }

        /// <summary>Copies a file next to the other audit backups. Empty on failure.</summary>
        public static string BackupFile(string source, string prefix)
        {
            if (string.IsNullOrEmpty(source) || !File.Exists(source)) return "";
            try
            {
                string ext = Path.GetExtension(source);
                if (ext.Length == 0) ext = ".bak";
                string file = Path.Combine(BackupDir, prefix + "-" + Stamp() + ext);
                File.Copy(source, file, true);
                return file;
            }
            catch { return ""; }
        }

        /// <summary>Exports one registry key with reg.exe into the audit backup folder.</summary>
        public static string BackupKey(string hive, string subkey, string prefix)
        {
            if (string.IsNullOrEmpty(hive) || string.IsNullOrEmpty(subkey)) return "";
            try
            {
                string file = Path.Combine(BackupDir, prefix + "-" + Stamp() + ".reg");
                string reg = Paths.Resolve("reg.exe");
                if (reg.Length == 0) return "";
                string path = hive + "\\" + subkey;
                ProcessStartInfo psi = new ProcessStartInfo(reg,
                    "export \"" + path + "\" \"" + file + "\" /y");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return "";
                    p.WaitForExit();
                    if (p.ExitCode == 0 && File.Exists(file) && new FileInfo(file).Length > 0)
                        return file;
                }
            }
            catch { }
            return "";
        }

        public static bool Append(string file, string line, out string error)
        {
            error = "";
            try
            {
                string dir = Path.GetDirectoryName(file);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.AppendAllText(file, line + Environment.NewLine, new UTF8Encoding(false));
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static string[] ReadLines(string file)
        {
            try { return File.Exists(file) ? File.ReadAllLines(file) : new string[0]; }
            catch { return new string[0]; }
        }

        public static bool Rewrite(string file, List<string> lines, out string error)
        {
            error = "";
            try
            {
                string dir = Path.GetDirectoryName(file);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllLines(file, lines.ToArray(), new UTF8Encoding(false));
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static string Esc(string value)
        {
            if (value == null) return "";
            return Uri.EscapeDataString(value);
        }

        public static string Unesc(string value)
        {
            try { return Uri.UnescapeDataString(value ?? ""); }
            catch { return value ?? ""; }
        }

        /// <summary>Rejects names that cannot be passed to a console tool without ambiguity.</summary>
        public static bool SafeArg(string value)
        {
            return value != null && value.IndexOf('"') < 0 &&
                value.IndexOf('\r') < 0 && value.IndexOf('\n') < 0;
        }

        public static string Quote(string value)
        {
            return "\"" + value + "\"";
        }
    }
}
