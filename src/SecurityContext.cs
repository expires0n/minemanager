using System;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace MineManager
{
    /// <summary>
    /// Detects the over-the-shoulder (OTS) elevation case: the process is elevated
    /// with an administrator account while a different user is signed in to the
    /// interactive desktop. HKCU and %TEMP% writes then land in the administrator's
    /// profile, not in the profile of the person using the program.
    /// </summary>
    internal static class SecurityContext
    {
        private const int WTS_CURRENT_SESSION = -1;
        private const int WTSUserName = 5;
        private const int WTSDomainName = 7;

        [DllImport("Wtsapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool WTSQuerySessionInformation(IntPtr server, int sessionId,
            int infoClass, out IntPtr buffer, out int bytes);

        [DllImport("Wtsapi32.dll")]
        private static extern void WTSFreeMemory(IntPtr memory);

        private static bool _probed;
        private static bool _ots;
        private static string _interactive = "";

        public static bool OverTheShoulder
        {
            get { Probe(); return _ots; }
        }

        public static string CurrentUser
        {
            get
            {
                try { return WindowsIdentity.GetCurrent().Name; }
                catch { return Environment.UserDomainName + "\\" + Environment.UserName; }
            }
        }

        public static string InteractiveUser
        {
            get { Probe(); return _interactive; }
        }

        public static string Explanation
        {
            get
            {
                if (!OverTheShoulder) return "";
                return L.F("MineManager is running elevated as {0}, but the signed-in user is {1}. " +
                    "HKCU and %TEMP% changes apply to the elevated account, not to {1}'s desktop profile.",
                    CurrentUser, InteractiveUser);
            }
        }

        private static void Probe()
        {
            if (_probed) return;
            _probed = true;
            try
            {
                string user = Query(WTSUserName);
                string domain = Query(WTSDomainName);
                _interactive = (domain.Length > 0 ? domain + "\\" : "") + user;
                if (user.Length == 0) return;
                string current = Environment.UserName;
                _ots = !string.Equals(current, user, StringComparison.OrdinalIgnoreCase);
            }
            catch { _ots = false; }
        }

        private static string Query(int infoClass)
        {
            IntPtr buffer = IntPtr.Zero;
            int bytes = 0;
            try
            {
                if (!WTSQuerySessionInformation(IntPtr.Zero, WTS_CURRENT_SESSION, infoClass,
                    out buffer, out bytes) || buffer == IntPtr.Zero || bytes <= 2) return "";
                return Marshal.PtrToStringUni(buffer) ?? "";
            }
            finally
            {
                if (buffer != IntPtr.Zero) WTSFreeMemory(buffer);
            }
        }
    }
}
