using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace MineManager
{
    internal class StartupEntry
    {
        public string Name;
        public string Command;
        public string Source;
        public bool Enabled;
        public bool Machine;
        public bool Folder;
        public string ApprovalPath;
        public string UserApprovalPath;
        public string ValueName;
        public RegistryHive ApprovalHive;
        public RegistryView ApprovalView;
    }

    /// <summary>
    /// Reads Run keys and Startup folders and toggles the Windows StartupApproved
    /// state. The Run value itself is never deleted, so Enable always works and no
    /// personal command line is moved into a private store.
    /// </summary>
    internal static class StartupScanner
    {
        private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string Run32Path = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
        private const string ApprovedRun = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        private const string ApprovedRun32 = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32";
        private const string ApprovedFolder = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";

        public static List<StartupEntry> Scan()
        {
            List<StartupEntry> list = new List<StartupEntry>();
            ReadRun(list, RegistryHive.CurrentUser, RegistryView.Default, RunPath,
                ApprovedRun, false, "HKCU Run");
            ReadRun(list, RegistryHive.LocalMachine, RegistryView.Registry64, RunPath,
                ApprovedRun, true, "HKLM Run");
            if (Environment.Is64BitOperatingSystem)
                ReadRun(list, RegistryHive.LocalMachine, RegistryView.Registry32, Run32Path,
                    ApprovedRun32, true, "HKLM Run (32-bit)");
            ReadFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.Startup),
                RegistryHive.CurrentUser, RegistryView.Default, false, "User startup folder");
            ReadFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup),
                RegistryHive.LocalMachine, RegistryView.Registry64, true, "Common startup folder");
            list.Sort(delegate(StartupEntry a, StartupEntry b)
            {
                int c = string.Compare(a.Source, b.Source, StringComparison.CurrentCultureIgnoreCase);
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });
            return list;
        }

        private static void ReadRun(List<StartupEntry> list, RegistryHive hive, RegistryView view,
            string runPath, string approvedPath, bool machine, string source)
        {
            try
            {
                using (RegistryKey run = RegistryKey.OpenBaseKey(hive, view).OpenSubKey(runPath, false))
                {
                    if (run == null) return;
                    string[] names = run.GetValueNames();
                    for (int i = 0; i < names.Length; i++)
                    {
                        string name = names[i];
                        if (name.Length == 0) continue;
                        string cmd = run.GetValue(name) as string;
                        if (string.IsNullOrEmpty(cmd)) continue;
                        string userApproved = approvedPath.EndsWith("Run32", StringComparison.OrdinalIgnoreCase)
                            ? ApprovedRun32 : ApprovedRun;
                        StartupEntry e = new StartupEntry();
                        e.Name = name;
                        e.Command = cmd;
                        e.Source = L.T(source);
                        e.Machine = machine;
                        e.Folder = false;
                        e.ApprovalHive = hive;
                        e.ApprovalView = view;
                        e.ApprovalPath = approvedPath;
                        e.UserApprovalPath = userApproved;
                        e.ValueName = name;
                        e.Enabled = IsEnabled(hive, view, approvedPath, name) &&
                            (!machine || IsEnabled(RegistryHive.CurrentUser, RegistryView.Default,
                                userApproved, name));
                        list.Add(e);
                    }
                }
            }
            catch (Exception ex) { AppLog.Warn("Startup scan failed for " + source + ": " + ex.Message); }
        }

        private static void ReadFolder(List<StartupEntry> list, string folder, RegistryHive hive,
            RegistryView view, bool machine, string source)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
            try
            {
                string[] files = Directory.GetFiles(folder);
                for (int i = 0; i < files.Length; i++)
                {
                    string file = files[i];
                    string name = Path.GetFileName(file);
                    if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    StartupEntry e = new StartupEntry();
                    e.Name = name;
                    e.Command = file;
                    e.Source = L.T(source);
                    e.Machine = machine;
                    e.Folder = true;
                    e.ApprovalHive = hive;
                    e.ApprovalView = view;
                    e.ApprovalPath = ApprovedFolder;
                    e.UserApprovalPath = ApprovedFolder;
                    e.ValueName = name;
                    e.Enabled = IsEnabled(hive, view, ApprovedFolder, name) &&
                        (!machine || IsEnabled(RegistryHive.CurrentUser, RegistryView.Default,
                            ApprovedFolder, name));
                    list.Add(e);
                }
            }
            catch (Exception ex) { AppLog.Warn("Startup folder scan failed for " + source + ": " + ex.Message); }
        }

        private static bool IsEnabled(RegistryHive hive, RegistryView view, string path, string name)
        {
            try
            {
                using (RegistryKey key = RegistryKey.OpenBaseKey(hive, view).OpenSubKey(path, false))
                {
                    if (key == null) return true;
                    byte[] b = key.GetValue(name) as byte[];
                    if (b == null || b.Length == 0) return true;
                    return (b[0] & 1) == 0;
                }
            }
            catch { return true; }
        }

        public static bool SetEnabled(StartupEntry e, bool enabled, out string error)
        {
            error = "";
            if (e == null) { error = L.T("Select a startup entry first."); return false; }
            try
            {
                Write(e.ApprovalHive, e.ApprovalView, e.ApprovalPath, e.ValueName, enabled);
                if (e.Machine)
                    Write(RegistryHive.CurrentUser, RegistryView.Default, e.UserApprovalPath, e.ValueName, enabled);
                AppLog.Info("STARTUP " + (enabled ? "enable " : "disable ") + e.Name + " (" + e.Source + ")");
                e.Enabled = enabled;
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                error = L.T("Administrator rights are required for this startup entry.");
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
            AppLog.Warn("STARTUP failed for " + e.Name + ": " + error);
            return false;
        }

        private static void Write(RegistryHive hive, RegistryView view, string path, string name, bool enabled)
        {
            using (RegistryKey key = RegistryKey.OpenBaseKey(hive, view).CreateSubKey(path))
            {
                byte[] b = new byte[12];
                b[0] = enabled ? (byte)2 : (byte)3;
                if (!enabled)
                {
                    byte[] stamp = BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc());
                    Array.Copy(stamp, 0, b, 4, 8);
                }
                key.SetValue(name, b, RegistryValueKind.Binary);
            }
        }
    }
}
