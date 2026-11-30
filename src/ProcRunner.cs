using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace MineManager
{
    internal class CancelFlag
    {
        private volatile bool _cancelled;
        public bool Cancelled
        {
            get { return _cancelled; }
            set { _cancelled = value; }
        }
        public void ThrowIfCancelled() { if (_cancelled) throw new OperationCanceledException(); }
    }

    internal class RunResult
    {
        public int ExitCode;
        public bool TimedOut;
        public bool Cancelled;
        public string Output = "";
        public bool Ok { get { return !TimedOut && !Cancelled && ExitCode == 0; } }
        /// <summary>MSI convention: 3010 / 1641 mean success with a pending reboot.</summary>
        public bool NeedsReboot { get { return ExitCode == 3010 || ExitCode == 1641; } }
        public bool Success { get { return Ok || NeedsReboot; } }
    }

    /// <summary>
    /// Process helper shared by the uninstaller queue, tweaks and config actions.
    /// C# 5 / .NET 4.8 only: no async, no Process.Kill(true) (we use taskkill /T /F).
    /// </summary>
    internal static class ProcRunner
    {
        private static int _job;
        private static volatile bool _shuttingDown;
        private static readonly object _liveGate = new object();
        private static readonly List<Process> _live = new List<Process>();

        private static void Track(Process p)
        {
            if (p == null) return;
            lock (_liveGate) _live.Add(p);
        }

        private static void Untrack(Process p)
        {
            if (p == null) return;
            lock (_liveGate) _live.Remove(p);
        }

        /// <summary>
        /// The window closed in the middle of a job: stop every child tool still running so
        /// chkdsk, sfc or DISM cannot keep scanning invisibly in the background, and refuse
        /// to start new ones (a handler would otherwise launch its next step after a kill).
        /// </summary>
        public static void Shutdown()
        {
            _shuttingDown = true;
            List<Process> copy;
            lock (_liveGate) { copy = new List<Process>(_live); _live.Clear(); }
            for (int i = 0; i < copy.Count; i++) KillTree(copy[i]);
        }

        public static bool IsElevated()
        {
            try { return Native.IsAdmin(); }
            catch { return false; }
        }

        /// <summary>One global long-running job at a time (uninstall queue, tweak batch, config action).</summary>
        public static bool Busy { get { return _job != 0; } }

        public static bool TryBeginJob()
        {
            return Interlocked.CompareExchange(ref _job, 1, 0) == 0;
        }

        public static void EndJob()
        {
            Interlocked.Exchange(ref _job, 0);
        }

        public static string PowerShellPath
        {
            get
            {
                // 32-bit process on 64-bit Windows must use Sysnative, otherwise the
                // 32-bit PowerShell is loaded and DISM/Appx cmdlets are unavailable.
                string sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
                if (!Environment.Is64BitProcess && Environment.Is64BitOperatingSystem)
                {
                    string native = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Sysnative");
                    string p = Path.Combine(native, "WindowsPowerShell\\v1.0\\powershell.exe");
                    if (File.Exists(p)) return p;
                }
                return Path.Combine(sys, "WindowsPowerShell\\v1.0\\powershell.exe");
            }
        }

        public static RunResult Run(string exe, string args, int timeoutSec, Action<string> onLine, CancelFlag cancel)
        {
            return Run(exe, args, timeoutSec, onLine, cancel, false, Encoding.UTF8);
        }

        /// <summary>Runs even while the app is closing: restore steps must still finish.</summary>
        public static RunResult RunUrgent(string exe, string args, int timeoutSec, Action<string> onLine,
            CancelFlag cancel)
        {
            return Run(exe, args, timeoutSec, onLine, cancel, true, Encoding.UTF8);
        }

        /// <summary>
        /// Same runner, but with the console encoding the tool actually writes. SFC
        /// emits UTF-16LE when redirected, while DISM and CHKDSK use the OEM code
        /// page; decoding them as UTF-8 turns SFC output into NUL-separated noise.
        /// </summary>
        public static RunResult RunEncoded(string exe, string args, int timeoutSec, Action<string> onLine,
            CancelFlag cancel, Encoding outputEncoding)
        {
            return Run(exe, args, timeoutSec, onLine, cancel, false, outputEncoding);
        }

        private static RunResult Run(string exe, string args, int timeoutSec, Action<string> onLine,
            CancelFlag cancel, bool urgent, Encoding outputEncoding)
        {
            RunResult r = new RunResult();
            if (_shuttingDown && !urgent)
            {
                r.Cancelled = true;
                r.ExitCode = -1;
                r.Output = "MineManager is closing.";
                return r;
            }
            Process started = null;
            try
            {
                string resolved = Paths.Resolve(exe);
                if (resolved.Length == 0)
                {
                    r.ExitCode = -1;
                    r.Output = L.F("The executable could not be resolved safely: {0}", exe);
                    AppLog.Warn(r.Output);
                    if (onLine != null) { try { onLine(r.Output); } catch { } }
                    return r;
                }
                exe = resolved;
                AppLog.Info("RUN " + Path.GetFileName(exe) + " " + Short(args));
                ProcessStartInfo psi = new ProcessStartInfo(exe, args ?? "");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                Encoding enc = outputEncoding ?? Encoding.UTF8;
                psi.StandardOutputEncoding = enc;
                psi.StandardErrorEncoding = enc;
                // Uninstallers/legacy panels must see a desktop-sized console, not 80x25.
                psi.WindowStyle = ProcessWindowStyle.Hidden;

                using (Process p = new Process())
                {
                    p.StartInfo = psi;
                    p.EnableRaisingEvents = true;
                    StringBuilder sb = new StringBuilder();
                    object gate = new object();
                    DataReceivedEventHandler h = delegate(object s, DataReceivedEventArgs e)
                    {
                        if (e.Data == null) return;
                        lock (gate) { if (sb.Length < 200000) sb.AppendLine(e.Data); }
                        if (onLine != null) { try { onLine(e.Data); } catch { } }
                    };
                    p.OutputDataReceived += h;
                    p.ErrorDataReceived += h;
                    p.Start();
                    started = p;
                    Track(p);
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();

                    // timeoutSec < 0 means "no deadline": transactional installers (msiexec)
                    // must never be killed, a half-applied MSI is worse than a slow one.
                    int timeout = timeoutSec < 0 ? -1 : (timeoutSec == 0 ? 120 : timeoutSec);
                    DateTime deadline = timeout < 0 ? DateTime.MaxValue : DateTime.UtcNow.AddSeconds(timeout);
                    while (!p.HasExited)
                    {
                        if (cancel != null && cancel.Cancelled) { KillTree(p); r.Cancelled = true; break; }
                        if (DateTime.UtcNow > deadline) { KillTree(p); r.TimedOut = true; break; }
                        Thread.Sleep(60);
                    }
                    try { p.WaitForExit(4000); } catch { }
                    try { r.ExitCode = p.HasExited ? p.ExitCode : -1; } catch { r.ExitCode = -1; }
                    lock (gate) { r.Output = sb.ToString(); }
                }
            }
            catch (Exception ex)
            {
                r.ExitCode = -1;
                r.Output = ex.Message;
                if (onLine != null) { try { onLine(ex.Message); } catch { } }
            }
            finally
            {
                Untrack(started);
                AppLog.Info("EXIT " + r.ExitCode + (r.TimedOut ? " (timeout)" : "") +
                    (r.Cancelled ? " (cancelled)" : "") + " " + Path.GetFileName(exe));
            }
            return r;
        }

        private static string Short(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string s = text.Replace("\r", " ").Replace("\n", " ").Trim();
            return s.Length <= 240 ? s : s.Substring(0, 237) + "...";
        }

        /// <summary>
        /// Directory for generated PowerShell scripts. It is created under ProgramData
        /// and its ACL is replaced with Administrators + SYSTEM full control, so an
        /// unprivileged process running as the same user cannot swap the script between
        /// the write and the elevated execution.
        /// </summary>
        private static string SecureScriptDir()
        {
            string dir = Path.Combine(Paths.CommonFiles, "MineManager", "run");
            try
            {
                Directory.CreateDirectory(dir);
                DirectoryInfo di = new DirectoryInfo(dir);
                DirectorySecurity sec = di.GetAccessControl();
                sec.SetAccessRuleProtection(true, false);
                SecurityIdentifier admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
                SecurityIdentifier system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
                sec.AddAccessRule(new FileSystemAccessRule(admins, FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None,
                    AccessControlType.Allow));
                sec.AddAccessRule(new FileSystemAccessRule(system, FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None,
                    AccessControlType.Allow));
                di.SetAccessControl(sec);
                return dir;
            }
            catch (Exception ex)
            {
                AppLog.Warn("Could not secure the PowerShell script directory " + dir + ": " + ex.Message);
                return "";
            }
        }

        /// <summary>Runs a PowerShell script from a protected .ps1 (avoids -EncodedCommand AV heuristics).</summary>
        public static RunResult RunPowerShell(string script, int timeoutSec, Action<string> onLine, CancelFlag cancel)
        {
            string dir = SecureScriptDir();
            if (dir.Length == 0)
            {
                RunResult bad = new RunResult();
                bad.ExitCode = -1;
                bad.Output = L.T("The protected script directory could not be prepared.");
                if (onLine != null) { try { onLine(bad.Output); } catch { } }
                return bad;
            }
            string file = Path.Combine(dir, "mm-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".ps1");
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("$ProgressPreference='SilentlyContinue'");
                sb.AppendLine("[Console]::OutputEncoding=[Text.Encoding]::UTF8");
                sb.AppendLine("$ErrorActionPreference='Stop'");
                sb.AppendLine("$LASTEXITCODE=0");
                sb.AppendLine("try {");
                sb.AppendLine(script ?? "");
                sb.AppendLine("} catch {");
                sb.AppendLine("  [Console]::Error.WriteLine('MineManager: ' + $_.Exception.Message)");
                sb.AppendLine("  exit 1");
                sb.AppendLine("}");
                sb.AppendLine("if ($LASTEXITCODE -ne 0) { [Console]::Error.WriteLine('MineManager: native command exited with ' + $LASTEXITCODE); exit $LASTEXITCODE }");
                File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
                string args = "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + file + "\"";
                return Run(PowerShellPath, args, timeoutSec, onLine, cancel);
            }
            catch (Exception ex)
            {
                RunResult r = new RunResult();
                r.ExitCode = -1;
                r.Output = ex.Message;
                AppLog.Exception("Preparing the PowerShell script failed", ex);
                if (onLine != null) { try { onLine(ex.Message); } catch { } }
                return r;
            }
            finally
            {
                try { if (File.Exists(file)) File.Delete(file); } catch { }
            }
        }

        /// <summary>Runs through cmd.exe /c so shell built-ins and quoting behave like WinUtil's InvokeScript.</summary>
        public static RunResult RunShell(string command, int timeoutSec, Action<string> onLine, CancelFlag cancel)
        {
            return Run(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe"),
                "/c " + command, timeoutSec, onLine, cancel);
        }

        public static void KillTree(Process p)
        {
            try
            {
                if (p == null || p.HasExited) return;
                RunUrgent(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "taskkill.exe"),
                    "/PID " + p.Id + " /T /F", 15, null, null);
            }
            catch { }
        }

        /// <summary>Starts a detached process (legacy control panels, program uninstallers).</summary>
        public static bool StartDetached(string exe, string args, string workingDir, out string error)
        {
            error = "";
            try
            {
                string resolved = Paths.Resolve(exe);
                if (resolved.Length == 0)
                {
                    error = L.F("The executable could not be resolved safely: {0}", exe);
                    AppLog.Warn(error);
                    return false;
                }
                ProcessStartInfo psi = new ProcessStartInfo(resolved, args ?? "");
                psi.UseShellExecute = true;
                if (!string.IsNullOrEmpty(workingDir) && Directory.Exists(workingDir))
                    psi.WorkingDirectory = workingDir;
                Process.Start(psi);
                AppLog.Info("START " + Path.GetFileName(resolved) + " " + Short(args));
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static List<string> Lines(string text)
        {
            List<string> l = new List<string>();
            if (string.IsNullOrEmpty(text)) return l;
            string[] parts = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < parts.Length; i++)
                if (parts[i].Trim().Length > 0) l.Add(parts[i].TrimEnd());
            return l;
        }
    }
}
