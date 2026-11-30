using System;
using System.Collections.Generic;

namespace MineManager
{
    internal static class ServicesTest
    {
        private static int Main()
        {
            int failures = 0;
            try
            {
                string error;
                List<ServiceInfo> list = Services.List(out error);
                Check(error.Length == 0, "service list: " + error, ref failures);
                Check(list.Count > 10, "service list is populated", ref failures);
                Check(Services.IsProtected("RpcSs"), "RpcSs is protected", ref failures);
                Check(Services.IsProtected("Winmgmt"), "Winmgmt is protected", ref failures);
                Check(!Services.IsProtected("Spooler"), "Spooler is not on the protected list", ref failures);

                ServiceInfo fake = new ServiceInfo();
                fake.Name = "RpcSs";
                fake.StartMode = "Auto";
                error = "";
                Check(!Services.SetStartMode(fake, "Disabled", out error), "protected change is refused", ref failures);
                Check(error.Length > 0, "refusal explains itself", ref failures);
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL exception => " + ex.Message);
                failures++;
            }
            Console.WriteLine(failures == 0 ? "ALL SERVICE TESTS PASSED" : failures + " SERVICE TEST(S) FAILED");
            return failures == 0 ? 0 : 1;
        }

        private static void Check(bool ok, string what, ref int failures)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
            if (!ok) failures++;
        }
    }
}
