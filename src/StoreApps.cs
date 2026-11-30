using System;
using System.Collections.Generic;
using System.IO;

namespace MineManager
{
    internal class StoreApp
    {
        public string Name = "";
        public string Version = "";
        public string Publisher = "";
        public string FullName = "";
        public string Location = "";
    }

    internal static class StoreApps
    {
        private const string ListScript =
            "[Console]::OutputEncoding=[Text.Encoding]::UTF8; " +
            "$ErrorActionPreference='SilentlyContinue'; " +
            "Get-AppxPackage | Where-Object { -not $_.IsFramework -and -not $_.NonRemovable } | Sort-Object Name | ForEach-Object { " +
            "$_.Name + [char]9 + $_.Version + [char]9 + $_.Publisher + [char]9 + " +
            "$_.PackageFullName + [char]9 + $_.InstallLocation }";

        public static List<StoreApp> List(out string error)
        {
            error = "";
            List<StoreApp> list = new List<StoreApp>();
            RunResult r;
            if (Native.IsAdmin())
            {
                r = ProcRunner.RunPowerShell(ListScript, 120, null, new CancelFlag());
            }
            else
            {
                string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                    "WindowsPowerShell\\v1.0\\powershell.exe");
                r = ProcRunner.Run(ps, "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" +
                    ListScript + "\"", 120, null, new CancelFlag());
            }
            if (!r.Ok)
            {
                error = r.Output.Trim();
                if (error.Length == 0) error = L.T("Could not read the Store app list.");
                return list;
            }
            string[] lines = r.Output.Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                string[] p = line.Split('\t');
                if (p.Length < 5) continue;
                StoreApp a = new StoreApp();
                a.Name = p[0];
                a.Version = p[1];
                a.Publisher = p[2];
                a.FullName = p[3];
                a.Location = p[4];
                list.Add(a);
            }
            return list;
        }

        public static bool Remove(StoreApp app, out string error)
        {
            error = "";
            if (app == null || app.FullName.Length == 0)
            {
                error = L.T("Select a Store app first.");
                return false;
            }
            string safe = app.FullName.Replace("'", "''");
            string script = "$ErrorActionPreference='Stop'; " +
                "$p = Get-AppxPackage | Where-Object { $_.PackageFullName -eq '" + safe + "' }; " +
                "if (-not $p) { Write-Error 'Package not found'; exit 2 }; " +
                "Remove-AppxPackage -Package '" + safe + "' -ErrorAction Stop";
            RunResult r = ProcRunner.RunPowerShell(script, 300, null, new CancelFlag());
            if (!r.Ok)
            {
                error = r.Output.Trim();
                if (error.Length == 0) error = L.F("Remove failed (exit {0}).", r.ExitCode);
                AppLog.Warn("STORE APP remove failed: " + app.FullName + " " + error);
                return false;
            }
            AppLog.Info("STORE APP removed: " + app.FullName);
            return true;
        }
    }
}
