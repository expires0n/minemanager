using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace MineManager
{
    internal static class ShellExtTest
    {
        private static int Main()
        {
            int failures = 0;
            string clsid = "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}";
            string handler = @"Software\Classes\*\shellex\ContextMenuHandlers\MineManagerTest";
            string clsidKey = @"Software\Classes\CLSID\" + clsid;
            string undoFile = Path.Combine(AuditIo.DataDir, "shell-ext-undo.tsv");
            string undoBackup = undoFile + ".test-backup";
            bool hadUndo = File.Exists(undoFile);
            try
            {
                if (hadUndo) File.Copy(undoFile, undoBackup, true);
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(handler))
                    k.SetValue("", clsid);
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(clsidKey + @"\InprocServer32"))
                    k.SetValue("", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "shell32.dll"));

                List<ShellExtension> list = ShellExt.Scan(true);
                ShellExtension e = Find(list, clsid);
                Check(e != null, "test handler is discovered", ref failures);
                Check(e != null && !e.Blocked, "handler starts unblocked", ref failures);

                string error, detail;
                bool ok = ShellExt.SetBlocked(e, true, out error, out detail);
                Check(ok, "handler can be blocked: " + error, ref failures);
                ShellExtension blocked = Find(ShellExt.Scan(true), clsid);
                Check(blocked != null && blocked.Blocked, "block list is visible in a new scan", ref failures);

                string undoMessage;
                ok = ShellExt.UndoLast(out undoMessage);
                Check(ok, "block can be undone: " + undoMessage, ref failures);
                ShellExtension afterUndo = Find(ShellExt.Scan(true), clsid);
                Check(afterUndo != null && !afterUndo.Blocked, "undo restores the unblocked state", ref failures);

                ok = ShellExt.SetBlocked(afterUndo, true, out error, out detail);
                Check(ok, "handler can be blocked again: " + error, ref failures);
                ShellExtension blockedAgain = Find(ShellExt.Scan(true), clsid);
                ok = ShellExt.SetBlocked(blockedAgain, false, out error, out detail);
                Check(ok, "handler can be unblocked: " + error, ref failures);
                ShellExtension active = Find(ShellExt.Scan(true), clsid);
                Check(active != null && !active.Blocked, "unblock removes the block-list value", ref failures);
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL exception => " + ex.Message);
                failures++;
            }
            finally
            {
                try { Registry.CurrentUser.DeleteSubKeyTree(handler, false); } catch { }
                try { Registry.CurrentUser.DeleteSubKeyTree(clsidKey, false); } catch { }
                try
                {
                    using (RegistryKey b = Registry.CurrentUser.OpenSubKey(
                        @"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked", true))
                        if (b != null) b.DeleteValue(clsid, false);
                }
                catch { }
                try
                {
                    if (File.Exists(undoFile)) File.Delete(undoFile);
                    if (hadUndo && File.Exists(undoBackup)) File.Move(undoBackup, undoFile);
                }
                catch { }
            }
            Console.WriteLine(failures == 0 ? "ALL SHELL EXTENSION TESTS PASSED" : failures + " SHELL EXTENSION TEST(S) FAILED");
            return failures == 0 ? 0 : 1;
        }

        private static ShellExtension Find(List<ShellExtension> list, string clsid)
        {
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i].Clsid, clsid, StringComparison.OrdinalIgnoreCase)) return list[i];
            return null;
        }

        private static void Check(bool ok, string what, ref int failures)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
            if (!ok) failures++;
        }
    }
}
