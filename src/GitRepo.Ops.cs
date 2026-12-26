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
    /// <summary>An unfinished operation, usually stopped by a conflict.</summary>
    public enum RepoOp { None, Merge, Rebase, CherryPick, Revert }

    public enum PullMode { Default, FastForwardOnly, Rebase }

    public class Stash
    {
        public int Index;
        public string Sha, Base, Untracked, Text, Author;   // Untracked: commit that holds the untracked files, or null
        public DateTime Date;
    }

    // Operations such as discard, ignore, stash, rebase, merge and reset
    public partial class GitRepo
    {
        // ---------- State ----------

        void ReadOperation(RepoStatus s)
        {
            string rebase = new[] { "rebase-merge", "rebase-apply" }.Select(d => Path.Combine(gitDir, d)).FirstOrDefault(Directory.Exists);
            if (rebase != null)   // checked first because CHERRY_PICK_HEAD can also exist during a rebase
            {
                s.Op = RepoOp.Rebase;
                string branch = ReadLine(rebase, "head-name").Replace("refs/heads/", "");
                string n = ReadLine(rebase, "msgnum"), end = ReadLine(rebase, "end");
                if (n == "") { n = ReadLine(rebase, "next"); end = ReadLine(rebase, "last"); }
                s.OpText = "Rebasing " + (branch == "" || branch == "detached HEAD" ? "detached HEAD" : branch) + (n == "" ? "" : " (" + n + "/" + end + ")");
            }
            else if (File.Exists(Path.Combine(gitDir, "MERGE_HEAD"))) { s.Op = RepoOp.Merge; s.OpText = "Merge in progress"; }
            else if (File.Exists(Path.Combine(gitDir, "CHERRY_PICK_HEAD"))) { s.Op = RepoOp.CherryPick; s.OpText = "Cherry-pick in progress"; }
            else if (File.Exists(Path.Combine(gitDir, "REVERT_HEAD"))) { s.Op = RepoOp.Revert; s.OpText = "Revert in progress"; }
        }

        static string ReadLine(string dir, string name)
        {
            string p = Path.Combine(dir, name);
            return File.Exists(p) ? File.ReadAllText(p).Trim() : "";
        }

        static List<Stash> ParseStashes(string raw)
        {
            var list = new List<Stash>();
            foreach (string rec in raw.Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] f = rec.Split(new[] { '\x1f' }, 5);
                if (f.Length < 5) continue;
                string[] p = f[1].Split(' ');
                list.Add(new Stash
                {
                    Index = list.Count, Sha = f[0], Base = p[0], Untracked = p.Length > 2 ? p[2] : null,
                    Author = f[2], Date = UnixTime(f[3]), Text = f[4]
                });
            }
            return list;
        }

        /// <summary>Adds each stash as its own node directly above the commit it was taken from.</summary>
        static void InsertStashes(List<CommitRow> rows, List<Stash> stashes)
        {
            foreach (Stash s in stashes)
            {
                int i = rows.FindIndex(r => r.Sha == s.Base);
                if (i < 0) continue;   // its base commit is no longer in the graph; it still appears in the sidebar
                rows.Insert(i, new CommitRow
                {
                    Stash = s, Sha = s.Sha, Parents = new[] { s.Base }, Author = s.Author, Email = "", Date = s.Date, Subject = s.Text
                });
            }
        }

        public async Task<List<FileItem>> StashFilesAsync(Stash s)
        {
            List<FileItem> list = await CommitFilesAsync(s.Sha);
            if (s.Untracked != null)
                foreach (FileItem f in await CommitFilesAsync(s.Untracked)) { f.Sha = s.Untracked; list.Add(f); }
            return list;
        }

        // ---------- Discard / ignore / conflicts ----------

        static string[] PathsOf(IEnumerable<FileItem> files)
        {
            return files.SelectMany(f => f.OldPath != null && f.Code == 'R' ? new[] { f.OldPath, f.Path } : new[] { f.Path }).Distinct().ToArray();
        }

        async Task PathCommandAsync(IEnumerable<string> paths, params string[] cmd)
        {
            string[] p = paths.ToArray();
            if (p.Length == 0) return;
            await WithTempFileAsync(string.Join("\0", p), async tmp =>
                Need(await GitRunner.RunAsync(Root, cmd.Concat(new[] { "--pathspec-from-file=" + tmp, "--pathspec-file-nul" }).ToArray())));
        }

        /// <summary>
        /// Staged files return to the last commit, unstaged files return to the index.
        /// The current files are moved to the Recycle Bin first, so work discarded by mistake can be recovered.
        /// </summary>
        public async Task DiscardAsync(IList<FileItem> files)
        {
            if (files.Any(f => f.Code == 'U')) throw new GitException("Conflicted files cannot be discarded. Resolve them or abort the operation.");
            FileItem nested = files.FirstOrDefault(f => f.Path.EndsWith("/"));
            if (nested != null) throw new GitException("\"" + nested.Path + "\" is a separate Git repository. Delete the folder yourself if you no longer need it.");

            var staged = files.Where(f => f.Staged).ToList();
            var stagedPaths = new HashSet<string>(staged.Select(f => f.Path));
            var unstaged = files.Where(f => !f.Staged && !stagedPaths.Contains(f.Path)).ToList();

            Native.Recycle(staged.Concat(unstaged).Select(f => FullPath(f.Path)).Where(File.Exists).Distinct().ToList());

            await PathCommandAsync(PathsOf(staged), "reset", "-q");
            var restore = staged.Where(f => f.Code != 'A' && f.Code != 'C').Select(f => f.Code == 'R' ? f.OldPath : f.Path)
                .Concat(unstaged.Where(f => f.Code != '?' && f.Code != 'A').Select(f => f.Code == 'R' ? f.OldPath : f.Path));
            await PathCommandAsync(restore.Distinct(), "restore", "--worktree");
        }

        /// <summary>Stages, unstages or discards only some lines of a file.</summary>
        /// <param name="shown">The diff on screen; nothing is done if the file no longer matches it.</param>
        public async Task ApplyLinesAsync(FileItem f, FileDiff shown, IEnumerable<DiffLine> selection, LineAction act)
        {
            if (!(await DiffAsync(f, null, shown.Whole, false, true)).SameAs(shown))
                throw new GitException((await DiffAsync(f, null, shown.Whole)).SameAs(shown)
                    ? "This file is shown through a text converter, so single lines cannot be used. Stage or discard the whole file."
                    : "The file changed after this diff was loaded. The diff has been refreshed; select the lines again.");

            HashSet<DiffLine> picked = PartialPatch.Expand(shown, selection);
            if (picked.Count == 0) return;
            if (shown.Lines.Where(l => l.IsChange).All(picked.Contains))   // also covers added, deleted and renamed files
            {
                var one = new[] { f };
                await (act == LineAction.Stage ? StageAsync(one) : act == LineAction.Unstage ? UnstageAsync(one) : DiscardAsync(one));
                return;
            }

            string where = act == LineAction.Discard ? null : "--cached";
            bool reverse = act != LineAction.Stage;
            await WithTempFileAsync(PartialPatch.Build(shown, picked, reverse), async tmp =>
            {
                string[] args = new[] { "apply", "--whitespace=nowarn", where, reverse ? "-R" : null, tmp }.Where(x => x != null).ToArray();
                string path = FullPath(f.Path);
                if (act == LineAction.Discard)
                {
                    Need(await GitRunner.RunAsync(Root, args.Concat(new[] { "--check" }).ToArray()));
                    if (File.Exists(path))
                    {
                        byte[] now = File.ReadAllBytes(path);
                        Native.Recycle(new[] { path });
                        File.WriteAllBytes(path, now);
                    }
                }
                Need(await GitRunner.RunAsync(Root, args));
            }, GitRunner.Bytes);
        }

        public string FullPath(string relative) { return Path.Combine(Root, relative.Replace('/', '\\')); }

        /// <param name="untrack">Removes tracked files from the repository but keeps them on disk.</param>
        public async Task IgnoreAsync(IEnumerable<string> patterns, IList<FileItem> files, bool untrack)
        {
            string file = Path.Combine(Root, ".gitignore");
            string old = File.Exists(file) ? File.ReadAllText(file) : "";
            string nl = old.Contains("\r\n") ? "\r\n" : "\n";
            var have = new HashSet<string>(old.Split('\n').Select(l => l.TrimEnd('\r')));
            string add = string.Concat(patterns.Distinct().Where(p => !have.Contains(p)).Select(p => p + nl));
            if (add != "") File.AppendAllText(file, (old == "" || old.EndsWith("\n") ? "" : nl) + add, new UTF8Encoding(false));

            // A staged new file is not ignored while it is still in the index
            await PathCommandAsync(files.Where(f => f.Staged && f.Code == 'A').Select(f => f.Path), "reset", "-q");
            if (untrack) await PathCommandAsync(files.Where(f => f.Code != '?' && f.Code != 'A').Select(f => f.Path), "rm", "--cached", "-q", "-f");
        }

        /// <summary>Writes a path so that .gitignore matches it literally.</summary>
        public static string IgnorePattern(string path)
        {
            string p = Regex.Replace(path, @"([\\*?\[\]])", @"\$1");
            return p.EndsWith(" ") ? p.Substring(0, p.Length - 1) + "\\ " : p;
        }

        public async Task ResolveAsync(IEnumerable<FileItem> files, bool current)
        {
            foreach (FileItem f in files)
            {
                bool deleted = (current ? new[] { "DU", "DD", "UA" } : new[] { "UD", "DD", "AU" }).Contains(f.Conflict);
                if (deleted) { Need(await GitRunner.RunAsync(Root, "rm", "-q", "-f", "--", f.Path)); continue; }
                Need(await GitRunner.RunAsync(Root, "checkout", current ? "--ours" : "--theirs", "--", f.Path));
                Need(await GitRunner.RunAsync(Root, "add", "--", f.Path));
            }
        }

        public bool HasConflictMarkers(FileItem f)
        {
            string p = FullPath(f.Path);
            return f.Code == 'U' && File.Exists(p) && File.ReadLines(p).Any(l => l.StartsWith("<<<<<<< ") || l.StartsWith(">>>>>>> "));
        }

        // ---------- Stash ----------

        /// <param name="files">null for all changes.</param>
        public async Task StashAsync(string message, IEnumerable<FileItem> files)
        {
            var a = new List<string> { "stash", "push", "-q", "--include-untracked" };
            if (message != "") a.AddRange(new[] { "-m", message });
            if (files == null) Need(await GitRunner.RunAsync(Root, a.ToArray()));
            else await PathCommandAsync(PathsOf(files).Select(p => ":(literal)" + p), a.ToArray());
        }

        /// <summary>Puts all changes aside before the action, and back if it fails. Returns false if there was nothing to put aside.</summary>
        public async Task<bool> StashForAsync(string message, Func<Task> action)
        {
            string before = await NewestStashAsync();
            await StashAsync(message, null);
            bool stashed = await NewestStashAsync() != before;
            string error = null;
            try { await action(); }
            catch (GitException ex) { error = ex.Message; }
            if (error == null) return stashed;
            if (stashed && !(await GitRunner.RunAsync(Root, "stash", "pop", "-q", "--index")).Ok)
                error += "\n\nYour changes could not be put back. They are in the newest stash.";
            throw new GitException(error);
        }

        async Task<string> NewestStashAsync() { return (await GitRunner.RunAsync(Root, "rev-parse", "-q", "--verify", "refs/stash")).Out.Trim(); }

        public async Task ApplyStashAsync(Stash s, bool pop)
        {
            string name = await StashRefAsync(s);
            NeedMerged(await GitRunner.RunAsync(Root, "stash", pop ? "pop" : "apply", name),
                pop ? "The stash was applied with conflicts and was kept in the list." : "The stash was applied with conflicts.");
        }

        public async Task DropStashAsync(Stash s) { Need(await GitRunner.RunAsync(Root, "stash", "drop", "-q", await StashRefAsync(s))); }

        // Indexes shift if the list changed in a terminal; find the displayed stash by its SHA.
        async Task<string> StashRefAsync(Stash s)
        {
            GitResult r = await GitRunner.RunAsync(Root, "stash", "list", "--format=%H");
            int i = Array.IndexOf(r.Out.Split('\n').Select(x => x.Trim()).ToArray(), s.Sha);
            if (i < 0) throw new GitException("This stash no longer exists.");
            return "stash@{" + i + "}";
        }

        // ---------- Merge / rebase / cherry-pick / revert ----------

        public async Task MergeAsync(string name) { NeedMerged(await GitRunner.RunAsync(Root, "merge", "--no-edit", name), "The merge stopped because of conflicts."); }
        public async Task RebaseAsync(string onto) { NeedMerged(await GitRunner.RunAsync(Root, "rebase", onto), "The rebase stopped because of conflicts."); }
        public async Task CherryPickAsync(string sha) { NeedMerged(await GitRunner.RunAsync(Root, "cherry-pick", sha), "The cherry-pick stopped because of conflicts."); }

        public async Task RevertAsync(string sha, bool isMerge)
        {
            var a = new List<string> { "revert", "--no-edit" };
            if (isMerge) a.AddRange(new[] { "-m", "1" });
            a.Add(sha);
            NeedMerged(await GitRunner.RunAsync(Root, a.ToArray()), "The revert stopped because of conflicts.");
        }

        /// <param name="step">--continue, --skip or --abort</param>
        public async Task OperationStepAsync(RepoOp op, string step)
        {
            string cmd = op == RepoOp.Merge ? "merge" : op == RepoOp.Rebase ? "rebase" : op == RepoOp.CherryPick ? "cherry-pick" : "revert";
            NeedMerged(await GitRunner.RunAsync(Root, cmd, step), "Stopped again because of conflicts in the next commit.");
        }

        static void NeedMerged(GitResult r, string conflictText)
        {
            if (r.Ok) return;
            string[] c = Lines(r.Out + "\n" + r.Err).Where(l => l.StartsWith("CONFLICT")).ToArray();
            if (c.Length == 0) throw new GitException(r.Message);
            throw new GitException(conflictText + " Resolve the files with an orange warning sign and stage them.\n" + string.Join("\n", c));
        }

        // ---------- Branch / commit ----------

        public async Task ResetAsync(string sha, string mode) { Need(await GitRunner.RunAsync(Root, "reset", "-q", "--" + mode, sha)); }
        public async Task AmendAsync(string message) { await WithTempFileAsync(message, async tmp => Need(await GitRunner.RunAsync(Root, "commit", "--amend", "-F", tmp))); }
        public async Task RenameBranchAsync(string old, string name)
        {
            Need(await GitRunner.RunAsync(Root, "branch", "-m", old, name));
            int i = Solo.IndexOf("refs/heads/" + old);
            if (i >= 0) Solo[i] = "refs/heads/" + name;
        }

        /// <summary>false: the branch has commits that exist nowhere else, so it was not deleted.</summary>
        public async Task<bool> DeleteBranchAsync(string name, bool force)
        {
            GitResult r = await GitRunner.RunAsync(Root, "branch", force ? "-D" : "-d", name);
            if (!r.Ok && !force && r.Err.Contains("not fully merged")) return false;
            Need(r);
            return true;
        }

        // ---------- Tags ----------

        /// <param name="sha">null for the current commit.</param>
        /// <param name="message">With a message the tag stores its author and date (an annotated tag).</param>
        public async Task CreateTagAsync(string name, string sha, string message)
        {
            if (message == "") Need(await GitRunner.RunAsync(Root, "tag", name, sha ?? "HEAD"));
            else await WithTempFileAsync(message, async tmp => Need(await GitRunner.RunAsync(Root, "tag", "-a", "-F", tmp, name, sha ?? "HEAD")));
        }

        public async Task PushTagAsync(string remote, string name, CancellationToken ct)
        {
            Need(await GitRunner.RunAsync(Root, ct, (await NetworkArgsAsync()).Concat(new[] { "push", remote, "refs/tags/" + name }).ToArray()));
        }

        /// <param name="remote">Also deletes the tag from this remote, unless null.</param>
        public async Task DeleteTagAsync(string name, string remote, CancellationToken ct)
        {
            if (remote != null)
            {
                GitResult r = await GitRunner.RunAsync(Root, ct, (await NetworkArgsAsync()).Concat(new[] { "push", remote, "--delete", "refs/tags/" + name }).ToArray());
                if (!r.Err.Contains("remote ref does not exist")) Need(r);
            }
            Need(await GitRunner.RunAsync(Root, "tag", "-d", name));
        }

        public async Task DeleteRemoteBranchAsync(string fullName, CancellationToken ct)
        {
            string remote = (await RemotesAsync()).Where(x => fullName.StartsWith(x + "/")).OrderByDescending(x => x.Length).First();
            var a = new List<string>(await NetworkArgsAsync()) { "push", remote, "--delete", "refs/heads/" + fullName.Substring(remote.Length + 1) };
            Need(await GitRunner.RunAsync(Root, ct, a.ToArray()));
        }

        /// <param name="quiet">For fetching in the background: never opens a sign-in window and gives up on a stalled connection.</param>
        public async Task FetchAsync(CancellationToken ct, bool quiet = false)
        {
            var a = new List<string>(await NetworkArgsAsync());
            if (quiet) a.AddRange(new[] { "-c", "credential.interactive=false", "-c", "core.askPass=true", "-c", "http.lowSpeedLimit=1000", "-c", "http.lowSpeedTime=30" });
            a.AddRange(new[] { "fetch", "--all", "--prune" });
            Need(await GitRunner.RunAsync(Root, ct, a.ToArray()));
        }

        /// <summary>
        /// Push after a rebase or amend. Git refuses if the remote has commits this branch never had,
        /// so the work of others cannot be overwritten.
        /// </summary>
        public async Task ForcePushAsync(string branch, CancellationToken ct)
        {
            // Name the branch explicitly so that a setting such as push.default=matching does not force push other branches.
            string remote = (await GitRunner.RunAsync(Root, "for-each-ref", "--format=%(push:remotename)", "refs/heads/" + branch)).Out.Trim();
            if (remote == "") throw new GitException("The remote of \"" + branch + "\" could not be determined.");
            var a = new List<string>(await NetworkArgsAsync()) { "push", "--force-with-lease", "--force-if-includes", remote, "refs/heads/" + branch };
            GitResult r = await GitRunner.RunAsync(Root, ct, a.ToArray());
            try { Need(r); }
            catch (GitException ex)
            {
                if (ex.Message.Contains("(remote ref updated since checkout)") || ex.Message.Contains("(stale info)"))
                    throw new GitException("Force push was refused: the remote branch has commits that were never in \"" + branch + "\". Pull first so they are not lost.\n\n" + ex.Message);
                throw;
            }
        }
    }
}
