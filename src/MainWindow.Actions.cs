using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Twigline
{
    // Context menus and the operations started from menus and the toolbar
    public partial class MainWindow
    {
        string filledMessage;   // message filled in automatically for an unfinished merge or cherry-pick

        // ---------- Menu helpers ----------

        static MenuItem AddItem(ItemsControl m, string text, Func<Task> action, bool enabled = true)
        {
            // TextBlock: keeps "_" in a branch name from being read as an access key
            var i = new MenuItem { Header = new TextBlock { Text = text }, IsEnabled = enabled };
            AutomationProperties.SetName(i, text);
            if (action != null) i.Click += async (s, e) => await action();
            m.Items.Add(i);
            return i;
        }

        static void AddItem(ItemsControl m, string text, Action action, bool enabled = true)
        {
            AddItem(m, text, () => { action(); return Task.FromResult(0); }, enabled);
        }

        static void AddLine(ItemsControl m)
        {
            if (m.Items.Count > 0 && !(m.Items[m.Items.Count - 1] is Separator)) m.Items.Add(new Separator());
        }

        static T Context<T>(object source) where T : class
        {
            var d = VisualOf(source) as FrameworkElement;
            return d == null ? null : d.DataContext as T;
        }

        /// <summary>Text with several colors consists of parts that are not visuals. For such a part this returns the text box it is in.</summary>
        static DependencyObject VisualOf(object source)
        {
            var d = source as DependencyObject;
            while (d is FrameworkContentElement) d = ((FrameworkContentElement)d).Parent;
            return d;
        }

        /// <param name="note">Shown in the status bar instead of a message with the text.</param>
        void Copy(string text, string note = null)
        {
            try
            {
                Clipboard.SetDataObject(text, true);
                if (note == null) Tell("Copied: " + text); else StatusText.Text = note;
            }
            catch (System.Runtime.InteropServices.ExternalException) { ShowError("The clipboard is in use by another program. Try again."); }
        }

        /// <summary>Name of the current branch; null when detached.</summary>
        string Current { get { return snap.Status.Branch; } }

        // ---------- File menu ----------

        void Files_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var list = (ListBox)sender;
            ContextMenu m = list.ContextMenu;
            m.Items.Clear();
            var folder = Context<FolderRow>(e.OriginalSource);
            var f = folder != null ? folder.Files[0] : Context<FileItem>(e.OriginalSource);
            if (f == null || busy) { e.Handled = true; return; }
            if (list == DetailFiles)
            {
                if (folder != null) { AddItem(m, "Copy folder path", () => Copy(folder.Path)); AddTreeItems(m, list); return; }
                AddHistoryItems(m, f, ShaOf(f));
                AddLine(m);
                AddItem(m, "Copy file path", () => Copy(f.Path));
                return;
            }
            List<FileItem> sel = FilesFor((object)folder ?? f);
            string n = sel.Count == 1 && folder == null ? "" : " " + Files(sel.Count);

            if (sel.All(x => x.Code == 'U'))
            {
                AddItem(m, "Take current version (HEAD)", () => ResolveAsync(sel, true));
                AddItem(m, "Take incoming version", () => ResolveAsync(sel, false));
                AddItem(m, "Mark as resolved" + n, () => ToggleStageAsync(sel));
            }
            else
            {
                AddItem(m, (f.Staged ? "Unstage" : "Stage") + n, () => ToggleStageAsync(sel));
                AddItem(m, "Discard changes" + (n == "" ? "" : " in" + n) + "…", () => DiscardAsync(sel), !sel.Any(x => x.Code == 'U'));
                AddItem(m, "Stash" + (n == "" ? " file" : n), () => StashAsync(sel), snap.Status.Head != null && !snap.Status.HasConflicts);
                AddLine(m);
                if (folder == null) AddIgnoreItems(m, sel, f);
                else if (sel.All(IsNew)) AddIgnoreFolder(m, folder.Path);
            }
            AddLine(m);
            if (folder != null)
            {
                AddItem(m, "Show in folder", () => ShowInFolder(new FileItem { Path = folder.Path }));
                AddItem(m, "Copy folder path", () => Copy(repo.FullPath(folder.Path)));
                AddTreeItems(m, list);
                return;
            }
            AddHistoryItems(m, f, null);
            AddLine(m);
            AddItem(m, "Open file", () => OpenFile(f), File.Exists(repo.FullPath(f.Path)));
            AddItem(m, "Show in folder", () => ShowInFolder(f));
            AddItem(m, "Copy file path", () => Copy(repo.FullPath(f.Path)));
        }

        static bool IsNew(FileItem f) { return f.Code == '?' || (f.Staged && f.Code == 'A'); }

        void AddIgnoreFolder(ItemsControl m, string dir)
        {
            AddItem(m, "Ignore folder " + dir + "/", () => IgnoreAsync(new[] { "/" + GitRepo.IgnorePattern(dir) + "/" }, NewFiles(x => x.Path.StartsWith(dir + "/")), false));
        }

        void AddIgnoreItems(ContextMenu m, List<FileItem> sel, FileItem f)
        {
            bool allNew = sel.All(IsNew);
            MenuItem ig = AddItem(m, "Ignore", (Func<Task>)null);
            if (allNew)
                AddItem(ig, sel.Count == 1 ? "Ignore " + f.Name : "Ignore " + sel.Count + " files",
                    () => IgnoreAsync(sel.Select(x => "/" + GitRepo.IgnorePattern(x.Path)), sel, false));
            else
                AddItem(ig, "Ignore and stop tracking…", () => UntrackAsync(sel));
            string ext = Path.GetExtension(f.Name);
            if (ext.Length > 1)
                AddItem(ig, "Ignore all " + ext + " files", () => IgnoreAsync(new[] { "*" + GitRepo.IgnorePattern(ext) }, NewFiles(x => Path.GetExtension(x.Name) == ext), false));
            if (f.Dir != "") AddIgnoreFolder(ig, f.Dir);
        }

        // For broad rules, so that staged new files also leave the list
        List<FileItem> NewFiles(Func<FileItem, bool> match) { return snap.Status.Staged.Where(x => x.Code == 'A' && match(x)).ToList(); }

        Task IgnoreAsync(IEnumerable<string> patterns, List<FileItem> files, bool untrack)
        {
            string text = string.Join(", ", patterns);
            return GitOp("Updating .gitignore…", "Added to .gitignore: " + text, ct => repo.IgnoreAsync(patterns, files, untrack));
        }

        async Task UntrackAsync(List<FileItem> files)
        {
            if (!InputDialog.Confirm(this, "Ignore and stop tracking", "Git already tracks " + (files.Count == 1 ? "\"" + files[0].Name + "\"" : Files(files.Count))
                + ", so ignoring also means removing " + (files.Count == 1 ? "it" : "them") + " from the repository. Your copy stays on disk, "
                + "but after you commit and push, the copy of everyone who pulls is deleted.", "Stop tracking", true)) return;
            await IgnoreAsync(files.Select(x => "/" + GitRepo.IgnorePattern(x.Path)), files, true);
        }

        async Task DiscardAsync(List<FileItem> files)
        {
            if (busy) return;
            string what = files.Count == 1 ? "\"" + files[0].Name + "\"" : Files(files.Count);
            bool both = files.Any(f => f.Staged && snap.Status.Unstaged.Any(u => u.Path == f.Path));
            if (!InputDialog.Confirm(this, "Discard changes", "Discard all changes in " + what + "?"
                + (both ? " Unstaged changes in the same files are discarded too." : "")
                + " The current files are moved to the Recycle Bin first.", "Discard", true)) return;
            await GitOp("Discarding…", "Discarded changes in " + what + ".", ct => repo.DiscardAsync(files));
        }

        async void DiscardFile_Click(object sender, RoutedEventArgs e)
        {
            await DiscardAsync(FilesFor(((FrameworkElement)sender).DataContext));
        }

        async void DiscardAll_Click(object sender, RoutedEventArgs e)
        {
            var all = snap.Status.Staged.Concat(snap.Status.Unstaged).ToList();
            if (!InputDialog.Confirm(this, "Discard all changes", "Discard all staged and unstaged changes (" + Files(all.Select(f => f.Path).Distinct().Count())
                + ")? The current files are moved to the Recycle Bin first.", "Discard all", true)) return;
            await GitOp("Discarding…", "All changes discarded.", ct => repo.DiscardAsync(all));
        }

        Task ResolveAsync(List<FileItem> files, bool current)
        {
            return GitOp("Resolving…", Files(files.Count) + " resolved.", ct => repo.ResolveAsync(files, current));
        }

        /// <summary>Keeps a file that still has conflict markers from being marked as resolved by mistake.</summary>
        bool ConfirmMarkers(IEnumerable<FileItem> files)
        {
            var bad = files.Where(repo.HasConflictMarkers).Select(f => f.Name).ToList();
            return bad.Count == 0 || InputDialog.Confirm(this, "Conflict markers found",
                string.Join(", ", bad.Take(5)) + (bad.Count > 5 ? "…" : "") + " still contains conflict markers (<<<<<<<). Stage anyway?", "Stage anyway", true);
        }

        void OpenFile(FileItem f)
        {
            string p = repo.FullPath(f.Path);
            // Open programs and scripts from the repository as text instead of running them
            string run = Environment.GetEnvironmentVariable("PATHEXT") + ";.PS1;.PSM1;.LNK;.URL;.REG;.SCR;.HTA;.MSI;.JAR;.PY;.PYW;";
            bool risky = run.ToUpperInvariant().Split(';').Contains(Path.GetExtension(p).ToUpperInvariant());
            try
            {
                if (risky) Process.Start("notepad.exe", "\"" + p + "\"");
                else Process.Start(new ProcessStartInfo(p) { UseShellExecute = true });
            }
            catch (System.ComponentModel.Win32Exception) { Process.Start("notepad.exe", "\"" + p + "\""); }
        }

        void ShowInFolder(FileItem f)
        {
            string p = repo.FullPath(f.Path);
            while (!File.Exists(p) && !Directory.Exists(p)) p = Path.GetDirectoryName(p);
            Process.Start("explorer.exe", "/select,\"" + p + "\"");
        }

        // ---------- Stash ----------

        async void Stash_Click(object sender, RoutedEventArgs e) { await StashAsync(null); }

        async Task StashAsync(List<FileItem> files)
        {
            string name = Amend.IsChecked == true ? "" : Summary.Text.Trim();   // the typed message becomes the name of the stash
            if (await GitOp("Stashing…", files == null ? "All changes stashed." : Files(files.Count) + " stashed.", ct => repo.StashAsync(name, files)) && name != "")
                Summary.Text = Description.Text = "";
        }

        async void Pop_Click(object sender, RoutedEventArgs e) { await ApplyStashAsync(snap.Stashes[0], true); }

        Task ApplyStashAsync(Stash s, bool pop)
        {
            return GitOp(pop ? "Popping stash…" : "Applying stash…", pop ? "Stash popped." : "Stash applied; it is still in the list.", ct => repo.ApplyStashAsync(s, pop));
        }

        async Task DropStashAsync(Stash s)
        {
            if (busy || !InputDialog.Confirm(this, "Delete stash", "Delete the stash \"" + s.Text + "\"? You can bring it back with Undo until you close Twigline.", "Delete", true)) return;
            await UndoableOp(new UndoEntry { Text = "delete stash " + Quoted(s.Text), Dropped = s }, "Deleting stash…", "Stash deleted.", ct => repo.DropStashAsync(s));
        }

        void AddStashItems(ContextMenu m, Stash s)
        {
            AddItem(m, "Apply stash", () => ApplyStashAsync(s, false));
            AddItem(m, "Pop stash", () => ApplyStashAsync(s, true));
            AddItem(m, "Delete stash…", () => DropStashAsync(s));
        }

        // ---------- Sidebar and graph menus ----------

        void Side_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            SideNode n = NodeOf(e.OriginalSource);
            ContextMenu m = Side.ContextMenu;
            m.Items.Clear();
            if (n != null && !busy)
            {
                if (n.Kind == NodeKind.Ref) AddBranchItems(m, n.Ref);
                else if (n.Kind == NodeKind.Stash) AddStashItems(m, n.Stash);
                else if (n.Key == Sidebar.Local) AddItem(m, "Create branch…", () => CreateBranchAtHeadAsync());
                else if (n.Key == Sidebar.Tags) AddItem(m, "Create tag…", () => CreateTagAtHeadAsync());
            }
            if (m.Items.Count == 0) e.Handled = true;   // do not open an empty menu
        }

        /// <summary>The whole menu of a branch or tag in the sidebar and in the label list.</summary>
        void AddBranchItems(ItemsControl m, GitRef r)
        {
            AddItem(m, r.IsHead ? r.Name + " is checked out" : "Checkout " + r.Name, () => CheckoutAsync(r), !r.IsHead);
            AddItem(m, "Create branch from " + r.Name + "…", () => CreateBranchAsync(r.Sha, r.Name));
            AddRefItems(m, r);
            AddLine(m);
            AddItem(m, "Copy name", () => Copy(r.Name));
        }

        /// <summary>The merge/rebase/rename/push/delete items for a branch or tag.</summary>
        void AddRefItems(ItemsControl m, GitRef r)
        {
            bool idle = snap.Status.Op == RepoOp.None;
            if (!r.IsHead && snap.Status.Head != null)
            {
                AddLine(m);
                AddItem(m, "Merge " + r.Name + " into " + (Current ?? "HEAD"), () => MergeAsync(r.Name), idle);
                AddItem(m, "Rebase " + (Current ?? "HEAD") + " onto " + r.Name, () => RebaseAsync(r.Name, r.Name), idle);
            }
            AddCompareItems(m, r);
            AddLine(m);
            AddSoloItems(m, r);
            AddLine(m);
            if (r.Kind == RefKind.Tag)
            {
                AddItem(m, "Push tag " + r.Name, () => PushTagAsync(r));
                AddItem(m, "Delete tag " + r.Name + "…", () => DeleteTagAsync(r));
                return;
            }
            if (r.Kind == RefKind.Local) AddItem(m, "Rename " + r.Name + "…", () => RenameAsync(r));
            AddItem(m, "Delete " + r.Name + "…", () => DeleteAsync(r), !r.IsHead);
        }

        void Commits_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var row = Context<CommitRow>(e.OriginalSource);
            ContextMenu m = Commits.ContextMenu;
            m.Items.Clear();
            if (row == null || busy) { e.Handled = true; return; }
            RepoStatus st = snap.Status;
            if (row.IsWip)
            {
                bool dirty = st.Staged.Count + st.Unstaged.Count > 0;
                AddItem(m, "Stash all changes", () => StashAsync(null), dirty && st.Head != null && !st.HasConflicts);
                AddItem(m, "Discard all changes…", () => DiscardAll_Click(null, null), DiscardAllBtn.IsEnabled);
                AddLine(m);
                AddItem(m, "Create branch from current commit…", () => CreateBranchAtHeadAsync());
                return;
            }
            if (row.Stash != null) { AddStashItems(m, row.Stash); return; }

            string what = "commit " + row.ShortSha, cur = Current ?? "HEAD";
            bool idle = st.Op == RepoOp.None, merge = row.Parents.Length > 1;
            foreach (GitRef r in row.Refs.Where(x => x.Kind != RefKind.Tag && !x.IsHead).OrderBy(x => x.Kind).ThenBy(x => x.Name))
            {
                GitRef target = r;
                AddItem(m, "Checkout " + target.Name, () => CheckoutAsync(target));
                AddRefItems(AddItem(m, target.Name, (Func<Task>)null), target);
            }
            foreach (GitRef t in row.Refs.Where(x => x.Kind == RefKind.Tag).OrderBy(x => x.Name))
                AddRefItems(AddItem(m, "Tag " + t.Name, (Func<Task>)null), t);
            AddItem(m, "Checkout this commit (detached HEAD)", () => CheckoutCommitAsync(row.Sha, what));
            AddLine(m);
            AddSoloItems(m, row);
            AddLine(m);
            AddItem(m, "Create branch here…", () => CreateBranchAsync(row.Sha, what + " (" + row.Subject + ")"));
            AddItem(m, "Create tag here…", () => CreateTagAsync(row.Sha, what + " (" + row.Subject + ")"));
            AddItem(m, "Cherry-pick commit", () => UndoableOp(new UndoEntry { Text = "cherry-pick " + row.ShortSha }, "Cherry-picking…", "Cherry-picked " + row.ShortSha + ".", ct => repo.CherryPickAsync(row.Sha)), idle && !merge && !row.IsHead);
            AddItem(m, "Revert commit", () => UndoableOp(new UndoEntry { Text = "revert " + row.ShortSha }, "Reverting…", "Reverted " + row.ShortSha + ".", ct => repo.RevertAsync(row.Sha, merge)), idle);
            if (!row.IsHead) AddItem(m, "Rebase " + cur + " onto this commit", () => RebaseAsync(row.Sha, row.ShortSha), idle);
            MenuItem reset = AddItem(m, "Reset " + cur + " to this commit", (Func<Task>)null, idle);
            AddItem(reset, "Soft – keep all changes staged", () => ResetAsync(row, "soft"));
            AddItem(reset, "Mixed – keep changes, unstage them", () => ResetAsync(row, "mixed"));
            AddItem(reset, "Hard – discard all changes…", () => ResetAsync(row, "hard"));
            AddLine(m);
            AddCompareItems(m, row);
            AddLine(m);
            AddItem(m, "Copy commit SHA", () => Copy(row.Sha));
        }

        Task MergeAsync(string name) { return UndoableOp(new UndoEntry { Text = "merge " + name }, "Merging " + name + "…", "Merged " + name + " into " + (Current ?? "HEAD") + ".", ct => repo.MergeAsync(name)); }
        Task RebaseAsync(string onto, string text) { return UndoableOp(new UndoEntry { Text = "rebase onto " + text }, "Rebasing…", "Rebased " + (Current ?? "HEAD") + " onto " + text + ".", ct => repo.RebaseAsync(onto)); }

        async Task ResetAsync(CommitRow row, string mode)
        {
            string cur = Current ?? "HEAD";
            if (mode == "hard" && !InputDialog.Confirm(this, "Hard reset", "Move " + cur + " to commit " + row.ShortSha
                + " and discard all uncommitted changes? Undo can bring back the commits but not the uncommitted changes, and the files do not go to the Recycle Bin. Stash your changes first if you may need them.", "Reset", true)) return;
            var move = mode == "soft" ? UndoMove.Soft : mode == "mixed" ? UndoMove.Mixed : UndoMove.Keep;
            await UndoableOp(new UndoEntry { Text = "reset to " + row.ShortSha, Move = move }, "Resetting…", "Reset " + cur + " to " + row.ShortSha + " (" + mode + ").", ct => repo.ResetAsync(row.Sha, mode));
        }

        async Task RenameAsync(GitRef r)
        {
            var d = new InputDialog(this, "Rename branch", "Rename the local branch \"" + r.Name + "\". A branch with the old name on the remote is not changed.", "New name", null, "Rename")
                { A = r.Name, Validate = n => GitRepo.RefNameError(n, snap.Refs.Where(x => x != r)) };
            if (d.ShowDialog() != true || d.A == r.Name) return;
            string name = d.A;
            await UndoableOp(new UndoEntry { Text = "rename " + r.Name + " to " + name, OldName = r.Name, NewName = name }, "Renaming…", "Renamed " + r.Name + " to " + name + ".", ct => repo.RenameBranchAsync(r.Name, name));
        }

        async Task DeleteAsync(GitRef r)
        {
            if (busy) return;
            bool remote = r.Kind == RefKind.Remote;
            if (!InputDialog.Confirm(this, "Delete branch", remote
                ? "Delete \"" + r.Name + "\" from the remote server? It will be gone for everyone who uses the repository."
                : "Delete the local branch \"" + r.Name + "\"?", "Delete", true)) return;
            await UndoableOp(new UndoEntry { Text = "delete branch " + r.Name }, "Deleting " + r.Name + "…", null, async ct =>
            {
                if (remote) await repo.DeleteRemoteBranchAsync(r.Name, ct);
                else if (!await repo.DeleteBranchAsync(r.Name, false))
                {
                    if (!InputDialog.Confirm(this, "Branch is not merged", "\"" + r.Name + "\" has commits that are not merged into the current branch or its remote. If you delete it, only Undo can bring them back, until you close Twigline.", "Delete anyway", true))
                    { StatusText.Text = "Branch was not deleted."; onlyInfo = true; return; }
                    await repo.DeleteBranchAsync(r.Name, true);
                }
                StatusText.Text = "Deleted " + r.Name + ".";
            }, remote);
        }

        // ---------- Tags ----------

        /// <param name="sha">null for the current commit.</param>
        async Task CreateTagAsync(string sha, string from)
        {
            if (busy) return;
            var d = new InputDialog(this, "Create tag", "The tag marks " + from + ". It stays on this computer until you push it.", "Tag name", "Message (optional)", "Create tag")
                { BRequired = false, Validate = n => GitRepo.RefNameError(n, snap.Refs, RefKind.Tag) };
            if (d.ShowDialog() != true) return;
            string name = d.A, message = d.B;
            await UndoableOp(new UndoEntry { Text = "create tag " + name, Tag = "refs/tags/" + name }, "Creating tag…", "Created tag " + name + ".", ct => repo.CreateTagAsync(name, sha, message));
        }

        Task CreateTagAtHeadAsync()
        {
            if (snap.Status.Head != null) return CreateTagAsync(null, "the current commit" + (Current == null ? "" : " of " + Current));
            ShowError("There is no commit to tag yet.");
            return Task.FromResult(0);
        }

        Task PushTagAsync(GitRef r)
        {
            return GitOp("Pushing tag " + r.Name + "…", null, async ct =>
            {
                string remote = await repo.DefaultRemoteAsync();
                await repo.PushTagAsync(remote, r.Name, ct);
                StatusText.Text = "Pushed tag " + r.Name + " to " + remote + ".";
            }, true);
        }

        async Task DeleteTagAsync(GitRef r)
        {
            bool everywhere;
            string check = snap.Refs.Any(x => x.Kind == RefKind.Remote) ? "Also delete it from the remote server, for everyone" : null;
            if (busy || !InputDialog.Confirm(this, "Delete tag", "Delete the tag \"" + r.Name + "\"? The commit it marks is not deleted.", "Delete", true, check, out everywhere)) return;
            await UndoableOp(new UndoEntry { Text = "delete tag " + r.Name + (everywhere ? " on this computer" : ""), Tag = "refs/tags/" + r.Name }, "Deleting tag " + r.Name + "…", "Deleted tag " + r.Name + (everywhere ? " here and on the remote." : "."),
                async ct => await repo.DeleteTagAsync(r.Name, everywhere ? await repo.DefaultRemoteAsync() : null, ct), everywhere);
        }

        // ---------- Unfinished operation ----------

        void ShowOperation(RepoStatus st, RepoStatus old)
        {
            bool op = st.Op != RepoOp.None;
            MergeBar.Visibility = Vis(op || st.HasConflicts);
            OpText.Text = !op ? "Conflicts found. Fix the files with an orange warning sign or right-click them to pick a version, then stage them."
                : st.OpText + ". " + (st.HasConflicts ? "Fix the files with an orange warning sign or right-click them to pick a version, then stage them."
                    : st.Op == RepoOp.Merge ? "All conflicts are resolved. Commit to finish." : "Press Continue to go on.");
            ContinueBtn.Visibility = Vis(op && st.Op != RepoOp.Merge);
            SkipBtn.Visibility = Vis(st.Op == RepoOp.Rebase || st.Op == RepoOp.CherryPick);
            AbortBtn.Visibility = Vis(op);

            bool started = op && st.Op != RepoOp.Rebase && (old == null || old.Op != st.Op);
            if (started && Summary.Text == "")
            {
                string[] p = repo.MergeMessage().Split(new[] { '\n' }, 2);
                Summary.Text = filledMessage = p[0];
                Description.Text = p.Length > 1 ? p[1].Trim() : "";
            }
            else if (!op && old != null && old.Op != RepoOp.None && filledMessage != null)
            {
                if (Summary.Text == filledMessage) Summary.Text = Description.Text = "";
                filledMessage = null;
            }
        }

        async void Continue_Click(object sender, RoutedEventArgs e)
        {
            RepoOp op = snap.Status.Op;
            await UndoableOp(null, "Continuing…", "Done.", ct => repo.OperationStepAsync(op, "--continue"));
        }

        async void Skip_Click(object sender, RoutedEventArgs e)
        {
            RepoOp op = snap.Status.Op;
            if (!InputDialog.Confirm(this, "Skip commit", "Leave out the commit that is being applied and go on with the next one?", "Skip", true)) return;
            await UndoableOp(null, "Skipping…", "Commit skipped.", ct => repo.OperationStepAsync(op, "--skip"));
        }

        async void Abort_Click(object sender, RoutedEventArgs e)
        {
            RepoOp op = snap.Status.Op;
            if (!InputDialog.Confirm(this, "Abort", "Cancel the operation and go back to the state before it started? Conflict fixes you made are lost.", "Abort", true)) return;
            await UndoableOp(null, "Aborting…", "Operation aborted.", ct => repo.OperationStepAsync(op, "--abort"));
        }

        // ---------- Pull options, fetch, amend ----------

        async void Pull_Click(object sender, RoutedEventArgs e) { await PullAsync(PullMode.Default); }

        async Task PullAsync(PullMode mode)
        {
            if (Current == null) { ShowError("You are in detached HEAD state. Check out a branch before pulling."); return; }
            if (snap.Status.Upstream == null) { ShowError("\"" + Current + "\" is not tracking a remote branch. The first push will set this up."); return; }
            await UndoableOp(new UndoEntry { Text = "pull" }, "Pulling…", "Pull completed.", ct => repo.PullAsync(mode, ct), true);
        }

        const int AutoFetchMinutes = 5;
        Task autoFetch;          // the fetch that runs in the background, or the last one
        DateTime nextAutoFetch;
        bool autoFetchFailed;

        /// <summary>Looks for new commits on the remote from time to time. The user can go on working meanwhile.</summary>
        async Task AutoFetchAsync()
        {
            if (repo == null || busy || !Main.IsEnabled || !Settings.AutoFetch || DateTime.UtcNow < nextAutoFetch || (autoFetch != null && !autoFetch.IsCompleted)) return;
            nextAutoFetch = DateTime.UtcNow.AddMinutes(AutoFetchMinutes);
            GitRepo r = repo;
            autoFetch = r.FetchAsync(CancellationToken.None, true);
            try { await autoFetch; }
            catch (GitException ex)
            {
                // Report a problem once, not every few minutes
                if (r == repo && !busy && !autoFetchFailed) StatusText.Text = "Automatic fetch failed: " + ex.Message.Split('\n')[0].Trim();
                autoFetchFailed = true;
                return;
            }
            autoFetchFailed = false;
            if (r == repo) await PollAsync();
        }

        /// <summary>Two network operations at once would compete for the same branch locks.</summary>
        async Task WaitForAutoFetchAsync(CancellationToken ct)
        {
            if (autoFetch == null || autoFetch.IsCompleted) return;
            await Task.WhenAny(autoFetch, Task.Delay(Timeout.Infinite, ct));
            if (ct.IsCancellationRequested) throw new GitException("Operation cancelled.");
        }

        void PullMenu_Click(object sender, RoutedEventArgs e)
        {
            var m = new ContextMenu { PlacementTarget = PullMenuBtn, Placement = PlacementMode.Bottom };
            AddItem(m, "Fetch all", () => GitOp("Fetching…", "Fetch completed.", ct => repo.FetchAsync(ct), true));
            AddLine(m);
            AddItem(m, "Pull (fast-forward if possible)", () => PullAsync(PullMode.Default));
            AddItem(m, "Pull (fast-forward only)", () => PullAsync(PullMode.FastForwardOnly));
            AddItem(m, "Pull (rebase)", () => PullAsync(PullMode.Rebase));
            AddLine(m);
            AddItem(m, (Settings.AutoFetch ? "✓  " : "") + "Fetch automatically every " + AutoFetchMinutes + " minutes", () => { Settings.AutoFetch = !Settings.AutoFetch; });
            m.IsOpen = true;
        }

        async void Amend_Click(object sender, RoutedEventArgs e)
        {
            if (Amend.IsChecked != true)
            {
                if (Summary.Text == filledMessage) Summary.Text = Description.Text = "";
                filledMessage = null;
                UpdateButtons();
                return;
            }
            GitRepo r = repo;
            string head = snap.Status.Head;
            try
            {
                if (Summary.Text.Trim() == "" && Description.Text.Trim() == "")
                {
                    string[] p = (await r.CommitMessageAsync(head)).Split(new[] { '\n' }, 2);
                    if (r != repo || Amend.IsChecked != true) return;
                    Summary.Text = filledMessage = p[0];
                    Description.Text = p.Length > 1 ? p[1].Trim() : "";
                }
            }
            catch (GitException ex) { ShowError(ex.Message); }
            UpdateButtons();
        }
    }
}
