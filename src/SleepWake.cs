using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml.Linq;

namespace MineManager
{
    internal class SleepEvent
    {
        public DateTime When;
        public string TimeText = "";
        public string Source = "";
        public string Detail = "";
    }

    internal class SleepBlocker
    {
        public string Type = "";
        public string Caller = "";
        public string Display { get { return "[" + Type + "] " + Caller; } }
    }

    internal class WakeDevice
    {
        public string Name = "";
        public bool Armed;
        public bool Programmable;
    }

    internal class SleepReport
    {
        public List<SleepEvent> Events = new List<SleepEvent>();
        public List<SleepBlocker> Blockers = new List<SleepBlocker>();
        public List<WakeDevice> Devices = new List<WakeDevice>();
        public string Timers = "";
        public string Note = "";
    }

    /// <summary>
    /// Sleep and wake investigator. Reads the kernel power requests that keep the
    /// PC awake, the wake-armed devices and the last Power-Troubleshooter events.
    /// Changes are limited to wake arming and request overrides, both with an
    /// exact undo record.
    /// </summary>
    internal static class SleepWake
    {
        private static string UndoFile { get { return Path.Combine(AuditIo.DataDir, "sleep-undo.tsv"); } }

        public static SleepReport Read()
        {
            SleepReport r = new SleepReport();
            string error = "";
            string requests = RunPowerCfg("/requests", 25, out error);
            AddNote(r, error);
            r.Blockers = ParseRequests(requests);

            string armed = RunPowerCfg("/devicequery wake_armed", 25, out error);
            AddNote(r, error);
            string all = RunPowerCfg("/devicequery wake_programmable", 25, out error);
            AddNote(r, error);
            r.Devices = ParseDevices(armed, all);

            string timers = RunPowerCfg("/waketimers", 25, out error);
            AddNote(r, error);
            r.Timers = TimersText(timers);

            r.Events = ReadEvents();
            return r;
        }

        private static void AddNote(SleepReport r, string note)
        {
            if (string.IsNullOrEmpty(note)) return;
            if (r.Note.Length > 0) return;
            r.Note = L.T("Run as administrator to read sleep blockers and wake timers.");
        }

        private static string RunPowerCfg(string args, int seconds, out string error)
        {
            error = "";
            try
            {
                RunResult rr = ProcRunner.Run("powercfg.exe", args, seconds, null, null);
                if (rr.TimedOut)
                {
                    error = L.T("powercfg did not answer in time.");
                    return "";
                }
                if (rr.ExitCode != 0)
                {
                    error = L.F("powercfg {0} failed: {1}", args, WinErr.Explain(rr.ExitCode));
                    return "";
                }
                return rr.Output ?? "";
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return "";
            }
        }

