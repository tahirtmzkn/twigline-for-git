using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Twigline
{
    /// <summary>Where HEAD, the local branches and the tags point.</summary>
    public class RefState
    {
        public string Branch;   // full name of the checked-out branch; null: detached
        public string Head;     // null: no commits yet
        public readonly Dictionary<string, string> Refs = new Dictionary<string, string>();        // refs/heads/main -> object
        public readonly Dictionary<string, string> Upstreams = new Dictionary<string, string>();   // only branches that have one

        public string Get(string name)
        {
            string sha;
            return Refs.TryGetValue(name, out sha) ? sha : null;
        }
    }

    /// <summary>What happens to the staged and changed files when the current branch moves to another commit.</summary>
    public enum UndoMove
    {
        Keep,    // files follow the commit; refused if that would overwrite uncommitted changes
        Soft,    // files and index stay
        Mixed    // files stay, index follows the commit
    }

    /// <summary>One operation that can be undone and redone.</summary>
    public class UndoEntry
    {
        public string Text;                 // commit "Fix login"
        public UndoMove Move;
        public RefState Before, After;
        public RefState Stopped;            // where a conflict stopped it
        public string Index;                // the staged files before a mixed reset, as a tree; null: unknown
        public string Tag;                  // full name if the operation only created or deleted this tag
        public string OldName, NewName;     // a renamed branch
        public Stash Dropped;               // a deleted stash
        public string[] Message;            // summary and description of a new commit

        /// <summary>
        /// The refs changed by the operation. Tags are left out of other operations: a fetch can add some at any time.
        /// </summary>
        public List<string> Changed()
        {
            return Before.Refs.Keys.Union(After.Refs.Keys).Where(k => Before.Get(k) != After.Get(k) && (Tag == null ? k.StartsWith("refs/heads/") : k == Tag)).ToList();
        }

        public bool HeadMoved { get { return Tag == null && (Before.Head != After.Head || Before.Branch != After.Branch); } }
        public bool HasEffect { get { return Dropped != null || HeadMoved || Changed().Count > 0; } }
    }

    /// <summary>The operations of one repository since Twigline was started, newest last.</summary>
    public class UndoLog
    {
        const int Max = 50;
        public readonly List<UndoEntry> Undo = new List<UndoEntry>(), Redo = new List<UndoEntry>();
        public UndoEntry Pending;   // stopped by a conflict; becomes one entry when it is finished

        public void Add(UndoEntry e)
        {
            Undo.Add(e);
            if (Undo.Count > Max) Undo.RemoveAt(0);
            Redo.Clear();
        }

        public void Clear() { Undo.Clear(); Redo.Clear(); }
    }

    /// <summary>The repository was changed by something else after the operation.</summary>
    public class UndoStaleException : GitException
    {
        public UndoStaleException() : base("The repository was changed outside Twigline after this operation, so undo and redo could lose work. Nothing was changed; the undo list has been cleared.") { }
    }

    // Undo and redo
    public partial class GitRepo
    {
        const string NoObject = "0000000000000000000000000000000000000000";

        public bool InOperation
        {
            get { var s = new RepoStatus(); ReadOperation(s); return s.Op != RepoOp.None; }
        }

        public async Task<RefState> RefStateAsync()
        {
            Task<GitResult> refs = GitRunner.RunAsync(Root, "for-each-ref", "--format=%(refname)%1f%(objectname)%1f%(upstream)%1f%(symref)", "refs/heads", "refs/tags");
            Task<GitResult> branch = GitRunner.RunAsync(Root, "symbolic-ref", "-q", "HEAD");
            Task<GitResult> head = GitRunner.RunAsync(Root, "rev-parse", "-q", "--verify", "HEAD");
            await Task.WhenAll(refs, branch, head);
            var s = new RefState { Branch = branch.Result.Ok ? branch.Result.Out.Trim() : null, Head = head.Result.Ok ? head.Result.Out.Trim() : null };
            foreach (string[] f in Lines(Need(refs.Result)).Select(l => l.Split('\x1f')).Where(f => f.Length == 4 && f[3] == ""))
            {
                s.Refs[f[0]] = f[1];
                if (f[2] != "") s.Upstreams[f[0]] = f[2];
            }
            return s;
        }

        /// <summary>The staged files as a tree object, or null.</summary>
        public async Task<string> IndexTreeAsync()
        {
            GitResult r = await GitRunner.RunAsync(Root, "write-tree");
            return r.Ok ? r.Out.Trim() : null;
        }

        /// <summary>Puts the repository back to the state before the operation, or with redo to the state after it.</summary>
        public async Task ApplyUndoAsync(UndoEntry e, bool redo)
        {
            if (e.Dropped != null)
            {
                if (redo) await DropStashAsync(e.Dropped);
                else Need(await GitRunner.RunAsync(Root, "stash", "store", "-m", e.Dropped.Text, e.Dropped.Sha));
                return;
            }

            RefState from = redo ? e.Before : e.After, to = redo ? e.After : e.Before, now = await RefStateAsync();
            List<string> changed = e.Changed();
            if (changed.Any(k => now.Get(k) != from.Get(k)) || (e.HeadMoved && (now.Branch != from.Branch || now.Head != from.Head))) throw new UndoStaleException();
            if (e.OldName != null)
            {
                await RenameBranchAsync(redo ? e.OldName : e.NewName, redo ? e.NewName : e.OldName);
                return;
            }

            // First what can be taken back, then HEAD, which git refuses if files would be overwritten, and deleting at the end.
            var done = new List<string>();
            string current = e.HeadMoved && from.Branch == to.Branch ? from.Branch : null;   // this one moves together with the files
            GitResult failed = null;
            foreach (string k in changed.Where(k => k != current && to.Get(k) != null))
            {
                failed = await GitRunner.RunAsync(Root, "update-ref", k, to.Get(k), from.Get(k) ?? NoObject);
                if (!failed.Ok) break;
                done.Add(k);
                failed = null;
                string upstream;
                if (from.Get(k) == null && k.StartsWith("refs/heads/") && to.Upstreams.TryGetValue(k, out upstream))
                    await GitRunner.RunAsync(Root, "branch", "--set-upstream-to=" + upstream, k.Substring(11));   // fails harmlessly if the remote branch is gone
            }
            if (failed == null && e.HeadMoved)
            {
                bool index = !redo && e.Move == UndoMove.Mixed && e.Index != null;
                // Otherwise git can take files with only a new time stamp for changed ones
                await GitRunner.RunAsync(Root, "update-index", "-q", "--refresh");
                GitResult r = await MoveHeadAsync(from, to, index ? UndoMove.Soft : e.Move);
                if (r.Ok && index) r = await GitRunner.RunAsync(Root, "read-tree", e.Index);
                if (!r.Ok) failed = r;
            }
            if (failed != null)
            {
                foreach (string k in done)
                    if (from.Get(k) == null) await DeleteRefAsync(k, to.Get(k));
                    else await GitRunner.RunAsync(Root, "update-ref", k, from.Get(k), to.Get(k));
                if (failed.Err.Contains("not uptodate") || failed.Err.Contains("would be overwritten") || failed.Err.Contains("would be removed"))
                    throw new GitException("This would overwrite uncommitted changes. Commit or stash them first, then try again.\n\n" + failed.Message);
                throw new GitException(failed.Message);
            }
            foreach (string k in changed.Where(k => k != current && to.Get(k) == null)) Need(await DeleteRefAsync(k, from.Get(k)));
        }

        Task<GitResult> DeleteRefAsync(string name, string sha)
        {
            // "branch -D" also removes the settings of the branch
            return name.StartsWith("refs/heads/") ? GitRunner.RunAsync(Root, "branch", "-q", "-D", name.Substring(11)) : GitRunner.RunAsync(Root, "update-ref", "-d", name, sha);
        }

        Task<GitResult> MoveHeadAsync(RefState from, RefState to, UndoMove move)
        {
            if (from.Branch != to.Branch)
            {
                if (to.Head == null) return GitRunner.RunAsync(Root, "symbolic-ref", "HEAD", to.Branch);
                return to.Branch == null ? GitRunner.RunAsync(Root, "switch", "--detach", to.Head) : GitRunner.RunAsync(Root, "switch", to.Branch.Substring(11));
            }
            if (to.Head == null) return GitRunner.RunAsync(Root, "update-ref", "-d", "HEAD", from.Head);   // back to a repository without commits
            return GitRunner.RunAsync(Root, "reset", "-q", "--" + move.ToString().ToLowerInvariant(), to.Head);
        }
    }
}
