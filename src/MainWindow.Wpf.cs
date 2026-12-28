using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace Twigline
{
    /// <summary>What the window needs from WPF and Windows. The Linux version has its own file for this; the other MainWindow files are used by both.</summary>
    public partial class MainWindow
    {
        bool signingOut;

        partial void Wire() { Application.Current.SessionEnding += (s, e) => signingOut = true; }

        /// <summary>While Windows shuts down no other window can open.</summary>
        bool ByUser(System.ComponentModel.CancelEventArgs e) { return !signingOut; }

        internal static ScrollViewer FindScroll(DependencyObject o)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
            {
                DependencyObject c = VisualTreeHelper.GetChild(o, i);
                ScrollViewer s = c as ScrollViewer ?? FindScroll(c);
                if (s != null) return s;
            }
            return null;
        }

        /// <summary>Text with several colors consists of parts that are not visuals. For such a part this returns the text box it is in.</summary>
        static DependencyObject VisualOf(object source)
        {
            var d = source as DependencyObject;
            while (d is FrameworkContentElement) d = ((FrameworkContentElement)d).Parent;
            return d;
        }

        static bool InButton(object o)
        {
            for (DependencyObject d = VisualOf(o); d is Visual; d = VisualTreeHelper.GetParent(d))
                if (d is Button) return true;
            return false;
        }

        static bool InNumbers(object source)
        {
            for (DependencyObject d = VisualOf(source); d is Visual && !(d is ListBoxItem); d = VisualTreeHelper.GetParent(d))
                if (d is FrameworkElement && (((FrameworkElement)d).Tag as string) == "numbers") return true;
            return false;
        }

        static TextBlock CodeBox(DependencyObject o)
        {
            var t = o as TextBlock;
            if (t != null) return DiffText.GetLine(t) != null ? t : null;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
            {
                TextBlock found = CodeBox(VisualTreeHelper.GetChild(o, i));
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>The position in the text that is nearest to a point of the list.</summary>
        Place PlaceAt(ListBox list, Point p)
        {
            var column = (List<DiffLine>)list.ItemsSource;
            list.UpdateLayout();
            ScrollViewer sv = FindScroll(list);
            int first = Math.Max(0, Math.Min(column.Count - 1, (int)sv.VerticalOffset));
            var box = (FrameworkElement)list.ItemContainerGenerator.ContainerFromIndex(first);
            if (box == null) return new Place { Row = first };
            int row = first + (int)Math.Floor((p.Y - box.TranslatePoint(new Point(), list).Y) / box.ActualHeight);
            row = Math.Max(first, Math.Min(row, Math.Min(column.Count, first + (int)Math.Ceiling(sv.ViewportHeight)) - 1));
            box = (FrameworkElement)list.ItemContainerGenerator.ContainerFromIndex(row);
            TextBlock text = box == null ? null : CodeBox(box);
            if (text == null) return new Place { Row = row };
            Point at = list.TranslatePoint(p, text);
            int col = at.X <= 0 ? 0 : new TextRange(text.ContentStart, text.GetPositionFromPoint(new Point(at.X, text.ActualHeight / 2), true)).Text.Length;
            DiffLine l = column[row];
            return new Place { Row = row, Col = Math.Max(l.Prefix, Math.Min(l.Text.Length, col)) };
        }

        /// <summary>The element that shows an item of a list; null if it is not on screen.</summary>
        internal static FrameworkElement BoxOf(ItemsControl list, object item) { return list.ItemContainerGenerator.ContainerFromItem(item) as FrameworkElement; }
        internal static FrameworkElement BoxAt(ItemsControl list, int index) { return list.ItemContainerGenerator.ContainerFromIndex(index) as FrameworkElement; }

        /// <summary>Lets a menu close before its action starts. WPF does that by itself.</summary>
        static Task MenuClosed() { return Task.FromResult(0); }

        static void OpenMenu(ContextMenu m) { m.IsOpen = true; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern short VkKeyScan(char c);

        static bool Types(Key key, bool shift, char c)
        {
            short scan = VkKeyScan(c);
            return scan != -1 && (scan & 0xFF) == KeyInterop.VirtualKeyFromKey(key) && scan >> 8 == (shift ? 1 : 0);
        }

        /// <summary>Marks a button whose view or option is on.</summary>
        internal static void MarkOn(Button b, bool on)
        {
            if (on) b.SetResourceReference(BackgroundProperty, "Sel");
            else b.Background = Brushes.Transparent;
        }

        /// <summary>How far the wheel was turned.</summary>
        static double Turned(MouseWheelEventArgs e) { return e.Delta; }

        /// <summary>Rebuilds the rows of all lists and draws everything again that takes its colors from code.</summary>
        static void Recolor(DependencyObject o)
        {
            var list = o as ItemsControl;
            if (list != null && list.ItemsSource != null)
            {
                ScrollViewer sv = FindScroll(list);
                double x = sv == null ? 0 : sv.HorizontalOffset, y = sv == null ? 0 : sv.VerticalOffset;
                list.Items.Refresh();
                if (sv == null) return;
                sv.ScrollToHorizontalOffset(x);
                sv.ScrollToVerticalOffset(y);
                return;
            }
            if (o is ImageCompare || o is ResultBack) ((UIElement)o).InvalidateVisual();
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) Recolor(VisualTreeHelper.GetChild(o, i));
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

        void OpenFile(FileItem f)
        {
            string p = repo.FullPath(f.Path);
            string run = Environment.GetEnvironmentVariable("PATHEXT") + ";.PS1;.PSM1;.LNK;.URL;.REG;.SCR;.HTA;.MSI;.JAR;.PY;.PYW;";
            bool risky = run.ToUpperInvariant().Split(';').Contains(Path.GetExtension(p).ToUpperInvariant());
            try
            {
                if (risky) Process.Start("notepad.exe", "\"" + p + "\"");
                else Process.Start(new ProcessStartInfo(p) { UseShellExecute = true });
            }
            catch (System.ComponentModel.Win32Exception) { Process.Start("notepad.exe", "\"" + p + "\""); }
        }

        void ShowInFolder(FileItem f)
        {
            string p = repo.FullPath(f.Path);
            while (!File.Exists(p) && !Directory.Exists(p)) p = Path.GetDirectoryName(p);
            Process.Start("explorer.exe", "/select,\"" + p + "\"");
        }

        void SaveWindow()
        {
            Rect r = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
            if (!r.IsEmpty) Settings.Set("window", Pack(r.Left, r.Top, r.Width, r.Height, WindowState == WindowState.Maximized ? 1 : 0));
        }

        /// <param name="w">Left, top, width, height, and 1 if the window was maximized.</param>
        void RestoreWindow(double[] w)
        {
            Width = Math.Max(MinWidth, w[2]);
            Height = Math.Max(MinHeight, w[3]);
            var title = new Rect(w[0], w[1], Width, 32);
            title.Intersect(new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight));
            if (!title.IsEmpty && title.Width >= 150 && title.Height >= 20)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = w[0];
                Top = w[1];
            }
            if (w[4] == 1) WindowState = WindowState.Maximized;
        }
    }

    public partial class UpdateNote
    {
        const double Edge = 12;

        void Place()
        {
            Rect free = SystemParameters.WorkArea;
            Left = free.Right - ActualWidth - Edge;
            Top = free.Bottom - ActualHeight - Edge;
        }
    }
}
