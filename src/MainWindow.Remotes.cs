using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace Twigline
{
    /// <summary>The menus and dialogs for remote repositories and working trees.</summary>
    public partial class MainWindow
    {
        void AddRemoteItems(ItemsControl m, GitRemote r)
        {
            AddItem(m, "Fetch " + r.Name, () => GitOp("Fetching " + r.Name + "…", "Fetched " + r.Name + ".", ct => repo.FetchAsync(ct, false, r.Name), true));
            AddItem(m, "Edit " + r.Name + "…", () => EditRemoteAsync(r));
            AddItem(m, "Delete " + r.Name + "…", () => DeleteRemoteAsync(r));
            AddLine(m);
            AddItem(m, "Copy address", () => Copy(r.Address));
        }

        Task AddRemoteAsync() { return AddRemoteAsync("Connects this repository to one on a server, such as GitHub or Gitea, and gets its branches."); }

        /// <summary>Returns false if the user cancels or the server cannot be reached.</summary>
        async Task<bool> AddRemoteAsync(string info)
        {
            if (busy) return false;
            var d = new InputDialog(this, "Add remote", info, "Name", "Address, such as https://github.com/name/project.git", "Add remote")
                { A = snap.Remotes.Count == 0 ? "origin" : "", Validate = n => GitRepo.RemoteNameError(n, snap.Remotes) };
            if (d.ShowDialog() != true) return false;
            string name = d.A, url = d.B;
            return await GitOp("Adding " + name + "…", "Added the remote " + name + ".", async ct =>
            {
                await repo.AddRemoteAsync(name, url);
                await FetchNewAsync(name, "The remote " + name + " was added", ct);
            }, true);
        }

        /// <param name="done">Starts the message if the server cannot be reached.</param>
        async Task FetchNewAsync(string name, string done, CancellationToken ct)
        {
            StatusText.Text = "Fetching " + name + "…";
            try { await repo.FetchAsync(ct, false, name); }
            catch (GitException ex) { throw new GitException(done + ", but its branches could not be fetched. Check the address and your access.\n\n" + ex.Message); }
        }

        async Task EditRemoteAsync(GitRemote r)
        {
            if (busy) return;
            string info = "Change the name or the address of \"" + r.Name + "\". Nothing changes on the server." + (r.PushUrl == null ? "" : " Pushes go to another address, which stays as it is.");
            var d = new InputDialog(this, "Edit remote", info, "Name", "Address", "Save")
                { A = r.Name, B = r.Url, Validate = n => n == r.Name ? null : GitRepo.RemoteNameError(n, snap.Remotes.Where(x => x.Name != r.Name)) };
            if (d.ShowDialog() != true || (d.A == r.Name && d.B == r.Url)) return;
            string name = d.A, url = d.B;
            await GitOp("Changing " + r.Name + "…", "Changed the remote " + name + ".", async ct =>
            {
                if (name != r.Name) await repo.RenameRemoteAsync(r.Name, name);
                if (url == r.Url) return;
                await repo.SetRemoteUrlAsync(name, url);
                await FetchNewAsync(name, "The remote " + name + " was changed", ct);
            }, true);
        }

        async Task DeleteRemoteAsync(GitRemote r)
        {
            if (busy || !InputDialog.Confirm(this, "Delete remote", "Delete the remote \"" + r.Name + "\" from this repository?\n" + r.Address
                + "\n\nIts branches leave the list. Nothing is deleted on the server, and your local branches stay.", "Delete", true)) return;
            await GitOp("Deleting " + r.Name + "…", "Deleted the remote " + r.Name + ".", ct => repo.RemoveRemoteAsync(r.Name));
        }

        /// <summary>
        /// Pulls into a branch that follows no remote branch yet, or that has no commit in common with it. The latter
        /// happens when the repository on the server was created with a file, so that Push alone can never succeed.
        /// </summary>
        /// <param name="upstream">null for the branch of the same name on the default remote.</param>
        async Task FirstPullAsync(PullMode mode, string upstream)
        {
            if (busy) return;
            if (snap.Remotes.Count == 0) { ShowError("This repository has no remote. Add one with the + next to REMOTE."); return; }
            string branch = Current, from = upstream;
            bool unborn = snap.Status.Head == null, shared = true;
            bool ok = await GitOp("Fetching…", null, async ct =>
            {
                string remote = await repo.DefaultRemoteAsync();
                if (from == null) from = remote + "/" + branch;
                await repo.FetchAsync(ct, false, upstream == null ? remote : null);
                if (!unborn) shared = await repo.SharesHistoryAsync(from);
            }, true);
            if (!ok) return;
            if (!snap.Refs.Any(r => r.Kind == RefKind.Remote && r.Name == from)) { ShowError("There is no branch " + from + " to pull from. If \"" + branch + "\" is new, push it first."); return; }
            if (!InputDialog.Confirm(this, "Pull", shared
                ? "\"" + branch + "\" is not connected to a remote branch yet. Pull from " + from + " and use it for Pull and Push from now on?"
                : "\"" + branch + "\" and " + from + " have no commits in common. This is normal if the repository on the server was created with a README or a license.\n\n"
                    + "Pull can join them with a merge commit. All commits and files of both sides stay, and you can push after that. If it is the wrong repository, cancel and correct the address of the remote.", shared ? "Pull" : "Join and pull")) return;
            if (unborn) await GitOp("Pulling…", "Pull completed.", ct => repo.JoinAsync(branch, from));
            else await StashableOp("pull", "pull", "Pulling…", async ct =>
            {
                if (shared) { await repo.FollowAsync(branch, from); await repo.PullAsync(mode, ct); }
                else await repo.JoinAsync(branch, from);
                return "Pull completed.";
            }, true);
        }

        void AddWorktreeItems(ItemsControl m, SideNode n)
        {
            Worktree w = n.Tree;
            AddItem(m, n.IsCurrent ? n.Text + " is open" : "Open " + n.Text, () => OpenAsync(w.Path, false), !n.IsCurrent && !w.Missing);
            AddItem(m, "Copy path", () => Copy(w.Path));
            if (w.Main) return;
            AddLine(m);
            AddItem(m, n.IsCurrent ? "Delete " + n.Text + " (open another working tree first)" : "Delete " + n.Text + "…", () => DeleteWorktreeAsync(w), !n.IsCurrent);
        }

        async Task DeleteWorktreeAsync(Worktree w)
        {
            if (busy) return;
            string name = Paths.NameOf(w.Path), text = null;
            if (w.Locked) { ShowError("The working tree \"" + name + "\" is locked, so it is not deleted. To unlock it, run this in a terminal:\ngit worktree unlock \"" + w.Path + "\""); return; }
            bool ok = await RunAsync("Checking " + name + "…", null, async ct =>
            {
                string inside = w.Path + Path.DirectorySeparatorChar;
                var kept = new List<string>(snap.Worktrees.Where(x => x != w).Select(x => x.Path)) { await repo.CommonFolderAsync() };
                if (kept.Any(p => p.StartsWith(inside, Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)))
                    throw new GitException("The folder of \"" + name + "\" also contains another part of this repository, so it is not deleted.\n" + w.Path);
                text = await WorktreeQuestionAsync(w, name);
            });
            if (!ok || !InputDialog.Confirm(this, "Delete working tree", text, "Delete", true)) return;
            if (!await GitOp("Deleting " + name + "…", "Deleted the working tree " + name + ".", ct => repo.DeleteWorktreeAsync(w))) return;
            if (tabs.Any(p => SamePath(p, w.Path))) await CloseTabAsync(w.Path);
            await ForgetRepo(w.Path);
        }

        /// <summary>Says what is lost and what stays.</summary>
        async Task<string> WorktreeQuestionAsync(Worktree w, string name)
        {
            string text = w.Missing
                ? "The folder of the working tree \"" + name + "\" was not found. Remove it from the list?\n" + w.Path + "\n\nIf it is on a drive that is not connected, cancel and connect the drive."
                : "Delete the working tree \"" + name + "\"? Its folder goes to the " + Native.Bin + ".\n" + w.Path;
            int changes = w.Missing ? 0 : await GitRepo.CountChangesAsync(w);
            if (changes > 0) text += "\n\nIt has " + Files(changes) + " with uncommitted changes.";
            if (w.Branch != null) return text + "\n\nThe branch \"" + w.Branch + "\" and its commits stay.";
            if (w.Sha == null || await repo.IsReachableAsync(w.Sha)) return text;
            return text + "\n\nIts last commit " + w.Sha.Substring(0, 7) + " is on no branch or tag. If you need it, cancel and create a branch there first.";
        }
    }
}
