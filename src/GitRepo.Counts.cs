using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Twigline
{
    // Number of added and removed lines per file
    public partial class GitRepo
    {
        const int MaxCountedFiles = 1000;        // new files, which are read here and not by git
        const int MaxCountedBytes = 4 << 20;     // per file

        struct LineCount { public int Added, Removed; }

        /// <summary>Fills in the line counts of a file list. Git has to compare all contents for this, so the list is shown before.</summary>
        /// <param name="sha">The commit the files belong to; null for the working tree.</param>
        public async Task CountLinesAsync(IList<FileItem> files, string sha, CancellationToken ct)
        {
            // Files that git compares in one run
            foreach (var g in files.Where(f => !IsNew(f, sha) && f.Code != 'U').GroupBy(f => f.Range != null ? "" : f.Sha ?? sha ?? (f.Staged ? "staged" : "unstaged")).ToList())
            {
                DiffRange r = g.First().Range;
                var a = new List<string>();
                if (r != null || g.Key == "staged" || g.Key == "unstaged")
                {
                    a.AddRange(new[] { "-c", "diff.autoRefreshIndex=false", "diff" });   // no lock file that another operation could run into
                    if (g.Key == "staged") a.Add("--cached");
                    // Without a renamed file in the list, both of its names are listed
                    a.Add(r != null || g.Any(f => f.OldPath != null) ? "-M" : "--no-renames");
                    if (r != null) a.Add(r.From);
                    if (r != null && !r.ToDisk) a.Add(r.To);
                }
                else a.AddRange(new[] { "show", "--diff-merges=first-parent", "--no-show-signature", "--format=", "-M", g.Key });
                a.InsertRange(a.IndexOf("-M") >= 0 ? a.IndexOf("-M") : a.IndexOf("--no-renames"), new[] { "--no-ext-diff", "--numstat", "-z" });
                a.Add("--");
                Dictionary<string, LineCount> counts = ParseNumstat(Need(await GitRunner.RunAsync(Root, ct, a.ToArray())));
                foreach (FileItem f in g)
                {
                    LineCount c;
                    if (counts.TryGetValue(f.Path, out c)) f.SetCount(c.Added, c.Removed);
                }
            }

            List<FileItem> added = files.Where(f => IsNew(f, sha)).Take(MaxCountedFiles).ToList();
            if (added.Count == 0) return;
            string[] paths = added.Select(f => f.Path).ToArray();
            int[] lines = await Task.Run(() => paths.Select(p => ct.IsCancellationRequested ? -1 : CountFile(p)).ToArray());
            if (ct.IsCancellationRequested) return;
            for (int i = 0; i < lines.Length; i++) added[i].SetCount(lines[i], lines[i] < 0 ? -1 : 0);
        }

        // Not known to git yet
        static bool IsNew(FileItem f, string sha) { return f.Code == '?' && (sha == null || f.Range != null); }

        // "added TAB removed TAB path"; for a renamed file the path is empty and both names follow. Binary files have "-" for both numbers.
        static Dictionary<string, LineCount> ParseNumstat(string raw)
        {
            var d = new Dictionary<string, LineCount>();
            string[] t = raw.Split('\0');
            for (int i = 0; i < t.Length; i++)
            {
                string[] f = t[i].TrimStart('\n').Split(new[] { '\t' }, 3);
                if (f.Length < 3) continue;
                string path = f[2];
                if (path == "" && i + 2 < t.Length) { path = t[i + 2]; i += 2; }
                LineCount c;
                if (!int.TryParse(f[0], out c.Added)) c.Added = -1;
                if (!int.TryParse(f[1], out c.Removed)) c.Removed = -1;
                d[path] = c;
            }
            return d;
        }

        // Counts like git; -1 for files that are binary, too large or not readable
        int CountFile(string path)
        {
            try
            {
                using (var s = new FileStream(FullPath(path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (s.Length > MaxCountedBytes) return -1;
                    var b = new byte[64 * 1024];
                    int lines = 0;
                    byte last = (byte)'\n';
                    bool first = true;
                    for (int n; (n = s.Read(b, 0, b.Length)) > 0; first = false)
                    {
                        if (first && Array.IndexOf(b, (byte)0, 0, Math.Min(n, 8000)) >= 0) return -1;
                        for (int i = 0; i < n; i++) if (b[i] == '\n') lines++;
                        last = b[n - 1];
                    }
                    return last == '\n' ? lines : lines + 1;
                }
            }
            catch (IOException) { return -1; }
            catch (UnauthorizedAccessException) { return -1; }
            catch (ArgumentException) { return -1; }
            catch (NotSupportedException) { return -1; }
        }

        /// <summary>Changes when a listed file is edited again, which does not change the status.</summary>
        string StampOf(IEnumerable<FileItem> files)
        {
            var sb = new StringBuilder();
            foreach (FileItem f in files.Take(MaxCountedFiles))
            {
                try
                {
                    var i = new FileInfo(FullPath(f.Path));
                    if (i.Exists) sb.Append(i.Length).Append(' ').Append(i.LastWriteTimeUtc.Ticks);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (ArgumentException) { }
                catch (NotSupportedException) { }
                sb.Append('|');
            }
            return sb.ToString();
        }
    }
}
