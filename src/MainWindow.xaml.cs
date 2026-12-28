using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Twigline
{
    public partial class MainWindow : Window
    {
        readonly RepoStore store = new RepoStore();
        readonly ProfileStore profiles = new ProfileStore();
        readonly Sidebar sidebar = new Sidebar();
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        readonly Dictionary<string, string[]> drafts = new Dictionary<string, string[]>(Paths.Comparer);

        GitRepo repo;
        Snapshot snap;
        CancellationTokenSource cancel;
        bool busy, reloading, updating;
        string detailSha;
        FileItem diffFile;
        string diffSha;
        int diffRun;
        FileDiff diff;
        readonly string startPath;

        public MainWindow(string startPath)
        {
            AppTheme.Load();
            InitializeComponent();
            Wire();
            Native.ColorTitleBar(this);
            AppTheme.Fit(this, SmallestWidth, SmallestHeight);
            LoadColumns();
            RestoreLayout();
            Header.SizeChanged += (s, e) => FitColumns();
            DetailPanel.SizeChanged += (s, e) => FitDetail();
            FitDetail();
            Closing += (s, e) =>
            {
                SaveLayout();
                if (ByUser(e)) TellUpdateAtEnd();
            };
            RefreshSide();
            LoadTabs();
            VersionText.Text = Updates.Own;
            UpdateButtons();
            searchDelay.Tick += (s, e) => RunSearch(true);
            this.startPath = startPath;
            Login.SignedIn += SignIn;
            if (profiles.Remembered != null) Loaded += (s, e) => SignIn(profiles.Remembered);
            else ShowLogin();
            MessageList.ItemsSource = messages;
            NoticesLayer.SizeChanged += (s, e) => { if (NoticesOpen) PlaceNotices(); };
            notices.Load();
            ShowUnread();
            Loaded += async (s, e) => await CheckUpdateAsync();
            ShowTreeButtons();
            Deactivated += (s, e) => { HideLabels(); AskHighlight(null); };
            Activated += async (s, e) => { await PollAsync(); await RefreshWipDiffAsync(); };
            timer.Tick += async (s, e) => { if (IsActive) { await PollAsync(); await AutoFetchAsync(); await CheckUpdateAsync(); await AskBuildsAsync(); } };
            buildDelay.Tick += async (s, e) => { buildDelay.Stop(); await AskBuildsAsync(); };
            timer.Start();
        }

        /// <summary>Connects the events that the XAML cannot name.</summary>
        partial void Wire();

        void ShowLogin()
        {
            Main.IsEnabled = false;
            Login.Open(profiles);
        }

        async void SignIn(Profile p)
        {
            GitRunner.Current = p;
            ProfileName.Text = p.Name;
            ProfileInitials.Text = p.Initials;
            ProfileBtn.ToolTip = p.Detail + "\nClick to switch profile";
            CommittingAs.Text = "Committing as " + p.Name + " <" + p.Email + ">";
            Login.Visibility = Visibility.Collapsed;
            Main.IsEnabled = true;
            TellUpdate();
            if (repo != null) return;
            string path = startPath ?? store.Last;
            if (path != "") await OpenAsync(path, startPath != null);
        }

        void Profile_Click(object sender, RoutedEventArgs e) { ShowLogin(); }

        async Task OpenAsync(string path, bool addToList)
        {
            if (busy) return;
            await RunAsync("Opening repository…", null, async ct =>
            {
                GitRepo r = await GitRepo.OpenAsync(path);
                r.Solo = SoloOf(r);
                Snapshot s = await r.LoadAsync(null);
                SaveDraft();
                CloseDiff();
                CloseSearch();
                EndCompare();
                repo = r;
                snap = null;
                detailSha = null;
                foreach (ListBox l in new[] { UnstagedList, StagedList, DetailFiles }) ClearFiles(l);
                filledMessage = null;
                nextAutoFetch = DateTime.MinValue;
                autoFetchFailed = false;
                Amend.IsChecked = false;
                string[] d;
                bool has = drafts.TryGetValue(r.Root, out d);
                Summary.Text = has ? d[0] : "";
                Description.Text = has ? d[1] : "";
                if (addToList) store.Add(r.Root);
                store.Last = r.Root;
                store.Save();
                AddTab(r.Root);
                Apply(s);
            });
        }

        void SaveDraft()
        {
            if (repo != null) drafts[repo.Root] = new[] { Summary.Text, Description.Text };
        }

        async Task PollAsync()
        {
            if (repo == null || busy || reloading) return;
            const string source = "poll";
            try { await ReloadAsync(false); ForgetErrors(source); }
            catch (GitException ex) { ShowError(ex.Message, source); }
        }

        async Task ReloadAsync(bool force)
        {
            GitRepo r = repo;
            if (r == null) return;
            reloading = true;
            try
            {
                Snapshot s = await r.LoadAsync(force || snap == null ? null : snap.Signature);
                if (r == repo) Apply(s);
            }
            finally { reloading = false; }
        }

        void Apply(Snapshot s)
        {
            Snapshot old = snap;
            bool first = old == null;
            bool newRows = s.Rows != null;
            if (!newRows) { s.Rows = old.Rows; s.LaneCount = old.LaneCount; s.Truncated = old.Truncated; }
            bool newStatus = first || old.Status.Raw != s.Status.Raw;
            snap = s;

            RepoStatus st = s.Status;
            if (first || old.Status.Head != st.Head || old.Status.Branch != st.Branch) DropOffers();
            int changed = st.Staged.Concat(st.Unstaged).Select(f => f.Path).Distinct().Count();
            s.Rows[0].Subject = changed == 0 ? "// WIP – no changes" : "// WIP – " + Files(changed) + " changed";

            if (newRows)
            {
                HideLabels();
                ForgetHighlight();
                var sel = Commits.SelectedItem as CommitRow;
                string keep = first || sel == null ? "" : sel.Sha;
                ScrollViewer sv = FindScroll(Commits);
                double off = sv == null || first ? 0 : sv.VerticalOffset;
                updating = true;
                Commits.ItemsSource = s.Rows;
                Commits.SelectedItem = s.Rows.FirstOrDefault(r => r.Sha == keep) ?? s.Rows[0];
                RestoreCompare();
                if (compare != null && Commits.SelectedItem != compare.From && Commits.SelectedItem != compare.To) Commits.SelectedItem = compare.To;
                updating = false;
                if (sv != null) sv.ScrollToVerticalOffset(off);
                if (first || old.LaneCount != s.LaneCount)
                    FitGraphColumn();
                RefreshSide();
                Task pictures = ShowAvatarsAsync(), results = ShowBuildsAsync();
                ShowSolo();
                if (compare == null) ShowSelectedCommit();
                found = null;
                ApplyAuthors();
                if (AuthorsOpen) FillAuthors();
                RefreshSearch();
            }

            if (newStatus)
            {
                ShowFiles(UnstagedList, st.Unstaged);
                ShowFiles(StagedList, st.Staged);
                UnstagedTitle.Text = "Unstaged Files (" + st.Unstaged.Count + ")";
                StagedTitle.Text = "Staged Files (" + st.Staged.Count + ")";
                ShowFileCounts();
                ShowOperation(st, first ? null : old.Status);
                SyncWipDiff();
            }
            if (newStatus || old.Status.Stamp != st.Stamp) { Task count = CountWipAsync(); }
            if (compare != null && (newRows || (newStatus && compare.To.IsWip))) RefreshCompare();

            RepoName.Text = repo.Name;
            RepoName.ToolTip = repo.Root;
            BranchName.Text = (st.Branch ?? (st.Op == RepoOp.Rebase ? st.OpText : "detached HEAD")) + (st.Upstream == null ? "" : "  →  " + st.Upstream);
            PullText.Text = st.Behind > 0 ? "Pull  ↓" + st.Behind : "Pull";
            PushText.Text = st.Ahead > 0 ? "Push  ↑" + st.Ahead : "Push";
            Title = repo.Name + " – Twigline";
            Welcome.Visibility = Visibility.Collapsed;
            if (first || newRows)
                StatusText.Text = repo.Root + "   •   " + (s.Rows.Count - 1) + (s.Truncated ? "+ commits (showing the newest)" : s.Rows.Count == 2 ? " commit" : " commits");
            UpdateButtons();
        }

        /// <summary>Every operation that changes the repository goes through here: one at a time, then refresh and a message.</summary>
        /// <param name="quiet">Report success in the status bar only.</param>
        async Task<bool> RunAsync(string text, string done, Func<CancellationToken, Task> action, bool cancellable = false, bool reload = false, bool quiet = false)
        {
            if (busy) return false;
            busy = true;
            cancel = new CancellationTokenSource();
            string before = StatusText.Text;
            StatusText.Text = text;
            Progress.IsIndeterminate = true;
            Progress.Visibility = Visibility.Visible;
            CancelBtn.Visibility = Vis(cancellable);
            onlyInfo = false;
            HideLabels();
            if (wipCount != null) wipCount.Cancel();
            UpdateButtons();
            string error = null;
            try
            {
                if (cancellable) await WaitForAutoFetchAsync(cancel.Token);
                await action(cancel.Token);
            }
            catch (GitException ex) { error = ex.Message; }
            catch (IOException ex) { error = ex.Message; }
            catch (UnauthorizedAccessException ex) { error = ex.Message; }

            string result = done ?? (StatusText.Text != text ? StatusText.Text : null);
            if (reload)
            {
                try { await ReloadAsync(false); }
                catch (GitException ex) { error = error ?? ex.Message; }
            }
            if (error == null) ForgetErrors(text);
            if (error != null && cancel.IsCancellationRequested) Tell(error);
            else if (error != null) { ShowError(error, text); StatusText.Text = before; }
            else if (result != null && reload && !quiet) Tell(result, onlyInfo ? MessageKind.Info : MessageKind.Done);
            else if (result != null) StatusText.Text = result;
            else if (StatusText.Text == text) StatusText.Text = before;

            Progress.IsIndeterminate = false;
            Progress.Visibility = Visibility.Collapsed;
            CancelBtn.Visibility = Visibility.Collapsed;
            busy = false;
            UpdateButtons();
            if (wipCount != null && wipCount.IsCancellationRequested) { Task count = CountWipAsync(); }
            return error == null;
        }

        Task<bool> GitOp(string text, string done, Func<CancellationToken, Task> action, bool cancellable = false, bool quiet = false)
        {
            return RunAsync(text, done, action, cancellable, true, quiet);
        }

        void UpdateButtons()
        {
            bool ready = repo != null && snap != null && !busy;
            PullBtn.IsEnabled = PushBtn.IsEnabled = BranchBtn.IsEnabled = RefreshBtn.IsEnabled = ready;
            SearchBtn.IsEnabled = repo != null && snap != null;
            TabAddBtn.IsEnabled = ProfileBtn.IsEnabled = PaletteBtn.IsEnabled = !busy;
            RepoStatus st = snap == null ? null : snap.Status;
            bool dirty = ready && st.Staged.Count + st.Unstaged.Count > 0;
            PullMenuBtn.IsEnabled = ready;
            StashBtn.IsEnabled = dirty && st.Head != null && !st.HasConflicts;
            PopBtn.IsEnabled = ready && snap.Stashes.Count > 0;
            UpdateUndoButtons(ready);
            DiscardAllBtn.IsEnabled = dirty && !st.HasConflicts && st.Op == RepoOp.None;
            ContinueBtn.IsEnabled = ready && !st.HasConflicts;
            SkipBtn.IsEnabled = AbortBtn.IsEnabled = ready;
            Amend.IsEnabled = ready && st.Head != null && st.Op == RepoOp.None;
            if (st != null && !busy && !Amend.IsEnabled) Amend.IsChecked = false;
            bool amend = Amend.IsChecked == true;
            int staged = snap == null ? 0 : snap.Status.Staged.Count;
            StageAllBtn.IsEnabled = ready && snap.Status.Unstaged.Count > 0;
            UnstageAllBtn.IsEnabled = ready && staged > 0;
            CommitBtn.IsEnabled = ready && Summary.Text.Trim() != "" && !snap.Status.HasConflicts
                && snap.Status.Op != RepoOp.Rebase && (staged > 0 || snap.Status.Op == RepoOp.Merge || amend);
            CommitBtn.Content = amend ? "Amend commit" : staged > 0 ? "Commit (" + Files(staged) + ")" : "Commit";
        }

        void RefreshSide()
        {
            List<SideNode> nodes = sidebar.Build(repo, snap);
            Side.ItemsSource = nodes;
            SideTabs.ItemsSource = Sidebar.Strip(nodes);
            ShowFileCounts();
        }

        static string Files(int n) { return n + (n == 1 ? " file" : " files"); }

        static Visibility Vis(bool b) { return b ? Visibility.Visible : Visibility.Collapsed; }

        async void Refresh_Click(object sender, RoutedEventArgs e)
        {
            ForgetBuilds();
            await RunAsync("Refreshing…", null, ct => ReloadAsync(true));
        }

        async void Push_Click(object sender, RoutedEventArgs e)
        {
            RepoStatus st = snap.Status;
            if (st.Branch == null) { ShowError("You are in detached HEAD state. Check out a branch before pushing."); return; }
            if (st.Head == null) { ShowError("There are no commits to push."); return; }
            if (snap.Remotes.Count == 0 && !await AddRemoteAsync("This repository is not connected to a server yet. Create an empty repository there, for example on GitHub or Gitea, and enter its address. After that you can push.")) return;
            st = snap.Status;
            await GitOp("Pushing…", null, async ct =>
            {
                string remote = null;
                if (st.Upstream == null)
                {
                    remote = await repo.DefaultRemoteAsync();
                    if (!InputDialog.Confirm(this, "Push", "\"" + st.Branch + "\" is not tracked on the remote yet. Push it as " + remote + "/" + st.Branch + "?", "Push"))
                    { StatusText.Text = "Push cancelled."; onlyInfo = true; return; }
                }
                string error = null;
                try { await repo.PushAsync(remote, st.Branch, ct); }
                catch (GitException ex) { error = ex.Message; }
                if (error != null)
                {
                    if (remote != null && (error.Contains("(fetch first)") || error.Contains("(non-fast-forward)")))
                        throw new GitException("The branch " + remote + "/" + st.Branch + " already has commits that are not in \"" + st.Branch + "\". Pull first, then push again.\n\n" + error);
                    if (error.Contains("(fetch first)")) error = "The remote has commits you do not have yet. Pull first, then push again.\n\n" + error;
                    if (!error.Contains("(non-fast-forward)")) throw new GitException(error);
                    if (!InputDialog.Confirm(this, "Push rejected", "The remote branch has commits that are not in \"" + st.Branch + "\". Normally you should cancel and pull first.\n\n"
                        + "If you rewrote history with rebase, amend or reset, you can force push to replace the remote branch. "
                        + "Git still refuses if that would delete commits you never had in this branch.", "Force push", true)) throw new GitException(error);
                    await repo.ForcePushAsync(st.Branch, ct);
                    StatusText.Text = "Force push completed.";
                    return;
                }
                StatusText.Text = "Push completed.";
            }, true);
        }

        void Cancel_Click(object sender, RoutedEventArgs e) { cancel.Cancel(); }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (SizeKey(e.Key)) e.Handled = true;
            else if (!Main.IsEnabled) { }
            else if (PaletteOpen) e.Handled = PaletteKey(e.Key);
            else if (NoticesOpen && e.Key == Key.Escape) { CloseNotices(); e.Handled = true; }
            else if (AuthorsOpen) e.Handled = AuthorsKey(e.Key);
            else if (IsPaletteShortcut(e.Key)) { OpenPalette(); e.Handled = true; }
            else if (e.Key == Key.F5 && RefreshBtn.IsEnabled) { Refresh_Click(null, null); e.Handled = true; }
            else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && SearchBtn.IsEnabled) { OpenSearch(); e.Handled = true; }
            else if (e.Key == Key.Escape && DiffPanel.Visibility == Visibility.Visible)
            {
                if (PickBar.Visibility == Visibility.Visible || SelectedText() != "") ClearPicks(); else CloseDiff();
                e.Handled = true;
            }
            else if (TabKey(e.Key) || CopyKey(e.Key)) e.Handled = true;
            else if (ConflictKey(e.Key) || ChangeKey(e.Key)) e.Handled = true;
            else if (SearchKey(e.Key) || UndoKey(e.Key)) e.Handled = true;
            else if (e.Key == Key.Escape && compare != null) { StopCompare(); e.Handled = true; }
            base.OnPreviewKeyDown(e);
        }

        static SideNode NodeOf(object source)
        {
            var d = source as FrameworkElement;
            return d == null ? null : d.DataContext as SideNode;
        }

        async void Side_Click(object sender, MouseButtonEventArgs e)
        {
            SideNode n = NodeOf(e.OriginalSource);
            if (n == null || InButton(e.OriginalSource)) return;
            await ActivateAsync(n, false);
        }

        async void Side_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            SideNode n = NodeOf(e.OriginalSource);
            if (n == null || InButton(e.OriginalSource)) return;
            await ActivateAsync(n, true);
        }

        async void Side_KeyDown(object sender, KeyEventArgs e)
        {
            var n = Side.SelectedItem as SideNode;
            if (n != null && e.Key == Key.Enter && !InButton(e.OriginalSource)) await ActivateAsync(n, !n.CanToggle);
        }

        async Task ActivateAsync(SideNode n, bool dbl)
        {
            if (n.CanToggle)
            {
                if (dbl) return;
                sidebar.Toggle(n);
                RefreshSide();
            }

            else if (n.Kind == NodeKind.Stash) { if (!dbl) GoToCommit(n.Stash.Sha); }
            else if (n.Kind == NodeKind.Worktree)
            {
                if (!dbl) GoToCommit(n.Tree.Sha);
                else if (!n.IsCurrent) await OpenAsync(n.Path, false);
            }
            else if (!dbl) GoToCommit(n.Ref.Sha);
            else await CheckoutAsync(n.Ref);
        }

        async Task CheckoutAsync(GitRef r)
        {
            if (busy || r.IsHead) return;
            if (r.Kind == RefKind.Tag) { await CheckoutCommitAsync(r.Sha, "tag " + r.Name); return; }
            await SwitchAsync(r.Name, async () => "Checked out " + await repo.CheckoutAsync(r, snap.Refs) + ".");
        }

        async Task CheckoutCommitAsync(string sha, string what)
        {
            if (busy || !InputDialog.Confirm(this, "Checkout", "Check out " + what + " directly? You will not be on any branch (detached HEAD). "
                + "To keep new commits you make there, create a branch.", "Checkout")) return;
            await SwitchAsync(what, async () => { await repo.CheckoutCommitAsync(sha); return "Checked out " + what + " (detached HEAD)."; });
        }

        /// <param name="action">Does the checkout and returns the text to show.</param>
        Task SwitchAsync(string what, Func<Task<string>> action)
        {
            return StashableOp("checkout " + what, "check out", "Checking out " + what + "…", ct => action());
        }

        /// <summary>An operation that can be undone. If uncommitted changes get in its way, the error offers to stash them and try again.</summary>
        /// <param name="name">As in "Undo merge main".</param>
        /// <param name="verb">For the button "Stash and merge".</param>
        /// <param name="action">Returns the text to show.</param>
        async Task StashableOp(string name, string verb, string text, Func<CancellationToken, Task<string>> action, bool cancellable = false, bool stash = false)
        {
            bool ok = await UndoableOp(new UndoEntry { Text = name }, text, null, async ct =>
            {
                string done = null;
                Func<Task> run = async () => done = await action(ct);
                bool stashed = false;
                if (stash) stashed = await repo.StashForAsync("Before " + name, run);
                else await run();
                StatusText.Text = done + (stashed ? " Your changes are in the newest stash; Pop brings them back." : "");
            }, cancellable);
            if (!ok && !stash) OfferStash(text, "Stash and " + verb, () => StashableOp(name, verb, text, action, cancellable, true));
        }

        /// <param name="sha">null for the current commit.</param>
        async Task CreateBranchAsync(string sha, string from)
        {
            if (busy) return;
            bool unborn = snap.Status.Head == null;
            var d = new InputDialog(this, "Create branch", "The new branch starts at " + from + ".", "Branch name", null, "Create branch")
                { Validate = n => GitRepo.RefNameError(n, snap.Refs) };
            if (!unborn) d.ShowCheck("Check out the new branch", true);
            if (d.ShowDialog() != true) return;
            string name = d.A;
            bool checkout = unborn || d.Checked;
            await UndoableOp(new UndoEntry { Text = "create branch " + name }, "Creating branch…", checkout ? "Created and checked out " + name + "." : "Created branch " + name + ".",
                ct => repo.CreateBranchAsync(name, sha, checkout));
        }

        Task CreateBranchAtHeadAsync()
        {
            RepoStatus st = snap.Status;
            return CreateBranchAsync(null, "the current commit" + (st.Branch == null ? "" : " of " + st.Branch));
        }

        async void Branch_Click(object sender, RoutedEventArgs e) { await CreateBranchAtHeadAsync(); }

        async void Chip_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount != 2) return;
            var row = (CommitRow)((FrameworkElement)sender).DataContext;
            await CheckoutAsync(row.MainLabel.Ref);
        }

        void GoToCommit(string sha)
        {
            CommitRow r = snap.Rows.FirstOrDefault(x => x.Sha == sha);
            if (r == null) { TellMissing(sha); return; }
            CloseDiff();
            if (compare != null && Commits.SelectedItem == r) StopCompare();
            Commits.SelectedItem = r;
            Commits.ScrollIntoView(r);
        }

        async void SideAdd_Click(object sender, RoutedEventArgs e)
        {
            string section = NodeOf(sender).Key;
            if (section == Sidebar.Tags) await CreateTagAtHeadAsync();
            else if (section == Sidebar.Remote) await AddRemoteAsync();
            else await NewWorktreeAsync();
        }

        async Task NewWorktreeAsync()
        {
            var d = new InputDialog(this, "New working tree",
                "Opens a branch in its own folder. If the branch does not exist, it is created from the current commit.",
                "Branch name", "Folder (leave empty to create it next to the repository)", "Create") { BRequired = false };
            if (d.ShowDialog() != true) return;
            string branch = d.A;
            string parent = Path.GetDirectoryName(repo.Root) ?? repo.Root;
            string path = d.B != "" ? Path.Combine(parent, d.B) : Path.Combine(parent, repo.Name + "-" + branch.Replace('/', '-'));
            bool isNew = !snap.Refs.Any(r => r.Kind == RefKind.Local && r.Name == branch);
            await GitOp("Creating working tree…", "Working tree created: " + path, ct => repo.AddWorktreeAsync(path, branch, isNew));
        }

        void Commits_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (updating) return;
            EndCompare();
            ShowSelectedCommit();
            ShowSearchCount();
        }

        async void ShowSelectedCommit()
        {
            var row = Commits.SelectedItem as CommitRow;
            if (row == null) return;
            WipPanel.Visibility = Vis(row.IsWip);
            DetailPanel.Visibility = Vis(!row.IsWip);
            ShowOperationText(snap.Status);
            CompareInfo.Visibility = Visibility.Collapsed;
            DetailInfo.Visibility = Visibility.Visible;
            if (row.IsWip) { detailSha = null; return; }
            if (row.Sha == detailSha) return;

            detailSha = row.Sha;
            DetailMessage.Text = row.Subject;
            DetailAuthor.Text = row.Stash != null ? "Stash by " + row.Author : row.Author + " <" + row.Email + ">";
            DetailAuthor.ToolTip = DetailAuthor.Text;
            DetailDate.Text = row.LineDate;
            DetailDate.ToolTip = row.LongDate;
            ShowIds(row);
            DetailFilesTitle.Text = "Changed files";
            ClearFiles(DetailFiles);
            try
            {
                Task<string> msg = repo.CommitMessageAsync(row.Sha);
                Task<List<FileItem>> files = row.Stash != null ? repo.StashFilesAsync(row.Stash) : repo.CommitFilesAsync(row.Sha);
                await Task.WhenAll(msg, files);
                if (detailSha != row.Sha) return;
                DetailMessage.Text = msg.Result;
                ShowFiles(DetailFiles, files.Result);
                DetailFilesTitle.Text = "Changed files (" + files.Result.Count + ")";
                await CountLinesAsync(true, row.Sha);
            }
            catch (GitException ex) { ShowError(ex.Message); }
        }

        void ShowIds(CommitRow row)
        {
            List<ShaLink> parents = row.Parents.Select(p => new ShaLink { Sha = p }).ToList();
            DetailSha.Content = row.Sha.Substring(0, 7);
            DetailParentText.Text = parents.Count > 1 ? "parents" : "parent";
            DetailParentText.Visibility = Vis(parents.Count > 0);
            DetailParents.ItemsSource = parents;
        }

        void DetailSha_Click(object sender, RoutedEventArgs e) { if (detailSha != null) Copy(detailSha); }

        void Parent_Click(object sender, RoutedEventArgs e)
        {
            var link = Context<ShaLink>(sender);
            if (link != null) GoToCommit(link.Sha);
        }

        async void Files_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var lb = (ListBox)sender;
            if (updating || lb.SelectedItems.Count != 1 || lb.SelectedItem is FolderRow) return;
            updating = true;
            foreach (ListBox other in new[] { UnstagedList, StagedList, DetailFiles })
                if (other != lb) other.UnselectAll();
            updating = false;
            var f = (FileItem)lb.SelectedItem;
            string sha = lb == DetailFiles ? ShaOf(f) : null;
            if (!IsShown(f, sha)) ResetFileView();
            await ShowDiffAsync(f, sha);
        }

        bool IsShown(FileItem f, string sha) { return diffFile != null && diffFile.Path == f.Path && diffFile.Staged == f.Staged && diffSha == sha && DiffRange.Same(diffFile.Range, f.Range); }

        /// <param name="sha">null for changes in the working tree; in a comparison the version it ends at.</param>
        async Task ShowDiffAsync(FileItem f, string sha)
        {
            bool same = IsShown(f, sha);
            int run = ++diffRun;
            diffFile = f;
            diffSha = sha;
            if (blameOn)
            {
                string error = await ShowBlameAsync(f, sha, same);
                if (error == null) return;
                ShowError(error);
                blameOn = false;
            }
            try
            {
                if (ImageVersion.IsImage(f.Path) && await ShowImagesAsync(f, sha, same, run)) return;
                if (f.Conflict != null && sha == null && await ShowConflictAsync(f, same, run)) return;
                FileDiff d = await repo.DiffAsync(f, sha, WholeFile, ignoreSpace);
                if (diffFile != f || run != diffRun || blameOn || (same && diff != null && diff.SameAs(d))) return;
                await repo.ColorAsync(d, f, sha);
                if (diffFile != f || run != diffRun || blameOn) return;
                ShowDiffTitle(f, sha);
                diff = d;
                images = null;
                CloseConflict();
                ShowFilePanel();
                UpdateFileView();
                RenderDiff(!same);
            }
            catch (GitException ex)
            {
                if (diffFile != f || run != diffRun) return;
                CloseDiff();
                if (sha != null || !busy) ShowError(ex.Message);
            }
        }

        void ShowDiffTitle(FileItem f, string sha)
        {
            DiffTitle.Text = f.Tip + (f.Range != null ? "   " + f.Range.Text : sha != null ? "   @ " + sha.Substring(0, 7) : f.Staged ? "   (staged)" : "   (unstaged)");
        }

        void RenderDiff(bool toTop)
        {
            bool can = SplitDiff.CanSplit(diff.Lines);
            bool split = can && Settings.SplitDiff;
            SplitBtn.IsEnabled = can;
            SplitBtn.ToolTip = can ? "Show old and new versions side by side" : "Not available for files with merge conflicts";
            MarkOn(SplitBtn, split);
            MarkOn(UnifiedBtn, !split);
            SplitPanel.Visibility = Vis(split);
            DiffList.Visibility = Vis(!split);
            if (split)
            {
                var s = new SplitDiff(diff.Lines);
                LeftTitle.Text = "Before" + (diffFile.OldPath == null ? "" : "   " + diffFile.OldPath);
                RightTitle.Text = "After" + (diffFile.OldPath == null ? "" : "   " + diffFile.Path);
                LeftList.Tag = RightList.Tag = s.Width;
                AddHunkButtons(s.Right);
                LeftList.ItemsSource = s.Left;
                RightList.ItemsSource = s.Right;
                DiffList.ItemsSource = null;
            }
            else
            {
                AddHunkButtons(diff.Lines);
                DiffList.ItemsSource = diff.Lines;
                LeftList.ItemsSource = RightList.ItemsSource = null;
            }
            ClearPicks();
            ResetChanges();
            ShowDiffOptions();
            if (!toTop) return;
            foreach (ListBox l in new[] { DiffList, LeftList, RightList })
            {
                ScrollViewer sv = FindScroll(l);
                if (sv != null) { sv.ScrollToTop(); sv.ScrollToLeftEnd(); }
            }
            if (diff.Whole) ScrollToFirstChange();
        }

        async void DiffMode_Click(object sender, RoutedEventArgs e)
        {
            bool whole = WholeFile;
            Settings.SplitDiff = sender == SplitBtn;
            if (WholeFile != whole) await ReloadDiffAsync();
            else if (diff != null) RenderDiff(true);
        }

        /// <summary>Scrolls the other side to the same position.</summary>
        void Split_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (e.VerticalChange == 0 && e.HorizontalChange == 0) return;
            ScrollViewer other = FindScroll(sender == LeftList ? RightList : LeftList);
            if (other == null) return;
            if (other.VerticalOffset != e.VerticalOffset) other.ScrollToVerticalOffset(e.VerticalOffset);
            if (other.HorizontalOffset != e.HorizontalOffset) other.ScrollToHorizontalOffset(e.HorizontalOffset);
        }

        /// <summary>Updates or closes the open working tree diff after the file list is refreshed.</summary>
        void SyncWipDiff()
        {
            if (diffFile == null || diffSha != null) return;
            FileItem f = (diffFile.Staged ? snap.Status.Staged : snap.Status.Unstaged).FirstOrDefault(x => x.Path == diffFile.Path);
            if (f == null) CloseDiff();
            else SelectFile(f.Staged ? StagedList : UnstagedList, f, null);
        }

        void CloseDiff()
        {
            diffFile = null;
            HideFilePanel();
            diff = null;
            images = null;
            CloseConflict();
            ImageView.Show(null, ImageMode.SideBySide);
            ResetFileView();
            DiffList.ItemsSource = LeftList.ItemsSource = RightList.ItemsSource = null;
            updating = true;
            UnstagedList.UnselectAll();
            StagedList.UnselectAll();
            DetailFiles.UnselectAll();
            updating = false;
        }

        void DiffClose_Click(object sender, RoutedEventArgs e) { CloseDiff(); }

        async void FileAction_Click(object sender, RoutedEventArgs e)
        {
            await ToggleStageAsync(FilesFor(((FrameworkElement)sender).DataContext));
        }

        async void Files_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            var d = e.OriginalSource as FrameworkElement;
            var f = d == null ? null : d.DataContext as FileItem;
            if (f != null && !InButton(d)) await ToggleStageAsync(new List<FileItem> { f });
        }

        Task ToggleStageAsync(List<FileItem> files)
        {
            if (busy || !ConfirmMarkers(files)) return Task.FromResult(0);
            return files[0].Staged
                ? GitOp("Unstaging…", Files(files.Count) + " unstaged.", ct => repo.UnstageAsync(files), quiet: true)
                : GitOp("Staging…", Files(files.Count) + " staged.", ct => repo.StageAsync(files), quiet: true);
        }

        async void StageAll_Click(object sender, RoutedEventArgs e)
        {
            if (!ConfirmMarkers(snap.Status.Unstaged)) return;
            await GitOp("Staging…", "All changes staged.", ct => repo.StageAllAsync(), quiet: true);
        }

        async void UnstageAll_Click(object sender, RoutedEventArgs e)
        {
            var all = snap.Status.Staged.ToList();
            await GitOp("Unstaging…", "All files unstaged.", ct => repo.UnstageAsync(all), quiet: true);
        }

        void Summary_TextChanged(object sender, TextChangedEventArgs e) { UpdateButtons(); }

        void CommitBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.Control) return;
            e.Handled = true;
            if (CommitBtn.IsEnabled) Commit_Click(null, null);
        }

        async void Commit_Click(object sender, RoutedEventArgs e)
        {
            string msg = Summary.Text.Trim();
            if (Description.Text.Trim() != "") msg += "\n\n" + Description.Text.Trim().Replace("\r\n", "\n");
            bool amend = Amend.IsChecked == true;
            var entry = new UndoEntry
            {
                Text = (amend ? "amend " : "commit ") + Quoted(Summary.Text.Trim()), Move = UndoMove.Soft,
                Message = amend ? null : new[] { Summary.Text, Description.Text }
            };
            await UndoableOp(entry, "Committing…", null, async ct =>
            {
                if (amend) await repo.AmendAsync(msg); else await repo.CommitAsync(msg);
                Summary.Text = Description.Text = "";
                filledMessage = null;
                Amend.IsChecked = false;
                StatusText.Text = amend ? "Commit amended." : "Commit created.";
            });
        }
    }
}
