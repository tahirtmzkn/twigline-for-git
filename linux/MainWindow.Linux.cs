using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ListBox = System.Windows.Controls.ListBox;
using ScrollViewer = System.Windows.Controls.ScrollViewer;

namespace Twigline
{
    /// <summary>What the window needs from Avalonia and Linux, like MainWindow.Wpf.cs in the Windows version. The other MainWindow files are used by both.</summary>
    public partial class MainWindow
    {
        public static readonly IValueConverter SoloTip = new FuncValueConverter<bool, string>(on => on ? "Remove this branch from solo" : "Solo: show only the branches with this mark in the graph");

        PixelRect normal;

        ColumnDefinition SideCol { get { return Body.ColumnDefinitions[0]; } }
        ColumnDefinition RightCol { get { return Body.ColumnDefinitions[4]; } }
        ColumnDefinition RefCol { get { return Header.ColumnDefinitions[0]; } }
        ColumnDefinition GraphCol { get { return Header.ColumnDefinitions[1]; } }
        ColumnDefinition AuthorCol { get { return Header.ColumnDefinitions[3]; } }
        ColumnDefinition DateCol { get { return Header.ColumnDefinitions[4]; } }
        ColumnDefinition BuildCol { get { return Header.ColumnDefinitions[5]; } }
        ColumnDefinition ShaCol { get { return Header.ColumnDefinitions[6]; } }

        /// <summary>Only for the designer and the XAML loader.</summary>
        public MainWindow() : this(null) { }

        partial void Wire()
        {
            Main.AddHandler(PointerPressedEvent, (s, e) => { if (IsLeft(e)) Main_MouseDown(Main, e); }, RoutingStrategies.Tunnel);
            Tabs.AddHandler(PointerPressedEvent, (s, e) => { if (IsLeft(e)) Tabs_MouseDown(Tabs, e); }, RoutingStrategies.Tunnel);
            Tabs.AddHandler(PointerMovedEvent, (s, e) => Tabs_MouseMove(Tabs, e), RoutingStrategies.Tunnel);
            Tabs.AddHandler(PointerReleasedEvent, (s, e) => { if (e.InitialPressMouseButton == MouseButton.Left) Tabs_MouseUp(Tabs, e); }, RoutingStrategies.Tunnel);
            Tabs.PointerCaptureLost += (s, e) => { if (e.Source == Tabs) EndTabDrag(); };
            HeaderBar.PointerReleased += (s, e) => { if (e.InitialPressMouseButton == MouseButton.Right) Header_RightClick(HeaderBar, e); };
            DiffBody.AddHandler(PointerReleasedEvent, (s, e) => { if (e.InitialPressMouseButton == MouseButton.Left) Diff_MouseUp(DiffBody, e); }, RoutingStrategies.Tunnel);
            PaletteLayer.PointerPressed += (s, e) => { if (IsLeft(e)) PaletteLayer_MouseDown(PaletteLayer, e); };
            AddHandler(PointerPressedEvent, (s, e) => { if (TopLevel.GetTopLevel(e.Source as Visual) == this) Window_PreviewMouseDown(this, e); }, RoutingStrategies.Tunnel);
            Side.AddHandler(KeyDownEvent, (s, e) => Side_KeyDown(Side, e), RoutingStrategies.Bubble, true);
            foreach (Control box in new Control[] { Summary, Description }) box.AddHandler(KeyDownEvent, (s, e) => CommitBox_KeyDown(s, e), RoutingStrategies.Tunnel);
            PositionChanged += (s, e) => RememberWindow();
            Resized += (s, e) => RememberWindow();
        }

        /// <summary>When the user signs out, the window closes without a last message.</summary>
        static bool ByUser(WindowClosingEventArgs e) { return e.CloseReason == WindowCloseReason.WindowClosing; }

        static bool IsLeft(PointerEventArgs e) { return e.Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed; }

        /// <summary>Avalonia gives the mouse to the row that was pressed; without this, dragging over the line numbers would not reach other rows.</summary>
        void Diff_Pressed(object sender, PointerEventArgs e)
        {
            Diff_MouseDown(sender, e);
            if (dragRow >= 0) e.Pointer.Capture(null);
        }

        void Refs_Pressed(object sender, PointerPressedEventArgs e) { Refs_MouseDown(sender, e); }
        void Chip_Pressed(object sender, PointerPressedEventArgs e) { if (IsLeft(e)) Chip_MouseDown(sender, e); }
        void Build_Pressed(object sender, PointerPressedEventArgs e) { if (IsLeft(e)) Build_MouseDown(sender, e); }
        void Tab_Released(object sender, PointerReleasedEventArgs e) { Tab_MouseUp(sender, e); }

