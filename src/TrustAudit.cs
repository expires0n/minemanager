using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace MineManager
{
    internal class TrustItem
    {
        public string Category = "";
        public string Scope = "";
        public string Name = "";
        public string Detail = "";
        public string Risk = "info";
        public string FixKind = "";
        public string FixData = "";
        public bool Fixable;
        public bool Managed;
    }

    internal class TrustReport
    {
        public List<TrustItem> Items = new List<TrustItem>();
        public string Note = "";
        public bool DefenderAvailable = true;
    }

    internal class DefenderExclusion
    {
        public string Type = "";
        public string Value = "";
        public bool Managed;
        public string Risk = "warn";
        public string Detail = "";
    }

    /// <summary>
    /// Audits the two trust stores that malware abuses most: Defender
    /// exclusions and user/distrusted certificate stores. Every removal is
    /// exact, backed up, and undoable. Machine root CAs are counted, not removed.
    /// </summary>
    internal static class TrustAudit
    {
        private static string UndoFile { get { return Path.Combine(AuditIo.DataDir, "trust-undo.tsv"); } }

        public static TrustReport Scan()
        {
            TrustReport r = new TrustReport();
            List<string> notes = new List<string>();
            try { AddDefender(r); } catch (Exception ex) { notes.Add("Defender: " + ex.Message); }
            try { AddCertificates(r, notes); } catch (Exception ex) { notes.Add("Certificates: " + ex.Message); }
            r.Note = string.Join(" · ", notes.ToArray());
            r.Items.Sort(delegate(TrustItem a, TrustItem b)
            {
                int c = string.Compare(a.Category, b.Category, StringComparison.OrdinalIgnoreCase);
                if (c != 0) return c;
                c = string.Compare(a.Scope, b.Scope, StringComparison.OrdinalIgnoreCase);
                if (c != 0) return c;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return r;
        }

        private static void AddDefender(TrustReport r)
        {
            string json;
            string error;
            if (!ReadDefenderJson(out json, out error))
            {
                r.DefenderAvailable = false;
                r.Note = L.F("Defender preferences could not be read: {0}", error);
                return;
            }
            HashSet<string> managed = DefenderPolicyValues();
            List<DefenderExclusion> list = ParseDefenderJson(json, managed);
            for (int i = 0; i < list.Count; i++)
            {
                DefenderExclusion d = list[i];
                TrustItem t = new TrustItem();
                t.Category = "Defender";
                t.Scope = L.T("Machine");
                t.Name = d.Type + ": " + d.Value;
                t.Detail = d.Detail;
                t.Risk = d.Risk;
                t.Managed = d.Managed;
                t.FixKind = "defender";
                t.FixData = d.Type + "|" + AuditIo.Esc(d.Value);
                t.Fixable = !d.Managed;
                r.Items.Add(t);
            }
        }

        public static bool ReadDefenderJson(out string json, out string error)
        {
            json = "";
            error = "";
            string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                @"WindowsPowerShell\v1.0\powershell.exe");
            if (!File.Exists(ps))
            {
                error = L.T("Windows PowerShell was not found.");
                return false;
            }
            string script = "try { Get-MpPreference | Select-Object ExclusionPath,ExclusionExtension," +
                "ExclusionProcess,ExclusionIpAddress | ConvertTo-Json -Compress -Depth 4 } catch { Write-Error $_; exit 1 }";
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            try
            {
                RunResult rr = ProcRunner.Run(ps,
                    "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded,
                    60, null, null);
                if (!rr.Success)
                {
                    error = WinErr.Explain(rr.ExitCode);
                    if (!string.IsNullOrEmpty(rr.Output)) error += " " + Shorten(rr.Output, 180);
                    return false;
                }
                json = rr.Output ?? "";
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static List<DefenderExclusion> ParseDefenderJson(string json, HashSet<string> managed)
        {
            List<DefenderExclusion> list = new List<DefenderExclusion>();
            if (string.IsNullOrEmpty(json)) return list;
            object root = null;
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = 8 * 1024 * 1024;
                root = ser.DeserializeObject(json);
            }
            catch { return list; }
            Dictionary<string, object> obj = root as Dictionary<string, object>;
            if (obj == null) return list;
            AddValues(list, obj, "ExclusionPath", "Path", "Managed");
            AddValues(list, obj, "ExclusionExtension", "Extension", "Managed");
            AddValues(list, obj, "ExclusionProcess", "Process", "Managed");
            AddValues(list, obj, "ExclusionIpAddress", "IpAddress", "Managed");
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            List<DefenderExclusion> unique = new List<DefenderExclusion>();
            for (int i = 0; i < list.Count; i++)
            {
                string key = list[i].Type + "|" + list[i].Value;
                if (seen.ContainsKey(key)) continue;
                seen[key] = true;
                if (managed != null) list[i].Managed = managed.Contains(key);
                Classify(list[i]);
                unique.Add(list[i]);
            }
            return unique;
        }

        private static void AddValues(List<DefenderExclusion> list, Dictionary<string, object> obj,
            string field, string type, string unused)
        {
            object o;
            if (!obj.TryGetValue(field, out o) || o == null) return;
            string s = o as string;
            if (s != null)
            {
                AddOne(list, type, s);
                return;
            }
            object[] arr = o as object[];
            if (arr == null) return;
            for (int i = 0; i < arr.Length; i++)
            {
                string v = arr[i] as string;
                if (v != null) AddOne(list, type, v);
            }
        }

        private static void AddOne(List<DefenderExclusion> list, string type, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            DefenderExclusion d = new DefenderExclusion();
            d.Type = type;
            d.Value = value.Trim();
            list.Add(d);
        }

        private static void Classify(DefenderExclusion d)
        {
            string v = (d.Value ?? "").Trim().ToLowerInvariant();
            if (d.Type == "Path")
            {
                string root = Environment.GetEnvironmentVariable("SystemDrive");
                if (string.IsNullOrEmpty(root)) root = "C:";
                root = root.TrimEnd('\\').ToLowerInvariant();
                string[] broad = new string[] { root + "\\", root + "\\windows", root + "\\windows\\system32",
                    root + "\\users", root + "\\users\\public", root + "\\programdata", "%windir%",
                    "%systemroot%", "%programdata%", "%temp%", "%tmp%", "%userprofile%\\downloads" };
                if (v == "*" || v == root || v == root + "\\*")
                {
                    d.Risk = "high";
                    d.Detail = L.T("A whole-drive exclusion disables scanning for every file on that drive.");
                }
                else
                {
                    for (int i = 0; i < broad.Length; i++)
                    {
                        if (v.StartsWith(broad[i], StringComparison.Ordinal))
                        {
                            d.Risk = "high";
                            d.Detail = L.T("A broad system or user-folder exclusion weakens Defender protection.");
                            return;
                        }
                    }
                    d.Risk = "warn";
                    d.Detail = L.T("Defender will not scan this path.");
                }
            }
            else if (d.Type == "Extension")
            {
                string[] risky = new string[] { "exe", "dll", "ps1", "bat", "cmd", "js", "vbs", "scr", "msi", "hta", "jar", "lnk", "reg", "com" };
                d.Risk = "warn";
                for (int i = 0; i < risky.Length; i++)
                {
                    if (v.TrimStart('.') == risky[i]) { d.Risk = "high"; break; }
                }
                d.Detail = d.Risk == "high"
                    ? L.T("An executable or script extension exclusion lets common malware run unscanned.")
                    : L.T("Defender will skip files with this extension.");
            }
            else if (d.Type == "Process")
            {
                string[] risky = new string[] { "*", "powershell.exe", "pwsh.exe", "cmd.exe", "wscript.exe",
                    "cscript.exe", "mshta.exe", "rundll32.exe", "regsvr32.exe", "certutil.exe", "bitsadmin.exe",
                    "installutil.exe", "msbuild.exe" };
                d.Risk = "warn";
                for (int i = 0; i < risky.Length; i++)
                {
                    if (v == risky[i] || v.EndsWith("\\" + risky[i], StringComparison.Ordinal))
                    {
                        d.Risk = "high";
                        break;
                    }
                }
                d.Detail = d.Risk == "high"
                    ? L.T("A scripting or LOLBin process exclusion is commonly abused to run malware.")
                    : L.T("Defender will not scan files touched by this process.");
            }
            else if (d.Type == "IpAddress")
            {
                if (v == "*" || v == "0.0.0.0/0" || v == "any" || v == "::/0")
                {
                    d.Risk = "high";
                    d.Detail = L.T("An all-address exclusion disables network inspection.");
                }
                else
                {
                    d.Risk = "warn";
                    d.Detail = L.T("Defender will skip this IP address.");
                }
            }
            else
            {
                d.Risk = "warn";
                d.Detail = L.T("Defender exclusion.");
            }
        }

        public static HashSet<string> DefenderPolicyValues()
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AddPolicyValues(set, @"SOFTWARE\Policies\Microsoft\Windows Defender\Exclusions\Paths", "Path");
            AddPolicyValues(set, @"SOFTWARE\Policies\Microsoft\Windows Defender\Exclusions\Extensions", "Extension");
            AddPolicyValues(set, @"SOFTWARE\Policies\Microsoft\Windows Defender\Exclusions\Processes", "Process");
            AddPolicyValues(set, @"SOFTWARE\Policies\Microsoft\Windows Defender\Exclusions\IpAddresses", "IpAddress");
            AddPolicyValues(set, @"SOFTWARE\Microsoft\Windows Defender\Exclusions\Paths", "Path");
            AddPolicyValues(set, @"SOFTWARE\Microsoft\Windows Defender\Exclusions\Extensions", "Extension");
            AddPolicyValues(set, @"SOFTWARE\Microsoft\Windows Defender\Exclusions\Processes", "Process");
            AddPolicyValues(set, @"SOFTWARE\Microsoft\Windows Defender\Exclusions\IpAddresses", "IpAddress");
            return set;
        }

        private static void AddPolicyValues(HashSet<string> set, string path, string type)
        {
            using (RegistryKey k = Reg.Open("HKLM\\" + path))
            {
                if (k == null) return;
                string[] names = null;
                try { names = k.GetValueNames(); } catch { }
                if (names == null) return;
                for (int i = 0; i < names.Length; i++)
                {
                    if (names[i].Length == 0) continue;
                    set.Add(type + "|" + names[i]);
                }
            }
        }

        private static void AddCertificates(TrustReport r, List<string> notes)
        {
            ScanStore(r, StoreLocation.CurrentUser, StoreName.Root, true);
            ScanStore(r, StoreLocation.CurrentUser, StoreName.Disallowed, true);
            ScanStore(r, StoreLocation.LocalMachine, StoreName.Disallowed, false);
            int machineRoots = 0;
            try
            {
                using (X509Store store = new X509Store(StoreName.Root, StoreLocation.LocalMachine))
                {
                    store.Open(OpenFlags.ReadOnly);
                    machineRoots = store.Certificates.Count;
                }
            }
            catch (Exception ex) { notes.Add("Machine root count: " + ex.Message); }
            TrustItem count = new TrustItem();
            count.Category = "Certificate";
            count.Scope = L.T("Machine");
            count.Name = L.F("Machine root store: {0} certificates", machineRoots);
            count.Detail = L.T("Read-only summary. Machine root CAs are never bulk-removed from this audit.");
            count.Risk = "info";
            count.Fixable = false;
            r.Items.Add(count);
        }

        private static void ScanStore(TrustReport r, StoreLocation location, StoreName name, bool userScope)
        {
            using (X509Store store = new X509Store(name, location))
            {
                store.Open(OpenFlags.ReadOnly);
                foreach (X509Certificate2 cert in store.Certificates)
                {
                    string thumb = (cert.Thumbprint ?? "").ToUpperInvariant();
                    if (thumb.Length == 0) continue;
                    TrustItem t = new TrustItem();
                    t.Category = "Certificate";
                    t.Scope = userScope ? L.T("Current user") : L.T("Machine");
                    string simple = cert.GetNameInfo(X509NameType.SimpleName, false);
                    t.Name = simple.Length > 0 ? simple : cert.Subject;
                    t.Detail = L.F("{0} · issuer: {1} · expires: {2} · {3}",
                        name == StoreName.Root ? L.T("Trusted root") : L.T("Distrusted"),
                        cert.Issuer, cert.NotAfter.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), thumb);
                    if (name == StoreName.Root)
                    {
                        t.Risk = "warn";
                        t.Detail += " · " + L.T("Any certificate signed by this root is trusted.");
                    }
                    else
                    {
                        t.Risk = "warn";
                        t.Detail += " · " + L.T("Removing this entry makes the certificate trusted again.");
                    }
                    t.FixKind = "cert";
                    t.FixData = (location == StoreLocation.CurrentUser ? "U" : "M") + "|" +
                        name + "|" + thumb;
                    t.Fixable = name == StoreName.Disallowed || location == StoreLocation.CurrentUser;
                    r.Items.Add(t);
                }
            }
        }

        public static bool Reset(TrustItem item, out string error, out string detail)
        {
            error = "";
            detail = "";
            if (item == null || !item.Fixable)
            {
                error = L.T("This trust entry cannot be removed automatically.");
                return false;
            }
            bool machine = item.FixKind == "defender" ||
                (item.FixKind == "cert" && item.FixData.StartsWith("M|", StringComparison.Ordinal));
            if (!ProcRunner.IsElevated() && machine)
            {
                error = L.T("Removing a machine trust entry requires administrator rights.");
                return false;
            }
            if (item.FixKind == "defender") return RemoveDefender(item, out error, out detail);
            if (item.FixKind == "cert") return RemoveCertificate(item, out error, out detail);
            error = L.T("Unknown trust entry type.");
            return false;
        }

        private static bool RemoveDefender(TrustItem item, out string error, out string detail)
        {
            error = "";
            detail = "";
            string[] p = item.FixData.Split('|');
            if (p.Length < 2)
            {
                error = L.T("The Defender exclusion record is not valid.");
                return false;
            }
            string type = p[0];
            string value = AuditIo.Unesc(p[1]);
            string arg = DefenderArg(type);
            if (arg.Length == 0)
            {
                error = L.T("Unknown Defender exclusion type.");
                return false;
            }
            string json;
            string psError;
            ReadDefenderJson(out json, out psError);
            string backup = "";
            if (json.Length > 0)
            {
                try
                {
                    Directory.CreateDirectory(AuditIo.BackupDir);
                    backup = Path.Combine(AuditIo.BackupDir, "defender-" + AuditIo.Stamp() + ".json");
                    File.WriteAllText(backup, json, new UTF8Encoding(false));
                }
                catch { backup = ""; }
            }
            string script;
            try
            {
                script = "Remove-MpPreference -" + arg + " " + PsLiteral(value) +
                    " -ErrorAction Stop; exit 0";
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                @"WindowsPowerShell\v1.0\powershell.exe");
            RunResult rr = ProcRunner.Run(ps,
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded,
                60, null, null);
            if (!rr.Success)
            {
                error = L.F("Remove-MpPreference failed: {0}", WinErr.Explain(rr.ExitCode));
                if (!string.IsNullOrEmpty(rr.Output)) error += " " + Shorten(rr.Output, 160);
                return false;
            }
            string record = "D\t" + type + "\t" + AuditIo.Esc(value);
            if (!AuditIo.Append(UndoFile, record, out error))
            {
                AddDefender(value, arg);
                return false;
            }
            detail = L.F("Defender exclusion removed: {0}. Backup: {1}", value,
                backup.Length > 0 ? backup : L.T("preference JSON not saved"));
            return true;
        }

        private static bool RemoveCertificate(TrustItem item, out string error, out string detail)
        {
            error = "";
            detail = "";
            string[] p = item.FixData.Split('|');
            if (p.Length < 3)
            {
                error = L.T("The certificate record is not valid.");
                return false;
            }
            StoreLocation location = p[0] == "M" ? StoreLocation.LocalMachine : StoreLocation.CurrentUser;
            StoreName name = p[1] == "Root" ? StoreName.Root : StoreName.Disallowed;
            string thumb = p[2];
            if (!AuditIo.SafeArg(thumb))
            {
                error = L.T("The certificate thumbprint is not valid.");
                return false;
            }
            X509Certificate2 target = null;
            try
            {
                using (X509Store store = new X509Store(name, location))
                {
                    store.Open(OpenFlags.ReadWrite);
                    foreach (X509Certificate2 cert in store.Certificates)
                    {
                        if (string.Equals(cert.Thumbprint, thumb, StringComparison.OrdinalIgnoreCase))
                        {
                            target = cert;
                            break;
                        }
                    }
                    if (target == null)
                    {
                        error = L.T("The certificate was not found in the store.");
                        return false;
                    }
                    byte[] raw = target.Export(X509ContentType.Cert);
                    Directory.CreateDirectory(AuditIo.BackupDir);
                    string backup = Path.Combine(AuditIo.BackupDir, "cert-" + thumb + ".cer");
                    File.WriteAllBytes(backup, raw);
                    store.Remove(target);
                    string record = "C\t" + p[0] + "\t" + p[1] + "\t" + thumb + "\t" +
                        Convert.ToBase64String(raw);
                    if (!AuditIo.Append(UndoFile, record, out error))
                    {
                        store.Add(new X509Certificate2(raw));
                        return false;
                    }
                    detail = L.F("Certificate removed: {0}. Backup: {1}", item.Name, backup);
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            finally
            {
                if (target != null) target.Dispose();
            }
        }

        private static bool AddDefender(string value, string arg)
        {
            try
            {
                string script = "Add-MpPreference -" + arg + " " + PsLiteral(value) + " -ErrorAction Stop; exit 0";
                string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
                string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                    @"WindowsPowerShell\v1.0\powershell.exe");
                RunResult rr = ProcRunner.Run(ps,
                    "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded,
                    60, null, null);
                return rr.Success;
            }
            catch { return false; }
        }

        private static string DefenderArg(string type)
        {
            if (type == "Path") return "ExclusionPath";
            if (type == "Extension") return "ExclusionExtension";
            if (type == "Process") return "ExclusionProcess";
            if (type == "IpAddress") return "ExclusionIpAddress";
            return "";
        }

        private static string PsLiteral(string s)
        {
            if (s.IndexOf('\r') >= 0 || s.IndexOf('\n') >= 0)
                throw new ArgumentException("PowerShell argument contains a newline.");
            return "'" + (s ?? "").Replace("'", "''") + "'";
        }

        public static bool UndoLast(out string message)
        {
            message = "";
            string[] lines = AuditIo.ReadLines(UndoFile);
            int last = lines.Length - 1;
            while (last >= 0 && string.IsNullOrWhiteSpace(lines[last])) last--;
            if (last < 0)
            {
                message = L.T("No trust change to undo.");
                return false;
            }
            string[] p = lines[last].Split('\t');
            try
            {
                if (p[0] == "D" && p.Length >= 3)
                {
                    string type = p[1];
                    string value = AuditIo.Unesc(p[2]);
                    string arg = DefenderArg(type);
                    if (arg.Length == 0 || !AddDefender(value, arg))
                    {
                        message = L.T("The Defender exclusion could not be restored.");
                        return false;
                    }
                    message = L.F("Defender exclusion restored: {0}", value);
                }
                else if (p[0] == "C" && p.Length >= 5)
                {
                    StoreLocation location = p[1] == "M" ? StoreLocation.LocalMachine : StoreLocation.CurrentUser;
                    StoreName name = p[2] == "Root" ? StoreName.Root : StoreName.Disallowed;
                    byte[] raw = Convert.FromBase64String(p[4]);
                    using (X509Store store = new X509Store(name, location))
                    {
                        store.Open(OpenFlags.ReadWrite);
                        using (X509Certificate2 cert = new X509Certificate2(raw))
                            store.Add(cert);
                    }
                    message = L.T("Certificate restored.");
                }
                else
                {
                    message = L.T("The last trust undo record is not recognized.");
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
            s = (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            if (s.Length <= max) return s;
            return s.Substring(0, max) + "…";
        }
    }
}
