using System;
using System.Runtime.InteropServices;

namespace MineManager
{
    /// <summary>
    /// Creates a System Restore checkpoint under MineManager's own name. Used before
    /// a batch that contains a dangerous tweak, so a user does not have to rely on
    /// the WinUtil-named restore point that may not exist on a fresh system.
    /// </summary>
    internal static class RestorePoint
    {
        private const int BEGIN_SYSTEM_CHANGE = 100;
        private const int END_SYSTEM_CHANGE = 101;
        private const int MODIFY_SETTINGS = 12;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct RESTOREPOINTINFO
        {
            public int dwEventType;
            public int dwRestorePtType;
            public long llSequenceNumber;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string szDescription;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct STATEMGRSTATUS
        {
            public int nStatus;
            public long llSequenceNumber;
        }

        [DllImport("srclient.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SRSetRestorePointW(ref RESTOREPOINTINFO restorePoint,
            out STATEMGRSTATUS status);

        /// <summary>Creates one checkpoint. Never throws; returns false with a reason.</summary>
        public static bool Create(string reason, out string error)
        {
            error = "";
            string description = "MineManager: " + (string.IsNullOrEmpty(reason) ? "before system changes" : reason);
            if (description.Length > 200) description = description.Substring(0, 200);
            try
            {
                RESTOREPOINTINFO info = new RESTOREPOINTINFO();
                info.dwEventType = BEGIN_SYSTEM_CHANGE;
                info.dwRestorePtType = MODIFY_SETTINGS;
                info.llSequenceNumber = 0;
                info.szDescription = description;
                STATEMGRSTATUS status;
                bool ok = SRSetRestorePointW(ref info, out status);
                if (ok && status.nStatus == 0)
                {
                    AppLog.Info("System Restore point created: " + description);
                    return true;
                }
                error = "SRSetRestorePoint returned " + status.nStatus;
            }
            catch (Exception ex) { error = ex.Message; }

            // System Restore may be disabled on the machine. Enable it for the system
            // drive and try the documented cmdlet once; this is slower but reliable.
            try
            {
                string script = "Enable-ComputerRestore -Drive $Env:SystemDrive -ErrorAction Stop" +
                    "; Checkpoint-Computer -Description '" + description.Replace("'", "''") +
                    "' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop; Write-Host MM:CREATED";
                RunResult r = ProcRunner.RunPowerShell(script, 900, null, null);
                if (r.Success && r.Output != null && r.Output.IndexOf("MM:CREATED", StringComparison.Ordinal) >= 0)
                {
                    AppLog.Info("System Restore point created: " + description);
                    return true;
                }
                if (string.IsNullOrEmpty(error)) error = r.Output == null ? "checkpoint failed" : r.Output.Trim();
            }
            catch (Exception ex) { if (string.IsNullOrEmpty(error)) error = ex.Message; }

            AppLog.Warn("System Restore point could not be created: " + error);
            return false;
        }
    }
}
