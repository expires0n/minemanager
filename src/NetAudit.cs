using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace MineManager
{
    internal class NetOverride
    {
        public string Category = "";
        public string Scope = "";
        public string Item = "";
        public string Current = "";
        public string State = "";
        public string Risk = "info";
        public string FixKind = "";
        public string FixData = "";
        public string Detail = "";
        public bool Fixable;
    }

    internal class NetReport
    {
        public List<NetOverride> Items = new List<NetOverride>();
        public string Note = "";
    }

    internal class HostsEntry
    {
        public int Line;
        public string Text = "";
        public string Ip = "";
        public string Host = "";
        public bool Comment;
        public bool Loopback;
    }

    /// <summary>
    /// Read-first network override inspector: hosts mappings, WinINET/WinHTTP
    /// proxies, static DNS on DHCP adapters and NRPT policy rules. Each reset
    /// writes an exact prior value (plus a .reg/file backup) so it can be undone.
    /// </summary>
    internal static class NetAudit
    {
        private static string UndoFile { get { return Path.Combine(AuditIo.DataDir, "network-undo.tsv"); } }

        public static string HostsPath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                    @"System32\drivers\etc\hosts");
            }
        }

        public static NetReport Scan()
        {
            NetReport r = new NetReport();
            List<string> notes = new List<string>();
            try { AddHosts(r); } catch (Exception ex) { notes.Add("hosts: " + ex.Message); }
            try { AddWinInet(r); } catch (Exception ex) { notes.Add("WinINET: " + ex.Message); }
            try { AddWinHttp(r); } catch (Exception ex) { notes.Add("WinHTTP: " + ex.Message); }
            try { AddDns(r); } catch (Exception ex) { notes.Add("DNS: " + ex.Message); }
            try { AddNrpt(r); } catch (Exception ex) { notes.Add("NRPT: " + ex.Message); }
            r.Note = string.Join(" · ", notes.ToArray());
            r.Items.Sort(delegate(NetOverride a, NetOverride b)
            {
                int c = string.Compare(a.Category, b.Category, StringComparison.OrdinalIgnoreCase);
                if (c != 0) return c;
                c = string.Compare(a.Scope, b.Scope, StringComparison.OrdinalIgnoreCase);
                if (c != 0) return c;
                return string.Compare(a.Item, b.Item, StringComparison.OrdinalIgnoreCase);
            });
            return r;
        }

        public static List<HostsEntry> ParseHosts(string text)
        {
            List<HostsEntry> list = new List<HostsEntry>();
            if (text == null) return list;
            string[] lines = text.Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                string trim = line.Trim();
                HostsEntry e = new HostsEntry();
                e.Line = i;
                e.Text = line;
                if (trim.Length == 0 || trim.StartsWith("#", StringComparison.Ordinal))
                {
                    e.Comment = true;
                    continue;
                }
                int hash = trim.IndexOf('#');
                if (hash >= 0) trim = trim.Substring(0, hash).Trim();
                string[] parts = trim.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2) continue;
                e.Ip = parts[0];
                e.Host = string.Join(" ", parts, 1, parts.Length - 1);
                e.Loopback = IsLoopback(e.Ip);
                list.Add(e);
            }
            return list;
        }

        private static bool IsLoopback(string ip)
        {
            if (string.IsNullOrEmpty(ip)) return false;
            string v = ip.Trim().ToLowerInvariant();
            return v.StartsWith("127.", StringComparison.Ordinal) || v == "::1" || v == "localhost";
        }

        private static void AddHosts(NetReport r)
        {
            if (!File.Exists(HostsPath)) return;
            string text = File.ReadAllText(HostsPath);
            List<HostsEntry> entries = ParseHosts(text);
            for (int i = 0; i < entries.Count; i++)
            {
                HostsEntry h = entries[i];
                if (h.Comment) continue;
                r.Items.Add(ClassifyHost(h));
            }
        }

        public static NetOverride ClassifyHost(HostsEntry h)
        {
            NetOverride n = new NetOverride();
            n.Category = "Hosts";
            n.Scope = L.T("All users");
            n.Item = h.Host + "  →  " + h.Ip;
            n.Current = h.Text.Trim();
            n.State = h.Loopback ? L.T("Loopback") : L.T("Mapped");
            n.Risk = h.Loopback ? "info" : "high";
            n.FixKind = "hosts";
            n.FixData = h.Line.ToString(CultureInfo.InvariantCulture);
            n.Fixable = !h.Loopback;
            n.Detail = h.Loopback
                ? L.T("The hosts file redirects this name to the local machine.")
                : L.T("A non-loopback hosts mapping can bypass DNS and certificate checks.");
            return n;
        }

        private static void AddWinInet(NetReport r)
        {
            string currentSid = "";
            try { currentSid = System.Security.Principal.WindowsIdentity.GetCurrent().User.Value; }
            catch { }
            using (RegistryKey users = RegistryKey.OpenBaseKey(RegistryHive.Users, RegistryView.Default))
            {
                if (users == null) return;
                string[] sids = null;
                try { sids = users.GetSubKeyNames(); } catch { }
                if (sids == null) return;
                for (int i = 0; i < sids.Length; i++)
                {
                    string sid = sids[i];
                    if (sid.StartsWith("_", StringComparison.Ordinal) ||
                        sid.Equals(".DEFAULT", StringComparison.OrdinalIgnoreCase)) continue;
                    string path = "HKU\\" + sid + @"\Software\Microsoft\Windows\CurrentVersion\Internet Settings";
                    using (RegistryKey k = Reg.Open(path))
                    {
                        if (k == null) continue;
                        int enabled = Reg.Int(k, "ProxyEnable", 0);
                        string proxy = Reg.Str(k, "ProxyServer");
                        string pac = Reg.Str(k, "AutoConfigURL");
                        int autoDetect = Reg.Int(k, "AutoDetect", 0);
                        if (enabled == 0 && proxy.Length == 0 && pac.Length == 0 && autoDetect == 0) continue;
                        NetOverride n = new NetOverride();
                        n.Category = "WinINET";
                        n.Scope = UserName(sid, currentSid);
                        n.Item = L.T("User proxy settings");
                        List<string> current = new List<string>();
                        if (proxy.Length > 0) current.Add("Proxy: " + proxy);
                        if (pac.Length > 0) current.Add("PAC: " + pac);
                        if (autoDetect != 0) current.Add(L.T("Auto-detect: on"));
                        n.Current = current.Count == 0 ? L.T("Disabled") : string.Join(" · ", current.ToArray());
                        n.State = pac.Length > 0 ? L.T("Auto-config") :
                            (enabled != 0 ? L.T("Enabled") : L.T("Configured but off"));
                        n.Risk = pac.Length > 0 || proxy.Length > 0 ? "high" : "warn";
                        n.FixKind = "wininet";
                        n.FixData = sid;
                        n.Fixable = true;
                        n.Detail = L.T("This is the proxy used by Internet Explorer, Edge legacy and many desktop apps.");
                        r.Items.Add(n);
                    }
                }
            }
        }

        private static string UserName(string sid, string currentSid)
        {
            if (sid.Equals(currentSid, StringComparison.OrdinalIgnoreCase)) return L.T("Current user");
            try
            {
                using (RegistryKey k = Reg.Open(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\" + sid))
                {
                    string path = Reg.Str(k, "ProfileImagePath");
                    if (path.Length > 0) return Path.GetFileName(path.TrimEnd('\\'));
                }
            }
            catch { }
            return sid;
        }

        private static void AddWinHttp(NetReport r)
        {
            string output = "";
            try
            {
                RunResult rr = ProcRunner.Run("netsh.exe", "winhttp show proxy", 20, null, null);
                if (rr.Success) output = (rr.Output ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            }
            catch { }
            byte[] data = null;
            using (RegistryKey k = Reg.Open(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Internet Settings\Connections"))
            {
                if (k != null)
                {
                    try { data = k.GetValue("WinHttpSettings") as byte[]; } catch { }
                }
            }
            string lower = output.ToLowerInvariant();
            if (lower.IndexOf("direct access", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("doğrudan", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("dogrudan", StringComparison.Ordinal) >= 0) return;
            if (data == null && output.Length == 0) return;
            NetOverride n = new NetOverride();
            n.Category = "WinHTTP";
            n.Scope = L.T("Machine");
            n.Item = L.T("WinHTTP proxy");
            n.Current = output.Length > 0 ? Shorten(output, 240) : L.T("Configured (binary)");
            n.State = data != null ? L.T("Configured") : L.T("Unknown");
            n.Risk = "warn";
            n.FixKind = "winhttp";
            n.Fixable = data != null;
            n.Detail = data == null
                ? L.T("The proxy is reported by netsh but the binary settings value is missing; automatic undo is not offered.")
                : L.T("WinHTTP is used by services and updaters that do not read the user proxy.");
            r.Items.Add(n);
        }

        private static void AddDns(NetReport r)
        {
            using (RegistryKey ifaces = Reg.Open(@"HKLM\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces"))
            {
                if (ifaces == null) return;
                string[] guids = null;
                try { guids = ifaces.GetSubKeyNames(); } catch { }
                if (guids == null) return;
                for (int i = 0; i < guids.Length; i++)
                {
                    using (RegistryKey k = ifaces.OpenSubKey(guids[i]))
                    {
                        if (k == null) continue;
                        string nameServer = Reg.Str(k, "NameServer");
                        string dhcp = Reg.Str(k, "DhcpNameServer");
                        int dhcpEnabled = Reg.Int(k, "EnableDHCP", 0);
                        if (nameServer.Length == 0 && dhcp.Length == 0) continue;
                        NetOverride n = new NetOverride();
                        n.Category = "DNS";
                        n.Scope = AdapterName(guids[i]);
                        n.Item = L.T("DNS servers");
                        n.Current = nameServer.Length > 0 ? nameServer : dhcp;
                        n.State = nameServer.Length > 0
                            ? (dhcpEnabled != 0 ? L.T("Static override") : L.T("Static"))
                            : L.T("DHCP");
                        n.Risk = nameServer.Length > 0 ? (dhcpEnabled != 0 ? "high" : "warn") : "info";
                        n.FixKind = "dns";
                        n.FixData = guids[i];
                        n.Fixable = nameServer.Length > 0 && dhcpEnabled != 0;
                        n.Detail = nameServer.Length > 0
                            ? (dhcpEnabled != 0
                                ? L.T("A static DNS list overrides the DNS server supplied by DHCP.")
                                : L.T("This adapter uses static IP settings; resetting DNS would leave it without a server."))
                            : L.T("DNS is supplied by DHCP.");
                        r.Items.Add(n);
                    }
                }
            }
        }

        private static string AdapterName(string guid)
        {
            try
            {
                string path = @"HKLM\SYSTEM\CurrentControlSet\Control\Network\{4D36E972-E325-11CE-BFC1-08002BE10318}\" +
                    guid + @"\Connection";
                using (RegistryKey k = Reg.Open(path))
                {
                    string name = Reg.Str(k, "Name");
                    if (name.Length > 0) return name;
                }
            }
            catch { }
            return guid;
        }

        private static void AddNrpt(NetReport r)
        {
            AddNrptKey(r, @"HKLM\SOFTWARE\Policies\Microsoft\Windows NT\DNSClient\DnsPolicyConfig",
                L.T("Policy rule"));
            AddNrptKey(r, @"HKLM\SYSTEM\CurrentControlSet\Services\Dnscache\Parameters\DnsPolicyConfig",
                L.T("Registered rule"));
        }

        private static void AddNrptKey(NetReport r, string path, string kind)
        {
            using (RegistryKey k = Reg.Open(path))
            {
                if (k == null) return;
                string[] names = null;
                try { names = k.GetSubKeyNames(); } catch { }
                if (names == null) return;
                for (int i = 0; i < names.Length; i++)
                {
                    using (RegistryKey rule = k.OpenSubKey(names[i]))
                    {
                        if (rule == null) continue;
                        string ruleName = ValueText(rule, "Name");
                        string servers = ValueText(rule, "IPAddress");
                        if (servers.Length == 0) servers = ValueText(rule, "GenericDNSServers");
                        NetOverride n = new NetOverride();
                        n.Category = "NRPT";
                        n.Scope = kind;
                        n.Item = ruleName.Length > 0 ? ruleName : names[i];
                        n.Current = servers.Length > 0 ? servers : L.T("No custom server");
                        n.State = L.T("Configured");
                        n.Risk = "warn";
                        n.Fixable = false;
                        n.Detail = L.T("NRPT rules can send selected names to a separate DNS server. Read-only; remove the rule with its management policy.");
                        r.Items.Add(n);
                    }
                }
            }
        }

        private static string ValueText(RegistryKey k, string name)
        {
            try
            {
                object o = k.GetValue(name);
                if (o == null) return "";
                string[] arr = o as string[];
                if (arr != null) return string.Join(", ", arr);
                return Convert.ToString(o, CultureInfo.InvariantCulture) ?? "";
            }
            catch { return ""; }
        }

        public static bool Reset(NetOverride item, out string error, out string detail)
        {
            error = "";
            detail = "";
            if (item == null || !item.Fixable)
            {
                error = L.T("This item has no reversible reset.");
                return false;
            }
            if (!ProcRunner.IsElevated())
            {
                error = L.T("Resetting network overrides requires administrator rights.");
                return false;
            }
            if (item.FixKind == "hosts") return CommentHosts(item, out error, out detail);
            if (item.FixKind == "wininet") return ResetWinInet(item.FixData, out error, out detail);
            if (item.FixKind == "winhttp") return ResetWinHttp(out error, out detail);
            if (item.FixKind == "dns") return ResetDns(item.FixData, out error, out detail);
            error = L.T("Unknown network override type.");
            return false;
        }

        private static bool CommentHosts(NetOverride item, out string error, out string detail)
        {
            error = "";
            detail = "";
            int index;
            if (!int.TryParse(item.FixData, NumberStyles.Integer, CultureInfo.InvariantCulture, out index))
            {
                error = L.T("The hosts line number is not valid.");
                return false;
            }
            string text;
            try { text = File.ReadAllText(HostsPath); }
            catch (Exception ex) { error = ex.Message; return false; }
            string[] lines = text.Replace("\r", "").Split('\n');
            if (index < 0 || index >= lines.Length)
            {
                error = L.T("The hosts file changed. Refresh and try again.");
                return false;
            }
            string original = lines[index];
            if (original.TrimStart().StartsWith("#", StringComparison.Ordinal))
            {
                error = L.T("This hosts entry is already commented out.");
                return false;
            }
            string backup = AuditIo.BackupFile(HostsPath, "hosts");
            lines[index] = "# " + original;
            try { File.WriteAllLines(HostsPath, lines, new UTF8Encoding(false)); }
            catch (Exception ex) { error = ex.Message; return false; }
            string record = "H\t" + index.ToString(CultureInfo.InvariantCulture) + "\t" + AuditIo.Esc(original);
            if (!AuditIo.Append(UndoFile, record, out error))
            {
                try { File.WriteAllLines(HostsPath, text.Replace("\r", "").Split('\n'), new UTF8Encoding(false)); }
                catch { }
                return false;
            }
            detail = L.F("Commented out {0}. Backup: {1}", original.Trim(),
                backup.Length > 0 ? backup : L.T("not created"));
            return true;
        }

        private static bool ResetWinInet(string sid, out string error, out string detail)
        {
            error = "";
            detail = "";
            if (!AuditIo.SafeArg(sid))
            {
                error = L.T("The user identifier is not valid.");
                return false;
            }
            string keyPath = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
            string full = "HKU\\" + sid + "\\" + keyPath;
            RegistryKey key = Reg.Open(full, true);
            if (key == null)
            {
                error = L.T("The user's Internet Settings key could not be opened.");
                return false;
            }
            List<string> restore = new List<string>();
            try
            {
                string[] names = new string[] { "ProxyEnable", "ProxyServer", "AutoConfigURL", "AutoDetect" };
                for (int i = 0; i < names.Length; i++)
                {
                    string kind;
                    string value = ReadRaw(key, names[i], out kind);
                    restore.Add(names[i] + "~" + kind + "~" + AuditIo.Esc(value));
                }
                string backup = AuditIo.BackupKey("HKU", sid + "\\" + keyPath, "wininet");
                string record = "I\t" + sid + "\t" + string.Join("|", restore.ToArray());
                key.SetValue("ProxyEnable", 0, RegistryValueKind.DWord);
                Delete(key, "ProxyServer");
                Delete(key, "AutoConfigURL");
                Delete(key, "AutoDetect");
                if (!AuditIo.Append(UndoFile, record, out error))
                {
                    RestoreWinInet(key, restore);
                    return false;
                }
                detail = L.F("User proxy settings reset. Backup: {0}",
                    backup.Length > 0 ? backup : L.T("not created"));
                return true;
            }
            catch (Exception ex)
            {
                RestoreWinInet(key, restore);
                error = ex.Message;
                return false;
            }
            finally { key.Close(); }
        }

        private static bool ResetWinHttp(out string error, out string detail)
        {
            error = "";
            detail = "";
            string path = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Internet Settings\Connections";
            using (RegistryKey k = Reg.Open("HKLM\\" + path, true))
            {
                byte[] data = null;
                if (k != null)
                {
                    try { data = k.GetValue("WinHttpSettings") as byte[]; } catch { }
                }
                if (data == null)
                {
                    error = L.T("The WinHTTP settings value is missing; automatic undo is not available.");
                    return false;
                }
                string backup = AuditIo.BackupKey("HKLM", path, "winhttp");
                RunResult rr = ProcRunner.Run("netsh.exe", "winhttp reset proxy", 30, null, null);
                if (!rr.Success)
                {
                    error = L.F("netsh winhttp reset proxy failed: {0}", WinErr.Explain(rr.ExitCode));
                    return false;
                }
                string record = "W\t" + Convert.ToBase64String(data);
                if (!AuditIo.Append(UndoFile, record, out error))
                {
                    WriteBinary(k, "WinHttpSettings", data);
                    return false;
                }
                detail = L.F("WinHTTP proxy reset. Backup: {0}",
                    backup.Length > 0 ? backup : L.T("not created"));
                return true;
            }
        }

        private static bool ResetDns(string guid, out string error, out string detail)
        {
            error = "";
            detail = "";
            if (!AuditIo.SafeArg(guid))
            {
                error = L.T("The adapter identifier is not valid.");
                return false;
            }
            string path = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\" + guid;
            using (RegistryKey k = Reg.Open("HKLM\\" + path, true))
            {
                if (k == null)
                {
                    error = L.T("The adapter settings key could not be opened.");
                    return false;
                }
                string kind;
                string data = ReadRaw(k, "NameServer", out kind);
                if (data.Length == 0)
                {
                    error = L.T("This adapter has no static DNS value.");
                    return false;
                }
                string backup = AuditIo.BackupKey("HKLM", path, "dns");
                string record = "N\t" + guid + "\t" + kind + "\t" + AuditIo.Esc(data);
                try { k.DeleteValue("NameServer", false); }
                catch (Exception ex) { error = ex.Message; return false; }
                if (!AuditIo.Append(UndoFile, record, out error))
                {
                    WriteRaw(k, "NameServer", kind, data);
                    return false;
                }
                detail = L.F("Static DNS removed; the adapter will use DHCP DNS. Backup: {0}",
                    backup.Length > 0 ? backup : L.T("not created"));
                return true;
            }
        }

        private static void Delete(RegistryKey k, string name)
        {
            try { k.DeleteValue(name, false); } catch { }
        }

        private static void RestoreWinInet(RegistryKey key, List<string> entries)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                string[] p = entries[i].Split('~');
                if (p.Length < 3) continue;
                string name = p[0];
                string kind = p[1];
                string value = AuditIo.Unesc(p[2]);
                if (kind == "-") Delete(key, name);
                else WriteRaw(key, name, kind, value);
            }
        }

        private static string ReadRaw(RegistryKey key, string name, out string kind)
        {
            kind = "-";
            try
            {
                string[] names = key.GetValueNames();
                bool found = false;
                for (int i = 0; i < names.Length; i++)
                    if (names[i].Equals(name, StringComparison.OrdinalIgnoreCase)) { found = true; break; }
                if (!found) return "";
                RegistryValueKind k = key.GetValueKind(name);
                kind = k.ToString();
                object o = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (k == RegistryValueKind.Binary && o is byte[])
                    return Convert.ToBase64String((byte[])o);
                if (k == RegistryValueKind.MultiString && o is string[])
                    return string.Join("\n", (string[])o);
                return o == null ? "" : Convert.ToString(o, CultureInfo.InvariantCulture);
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

        private static void WriteBinary(RegistryKey key, string name, byte[] data)
        {
            try { key.SetValue(name, data, RegistryValueKind.Binary); } catch { }
        }

        public static bool UndoLast(out string message)
        {
            message = "";
            string[] lines = AuditIo.ReadLines(UndoFile);
            int last = lines.Length - 1;
            while (last >= 0 && string.IsNullOrWhiteSpace(lines[last])) last--;
            if (last < 0)
            {
                message = L.T("No network override change to undo.");
                return false;
            }
            string[] p = lines[last].Split('\t');
            try
            {
                if (p[0] == "H" && p.Length >= 3)
                {
                    int index = int.Parse(p[1], CultureInfo.InvariantCulture);
                    string original = AuditIo.Unesc(p[2]);
                    string[] all = File.ReadAllText(HostsPath).Replace("\r", "").Split('\n');
                    if (index < 0 || index >= all.Length || all[index] != "# " + original)
                    {
                        index = -1;
                        for (int i = 0; i < all.Length; i++)
                        {
                            if (all[i] == "# " + original) { index = i; break; }
                        }
                    }
                    if (index < 0)
                    {
                        message = L.T("The hosts file changed; the undo line was not found.");
                        return false;
                    }
                    all[index] = original;
                    File.WriteAllLines(HostsPath, all, new UTF8Encoding(false));
                    message = L.F("Hosts line restored: {0}", original.Trim());
                }
                else if (p[0] == "I" && p.Length >= 3)
                {
                    string sid = p[1];
                    string full = "HKU\\" + sid + @"\Software\Microsoft\Windows\CurrentVersion\Internet Settings";
                    using (RegistryKey key = Reg.Open(full, true))
                    {
                        if (key == null)
                        {
                            message = L.T("The user's Internet Settings key could not be opened.");
                            return false;
                        }
                        RestoreWinInet(key, new List<string>(p[2].Split('|')));
                    }
                    message = L.T("User proxy settings restored.");
                }
                else if (p[0] == "W" && p.Length >= 2)
                {
                    using (RegistryKey key = Reg.Open(
                        @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Internet Settings\Connections", true))
                    {
                        if (key == null)
                        {
                            message = L.T("The WinHTTP settings key could not be opened.");
                            return false;
                        }
                        key.SetValue("WinHttpSettings", Convert.FromBase64String(p[1]), RegistryValueKind.Binary);
                    }
                    message = L.T("WinHTTP proxy restored.");
                }
                else if (p[0] == "N" && p.Length >= 4)
                {
                    string path = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\" + p[1];
                    using (RegistryKey key = Reg.Open("HKLM\\" + path, true))
                    {
                        if (key == null)
                        {
                            message = L.T("The adapter settings key could not be opened.");
                            return false;
                        }
                        WriteRaw(key, "NameServer", p[2], AuditIo.Unesc(p[3]));
                    }
                    message = L.T("Static DNS restored.");
                }
                else
                {
                    message = L.T("The last network undo record is not recognized.");
                    return false;
                }
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return false;
            }
            List<string> keep = new List<string>();
            for (int i = 0; i < lines.Length; i++) if (i != last && lines[i].Trim().Length > 0) keep.Add(lines[i]);
            string error;
            if (!AuditIo.Rewrite(UndoFile, keep, out error))
                message += " " + L.F("The undo record could not be updated: {0}", error);
            return true;
        }

        private static string Shorten(string s, int max)
        {
            if (s.Length <= max) return s;
            return s.Substring(0, max) + "…";
        }
    }
}
