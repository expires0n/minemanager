using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Xml.Linq;
using Microsoft.Win32;

namespace MineManager
{
    internal class ShellExtension
    {
        public string Name = "";
        public string Clsid = "";
        public string Dll = "";
        public string Company = "";
        public string HandlerKey = "";
        public string Scope = "Machine";
        public string View = "64-bit";
        public string Package = "";
        public bool Packaged;
        public bool Microsoft;
        public bool Missing;
        public bool Blocked;
        public string BlockLocation = "";
    }

    /// <summary>
    /// Classic Explorer context-menu handlers, their CLSID server and the
    /// per-user/per-machine block list. Packaged context-menu verbs are read
    /// best-effort from Appx manifests; disabling them is the same block-list
    /// write and can be ignored by a package that owns its own menu.
    /// </summary>
    internal static class ShellExt
    {
        private static readonly string[] HandlerRoots = new string[]
        {
            @"Software\Classes\*\shellex\ContextMenuHandlers",
            @"Software\Classes\AllFilesystemObjects\shellex\ContextMenuHandlers",
            @"Software\Classes\Directory\shellex\ContextMenuHandlers",
            @"Software\Classes\Directory\Background\shellex\ContextMenuHandlers",
            @"Software\Classes\Folder\shellex\ContextMenuHandlers",
            @"Software\Classes\Drive\shellex\ContextMenuHandlers"
        };

        private static string UndoFile { get { return Path.Combine(AuditIo.DataDir, "shell-ext-undo.tsv"); } }

        public static List<ShellExtension> Scan(bool includeMicrosoft)
        {
            List<ShellExtension> list = new List<ShellExtension>();
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            ScanHive(RegistryHive.LocalMachine, RegistryView.Registry64, "Machine", "64-bit", list, seen);
            if (Environment.Is64BitOperatingSystem)
                ScanHive(RegistryHive.LocalMachine, RegistryView.Registry32, "Machine", "32-bit", list, seen);
            ScanHive(RegistryHive.CurrentUser, RegistryView.Default, "User", "current", list, seen);

            List<ShellExtension> filtered = new List<ShellExtension>();
            for (int i = 0; i < list.Count; i++)
            {
                if (!includeMicrosoft && list[i].Microsoft) continue;
                filtered.Add(list[i]);
            }
            filtered.Sort(delegate(ShellExtension a, ShellExtension b)
            {
                int c = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                if (c != 0) return c;
                return string.Compare(a.Clsid, b.Clsid, StringComparison.OrdinalIgnoreCase);
            });
            return filtered;
        }

