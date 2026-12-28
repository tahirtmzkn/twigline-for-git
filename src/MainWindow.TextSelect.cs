using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Twigline
{
    /// <summary>Selecting text in a diff with the mouse. The changed lines it touches can be staged or discarded, like lines that were
    /// selected with their numbers.</summary>
    public partial class MainWindow
    {
        /// <summary>A position between two characters of a diff.</summary>
        struct Place
        {
            public int Row, Col;
            public bool Before(Place o) { return Row < o.Row || (Row == o.Row && Col < o.Col); }
        }

        /// <summary>The side the text is selected in. Null if no text is selected.</summary>
        List<DiffLine> textColumn;
        ListBox textList;
        Place textFrom, textTo;
        /// <summary>Runs while the mouse is held down and scrolls when it is outside of the list.</summary>
        DispatcherTimer textTimer;

        void StartText(ListBox list, Point p, int clicks, bool extend)
        {
            Place at = PlaceAt(list, p);
            if (!extend || textColumn == null || textList != list) { ClearPicks(); textFrom = at; }
            textList = list;
            textColumn = (List<DiffLine>)list.ItemsSource;
            textTo = at;
            if (clicks > 1)
            {
                DiffLine l = textColumn[at.Row];
                string s = l.Text;
                int from = l.Prefix, to = s.Length;
                if (clicks == 2 && to > from)
                {
                    from = to = Math.Min(at.Col, s.Length - 1);
                    int kind = WordDiff.KindOf(s[from]);
                    to++;
                    while (kind != 0 && from > l.Prefix && WordDiff.KindOf(s[from - 1]) == kind) from--;
                    while (kind != 0 && to < s.Length && WordDiff.KindOf(s[to]) == kind) to++;
                }
                textFrom = new Place { Row = at.Row, Col = from };
                textTo = new Place { Row = at.Row, Col = to };
            }
            ShowText();
        }

        void DragText(Point p)
        {
            if (textColumn == null || textColumn != textList.ItemsSource) { StopTextDrag(); return; }
            Place at = PlaceAt(textList, p);
            if (at.Row == textTo.Row && at.Col == textTo.Col) return;
            textTo = at;
            ShowText();
        }

        /// <summary>The selected part of a row; null if there is none. A length that goes past the text includes the line break.</summary>
        Mark? PartOf(int row)
        {
            Place a = textFrom.Before(textTo) ? textFrom : textTo, b = textFrom.Before(textTo) ? textTo : textFrom;
            DiffLine l = textColumn[row];
            if (row < a.Row || row > b.Row || l.Kind == 'x') return null;
            if (a.Row != b.Row && !l.IsChange && l.Kind != ' ') return null;
            int from = row == a.Row ? a.Col : l.Prefix, to = row == b.Row ? b.Col : l.Text.Length + 1;
            return to <= from ? (Mark?)null : new Mark { Start = from, Length = to - from };
        }

        void ShowText()
        {
            bool can = CanPick;
            foreach (List<DiffLine> column in DiffColumns())
                for (int i = 0; i < column.Count; i++)
                {
                    Mark? part = column == textColumn ? PartOf(i) : null;
                    column[i].Selected = part;
                    column[i].Picked = can && part != null && column[i].IsChange;
                }
            ShowPicks();
        }

        void ClearText()
        {
            StopTextDrag();
            if (textColumn != null) foreach (DiffLine l in textColumn) l.Selected = null;
            textColumn = null;
        }

        /// <summary>Returns an empty text if nothing is selected.</summary>
        string SelectedText()
        {
            if (textColumn == null) return "";
            var parts = textColumn.Where(l => l.Selected != null).Select(l => l.Text.Substring(l.Selected.Value.Start, Math.Min(l.Text.Length - l.Selected.Value.Start, l.Selected.Value.Length)));
            return string.Join(Environment.NewLine, parts);
        }

        /// <summary>A click next to the lines ends the selection. Buttons still act on it, and scrolling keeps it.</summary>
        void Main_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (diff == null || Context<DiffLine>(e.OriginalSource) != null) return;
            for (DependencyObject d = VisualOf(e.OriginalSource); d is Visual; d = VisualTreeHelper.GetParent(d))
                if (d is ButtonBase || d is ScrollBar || d is Thumb || d is TextBoxBase) return;
            if (textColumn != null || PickBar.Visibility == Visibility.Visible) ClearPicks();
        }

        void BeginTextDrag()
        {
            DiffBody.Focus();
            textList.CaptureMouse();
            if (textTimer == null)
            {
                textTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
                textTimer.Tick += (s, e) => ScrollWhileDragging();
            }
            textTimer.Start();
        }

        void StopTextDrag()
        {
            if (textTimer == null || !textTimer.IsEnabled) return;
            textTimer.Stop();
            textList.ReleaseMouseCapture();
        }

        void ScrollWhileDragging()
        {
            if (Mouse.LeftButton != MouseButtonState.Pressed || textColumn == null) { StopTextDrag(); return; }
            Point p = Mouse.GetPosition(textList);
            ScrollViewer sv = FindScroll(textList);
            double down = p.Y < 0 ? p.Y : Math.Max(0, p.Y - textList.ActualHeight), right = p.X < 0 ? p.X : Math.Max(0, p.X - textList.ActualWidth);
            if (down != 0) sv.ScrollToVerticalOffset(sv.VerticalOffset + Math.Sign(down) * (1 + (int)(Math.Abs(down) / 40)));
            if (right != 0) sv.ScrollToHorizontalOffset(sv.HorizontalOffset + right / 2);
            if (down != 0 || right != 0) DragText(p);
        }

        void Diff_MouseUp(object sender, MouseButtonEventArgs e) { StopTextDrag(); }

        /// <summary>Ctrl+C.</summary>
        bool CopyKey(Key key)
        {
            if (key != Key.C || Keyboard.Modifiers != ModifierKeys.Control || Keyboard.FocusedElement is TextBox) return false;
            string text = SelectedText();
            if (text == "") return false;
            CopyCode(text);
            return true;
        }

        void CopyCode(string text)
        {
            int lines = text.Split('\n').Length;
            Copy(text, lines == 1 ? "Text copied." : lines + " lines copied.");
        }
    }
}