        internal static ScrollViewer FindScroll(AvaloniaObject o) { return ScrollViewer.Of((Visual)o); }

        static AvaloniaObject VisualOf(object source) { return source as Visual; }

        static bool InButton(object o) { return o is Visual && ((Visual)o).FindAncestorOfType<Button>(true) != null; }

        static bool InNumbers(object source)
        {
            for (var v = source as Visual; v != null && !(v is ListBoxItem); v = v.GetVisualParent())
                if (v is Control && (((Control)v).Tag as string) == "numbers") return true;
            return false;
        }

        static TextBlock CodeBox(Visual o) { return o.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => DiffText.GetLine(t) != null); }

        /// <summary>The position in the text that is nearest to a point of the list.</summary>
        Place PlaceAt(ListBox list, Point p)
        {
            var column = (List<DiffLine>)list.ItemsSource;
            list.UpdateLayout();
            ScrollViewer sv = FindScroll(list);
            int first = Math.Max(0, Math.Min(column.Count - 1, (int)sv.VerticalOffset));
            Control box = list.ContainerFromIndex(first);
            if (box == null) return new Place { Row = first };
            int row = first + (int)Math.Floor((p.Y - box.TranslatePoint(new Point(), list).Y) / box.Bounds.Height);
            row = Math.Max(first, Math.Min(row, Math.Min(column.Count, first + (int)Math.Ceiling(sv.ViewportHeight)) - 1));
            box = list.ContainerFromIndex(row);
            TextBlock text = box == null ? null : CodeBox(box);
            if (text == null) return new Place { Row = row };
            double x = list.TranslatePoint(p, text).X;
            int col = 0;
            if (x > 0)
            {
                var hit = text.TextLayout.HitTestPoint(new Point(x, text.Bounds.Height / 2)).CharacterHit;
                col = hit.FirstCharacterIndex + hit.TrailingLength;
            }
            DiffLine l = column[row];
            return new Place { Row = row, Col = Math.Max(l.Prefix, Math.Min(l.Text.Length, col)) };
        }

        /// <summary>The element that shows an item of a list; null if it is not on screen.</summary>
        internal static Control BoxOf(ItemsControl list, object item) { return item == null ? null : list.ContainerFromItem(item); }
        internal static Control BoxAt(ItemsControl list, int index) { return list.ContainerFromIndex(index); }

