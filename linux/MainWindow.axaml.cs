using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace Twigline
{
    /// <summary>The window of the Linux demo. It only reads from the repository.</summary>
    public partial class MainWindow : Window
    {
        readonly RepoStore store = new RepoStore();
        readonly Sidebar sidebar = new Sidebar();
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        GitRepo repo;
        Snapshot snap;
        bool updating, loading;
        int detailRun, diffRun;

        public MainWindow() : this(null) { }

        public MainWindow(string startPath)
        {
            InitializeComponent();
            VersionText.Text = typeof(MainWindow).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion;
            string first = !string.IsNullOrEmpty(startPath) ? startPath : store.Last;
            if (first != "") Opened += async (s, e) => await OpenAsync(first);
            timer.Tick += async (s, e) => { if (IsActive) await ReloadAsync(false); };
            timer.Start();
        }

        public async Task OpenAsync(string folder)
        {
            try
            {
                GitRepo r = await GitRepo.OpenAsync(folder);
                repo = r;
                snap = null;
                await ReloadAsync(true);
                store.Add(r.Root);
                store.Last = r.Root;
                store.Save();
            }
            catch (GitException ex) { Say(ex.Message, true); }
        }

        async Task ReloadAsync(bool force)
        {
            GitRepo r = repo;
            if (r == null || loading) return;
            loading = true;
            try
            {
                Snapshot s = await r.LoadAsync(force || snap == null ? null : snap.Signature);
                if (r == repo) Apply(s);
            }
            catch (GitException ex) { Say(ex.Message, true); }
            finally { loading = false; }
        }

        void Apply(Snapshot s)
        {
            Snapshot old = snap;
            bool newRows = s.Rows != null, newStatus = old == null || old.Status.Raw != s.Status.Raw || old.Status.Stamp != s.Status.Stamp;
            if (!newRows) { s.Rows = old.Rows; s.LaneCount = old.LaneCount; s.Truncated = old.Truncated; }
            snap = s;
            int changed = s.Status.Staged.Concat(s.Status.Unstaged).Select(f => f.Path).Distinct().Count();
            s.Rows[0].Subject = changed == 0 ? "// WIP – no changes" : "// WIP – " + changed + (changed == 1 ? " file changed" : " files changed");
            RepoName.Text = repo.Name;
            BranchName.Text = (s.Status.Branch ?? "detached HEAD") + (s.Status.Upstream == null ? "" : "  →  " + s.Status.Upstream);
            Title = repo.Name + " – Twigline";
            Welcome.IsVisible = false;
            if (newRows)
            {
                var sel = Commits.SelectedItem as CommitRow;
                double width = GraphCell.Pad * 2 + (Math.Min(s.LaneCount, 12) - 1) * GraphCell.LaneW;
                GraphPanel.Tag = Math.Max(60, width);
                HeaderGrid.ColumnDefinitions[1].Width = new GridLength(Math.Max(60, width));
                Fill(s.Rows, sel == null ? "" : sel.Sha);
                Side.ItemsSource = sidebar.Build(repo, s);
                Say(repo.Root + "   •   " + (s.Rows.Count - 1) + (s.Truncated ? "+ commits (showing the newest)" : " commits"), false);
            }
            if (newRows || (newStatus && ((CommitRow)Commits.SelectedItem).IsWip)) ShowDetails();
        }

        void Fill(List<CommitRow> rows, string sha)
        {
            updating = true;
            Commits.ItemsSource = null;
            Commits.ItemsSource = rows;
            Commits.SelectedItem = rows.FirstOrDefault(r => r.Sha == sha) ?? rows[0];
            updating = false;
        }

        void Say(string text, bool error)
        {
            StatusText.Text = text.Replace("\n", "  ");
            StatusText.Classes.Set("error", error);
        }

        void Commits_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (!updating && Commits.SelectedItem != null) ShowDetails(); }

        async void ShowDetails()
        {
            var row = (CommitRow)Commits.SelectedItem;
            GitRepo r = repo;
            int run = ++detailRun;
            DetailPanel.IsVisible = true;
            DetailInfo.IsVisible = !row.IsWip;
            StagedHead.IsVisible = Staged.IsVisible = row.IsWip;
            Grid.SetRowSpan(Files, row.IsWip ? 1 : 3);
            try
            {
                if (row.IsWip)
                {
                    RepoStatus st = snap.Status;
                    FilesTitle.Text = "Unstaged Files (" + st.Unstaged.Count + ")";
                    StagedTitle.Text = "Staged Files (" + st.Staged.Count + ")";
                    ShowFiles(st.Unstaged, st.Staged);
                    await r.CountLinesAsync(st.Unstaged.Concat(st.Staged).ToList(), null, CancellationToken.None);
                    return;
                }
                DetailMessage.Text = row.Subject;
                DetailAuthor.Text = row.Stash != null ? "Stash by " + row.Author : row.Author + " <" + row.Email + ">";
                DetailDate.Text = row.Date.ToString("d MMMM yyyy HH:mm");
                DetailSha.Text = "commit " + row.Sha + (row.Parents.Length == 0 ? "" : "\nparent " + string.Join(", ", row.Parents.Select(p => p.Substring(0, 7))));
                FilesTitle.Text = "Changed files";
                ShowFiles(null, null);
                string message = await r.CommitMessageAsync(row.Sha);
                List<FileItem> files = row.Stash != null ? await r.StashFilesAsync(row.Stash) : await r.CommitFilesAsync(row.Sha);
                if (run != detailRun) return;
                DetailMessage.Text = message;
                FilesTitle.Text = "Changed files (" + files.Count + ")";
                ShowFiles(files, null);
                await r.CountLinesAsync(files, row.Sha, CancellationToken.None);
            }
            catch (GitException ex) { Say(ex.Message, true); }
        }

        void ShowFiles(List<FileItem> files, List<FileItem> staged)
        {
            updating = true;
            Files.ItemsSource = files;
            Staged.ItemsSource = staged;
            updating = false;
        }

        async void Files_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var list = (ListBox)sender;
            var f = list.SelectedItem as FileItem;
            var row = Commits.SelectedItem as CommitRow;
            if (updating || f == null || row == null) return;
            updating = true;
            (list == Files ? Staged : Files).SelectedItem = null;
            updating = false;
            int run = ++diffRun;
            try
            {
                string sha = row.IsWip ? null : f.Sha ?? row.Sha;
                FileDiff d = await repo.DiffAsync(f, sha);
                await repo.ColorAsync(d, f, sha);
                if (run != diffRun) return;
                DiffTitle.Text = f.Path + (row.IsWip ? f.Staged ? "   (staged)" : "   (unstaged)" : "   (" + row.ShortSha + ")");
                DiffList.ItemsSource = d.Lines;
                DiffPanel.IsVisible = true;
            }
            catch (GitException ex) { Say(ex.Message, true); }
        }

        void CloseDiff()
        {
            diffRun++;
            DiffPanel.IsVisible = false;
            Files.SelectedItem = Staged.SelectedItem = null;
        }

        void DiffClose_Click(object sender, RoutedEventArgs e) { CloseDiff(); }

        async void Refresh_Click(object sender, RoutedEventArgs e) { await ReloadAsync(true); }

        /// <summary>The rows hold brushes of one theme, so they are shown again.</summary>
        void Theme_Click(object sender, RoutedEventArgs e)
        {
            Twigline.Theme.Set(!Twigline.Theme.Light);
            Settings.LightTheme = Twigline.Theme.Light;
            if (snap == null) return;
            CloseDiff();
            Fill(snap.Rows, ((CommitRow)Commits.SelectedItem).Sha);
            Side.ItemsSource = sidebar.Build(repo, snap);
            ShowDetails();
        }

        async void Open_Click(object sender, RoutedEventArgs e)
        {
            IReadOnlyList<IStorageFolder> picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Open repository" });
            string path = picked.Count == 0 ? null : picked[0].TryGetLocalPath();
            if (path != null) await OpenAsync(path);
        }

        void Side_Tapped(object sender, TappedEventArgs e)
        {
            var n = Side.SelectedItem as SideNode;
            if (n == null || !n.CanToggle) return;
            sidebar.Toggle(n);
            Side.ItemsSource = sidebar.Build(repo, snap);
        }

        /// <summary>Shows the commit of a branch, tag or stash in the graph.</summary>
        void Side_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var n = Side.SelectedItem as SideNode;
            string sha = n == null ? null : n.Ref != null ? n.Ref.Sha : n.Stash != null ? n.Stash.Sha : null;
            CommitRow row = sha == null ? null : snap.Rows.FirstOrDefault(r => r.Sha == sha);
            if (row == null) return;
            CloseDiff();
            Commits.SelectedItem = row;
            Commits.ScrollIntoView(row);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Escape && DiffPanel.IsVisible) { CloseDiff(); e.Handled = true; }
            if (e.Key == Key.F5) { Refresh_Click(null, null); e.Handled = true; }
            base.OnKeyDown(e);
        }
    }
}
