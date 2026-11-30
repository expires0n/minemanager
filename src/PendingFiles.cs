using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace MineManager
{
    /// <summary>
    /// The PendingFileRenameOperations queue: files that could not be deleted now
    /// are removed by Session Manager before the next boot. This makes the queue
    /// visible and removable instead of silently accumulating entries.
    /// </summary>
    internal static class PendingFiles
    {
        private const string KeyPath = @"SYSTEM\CurrentControlSet\Control\Session Manager";
        private const string ValueName = "PendingFileRenameOperations";

        internal class Entry
        {
            public string Source = "";
            public string Target = "";
            public bool Delete { get { return Target.Length == 0; } }
            public string Display
            {
                get
                {
                    string s = Clean(Source);
                    return Delete ? s + "  (delete at boot)" : s + "  →  " + Clean(Target);
                }
            }
        }

        public static List<Entry> Read()
        {
            List<Entry> list = new List<Entry>();
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(KeyPath, false))
                {
                    if (k == null) return list;
                    string[] raw = k.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string[];
                    if (raw == null) return list;
                    for (int i = 0; i + 1 < raw.Length; i += 2)
                    {
                        Entry e = new Entry();
                        e.Source = raw[i] ?? "";
                        e.Target = raw[i + 1] ?? "";
                        if (e.Source.Length == 0) continue;
                        list.Add(e);
                    }
                }
            }
            catch (Exception ex) { AppLog.Exception("Reading PendingFileRenameOperations failed", ex); }
            return list;
        }

        public static int Count { get { return Read().Count; } }

        /// <summary>Queues one file for deletion at the next boot. Returns false when it was already queued.</summary>
        public static bool Queue(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string full;
            try { full = Path.GetFullPath(path); }
            catch { return false; }
            string source = @"\??\" + full;
            List<Entry> entries = Read();
            for (int i = 0; i < entries.Count; i++)
                if (string.Equals(entries[i].Source, source, StringComparison.OrdinalIgnoreCase)) return false;
            entries.Add(new Entry { Source = source, Target = "" });
            bool ok = Save(entries);
            if (ok) AppLog.Info("Queued for deletion at next boot: " + full);
            return ok;
        }

        public static bool RemoveAt(int index)
        {
            List<Entry> entries = Read();
            if (index < 0 || index >= entries.Count) return false;
            entries.RemoveAt(index);
            return Save(entries);
        }

        public static bool Clear()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(KeyPath, true))
                {
                    if (k == null) return false;
                    if (k.GetValue(ValueName, null) == null) return true;
                    k.DeleteValue(ValueName, false);
                }
                AppLog.Info("Cleared the pending delete queue.");
                return true;
            }
            catch (Exception ex) { AppLog.Exception("Clearing PendingFileRenameOperations failed", ex); return false; }
        }

        private static bool Save(List<Entry> entries)
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(KeyPath, true))
                {
                    if (k == null) return false;
                    if (entries.Count == 0)
                    {
                        k.DeleteValue(ValueName, false);
                        return true;
                    }
                    string[] raw = new string[entries.Count * 2];
                    for (int i = 0; i < entries.Count; i++)
                    {
                        raw[i * 2] = entries[i].Source;
                        raw[i * 2 + 1] = entries[i].Target;
                    }
                    k.SetValue(ValueName, raw, RegistryValueKind.MultiString);
                }
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Exception("Writing PendingFileRenameOperations failed", ex);
                return false;
            }
        }

        private static string Clean(string path)
        {
            string p = path == null ? "" : path;
            if (p.StartsWith("\\??\\", StringComparison.Ordinal)) p = p.Substring(4);
            return p;
        }
    }
}