        public static List<SleepBlocker> ParseRequests(string text)
        {
            List<SleepBlocker> list = new List<SleepBlocker>();
            if (string.IsNullOrEmpty(text)) return list;
            string section = "";
            string[] lines = text.Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                if (line.EndsWith(":", StringComparison.Ordinal) && line.IndexOf('[') < 0)
                {
                    section = line.Substring(0, line.Length - 1).Trim();
                    continue;
                }
                if (line.Equals("None.", StringComparison.OrdinalIgnoreCase) ||
                    line.Equals("None", StringComparison.OrdinalIgnoreCase)) continue;
                if (line.StartsWith("This command requires", StringComparison.OrdinalIgnoreCase) ||
                    line.IndexOf("requires administrator privileges", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    line.IndexOf("yönetici ayrıcalıkları", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (line.StartsWith("DISPLAY:", StringComparison.OrdinalIgnoreCase) ||
                    line.StartsWith("SYSTEM:", StringComparison.OrdinalIgnoreCase) ||
                    line.StartsWith("AWAYMODE:", StringComparison.OrdinalIgnoreCase))
                {
                    section = line.Substring(0, line.Length - 1);
                    continue;
                }
                SleepBlocker b = new SleepBlocker();
                if (line[0] == '[')
                {
                    int close = line.IndexOf(']');
                    if (close > 1)
                    {
                        b.Type = line.Substring(1, close - 1).Trim();
                        b.Caller = line.Substring(close + 1).Trim();
                    }
                }
                if (b.Caller.Length == 0)
                {
                    b.Type = section.Length > 0 ? section : "SYSTEM";
                    b.Caller = line;
                }
                if (b.Type.Length == 0) b.Type = "SYSTEM";
                if (b.Caller.Length == 0) continue;
                if (b.Caller.Equals("None", StringComparison.OrdinalIgnoreCase)) continue;
                list.Add(b);
            }
            return list;
        }

        public static List<WakeDevice> ParseDevices(string armed, string programmable)
        {
            List<WakeDevice> list = new List<WakeDevice>();
            Dictionary<string, WakeDevice> map = new Dictionary<string, WakeDevice>(StringComparer.OrdinalIgnoreCase);
            AddDevices(map, programmable, false);
            AddDevices(map, armed, true);
            foreach (WakeDevice d in map.Values) list.Add(d);
            list.Sort(delegate(WakeDevice a, WakeDevice b)
            {
                if (a.Armed != b.Armed) return a.Armed ? -1 : 1;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        private static void AddDevices(Dictionary<string, WakeDevice> map, string text, bool armed)
        {
            if (string.IsNullOrEmpty(text)) return;
            string[] lines = text.Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("The following", StringComparison.OrdinalIgnoreCase) ||
                    line.StartsWith("Following", StringComparison.OrdinalIgnoreCase) ||
                    line.IndexOf("wake", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    line.EndsWith(":", StringComparison.Ordinal)) continue;
                WakeDevice d;
                if (!map.TryGetValue(line, out d))
                {
                    d = new WakeDevice();
                    d.Name = line;
                    map[line] = d;
                }
                if (armed) d.Armed = true;
                else d.Programmable = true;
            }
        }

        private static string TimersText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            List<string> keep = new List<string>();
            string[] lines = text.Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd();
                if (line.Trim().Length == 0) continue;
                keep.Add(line.Trim());
            }
            if (keep.Count == 0) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < keep.Count && i < 30; i++) sb.AppendLine(keep[i]);
            return sb.ToString().TrimEnd();
        }

        private static List<SleepEvent> ReadEvents()
        {
            List<SleepEvent> list = new List<SleepEvent>();
            try
            {
                string xpath = "*[System[Provider[@Name='Microsoft-Windows-Power-Troubleshooter'] and EventID=1]]";
                EventLogQuery q = new EventLogQuery("System", PathType.LogName, xpath);
                q.ReverseDirection = true;
                using (EventLogReader reader = new EventLogReader(q))
                {
                    for (int n = 0; n < 12; n++)
                    {
                        EventRecord rec = reader.ReadEvent();
                        if (rec == null) break;
                        using (rec)
                        {
                            SleepEvent e = new SleepEvent();
                            e.When = rec.TimeCreated.HasValue ? rec.TimeCreated.Value.ToLocalTime() : DateTime.MinValue;
                            e.TimeText = e.When == DateTime.MinValue ? L.T("unknown time") :
                                e.When.ToString("yyyy-MM-dd HH:mm:ss", L.Culture);
                            e.Source = "Power-Troubleshooter";
                            Dictionary<string, string> data = EventData(rec);
                            string sleep = Field(data, "SleepTime");
                            string wake = Field(data, "WakeTime");
                            string source = Field(data, "WakeSourceText");
                            if (source.Length == 0) source = Field(data, "WakeSourceType");
                            e.Detail = L.F("slept {0} · woke {1}", ShortTime(sleep), ShortTime(wake));
                            if (source.Length > 0 && source != "0") e.Detail += " · " + L.F("source: {0}", source);
                            if (e.Detail.Length < 5)
                                e.Detail = SafeDescription(rec, 160);
                            list.Add(e);
                        }
                    }
                }
            }
            catch { }
            return list;
        }

        private static Dictionary<string, string> EventData(EventRecord rec)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                XDocument doc = XDocument.Parse(rec.ToXml());
                foreach (XElement d in doc.Descendants())
                {
                    if (d.Name.LocalName != "Data") continue;
                    string name = (string)d.Attribute("Name");
                    if (string.IsNullOrEmpty(name)) continue;
                    map[name] = d.Value;
                }
            }
            catch { }
            return map;
        }

        private static string Field(Dictionary<string, string> map, string key)
        {
            string v;
            return map.TryGetValue(key, out v) ? (v ?? "") : "";
        }

        private static string ShortTime(string text)
        {
            DateTime t;
            if (DateTime.TryParse(text, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t))
                return t.ToLocalTime().ToString("MM-dd HH:mm:ss", L.Culture);
            return text;
        }

        private static string SafeDescription(EventRecord rec, int max)
        {
            try
            {
                string s = rec.FormatDescription() ?? "";
                s = s.Replace("\r", " ").Replace("\n", " ").Trim();
                if (s.Length > max) s = s.Substring(0, max) + "…";
                return s;
            }
            catch { return ""; }
        }

