using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Twigline
{
    public class RepoStatus
    {
        public string Raw;
        public string Branch;
        public string Head;
        public string Upstream;
        public int Ahead, Behind;
        public List<FileItem> Staged = new List<FileItem>();
        public List<FileItem> Unstaged = new List<FileItem>();
        public RepoOp Op;
        public string OpText = "";
        public string Stamp;
        public bool HasConflicts { get { return Unstaged.Any(f => f.Code == 'U'); } }
    }

    public class Snapshot
    {
        public string Signature;
        public RepoStatus Status;
        public List<GitRef> Refs;
        public List<GitRemote> Remotes;
        public List<Worktree> Worktrees;
        public List<Stash> Stashes;
        public List<CommitRow> Rows;
        public int LaneCount;
        public bool Truncated;
    }

    /// <summary>Git operations on a single working tree.</summary>
    public partial class GitRepo
    {
        public const int MaxCommits = 5000;
        const int MaxDiffLines = 20000;

        public readonly string Root;
        readonly string gitDir;

        /// <summary>Full names of the branches and tags the graph is limited to; empty: show everything.</summary>
        public List<string> Solo = new List<string>();
        string[] tips;

        GitRepo(string root, string gitDir) { Root = root; this.gitDir = gitDir; }

        public string Name { get { return Path.GetFileName(Root.TrimEnd(Path.DirectorySeparatorChar)); } }

        public static async Task<GitRepo> OpenAsync(string folder)
        {
            if (!Directory.Exists(folder)) throw new GitException("Folder not found: " + folder);
            GitResult r = await GitRunner.RunAsync(folder, "rev-parse", "--show-toplevel", "--absolute-git-dir");
            if (!r.Ok)
            {
                if (r.Err.Contains("not a git repository"))
                    throw new GitException("This folder is not a Git repository: " + folder);
                throw new GitException(r.Message);
            }
            string[] l = Lines(r.Out);
            return new GitRepo(l[0].Replace('/', Path.DirectorySeparatorChar), l[1].Replace('/', Path.DirectorySeparatorChar));
        }

        public async Task<Snapshot> LoadAsync(string oldSignature)
        {
            Task<GitResult> st = GitRunner.RunAsync(Root, "status", "--porcelain=v2", "--branch", "-z", "--untracked-files=all");
            Task<GitResult> rf = GitRunner.RunAsync(Root, "for-each-ref",
                "--format=%(refname)%1f%(objectname)%1f%(*objectname)%1f%(HEAD)%1f%(symref)%1f%(upstream:track,nobracket)",
                "refs/heads", "refs/remotes", "refs/tags");
            Task<GitResult> wt = GitRunner.RunAsync(Root, "worktree", "list", "--porcelain", "-z");
            Task<GitResult> sl = GitRunner.RunAsync(Root, "stash", "list", "-z", "--no-show-signature", "--format=%H%x1f%P%x1f%an%x1f%at%x1f%gs");
            Task<GitResult> rm = GitRunner.RunAsync(Root, "config", "-z", "--get-regexp", @"^remote\..*\.(url|pushurl)$");
            await Task.WhenAll(st, rf, wt, sl, rm);
            string statusRaw = Need(st.Result), refsRaw = Need(rf.Result), wtRaw = Need(wt.Result), stashRaw = Need(sl.Result);

            var s = new Snapshot
            {
                Status = ParseStatus(statusRaw),
                Refs = ParseRefs(refsRaw),
                Remotes = ParseRemotes(rm.Result.Out),
                Worktrees = ParseWorktrees(wtRaw),
                Stashes = ParseStashes(stashRaw)
            };
            ReadOperation(s.Status);
            s.Status.Raw += s.Status.Op + s.Status.OpText;
            s.Status.Stamp = await Task.Run(() => StampOf(s.Status.Unstaged));
            foreach (GitRef r in s.Refs) r.Solo = Solo.Contains(r.FullName);
            Solo.RemoveAll(n => !s.Refs.Any(r => r.FullName == n));
            s.Signature = s.Status.Head + "|" + s.Status.Branch + "|" + refsRaw + "|" + rm.Result.Out + "|" + wtRaw + "|" + stashRaw + "|" + string.Join(" ", Solo);
            if (s.Signature == oldSignature) return s;

            string[] solo = s.Refs.Where(r => r.Solo).Select(r => r.Sha).Distinct().ToArray();
            tips = solo.Length == 0 ? new[] { "--exclude=refs/stash", "--all" } : solo;
            string log = Need(await GitRunner.RunAsync(Root, new[] { "log", "--date-order", "-z",
                "--no-show-signature", "-n", (MaxCommits + 1).ToString(),
                "--format=%H%x1f%P%x1f%an%x1f%ae%x1f%ct%x1f%at%x1f%s" }.Concat(tips).Concat(new[] { "--" }).ToArray()));
            await Task.Run(() => BuildRows(s, log));
            return s;
        }

        static void BuildRows(Snapshot s, string log)
        {
            var refs = s.Refs.ToLookup(r => r.Sha);
            var rows = new List<CommitRow>();
            rows.Add(new CommitRow
            {
                IsWip = true,
                Sha = "",
                Author = "",
                Parents = s.Status.Head == null ? new string[0] : new[] { s.Status.Head }
            });
            foreach (string rec in log.Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] f = rec.Split(new[] { '\x1f' }, 7);
                if (f.Length < 7) continue;
                if (rows.Count > MaxCommits) { s.Truncated = true; break; }
                rows.Add(new CommitRow
                {
                    Sha = f[0],
                    Parents = f[1].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries),
                    Author = f[2],
                    Email = f[3],
                    Date = UnixTime(f[4]),
                    Authored = UnixTime(f[5]),
                    Subject = f[6],
                    IsHead = f[0] == s.Status.Head,
                    Refs = refs[f[0]].ToList()
                });
            }
            if (s.Refs.Any(r => r.Solo) && !rows.Any(r => r.IsHead)) rows[0].Parents = new string[0];
            InsertStashes(rows, s.Stashes);
            s.LaneCount = GraphLayout.Compute(rows);
            bool manyRemotes = s.Refs.Where(r => r.Kind == RefKind.Remote).Select(r => r.Name.Split('/')[0]).Distinct().Count() > 1;
            foreach (CommitRow r in rows)
            {
                r.LaneCount = s.LaneCount;
                r.BuildLabels(manyRemotes, r.IsHead && s.Status.Branch == null);
            }
            LabelColors.Assign(rows);
            s.Rows = rows;
        }

        static DateTime UnixTime(string sec)
        {
            long v;
            long.TryParse(sec, out v);
            return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(v).ToLocalTime();
        }

        static RepoStatus ParseStatus(string raw)
        {
            var s = new RepoStatus { Raw = raw };
            string[] t = raw.Split('\0');
            for (int i = 0; i < t.Length; i++)
            {
                string e = t[i];
                if (e.Length < 2) continue;
                if (e.StartsWith("# branch.oid ")) { string v = e.Substring(13); s.Head = v == "(initial)" ? null : v; }
                else if (e.StartsWith("# branch.head ")) { string v = e.Substring(14); s.Branch = v == "(detached)" ? null : v; }
                else if (e.StartsWith("# branch.upstream ")) s.Upstream = e.Substring(18);
                else if (e.StartsWith("# branch.ab "))
                {
                    string[] ab = e.Substring(12).Split(' ');
                    s.Ahead = int.Parse(ab[0].Substring(1));
                    s.Behind = int.Parse(ab[1].Substring(1));
                }
                else if (e[0] == '?') s.Unstaged.Add(new FileItem { Path = e.Substring(2), Code = '?' });
                else if (e[0] == 'u') s.Unstaged.Add(new FileItem { Path = e.Split(new[] { ' ' }, 11)[10], Code = 'U', Conflict = e.Substring(2, 2) });
                else if (e[0] == '1' || e[0] == '2')
                {
                    bool ren = e[0] == '2';
                    string path = e.Split(new[] { ' ' }, ren ? 10 : 9).Last();
                    string old = ren ? t[++i] : null;
                    char x = e[2], y = e[3];
                    if (x != '.') s.Staged.Add(new FileItem { Path = path, OldPath = x == 'R' || x == 'C' ? old : null, Code = x, Staged = true });
                    if (y != '.') s.Unstaged.Add(new FileItem { Path = path, OldPath = y == 'R' || y == 'C' ? old : null, Code = y });
                }
            }
            return s;
        }

        static List<GitRef> ParseRefs(string raw)
        {
            var list = new List<GitRef>();
            foreach (string line in Lines(raw))
            {
                string[] f = line.Split('\x1f');
                if (f.Length < 6 || f[4] != "") continue;
                var r = new GitRef { Sha = f[2] != "" ? f[2] : f[1], IsHead = f[3] == "*" };
                if (f[0].StartsWith("refs/heads/")) { r.Kind = RefKind.Local; r.Name = f[0].Substring(11); }
                else if (f[0].StartsWith("refs/remotes/")) { r.Kind = RefKind.Remote; r.Name = f[0].Substring(13); }
                else { r.Kind = RefKind.Tag; r.Name = f[0].Substring(10); }
                Match m = Regex.Match(f[5], @"ahead (\d+)");
                if (m.Success) r.Ahead = int.Parse(m.Groups[1].Value);
                m = Regex.Match(f[5], @"behind (\d+)");
                if (m.Success) r.Behind = int.Parse(m.Groups[1].Value);
                list.Add(r);
            }
            return list;
        }

        static List<Worktree> ParseWorktrees(string raw)
        {
            var list = new List<Worktree>();
            Worktree w = null;
            foreach (string l in raw.Split('\0'))
            {
                if (l.StartsWith("worktree ")) { w = new Worktree { Path = l.Substring(9).Replace('/', Path.DirectorySeparatorChar) }; list.Add(w); }
                else if (w == null) continue;
                else if (l.StartsWith("HEAD ")) w.Sha = l.Substring(5);
                else if (l.StartsWith("branch refs/heads/")) w.Branch = l.Substring(18);
                else if (l == "bare") w.Bare = true;
                else if (l.StartsWith("locked")) w.Locked = true;
                else if (l.StartsWith("prunable")) w.Missing = true;
            }
            if (list.Count > 0) list[0].Main = true;
            return list.Where(x => !x.Bare).ToList();
        }

        public async Task<string> CommitMessageAsync(string sha)
        {
            return Need(await GitRunner.RunAsync(Root, "show", "-s", "--no-show-signature", "--format=%B", sha)).Trim();
        }

        public async Task<List<FileItem>> CommitFilesAsync(string sha)
        {
            string raw = Need(await GitRunner.RunAsync(Root, "show", "--diff-merges=first-parent", "--no-show-signature",
                "--name-status", "-M", "-z", "--format=", sha));
            return ParseNameStatus(raw);
        }

        static List<FileItem> ParseNameStatus(string raw)
        {
            var list = new List<FileItem>();
            string[] t = raw.Split('\0');
            for (int i = 0; i + 1 < t.Length; )
            {
                string code = t[i++].Trim();
                if (code == "") continue;
                var f = new FileItem { Code = code[0] };
                if (code[0] == 'R' || code[0] == 'C') f.OldPath = t[i++];
                f.Path = t[i++];
                list.Add(f);
            }
            return list;
        }

        /// <param name="sha">null for changes in the working tree (staged/unstaged).</param>
        /// <param name="whole">Shows the whole file. A file that is too long for this is shown as usual.</param>
        /// <param name="plain">Ignores text converters, which show something else than the real content of the file.</param>
        public async Task<FileDiff> DiffAsync(FileItem f, string sha, bool whole = false, bool ignoreSpace = false, bool plain = false)
        {
            var a = new List<string>();
            bool added = f.Code == '?' && (sha == null || f.Range != null);
            if (added) a.AddRange(new[] { "diff", "--no-ext-diff", "--no-index" });
            else if (f.Range != null)
            {
                a.AddRange(new[] { "diff", "--no-ext-diff", "-M", f.Range.From });
                if (!f.Range.ToDisk) a.Add(f.Range.To);
            }
            else if (sha != null) a.AddRange(new[] { "show", "--diff-merges=first-parent", "--no-show-signature", "--format=", "-M", "--no-ext-diff", sha });
            else
            {
                a.AddRange(new[] { "diff", "--no-ext-diff", "-M" });
                if (f.Staged) a.Add("--cached");
            }
            if (sha == null) a.InsertRange(1, new[] { "--src-prefix=a/", "--dst-prefix=b/" });
            if (plain) a.Insert(1, "--no-textconv");
            if (ignoreSpace) a.Insert(1, "-w");
            if (whole) a.Insert(1, "-U1000000");
            a.Add("--");
            if (added) a.Add("/dev/null");
            if (f.OldPath != null) a.Add(f.OldPath);
            a.Add(f.Path);

            GitResult r = await GitRunner.RunBytesAsync(Root, a.ToArray());
            if (!r.Ok && !(added && r.ExitCode == 1 && r.Out != "")) throw new GitException(r.Message);
            FileDiff d = await Task.Run(() => ParseDiff(r.Out, whole, ignoreSpace));
            return whole && d.Truncated ? await DiffAsync(f, sha, false, ignoreSpace, plain) : d;
        }

        /// <summary>Colors the code of a diff. Must run before the lines are shown.</summary>
        public async Task ColorAsync(FileDiff d, FileItem f, string sha)
        {
            Syntax s = Syntax.Of(f.Path);
            if (s == null || !SplitDiff.CanSplit(d.Lines)) return;
            FileDiff whole = null;
            List<int> starts = d.Lines.Zip(d.Lines.Skip(1), (a, b) => a.Kind == '@' ? int.Parse(b.NewNo ?? b.OldNo ?? "0") : 0).ToList();
            if (s.SpansLines && !d.Whole && starts.Any(n => n > 1) && starts.Max() < MaxDiffLines)
            {
                try { whole = await DiffAsync(f, sha, true, d.IgnoresSpace); }
                catch (GitException) { }
            }
            await Task.Run(() => s.Color(d.Lines, whole != null && whole.Whole ? whole.Lines : null));
        }

        static FileDiff ParseDiff(string raw, bool whole, bool ignoreSpace)
        {
            var d = new FileDiff { Whole = whole, IgnoresSpace = ignoreSpace };
            List<DiffLine> list = d.Lines;
            int o = 0, n = 0;
            bool body = false;
            foreach (string l0 in raw.TrimEnd('\n').Split('\n'))
            {
                if (list.Count >= MaxDiffLines)
                {
                    d.Truncated = true;
                    list.Add(new DiffLine { Kind = 'm', Text = "… diff is too large, showing the first " + MaxDiffLines + " lines." });
                    break;
                }
                string l = Encoding.UTF8.GetString(GitRunner.Bytes.GetBytes(l0)).TrimEnd('\r');
                Match m = Regex.Match(l, @"^@@+ -(\d+)(?:,\d+)? .*?\+(\d+)(?:,\d+)? @@+");
                if (m.Success)
                {
                    o = int.Parse(m.Groups[1].Value); n = int.Parse(m.Groups[2].Value);
                    body = true;
                    list.Add(new DiffLine { Kind = '@', Text = l, Raw = l0 });
                }
                else if (l.StartsWith("diff --")) { body = false; d.Files++; }
                else if (!body)
                {
                    if (l.StartsWith("--- ")) d.OldName = l0;
                    else if (l.StartsWith("+++ ")) d.NewName = l0;
                    else if (l.StartsWith("new file")) d.NewFile = l0;
                    else if (l.StartsWith("deleted file")) d.DeletedFile = l0;
                    if (Regex.IsMatch(l, "^(index|new file|deleted file).* (120000|160000)$")) d.Special = true;
                    if (l.StartsWith("Binary") || l.StartsWith("rename ") || l.StartsWith("new file") || l.StartsWith("deleted file") || l.StartsWith("old mode") || l.StartsWith("new mode"))
                        list.Add(new DiffLine { Kind = 'm', Text = l });
                }
                else if (l.StartsWith("+")) list.Add(new DiffLine { Kind = '+', NewNo = (n++).ToString(), Text = l, Raw = l0 });
                else if (l.StartsWith("-")) list.Add(new DiffLine { Kind = '-', OldNo = (o++).ToString(), Text = l, Raw = l0 });
                else if (l.StartsWith("\\")) list.Add(new DiffLine { Kind = 'm', Text = l, Raw = l0 });
                else list.Add(new DiffLine { Kind = ' ', OldNo = (o++).ToString(), NewNo = (n++).ToString(), Text = l, Raw = l0 });
            }
            if (list.Count == 0) list.Add(new DiffLine { Kind = 'm', Text = ignoreSpace ? "No changes other than spaces." : "No text changes to show." });
            WordDiff.MarkLines(list, ignoreSpace);
            return d;
        }

        /// <summary>The full message of every commit in the graph, by SHA.</summary>
        public async Task<Dictionary<string, string>> MessagesAsync()
        {
            return await MessagesAsync(new[] { "--date-order", "-n", MaxCommits.ToString() }, tips);
        }

        /// <summary>The full messages of these commits, by SHA.</summary>
        public Task<Dictionary<string, string>> MessagesAsync(IEnumerable<string> shas) { return MessagesAsync(new[] { "--no-walk=unsorted" }, shas); }

        async Task<Dictionary<string, string>> MessagesAsync(string[] options, IEnumerable<string> start)
        {
            string raw = Need(await GitRunner.RunAsync(Root, new[] { "log", "-z", "--no-show-signature", "--format=%H%x1f%B" }
                .Concat(options).Concat(start).Concat(new[] { "--" }).ToArray()));
            return raw.Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries).Select(r => r.Split(new[] { '\x1f' }, 2))
                .Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1]);
        }

        public string MergeMessage()
        {
            string p = Path.Combine(gitDir, "MERGE_MSG");
            if (!File.Exists(p)) return "";
            return string.Join("\n", File.ReadAllLines(p).Where(l => !l.StartsWith("#"))).Trim();
        }

        public Task StageAsync(IEnumerable<FileItem> files) { return WithPathsAsync(files, "add", "-A"); }
        public Task UnstageAsync(IEnumerable<FileItem> files) { return WithPathsAsync(files, "reset", "-q"); }
        public async Task StageAllAsync() { Need(await GitRunner.RunAsync(Root, "add", "-A")); }

        async Task WithPathsAsync(IEnumerable<FileItem> files, params string[] cmd)
        {
            var paths = files.SelectMany(f => f.OldPath != null && f.Code == 'R' ? new[] { f.OldPath, f.Path } : new[] { f.Path });
            await WithTempFileAsync(string.Join("\0", paths), async tmp =>
                Need(await GitRunner.RunAsync(Root, cmd.Concat(new[] { "--pathspec-from-file=" + tmp, "--pathspec-file-nul" }).ToArray())));
        }

        public async Task CommitAsync(string message)
        {
            await WithTempFileAsync(message, async tmp => Need(await GitRunner.RunAsync(Root, "commit", "-F", tmp)));
        }

        static async Task WithTempFileAsync(string content, Func<string, Task> action, Encoding encoding = null)
        {
            string tmp = Path.GetTempFileName();
            try
            {
                File.WriteAllText(tmp, content, encoding ?? new UTF8Encoding(false));
                await action(tmp);
            }
            finally { File.Delete(tmp); }
        }

        public async Task PullAsync(PullMode mode, CancellationToken ct)
        {
            var a = new List<string>(await NetworkArgsAsync()) { "pull" };
            if (mode == PullMode.FastForwardOnly) a.Add("--ff-only");
            else if (mode == PullMode.Rebase) a.Add("--rebase");
            else
            {
                GitResult cfg = await GitRunner.RunAsync(Root, "config", "--get-regexp", @"^(pull\.(rebase|ff)|branch\..*\.rebase)$");
                if (cfg.Out.Trim() == "") a.Add("--no-rebase");
            }
            NeedMerged(await GitRunner.RunAsync(Root, ct, a.ToArray()), "Pull stopped because of conflicts.");
        }

        /// <param name="newUpstreamRemote">Remote to push to when the branch has no upstream; otherwise null.</param>
        public async Task PushAsync(string newUpstreamRemote, string branch, CancellationToken ct)
        {
            var a = new List<string>(await NetworkArgsAsync());
            if (await ConfigAsync("push.default") == "matching") a.AddRange(new[] { "-c", "push.default=simple" });
            a.Add("push");
            if (newUpstreamRemote != null) a.AddRange(new[] { "-u", newUpstreamRemote, "refs/heads/" + branch });
            Need(await GitRunner.RunAsync(Root, ct, a.ToArray()));
        }

        /// <summary>Selects the account and key of the profile. BatchMode keeps ssh from waiting forever for a password in a hidden console.
        /// ConnectTimeout is required: without it, the ssh bundled with Git often hangs forever when a connection is refused.</summary>
        static async Task<string[]> NetworkArgsAsync(string folder)
        {
            var a = new List<string>();
            Profile who = GitRunner.Current;
            if (who != null && who.Username != "") a.AddRange(new[] { "-c", "credential.username=" + who.Username });
            if (who != null && who.SshKey != "")
            {
                if (!File.Exists(who.SshKey)) throw new GitException("The SSH key of this profile was not found: " + who.SshKey);
                a.AddRange(new[] { "-c", "core.sshCommand=ssh -i '" + who.SshKey.Replace('\\', '/').Replace("'", "'\\''") + "' -o IdentitiesOnly=yes -o BatchMode=yes -o ConnectTimeout=15" });
            }
            else if (Environment.GetEnvironmentVariable("GIT_SSH_COMMAND") == null && Environment.GetEnvironmentVariable("GIT_SSH") == null
                && await ConfigAsync(folder, "core.sshCommand") == "") a.AddRange(new[] { "-c", "core.sshCommand=ssh -o BatchMode=yes -o ConnectTimeout=15" });
            return a.ToArray();
        }

        Task<string[]> NetworkArgsAsync() { return NetworkArgsAsync(Root); }

        public async Task<string[]> RemotesAsync() { return Lines(Need(await GitRunner.RunAsync(Root, "remote"))); }

        /// <summary>The remote used when a branch or tag does not say which one: origin, or else the first.</summary>
        public async Task<string> DefaultRemoteAsync()
        {
            string[] all = await RemotesAsync();
            if (all.Length == 0) throw new GitException("This repository has no remote. Add one with the + next to REMOTE.");
            return all.Contains("origin") ? "origin" : all[0];
        }

        public Task<string> ConfigAsync(string key) { return ConfigAsync(Root, key); }

        static async Task<string> ConfigAsync(string folder, string key)
        {
            return (await GitRunner.RunAsync(folder, "config", "--get", key)).Out.Trim();
        }

        /// <summary>For a remote branch, switches to the local branch of the same name or creates one that tracks it. Returns the name switched to.</summary>
        public async Task<string> CheckoutAsync(GitRef r, IEnumerable<GitRef> all)
        {
            if (r.Kind == RefKind.Tag)
            {
                await CheckoutCommitAsync(r.Sha);
                return r.Name;
            }
            string name = r.Name;
            if (r.Kind == RefKind.Remote)
            {
                string remote = (await RemotesAsync()).Where(x => name.StartsWith(x + "/")).OrderByDescending(x => x.Length).FirstOrDefault();
                string local = remote == null ? name : name.Substring(remote.Length + 1);
                if (!all.Any(x => x.Kind == RefKind.Local && x.Name == local))
                {
                    Need(await GitRunner.RunAsync(Root, "switch", "-c", local, "--track", name));
                    AddToSolo(local);
                    return local;
                }
                name = local;
            }
            Need(await GitRunner.RunAsync(Root, "switch", name));
            return name;
        }

        public async Task CheckoutCommitAsync(string sha) { Need(await GitRunner.RunAsync(Root, "switch", "--detach", sha)); }

        /// <param name="sha">Starting commit; null for the current HEAD.</param>
        public async Task CreateBranchAsync(string name, string sha, bool checkout)
        {
            var a = checkout ? new List<string> { "switch", "-c", name } : new List<string> { "branch", name };
            if (sha != null) a.Add(sha);
            Need(await GitRunner.RunAsync(Root, a.ToArray()));
            if (checkout) AddToSolo(name);
        }

        /// <summary>A branch that was just created and checked out must not be hidden, or its new commits would not show up.</summary>
        void AddToSolo(string branch)
        {
            if (Solo.Count > 0 && !Solo.Contains("refs/heads/" + branch)) Solo.Add("refs/heads/" + branch);
        }

        /// <summary>Summary of the git check-ref-format rules; returns an error text or null.</summary>
        public static string RefNameError(string n, IEnumerable<GitRef> all, RefKind kind = RefKind.Local)
        {
            if (Regex.IsMatch(n, @"[\s~^:?*\[\\\x00-\x1f\x7f]|\.\.|@\{|//|/\.|^[-./]|[./]$|\.lock(/|$)|^(@|HEAD)$"))
                return "Not a valid name. Do not use spaces or characters such as ~ ^ : ? * [ \\";
            if (all.Any(r => r.Kind == kind && string.Equals(r.Name, n, StringComparison.OrdinalIgnoreCase)))
                return "A " + (kind == RefKind.Tag ? "tag" : "branch") + " named \"" + n + "\" already exists.";
            return null;
        }

        public async Task AddWorktreeAsync(string path, string branch, bool newBranch)
        {
            Need(newBranch
                ? await GitRunner.RunAsync(Root, "worktree", "add", "-b", branch, path)
                : await GitRunner.RunAsync(Root, "worktree", "add", path, branch));
        }

        static string Need(GitResult r)
        {
            if (!r.Ok) throw new GitException(r.Message);
            return r.Out;
        }

        static string[] Lines(string s)
        {
            return s.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        }
    }
}
