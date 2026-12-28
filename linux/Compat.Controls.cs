using System.Collections.Generic;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace System.Windows.Controls
{
    public class ContextMenuEventArgs : RoutedEventArgs { }

    /// <summary>A part of a text that was replaced.</summary>
    public class TextChange
    {
        public int Offset, RemovedLength, AddedLength;
    }

    public class TextChangedEventArgs : RoutedEventArgs
    {
        public ICollection<TextChange> Changes;
    }

    public class ScrollChangedEventArgs : RoutedEventArgs
    {
        public double VerticalChange, HorizontalChange, VerticalOffset, HorizontalOffset, ViewportHeight;

        internal ScrollChangedEventArgs(ScrollViewer v, Avalonia.Controls.ScrollChangedEventArgs e)
        {
            VerticalChange = e.OffsetDelta.Y;
            HorizontalChange = e.OffsetDelta.X;
            VerticalOffset = v.VerticalOffset;
            HorizontalOffset = v.HorizontalOffset;
            ViewportHeight = v.ViewportHeight;
        }
    }

    public static class ToolTipService
    {
        public static void SetShowOnDisabled(Avalonia.Controls.Control c, bool show) { Avalonia.Controls.ToolTip.SetShowOnDisabled(c, show); }
    }

    /// <summary>The scrolling of a list or a text box. As in WPF, lists count in rows instead of pixels.</summary>
    public class ScrollViewer
    {
        readonly Avalonia.Controls.ScrollViewer view;
        readonly double row;

        ScrollViewer(Avalonia.Controls.ScrollViewer view, double row) { this.view = view; this.row = row; }

        /// <summary>Whether a list or text box is telling about its scrolling. Its layout must not be updated then, or it would tell the same again.</summary>
        internal static bool Telling;

        internal static void Tell(Avalonia.Controls.Control sender, EventHandler<ScrollChangedEventArgs> h, Avalonia.Controls.ScrollChangedEventArgs e)
        {
            ScrollViewer v = h == null ? null : Of(sender);
            if (v == null) return;
            bool outer = Telling;
            Telling = true;
            try { h(sender, new ScrollChangedEventArgs(v, e)); }
            finally { Telling = outer; }
        }

        /// <summary>Returns null if the element does not scroll or is not on screen yet.</summary>
        internal static ScrollViewer Of(Visual o)
        {
            var v = o.FindDescendantOfType<Avalonia.Controls.ScrollViewer>();
            return v == null ? null : new ScrollViewer(v, o is ListBox ? ((ListBox)o).RowHeight : 1);
        }

        public double VerticalOffset { get { return Math.Round(view.Offset.Y / row, 6); } }
        public double HorizontalOffset { get { return view.Offset.X; } }
        public double ViewportHeight { get { return view.Viewport.Height / row; } }
        public double ScrollableHeight { get { return Math.Max(0, view.Extent.Height - view.Viewport.Height) / row; } }

        public void ScrollToVerticalOffset(double y) { MoveTo(view.Offset.X, Math.Round(y * row, 4)); }
        public void ScrollToHorizontalOffset(double x) { MoveTo(x, view.Offset.Y); }
        public void ScrollToTop() { MoveTo(view.Offset.X, 0); }
        public void ScrollToLeftEnd() { MoveTo(0, view.Offset.Y); }
        public void UpdateLayout() { if (!Telling) view.UpdateLayout(); }

        void MoveTo(double x, double y)
        {
            UpdateLayout();
            view.Offset = new Avalonia.Vector(x, y);
        }
    }

    public class UserControl : Avalonia.Controls.UserControl
    {
        protected override Type StyleKeyOverride { get { return typeof(Avalonia.Controls.UserControl); } }
    }

    /// <summary>A list with the events of WPF.</summary>
    public class ListBox : Avalonia.Controls.ListBox
    {
        public ListBox()
        {
            AutoScrollToSelectedItem = false;
            ContextMenu = new ContextMenu();
            AddHandler(PointerPressedEvent, (s, e) => { if (IsLeft(e)) Raise(PreviewMouseLeftButtonDown, e); }, RoutingStrategies.Tunnel);
            AddHandler(PointerPressedEvent, (s, e) => { if (IsLeft(e) && e.ClickCount == 2) Raise(MouseDoubleClick, e); }, RoutingStrategies.Bubble, true);
            AddHandler(PointerReleasedEvent, (s, e) => { if (e.InitialPressMouseButton == MouseButton.Left) Raise(PreviewMouseLeftButtonUp, e); }, RoutingStrategies.Tunnel);
            AddHandler(PointerMovedEvent, (s, e) => Raise(PreviewMouseMove, e), RoutingStrategies.Tunnel);
            AddHandler(PointerWheelChangedEvent, (s, e) => { if (PreviewMouseWheel != null) PreviewMouseWheel(this, e); }, RoutingStrategies.Tunnel);
            AddHandler(KeyDownEvent, (s, e) => { if (PreviewKeyDown != null) PreviewKeyDown(this, e); }, RoutingStrategies.Tunnel);
            AddHandler(Avalonia.Controls.ScrollViewer.ScrollChangedEvent, (s, e) => ScrollViewer.Tell(this, ScrollChanged, e));
            AddHandler(ContextRequestedEvent, OpenMenu);
        }

        protected override Type StyleKeyOverride { get { return typeof(Avalonia.Controls.ListBox); } }

        /// <summary>All rows of a list have the same height.</summary>
        public double RowHeight { get; set; } = 1;

        public new ContextMenu ContextMenu { get; private set; }

        public event EventHandler<PointerEventArgs> PreviewMouseLeftButtonDown, PreviewMouseLeftButtonUp, PreviewMouseMove, MouseDoubleClick;
        public event EventHandler<PointerWheelEventArgs> PreviewMouseWheel;
        public event EventHandler<KeyEventArgs> PreviewKeyDown;
        public event EventHandler<ScrollChangedEventArgs> ScrollChanged;
        public event EventHandler<ContextMenuEventArgs> ContextMenuOpening;

        static bool IsLeft(PointerPressedEventArgs e) { return e.Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed; }

        void Raise(EventHandler<PointerEventArgs> h, PointerEventArgs e) { if (h != null) h(this, e); }

        void OpenMenu(object sender, ContextRequestedEventArgs e)
        {
            if (ContextMenuOpening == null) return;
            e.Handled = true;
            Point p;
            bool mouse = e.TryGetPosition(this, out p);
            Visual row = mouse || SelectedItem == null ? null : ContainerFromItem(SelectedItem);
            var a = new ContextMenuEventArgs { Source = row ?? e.Source };
            ContextMenuOpening(this, a);
            if (a.Handled || ContextMenu.Items.Count == 0) return;
            ContextMenu.Placement = mouse ? PlacementMode.Pointer : PlacementMode.BottomEdgeAlignedLeft;
            ContextMenu.PlacementTarget = row as Avalonia.Controls.Control;
            ContextMenu.Open(this);
        }
    }

    /// <summary>A text box that tells at once which part of its text was changed.</summary>
    public class TextBox : Avalonia.Controls.TextBox
    {
        TextChange exact;

        protected override Type StyleKeyOverride { get { return typeof(Avalonia.Controls.TextBox); } }

        /// <summary>Avalonia tells about a new text only later; this event comes at once.</summary>
        public event EventHandler<TextChangedEventArgs> Edited;
        public event EventHandler<ScrollChangedEventArgs> ScrollChanged;

        public TextBox()
        {
            AddHandler(Avalonia.Controls.ScrollViewer.ScrollChangedEvent, (s, e) => ScrollViewer.Tell(this, ScrollChanged, e));
        }

        public new string Text { get { return base.Text ?? ""; } set { base.Text = value; } }

        public new string SelectedText
        {
            get { return base.SelectedText; }
            set
            {
                exact = new TextChange { Offset = Start, RemovedLength = Math.Abs(SelectionEnd - SelectionStart), AddedLength = value.Length };
                base.SelectedText = value;
                exact = null;
            }
        }

        int Start { get { return Math.Min(SelectionStart, SelectionEnd); } }

        public void Select(int start, int length)
        {
            CaretIndex = start;
            SelectionStart = start;
            SelectionEnd = start + length;
        }

        protected override void OnPropertyChanged(Avalonia.AvaloniaPropertyChangedEventArgs e)
        {
            int start = Start;
            base.OnPropertyChanged(e);
            if (e.Property != TextProperty || Edited == null) return;
            string old = (string)e.OldValue ?? "", now = (string)e.NewValue ?? "";
            TextChange c = exact != null && now.Length == old.Length - exact.RemovedLength + exact.AddedLength ? exact : Between(old, now, start);
            Edited(this, new TextChangedEventArgs { Changes = new[] { c } });
        }

        /// <summary>Equal characters next to a change make its place unclear; the text cursor tells it.</summary>
        static TextChange Between(string old, string now, int cursor)
        {
            int both = Math.Min(old.Length, now.Length), from = 0, tail = 0;
            while (from < Math.Min(both, cursor) && old[from] == now[from]) from++;
            while (tail < both - from && old[old.Length - 1 - tail] == now[now.Length - 1 - tail]) tail++;
            return new TextChange { Offset = from, RemovedLength = old.Length - tail - from, AddedLength = now.Length - tail - from };
        }
    }
}