        public static bool SetArmed(WakeDevice device, bool armed, out string error)
        {
            error = "";
            if (device == null || string.IsNullOrEmpty(device.Name))
            {
                error = L.T("No device selected.");
                return false;
            }
            if (!AuditIo.SafeArg(device.Name))
            {
                error = L.T("The device name contains an unsupported character.");
                return false;
            }
            if (!ProcRunner.IsElevated())
            {
                error = L.T("Changing wake devices requires administrator rights.");
                return false;
            }
            string command = armed ? "/deviceenablewake " : "/devicedisablewake ";
            RunResult rr = ProcRunner.Run("powercfg.exe", command + AuditIo.Quote(device.Name), 30, null, null);
            if (!rr.Success)
            {
                error = L.F("powercfg failed: {0}", WinErr.Explain(rr.ExitCode));
                return false;
            }
            string line = "D\t" + (armed ? "enable" : "disable") + "\t" + AuditIo.Esc(device.Name);
            if (!AuditIo.Append(UndoFile, line, out error))
            {
                string undo = armed ? "/devicedisablewake " : "/deviceenablewake ";
                ProcRunner.Run("powercfg.exe", undo + AuditIo.Quote(device.Name), 30, null, null);
                return false;
            }
            return true;
        }

        /// <summary>
        /// Adds a SYSTEM override for one caller, after remembering every request
        /// type that caller already had. Removing an override in powercfg deletes
        /// all request types for that caller, so the previous set is restored on
        /// undo instead of assuming it was empty.
        /// </summary>
        public static bool IgnoreSleepRequests(SleepBlocker blocker, out string error, out string detail)
        {
            error = "";
            detail = "";
            if (blocker == null || string.IsNullOrEmpty(blocker.Caller) || string.IsNullOrEmpty(blocker.Type))
            {
                error = L.T("No blocker selected.");
                return false;
            }
            if (!AuditIo.SafeArg(blocker.Caller))
            {
                error = L.T("The caller name contains an unsupported character.");
                return false;
            }
            string type = blocker.Type.ToUpperInvariant();
            if (type != "PROCESS" && type != "SERVICE" && type != "DRIVER")
            {
                type = "PROCESS";
            }
            if (!ProcRunner.IsElevated())
            {
                error = L.T("Power request overrides require administrator rights.");
                return false;
            }
            List<string> current = ReadOverrides(out error);
            if (error.Length > 0) return false;
            string previous = PreviousRequests(current, type, blocker.Caller);
            if (HasRequest(previous, "SYSTEM"))
            {
                error = L.T("This caller is already ignored for sleep requests.");
                return false;
            }
            RunResult rm = ProcRunner.Run("powercfg.exe",
                "/requestsoverride " + type + " " + AuditIo.Quote(blocker.Caller), 25, null, null);
            if (!rm.Success)
            {
                error = L.F("powercfg could not remove the old override: {0}", WinErr.Explain(rm.ExitCode));
                return false;
            }
            RunResult add = ProcRunner.Run("powercfg.exe",
                "/requestsoverride " + type + " " + AuditIo.Quote(blocker.Caller) + " SYSTEM", 25, null, null);
            if (!add.Success)
            {
                string restoreError = "";
                RestoreOverrides(type, blocker.Caller, previous, out restoreError);
                error = L.F("powercfg could not add the override: {0}", WinErr.Explain(add.ExitCode));
                return false;
            }
            string record = "O\t" + type + "\t" + AuditIo.Esc(blocker.Caller) + "\t" + AuditIo.Esc(previous);
            if (!AuditIo.Append(UndoFile, record, out error))
            {
                // The change is live; not recording it would make undo a lie.
                ProcRunner.Run("powercfg.exe", "/requestsoverride " + type + " " +
                    AuditIo.Quote(blocker.Caller), 25, null, null);
                string restoreError = "";
                RestoreOverrides(type, blocker.Caller, previous, out restoreError);
                error = L.F("The override was applied but could not be recorded: {0}", error);
                return false;
            }
            detail = L.F("SYSTEM requests from {0} are now ignored. The previous override was: {1}",
                blocker.Caller, previous.Length == 0 ? L.T("none") : previous);
            return true;
        }

