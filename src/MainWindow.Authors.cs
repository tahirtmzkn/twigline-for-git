using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Twigline
{
    /// <summary>A line in the list of the author filter.</summary>
    public class AuthorItem : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        public string Key, Folded;
        public int Commits;
        public string Name { get; set; }
        public string Email { get; set; }
        public ImageSource Avatar { get; set; }
        public double AvatarWidth { get; set; }
        public string Count { get { return Commits.ToString("N0"); } }

        bool on;
        public bool On
        {
            get { return on; }
            set
            {
                on = value;
                var h = PropertyChanged;
                if (h != null) h(this, new PropertyChangedEventArgs("TickOpacity"));
            }
        }
        public double TickOpacity { get { return on ? 1 : 0; } }
    }

    /// <summary>The filter in the author column. All commits stay visible; those of the other authors are dimmed.</summary>
    public partial class MainWindow
    {
        const double AuthorsWidth = 400, AuthorsEdge = 8;

        /// <summary>The chosen authors, by repository.</summary>
        readonly Dictionary<string, HashSet<string>> authorFilters = new Dictionary<string, HashSet<string>>(Paths.Comparer);

        /// <summary>The chosen authors with commits in the graph; empty: no filter.</summary>
        HashSet<string> shownAuthors = new HashSet<string>();
        List<AuthorItem> authors = new List<AuthorItem>();

        bool AuthorsOpen { get { return AuthorsLayer.Visibility == Visibility.Visible; } }

        void Authors_Click(object sender, RoutedEventArgs e) { if (AuthorsOpen) CloseAuthors(); else OpenAuthors(); }
        void AuthorsClear_Click(object sender, RoutedEventArgs e) { ClearAuthors(); AuthorsBox.Focus(); }
        void AuthorsBox_TextChanged(object sender, TextChangedEventArgs e) { ListAuthors(); }
        void AuthorsList_MouseUp(object sender, MouseButtonEventArgs e) { ToggleAuthor(Context<AuthorItem>(e.OriginalSource)); }

        /// <summary>The rest of the window stays usable while the list of authors or notifications is open; a click there also closes the list.</summary>
        void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (!AuthorsOpen && !NoticesOpen) return;
            for (DependencyObject d = VisualOf(e.OriginalSource); d is Visual; d = VisualTreeHelper.GetParent(d))
                if (AuthorsOpen ? d == AuthorsCard || d == AuthorsBtn : d == NoticesCard || d == BellBtn) return;
            if (AuthorsOpen) CloseAuthors(); else CloseNotices();
        }

        /// <summary>One person can have commits under several names, so the email decides.</summary>
        static string AuthorOf(CommitRow r) { return (string.IsNullOrEmpty(r.Email) ? r.Author : r.Email).ToLowerInvariant(); }

        bool ByShownAuthor(CommitRow r) { return shownAuthors.Count == 0 || shownAuthors.Contains(AuthorOf(r)); }

        void OpenAuthors()
        {
            if (snap == null) return;
            CloseDiff();
            CloseNotices();
            HideLabels();
            UpdateLayout();
            Button at = ColumnOf(AuthorKey).Visible ? AuthorsBtn : ColumnsBtn;
            AuthorsLayer.Visibility = Visibility.Visible;
            Motion.Pop(AuthorsCard);
            UpdateLayout();
            Point corner = at.TranslatePoint(new Point(at.ActualWidth, at.ActualHeight), AuthorsLayer);
            double left = Math.Max(AuthorsEdge, Math.Min(corner.X, AuthorsLayer.ActualWidth - AuthorsEdge) - AuthorsWidth);
            AuthorsCard.Width = AuthorsWidth;
            AuthorsCard.Margin = new Thickness(left, corner.Y + 4, 0, AuthorsEdge);
            AuthorsBox.Text = "";
            FillAuthors();
            AuthorsBox.Focus();
        }

        void CloseAuthors()
        {
            AuthorsLayer.Visibility = Visibility.Collapsed;
            AuthorsList.ItemsSource = null;
            authors.Clear();
            Commits.Focus();
        }

        /// <summary>Handles the keys of the open list; returns false for keys that belong to its text box.</summary>
        bool AuthorsKey(Key key)
        {
            if (key == Key.Escape) CloseAuthors();
            else if (key == Key.Down) StepAuthor(1);
            else if (key == Key.Up) StepAuthor(-1);
            else if (key == Key.Enter)
            {
                ToggleAuthor(AuthorsList.SelectedItem as AuthorItem);
                AuthorsBox.SelectAll();
            }
            else if (key != Key.Tab) return false;
            return true;
        }

        void StepAuthor(int step)
        {
            int n = AuthorsList.Items.Count;
            if (n == 0) return;
            AuthorsList.SelectedIndex = AuthorsList.SelectedIndex < 0 && step < 0 ? n - 1 : (AuthorsList.SelectedIndex + step + n) % n;
            AuthorsList.ScrollIntoView(AuthorsList.SelectedItem);
        }

        /// <summary>The chosen authors come first.</summary>
        void FillAuthors()
        {
            authors = snap.Rows.Where(r => !r.IsWip && r.Stash == null).GroupBy(AuthorOf).Select(g => new AuthorItem
            {
                Key = g.Key,
                Name = g.First().Author,
                Email = g.First().Email,
                Commits = g.Count(),
                Avatar = g.First().Avatar,
                AvatarWidth = HAvatar.Width,
                Folded = Fold(string.Join("\n", g.Select(r => r.Author).Distinct().Concat(new[] { g.Key }))),
                On = shownAuthors.Contains(g.Key)
            }).OrderBy(a => a.On ? 0 : 1).ThenBy(a => a.Folded, StringComparer.Ordinal).ToList();
            ListAuthors();
        }

        void ListAuthors()
        {
            string[] words = Fold(AuthorsBox.Text).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            List<AuthorItem> found = authors.Where(a => words.All(w => a.Folded.Contains(w))).ToList();
            AuthorsList.ItemsSource = found;
            AuthorsList.SelectedItem = words.Length == 0 ? null : found.FirstOrDefault();
            if (found.Count > 0) AuthorsList.ScrollIntoView(found[0]);
            AuthorsHint.Visibility = Vis(AuthorsBox.Text == "");
            AuthorsEmpty.Visibility = Vis(found.Count == 0);
            ShowAuthorCount();
        }

        void ToggleAuthor(AuthorItem a)
        {
            if (a == null) return;
            HashSet<string> chosen;
            if (!authorFilters.TryGetValue(repo.Root, out chosen)) authorFilters[repo.Root] = chosen = new HashSet<string>();
            a.On = !a.On;
            if (a.On) chosen.Add(a.Key); else chosen.Remove(a.Key);
            AuthorsChanged();
        }

        void ClearAuthors()
        {
            authorFilters.Remove(repo.Root);
            foreach (AuthorItem a in authors) a.On = false;
            AuthorsChanged();
        }

        void AuthorsChanged()
        {
            ApplyAuthors();
            if (!jumpLater) RunSearch(false);
            ShowAuthorCount();
        }

        /// <summary>Called when the chosen authors change and when the graph has new rows.</summary>
        void ApplyAuthors()
        {
            HashSet<string> chosen;
            shownAuthors = new HashSet<string>();
            if (authorFilters.TryGetValue(repo.Root, out chosen)) shownAuthors.UnionWith(snap.Rows.Where(r => !r.IsWip).Select(AuthorOf).Where(chosen.Contains));
            bool on = shownAuthors.Count > 0;
            MarkOn(AuthorsBtn, on);
            AuthorsOnIcon.Visibility = Vis(on);
            AuthorsOffIcon.Visibility = Vis(!on);
            AuthorsBtn.ToolTip = !on ? "Filter by author"
                : "Filtered by author: " + string.Join(", ", snap.Rows.Where(r => !r.IsWip && shownAuthors.Contains(AuthorOf(r))).GroupBy(AuthorOf).Select(g => g.First().Author));
            FadeRows();
        }

        void ShowAuthorCount()
        {
            int n = shownAuthors.Count, commits = authors.Where(a => a.On).Sum(a => a.Commits);
            AuthorsText.Text = n == 0 ? "Choose the authors whose commits stand out"
                : n + (n == 1 ? " author, " : " authors, ") + commits.ToString("N0") + (commits == 1 ? " commit" : " commits");
            AuthorsClearBtn.IsEnabled = n > 0;
        }

        /// <summary>Dims the commits that do not fit the search or the author filter.</summary>
        void FadeRows()
        {
            foreach (CommitRow r in snap.Rows) r.Faded = !r.IsWip && ((found != null && !found.Contains(r)) || !ByShownAuthor(r));
        }
    }
}
