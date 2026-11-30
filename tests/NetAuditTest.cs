using System;
using System.Collections.Generic;

namespace MineManager
{
    internal static class NetAuditTest
    {
        private static int Main()
        {
            int failures = 0;
            string sample =
                "# comment\r\n" +
                "127.0.0.1 localhost\r\n" +
                "10.0.0.5 intranet.contoso.com # mapped\r\n" +
                "\r\n" +
                "0.0.0.0 ads.example.com\r\n" +
                "  # another comment\r\n";
            List<HostsEntry> entries = NetAudit.ParseHosts(sample);
            Check(entries.Count == 3, "hosts parser skips comments and blanks", ref failures);
            Check(entries.Count > 0 && entries[0].Loopback, "loopback mapping is recognized", ref failures);
            Check(entries.Count > 1 && entries[1].Host == "intranet.contoso.com", "hostname and inline comment parse", ref failures);
            Check(entries.Count > 1 && entries[1].Ip == "10.0.0.5", "mapped IP parses", ref failures);
            Check(entries.Count > 2 && !entries[2].Loopback, "non-loopback mapping is flagged", ref failures);

            NetOverride loop = entries.Count > 0 ? NetAudit.ClassifyHost(entries[0]) : null;
            NetOverride mapped = entries.Count > 1 ? NetAudit.ClassifyHost(entries[1]) : null;
            Check(loop != null && loop.Risk == "info" && !loop.Fixable, "loopback mapping is informational", ref failures);
            Check(mapped != null && mapped.Risk == "high" && mapped.Fixable, "mapped non-loopback host is high risk", ref failures);

            Console.WriteLine(failures == 0 ? "ALL NETWORK AUDIT TESTS PASSED" : failures + " NETWORK AUDIT TEST(S) FAILED");
            return failures == 0 ? 0 : 1;
        }

        private static void Check(bool ok, string what, ref int failures)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
            if (!ok) failures++;
        }
    }
}
