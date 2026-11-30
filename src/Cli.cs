using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace MineManager
{
    /// <summary>Headless commands. Read-only by default; clean requires --yes.</summary>
    internal static class Cli
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AttachConsole(int processId);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AllocConsole();

        public static int Run(string[] args)
        {
            if (!AttachConsole(-1)) AllocConsole();
            try
            {
                if (!Console.IsOutputRedirected)
                {
                    Console.OutputEncoding = new UTF8Encoding(false);
                    StreamWriter w = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
                    w.AutoFlush = true;
                    Console.SetOut(w);
                }
            }
            catch { }

            string cmd = (args[0] ?? "").Trim().ToLowerInvariant();
            try
            {
                if (cmd == "--help" || cmd == "-h" || cmd == "/?" || cmd == "help") { Help(); return 0; }
                if (cmd == "--version" || cmd == "-v" || cmd == "version")
                {
                    Console.WriteLine("MineManager " + Version());
                    return 0;
                }
                if (cmd == "--list-tweaks") return ListTweaks();
                if (cmd == "--list-clean") return ListClean();
                if (cmd == "--list-startup") return ListStartup();
                if (cmd == "--export") return Export(args);
                if (cmd == "--clean") return Clean(args);
                Console.Error.WriteLine("Unknown option: " + args[0]);
                Help();
                return 2;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Error: " + ex.Message);
                AppLog.Exception("CLI failed: " + cmd, ex);
                return 1;
            }
        }

        private static string Version()
        {
            Version v = typeof(Cli).Assembly.GetName().Version;
            return v.Major + "." + v.Minor + "." + v.Build;
        }

        private static void Help()
        {
            Console.WriteLine("MineManager " + Version() + " · portable Windows maintenance");
            Console.WriteLine();
            Console.WriteLine("Usage: MineManager.exe <command> [options]");
            Console.WriteLine();
            Console.WriteLine("  --help                    Show this help");
            Console.WriteLine("  --version                 Print the version");
            Console.WriteLine("  --list-tweaks             List the tweak catalogue (id, group, title)");
            Console.WriteLine("  --list-clean              List cleanup targets and profiles");
            Console.WriteLine("  --list-startup            List startup entries and their state");
            Console.WriteLine("  --export <file.tsv>       Export a hardware report");
            Console.WriteLine("  --clean <profile> [--dry-run] [--yes]");
            Console.WriteLine("                            Clean safe | standard | deep (asks for --yes)");
            Console.WriteLine();
            Console.WriteLine("Without a command the normal window starts. Exit codes: 0 ok, 1 error, 2 usage.");
        }

        private static int ListTweaks()
        {
            List<Tweak> all = TweakCatalog.All();
            for (int i = 0; i < all.Count; i++)
            {
                Tweak t = all[i];
                string flags = (t.Danger ? " danger" : "") + (t.Irreversible ? " irreversible" : "");
                Console.WriteLine(t.Id + "\t" + t.Group + "\t" + t.Title + flags);
            }
            return 0;
        }

        private static int ListClean()
        {
            List<CleanTarget> all = Cleaner.BuildTargets();
            for (int i = 0; i < all.Count; i++)
            {
                CleanTarget t = all[i];
                Console.WriteLine(t.Profile + "\t" + (t.DefaultChecked ? "on" : "off") + "\t" + t.Name);
            }
            return 0;
        }

        private static int ListStartup()
        {
            List<StartupEntry> all = StartupScanner.Scan();
            for (int i = 0; i < all.Count; i++)
            {
                StartupEntry e = all[i];
                Console.WriteLine((e.Enabled ? "enabled" : "disabled") + "\t" + e.Source + "\t" + e.Name + "\t" + e.Command);
            }
            return 0;
        }

        private static int Export(string[] args)
        {
            if (args.Length < 2 || args[1].Trim().Length == 0)
            {
                Console.Error.WriteLine("Usage: MineManager.exe --export <file.tsv>");
                return 2;
            }
            string path = Path.GetFullPath(args[1]);
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            List<SpecSection> sections = Hardware.Collect(delegate(string step)
            {
                if (step.Length > 0) Console.Error.WriteLine(step);
            });
            File.WriteAllText(path, Hardware.ToText(sections), new UTF8Encoding(true));
            Console.WriteLine(L.F("Hardware report written: {0}", path));
            return 0;
        }

        private static int Clean(string[] args)
        {
            if (args.Length < 2)
            {
                Console.Error.WriteLine("Usage: MineManager.exe --clean <safe|standard|deep> [--dry-run] [--yes]");
                return 2;
            }
            int level;
            string p = args[1].Trim().ToLowerInvariant();
            if (p == "safe") level = 1;
            else if (p == "standard") level = 2;
            else if (p == "deep") level = 3;
            else { Console.Error.WriteLine("Unknown profile: " + p); return 2; }

            bool dry = false, yes = false;
            for (int i = 2; i < args.Length; i++)
            {
                string a = (args[i] ?? "").ToLowerInvariant();
                if (a == "--dry-run" || a == "-n") dry = true;
                else if (a == "--yes" || a == "-y") yes = true;
                else { Console.Error.WriteLine("Unknown option: " + args[i]); return 2; }
            }

            List<CleanTarget> targets = new List<CleanTarget>();
            List<CleanTarget> all = Cleaner.BuildTargets();
            for (int i = 0; i < all.Count; i++)
                if (all[i].Profile <= level) targets.Add(all[i]);

            Console.WriteLine(L.F("Profile: {0} ({1} targets)", p, targets.Count));
            long total = 0;
            for (int i = 0; i < targets.Count; i++)
            {
                CleanTarget t = targets[i];
                Cleaner.Measure(t);
                total += t.Size;
                Console.WriteLine("  " + t.Name + "\t" + Fmt.Size(t.Size) + "\t" + t.Files + " files");
            }
            Console.WriteLine(L.F("Reclaimable: {0}", Fmt.Size(total)));
            if (dry)
            {
                Console.WriteLine("Dry run: nothing was deleted.");
                return 0;
            }
            if (!yes)
            {
                Console.Error.WriteLine("Refusing to delete without --yes. Re-run with --yes after reviewing the list.");
                return 2;
            }
            if (!ProcRunner.IsElevated())
                Console.Error.WriteLine("Note: not elevated; protected files will be skipped.");
            for (int i = 0; i < targets.Count; i++)
            {
                CleanTarget t = targets[i];
                long freed = Cleaner.Clean(t);
                Console.WriteLine("  cleaned " + t.Name + "\t" + Fmt.Size(freed));
            }
            Console.WriteLine(L.F("Done: {0}", Fmt.Size(total)));
            return 0;
        }
    }
}
