using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;

namespace Twigline
{
    /// <summary>A commit that changed a file, with the name the file had at that time.</summary>
    public class HistoryRow
    {
        public CommitRow Commit { get; set; }
        public FileItem File;
    }

    /// <summary>A commit in a blame view; its lines share this object.</summary>
    public class BlameCommit
    {
        public string Sha, Author, Summary, Path;
        public string BeforeSha, BeforePath;   // the version of the file before this commit; null if the commit created it
        public DateTime Date;
        public Brush Color;
        public bool IsLocal { get { return Sha.Trim('0') == ""; } }   // changes that are not committed yet
    }

    public class BlameLine : CodeLine
    {
        public BlameCommit Commit;
        public bool First;                     // starts a block of lines from the same commit
        public string No { get; set; }
        public string Author { get { return !First ? "" : Commit.IsLocal ? "Not committed yet" : Commit.Author; } }
        public string DateText { get { return !First || Commit.IsLocal ? "" : Commit.Date.ToString("d MMM yyyy"); } }
        public Brush Color { get { return Commit.Color; } }
        public Thickness Edge { get { return new Thickness(0, First && No != "1" ? 1 : 0, 0, 0); } }
        public string Tip
        {
            get
            {
                return Commit.IsLocal ? "Not committed yet" : Commit.Summary + "\n\n" + Commit.Author + "\n" + Commit.Date.ToString("d MMMM yyyy HH:mm") + "\n" + Commit.Sha.Substring(0, 7);
            }
        }
    }

    // The history of a single file
    public partial class GitRepo
    {
        public const int MaxHistory = 1000;

        /// <summary>The commits that changed a file, newest first, followed through renames.</summary>
        /// <param name="start">The newest commit to look at.</param>
        public async Task<List<HistoryRow>> FileHistoryAsync(string path, string start, CancellationToken ct)
        {
            string raw = Need(await GitRunner.RunAsync(Root, ct, "log", "--follow", "--no-show-signature", "-z", "-M", "--name-status", "-n", MaxHistory.ToString(),
                "--format=%x1e%H%x1f%an%x1f%ae%x1f%at%x1f%s%x1f", start, "--", ":(literal)" + path));
            var list = new List<HistoryRow>();
            foreach (string[] f in raw.Split('\x1e').Select(r => r.Split(new[] { '\x1f' }, 6)).Where(f => f.Length == 6))
            {
                string[] t = f[5].Split('\0').Select(x => x.TrimStart('\n')).Where(x => x != "").ToArray();
                if (t.Length < 2) continue;
                bool two = (t[0][0] == 'R' || t[0][0] == 'C') && t.Length > 2;
                list.Add(new HistoryRow
                {
                    Commit = new CommitRow { Sha = f[0], Author = f[1], Email = f[2], Date = UnixTime(f[3]), Subject = f[4] },
                    File = new FileItem { Code = t[0][0], OldPath = two ? t[1] : null, Path = two ? t[2] : t[1] }
                });
            }
            return list;
        }

        /// <summary>Who last changed each line.</summary>
        /// <param name="rev">null for the file on disk.</param>
        public async Task<List<BlameLine>> BlameAsync(string path, string rev, CancellationToken ct)
        {
            string[] a = new[] { "blame", "--porcelain", rev, "--", path }.Where(x => x != null).ToArray();
            GitResult r = await GitRunner.RunBytesAsync(Root, ct, a);
            string raw = Need(r);
            if (raw.IndexOf('\0') >= 0) throw new GitException("Blame is not available for binary files.");
            return await Task.Run(() =>
            {
                List<BlameLine> lines = ParseBlame(raw);
                Syntax s = Syntax.Of(path);
                if (s != null) s.Color(lines);
                return lines;
            });
        }

        static List<BlameLine> ParseBlame(string raw)
        {
            var commits = new Dictionary<string, BlameCommit>();
            var list = new List<BlameLine>();
            BlameCommit c = null, last = null;
            string no = "";
            bool head = true;   // the next line starts a new entry: <sha> <old line> <new line>
            foreach (string l0 in raw.TrimEnd('\n').Split('\n'))
            {
                if (raw == "") break;
                string l = Encoding.UTF8.GetString(GitRunner.Bytes.GetBytes(l0));
                int sp = l.IndexOf(' ');
                string key = sp < 0 ? l : l.Substring(0, sp), value = sp < 0 ? "" : l.Substring(sp + 1);
                if (head)
                {
                    no = value.Split(' ')[1];
                    if (!commits.TryGetValue(key, out c))
                        commits[key] = c = new BlameCommit { Sha = key, Author = "", Summary = "" };
                    head = false;
                }
                else if (l.StartsWith("\t"))
                {
                    if (list.Count >= MaxDiffLines)
                    {
                        list.Add(new BlameLine { Commit = c, No = "", Text = "… the file is too large, showing the first " + MaxDiffLines + " lines." });
                        break;
                    }
                    list.Add(new BlameLine { Commit = c, First = c != last, No = no, Text = l.Substring(1).TrimEnd('\r') });
                    last = c;
                    head = true;
                }
                else if (key == "author") c.Author = value;
                else if (key == "author-time") c.Date = UnixTime(value);
                else if (key == "summary") c.Summary = value;
                else if (key == "filename") c.Path = Unquoted(value);
                else if (key == "previous")
                {
                    string[] p = value.Split(new[] { ' ' }, 2);
                    c.BeforePath = Unquoted(p[1]);
                    if (c.BeforePath != null) c.BeforeSha = p[0];
                }
            }
            int n = 0;
            foreach (BlameCommit b in commits.Values) b.Color = b.IsLocal ? Brushes.Transparent : Palette.Lane[n++ % Palette.Lane.Length];
            return list;
        }

        // Git quotes only names with control characters, quotes or backslashes; those cannot exist on Windows.
        static string Unquoted(string path) { return path.StartsWith("\"") ? null : path; }
    }
}
