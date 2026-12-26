using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Twigline
{
    // The history and blame views of a file. Both belong to the diff panel: the history is a list of versions above it,
    // blame takes the place of the diff.
    public partial class MainWindow
    {
        bool historyOn, blameOn;
        FileItem baseFile;      // the file and version that was open before a version was picked in the history
        string baseSha;
        List<BlameLine> blame;
        CancellationTokenSource historyCancel, blameCancel;

        /// <summary>Whether git knows older versions of the file. New files have no history yet.</summary>
        static bool HasHistory(FileItem f, string sha)
        {
            return f.Code != '?' && f.Sha == null && !f.Path.EndsWith("/") && (sha != null || f.Code != 'A');
        }

        static void Stop(ref CancellationTokenSource c)
        {
            if (c != null) c.Cancel();
            c = null;
        }

        void AddHistoryItems(ItemsControl m, FileItem f, string sha)
        {
            AddItem(m, "File history", () => OpenFileViewAsync(f, sha, false), HasHistory(f, sha));
            AddItem(m, "Blame", () => OpenFileViewAsync(f, sha, true), HasHistory(f, sha));
        }

        async Task OpenFileViewAsync(FileItem f, string sha, bool showBlame)
        {
            ResetFileView();
            blameOn = showBlame;
            await ShowDiffAsync(f, sha);
            if (!showBlame && diffFile == f) await ShowHistoryAsync();
        }

        /// <summary>Back to the plain diff, for example when another file is opened.</summary>
        void ResetFileView()
        {
            historyOn = blameOn = false;
            Stop(ref historyCancel);
            Stop(ref blameCancel);
            blame = null;
            HistoryList.ItemsSource = BlameList.ItemsSource = null;
            UpdateFileView();
        }

        void UpdateFileView()
        {
            HistoryPanel.Visibility = Vis(historyOn);
            BlameList.Visibility = Vis(blameOn);
            ModeBar.Visibility = Vis(!blameOn);
            DiffBody.Visibility = LineModes.Visibility = ChangeBar.Visibility = Vis(!blameOn && images == null);
            ImageBody.Visibility = ImageModes.Visibility = ImageText.Visibility = Vis(!blameOn && images != null);
            HistoryBtn.Background = (Brush)(historyOn ? FindResource("Sel") : Brushes.Transparent);
            BlameBtn.Background = (Brush)(blameOn ? FindResource("Sel") : Brushes.Transparent);
            bool can = diffFile != null && HasHistory(diffFile, diffSha);
            HistoryBtn.IsEnabled = can || historyOn;
            BlameBtn.IsEnabled = can || blameOn;
        }

        // ---------- History ----------

        async void History_Click(object sender, RoutedEventArgs e)
        {
            if (!historyOn) { await ShowHistoryAsync(); return; }
            historyOn = false;
            Stop(ref historyCancel);
            HistoryList.ItemsSource = null;
            UpdateFileView();
            await ShowDiffAsync(baseFile, baseSha);
        }

        async Task ShowHistoryAsync()
        {
            FileItem f = baseFile = diffFile;
            string sha = baseSha = diffSha;
            historyOn = true;
            HistoryTitle.Text = "Loading the history of " + f.Name + "…";
            HistoryList.ItemsSource = null;
            UpdateFileView();
            Stop(ref historyCancel);
            CancellationTokenSource c = historyCancel = new CancellationTokenSource();
            try
            {
                bool stash = snap.Stashes.Any(s => s.Sha == sha);   // a stash is a merge of internal commits; begin at the commit below it
                bool disk = sha == null || sha == DiffRange.WorkingTree;
                string path = (sha == null || stash) && f.Code == 'R' ? f.OldPath : f.Path;
                string start = f.Range != null && f.Code == 'D' ? f.Range.From : disk ? "HEAD" : stash ? sha + "^" : sha;
                List<HistoryRow> rows = await repo.FileHistoryAsync(path, start, c.Token);
                if (c.IsCancellationRequested) return;
                HistoryTitle.Text = "History of " + f.Name + "   •   " + (rows.Count == GitRepo.MaxHistory ? "the newest " : "") + rows.Count + (rows.Count == 1 ? " commit" : " commits");
                updating = true;
                HistoryList.ItemsSource = rows;
                HistoryList.SelectedItem = rows.FirstOrDefault(r => r.Commit.Sha == sha);
                updating = false;
                if (HistoryList.SelectedItem != null) HistoryList.ScrollIntoView(HistoryList.SelectedItem);
            }
            catch (GitException ex)
            {
                if (c.IsCancellationRequested) return;
                historyOn = false;
                UpdateFileView();
                ShowError(ex.Message);
            }
        }

        async void HistoryList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var r = HistoryList.SelectedItem as HistoryRow;
            if (updating || r == null) return;
            await ShowDiffAsync(r.File, r.Commit.Sha);
        }

        void HistoryList_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            var r = Context<HistoryRow>(e.OriginalSource);
            if (r != null) GoToCommitOrTell(r.Commit.Sha);
        }

        void HistoryList_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var r = Context<HistoryRow>(e.OriginalSource);
            ContextMenu m = HistoryList.ContextMenu;
            m.Items.Clear();
            if (r == null) { e.Handled = true; return; }
            AddItem(m, "Compare with working tree", () => ShowDiffAsync(VersusDisk(r), DiffRange.WorkingTree), System.IO.File.Exists(repo.FullPath(baseFile.Path)));
            AddLine(m);
            AddItem(m, "Show commit in graph", () => GoToCommitOrTell(r.Commit.Sha));
            AddItem(m, "Copy commit SHA", () => Copy(r.Commit.Sha));
        }

        FileItem VersusDisk(HistoryRow r)
        {
            bool renamed = r.File.Path != baseFile.Path;
            return new FileItem
            {
                Path = baseFile.Path, OldPath = renamed ? r.File.Path : null, Code = renamed ? 'R' : 'M',
                Range = new DiffRange { From = r.Commit.Sha, To = DiffRange.WorkingTree }
            };
        }

        void GoToCommitOrTell(string sha)
        {
            if (snap.Rows.Any(x => x.Sha == sha)) GoToCommit(sha);
            else TellMissing(sha);
        }

        // ---------- Blame ----------

        async void Blame_Click(object sender, RoutedEventArgs e)
        {
            blameOn = !blameOn;
            Stop(ref blameCancel);
            blame = null;
            diff = null;   // both views are built again
            await ShowDiffAsync(diffFile, diffSha);
        }

        /// <summary>Returns an error text or null.</summary>
        async Task<string> ShowBlameAsync(FileItem f, string sha, bool same)
        {
            Stop(ref blameCancel);
            CancellationTokenSource c = blameCancel = new CancellationTokenSource();
            diff = null;
            images = null;
            DiffList.ItemsSource = LeftList.ItemsSource = RightList.ItemsSource = null;
            ClearPicks();
            if (!same) { blame = null; BlameList.ItemsSource = null; }
            bool disk = sha == null || sha == DiffRange.WorkingTree;
            DiffTitle.Text = f.Tip + (disk ? "" : "   @ " + sha.Substring(0, 7));
            DiffPanel.Visibility = Visibility.Visible;
            UpdateFileView();
            try
            {
                // A deleted file is shown as it was before
                string rev = f.Code != 'D' ? disk ? null : sha : f.Range != null ? f.Range.From : disk ? "HEAD" : sha + "^";
                List<BlameLine> b = await repo.BlameAsync(f.Path, rev, c.Token);
                if (c.IsCancellationRequested) return null;
                if (blame != null && blame.Select(l => l.Commit.Sha + l.Text).SequenceEqual(b.Select(l => l.Commit.Sha + l.Text))) return null;   // keep the scroll position
                BlameList.ItemsSource = blame = b;
                ScrollViewer sv = FindScroll(BlameList);
                if (sv != null && !same) { sv.ScrollToTop(); sv.ScrollToLeftEnd(); }
                return null;
            }
            catch (GitException ex) { return c.IsCancellationRequested ? null : ex.Message; }
        }

        async Task ShowChangeAsync(BlameCommit c)
        {
            blameOn = false;
            bool renamed = c.BeforePath != null && c.BeforePath != c.Path;
            await ShowDiffAsync(new FileItem { Path = c.Path, OldPath = renamed ? c.BeforePath : null, Code = renamed ? 'R' : c.BeforePath == null ? 'A' : 'M' }, c.Sha);
        }

        async void Blame_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            var l = Context<BlameLine>(e.OriginalSource);
            if (l != null && !l.Commit.IsLocal && l.Commit.Path != null) await ShowChangeAsync(l.Commit);
        }

        void Blame_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var l = Context<BlameLine>(e.OriginalSource);
            ContextMenu m = BlameList.ContextMenu;
            m.Items.Clear();
            if (l == null) { e.Handled = true; return; }
            BlameCommit c = l.Commit;
            AddItem(m, "Show this change", () => ShowChangeAsync(c), !c.IsLocal && c.Path != null);
            AddItem(m, "Blame the version before this change", () => ShowDiffAsync(new FileItem { Path = c.BeforePath, Code = 'M' }, c.BeforeSha), c.BeforeSha != null);
            AddLine(m);
            AddItem(m, "Show commit in graph", () => GoToCommitOrTell(c.Sha), !c.IsLocal);
            AddItem(m, "Copy commit SHA", () => Copy(c.Sha), !c.IsLocal);
        }
    }
}
