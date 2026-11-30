using System;
using System.Collections.Generic;

namespace MineManager
{
    internal static class SleepWakeTest
    {
        private static int Main()
        {
            int failures = 0;
            try
            {
                string requests =
                    "DISPLAY:\r\n" +
                    "  None.\r\n" +
                    "SYSTEM:\r\n" +
                    "  [PROCESS] \\Device\\HarddiskVolume3\\Tools\\backup.exe\r\n" +
                    "  [SERVICE] Windows Update\r\n" +
                    "AWAYMODE:\r\n" +
                    "  None.\r\n";
                List<SleepBlocker> blockers = SleepWake.ParseRequests(requests);
                Check(blockers.Count == 2, "two sleep blockers parsed", ref failures);
                Check(blockers[0].Type == "PROCESS" && blockers[0].Caller.EndsWith("backup.exe"), "process blocker parsed", ref failures);
                Check(blockers[1].Type == "SERVICE" && blockers[1].Caller == "Windows Update", "service blocker parsed", ref failures);

                List<SleepBlocker> section = SleepWake.ParseRequests("SYSTEM:\r\n  A caller without a bracket\r\n");
                Check(section.Count == 1 && section[0].Type == "SYSTEM", "section fallback parsed", ref failures);

                List<SleepBlocker> denied = SleepWake.ParseRequests(
                    "SYSTEM:\r\nThis command requires administrator privileges and must be executed from an elevated command prompt.\r\n");
                Check(denied.Count == 0, "powercfg permission error is not a blocker", ref failures);
                denied = SleepWake.ParseRequests("SYSTEM:\r\nBu komut yönetici ayrıcalıkları gerektirir.\r\n");
                Check(denied.Count == 0, "localized powercfg permission error is not a blocker", ref failures);

                string armed = "The following devices are armed to wake the computer:\r\n" +
                    "HID Keyboard Device\r\nNetwork Adapter\r\n";
                string programmable = "The following devices can wake the computer:\r\n" +
                    "HID Keyboard Device\r\nWake Timer Adapter\r\n";
                List<WakeDevice> devices = SleepWake.ParseDevices(armed, programmable);
                Check(devices.Count == 3, "wake device union is deduplicated", ref failures);
                Check(devices[0].Armed, "armed devices sort first", ref failures);
                bool keyboard = false, timer = false;
                for (int i = 0; i < devices.Count; i++)
                {
                    if (devices[i].Name == "HID Keyboard Device" && devices[i].Armed && devices[i].Programmable) keyboard = true;
                    if (devices[i].Name == "Wake Timer Adapter" && !devices[i].Armed && devices[i].Programmable) timer = true;
                }
                Check(keyboard, "armed programmable device merged", ref failures);
                Check(timer, "programmable-only device kept", ref failures);
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL exception => " + ex.Message);
                failures++;
            }
            Console.WriteLine(failures == 0 ? "ALL SLEEP/WAKE TESTS PASSED" : failures + " SLEEP/WAKE TEST(S) FAILED");
            return failures == 0 ? 0 : 1;
        }

        private static void Check(bool ok, string what, ref int failures)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
            if (!ok) failures++;
        }
    }
}
