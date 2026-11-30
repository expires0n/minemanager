using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace MineManager
{
    internal static class BrowserAuditTest
    {
        private static int Main()
        {
            int failures = 0;
            string temp = Path.Combine(Path.GetTempPath(), "mm-browser-test-" + Guid.NewGuid().ToString("N"));
            string policyKey = @"Software\MineManager\BrowserAuditTestPolicy";
            string undoFile = Path.Combine(AuditIo.DataDir, "browser-policy-undo.tsv");
            string undoBackup = undoFile + ".test-backup";
            bool hadUndo = File.Exists(undoFile);
            try
            {
                if (hadUndo) File.Copy(undoFile, undoBackup, true);
                string id = "abcdefghijklmnopabcdefghijklmnop";
                string versionDir = Path.Combine(temp, "Default", "Extensions", id, "1.2.3");
                Directory.CreateDirectory(Path.Combine(versionDir, "_locales", "en"));
                File.WriteAllText(Path.Combine(versionDir, "manifest.json"),
                    "{\"name\":\"__MSG_extName__\",\"version\":\"1.2.3\",\"default_locale\":\"en\"," +
                    "\"permissions\":[\"tabs\",\"cookies\"],\"host_permissions\":[\"<all_urls>\"]," +
                    "\"update_url\":\"https://clients2.google.com/service/update2/crx\"}");
                File.WriteAllText(Path.Combine(versionDir, "_locales", "en", "messages.json"),
                    "{\"extName\":{\"message\":\"Localized test extension\"}}");
                File.WriteAllText(Path.Combine(temp, "Local State"),
                    "{\"profile\":{\"info_cache\":{\"Default\":{\"name\":\"Work profile\"}}}}");

                List<BrowserExtension> installed = BrowserAudit.ScanProfile("Chrome", temp, false);
                Check(installed.Count == 1, "profile extension is discovered", ref failures);
                BrowserExtension e = installed.Count > 0 ? installed[0] : null;
                Check(e != null && e.Name == "Localized test extension", "localized manifest name is resolved", ref failures);
                Check(e != null && e.Profile == "Work profile", "profile display name is resolved", ref failures);
                Check(e != null && e.Flags.IndexOf("Sensitive", StringComparison.OrdinalIgnoreCase) >= 0,
                    "sensitive permissions are flagged", ref failures);
                Check(e != null && e.Flags.IndexOf("Broad", StringComparison.OrdinalIgnoreCase) >= 0,
                    "broad host access is flagged", ref failures);

                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(policyKey))
                    k.SetValue("ExtensionInstallForcelist", id + ";https://example.com/update",
                        RegistryValueKind.String);
                List<BrowserExtension> policy = BrowserAudit.ScanPolicyKey(RegistryHive.CurrentUser,
                    RegistryView.Default, policyKey, "Chrome", false);
                Check(policy.Count == 1, "forcelist policy is discovered", ref failures);
                BrowserExtension p = policy.Count > 0 ? policy[0] : null;
                Check(p != null && p.Id == id && p.Source == "Policy", "policy row has the extension ID", ref failures);
                Check(p != null && p.Risk == "high" && p.Flags.IndexOf("non-domain", StringComparison.OrdinalIgnoreCase) >= 0,
                    "policy on a non-domain PC is high risk", ref failures);

                string error, detail;
                bool ok = BrowserAudit.RemovePolicy(p, out error, out detail);
                Check(ok, "policy value can be removed: " + error, ref failures);
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(policyKey))
                    Check(k != null && k.GetValue("ExtensionInstallForcelist") == null, "policy value is gone", ref failures);
                string undoMessage;
                ok = BrowserAudit.UndoLast(out undoMessage);
                Check(ok, "policy removal can be undone: " + undoMessage, ref failures);
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(policyKey))
                    Check(k != null && Convert.ToString(k.GetValue("ExtensionInstallForcelist")).Contains("example.com"),
                        "undo restores the policy value", ref failures);

                string id2 = "ponmlkjihgfedcbaponmlkjihgfedcba";
                string settingsJson = "{\"" + id2 + "\":{\"installation_mode\":\"force_installed\"}," +
                    "\"otheridotheridotheridotheridother\":{\"installation_mode\":\"blocked\"}}";
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(policyKey, true))
                    k.SetValue("ExtensionSettings", settingsJson, RegistryValueKind.String);
                List<BrowserExtension> settings = BrowserAudit.ScanPolicyKey(RegistryHive.CurrentUser,
                    RegistryView.Default, policyKey, "Chrome", false);
                BrowserExtension s = null;
                for (int i = 0; i < settings.Count; i++)
                    if (settings[i].Id == id2 && settings[i].PolicyValueName == "ExtensionSettings") s = settings[i];
                Check(s != null, "ExtensionSettings policy row is discovered", ref failures);
                ok = BrowserAudit.RemovePolicy(s, out error, out detail);
                Check(ok, "one ExtensionSettings entry can be removed: " + error, ref failures);
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(policyKey))
                {
                    string left = Convert.ToString(k.GetValue("ExtensionSettings"));
                    Check(left.IndexOf(id2, StringComparison.OrdinalIgnoreCase) < 0,
                        "removed extension is gone from ExtensionSettings", ref failures);
                    Check(left.IndexOf("otheridotherid", StringComparison.OrdinalIgnoreCase) >= 0,
                        "other ExtensionSettings entries are preserved", ref failures);
                }
                ok = BrowserAudit.UndoLast(out undoMessage);
                Check(ok, "ExtensionSettings removal can be undone: " + undoMessage, ref failures);
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(policyKey))
                    Check(Convert.ToString(k.GetValue("ExtensionSettings")).IndexOf(id2,
                        StringComparison.OrdinalIgnoreCase) >= 0, "undo restores ExtensionSettings", ref failures);
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL exception => " + ex.Message);
                failures++;
            }
            finally
            {
                try { Registry.CurrentUser.DeleteSubKeyTree(policyKey, false); } catch { }
                try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { }
                try
                {
                    if (File.Exists(undoFile)) File.Delete(undoFile);
                    if (hadUndo && File.Exists(undoBackup)) File.Move(undoBackup, undoFile);
                }
                catch { }
            }
            Console.WriteLine(failures == 0 ? "ALL BROWSER AUDIT TESTS PASSED" : failures + " BROWSER AUDIT TEST(S) FAILED");
            return failures == 0 ? 0 : 1;
        }

        private static void Check(bool ok, string what, ref int failures)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
            if (!ok) failures++;
        }
    }
}