        /// <summary>Lets a menu close before its action starts.</summary>
        static Task MenuClosed() { return Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background).GetTask(); }

        static void OpenMenu(ContextMenu m)
        {
            if (m.Placement == PlacementMode.Bottom) m.Placement = PlacementMode.BottomEdgeAlignedLeft;
            m.Open(m.PlacementTarget);
        }

        static bool Types(Key key, bool shift, char c) { return System.Windows.Input.Keyboard.Symbol == c.ToString(); }

        /// <summary>Marks a button whose view or option is on.</summary>
        internal static void MarkOn(Button b, bool on) { b.Classes.Set("on", on); }

        /// <summary>How far the wheel was turned, in the unit of Windows.</summary>
        static double Turned(PointerWheelEventArgs e) { return 120 * (e.Delta.X != 0 ? e.Delta.X : e.Delta.Y); }

        /// <summary>Rebuilds the rows of all lists and draws everything again that takes its colors from code.</summary>
        static void Recolor(Visual o)
        {
            var list = o as ItemsControl;
            if (list != null && list.ItemsSource != null)
            {
                ScrollViewer sv = FindScroll(list);
                double x = sv == null ? 0 : sv.HorizontalOffset, y = sv == null ? 0 : sv.VerticalOffset;
                var template = list.ItemTemplate;
                list.ItemTemplate = null;
                list.ItemTemplate = template;
                if (sv == null) return;
                sv.ScrollToHorizontalOffset(x);
                sv.ScrollToVerticalOffset(y);
                return;
            }
            if (o is ImageCompare || o is ResultBack) o.InvalidateVisual();
            foreach (Visual v in o.GetVisualChildren().ToList()) Recolor(v);
        }

        static bool CursorOver(Control e)
        {
            PixelPoint? at = System.Windows.Input.Mouse.OnScreen;
            if (at == null || TopLevel.GetTopLevel(e) == null) return false;
            Point p = e.PointToClient(at.Value);
            return p.X >= 0 && p.Y >= 0 && p.X < e.Bounds.Width && p.Y < e.Bounds.Height;
        }

        /// <summary>Scrolling goes to the graph, unless the list itself is long enough to scroll.</summary>
        void LabelList_MouseWheel(object sender, PointerWheelEventArgs e)
        {
            ScrollViewer own = FindScroll(LabelList), graph = FindScroll(Commits);
            if (own != null && own.ScrollableHeight > 0) return;
            e.Handled = true;
            HideLabels();
            if (graph != null) graph.ScrollToVerticalOffset(graph.VerticalOffset - 3 * e.Delta.Y);
        }

        /// <summary>A starter is shown in its folder instead, because opening it would run a program.</summary>
        void OpenFile(FileItem f)
        {
            string p = repo.FullPath(f.Path);
            if (p.EndsWith(".desktop", StringComparison.OrdinalIgnoreCase)) ShowInFolder(f);
            else Start("xdg-open", p);
        }

        async void ShowInFolder(FileItem f)
        {
            string p = repo.FullPath(f.Path);
            while (!File.Exists(p) && !Directory.Exists(p)) p = Path.GetDirectoryName(p);
            string uri = "file://" + string.Join("/", p.Split('/').Select(Uri.EscapeDataString));
            Process ask = Start("dbus-send", "--session", "--print-reply", "--dest=org.freedesktop.FileManager1", "--type=method_call",
                "/org/freedesktop/FileManager1", "org.freedesktop.FileManager1.ShowItems", "array:string:" + uri, "string:");
            if (ask != null) await ask.WaitForExitAsync();
            if (ask == null || ask.ExitCode != 0) Start("xdg-open", Directory.Exists(p) ? p : Path.GetDirectoryName(p));
        }

        Process Start(string program, params string[] args)
        {
            var i = new ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string a in args) i.ArgumentList.Add(a);
            try { return Process.Start(i); }
            catch (System.ComponentModel.Win32Exception)
            {
                if (program == "xdg-open") ShowError("Files cannot be opened because the program xdg-open is missing.\nIt is in the package xdg-utils.");
                return null;
            }
        }

        void RememberWindow() { if (WindowState == WindowState.Normal) normal = new PixelRect(Position, new PixelSize((int)Width, (int)Height)); }

        void SaveWindow()
        {
            RememberWindow();
            if (normal.Width > 0) Settings.Set("window", Pack(normal.X, normal.Y, normal.Width, normal.Height, WindowState == WindowState.Maximized ? 1 : 0));
        }

        /// <param name="w">Left, top, width, height, and 1 if the window was maximized.</param>
        void RestoreWindow(double[] w)
        {
            Width = Math.Max(MinWidth, w[2]);
            Height = Math.Max(MinHeight, w[3]);
            var title = new PixelRect((int)w[0], (int)w[1], (int)Width, 32);
            if (Screens.All.Any(s => s.WorkingArea.Intersect(title).Width >= 150 && s.WorkingArea.Intersect(title).Height >= 20))
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Position = title.Position;
            }
            normal = new PixelRect((int)w[0], (int)w[1], (int)Width, (int)Height);
            if (w[4] == 1) WindowState = WindowState.Maximized;
        }

        /// <summary>Shows an error that no other place has handled.</summary>
        internal void ShowCrash(Exception ex) { ShowError("Unexpected error: " + ex); }
    }

    public partial class RebaseDialog
    {
        /// <summary>Only for the XAML loader.</summary>
        public RebaseDialog() { InitializeComponent(); }

        partial void Wire()
        {
            Rows.PointerMoved += (s, e) => Rows_MouseMove(Rows, e);
            Rows.PointerReleased += (s, e) => { if (e.InitialPressMouseButton == MouseButton.Left) Rows_MouseUp(Rows, e); };
            Rows.PointerCaptureLost += (s, e) => { if (e.Source == Rows) dragged = null; };
        }
    }

    public partial class UpdateNote
    {
        const double Edge = 12;

        /// <summary>Only for the XAML loader.</summary>
        public UpdateNote() { InitializeComponent(); }

        void Place()
        {
            var screen = Screens.Primary ?? Screens.All.FirstOrDefault();
            if (screen == null) return;
            PixelRect free = screen.WorkingArea;
            Position = new PixelPoint(free.Right - (int)((Bounds.Width + Edge) * screen.Scaling), free.Bottom - (int)((Bounds.Height + Edge) * screen.Scaling));
        }
    }

    public partial class InputDialog
    {
        /// <summary>Only for the XAML loader.</summary>
        public InputDialog() { InitializeComponent(); }
    }
}