        private static List<string> ReadOverrides(out string error)
        {
            error = "";
            List<string> list = new List<string>();
            RunResult rr = ProcRunner.Run("powercfg.exe", "/requestsoverride", 25, null, null);
            if (!rr.Success)
            {
                error = L.F("powercfg could not list request overrides: {0}", WinErr.Explain(rr.ExitCode));
                return list;
            }
            string section = "";
            string[] lines = (rr.Output ?? "").Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                if (line[0] == '[' && line[line.Length - 1] == ']')
                {
                    section = line.Substring(1, line.Length - 2).ToUpperInvariant();
                    continue;
                }
                if (line.Equals("None", StringComparison.OrdinalIgnoreCase)) continue;
                list.Add(section + "\t" + line);
            }
            return list;
        }

        private static string PreviousRequests(List<string> entries, string type, string caller)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < entries.Count; i++)
            {
                string[] p = entries[i].Split('\t');
                if (p.Length < 2) continue;
                if (!p[0].Equals(type, StringComparison.OrdinalIgnoreCase)) continue;
                string rest = p[1];
                int sp = rest.LastIndexOf(' ');
                if (sp <= 0) continue;
                string name = rest.Substring(0, sp).Trim();
                string request = rest.Substring(sp + 1).Trim();
                if (!name.Equals(caller, StringComparison.OrdinalIgnoreCase)) continue;
                if (request.Length == 0) continue;
                if (sb.Length > 0) sb.Append(",");
                sb.Append(request.ToUpperInvariant());
            }
            return sb.ToString();
        }

        private static bool RestoreOverrides(string type, string caller, string csv, out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(csv)) return true;
            string[] parts = csv.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string request = parts[i].Trim().ToUpperInvariant();
                if (request.Length == 0) continue;
                RunResult rr = ProcRunner.Run("powercfg.exe",
                    "/requestsoverride " + type + " " + AuditIo.Quote(caller) + " " + request, 25, null, null);
                if (!rr.Success)
                {
                    error = WinErr.Explain(rr.ExitCode);
                    return false;
                }
            }
            return true;
        }

        private static bool HasRequest(string csv, string request)
        {
            string[] parts = (csv ?? "").Split(',');
            for (int i = 0; i < parts.Length; i++)
                if (parts[i].Trim().Equals(request, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static bool UndoLast(out string message)
        {
            message = "";
            string[] lines = AuditIo.ReadLines(UndoFile);
            if (lines.Length == 0)
            {
                message = L.T("No sleep/wake change to undo.");
                return false;
            }
            int last = lines.Length - 1;
            while (last >= 0 && string.IsNullOrWhiteSpace(lines[last])) last--;
            if (last < 0)
            {
                message = L.T("No sleep/wake change to undo.");
                return false;
            }
            string[] p = lines[last].Split('\t');
            string error = "";
            if (p[0] == "D" && p.Length >= 3)
            {
                string action = p[1];
                string name = AuditIo.Unesc(p[2]);
                bool enable = action == "enable";
                if (!AuditIo.SafeArg(name))
                {
                    message = L.T("The saved device name is invalid.");
                    return false;
                }
                RunResult rr = ProcRunner.Run("powercfg.exe",
                    (enable ? "/devicedisablewake " : "/deviceenablewake ") + AuditIo.Quote(name), 30, null, null);
                if (!rr.Success)
                {
                    message = L.F("powercfg failed: {0}", WinErr.Explain(rr.ExitCode));
                    return false;
                }
                message = enable
                    ? L.F("Wake disabled again for {0}.", name)
                    : L.F("Wake enabled again for {0}.", name);
            }
            else if (p[0] == "O" && p.Length >= 4)
            {
                string type = p[1];
                string caller = AuditIo.Unesc(p[2]);
                string previous = AuditIo.Unesc(p[3]);
                if (!AuditIo.SafeArg(caller))
                {
                    message = L.T("The saved caller name is invalid.");
                    return false;
                }
                RunResult rm = ProcRunner.Run("powercfg.exe",
                    "/requestsoverride " + type + " " + AuditIo.Quote(caller), 25, null, null);
                if (!rm.Success)
                {
                    message = L.F("powercfg could not remove the override: {0}", WinErr.Explain(rm.ExitCode));
                    return false;
                }
                if (previous.Length > 0 && !RestoreOverrides(type, caller, previous, out error))
                {
                    message = L.F("The override was removed but the old state could not be restored: {0}", error);
                    return false;
                }
                message = L.F("Previous power request override restored for {0}.", caller);
            }
            else
            {
                message = L.T("The last undo record is not recognized.");
                return false;
            }
            List<string> keep = new List<string>();
            for (int i = 0; i < lines.Length; i++) if (i != last && lines[i].Trim().Length > 0) keep.Add(lines[i]);
            if (!AuditIo.Rewrite(UndoFile, keep, out error))
            {
                message += " " + L.F("The undo record could not be updated: {0}", error);
            }
            return true;
        }
    }
}
