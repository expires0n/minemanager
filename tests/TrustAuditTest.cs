using System;
using System.Collections.Generic;

namespace MineManager
{
    internal static class TrustAuditTest
    {
        private static int Main()
        {
            int failures = 0;
            string json = "{\"ExclusionPath\":[\"C:\\\\\",\"C:\\\\Tools\\\\safe\"]," +
                "\"ExclusionExtension\":[\"exe\",\"txt\"]," +
                "\"ExclusionProcess\":[\"powershell.exe\",\"notepad.exe\"]," +
                "\"ExclusionIpAddress\":[\"0.0.0.0/0\"]}";
            HashSet<string> managed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            managed.Add("Path|C:\\Tools\\safe");
            List<DefenderExclusion> list = TrustAudit.ParseDefenderJson(json, managed);
            Check(list.Count == 7, "defender JSON arrays are parsed", ref failures);
            DefenderExclusion root = Find(list, "Path", "C:\\");
            Check(root != null && root.Risk == "high", "whole-drive exclusion is high risk", ref failures);
            DefenderExclusion safe = Find(list, "Path", "C:\\Tools\\safe");
            Check(safe != null && safe.Managed, "policy-managed exclusion is marked", ref failures);
            DefenderExclusion exe = Find(list, "Extension", "exe");
            Check(exe != null && exe.Risk == "high", "executable extension is high risk", ref failures);
            DefenderExclusion txt = Find(list, "Extension", "txt");
            Check(txt != null && txt.Risk == "warn", "document extension is a warning", ref failures);
            DefenderExclusion ps = Find(list, "Process", "powershell.exe");
            Check(ps != null && ps.Risk == "high", "PowerShell process exclusion is high risk", ref failures);
            DefenderExclusion ip = Find(list, "IpAddress", "0.0.0.0/0");
            Check(ip != null && ip.Risk == "high", "all-address exclusion is high risk", ref failures);

            List<DefenderExclusion> empty = TrustAudit.ParseDefenderJson("{\"ExclusionPath\":null}", null);
            Check(empty.Count == 0, "null exclusion list is safe", ref failures);

            Console.WriteLine(failures == 0 ? "ALL TRUST AUDIT TESTS PASSED" : failures + " TRUST AUDIT TEST(S) FAILED");
            return failures == 0 ? 0 : 1;
        }

        private static DefenderExclusion Find(List<DefenderExclusion> list, string type, string value)
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i].Type == type && list[i].Value.Equals(value, StringComparison.OrdinalIgnoreCase))
                    return list[i];
            return null;
        }

        private static void Check(bool ok, string what, ref int failures)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
            if (!ok) failures++;
        }
    }
}
