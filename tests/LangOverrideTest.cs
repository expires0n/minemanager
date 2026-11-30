using System;
using System.IO;
using System.Text;

namespace MineManager
{
    internal static class LangOverrideTest
    {
        private static int Main()
        {
            int failures = 0;
            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lang");
            string file = Path.Combine(dir, "tr.ini");
            try
            {
                Directory.CreateDirectory(dir);
                File.WriteAllText(file, "Ready=Hazır\\nTest\r\n# comment\r\n", new UTF8Encoding(true));
                L.SetLanguage("tr");
                Check(L.T("Ready") == "Hazır\nTest", "UTF-8 override wins over the in-box string", ref failures);
                Check(L.T("Cancel") == "İptal", "built-in Turkish string still resolves", ref failures);
                L.SetLanguage("en");
                Check(L.T("Ready") == "Ready", "English ignores the Turkish override", ref failures);
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL exception => " + ex.Message);
                failures++;
            }
            finally
            {
                try { if (File.Exists(file)) File.Delete(file); } catch { }
                try { if (Directory.Exists(dir) && Directory.GetFiles(dir).Length == 0) Directory.Delete(dir); } catch { }
            }
            Console.WriteLine(failures == 0 ? "ALL LANGUAGE OVERRIDE TESTS PASSED" : failures + " LANGUAGE TEST(S) FAILED");
            return failures == 0 ? 0 : 1;
        }

        private static void Check(bool ok, string what, ref int failures)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
            if (!ok) failures++;
        }
    }
}
