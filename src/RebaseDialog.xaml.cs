using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Twigline
{
    /// <summary>Asks what an interactive rebase should do with every commit. The newest commit is at the top, as in the graph.</summary>
    public partial class RebaseDialog : Window
    {
        readonly List<RebaseStep> start;
        readonly ObservableCollection<RebaseStep> steps;
        RebaseStep dragged;
        bool showing;

        public IList<RebaseStep> Steps { get { return steps; } }

        /// <param name="upstream">The remote branch that already has the oldest of these commits, or null.</param>
        public RebaseDialog(Window owner, List<RebaseStep> newestFirst, string branch, string upstream, int pushed)
        {
            InitializeComponent();
            Wire();
            Owner = owner;
            Native.ColorTitleBar(this);
            Width = Math.Min(Width * AppTheme.Size / 100, SystemParameters.WorkArea.Width);
            Height = Math.Min(Height * AppTheme.Size / 100, SystemParameters.WorkArea.Height);
            AppTheme.Fit(this, MinWidth, MinHeight);
            start = newestFirst;
            List.ItemsSource = steps = new ObservableCollection<RebaseStep>(newestFirst);
            Info.Text = (start.Count == 1 ? "The newest commit of " : "The newest " + start.Count + " commits of ") + branch + ", in the order of the graph. Drag a commit to move it.";
            if (upstream != null)
            {
                PushedText.Text = (pushed == start.Count ? start.Count == 1 ? "This commit is" : "These commits are" : pushed == 1 ? "The lowest commit is" : "The lowest " + pushed + " commits are")
                    + " already on " + upstream + ". After changing " + (pushed == 1 ? "it" : "them") + " you have to force push, and everyone else who uses the branch has to update their copy.";
                PushedText.Visibility = Visibility.Visible;
            }
            List.SelectedIndex = 0;
            Check();
            Loaded += (s, e) => FocusRow();
        }

        /// <summary>Connects the events that the XAML of the Linux version cannot name.</summary>
        partial void Wire();

        List<RebaseStep> Selected { get { return steps.Where(s => List.SelectedItems.Contains(s)).ToList(); } }

        void FocusRow()
        {
            FrameworkElement item = MainWindow.BoxOf(List, List.SelectedItem);
            if (item != null) item.Focus(); else List.Focus();
        }

        void Check()
        {
            string error = RebaseGroup.Error(steps);
            bool changed = !steps.SequenceEqual(start) || steps.Any(s => s.IsChanged);
            ErrorLine.Text = error ?? "";
            OkBtn.IsEnabled = error == null && changed;
            ResetBtn.IsEnabled = changed || steps.Any(s => s.Action != RebaseAction.Pick || s.Message != s.OldMessage);
            List<RebaseStep> sel = Selected;
            UpBtn.IsEnabled = sel.Count > 0 && sel[0] != steps[0];
            DownBtn.IsEnabled = sel.Count > 0 && sel[sel.Count - 1] != steps[steps.Count - 1];
            foreach (Button b in new[] { PickBtn, RewordBtn, SquashBtn, DropBtn })
            {
                b.IsEnabled = sel.Count > 0 && (b != RewordBtn || sel.Count == 1);
                MainWindow.MarkOn(b, sel.Count > 0 && sel.All(s => s.Action == (RebaseAction)b.Tag));
            }
            ShowLabel(sel);
        }

        void ShowLabel(List<RebaseStep> sel)
        {
            RebaseStep s = sel.Count == 1 ? sel[0] : null;
            RebaseGroup g = s == null ? null : RebaseGroup.Of(steps).FirstOrDefault(x => x.Steps[0] == s && x.Steps.Count > 1);
            MessageLabel.Text = s == null ? sel.Count + " commits selected"
                : s.Action == RebaseAction.Drop ? "This commit is removed"
                : s.Action == RebaseAction.Squash ? "Added to the message of the commit it is squashed into. Leave it empty to add nothing."
                : g != null ? "Message. The messages of the squashed commits are added below it." : "Message";
        }

        void ShowMessage()
        {
            List<RebaseStep> sel = Selected;
            showing = true;
            MessageBox.Text = sel.Count == 1 ? sel[0].Message.Replace("\n", Environment.NewLine) : "";
            MessageBox.IsEnabled = sel.Count == 1 && sel[0].Action != RebaseAction.Drop;
            showing = false;
        }

        void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (steps == null) return;
            ShowMessage();
            Check();
        }

        /// <summary>Writing in the box is enough to change a message.</summary>
        void Message_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (showing || List.SelectedItems.Count != 1) return;
            var s = (RebaseStep)List.SelectedItem;
            s.Message = MessageBox.Text.Replace("\r\n", "\n");
            if (s.Action == RebaseAction.Pick) s.Action = RebaseAction.Reword;
            Check();
        }

        void Act(RebaseAction action)
        {
            List<RebaseStep> sel = Selected;
            if (sel.Count == 0 || (action == RebaseAction.Reword && sel.Count > 1)) return;
            foreach (RebaseStep s in sel)
            {
                if (action == RebaseAction.Pick) s.Message = s.OldMessage;
                s.Action = action;
            }
            ShowMessage();
            Check();
            if (action != RebaseAction.Reword) { FocusRow(); return; }
            MessageBox.Focus();
            MessageBox.SelectAll();
        }

        void Action_Click(object sender, RoutedEventArgs e) { Act((RebaseAction)((Button)sender).Tag); }

        void Reset_Click(object sender, RoutedEventArgs e)
        {
            foreach (RebaseStep s in start) { s.Message = s.OldMessage; s.Action = RebaseAction.Pick; }
            for (int i = 0; i < start.Count; i++) steps.Move(steps.IndexOf(start[i]), i);
            ShowMessage();
            Check();
        }

        /// <param name="by">-1: up, 1: down.</param>
        void MoveSelected(int by)
        {
            List<RebaseStep> sel = Selected;
            if (sel.Count == 0 || (by < 0 ? sel[0] == steps[0] : sel[sel.Count - 1] == steps[steps.Count - 1])) return;
            if (by > 0) sel.Reverse();
            foreach (RebaseStep s in sel) { int i = steps.IndexOf(s); steps.Move(i, i + by); }
            List.ScrollIntoView(sel[0]);
            Check();
            FocusRow();
        }

        void Up_Click(object sender, RoutedEventArgs e) { MoveSelected(-1); }
        void Down_Click(object sender, RoutedEventArgs e) { MoveSelected(1); }

        void List_KeyDown(object sender, KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            e.Handled = true;
            if (Keyboard.Modifiers == ModifierKeys.Alt && key == Key.Up) MoveSelected(-1);
            else if (Keyboard.Modifiers == ModifierKeys.Alt && key == Key.Down) MoveSelected(1);
            else if (Keyboard.Modifiers != ModifierKeys.None) e.Handled = false;
            else if (key == Key.P) Act(RebaseAction.Pick);
            else if (key == Key.R) Act(RebaseAction.Reword);
            else if (key == Key.S) Act(RebaseAction.Squash);
            else if (key == Key.D || key == Key.Delete) Act(RebaseAction.Drop);
            else e.Handled = false;
        }

        static RebaseStep StepOf(object source)
        {
            var d = source as FrameworkElement;
            return d == null ? null : d.DataContext as RebaseStep;
        }

        /// <summary>The border around the list holds the mouse, because the list itself would select every row the mouse passes.</summary>
        void List_MouseDown(object sender, MouseButtonEventArgs e)
        {
            RebaseStep s = StepOf(e.OriginalSource);
            if (s == null || Keyboard.Modifiers != ModifierKeys.None || e.ClickCount > 1) return;
            List.SelectedItem = s;
            FocusRow();
            dragged = s;
            Rows.CaptureMouse();
            e.Handled = true;
        }

        void Rows_MouseMove(object sender, MouseEventArgs e)
        {
            if (dragged != null && e.LeftButton == MouseButtonState.Pressed) DragTo(e.GetPosition(List).Y);
        }

        /// <summary>Moves the commit to the row at this height; above or below the list it moves on by one row each time.</summary>
        void DragTo(double y)
        {
            int from = steps.IndexOf(dragged), to = from;
            for (int i = 0; i < steps.Count; i++)
            {
                FrameworkElement row = MainWindow.BoxAt(List, i);
                if (row == null) continue;
                double top = row.TranslatePoint(new Point(), List).Y;
                if (y >= top && y < top + row.ActualHeight) to = i;
            }
            if (y < 0) to = Math.Max(0, from - 1);
            else if (y > List.ActualHeight) to = Math.Min(steps.Count - 1, from + 1);
            if (to == from) return;
            steps.Move(from, to);
            List.SelectedItem = dragged;
            List.ScrollIntoView(dragged);
            List.UpdateLayout();
            Check();
        }

        void Rows_MouseUp(object sender, MouseButtonEventArgs e) { Rows.ReleaseMouseCapture(); }
        void Rows_LostCapture(object sender, MouseEventArgs e) { if (e.OriginalSource == Rows) dragged = null; }

        void List_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (StepOf(e.OriginalSource) != null && MessageBox.IsEnabled) Act(Selected[0].Action == RebaseAction.Squash ? RebaseAction.Squash : RebaseAction.Reword);
        }

        void Ok_Click(object sender, RoutedEventArgs e) { DialogResult = true; }
    }
}
