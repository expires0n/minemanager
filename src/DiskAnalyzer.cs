using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace MineManager
{
    internal class DiskFolderInfo
    {
        public string Name;
        public string Path;
        public long Size;
        public int Files;
    }

    internal class DiskFileInfo
    {
        public string Path;
        public long Size;
    }

    internal class DiskReport
    {
        public string Root = "";
        public long Total;
        public long FileCount;
        public List<DiskFolderInfo> Folders = new List<DiskFolderInfo>();
        public List<DiskFileInfo> Files = new List<DiskFileInfo>();
        public bool Cancelled;
        public string Error = "";
    }

    internal static class DiskAnalyzer
    {
        private const int MaxFiles = 250;

        public static DiskReport Analyze(string root, CancellationToken token,
            Action<long, long, string> progress)
        {
            DiskReport report = new DiskReport();
            try { report.Root = Path.GetFullPath(root); }
            catch (Exception ex) { report.Error = ex.Message; return report; }
            if (!Directory.Exists(report.Root))
            {
                report.Error = L.T("The folder does not exist.");
                return report;
            }

            string prefix = report.Root;
            if (!prefix.EndsWith("\\")) prefix += "\\";
            Dictionary<string, DiskFolderInfo> folders =
                new Dictionary<string, DiskFolderInfo>(StringComparer.OrdinalIgnoreCase);
            List<DiskFileInfo> largest = new List<DiskFileInfo>();
            Stack<string> pending = new Stack<string>();
            pending.Push(report.Root);
            long seen = 0;

            try
            {
                while (pending.Count > 0)
                {
                    token.ThrowIfCancellationRequested();
                    string dir = pending.Pop();
                    string[] subs = null;
                    try { subs = Directory.GetDirectories(dir); }
                    catch { }
                    if (subs != null)
                    {
                        for (int i = 0; i < subs.Length; i++)
                        {
                            try
                            {
                                FileAttributes a = File.GetAttributes(subs[i]);
                                if ((a & FileAttributes.ReparsePoint) != 0) continue;
                            }
                            catch { continue; }
                            pending.Push(subs[i]);
                        }
                    }

                    string[] files = null;
                    try { files = Directory.GetFiles(dir); }
                    catch { }
                    if (files == null) continue;
                    for (int i = 0; i < files.Length; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        string file = files[i];
                        long size;
                        try
                        {
                            FileAttributes fa = File.GetAttributes(file);
                            if ((fa & FileAttributes.ReparsePoint) != 0) continue;
                            size = new FileInfo(file).Length;
                        }
                        catch { continue; }

                        seen++;
                        report.Total += size;
                        report.FileCount++;

                        string rel = file.Substring(prefix.Length);
                        int slash = rel.IndexOf('\\');
                        string key = slash > 0 ? rel.Substring(0, slash) : "";
                        DiskFolderInfo fi;
                        if (!folders.TryGetValue(key, out fi))
                        {
                            fi = new DiskFolderInfo();
                            fi.Name = key.Length == 0 ? "" : key;
                            fi.Path = key.Length == 0 ? report.Root : Path.Combine(report.Root, key);
                            folders[key] = fi;
                        }
                        fi.Size += size;
                        fi.Files++;

                        if (largest.Count < MaxFiles)
                        {
                            DiskFileInfo df = new DiskFileInfo();
                            df.Path = file;
                            df.Size = size;
                            largest.Add(df);
                        }
                        else
                        {
                            int min = 0;
                            for (int k = 1; k < largest.Count; k++)
                                if (largest[k].Size < largest[min].Size) min = k;
                            if (size > largest[min].Size)
                            {
                                largest[min].Path = file;
                                largest[min].Size = size;
                            }
                        }

                        if ((seen & 511) == 0 && progress != null)
                        {
                            try { progress(report.Total, report.FileCount, dir); }
                            catch { }
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                report.Cancelled = true;
            }
            catch (Exception ex)
            {
                report.Error = ex.Message;
            }

            foreach (DiskFolderInfo fi in folders.Values)
            {
                if (fi.Name.Length == 0) fi.Name = L.T("Files in the root");
                report.Folders.Add(fi);
            }
            report.Folders.Sort(delegate(DiskFolderInfo a, DiskFolderInfo b)
            { return b.Size.CompareTo(a.Size); });
            largest.Sort(delegate(DiskFileInfo a, DiskFileInfo b)
            { return b.Size.CompareTo(a.Size); });
            report.Files = largest;
            return report;
        }
    }
}
