using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Management;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace MineManager
{
    internal class BrowserExtension
    {
        public string Browser = "";
        public string Profile = "";
        public string Name = "";
        public string Id = "";
        public string Version = "";
        public string Source = "";
        public string Flags = "";
        public string Permissions = "";
        public string ManifestPath = "";
        public string Folder = "";
        public string PolicyHive = "";
        public string PolicyView = "";
        public string PolicyKey = "";
        public string PolicyValueName = "";
        public string PolicyRaw = "";
        public bool Forced;
        public bool Installed;
        public string Risk = "info";
    }

    internal class BrowserReport
    {
        public List<BrowserExtension> Extensions = new List<BrowserExtension>();
        public bool DomainJoined;
        public string Note = "";
    }

    /// <summary>
    /// Chromium browser extension audit. It combines installed profile
    /// manifests with the policies that force or block extensions, plus the
    /// legacy external-extension registry used by Chrome and Edge.
    /// Deleting a policy is exact-value/undo based; no browser profile is edited.
    /// </summary>
    internal static class BrowserAudit
    {
        private static string UndoFile { get { return Path.Combine(AuditIo.DataDir, "browser-policy-undo.tsv"); } }

        public static BrowserReport Scan(out string error)
        {
            error = "";
            BrowserReport r = new BrowserReport();
            r.DomainJoined = IsDomainJoined();
            List<BrowserExtension> policies = new List<BrowserExtension>();
            policies.AddRange(ScanPolicies("Chrome", @"SOFTWARE\Policies\Google\Chrome", r.DomainJoined));
            policies.AddRange(ScanPolicies("Edge", @"SOFTWARE\Policies\Microsoft\Edge", r.DomainJoined));
            policies = Dedupe(policies);
            r.Extensions.AddRange(policies);

            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string chrome = Path.Combine(local, @"Google\Chrome\User Data");
            string edge = Path.Combine(local, @"Microsoft\Edge\User Data");
            r.Extensions.AddRange(ScanProfile("Chrome", chrome, r.DomainJoined));
            r.Extensions.AddRange(ScanProfile("Edge", edge, r.DomainJoined));
            r.Extensions.AddRange(Dedupe(ScanExternal("Chrome", @"Software\Google\Chrome\Extensions", r.DomainJoined)));
            r.Extensions.AddRange(Dedupe(ScanExternal("Edge", @"Software\Microsoft\Edge\Extensions", r.DomainJoined)));

            Dictionary<string, bool> forced = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < policies.Count; i++)
                if (policies[i].Forced) forced[policies[i].Browser + "|" + policies[i].Id] = true;
            for (int i = 0; i < r.Extensions.Count; i++)
            {
                BrowserExtension e = r.Extensions[i];
                if (e.Source == "Policy") continue;
                if (forced.ContainsKey(e.Browser + "|" + e.Id))
                {
                    e.Forced = true;
                    e.Flags = Join(e.Flags, L.T("Forced by policy"));
                    if (!r.DomainJoined) e.Risk = "high";
                }
            }
            r.Extensions.Sort(delegate(BrowserExtension a, BrowserExtension b)
            {
                int c = string.Compare(a.Browser, b.Browser, StringComparison.OrdinalIgnoreCase);
                if (c != 0) return c;
                c = string.Compare(a.Profile, b.Profile, StringComparison.OrdinalIgnoreCase);
                if (c != 0) return c;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return r;
        }

        private static List<BrowserExtension> Dedupe(List<BrowserExtension> input)
        {
            List<BrowserExtension> list = new List<BrowserExtension>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < input.Count; i++)
            {
                BrowserExtension e = input[i];
                string key = e.Browser + "|" + e.Id + "|" + e.PolicyHive + "|" + e.PolicyKey + "|" +
                    e.PolicyValueName + "|" + e.PolicyRaw;
                if (!seen.Add(key)) continue;
                list.Add(e);
            }
            return list;
        }

        public static bool IsDomainJoined()
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(
                    "SELECT PartOfDomain FROM Win32_ComputerSystem"))
                {
                    foreach (ManagementObject mo in s.Get())
                    {
                        using (mo)
                        {
                            object v = mo["PartOfDomain"];
                            if (v != null && Convert.ToBoolean(v, CultureInfo.InvariantCulture)) return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        public static List<BrowserExtension> ScanPolicies(string browser, string keyPath, bool domainJoined)
        {
            List<BrowserExtension> list = new List<BrowserExtension>();
            AddPolicyHive(list, browser, keyPath, RegistryHive.LocalMachine, RegistryView.Registry64, domainJoined);
            if (Environment.Is64BitOperatingSystem)
                AddPolicyHive(list, browser, keyPath, RegistryHive.LocalMachine, RegistryView.Registry32, domainJoined);
            AddPolicyHive(list, browser, keyPath, RegistryHive.CurrentUser, RegistryView.Default, domainJoined);
            return list;
        }

        public static List<BrowserExtension> ScanPolicyKey(RegistryHive hive, RegistryView view, string keyPath,
            string browser, bool domainJoined)
        {
            List<BrowserExtension> list = new List<BrowserExtension>();
            ScanPolicyKeyInto(list, hive, view, keyPath, browser, domainJoined);
            return list;
        }

        private static void AddPolicyHive(List<BrowserExtension> list, string browser, string keyPath,
            RegistryHive hive, RegistryView view, bool domainJoined)
        {
            ScanPolicyKeyInto(list, hive, view, keyPath, browser, domainJoined);
        }

        private static void ScanPolicyKeyInto(List<BrowserExtension> list, RegistryHive hive, RegistryView view,
            string keyPath, string browser, bool domainJoined)
        {
            using (RegistryKey k = Open(hive, view, keyPath))
            {
                if (k == null) return;
                ReadForcelist(list, k, browser, hive, view, keyPath, domainJoined);
                ReadExtensionSettings(list, k, browser, hive, view, keyPath, domainJoined);
            }
        }

        private static void ReadForcelist(List<BrowserExtension> list, RegistryKey k, string browser,
            RegistryHive hive, RegistryView view, string keyPath, bool domainJoined)
        {
            string[] names = null;
            try { names = k.GetValueNames(); } catch { }
            if (names == null) return;
            for (int i = 0; i < names.Length; i++)
            {
                if (!names[i].Equals("ExtensionInstallForcelist", StringComparison.OrdinalIgnoreCase)) continue;
                string raw = Reg.Str(k, names[i]);
                string id = raw;
                int semi = raw.IndexOf(';');
                string url = "";
                if (semi >= 0)
                {
                    id = raw.Substring(0, semi).Trim();
                    url = raw.Substring(semi + 1).Trim();
                }
                if (id.Length < 8) continue;
                BrowserExtension e = PolicyRow(browser, id, "ExtensionInstallForcelist", hive, view, keyPath,
                    names[i], raw, domainJoined);
                e.Flags = Join(e.Flags, L.T("Forced install"));
                if (url.Length > 0 && !IsKnownStore(url)) e.Flags = Join(e.Flags, L.T("Non-store update URL"));
                list.Add(e);
            }
        }

        private static void ReadExtensionSettings(List<BrowserExtension> list, RegistryKey k, string browser,
            RegistryHive hive, RegistryView view, string keyPath, bool domainJoined)
        {
            string json = Reg.Str(k, "ExtensionSettings");
            if (string.IsNullOrEmpty(json)) return;
            Dictionary<string, object> root = ParseJsonObject(json);
            if (root == null) return;
            foreach (KeyValuePair<string, object> pair in root)
            {
                string id = pair.Key;
                if (id == "*" || id.Length < 8) continue;
                Dictionary<string, object> settings = pair.Value as Dictionary<string, object>;
                if (settings == null) continue;
                string mode = JsonString(settings, "installation_mode");
                if (mode != "force_installed" && mode != "blocked") continue;
                BrowserExtension e = PolicyRow(browser, id, "ExtensionSettings", hive, view, keyPath,
                    "ExtensionSettings", json, domainJoined);
                e.Flags = Join(e.Flags, mode == "force_installed" ? L.T("Forced install") : L.T("Blocked by policy"));
                e.Forced = mode == "force_installed";
                list.Add(e);
            }
        }

        private static BrowserExtension PolicyRow(string browser, string id, string valueName, RegistryHive hive,
            RegistryView view, string keyPath, string rawName, string raw, bool domainJoined)
        {
            BrowserExtension e = new BrowserExtension();
            e.Browser = browser;
            e.Profile = L.T("All profiles");
            e.Id = id.ToLowerInvariant();
            e.Name = L.T("Extension policy") + " · " + id;
            e.Source = "Policy";
            e.Version = "";
            e.PolicyHive = hive == RegistryHive.LocalMachine ? "HKLM" : "HKCU";
            e.PolicyView = view.ToString();
            e.PolicyKey = keyPath;
            e.PolicyValueName = rawName;
            e.PolicyRaw = raw;
            e.Forced = true;
            e.Risk = domainJoined ? "warn" : "high";
            e.Flags = domainJoined ? L.T("Policy-managed PC") : L.T("Policy on a non-domain PC");
            e.Flags = Join(e.Flags, valueName);
            return e;
        }

        public static List<BrowserExtension> ScanProfile(string browser, string root, bool domainJoined)
        {
            List<BrowserExtension> list = new List<BrowserExtension>();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return list;
            Dictionary<string, string> names = ProfileNames(root);
            string[] dirs = null;
            try { dirs = Directory.GetDirectories(root); } catch { }
            if (dirs == null) return list;
            for (int i = 0; i < dirs.Length; i++)
            {
                string profile = Path.GetFileName(dirs[i]);
                if (!profile.Equals("Default", StringComparison.OrdinalIgnoreCase) &&
                    !profile.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase)) continue;
                string display = profile;
                if (names.ContainsKey(profile)) display = names[profile];
                string extRoot = Path.Combine(dirs[i], "Extensions");
                if (!Directory.Exists(extRoot)) continue;
                string[] ids = null;
                try { ids = Directory.GetDirectories(extRoot); } catch { }
                if (ids == null) continue;
                for (int n = 0; n < ids.Length; n++)
                {
                    BrowserExtension e = ReadExtension(browser, display, ids[n], domainJoined);
                    if (e != null) list.Add(e);
                }
            }
            return list;
        }

        private static Dictionary<string, string> ProfileNames(string root)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string local = Path.Combine(root, "Local State");
            if (!File.Exists(local)) return map;
            Dictionary<string, object> json = ReadJson(local);
            if (json == null) return map;
            object profile;
            if (!json.TryGetValue("profile", out profile)) return map;
            Dictionary<string, object> p = profile as Dictionary<string, object>;
            if (p == null) return map;
            object info;
            if (!p.TryGetValue("info_cache", out info)) return map;
            Dictionary<string, object> cache = info as Dictionary<string, object>;
            if (cache == null) return map;
            foreach (KeyValuePair<string, object> pair in cache)
            {
                Dictionary<string, object> entry = pair.Value as Dictionary<string, object>;
                if (entry == null) continue;
                string name = JsonString(entry, "name");
                if (name.Length > 0) map[pair.Key] = name;
            }
            return map;
        }

        private static BrowserExtension ReadExtension(string browser, string profile, string idDir, bool domainJoined)
        {
            string id = Path.GetFileName(idDir);
            string[] versions = null;
            try { versions = Directory.GetDirectories(idDir); } catch { }
            if (versions == null || versions.Length == 0) return null;
            Array.Sort(versions, delegate(string a, string b)
            {
                Version va, vb;
                bool oa = Version.TryParse(Path.GetFileName(a), out va);
                bool ob = Version.TryParse(Path.GetFileName(b), out vb);
                if (oa && ob) return vb.CompareTo(va);
                return string.Compare(b, a, StringComparison.OrdinalIgnoreCase);
            });
            for (int i = 0; i < versions.Length; i++)
            {
                string manifest = Path.Combine(versions[i], "manifest.json");
                if (!File.Exists(manifest)) continue;
                Dictionary<string, object> json = ReadJson(manifest);
                if (json == null) continue;
                BrowserExtension e = new BrowserExtension();
                e.Browser = browser;
                e.Profile = profile;
                e.Id = id.ToLowerInvariant();
                e.Name = Localized(JsonString(json, "name"), Path.GetDirectoryName(manifest), json);
                if (e.Name.Length == 0) e.Name = id;
                e.Version = JsonString(json, "version");
                if (e.Version.Length == 0) e.Version = Path.GetFileName(versions[i]);
                e.ManifestPath = manifest;
                e.Folder = versions[i];
                e.Permissions = Permissions(json);
                e.Source = SourceOf(json);
                e.Installed = true;
                if (e.Source == "Unpacked") e.Flags = Join(e.Flags, L.T("Unpacked"));
                if (e.Source == "External") e.Flags = Join(e.Flags, L.T("External install"));
                if (HasBroadHosts(json)) e.Flags = Join(e.Flags, L.T("Broad host access"));
                if (HasSensitive(e.Permissions)) e.Flags = Join(e.Flags, L.T("Sensitive permissions"));
                if (e.Flags.Length > 0) e.Risk = domainJoined ? "warn" : "high";
                return e;
            }
            return null;
        }

        private static string SourceOf(Dictionary<string, object> json)
        {
            string url = JsonString(json, "update_url");
            if (url.Length > 0) return IsKnownStore(url) ? "Store" : "Non-store";
            return "Unpacked";
        }

        private static bool IsKnownStore(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            string u = url.ToLowerInvariant();
            return u.IndexOf("clients2.google.com", StringComparison.Ordinal) >= 0 ||
                u.IndexOf("google.com/service/update2", StringComparison.Ordinal) >= 0 ||
                u.IndexOf("edge.microsoft.com", StringComparison.Ordinal) >= 0 ||
                u.IndexOf("microsoft.com/extensionwebstorebase", StringComparison.Ordinal) >= 0;
        }

        private static string Permissions(Dictionary<string, object> json)
        {
            List<string> parts = new List<string>();
            AddArray(parts, json, "permissions");
            AddArray(parts, json, "host_permissions");
            return string.Join(", ", parts.ToArray());
        }

        private static void AddArray(List<string> parts, Dictionary<string, object> json, string key)
        {
            object o;
            if (!json.TryGetValue(key, out o)) return;
            object[] arr = o as object[];
            if (arr == null) return;
            for (int i = 0; i < arr.Length; i++)
            {
                string s = arr[i] as string;
                if (!string.IsNullOrEmpty(s) && !parts.Contains(s)) parts.Add(s);
            }
        }

        private static bool HasSensitive(string permissions)
        {
            string p = "," + (permissions ?? "").ToLowerInvariant() + ",";
            string[] sensitive = new string[] { "tabs", "history", "cookies", "webrequest", "proxy",
                "management", "downloads", "debugger", "nativeMessaging", "clipboardRead", "clipboardWrite" };
            for (int i = 0; i < sensitive.Length; i++)
                if (p.IndexOf("," + sensitive[i].ToLowerInvariant() + ",", StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        private static bool HasBroadHosts(Dictionary<string, object> json)
        {
            object o;
            if (json.TryGetValue("host_permissions", out o) && HasBroadArray(o)) return true;
            if (json.TryGetValue("content_scripts", out o))
            {
                object[] arr = o as object[];
                if (arr != null)
                {
                    for (int i = 0; i < arr.Length; i++)
                    {
                        Dictionary<string, object> cs = arr[i] as Dictionary<string, object>;
                        if (cs == null) continue;
                        object m;
                        if (cs.TryGetValue("matches", out m) && HasBroadArray(m)) return true;
                    }
                }
            }
            return false;
        }

        private static bool HasBroadArray(object o)
        {
            object[] arr = o as object[];
            if (arr == null) return false;
            for (int i = 0; i < arr.Length; i++)
            {
                string s = arr[i] as string;
                if (string.IsNullOrEmpty(s)) continue;
                string v = s.Trim().ToLowerInvariant();
                if (v == "<all_urls>" || v == "*://*/*" || v == "http://*/*" || v == "https://*/*") return true;
            }
            return false;
        }

        private static string Localized(string value, string extensionDir, Dictionary<string, object> manifest)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (!value.StartsWith("__MSG_", StringComparison.Ordinal) ||
                !value.EndsWith("__", StringComparison.Ordinal)) return value;
            string key = value.Substring(6, value.Length - 8);
            string locale = JsonString(manifest, "default_locale");
            if (locale.Length == 0) locale = "en";
            string file = Path.Combine(extensionDir, "_locales", locale, "messages.json");
            if (!File.Exists(file)) file = Path.Combine(extensionDir, "_locales", "en", "messages.json");
            Dictionary<string, object> messages = ReadJson(file);
            if (messages == null) return key;
            foreach (KeyValuePair<string, object> pair in messages)
            {
                if (!pair.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) continue;
                Dictionary<string, object> entry = pair.Value as Dictionary<string, object>;
                if (entry == null) continue;
                string text = JsonString(entry, "message");
                return text.Length > 0 ? text : key;
            }
            return key;
        }

        private static List<BrowserExtension> ScanExternal(string browser, string keyPath, bool domainJoined)
        {
            List<BrowserExtension> list = new List<BrowserExtension>();
            AddExternal(list, browser, keyPath, RegistryHive.LocalMachine, RegistryView.Registry64, domainJoined);
            if (Environment.Is64BitOperatingSystem)
                AddExternal(list, browser, keyPath, RegistryHive.LocalMachine, RegistryView.Registry32, domainJoined);
            AddExternal(list, browser, keyPath, RegistryHive.CurrentUser, RegistryView.Default, domainJoined);
            return list;
        }

        private static void AddExternal(List<BrowserExtension> list, string browser, string keyPath,
            RegistryHive hive, RegistryView view, bool domainJoined)
        {
            using (RegistryKey k = Open(hive, view, keyPath))
            {
                if (k == null) return;
                string[] ids = null;
                try { ids = k.GetSubKeyNames(); } catch { }
                if (ids == null) return;
                for (int i = 0; i < ids.Length; i++)
                {
                    using (RegistryKey e = k.OpenSubKey(ids[i]))
                    {
                        if (e == null) continue;
                        BrowserExtension x = new BrowserExtension();
                        x.Browser = browser;
                        x.Profile = L.T("All profiles");
                        x.Id = ids[i].ToLowerInvariant();
                        x.Name = L.T("External extension") + " · " + ids[i];
                        x.Source = "External";
                        x.Folder = Reg.Str(e, "path");
                        x.PolicyHive = hive == RegistryHive.LocalMachine ? "HKLM" : "HKCU";
                        x.PolicyView = view.ToString();
                        x.PolicyKey = keyPath + "\\" + ids[i];
                        x.Flags = Join(x.Flags, L.T("External install"));
                        if (!domainJoined) x.Risk = "high";
                        else x.Risk = "warn";
                        list.Add(x);
                    }
                }
            }
        }

        /// <summary>Deletes exactly one policy value after a .reg backup and appends an undo record.</summary>
        public static bool RemovePolicy(BrowserExtension e, out string error, out string detail)
        {
            error = "";
            detail = "";
            if (e == null || string.IsNullOrEmpty(e.PolicyHive) || string.IsNullOrEmpty(e.PolicyKey) ||
                string.IsNullOrEmpty(e.PolicyValueName))
            {
                error = L.T("This extension is not controlled by a removable policy value.");
                return false;
            }
            RegistryHive hive = e.PolicyHive == "HKLM" ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;
            RegistryView view = RegistryView.Default;
            if (e.PolicyView == "Registry32") view = RegistryView.Registry32;
            else if (e.PolicyView == "Registry64") view = RegistryView.Registry64;
            RegistryKey key = Open(hive, view, e.PolicyKey, true);
            if (key == null)
            {
                error = L.T("The policy key could not be opened for writing.");
                return false;
            }
            bool changed = false;
            string valueName = null;
            string kind = "String";
            string data = "";
            try
            {
                string[] names = key.GetValueNames();
                for (int i = 0; i < names.Length; i++)
                    if (names[i].Equals(e.PolicyValueName, StringComparison.OrdinalIgnoreCase)) { valueName = names[i]; break; }
                if (valueName == null)
                {
                    error = L.T("The policy value no longer exists.");
                    return false;
                }
                data = ReadRaw(key, valueName, out kind);
                bool settings = valueName.Equals("ExtensionSettings", StringComparison.OrdinalIgnoreCase);
                string updated = null;
                if (settings)
                {
                    Dictionary<string, object> obj = ParseJsonObject(data);
                    if (obj == null)
                    {
                        error = L.T("The ExtensionSettings policy is not valid JSON.");
                        return false;
                    }
                    string actual = null;
                    foreach (string k in obj.Keys)
                    {
                        if (k.Equals(e.Id, StringComparison.OrdinalIgnoreCase)) { actual = k; break; }
                    }
                    if (actual == null)
                    {
                        error = L.T("This extension is not present in the ExtensionSettings policy.");
                        return false;
                    }
                    obj.Remove(actual);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    updated = ser.Serialize(obj);
                }
                string backup = AuditIo.BackupKey(e.PolicyHive, e.PolicyKey, "browser-policy");
                string record = "P\t" + e.PolicyHive + "\t" + view + "\t" + AuditIo.Esc(e.PolicyKey) + "\t" +
                    AuditIo.Esc(valueName) + "\t" + kind + "\t" + AuditIo.Esc(data);
                if (settings && updated != null)
                {
                    if (updated == "{}") key.DeleteValue(valueName, false);
                    else key.SetValue(valueName, updated, RegistryValueKind.String);
                }
                else key.DeleteValue(valueName, false);
                changed = true;
                if (!AuditIo.Append(UndoFile, record, out error))
                {
                    WriteRaw(key, valueName, kind, data);
                    return false;
                }
                detail = settings
                    ? L.F("Removed {0} from the ExtensionSettings policy. Backup: {1}", e.Id,
                        backup.Length > 0 ? backup : L.T("not created"))
                    : L.F("Removed {0} from {1}. Backup: {2}", valueName, e.PolicyKey,
                        backup.Length > 0 ? backup : L.T("not created"));
                return true;
            }
            catch (Exception ex)
            {
                if (changed)
                {
                    try { WriteRaw(key, valueName, kind, data); }
                    catch { }
                }
                error = ex.Message;
                return false;
            }
            finally { key.Close(); }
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
                if (k == RegistryValueKind.MultiString && o is string[])
                    return string.Join("\n", (string[])o);
                return o == null ? "" : Convert.ToString(o);
            }
            catch { return ""; }
        }

        private static void WriteRaw(RegistryKey key, string name, string kind, string data)
        {
            RegistryValueKind k = RegistryValueKind.String;
            try { k = (RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), kind); }
            catch { }
            if (k == RegistryValueKind.Binary)
            {
                try { key.SetValue(name, Convert.FromBase64String(data ?? ""), k); }
                catch { key.SetValue(name, new byte[0], k); }
            }
            else if (k == RegistryValueKind.DWord)
            {
                int n;
                if (!int.TryParse(data, out n)) n = 0;
                key.SetValue(name, n, k);
            }
            else if (k == RegistryValueKind.MultiString)
                key.SetValue(name, (data ?? "").Split('\n'), k);
            else key.SetValue(name, data ?? "", k);
        }

        public static bool UndoLast(out string message)
        {
            message = "";
            string[] lines = AuditIo.ReadLines(UndoFile);
            int last = lines.Length - 1;
            while (last >= 0 && string.IsNullOrWhiteSpace(lines[last])) last--;
            if (last < 0)
            {
                message = L.T("No browser policy change to undo.");
                return false;
            }
            string[] p = lines[last].Split('\t');
            if (p.Length < 7 || p[0] != "P")
            {
                message = L.T("The last browser policy undo record is not recognized.");
                return false;
            }
            RegistryHive hive = p[1] == "HKLM" ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;
            RegistryView view = RegistryView.Default;
            if (p[2] == "Registry32") view = RegistryView.Registry32;
            else if (p[2] == "Registry64") view = RegistryView.Registry64;
            string keyPath = AuditIo.Unesc(p[3]);
            string valueName = AuditIo.Unesc(p[4]);
            string kind = p[5];
            string data = AuditIo.Unesc(p[6]);
            RegistryKey key = Open(hive, view, keyPath, true);
            if (key == null)
            {
                message = L.T("The policy key could not be opened.");
                return false;
            }
            try
            {
                WriteRaw(key, valueName, kind, data);
                message = L.F("Policy value restored: {0}", valueName);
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

        private static Dictionary<string, object> ReadJson(string file)
        {
            try
            {
                if (!File.Exists(file)) return null;
                string text = File.ReadAllText(file);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = 32 * 1024 * 1024;
                return ser.DeserializeObject(text) as Dictionary<string, object>;
            }
            catch { return null; }
        }

        private static Dictionary<string, object> ParseJsonObject(string json)
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = 32 * 1024 * 1024;
                return ser.DeserializeObject(json) as Dictionary<string, object>;
            }
            catch { return null; }
        }

        private static string JsonString(Dictionary<string, object> json, string key)
        {
            if (json == null) return "";
            object o;
            if (!json.TryGetValue(key, out o) || o == null) return "";
            return Convert.ToString(o, CultureInfo.InvariantCulture) ?? "";
        }

        private static string Join(string a, string b)
        {
            if (string.IsNullOrEmpty(a)) return b ?? "";
            if (string.IsNullOrEmpty(b)) return a;
            return a + " · " + b;
        }

        private static RegistryKey Open(RegistryHive hive, RegistryView view, string path)
        {
            return Open(hive, view, path, false);
        }

        private static RegistryKey Open(RegistryHive hive, RegistryView view, string path, bool writable)
        {
            try
            {
                RegistryKey root = RegistryKey.OpenBaseKey(hive, view);
                if (root == null) return null;
                RegistryKey key = root.OpenSubKey(path, writable);
                root.Close();
                return key;
            }
            catch { return null; }
        }
    }
}
