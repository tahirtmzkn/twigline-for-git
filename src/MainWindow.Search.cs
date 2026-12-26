using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Twigline
{
    // Searching the commit graph. All commits stay visible; those that do not match are dimmed.
    public partial class MainWindow
    {
        readonly DispatcherTimer searchDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        List<CommitRow> hits = new List<CommitRow>();
        bool jumpLater;   // something was typed while the messages were still loading

        bool SearchOpen { get { return SearchBar.Visibility == Visibility.Visible; } }

        void Search_Click(object sender, RoutedEventArgs e) { if (SearchOpen) CloseSearch(); else OpenSearch(); }
        void SearchClose_Click(object sender, RoutedEventArgs e) { CloseSearch(); }
        void SearchPrev_Click(object sender, RoutedEventArgs e) { StepSearch(-1); }
        void SearchNext_Click(object sender, RoutedEventArgs e) { StepSearch(1); }

        void OpenSearch()
        {
            CloseDiff();
            SearchBar.Visibility = Visibility.Visible;
            SearchBox.Focus();
            SearchBox.SelectAll();
            RefreshSearch();
        }

        void CloseSearch()
        {
            if (!SearchOpen) return;
            SearchBar.Visibility = Visibility.Collapsed;
            searchDelay.Stop();
            hits.Clear();
            if (snap != null) foreach (CommitRow r in snap.Rows) r.Faded = false;
        }

        /// <summary>Handles the search keys; returns false for any other key.</summary>
        bool SearchKey(Key key)
        {
            if (!SearchOpen) return false;
            bool back = Keyboard.Modifiers == ModifierKeys.Shift;
            if (key == Key.Escape) CloseSearch();
            else if (key == Key.F3 || (key == Key.Enter && SearchBox.IsKeyboardFocused)) StepSearch(back ? -1 : 1);
            else return false;
            return true;
        }

        void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            searchDelay.Stop();
            searchDelay.Start();
        }

        /// <summary>Called when the search opens and when the graph was reloaded while it is open.</summary>
        async void RefreshSearch()
        {
            if (!SearchOpen) return;
            Snapshot s = snap;
            if (s.Rows.Any(r => r.SearchText == null))
            {
                try
                {
                    Dictionary<string, string> messages = await repo.MessagesAsync();
                    await Task.Run(() =>
                    {
                        foreach (CommitRow r in s.Rows)
                        {
                            string full;
                            messages.TryGetValue(r.Sha, out full);
                            r.SearchText = Fold(string.Join("\n", new[] { full ?? r.Subject, r.Author, r.Email }.Concat(r.Refs.Select(x => x.Name))));
                        }
                    });
                }
                catch (GitException ex) { ShowError(ex.Message); return; }
                if (snap.Rows != s.Rows || !SearchOpen) return;   // a newer load does its own search
            }
            RunSearch(jumpLater || searchDelay.IsEnabled);   // this also handles text that was just typed
        }

        /// <param name="jump">Go to the nearest match below the selected commit.</param>
        void RunSearch(bool jump)
        {
            searchDelay.Stop();
            if (!SearchOpen) return;
            bool loading = snap.Rows.Any(r => r.SearchText == null);
            jumpLater = loading && jump;
            if (loading) return;   // RefreshSearch comes back here
            string[] words = Fold(SearchBox.Text).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            hits = words.Length == 0 ? new List<CommitRow>() : snap.Rows.Where(r => !r.IsWip && words.All(w => Matches(r, w))).ToList();
            var found = new HashSet<CommitRow>(hits);
            foreach (CommitRow r in snap.Rows) r.Faded = words.Length > 0 && !r.IsWip && !found.Contains(r);
            if (jump && hits.Count > 0 && !found.Contains(Commits.SelectedItem as CommitRow)) StepSearch(1);
            ShowSearchCount();
        }

        static bool Matches(CommitRow r, string word)
        {
            return r.SearchText.Contains(word) || (word.Length >= 4 && r.Sha.StartsWith(word, StringComparison.Ordinal));
        }

        void StepSearch(int step)
        {
            if (searchDelay.IsEnabled) { RunSearch(true); return; }
            if (hits.Count == 0) return;
            var current = Commits.SelectedItem as CommitRow;
            int i = hits.IndexOf(current);
            if (i < 0)
            {
                // Continue from the selected commit, which is not a match itself
                int row = snap.Rows.IndexOf(current);
                int below = hits.FindIndex(h => snap.Rows.IndexOf(h) > row);
                i = step > 0 ? (below < 0 ? 0 : below) : (below <= 0 ? hits.Count : below) - 1;
            }
            else i = (i + step + hits.Count) % hits.Count;
            CloseDiff();
            Commits.SelectedItem = hits[i];
            Commits.ScrollIntoView(hits[i]);
        }

        void ShowSearchCount()
        {
            if (!SearchOpen) return;
            int i = hits.IndexOf(Commits.SelectedItem as CommitRow);
            SearchCount.Text = SearchBox.Text.Trim() == "" ? "" : hits.Count == 0 ? "No matches" : i < 0 ? hits.Count + " found" : (i + 1) + " of " + hits.Count;
            SearchCount.ToolTip = repo.Solo.Count > 0 ? "Only the commits shown by solo are searched" : snap.Truncated ? "Only the newest " + GitRepo.MaxCommits + " commits are searched" : null;
            SearchPrevBtn.IsEnabled = SearchNextBtn.IsEnabled = hits.Count > 0;
        }

        /// <summary>Lower case without accents, so that a search does not depend on the language of the computer or the keyboard.</summary>
        static string Fold(string s)
        {
            if (s.All(c => c < 128)) return s.ToLowerInvariant();
            var sb = new StringBuilder(s.Length);
            foreach (char c in s.Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c == '\u0131' ? 'i' : char.ToLowerInvariant(c));   // dotless i
            return sb.ToString();
        }
    }
}
