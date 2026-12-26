using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Twigline
{
    // Selecting lines of a working tree diff and staging, unstaging or discarding them
    public partial class MainWindow
    {
        int pickAnchor = -1;   // row where the selection started
        int dragRow = -1;      // last row reached while dragging, -1: not dragging

        bool CanPick { get { return diff != null && diffSha == null && diff.CanPick && (diffFile.Staged || (diffFile.Code != 'R' && diffFile.Code != 'C')); } }

        LineAction StageAction { get { return diffFile.Staged ? LineAction.Unstage : LineAction.Stage; } }

        static string LineCount(int n) { return n + (n == 1 ? " line" : " lines"); }

        void AddHunkButtons(List<DiffLine> lines)
        {
            if (!CanPick || diff.Whole) return;   // the whole file is a single hunk
            foreach (DiffLine l in lines.Where(x => x.Kind == '@'))
            {
                l.HunkText = StageAction + " hunk";
                l.DiscardVis = Vis(!diffFile.Staged);
            }
        }

        /// <summary>The lists on screen. In the split view a row is the same line pair in both lists.</summary>
        List<List<DiffLine>> DiffColumns()
        {
            return new[] { DiffList, LeftList, RightList }.Select(l => l.ItemsSource as List<DiffLine>).Where(l => l != null).ToList();
        }

        void ShowPicks()
        {
            int n = PickedLines().Count;
            PickBar.Visibility = Vis(n > 0);
            ViewBar.Visibility = Vis(n == 0);   // there is not enough room for both
            if (n == 0) return;
            PickText.Text = LineCount(n) + " selected";
            PickStageBtn.Content = StageAction + " lines";
            PickDiscardBtn.Visibility = Vis(!diffFile.Staged);
        }

        List<DiffLine> PickedLines() { return DiffColumns().SelectMany(c => c).Where(l => l.Picked).Select(l => l.Source ?? l).ToList(); }

        void SetPicks(int from, int to, bool on, bool keepOthers)
        {
            foreach (List<DiffLine> column in DiffColumns())
                for (int i = 0; i < column.Count; i++)
                {
                    bool inside = i >= from && i <= to;
                    if (inside || !keepOthers) column[i].Picked = inside && on && column[i].IsChange;
                }
            ShowPicks();
        }

        void ClearPicks()
        {
            pickAnchor = dragRow = -1;
            ClearText();
            SetPicks(-1, -1, false, false);
        }

        static int RowOf(object list, object source)
        {
            var line = Context<DiffLine>(source);
            return line == null ? -1 : ((ListBox)list).Items.IndexOf(line);
        }

        bool IsPicked(int row) { return DiffColumns().Any(c => c[row].Picked); }

        /// <summary>On the line numbers: click selects a line, Ctrl+click adds or removes one, Shift+click and dragging select a range.
        /// On the text: like in a text editor.</summary>
        void Diff_MouseDown(object sender, MouseButtonEventArgs e)
        {
            int row = RowOf(sender, e.OriginalSource);
            if (row < 0 || InButton(e.OriginalSource)) return;
            e.Handled = true;
            bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control), shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            if (!ctrl && !InNumbers(e.OriginalSource))
            {
                StartText((ListBox)sender, e.GetPosition((ListBox)sender), e.ClickCount, shift);
                BeginTextDrag();
                return;
            }
            if (!CanPick) ClearPicks();
            if (!CanPick || busy) return;
            PickRow(row, ctrl, shift);
            if (!ctrl && !shift) dragRow = row;
        }

        void PickRow(int row, bool ctrl, bool shift)
        {
            ClearText();
            if (shift && pickAnchor >= 0) { SetPicks(System.Math.Min(pickAnchor, row), System.Math.Max(pickAnchor, row), true, ctrl); return; }
            bool only = IsPicked(row) && DiffColumns().All(c => c.Where((l, i) => l.Picked && i != row).Take(1).Count() == 0);
            SetPicks(row, row, ctrl ? !IsPicked(row) : !only, ctrl);
            pickAnchor = row;
        }

        void Diff_MouseMove(object sender, MouseEventArgs e)
        {
            if (textTimer != null && textTimer.IsEnabled) { if (e.LeftButton == MouseButtonState.Pressed) DragText(e.GetPosition(textList)); else StopTextDrag(); return; }
            if (dragRow < 0 || pickAnchor < 0) return;
            if (e.LeftButton != MouseButtonState.Pressed) { dragRow = -1; return; }
            int row = RowOf(sender, e.OriginalSource);
            if (row < 0 || row == dragRow) return;
            dragRow = row;
            PickRow(row, false, true);
        }

        void Diff_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            ContextMenu m = ((ListBox)sender).ContextMenu;
            m.Items.Clear();
            int row = RowOf(sender, e.OriginalSource);
            if (row < 0 || diff == null) { e.Handled = true; return; }
            var line = Context<DiffLine>(e.OriginalSource);
            bool inText = textColumn != null && line.Selected != null;
            if (!inText && !IsPicked(row))
            {
                ClearPicks();
                if (CanPick) PickRow(row, false, false);
            }
            if (CanPick && !busy)
            {
                List<DiffLine> picked = PickedLines(), hunk = diff.HunkOf(line.Source ?? DiffColumns().Select(c => c[row].Source ?? c[row]).First(diff.Lines.Contains));
                LineAction act = StageAction;
                if (picked.Count > 0)
                {
                    AddItem(m, act + " " + LineCount(picked.Count), () => ApplyLinesAsync(picked, act));
                    if (!diffFile.Staged) AddItem(m, "Discard " + LineCount(picked.Count) + "…", () => ApplyLinesAsync(picked, LineAction.Discard));
                    AddLine(m);
                }
                if (!diff.Whole) AddItem(m, act + " hunk", () => ApplyLinesAsync(hunk, act));
                if (!diff.Whole && !diffFile.Staged) AddItem(m, "Discard hunk…", () => ApplyLinesAsync(hunk, LineAction.Discard));
                if (!diff.Whole) AddLine(m);
            }
            string text = SelectedText();
            if (text == "") text = line.Text.Substring(line.Prefix);
            AddItem(m, inText ? "Copy" : "Copy line", () => CopyCode(text), text != "");
            if (diffSha != null || busy || diffFile.Code == 'U') return;
            AddLine(m);
            AddIgnoreItems(m, new List<FileItem> { diffFile }, diffFile);
        }

        async void PickStage_Click(object sender, RoutedEventArgs e) { await ApplyLinesAsync(PickedLines(), StageAction); }
        async void PickDiscard_Click(object sender, RoutedEventArgs e) { await ApplyLinesAsync(PickedLines(), LineAction.Discard); }
        async void HunkStage_Click(object sender, RoutedEventArgs e) { await ApplyLinesAsync(HunkOf(sender), StageAction); }
        async void HunkDiscard_Click(object sender, RoutedEventArgs e) { await ApplyLinesAsync(HunkOf(sender), LineAction.Discard); }

        List<DiffLine> HunkOf(object button)
        {
            var head = Context<DiffLine>(button);
            return diff == null ? new List<DiffLine>() : diff.HunkOf(head.Source ?? head);   // null: the diff is being loaded again
        }

        async Task ApplyLinesAsync(List<DiffLine> lines, LineAction act)
        {
            if (busy || !CanPick) return;
            FileItem f = diffFile;
            FileDiff d = diff;
            string n = LineCount(PartialPatch.Expand(d, lines).Count);
            if (act == LineAction.Discard && !InputDialog.Confirm(this, "Discard lines", "Discard " + n + " in \"" + f.Name
                + "\"? The current version of the file is put in the Recycle Bin first.", "Discard", true)) return;
            string done = act == LineAction.Stage ? " staged." : act == LineAction.Unstage ? " unstaged." : " discarded.";
            await GitOp(act == LineAction.Stage ? "Staging…" : act == LineAction.Unstage ? "Unstaging…" : "Discarding…", n + done,
                ct => repo.ApplyLinesAsync(f, d, lines, act), quiet: act != LineAction.Discard);
            await RefreshWipDiffAsync();
        }

        /// <summary>Reloads an open working tree diff or comparison. Edits to a file that is already listed as changed do not show up in the status.</summary>
        async Task RefreshWipDiffAsync()
        {
            if (compare != null && compare.To.IsWip && !busy) await LoadCompareAsync();
            else if (diffFile != null && diffSha == null && !busy) await ShowDiffAsync(diffFile, null);
        }
    }
}