        private static void ScanHive(RegistryHive hive, RegistryView view, string scope, string viewName,
            List<ShellExtension> list, Dictionary<string, bool> seen)
        {
            for (int r = 0; r < HandlerRoots.Length; r++)
            {
                string root = HandlerRoots[r];
                using (RegistryKey classes = Open(hive, view, @"Software\Classes"))
                {
                    if (classes == null) continue;
                    string sub = root.Substring(@"Software\Classes\".Length);
                    using (RegistryKey handlers = classes.OpenSubKey(sub))
                    {
                        if (handlers == null) continue;
                        string[] names = null;
                        try { names = handlers.GetSubKeyNames(); } catch { }
                        if (names == null) continue;
                        for (int n = 0; n < names.Length; n++)
                        {
                            using (RegistryKey h = handlers.OpenSubKey(names[n]))
                            {
                                if (h == null) continue;
                                string clsid = Reg.Str(h, "");
                                if (!LooksLikeClsid(clsid) && LooksLikeClsid(names[n])) clsid = names[n];
                                if (!LooksLikeClsid(clsid))
                                {
                                    string alt = Reg.Str(h, "CLSID");
                                    if (LooksLikeClsid(alt)) clsid = alt;
                                }
                                if (!LooksLikeClsid(clsid)) continue;
                                string keyId = (scope + "|" + viewName + "|" + names[n] + "|" + clsid).ToLowerInvariant();
                                if (seen.ContainsKey(keyId)) continue;
                                seen[keyId] = true;

                                ShellExtension e = new ShellExtension();
                                e.Clsid = clsid.ToUpperInvariant();
                                e.Scope = scope;
                                e.View = viewName;
                                e.HandlerKey = "HKEY_" + (hive == RegistryHive.LocalMachine ? "LOCAL_MACHINE" :
                                    (hive == RegistryHive.CurrentUser ? "CURRENT_USER" : "USERS")) +
                                    "\\" + (view == RegistryView.Registry32 ? "WOW6432Node\\" : "") + root + "\\" + names[n];
                                e.Name = names[n];
                                Resolve(e, classes, hive, view);
                                BlockState(e, classes, hive, view);
                                list.Add(e);
                            }
                        }
                    }
                }
            }
        }

        private static void Resolve(ShellExtension e, RegistryKey classes, RegistryHive hive, RegistryView view)
        {
            using (RegistryKey c = classes.OpenSubKey(@"CLSID\" + e.Clsid))
            {
                if (c == null)
                {
                    e.Missing = true;
                    return;
                }
                string friendly = Reg.Str(c, "");
                if (friendly.Length > 0 && !friendly.StartsWith("@", StringComparison.Ordinal)) e.Name = friendly;
                using (RegistryKey s = c.OpenSubKey("InprocServer32"))
                {
                    if (s != null)
                    {
                        e.Dll = Environment.ExpandEnvironmentVariables(Reg.Str(s, ""));
                        if (e.Dll.Length > 0 && !Path.IsPathRooted(e.Dll))
                        {
                            string sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
                            e.Dll = Path.Combine(sys, e.Dll);
                        }
                    }
                }
                if (e.Dll.Length == 0)
                {
                    using (RegistryKey s = c.OpenSubKey("LocalServer32"))
                        if (s != null) e.Dll = Environment.ExpandEnvironmentVariables(Reg.Str(s, ""));
                }
            }
            if (e.Dll.Length > 0)
            {
                if (!File.Exists(e.Dll)) e.Missing = true;
                try
                {
                    FileVersionInfo vi = FileVersionInfo.GetVersionInfo(e.Dll);
                    e.Company = vi.CompanyName ?? "";
                    if (e.Company.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) >= 0) e.Microsoft = true;
                    if (e.Microsoft && e.Name == e.Clsid && !string.IsNullOrEmpty(vi.FileDescription))
                        e.Name = vi.FileDescription;
                }
                catch { }
            }
        }

        private static void BlockState(ShellExtension e, RegistryKey classes, RegistryHive hive, RegistryView view)
        {
            // A block in either hive makes the handler disappear for the user.
            using (RegistryKey b = Open(RegistryHive.CurrentUser, RegistryView.Default,
                @"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked"))
            {
                if (Matches(b, e.Clsid))
                {
                    e.Blocked = true;
                    e.BlockLocation = "HKCU";
                    return;
                }
            }
            using (RegistryKey b = Open(hive, view,
                @"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked"))
            {
                if (Matches(b, e.Clsid))
                {
                    e.Blocked = true;
                    e.BlockLocation = hive == RegistryHive.LocalMachine ? "HKLM" : "HKCU";
                }
            }
        }

        private static bool Matches(RegistryKey b, string clsid)
        {
            if (b == null) return false;
            try
            {
                string[] names = b.GetValueNames();
                for (int i = 0; i < names.Length; i++)
                {
                    if (string.Equals(names[i], clsid, StringComparison.OrdinalIgnoreCase)) return true;
                    string data = b.GetValue(names[i]) as string;
                    if (data != null && string.Equals(data.Trim(), clsid, StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            catch { }
            return false;
        }

        private static bool LooksLikeClsid(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            s = s.Trim();
            return s.Length >= 38 && s[0] == '{' && s[s.Length - 1] == '}';
        }

        private static RegistryKey Open(RegistryHive hive, RegistryView view, string path)
        {
            try
            {
                RegistryKey root = RegistryKey.OpenBaseKey(hive, view);
                if (root == null) return null;
                RegistryKey key = root.OpenSubKey(path);
                root.Close();
                return key;
            }
            catch { return null; }
        }

        private static RegistryKey OpenWritable(RegistryHive hive, RegistryView view, string path)
        {
            try
            {
                RegistryKey root = RegistryKey.OpenBaseKey(hive, view);
                if (root == null) return null;
                RegistryKey key = root.CreateSubKey(path);
                root.Close();
                return key;
            }
            catch { return null; }
        }

        /// <summary>Adds or removes one block-list value and records the exact prior value.</summary>
        public static bool SetBlocked(ShellExtension e, bool blocked, out string error, out string detail)
        {
            error = "";
            detail = "";
            if (e == null || !LooksLikeClsid(e.Clsid))
            {
                error = L.T("No valid shell extension is selected.");
                return false;
            }
            RegistryHive hive = e.Scope == "User" || e.Packaged ||
                (!blocked && e.BlockLocation == "HKCU") ? RegistryHive.CurrentUser : RegistryHive.LocalMachine;
            RegistryView view = hive == RegistryHive.CurrentUser ? RegistryView.Default :
                (e.View == "32-bit" ? RegistryView.Registry32 : RegistryView.Registry64);
            string path = @"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked";

            RegistryKey key = null;
            try
            {
                key = OpenWritable(hive, view, path);
                if (key == null)
                {
                    error = L.T("The shell extension block list could not be opened.");
                    return false;
                }
                string valueName = null;
                string[] names = key.GetValueNames();
                for (int i = 0; i < names.Length; i++)
                {
                    if (string.Equals(names[i], e.Clsid, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals((key.GetValue(names[i]) as string ?? "").Trim(), e.Clsid,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        valueName = names[i];
                        break;
                    }
                }
                if (blocked && valueName != null)
                {
                    error = L.T("This shell extension is already blocked.");
                    return false;
                }
                if (!blocked && valueName == null)
                {
                    error = L.T("This shell extension is not blocked.");
                    return false;
                }

                string kind = "String";
                string prior = "";
                bool had = valueName != null;
                if (had)
                {
                    prior = ReadRaw(key, valueName, out kind);
                }
                string op = blocked ? "block" : "unblock";
                string record = "S\t" + op + "\t" + e.Clsid + "\t" + (had ? "1" : "0") +
                    "\t" + kind + "\t" + AuditIo.Esc(prior) + "\t" +
                    (hive == RegistryHive.LocalMachine ? "HKLM" : "HKCU") + "\t" + view;
                string backup = AuditIo.BackupKey(hive == RegistryHive.LocalMachine ? "HKLM" : "HKCU", path,
                    "shell-extensions-blocked");

                if (blocked)
                {
                    key.SetValue(e.Clsid, "", RegistryValueKind.String);
                }
                else
                {
                    if (!had)
                    {
                        error = L.T("This shell extension is not blocked.");
                        return false;
                    }
                    key.DeleteValue(valueName, false);
                }

                if (!AuditIo.Append(UndoFile, record, out error))
                {
                    // Put the block list back exactly as it was.
                    if (had) WriteRaw(key, valueName, kind, prior);
                    else key.DeleteValue(e.Clsid, false);
                    return false;
                }
                e.Blocked = blocked;
                e.BlockLocation = hive == RegistryHive.LocalMachine ? "HKLM" : "HKCU";
                detail = blocked
                    ? L.F("Blocked {0}. Restart Explorer to apply it. Backup: {1}", e.Name,
                        backup.Length > 0 ? backup : L.T("not created"))
                    : L.F("Unblocked {0}. Restart Explorer to apply it. Backup: {1}", e.Name,
                        backup.Length > 0 ? backup : L.T("not created"));
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            finally
            {
                if (key != null) key.Close();
            }
        }

        private static string ReadRaw(RegistryKey key, string name, out string kind)
        {
            kind = "String";
            try
            {
                RegistryValueKind k = key.GetValueKind(name);
                kind = k.ToString();
                object o = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (k == RegistryValueKind.Binary && o is byte[])
                    return Convert.ToBase64String((byte[])o);
                return o == null ? "" : Convert.ToString(o);
            }
            catch { return ""; }
        }

        private static void WriteRaw(RegistryKey key, string name, string kind, string value)
        {
            RegistryValueKind k = RegistryValueKind.String;
            try { k = (RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), kind); }
            catch { }
            if (k == RegistryValueKind.Binary)
            {
                try { key.SetValue(name, Convert.FromBase64String(value ?? ""), k); }
                catch { key.SetValue(name, new byte[0], k); }
            }
            else if (k == RegistryValueKind.DWord)
            {
                int n;
                if (!int.TryParse(value, out n)) n = 0;
                key.SetValue(name, n, k);
            }
            else
            {
                key.SetValue(name, value ?? "", k);
            }
        }

        public static bool UndoLast(out string message)
        {
            message = "";
            string[] lines = AuditIo.ReadLines(UndoFile);
            int last = lines.Length - 1;
            while (last >= 0 && string.IsNullOrWhiteSpace(lines[last])) last--;
            if (last < 0)
            {
                message = L.T("No shell extension change to undo.");
                return false;
            }
            string[] p = lines[last].Split('\t');
            if (p.Length < 8 || p[0] != "S" || !LooksLikeClsid(p[2]))
            {
                message = L.T("The last shell extension undo record is not recognized.");
                return false;
            }
            string clsid = p[2];
            bool had = p[3] == "1";
            string kind = p[4];
            string value = AuditIo.Unesc(p[5]);
            RegistryHive hive = p[6] == "HKLM" ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;
            RegistryView view = RegistryView.Default;
            if (p[7] == "Registry32") view = RegistryView.Registry32;
            else if (p[7] == "Registry64") view = RegistryView.Registry64;
            RegistryKey key = OpenWritable(hive, view,
                @"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked");
            if (key == null)
            {
                message = L.T("The shell extension block list could not be opened.");
                return false;
            }
            try
            {
                if (had) WriteRaw(key, clsid, kind, value);
                else key.DeleteValue(clsid, false);
                message = L.F("Previous shell extension state restored for {0}.", clsid);
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return false;
            }
            finally { key.Close(); }

            List<string> keep = new List<string>();
            for (int i = 0; i < lines.Length; i++) if (i != last && lines[i].Trim().Length > 0) keep.Add(lines[i]);
            string error;
            if (!AuditIo.Rewrite(UndoFile, keep, out error))
                message += " " + L.F("The undo record could not be updated: {0}", error);
            return true;
        }

        private static bool HasValue(RegistryKey key, string name)
        {
            try
            {
                string[] names = key.GetValueNames();
                for (int i = 0; i < names.Length; i++)
                    if (string.Equals(names[i], name, StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch { }
            return false;
        }

        public static bool RestartExplorer(out string error)
        {
            error = "";
            try
            {
                string kill = Paths.Resolve("taskkill.exe");
                if (kill.Length > 0)
                {
                    RunResult rr = ProcRunner.Run(kill, "/F /IM explorer.exe", 20, null, null);
                    if (!rr.Success && rr.ExitCode != 128)
                    {
                        error = L.F("Explorer could not be stopped: {0}", WinErr.Explain(rr.ExitCode));
                        return false;
                    }
                }
                string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                ProcessStartInfo psi = new ProcessStartInfo(explorer);
                psi.UseShellExecute = true;
                Process.Start(psi);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Best-effort inventory of packaged Explorer context-menu verbs. Appx
        /// manifests live in ACL-protected WindowsApps; unreadable packages are
        /// skipped and reported through the return note.
        /// </summary>
        public static List<ShellExtension> ScanPackaged(out string note)
        {
            note = "";
            List<ShellExtension> list = new List<ShellExtension>();
            string error;
            List<StoreApp> packages = StoreApps.List(out error);
            if (error.Length > 0)
            {
                note = error;
                return list;
            }
            int skipped = 0;
            for (int i = 0; i < packages.Count; i++)
            {
                StoreApp p = packages[i];
                if (string.IsNullOrEmpty(p.Location)) continue;
                string manifest = Path.Combine(p.Location, "AppxManifest.xml");
                if (!File.Exists(manifest)) continue;
                try
                {
                    XDocument doc = XDocument.Load(manifest);
                    foreach (XElement verb in doc.Descendants())
                    {
                        if (verb.Name.LocalName != "Verb") continue;
                        string clsid = (string)verb.Attribute("Clsid");
                        if (!LooksLikeClsid(clsid)) continue;
                        string id = (string)verb.Attribute("Id");
                        ShellExtension e = new ShellExtension();
                        e.Name = string.IsNullOrEmpty(id) ? p.Name : id;
                        e.Clsid = clsid.ToUpperInvariant();
                        e.Scope = "User";
                        e.View = "packaged";
                        e.Package = p.Name;
                        e.Packaged = true;
                        e.Dll = p.Location;
                        e.HandlerKey = manifest;
                        e.Microsoft = (p.Publisher ?? "").IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) >= 0;
                        using (RegistryKey b = Open(RegistryHive.CurrentUser, RegistryView.Default,
                            @"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked"))
                        {
                            if (Matches(b, e.Clsid)) { e.Blocked = true; e.BlockLocation = "HKCU"; }
                        }
                        list.Add(e);
                    }
                }
                catch { skipped++; }
            }
            if (skipped > 0) note = L.F("{0} package manifest(s) could not be read.", skipped);
            return list;
        }
    }
}
