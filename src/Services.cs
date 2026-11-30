using System;
using System.Collections.Generic;
using System.IO;
using System.Management;
using System.Text;

namespace MineManager
{
    internal class ServiceInfo
    {
        public string Name = "";
        public string DisplayName = "";
        public string State = "";
        public string StartMode = "";
        public string Description = "";

        public bool Running { get { return string.Equals(State, "Running", StringComparison.OrdinalIgnoreCase); } }
    }

    internal static class Services
    {
        private static readonly string[] Protected =
        {
            "RpcSs", "DcomLaunch", "LSM", "Power", "PlugPlay", "Winmgmt", "BrokerInfrastructure",
            "SystemEventsBroker", "EventLog", "Schedule", "Themes", "AudioSrv", "AudioEndpointBuilder",
            "BFE", "MpsSvc", "Dhcp", "Dnscache", "nsi", "CryptSvc", "TrustedInstaller", "WaaSMedicSvc",
            "wuauserv", "gpsvc", "SamSs", "LanmanServer", "LanmanWorkstation"
        };

        private static string UndoPath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "MineManager");
                try { Directory.CreateDirectory(dir); } catch { }
                return Path.Combine(dir, "service-undo.tsv");
            }
        }

        public static bool IsProtected(string name)
        {
            for (int i = 0; i < Protected.Length; i++)
                if (string.Equals(Protected[i], name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static List<ServiceInfo> List(out string error)
        {
            error = "";
            List<ServiceInfo> list = new List<ServiceInfo>();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(
                    "SELECT Name,DisplayName,State,StartMode,Description FROM Win32_Service"))
                using (ManagementObjectCollection rows = s.Get())
                {
                    foreach (ManagementObject o in rows)
                    {
                        using (o)
                        {
                            ServiceInfo i = new ServiceInfo();
                            i.Name = P(o, "Name");
                            i.DisplayName = P(o, "DisplayName");
                            i.State = P(o, "State");
                            i.StartMode = P(o, "StartMode");
                            i.Description = P(o, "Description");
                            list.Add(i);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                AppLog.Warn("SERVICE list failed: " + ex.Message);
            }
            list.Sort(delegate(ServiceInfo a, ServiceInfo b)
            { return string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCultureIgnoreCase); });
            return list;
        }

        private static string P(ManagementBaseObject o, string name)
        {
            try
            {
                object v = o[name];
                return v == null ? "" : Convert.ToString(v);
            }
            catch { return ""; }
        }

        public static bool SetStartMode(ServiceInfo s, string mode, out string error)
        {
            error = "";
            if (s == null) { error = L.T("Select a service first."); return false; }
            if (IsProtected(s.Name)) { error = L.T("This is a protected Windows service and cannot be changed here."); return false; }
            string arg;
            if (mode == "Auto") arg = "auto";
            else if (mode == "Manual") arg = "demand";
            else if (mode == "Disabled") arg = "disabled";
            else { error = L.T("Unknown startup type."); return false; }

            try
            {
                File.AppendAllText(UndoPath, DateTime.UtcNow.ToString("o") + "\t" + s.Name + "\t" + s.StartMode + "\r\n",
                    new UTF8Encoding(true));
            }
            catch (Exception ex)
            {
                error = L.F("The undo record could not be written: {0}", ex.Message);
                return false;
            }
            RunResult r = RunSc("config \"" + s.Name.Replace("\"", "") + "\" start= " + arg);
            if (!r.Ok)
            {
                error = r.Output.Trim().Length > 0 ? r.Output.Trim() : L.F("Change failed (exit {0}).", r.ExitCode);
                AppLog.Warn("SERVICE start mode failed: " + s.Name + " -> " + mode + ": " + error);
                return false;
            }
            AppLog.Info("SERVICE start mode: " + s.Name + " " + s.StartMode + " -> " + mode);
            return true;
        }

        public static bool Control(ServiceInfo s, bool start, out string error)
        {
            error = "";
            if (s == null) { error = L.T("Select a service first."); return false; }
            if (IsProtected(s.Name)) { error = L.T("This is a protected Windows service and cannot be changed here."); return false; }
            RunResult r = RunSc((start ? "start" : "stop") + " \"" + s.Name.Replace("\"", "") + "\"");
            if (!r.Ok)
            {
                error = r.Output.Trim().Length > 0 ? r.Output.Trim() : L.F("Change failed (exit {0}).", r.ExitCode);
                AppLog.Warn("SERVICE " + (start ? "start" : "stop") + " failed: " + s.Name + ": " + error);
                return false;
            }
            AppLog.Info("SERVICE " + (start ? "started: " : "stopped: ") + s.Name);
            return true;
        }

        public static int UndoAll(out string error)
        {
            error = "";
            string path = UndoPath;
            if (!File.Exists(path)) return 0;
            string[] lines = File.ReadAllLines(path);
            int done = 0;
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                string[] p = lines[i].Split('\t');
                if (p.Length < 3) continue;
                string name = p[1];
                string old = p[2];
                if (IsProtected(name)) continue;
                string arg = old == "Auto" ? "auto" : old == "Manual" ? "demand" : old == "Disabled" ? "disabled" : "";
                if (arg.Length == 0) continue;
                RunResult r = RunSc("config \"" + name.Replace("\"", "") + "\" start= " + arg);
                if (r.Ok) done++;
                else error += name + ": " + r.Output.Trim() + "\n";
            }
            try { File.Delete(path); } catch { }
            AppLog.Info("SERVICE undo restored " + done + " services");
            return done;
        }

        private static RunResult RunSc(string args)
        {
            string sc = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "sc.exe");
            return ProcRunner.Run(sc, args, 60, null, new CancelFlag());
        }
    }
}
