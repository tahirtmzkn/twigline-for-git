using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Twigline
{
    /// <summary>A line of the command palette.</summary>
    public class PaletteItem
    {
        public string Glyph { get; set; }
        public string Text { get; set; }
        /// <summary>The shortcut or the folder, shown on the right.</summary>
        public string Hint { get; set; }
        /// <summary>Listed only after something was typed.</summary>
        public bool OnSearch;
        public Func<bool> Can;
        public Func<Task> Run;
        public string Folded;

        public bool Enabled { get { return Can == null || Can(); } }
        public double Opacity { get { return Enabled ? 1 : 0.4; } }

        /// <summary>0 if the text starts with the search, 1 if every word is the start of a word in the text, 2 if every word is somewhere in it, otherwise -1.</summary>
        public int Rank(string search, string[] words)
        {
            if (Folded.StartsWith(search, StringComparison.Ordinal)) return 0;
            if (!words.All(w => Folded.Contains(w))) return -1;
            return words.All(AtWordStart) ? 1 : 2;
        }

        bool AtWordStart(string word)
        {
            for (int i = Folded.IndexOf(word, StringComparison.Ordinal); i >= 0; i = Folded.IndexOf(word, i + 1, StringComparison.Ordinal))
                if (i == 0 || !char.IsLetterOrDigit(Folded[i - 1])) return true;
            return false;
        }
    }

    /// <summary>The command palette (Ctrl+P): finds commands, branches, tags and repositories by typing.</summary>
    public partial class MainWindow
    {
        List<PaletteItem> paletteItems = new List<PaletteItem>();
        IInputElement beforePalette;

        bool PaletteOpen { get { return PaletteLayer.Visibility == Visibility.Visible; } }

        void Palette_Click(object sender, RoutedEventArgs e) { OpenPalette(); }
        void PaletteBox_TextChanged(object sender, TextChangedEventArgs e) { FilterPalette(); }
        void PaletteLayer_MouseDown(object sender, MouseButtonEventArgs e) { if (e.OriginalSource == PaletteLayer) ClosePalette(); }

        async void PaletteList_MouseUp(object sender, MouseButtonEventArgs e)
        {
            await RunPaletteAsync(Context<PaletteItem>(e.OriginalSource));
        }

        void OpenPalette()
        {
            if (busy) return;
            HideLabels();
            CloseNotices();
            beforePalette = Keyboard.FocusedElement;
            paletteItems = BuildPalette();
            PaletteLayer.Visibility = Visibility.Visible;
            Motion.Pop(PaletteCard);
            PaletteBox.Text = "";
            FilterPalette();
            PaletteBox.Focus();
        }

        void ClosePalette()
        {
            PaletteLayer.Visibility = Visibility.Collapsed;
            PaletteList.ItemsSource = null;
            paletteItems.Clear();
            if (beforePalette != null) beforePalette.Focus();
            beforePalette = null;
        }

        /// <summary>Handles the keys of the open palette; returns false for keys that belong to its text box.</summary>
        bool PaletteKey(Key key)
        {
            if (key == Key.Escape || IsPaletteShortcut(key)) ClosePalette();
            else if (key == Key.Down) StepPalette(1);
            else if (key == Key.Up) StepPalette(-1);
            else if (key == Key.Enter) { Task run = RunPaletteAsync(PaletteList.SelectedItem as PaletteItem); }
            else if (key != Key.Tab) return false;
            return true;
        }

        static bool IsPaletteShortcut(Key key) { return key == Key.P && Keyboard.Modifiers == ModifierKeys.Control; }

        async Task RunPaletteAsync(PaletteItem item)
        {
            if (item == null || !item.Enabled) return;
            ClosePalette();
            await item.Run();
        }

        /// <summary>Selects the next line that can be used; after the last one it goes on with the first.</summary>
        void StepPalette(int step)
        {
            int n = PaletteList.Items.Count, at = PaletteList.SelectedIndex;
            for (int i = 0; i < n; i++)
            {
                at = (at + step + n) % n;
                if (!((PaletteItem)PaletteList.Items[at]).Enabled) continue;
                PaletteList.SelectedIndex = at;
                PaletteList.ScrollIntoView(PaletteList.SelectedItem);
                return;
            }
        }

        void FilterPalette()
        {
            string search = Fold(PaletteBox.Text.Trim());
            string[] words = search.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (PaletteItem i in paletteItems.Where(x => x.Folded == null)) i.Folded = Fold(i.Text);
            List<PaletteItem> found = words.Length == 0
                ? paletteItems.Where(i => !i.OnSearch).ToList()
                : paletteItems.Select(i => new { Item = i, Rank = i.Rank(search, words) }).Where(x => x.Rank >= 0)
                    .OrderBy(x => x.Item.Enabled ? 0 : 1).ThenBy(x => x.Rank).Select(x => x.Item).ToList();
            PaletteList.ItemsSource = found;
            PaletteList.SelectedItem = found.FirstOrDefault(i => i.Enabled);
            if (found.Count > 0) PaletteList.ScrollIntoView(found[0]);
            PaletteHint.Visibility = Vis(PaletteBox.Text == "");
            PaletteEmpty.Visibility = Vis(found.Count == 0);
        }

        List<PaletteItem> BuildPalette()
        {
            var list = new List<PaletteItem>();
            Action<string, string, string, Func<bool>, Func<Task>> add = (glyph, text, hint, can, run) =>
                list.Add(new PaletteItem { Glyph = glyph, Text = text, Hint = hint, Can = can, Run = run });
            Action<string, string, string, Button, RoutedEventHandler> press = (glyph, text, hint, button, click) =>
                add(glyph, text, hint, () => button.IsEnabled, () => { click(button, null); return Task.FromResult(0); });

            if (repo != null && snap != null) AddRepoCommands(list, add, press);

            string plus = "\uE710";
            add(plus, "Open a folder…", null, null, () => { OpenFolder_Click(null, null); return Task.FromResult(0); });
            add(plus, "Clone from a URL…", null, null, () => CloneAsync());
            add(plus, "Create a new repository…", null, null, () => { CreateRepo_Click(null, null); return Task.FromResult(0); });
            press("\uE77B", "Switch profile", null, ProfileBtn, Profile_Click);
            press("\uEA8F", "Show notifications", null, BellBtn, Bell_Click);
            string look = "\uE790";
            add(look, AppTheme.Light ? "Use the dark theme" : "Use the light theme", null, null, () => { ChangeLook(!AppTheme.Light, AppTheme.Size); return Task.FromResult(0); });
            add(look, "Larger text", "Ctrl++", () => AppTheme.Size < AppTheme.Sizes.Last(), () => { StepTextSize(1); return Task.FromResult(0); });
            add(look, "Smaller text", "Ctrl+-", () => AppTheme.Size > AppTheme.Sizes[0], () => { StepTextSize(-1); return Task.FromResult(0); });
            add(look, "Normal text size", "Ctrl+0", () => AppTheme.Size != 100, () => { StepTextSize(0); return Task.FromResult(0); });
            string panels = "\uE700";
            add(panels, SidePanel.Visibility == Visibility.Visible ? "Hide the left panel" : "Show the left panel", null, null, () => { SidePanel_Click(null, null); return Task.FromResult(0); });
            add(panels, rightFolded ? "Show the right panel" : "Hide the right panel", null, null, () => { RightPanel_Click(null, null); return Task.FromResult(0); });
            foreach (string path in tabs.Concat(store.Repos).Distinct(Paths.Comparer).Where(p => repo == null || !SamePath(p, repo.Root)))
            {
                string p = path;
                add("\uE8F1", "Open " + Paths.NameOf(p), p, null, () => OpenAsync(p, false));
            }
            if (repo != null && snap != null) AddRefCommands(list);
            return list;
        }

        void AddRepoCommands(List<PaletteItem> list, Action<string, string, string, Func<bool>, Func<Task>> add, Action<string, string, string, Button, RoutedEventHandler> press)
        {
            RepoStatus st = snap.Status;
            string pull = "\uE896", branch = "\uE7F8", stash = "\uE7B8", see = "\uE7B3";
            Func<bool> ready = () => RefreshBtn.IsEnabled;
            if (ContinueBtn.Visibility == Visibility.Visible) press("\uE768", "Continue " + OpName(st.Op), null, ContinueBtn, Continue_Click);
            if (SkipBtn.Visibility == Visibility.Visible) press("\uE893", "Skip commit", null, SkipBtn, Skip_Click);
            if (AbortBtn.Visibility == Visibility.Visible) press("\uE711", "Abort " + OpName(st.Op), null, AbortBtn, Abort_Click);

            press(pull, "Pull", null, PullBtn, Pull_Click);
            press("\uE898", "Push", null, PushBtn, Push_Click);
            add(pull, "Fetch all", null, ready, FetchAsync);
            add(pull, "Pull (fast-forward only)", null, ready, () => PullAsync(PullMode.FastForwardOnly));
            add(pull, "Pull (rebase)", null, ready, () => PullAsync(PullMode.Rebase));
            press("\uE73E", Amend.IsChecked == true ? "Amend commit" : "Commit staged files", "Ctrl+Enter", CommitBtn, Commit_Click);
            press("\uE710", "Stage all files", null, StageAllBtn, StageAll_Click);
            press("\uE738", "Unstage all files", null, UnstageAllBtn, UnstageAll_Click);
            press("\uE74D", "Discard all changes…", null, DiscardAllBtn, DiscardAll_Click);
            press(stash, "Stash all changes", null, StashBtn, Stash_Click);
            press("\uE8A7", "Pop the newest stash", snap.Stashes.Count == 0 ? null : snap.Stashes[0].Text, PopBtn, Pop_Click);
            press(branch, "Create branch…", null, BranchBtn, Branch_Click);
            add("\uE8EC", "Create tag…", null, ready, CreateTagAtHeadAsync);
            add("\uE753", "Add remote…", null, ready, AddRemoteAsync);
            add("\uF12B", "New working tree…", null, ready, NewWorktreeAsync);
            UndoLog log = LogOf(repo);
            press("\uE7A7", log.Undo.Count == 0 ? "Undo" : "Undo " + log.Undo.Last().Text, "Ctrl+Z", UndoBtn, Undo_Click);
            press("\uE7A6", log.Redo.Count == 0 ? "Redo" : "Redo " + log.Redo.Last().Text, "Ctrl+Y", RedoBtn, Redo_Click);
            add("\uE721", "Search commits", "Ctrl+F", () => SearchBtn.IsEnabled, () => { OpenSearch(); return Task.FromResult(0); });
            add("\uE71C", "Filter by author…", null, null, () => { OpenAuthors(); return Task.FromResult(0); });
            if (shownAuthors.Count > 0) add("\uE71C", "Clear the author filter", null, null, () => { ClearAuthors(); return Task.FromResult(0); });
            press("\uE72C", "Refresh", "F5", RefreshBtn, Refresh_Click);
            add(see, "Show uncommitted changes", null, null, () => ShowRow(snap.Rows[0].Sha));
            if (st.Head != null) add(see, "Show the current commit", Current, null, () => ShowRow(snap.Status.Head));
            if (repo.Solo.Count > 0) add(see, "Stop solo", null, ready, () => SetSoloAsync(new string[0]));
            add("\uE711", "Close this repository", repo.Root, ready, () => CloseTabAsync(repo.Root));
        }

        void AddRefCommands(List<PaletteItem> list)
        {
            Func<bool> ready = () => RefreshBtn.IsEnabled, idle = () => ready() && snap.Status.Op == RepoOp.None;
            string cur = Current ?? "HEAD";
            Action<string, string, string, Func<bool>, Func<Task>> add = (glyph, text, hint, can, run) =>
                list.Add(new PaletteItem { Glyph = glyph, Text = text, Hint = hint, Can = can, Run = run, OnSearch = true });

            foreach (Worktree w in snap.Worktrees.Where(w => !w.Missing && !SamePath(w.Path, repo.Root)))
            {
                string p = w.Path;
                add("\uF12B", "Open working tree " + Paths.NameOf(p), w.Branch ?? "detached", null, () => OpenAsync(p, false));
            }
            List<GitRef> refs = snap.Refs.OrderBy(r => r.Kind).ThenBy(r => r.Name).ToList(), others = refs.Where(r => !r.IsHead).ToList();
            foreach (GitRef r in others) { GitRef x = r; add(RefGlyph(x), "Checkout " + x.Name, KindName(x), ready, () => CheckoutAsync(x)); }
            foreach (GitRef r in refs) { GitRef x = r; add("\uE7B3", "Show " + x.Name, KindName(x), null, () => ShowRow(x.Sha)); }
            if (snap.Status.Head == null) return;
            foreach (GitRef r in others) { GitRef x = r; add(RefGlyph(x), "Merge " + x.Name + " into " + cur, null, idle, () => MergeAsync(x.Name)); }
            foreach (GitRef r in others) { GitRef x = r; add(RefGlyph(x), "Rebase " + cur + " onto " + x.Name, null, idle, () => RebaseAsync(x.Name, x.Name)); }
        }

        static string RefGlyph(GitRef r) { return r.Kind == RefKind.Tag ? "\uE8EC" : r.Kind == RefKind.Remote ? "\uE753" : "\uE7F8"; }
        static string KindName(GitRef r) { return r.Kind == RefKind.Tag ? "tag" : r.Kind == RefKind.Remote ? "remote branch" : "branch"; }
        static string OpName(RepoOp op) { return op == RepoOp.Merge ? "merge" : op == RepoOp.Rebase ? "rebase" : op == RepoOp.CherryPick ? "cherry-pick" : "revert"; }

        Task ShowRow(string sha)
        {
            GoToCommit(sha);
            return Task.FromResult(0);
        }
    }
}
