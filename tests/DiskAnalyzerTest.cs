using System;
using System.IO;
using System.Threading;

namespace MineManager
{
    internal static class DiskAnalyzerTest
    {
        private static int Main()
        {
            int failures = 0;
            string root = Path.Combine(Path.GetTempPath(), "mm-disk-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "big"));
                Directory.CreateDirectory(Path.Combine(root, "small", "nested"));
                Write(Path.Combine(root, "big", "a.bin"), 3 * 1024 * 1024);
                Write(Path.Combine(root, "small", "b.bin"), 2 * 1024 * 1024);
                Write(Path.Combine(root, "small", "nested", "c.txt"), 1024);

                DiskReport r = DiskAnalyzer.Analyze(root, CancellationToken.None, null);
                Check(r.Error.Length == 0, "no error: " + r.Error, ref failures);
                Check(r.FileCount == 3, "three files", ref failures);
                Check(r.Total == 3 * 1024 * 1024 + 2 * 1024 * 1024 + 1024, "total size", ref failures);
                Check(r.Folders.Count == 2, "two top-level folders", ref failures);
                Check(r.Folders.Count > 0 && r.Folders[0].Name == "big", "largest folder first", ref failures);
                Check(r.Files.Count == 3 && r.Files[0].Size == 3 * 1024 * 1024, "largest file first", ref failures);

                CancellationTokenSource c = new CancellationTokenSource();
                c.Cancel();
                DiskReport cancelled = DiskAnalyzer.Analyze(root, c.Token, null);
                Check(cancelled.Cancelled, "cancellation is reported", ref failures);
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL exception => " + ex.Message);
                failures++;
            }
            finally
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
            }
            Console.WriteLine(failures == 0 ? "ALL DISK ANALYZER TESTS PASSED" : failures + " DISK TEST(S) FAILED");
            return failures == 0 ? 0 : 1;
        }

        private static void Write(string path, int bytes)
        {
            byte[] data = new byte[bytes];
            for (int i = 0; i < data.Length; i++) data[i] = (byte)(i & 255);
            File.WriteAllBytes(path, data);
        }

        private static void Check(bool ok, string what, ref int failures)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
            if (!ok) failures++;
        }
    }
}
