using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Twigline
{
    // The tools above a diff: going from change to change, the whole file, ignoring spaces
    public partial class MainWindow
    {
        const int LinesAbove = 3;   // lines kept in view above a change

        bool ignoreSpace;           // not saved, because lines cannot be staged while it is on
        int change = -1;            // the change that was jumped to, -1: none

        /// <summary>First and last row of every block of changed lines.</summary>
        List<Tuple<int, int>> Changes()
        {
            var list = new List<Tuple<int, int>>();
            List<List<DiffLine>> columns = DiffColumns();
            if (columns.Count == 0) return list;
            for (int i = 0, first = -1; i <= columns[0].Count; i++)
            {
                bool inside = i < columns[0].Count && columns.Any(c => c[i].IsChange || (first >= 0 && c[i].Kind == 'm'));
                if (inside && first < 0) first = i;
                if (inside || first < 0) continue;
                list.Add(Tuple.Create(first, i - 1));
                first = -1;
            }
            return list;
        }

        IEnumerable<ListBox> VisibleDiffLists() { return new[] { DiffList, LeftList, RightList }.Where(l => l.ItemsSource != null); }

        void ScrollDiff(double row)
        {
            foreach (ListBox l in VisibleDiffLists())
            {
                l.UpdateLayout();   // the rows can be new
                ScrollViewer sv = FindScroll(l);
                if (sv != null) sv.ScrollToVerticalOffset(Math.Max(0, row));
            }
        }

        void ScrollToFirstChange()
        {
            List<Tuple<int, int>> all = Changes();
            if (all.Count > 0) ScrollDiff(all[0].Item1 - LinesAbove);
        }

        /// <param name="step">1: next, -1: previous.</param>
        void StepChange(int step)
        {
            List<Tuple<int, int>> all = Changes();
            ScrollViewer sv = VisibleDiffLists().Select(FindScroll).FirstOrDefault(x => x != null);
            if (all.Count == 0 || sv == null) return;
            double top = sv.VerticalOffset, bottom = top + sv.ViewportHeight;
            int to;
            if (change >= 0 && change < all.Count && all[change].Item2 >= top && all[change].Item1 < bottom) to = change + step;
            else   // the user scrolled away: continue from what is on screen
            {
                to = step > 0 ? all.FindIndex(c => c.Item1 >= top) : all.FindLastIndex(c => c.Item1 < top);
                if (to < 0) to = step > 0 ? all.Count - 1 : 0;
            }
            change = Math.Max(0, Math.Min(all.Count - 1, to));
            MarkChange(all);
            Tuple<int, int> now = all[change];
            if (now.Item1 < top + 1 || now.Item2 + LinesAbove >= bottom) ScrollDiff(now.Item1 - LinesAbove);
        }

        /// <summary>Puts a strip next to the current change and shows how many there are.</summary>
        void MarkChange(List<Tuple<int, int>> all)
        {
            foreach (List<DiffLine> column in DiffColumns())
                for (int i = 0; i < column.Count; i++)
                    column[i].Current = change >= 0 && i >= all[change].Item1 && i <= all[change].Item2;
            ChangeText.Text = change >= 0 ? (change + 1) + " of " + all.Count : all.Count == 0 ? "" : all.Count + (all.Count == 1 ? " change" : " changes");
            PrevChangeBtn.IsEnabled = NextChangeBtn.IsEnabled = all.Count > 0;
        }

        void ResetChanges()
        {
            change = -1;
            MarkChange(Changes());
        }

        void PrevChange_Click(object sender, RoutedEventArgs e) { StepChange(-1); }
        void NextChange_Click(object sender, RoutedEventArgs e) { StepChange(1); }

        /// <summary>F7 and Shift+F7.</summary>
        bool ChangeKey(Key key)
        {
            if (key != Key.F7 || diff == null || blameOn) return false;
            StepChange(Keyboard.Modifiers == ModifierKeys.Shift ? -1 : 1);
            return true;
        }

        void ShowDiffOptions()
        {
            SpaceBtn.Background = (Brush)(ignoreSpace ? FindResource("Sel") : Brushes.Transparent);
            WholeBtn.Background = (Brush)(WholeFile ? FindResource("Sel") : Brushes.Transparent);
        }

        async void Space_Click(object sender, RoutedEventArgs e)
        {
            ignoreSpace = !ignoreSpace;
            await ReloadDiffAsync();
        }

        async void Whole_Click(object sender, RoutedEventArgs e)
        {
            WholeFile = !WholeFile;
            await ReloadDiffAsync();
        }

        /// <summary>Files with merge conflicts are always shown in the unified view.</summary>
        bool SplitChosen { get { return Settings.SplitDiff && (diffFile == null || diffFile.Conflict == null); } }

        /// <summary>Whether the current view shows the whole file. Each view remembers its own choice.</summary>
        bool WholeFile
        {
            get { return SplitChosen ? Settings.WholeSplit : Settings.WholeUnified; }
            set { if (SplitChosen) Settings.WholeSplit = value; else Settings.WholeUnified = value; }
        }

        static int LineNo(DiffLine l)
        {
            int n;
            return int.TryParse(l.NewNo ?? (l.Source == null ? null : l.Source.NewNo), out n) ? n : 0;
        }

        /// <summary>Shift and the mouse wheel move the code to the left and right.</summary>
        void Code_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.Shift) return;
            ScrollViewer sv = FindScroll((ListBox)sender);
            if (sv == null) return;
            e.Handled = true;
            sv.ScrollToHorizontalOffset(sv.HorizontalOffset - e.Delta * 0.75);
        }

        /// <summary>Loads the diff again with other options and keeps the lines on screen in place.</summary>
        async Task ReloadDiffAsync()
        {
            ShowDiffOptions();
            if (diffFile == null || blameOn) return;
            List<DiffLine> rows = DiffColumns().LastOrDefault();
            ScrollViewer sv = VisibleDiffLists().Select(FindScroll).FirstOrDefault(x => x != null);
            int top = rows == null || sv == null ? 0 : (int)sv.VerticalOffset;
            int line = top == 0 ? 0 : rows.Skip(top).Select(LineNo).FirstOrDefault(n => n > 0);
            diff = null;
            await ShowDiffAsync(diffFile, diffSha);
            if (diff == null) return;
            if (line == 0) { if (diff.Whole) ScrollToFirstChange(); return; }
            int row = DiffColumns().Last().FindIndex(l => LineNo(l) >= line);
            if (row >= 0) ScrollDiff(row);
        }
    }
}
