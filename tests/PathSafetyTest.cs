using System;
using System.IO;

namespace MineManager
{
    internal static class PathSafetyTest
    {
        private static int _bad;

        private static void Main()
        {
            L.SetLanguage("en");
            string bare = Paths.Resolve("cmd.exe");
            Check("bare name resolves in System32",
                bare.StartsWith(Paths.Sys, StringComparison.OrdinalIgnoreCase), true);
            string app = AppDomain.CurrentDomain.BaseDirectory;
            string evil = Path.Combine(app, "mm-path-test.exe");
            File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), evil, true);
            try { Check("app-folder EXE rejected", Paths.Resolve(evil).Length == 0, true); }
            finally { try { File.Delete(evil); } catch { } }
            string system = Paths.Resolve(Path.Combine(Environment.SystemDirectory, "cmd.exe"));
            Check("System32 EXE accepted", system.Length > 0, true);

            if (!ProcRunner.IsElevated())
            {
                Console.WriteLine("SKIP PowerShell exit checks (the test process is not elevated).");
            }
            else
            {
                RunResult native = ProcRunner.RunPowerShell("& cmd.exe /c exit 7", 30, null, null);
                Check("PowerShell native exit", native.ExitCode, 7);
                RunResult thrown = ProcRunner.RunPowerShell("Write-Error 'boom'", 30, null, null);
                Check("PowerShell error exit", thrown.ExitCode, 1);
            }

            Console.WriteLine(_bad == 0 ? "ALL PATH/PROC TESTS PASSED" : (_bad + " TEST(S) FAILED"));
            Environment.ExitCode = _bad == 0 ? 0 : 1;
        }

        private static void Check(string name, object actual, object expect)
        {
            bool ok = object.Equals(actual, expect);
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name + " => " + actual +
                (ok ? "" : " (expected " + expect + ")"));
            if (!ok) _bad++;
        }
    }
}
