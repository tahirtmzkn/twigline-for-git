using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Twigline
{
    /// <summary>Two rows of the graph that are compared. The WIP row stands for the files on disk.</summary>
    public class Comparison
    {
        public CommitRow From, To;
        public string FromName, ToName;   // the branch or tag it was started from; null: take the label of the row
        public bool SinceBase;            // compare with the commit where the two split instead of From itself
        public DiffRange Range;           // what the file list shows; null while it is loaded for the first time
    }

    // Comparing two versions. One of them is the selected row of the graph, the other one is marked.
    public partial class MainWindow
    {
        Comparison compare;
        int compareRun;

        CommitRow RowOf(string sha) { return snap.Rows.FirstOrDefault(r => !r.IsWip && r.Sha == sha); }

        /// <summary>The version a file in the right panel belongs to.</summary>
        string ShaOf(FileItem f) { return f.Range != null ? f.Range.To : f.Sha ?? detailSha; }

        void AddCompareItems(ItemsControl m, GitRef r)
        {
            CommitRow row = RowOf(r.Sha), head = snap.Rows.FirstOrDefault(x => x.IsHead);
            string cur = Current ?? "HEAD";
            AddLine(m);
            if (!r.IsHead) AddItem(m, "Compare with " + cur, () => CompareAsync(head, row, true, cur, r.Name), row != null && head != null && row != head);
            AddItem(m, "Compare with working tree", () => CompareAsync(row, snap.Rows[0], false, r.Name), row != null);
        }

        void AddCompareItems(ItemsControl m, CommitRow row)
        {
            CommitRow head = snap.Rows.FirstOrDefault(x => x.IsHead);
            if (!row.IsHead) AddItem(m, "Compare with " + (Current ?? "HEAD"), () => CompareByAgeAsync(row, head), head != null);
            AddItem(m, "Compare with working tree", () => CompareAsync(row, snap.Rows[0], false));
        }

        // Ctrl+click compares the selected row with another one. Clicking one of the two rows goes back to a single commit.
        async void Commits_MouseDown(object sender, MouseButtonEventArgs e)
        {
            var row = Context<CommitRow>(e.OriginalSource);
            if (row == null) return;
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
                await CtrlClickAsync(row);
            }
            else if (compare != null && row == Commits.SelectedItem) StopCompare();
        }

        async Task CtrlClickAsync(CommitRow row)
        {
            var sel = Commits.SelectedItem as CommitRow;
            if (compare != null && (row == compare.From || row == compare.To)) StopCompare();
            else if (sel == null || sel == row) Commits.SelectedItem = row;
            else await CompareByAgeAsync(sel, row);
        }

        /// <summary>From the lower row of the graph to the upper one.</summary>
        Task CompareByAgeAsync(CommitRow a, CommitRow b)
        {
            bool newer = snap.Rows.IndexOf(a) < snap.Rows.IndexOf(b);
            return CompareAsync(newer ? b : a, newer ? a : b, false);
        }

        async Task CompareAsync(CommitRow from, CommitRow to, bool sinceBase, string fromName = null, string toName = null)
        {
            CloseDiff();
            EndCompare();
            compare = new Comparison { From = from, To = to, SinceBase = sinceBase, FromName = fromName, ToName = toName };
            updating = true;
            if (Commits.SelectedItem != from && Commits.SelectedItem != to) Commits.SelectedItem = to;
            updating = false;
            Commits.ScrollIntoView(Commits.SelectedItem);
            ShowSearchCount();
            DetailFiles.ItemsSource = null;
            DetailFilesTitle.Text = "Changed files";
            CompareRelation.Text = "";
            CompareSince.Visibility = Visibility.Collapsed;
            await LoadCompareAsync();
        }

        /// <summary>Forgets the comparison without showing anything else.</summary>
        void EndCompare()
        {
            if (compare == null) return;
            compare.From.Compared = compare.To.Compared = false;
            compare = null;
            compareRun++;
            detailSha = null;   // load the details of the commit again
        }

        void StopCompare()
        {
            CloseDiff();
            EndCompare();
            ShowSelectedCommit();
        }

        /// <summary>Finds the two versions again after the graph was reloaded; ends the comparison if one is gone.</summary>
        void RestoreCompare()
        {
            if (compare == null) return;
            CommitRow from = RowOf(compare.From.Sha), to = compare.To.IsWip ? snap.Rows[0] : RowOf(compare.To.Sha);
            if (from == null || to == null)
            {
                if (diffFile != null && diffFile.Range != null) CloseDiff();
                EndCompare();
                return;
            }
            compare.From = from;
            compare.To = to;
        }

        static string NameOf(CommitRow r, string name)
        {
            if (r.IsWip) return "Working tree";
            name = name ?? (r.MainLabel == null ? null : r.MainLabel.Text);
            return (name == null ? "" : name + "   ") + r.ShortSha;
        }

        /// <summary>Shows the comparison, or refreshes it.</summary>
        async Task LoadCompareAsync()
        {
            Comparison c = compare;
            int run = ++compareRun;
            c.From.Compared = c.From != Commits.SelectedItem;
            c.To.Compared = c.To != Commits.SelectedItem;
            WipPanel.Visibility = DetailInfo.Visibility = Visibility.Collapsed;
            DetailPanel.Visibility = CompareInfo.Visibility = Visibility.Visible;
            detailSha = null;
            CompareFrom.Text = NameOf(c.From, c.FromName);
            CompareFromText.Text = c.From.Subject;
            CompareTo.Text = NameOf(c.To, c.ToName);
            CompareToText.Text = c.To.IsWip ? "The files on disk, committed or not" : c.To.Subject;
            CompareSwap.IsEnabled = !c.To.IsWip;
            try
            {
                string to = c.To.IsWip ? "HEAD" : c.To.Sha;
                Relation rel = await repo.RelationAsync(c.From.Sha, to);
                if (run != compareRun) return;
                bool split = rel.Base != null && rel.OnlyInFrom > 0 && rel.OnlyInTo + (c.To.IsWip ? 1 : 0) > 0;
                var range = new DiffRange { From = split && c.SinceBase ? rel.Base : c.From.Sha, To = c.To.IsWip ? DiffRange.WorkingTree : c.To.Sha };
                List<FileItem> files = await repo.CompareFilesAsync(range);
                if (run != compareRun) return;
                if (c.To.IsWip)
                    files.AddRange(snap.Status.Unstaged.Where(f => f.Code == '?').Select(f => new FileItem { Path = f.Path, Code = '?', Range = range }));

                CompareRelation.Text = rel.Base == null ? "These versions have no history in common."
                    : "Only in From: " + CommitCount(rel.OnlyInFrom) + "\nOnly in To: " + CommitCount(rel.OnlyInTo) + (c.To.IsWip ? " and uncommitted changes" : "");
                CompareSince.Visibility = Vis(split);
                CompareSince.IsChecked = c.SinceBase;
                ShowCompareFiles(files, range);
            }
            catch (GitException ex) { if (run == compareRun) ShowError(ex.Message); }
        }

        // Called while the graph is refreshed, which does not wait for it
        async void RefreshCompare() { await LoadCompareAsync(); }

        static string CommitCount(int n) { return n + (n == 1 ? " commit" : " commits"); }

        async void ShowCompareFiles(List<FileItem> files, DiffRange range)
        {
            var old = DetailFiles.ItemsSource as List<FileItem>;
            bool same = old != null && DiffRange.Same(range, compare.Range) && old.Select(f => f.Code + f.Tip).SequenceEqual(files.Select(f => f.Code + f.Tip));
            FileItem open = diffFile != null && diffFile.Range != null && !historyOn ? diffFile : null;
            compare.Range = range;
            DetailFilesTitle.Text = files.Count == 0 ? "No differences" : "Changed files (" + files.Count + ")";
            if (!same)
            {
                updating = true;
                DetailFiles.ItemsSource = files;
                updating = false;
            }
            if (open == null) return;
            if (same) { if (range.ToDisk) await ShowDiffAsync(open, diffSha); return; }
            FileItem now = files.FirstOrDefault(f => f.Path == open.Path);
            if (now == null) CloseDiff();
            else DetailFiles.SelectedItem = now;   // the selection event loads the diff
        }

        async void CompareSwap_Click(object sender, RoutedEventArgs e)
        {
            Comparison c = compare;
            CommitRow r = c.From; c.From = c.To; c.To = r;
            string n = c.FromName; c.FromName = c.ToName; c.ToName = n;
            await LoadCompareAsync();
        }

        async void CompareSince_Click(object sender, RoutedEventArgs e)
        {
            compare.SinceBase = CompareSince.IsChecked == true;
            await LoadCompareAsync();
        }

        void CompareClose_Click(object sender, RoutedEventArgs e) { StopCompare(); }
    }
}
