using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Twigline
{
    /// <summary>Shows the current and the incoming side of a file with conflicts, and the result below them, which can also be edited.</summary>
    public partial class ConflictView : UserControl
    {
        const int LinesAbove = 3;

        ConflictFile file;
        List<ConflictRow> left = new List<ConflictRow>(), right = new List<ConflictRow>();
        int current;
        bool filling;

        public event Action SaveAsked;

        public ConflictView()
        {
            InitializeComponent();
            ResultBox.FontFamily = ResultBack.TallConsolas(ResultBox.FontSize);
        }

        /// <param name="notes">What the two sides are, shown behind their names.</param>
        public void Show(ConflictFile f, string path, string[] notes)
        {
            file = f;
            left = new List<ConflictRow>();
            right = new List<ConflictRow>();
            CurrentList.ItemsSource = IncomingList.ItemsSource = null;
            if (f == null) { Fill(""); return; }

            int[] no = { 0, 0 };
            foreach (object piece in f.Pieces)
            {
                var part = piece as ConflictPart;
                if (part == null)
                {
                    foreach (string l in ConflictFile.SplitLines((string)piece))
                        for (int s = 0; s < 2; s++) Rows(s).Add(Row(s, null, l, ++no[s]));
                    continue;
                }
                List<string>[] lines = part.Lines.Select(x => ConflictFile.SplitLines(x).ToList()).ToArray();
                for (int s = 0; s < 2; s++) Rows(s).Add(new ConflictRow { Side = (Side)s, Part = part, IsHead = true, Number = f.Parts.IndexOf(part) + 1, Text = "" });
                for (int i = 0; i < Math.Max(lines[0].Count, lines[1].Count); i++)
                {
                    for (int s = 0; s < 2; s++)
                        Rows(s).Add(i < lines[s].Count ? Row(s, part, lines[s][i], ++no[s]) : new ConflictRow { Side = (Side)s, Part = part, IsFill = true, Text = "" });
                    if (i < lines[0].Count && i < lines[1].Count) WordDiff.MarkPair(left[left.Count - 1], right[right.Count - 1], false);
                }
            }
            Syntax syntax = Syntax.Of(path);
            if (syntax != null)
                foreach (List<ConflictRow> rows in new[] { left, right }) syntax.Color(rows.Where(r => !r.IsHead && !r.IsFill));

            for (int s = 0; s < 2; s++)
            {
                TextBlock title = s == 0 ? CurrentTitle : IncomingTitle;
                title.Text = (s == 0 ? "Current" : "Incoming") + "   " + f.Labels[s] + (notes[s] == null ? "" : "   (" + notes[s] + ")");
                title.Foreground = Palette.Lane[s];
            }
            CurrentList.Tag = IncomingList.Tag = 74 + left.Concat(right).Max(r => r.Text.Sum(c => c == '\t' ? 8 : 1)) * 7.2;
            CurrentList.ItemsSource = left;
            IncomingList.ItemsSource = right;
            current = Math.Max(0, f.Parts.FindIndex(p => !p.Resolved));
            Fill(f.Result);
            GoTo(current);
        }

        List<ConflictRow> Rows(int side) { return side == 0 ? left : right; }

        static ConflictRow Row(int side, ConflictPart part, string line, int no)
        {
            return new ConflictRow { Side = (Side)side, Part = part, Text = line.TrimEnd('\r', '\n'), No = no.ToString() };
        }

        /// <summary>Puts a text into the box without a way to undo it.</summary>
        void Fill(string text)
        {
            filling = true;
            ResultBox.IsUndoEnabled = false;
            ResultBox.Text = text;
            ResultBox.IsUndoEnabled = true;
            filling = false;
            ShowState();
        }

        void ShowState()
        {
            Back.Show(file);
            if (file == null) return;
            foreach (ConflictRow r in left.Concat(right)) r.Current = r.Part != null && r.Part == file.Parts[current];
            foreach (ConflictRow r in left.Concat(right).Where(r => r.IsHead)) r.Refresh();
            int all = file.Parts.Count, open = file.Open;
            CountText.Text = "Conflict " + (current + 1) + " of " + all + "   •   " + (open == 0 ? "all resolved" : open + " left");
            PrevBtn.IsEnabled = current > 0;
            NextBtn.IsEnabled = current < all - 1;
            SaveBtn.IsEnabled = file.IsDone;
            SaveBtn.ToolTip = file.IsDone ? "Write the result to the file and stage it (Ctrl+S)" : "Resolve every conflict first";
        }

        void Result_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (filling || file == null) return;
            foreach (TextChange c in e.Changes) file.Change(c.Offset, c.RemovedLength, c.AddedLength);
            file.SetResult(ResultBox.Text);
            ShowState();
            ScrollViewer sv = MainWindow.FindScroll(ResultBox);
            if (sv != null && e.Changes.Any(c => ResultBack.LineAt(file.Result, Math.Min(c.Offset, file.Result.Length)) * ResultBack.LineHeight < sv.VerticalOffset))
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => Redraw(sv)));
        }

        /// <summary>After a change above the lines on screen the TextBox keeps drawing some of the old lines. Leaving them and coming back draws them again.</summary>
        void Redraw(ScrollViewer sv)
        {
            double at = sv.VerticalOffset;
            sv.ScrollToVerticalOffset(at > sv.ScrollableHeight / 2 ? 0 : sv.ScrollableHeight);
            sv.UpdateLayout();
            sv.ScrollToVerticalOffset(at);
            sv.UpdateLayout();
        }

        /// <summary>Replaces the answer to one conflict. This can be undone with Ctrl+Z like typed text.</summary>
        void Answer(ConflictPart p, IList<Side> sides)
        {
            string text = p.TextOf(sides, file.NewLine);
            p.Taken = sides.ToList();
            if (ResultBox.Text.Substring(p.Start, p.End - p.Start) == text) { ShowState(); return; }
            ResultBox.Select(p.Start, p.End - p.Start);
            ResultBox.SelectedText = text;
            ResultBox.Select(p.Start, 0);
        }

        void Take_Click(object sender, RoutedEventArgs e)
        {
            var row = (ConflictRow)((FrameworkElement)sender).DataContext;
            List<Side> sides = row.Part.Taken.ToList();
            if (!sides.Remove(row.Side)) sides.Add(row.Side);
            current = file.Parts.IndexOf(row.Part);
            Answer(row.Part, sides);
            ShowResult(row.Part);
        }

        void All_Click(object sender, RoutedEventArgs e)
        {
            var side = new[] { sender == AllCurrentBtn ? Side.Current : Side.Incoming };
            foreach (ConflictPart p in file.Parts) Answer(p, side);
            ShowResult(file.Parts[current]);
        }

        /// <param name="step">1: next, -1: previous.</param>
        public void Step(int step) { if (file != null) GoTo(current + step); }

        void GoTo(int i)
        {
            current = Math.Max(0, Math.Min(file.Parts.Count - 1, i));
            ShowState();
            int row = left.FindIndex(r => r.Part == file.Parts[current]);
            CurrentList.UpdateLayout();
            ScrollViewer sv = MainWindow.FindScroll(CurrentList);
            if (sv != null) { sv.ScrollToVerticalOffset(Math.Max(0, row - LinesAbove)); sv.ScrollToLeftEnd(); }
            ShowResult(file.Parts[current]);
        }

        void ShowResult(ConflictPart p)
        {
            ResultBox.UpdateLayout();
            ScrollViewer sv = MainWindow.FindScroll(ResultBox);
            if (sv == null) return;
            sv.ScrollToVerticalOffset(Math.Max(0, ResultBack.LineAt(file.Result, p.Start) - LinesAbove) * ResultBack.LineHeight);
            sv.ScrollToLeftEnd();
        }

        void Prev_Click(object sender, RoutedEventArgs e) { Step(-1); }
        void Next_Click(object sender, RoutedEventArgs e) { Step(1); }

        void Save_Click(object sender, RoutedEventArgs e) { Save(); }

        public void Save()
        {
            if (SaveBtn.IsEnabled && SaveAsked != null) SaveAsked();
        }

        /// <summary>Scrolls the other side to the same position.</summary>
        void Sides_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (e.VerticalChange == 0 && e.HorizontalChange == 0) return;
            ScrollViewer other = MainWindow.FindScroll(sender == CurrentList ? IncomingList : CurrentList);
            if (other == null) return;
            if (other.VerticalOffset != e.VerticalOffset) other.ScrollToVerticalOffset(e.VerticalOffset);
            if (other.HorizontalOffset != e.HorizontalOffset) other.ScrollToHorizontalOffset(e.HorizontalOffset);
        }

        void Result_ScrollChanged(object sender, ScrollChangedEventArgs e) { Back.Scroll(e); }

        void Sides_MouseWheel(object sender, MouseWheelEventArgs e) { MainWindow.ScrollSideways((DependencyObject)sender, e); }
        void Result_MouseWheel(object sender, MouseWheelEventArgs e) { MainWindow.ScrollSideways(ResultBox, e); }
    }

    /// <summary>What is behind the text of the result: line numbers and the background of the answers.</summary>
    public class ResultBack : FrameworkElement
    {
        /// <summary>The height of a line of the result, the same as in the lists above it.</summary>
        public const double LineHeight = 19;

        static readonly Themed<SolidColorBrush> OpenB = Palette.Brush("#40D9B43A", "#50E8B820"), OtherB = Palette.Brush("#223D2C", "#DFF4E4");
        static readonly Themed<SolidColorBrush> NumberF = Palette.Brush("#B38A90A0", "#D05D6578");
        static readonly Typeface Font = new Typeface("Consolas");

        struct Band
        {
            public int From, To;
            public Themed<SolidColorBrush> Brush;
        }

        readonly List<Band> bands = new List<Band>();
        int lines;
        double offset, height;

        /// <summary>Consolas with more space between the lines. A TextBox mixes up its lines if TextBlock.LineHeight is used for this.</summary>
        public static FontFamily TallConsolas(double size)
        {
            var f = new FontFamily { LineSpacing = LineHeight / size, Baseline = 1.08 };
            f.FamilyMaps.Add(new FontFamilyMap { Target = "Consolas" });
            return f;
        }

        /// <summary>The line a position is in, counted from 0.</summary>
        public static int LineAt(string text, int position)
        {
            int n = 0;
            for (int i = 0; i < position; i++)
                if (text[i] == '\n' || (text[i] == '\r' && (i + 1 == text.Length || text[i + 1] != '\n'))) n++;
            return n;
        }

        public void Show(ConflictFile f)
        {
            bands.Clear();
            lines = f == null ? 0 : LineAt(f.Result, f.Result.Length) + 1;
            if (f != null)
                foreach (ConflictPart p in f.Parts)
                {
                    int from = LineAt(f.Result, p.Start), to = LineAt(f.Result, p.End);
                    if (p.End > p.Start && f.Result[p.End - 1] != '\n') to++;
                    bands.Add(new Band { From = from, To = to, Brush = !p.Resolved ? OpenB : p.Taken.Count != 1 ? OtherB : ConflictRow.Backs[(int)p.Taken[0]] });
                }
            InvalidateVisual();
        }

        public void Scroll(ScrollChangedEventArgs e)
        {
            offset = e.VerticalOffset;
            height = e.ViewportHeight;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double right = Math.Max(0, ActualWidth - 12);
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, Math.Min(height, ActualHeight))));
            foreach (Band b in bands)
            {
                double top = b.From * LineHeight - offset, bottom = b.To * LineHeight - offset;
                if (bottom < -2 || top > height + 2) continue;
                if (b.To == b.From) dc.DrawRectangle(OtherB, null, new Rect(0, top - 1, right, 3));
                else dc.DrawRectangle(b.Brush, null, new Rect(0, top, right, bottom - top));
            }
            for (int i = (int)(offset / LineHeight); i < lines && i * LineHeight < offset + height; i++)
            {
                var t = new FormattedText((i + 1).ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, 13, NumberF, null, TextOptions.GetTextFormattingMode(this), VisualTreeHelper.GetDpi(this).PixelsPerDip);
                dc.DrawText(t, new Point(46 - t.Width, Math.Round(i * LineHeight - offset + (LineHeight - t.Height) / 2)));
            }
            dc.Pop();
        }
    }
}
