using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Twigline
{
    /// <summary>The list that opens over a "+3" label in the graph and shows every branch and tag of that commit.</summary>
    public partial class MainWindow
    {
        const int OpenDelay = 250, WatchDelay = 120;

        DispatcherTimer labelTimer;
        FrameworkElement labelCell;
        int labelMisses;

        void Refs_MouseEnter(object sender, MouseEventArgs e)
        {
            var cell = (FrameworkElement)sender;
            var row = (CommitRow)cell.DataContext;
            if (LabelPopup.IsOpen) return;
            if (row.MainLabel != null) AskHighlight(Lines.FromLabel(row));
            if (row.MoreText == null) return;
            labelCell = cell;
            StartLabelTimer(OpenDelay);
        }

        void Refs_MouseLeave(object sender, MouseEventArgs e)
        {
            if (LabelPopup.IsOpen) return;
            HideLabels();
            AskHighlight(null);
        }

        /// <summary>A list that opens between the two clicks of a double-click would swallow the second one.</summary>
        void Refs_MouseDown(object sender, MouseButtonEventArgs e) { HideLabels(); }

        void StartLabelTimer(int delay)
        {
            if (labelTimer == null)
            {
                labelTimer = new DispatcherTimer();
                labelTimer.Tick += (s, e) => { if (LabelPopup.IsOpen) WatchLabels(); else ShowLabels(); };
            }
            labelTimer.Stop();
            labelTimer.Interval = TimeSpan.FromMilliseconds(delay);
            labelTimer.Start();
        }

        void ShowLabels()
        {
            var row = labelCell.DataContext as CommitRow;
            if (row == null || !labelCell.IsVisible || !IsActive) { HideLabels(); return; }
            OpenLabels(row);
            StartLabelTimer(WatchDelay);
        }

        void OpenLabels(CommitRow row)
        {
            LabelList.ItemsSource = row.Labels;
            LabelBox.BorderBrush = row.MainLabel.Edge;
            LabelBox.MinWidth = labelCell.ActualWidth;
            LabelPopup.PlacementTarget = labelCell;
            LabelPopup.IsOpen = true;
            labelMisses = 0;
        }

        void WatchLabels()
        {
            bool stay = LabelList.ContextMenu.IsOpen || CursorOver(LabelBox) || CursorOver(labelCell);
            labelMisses = stay ? 0 : labelMisses + 1;
            if (labelMisses > 1) HideLabels();
        }

        void HideLabels()
        {
            if (labelTimer != null) labelTimer.Stop();
            if (LabelPopup.IsOpen) AskHighlight(null);
            LabelPopup.IsOpen = false;
        }

        /// <summary>The list is a window of its own, so IsMouseOver is not reliable right after it opens.</summary>
        static bool CursorOver(FrameworkElement e)
        {
            CursorPoint c;
            if (PresentationSource.FromVisual(e) == null || !GetCursorPos(out c)) return false;
            Point p = e.PointFromScreen(new Point(c.X, c.Y));
            return p.X >= 0 && p.Y >= 0 && p.X < e.ActualWidth && p.Y < e.ActualHeight;
        }

        struct CursorPoint { public int X, Y; }

        [DllImport("user32.dll")]
        static extern bool GetCursorPos(out CursorPoint p);

        async void LabelList_MouseDown(object sender, MouseButtonEventArgs e)
        {
            var label = Context<RefLabel>(e.OriginalSource);
            var row = labelCell.DataContext as CommitRow;
            if (label == null || row == null) return;
            e.Handled = true;
            if (e.ClickCount == 2)
            {
                HideLabels();
                await CheckoutAsync(label.Ref);
            }
            else if (e.ClickCount == 1 && Keyboard.Modifiers == ModifierKeys.Control) { HideLabels(); await CtrlClickAsync(row); }
            else if (e.ClickCount == 1 && compare == null) Commits.SelectedItem = row;
        }

        void LabelList_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var label = Context<RefLabel>(e.OriginalSource);
            ContextMenu m = LabelList.ContextMenu;
            m.Items.Clear();
            if (label == null || busy) { e.Handled = true; return; }
            AddBranchItems(m, label.Ref);
            foreach (MenuItem i in m.Items.OfType<MenuItem>()) i.Click += (s, a) => HideLabels();
        }

        void Commits_ScrollChanged(object sender, ScrollChangedEventArgs e) { if (e.VerticalChange != 0) HideLabels(); }

        /// <summary>Scrolling goes to the graph, unless the list itself is long enough to scroll.</summary>
        void LabelList_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            ScrollViewer own = FindScroll(LabelList);
            if (own != null && own.ScrollableHeight > 0) return;
            e.Handled = true;
            HideLabels();
            ScrollViewer graph = FindScroll(Commits);
            if (graph != null) graph.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
        }
    }
}
