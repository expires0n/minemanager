using System;
using System.Collections.Generic;

namespace MineManager
{
    internal static class BootTrustTest
    {
        private static int Main()
        {
            int failures = 0;
            try
            {
                BootTrustInput good = Input();
                good.Uefi = true;
                good.SecureBootEnabled = true;
                good.CaStatus = "Updated";
                good.Build = 19045;
                good.Volumes.Add(Volume("C:", 1, 1));
                BootTrustReport r = BootTrust.Evaluate(good);
                Check(r.Overall == "ok", "healthy UEFI report is OK", ref failures);
                Check(Has(r, "Secure Boot", "ok"), "secure boot row is OK", ref failures);
                Check(Has(r, "2023 UEFI CA", "ok"), "updated CA row is OK", ref failures);

                BootTrustInput off = Input();
                off.Uefi = true;
                off.SecureBootEnabled = false;
                off.CaStatus = "NotStarted";
                BootTrustReport r2 = BootTrust.Evaluate(off);
                Check(r2.Overall == "warn", "disabled Secure Boot is a warning", ref failures);
                Check(Has(r2, "Secure Boot", "warn"), "secure boot warning is present", ref failures);
                Check(Has(r2, "2023 UEFI CA", "na"), "CA is not applicable when Secure Boot is off", ref failures);

                BootTrustInput ca = Input();
                ca.Uefi = true;
                ca.SecureBootEnabled = true;
                ca.CaStatus = "NotStarted";
                ca.Build = 22631;
                BootTrustReport r3 = BootTrust.Evaluate(ca);
                Check(Has(r3, "2023 UEFI CA", "warn"), "expired CA date is a warning", ref failures);
                Check(Has(r3, "OS support", "warn"), "23H2 past support is a warning", ref failures);

                BootTrustInput error = Input();
                error.Uefi = true;
                error.SecureBootEnabled = true;
                error.CaStatus = "InProgress";
                error.CaError = unchecked((int)0x80070005);
                BootTrustReport r4 = BootTrust.Evaluate(error);
                Check(Has(r4, "2023 UEFI CA", "warn"), "CA servicing error is a warning", ref failures);
                string caDetail = Detail(r4, "2023 UEFI CA");
                Check(caDetail.Length > 0, "CA error has a decoded detail", ref failures);

                BootTrustInput bios = Input();
                bios.Uefi = false;
                BootTrustReport r5 = BootTrust.Evaluate(bios);
                Check(Has(r5, "Secure Boot", "na"), "legacy BIOS is not applicable", ref failures);
                Check(r5.Overall != "warn", "legacy BIOS alone is not a warning", ref failures);

                BootTrustInput recovery = Input();
                recovery.Uefi = true;
                recovery.SecureBootEnabled = true;
                recovery.CaStatus = "Updated";
                recovery.Volumes.Add(Volume("D:", 1, 0));
                BootTrustReport r6 = BootTrust.Evaluate(recovery);
                Check(Has(r6, "BitLocker D:", "warn"), "protected volume without recovery password warns", ref failures);

                BootTrustInput unknown = Input();
                unknown.Uefi = true;
                unknown.SecureBootEnabled = true;
                unknown.CaStatus = "Updated";
                unknown.Build = 99999;
                BootTrustReport r7 = BootTrust.Evaluate(unknown);
                Check(Has(r7, "OS support", "info"), "unknown build is informational, not a false warning", ref failures);
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL exception => " + ex.Message);
                failures++;
            }
            Console.WriteLine(failures == 0 ? "ALL BOOT TRUST TESTS PASSED" : failures + " BOOT TRUST TEST(S) FAILED");
            return failures == 0 ? 0 : 1;
        }

        private static BootTrustInput Input()
        {
            BootTrustInput i = new BootTrustInput();
            i.Now = new DateTime(2026, 11, 30);
            i.Build = 19045;
            i.Uefi = true;
            i.SecureBootEnabled = true;
            i.CaStatus = "Updated";
            i.BitLockerAvailable = true;
            return i;
        }

        private static BootTrustVolume Volume(string letter, int protection, int passwords)
        {
            BootTrustVolume v = new BootTrustVolume();
            v.Letter = letter;
            v.Protection = protection;
            v.RecoveryPasswords = passwords;
            return v;
        }

        private static bool Has(BootTrustReport r, string label, string status)
        {
            for (int i = 0; i < r.Checks.Count; i++)
                if (r.Checks[i].Label == label && r.Checks[i].Status == status) return true;
            return false;
        }

        private static string Detail(BootTrustReport r, string label)
        {
            for (int i = 0; i < r.Checks.Count; i++)
                if (r.Checks[i].Label == label) return r.Checks[i].Detail;
            return "";
        }

        private static void Check(bool ok, string what, ref int failures)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
            if (!ok) failures++;
        }
    }
}
