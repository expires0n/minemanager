using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace MineManager
{
    internal static class StartupTest
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        private const string Name = "MineManager.StartupTest";

        private static int Main()
        {
            int failures = 0;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                    k.SetValue(Name, "\"" + Environment.GetEnvironmentVariable("WINDIR") + "\\System32\\cmd.exe\" /c exit");
                DeleteApproval();

                StartupEntry e = Find();
                Check(e != null, "entry is discovered", ref failures);
                Check(e != null && e.Enabled, "entry starts enabled", ref failures);

                string error = "";
                Check(StartupScanner.SetEnabled(e, false, out error), "disable succeeds: " + error, ref failures);
                e = Find();
                Check(e != null && !e.Enabled, "entry is disabled after apply", ref failures);

                error = "";
                Check(StartupScanner.SetEnabled(e, true, out error), "enable succeeds: " + error, ref failures);
                e = Find();
                Check(e != null && e.Enabled, "entry is enabled after apply", ref failures);
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL exception => " + ex.Message);
                failures++;
            }
            finally
            {
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                        if (k != null) k.DeleteValue(Name, false);
                    DeleteApproval();
                }
                catch { }
            }
            Console.WriteLine(failures == 0 ? "ALL STARTUP TESTS PASSED" : failures + " STARTUP TEST(S) FAILED");
            return failures == 0 ? 0 : 1;
        }

        private static StartupEntry Find()
        {
            List<StartupEntry> all = StartupScanner.Scan();
            for (int i = 0; i < all.Count; i++)
                if (string.Equals(all[i].Name, Name, StringComparison.OrdinalIgnoreCase)) return all[i];
            return null;
        }

        private static void DeleteApproval()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ApprovedKey, true))
                if (k != null) k.DeleteValue(Name, false);
        }

        private static void Check(bool ok, string what, ref int failures)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
            if (!ok) failures++;
        }
    }
}
