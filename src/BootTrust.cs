using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace MineManager
{
    internal class BootTrustCheck
    {
        public string Label = "";
        public string Value = "";
        public string Status = "info";   // ok, warn, info, na
        public string Detail = "";
    }

    internal class BootTrustVolume
    {
        public string Letter = "";
        public int Protection = -1;      // 0 off, 1 on, 2 unknown
        public int RecoveryPasswords;
        public string Detail = "";
    }

    internal class BootTrustInput
    {
        public bool Uefi;
        public bool? SecureBootEnabled;
        public string CaStatus = "";
        public int CaError;
        public int Build;
        public string Edition = "";
        public DateTime Now = DateTime.Now;
        public bool BitLockerAvailable;
        public List<BootTrustVolume> Volumes = new List<BootTrustVolume>();
        public string LastServicing = "";
        public string Note = "";
    }

    internal class BootTrustReport
    {
        public List<BootTrustCheck> Checks = new List<BootTrustCheck>();
        public string Overall = "info";
        public string Summary = "";
        public string Note = "";
    }

    /// <summary>
    /// Read-only boot trust report: Secure Boot and the 2023 UEFI CA servicing
    /// state, BitLocker recovery readiness and the operating-system support
    /// window. It deliberately never writes AvailableUpdates and never changes
    /// a firmware variable.
    /// </summary>
    internal static class BootTrust
    {
        private static readonly DateTime CaExpiry = new DateTime(2026, 6, 24);

        [DllImport("kernel32.dll")]
        private static extern bool GetFirmwareType(out uint firmwareType);

        public static BootTrustReport Read()
        {
            BootTrustInput i = new BootTrustInput();
            i.Now = DateTime.Now;
            i.Build = Environment.OSVersion.Version.Build;
            try
            {
                uint fw;
                i.Uefi = GetFirmwareType(out fw) && fw == 2;
            }
            catch { i.Note = L.T("Firmware type could not be read."); }

            using (RegistryKey k = Reg.Open(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State"))
            {
                if (k != null)
                {
                    object v = null;
                    try { v = k.GetValue("UEFISecureBootEnabled"); } catch { }
                    if (v != null)
                    {
                        try { i.SecureBootEnabled = Convert.ToInt32(v, CultureInfo.InvariantCulture) == 1; }
                        catch { }
                    }
                }
            }

            using (RegistryKey k = Reg.Open(@"SYSTEM\CurrentControlSet\Control\SecureBoot\Servicing"))
            {
                if (k != null)
                {
                    i.CaStatus = Reg.Str(k, "UEFICA2023Status");
                    i.CaError = Reg.Int(k, "UEFICA2023Error", 0);
                }
            }

            using (RegistryKey k = Reg.Open(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                i.Edition = Reg.Str(k, "EditionID");

            ReadBitLocker(i);
            ReadServicingEvent(i);
            return Evaluate(i);
        }

        private static void ReadBitLocker(BootTrustInput i)
        {
            try
            {
                ManagementScope scope = new ManagementScope(
                    @"\\.\root\cimv2\security\microsoftvolumeencryption");
                scope.Connect();
                i.BitLockerAvailable = true;
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope,
                    new ObjectQuery("SELECT * FROM Win32_EncryptableVolume")))
                {
                    foreach (ManagementObject mo in s.Get())
                    {
                        using (mo)
                        {
                            BootTrustVolume v = new BootTrustVolume();
                            try { v.Letter = Convert.ToString(mo["DriveLetter"], CultureInfo.InvariantCulture); }
                            catch { }
                            if (string.IsNullOrEmpty(v.Letter)) v.Letter = L.T("volume");
                            try
                            {
                                ManagementBaseObject op = mo.InvokeMethod("GetProtectionStatus", null, null);
                                if (op != null) v.Protection = Convert.ToInt32(op["ProtectionStatus"], CultureInfo.InvariantCulture);
                            }
                            catch { }
                            try
                            {
                                ManagementBaseObject inp = mo.GetMethodParameters("GetKeyProtectors");
                                inp["KeyProtectorType"] = 3;   // numerical recovery password
                                ManagementBaseObject op = mo.InvokeMethod("GetKeyProtectors", inp, null);
                                if (op != null)
                                {
                                    string[] ids = op["VolumeKeyProtectorID"] as string[];
                                    v.RecoveryPasswords = ids == null ? 0 : ids.Length;
                                }
                            }
                            catch { }
                            i.Volumes.Add(v);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                i.BitLockerAvailable = false;
                i.Note = L.F("BitLocker status is not available: {0}", ex.Message);
            }
        }

        private static void ReadServicingEvent(BootTrustInput i)
        {
            try
            {
                string xpath = "*[System[Provider[@Name='TPM-WMI'] and " +
                    "(EventID=1801 or EventID=1808)]]";
                EventLogQuery q = new EventLogQuery("System", PathType.LogName, xpath);
                q.ReverseDirection = true;
                using (EventLogReader reader = new EventLogReader(q))
                {
                    EventRecord rec = reader.ReadEvent();
                    if (rec == null) return;
                    using (rec)
                    {
                        string when = rec.TimeCreated.HasValue
                            ? rec.TimeCreated.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm", L.Culture)
                            : L.T("unknown time");
                        string what = "";
                        try { what = rec.FormatDescription() ?? ""; }
                        catch { }
                        if (what.Length > 150) what = what.Substring(0, 150) + "…";
                        i.LastServicing = L.F("Event {0} · {1}", rec.Id, when) +
                            (what.Length > 0 ? " · " + what : "");
                    }
                }
            }
            catch { }
        }

        public static BootTrustReport Evaluate(BootTrustInput i)
        {
            if (i == null) i = new BootTrustInput();
            if (i.Now == DateTime.MinValue) i.Now = DateTime.Now;
            BootTrustReport r = new BootTrustReport();
            r.Note = i.Note ?? "";

            if (!i.Uefi)
            {
                Add(r, "Firmware", "Legacy BIOS", "na",
                    L.T("Secure Boot and the UEFI CA update do not apply to this firmware."));
            }
            else
            {
                Add(r, "Firmware", "UEFI", "ok", "");
            }

            if (!i.Uefi)
            {
                Add(r, "Secure Boot", L.T("Not applicable"), "na", "");
            }
            else if (!i.SecureBootEnabled.HasValue)
            {
                Add(r, "Secure Boot", L.T("Unknown"), "warn",
                    L.T("The Secure Boot state could not be read. Open System Information to confirm it."));
            }
            else if (!i.SecureBootEnabled.Value)
            {
                Add(r, "Secure Boot", L.T("Off"), "warn",
                    L.T("Secure Boot is disabled; boot-level protection is not active."));
            }
            else
            {
                Add(r, "Secure Boot", L.T("On"), "ok", "");
            }

            if (!i.Uefi || !i.SecureBootEnabled.HasValue || !i.SecureBootEnabled.Value)
            {
                Add(r, "2023 UEFI CA", L.T("Not applicable"), "na", "");
            }
            else
            {
                string ca = (i.CaStatus ?? "").Trim();
                string detail = "";
                if (i.CaError != 0)
                    detail = L.F("Servicing error 0x{0:X8}: {1}", i.CaError, WinErr.Explain(i.CaError));
                if (ca.Equals("Updated", StringComparison.OrdinalIgnoreCase))
                    Add(r, "2023 UEFI CA", L.T("Updated"), "ok", detail);
                else if (ca.Equals("InProgress", StringComparison.OrdinalIgnoreCase))
                    Add(r, "2023 UEFI CA", L.T("In progress"), "warn",
                        Join(detail, L.T("Windows is still applying the 2023 CA update.")));
                else if (ca.Equals("NotStarted", StringComparison.OrdinalIgnoreCase))
                    Add(r, "2023 UEFI CA", L.T("Not started"), i.Now > CaExpiry ? "warn" : "info",
                        Join(detail, i.Now > CaExpiry
                            ? L.T("The old boot certificates have expired. Run Windows Update to receive the 2023 CA.")
                            : L.T("Windows has not applied the 2023 CA yet; keep Windows Update enabled.")));
                else
                    Add(r, "2023 UEFI CA", L.T("Not reported"), "warn",
                        Join(detail, L.T("Windows has no 2023 CA servicing record. Check Windows Update before the old certificates expire.")));
            }

            AddOsSupport(r, i);

            if (!i.BitLockerAvailable)
            {
                Add(r, "BitLocker", L.T("Not available"), "info",
                    L.T("The BitLocker WMI namespace is unavailable on this edition."));
            }
            else if (i.Volumes == null || i.Volumes.Count == 0)
            {
                Add(r, "BitLocker", L.T("No volumes"), "info",
                    L.T("No BitLocker-protected volume was found."));
            }
            else
            {
                for (int n = 0; n < i.Volumes.Count; n++)
                {
                    BootTrustVolume v = i.Volumes[n];
                    string label = L.F("BitLocker {0}", string.IsNullOrEmpty(v.Letter) ? L.T("volume") : v.Letter);
                    if (v.Protection == 1 && v.RecoveryPasswords == 0)
                        Add(r, label, L.T("Protected"), "warn",
                            L.T("This volume has no numerical recovery password. Add one before BitLocker asks for recovery."));
                    else if (v.Protection == 1)
                        Add(r, label, L.T("Protected"), "ok",
                            L.F("{0} recovery password protector(s).", v.RecoveryPasswords));
                    else if (v.Protection == 0)
                        Add(r, label, L.T("Off"), "info",
                            L.T("BitLocker protection is off for this volume."));
                    else
                        Add(r, label, L.T("Unknown"), "info", "");
                }
            }

            Add(r, "Last servicing event", i.LastServicing.Length > 0 ? i.LastServicing : L.T("None found"),
                "info", i.LastServicing.Length > 0 ? "" : L.T("No TPM-WMI 1801/1808 event was found."));

            bool warn = false;
            bool ok = false;
            for (int n = 0; n < r.Checks.Count; n++)
            {
                if (r.Checks[n].Status == "warn") warn = true;
                if (r.Checks[n].Status == "ok") ok = true;
            }
            r.Overall = warn ? "warn" : (ok ? "ok" : "info");
            r.Summary = warn
                ? L.T("Boot trust needs attention. Review the highlighted rows.")
                : (ok ? L.T("Boot trust looks current. No action is required.")
                      : L.T("Boot trust is not applicable on this PC."));
            return r;
        }

        private static void AddOsSupport(BootTrustReport r, BootTrustInput i)
        {
            int b = i.Build;
            if (b == 19045)
            {
                DateTime end = new DateTime(2027, 10, 12);
                Add(r, L.T("OS support"), L.T("Windows 10 22H2 · ESU"),
                    i.Now <= end ? "ok" : "warn",
                    i.Now <= end
                        ? L.T("Consumer ESU is available through 2027-10-12.")
                        : L.T("Consumer ESU ended on 2027-10-12. Upgrade to a supported Windows release."));
            }
            else if (b == 22621)
            {
                DateTime end = new DateTime(2025, 10, 14);
                Add(r, L.T("OS support"), L.T("Windows 11 22H2"),
                    i.Now <= end ? "ok" : "warn",
                    i.Now <= end ? L.F("Support ends {0}.", "2025-10-14")
                                 : L.T("Windows 11 22H2 is out of support. Upgrade to a supported release."));
            }
            else if (b == 22631)
            {
                DateTime end = new DateTime(2026, 11, 10);
                Add(r, L.T("OS support"), L.T("Windows 11 23H2"),
                    i.Now <= end ? "ok" : "warn",
                    i.Now <= end ? L.F("Support ends {0}.", "2026-11-10")
                                 : L.T("Windows 11 23H2 is out of support. Upgrade to a supported release."));
            }
            else if (b == 26100 || b == 26200)
            {
                Add(r, L.T("OS support"), L.F("Windows 11 build {0}", b), "info",
                    L.T("Support depends on the Windows edition. Check the Microsoft lifecycle page."));
            }
            else
            {
                Add(r, L.T("OS support"), L.F("Windows build {0}", b), "info",
                    L.T("No built-in support date for this build. Check the Microsoft lifecycle page."));
            }
        }

        private static void Add(BootTrustReport r, string label, string value, string status, string detail)
        {
            BootTrustCheck c = new BootTrustCheck();
            c.Label = label;
            c.Value = value;
            c.Status = status;
            c.Detail = detail ?? "";
            r.Checks.Add(c);
        }

        private static string Join(string a, string b)
        {
            if (string.IsNullOrEmpty(a)) return b ?? "";
            if (string.IsNullOrEmpty(b)) return a;
            return a + " " + b;
        }
    }
}
