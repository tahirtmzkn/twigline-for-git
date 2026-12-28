using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Twigline
{
    /// <summary>The columns of the commit graph: their widths, and which ones are shown. The commit message takes the rest of the room.</summary>
    public partial class MainWindow
    {
        const string RefKey = "ref", GraphKey = "graph", MessageKey = "message", AuthorKey = "author", DateKey = "date", BuildKey = "build", ShaKey = "sha";

        /// <summary>A column is only shown if the message keeps this width. For a column the user has chosen the smaller one is enough.</summary>
        const double RoomyMessage = 260, SmallMessage = 120;

        /// <summary>A narrower graph column has an icon as its title. As the last column it shares its room with the button for the columns.</summary>
        const double GraphTitleWidth = 56;

        /// <summary>How far the line between two columns is from the text of the right one, and how far that text is from the graph or the edge of the panel.</summary>
        const double TextGap = 5.5, TextInset = 8;

        class GraphColumn
        {
            public string Key, Name;
            public double Default, Min, Width;
            public bool Hidden, Chosen;

            /// <summary>There is nothing to show in it.</summary>
            public bool Absent;

            /// <summary>Whether it is on screen. It is not if it is hidden or absent, or if there is no room for it.</summary>
            public bool Visible;
            public FrameworkElement Head, Grip;
        }

        /// <summary>From left to right.</summary>
        List<GraphColumn> columns;

        GraphColumn ColumnOf(string key) { return columns.First(c => c.Key == key); }

        void LoadColumns()
        {
            columns = new List<GraphColumn>
            {
                new GraphColumn { Key = RefKey, Name = "Branch / tag", Default = 170, Min = 60, Head = HRef, Grip = RefGrip },
                new GraphColumn { Key = GraphKey, Name = "Graph", Default = 120, Min = GraphPlace.Pad * 2, Head = HGraph, Grip = GraphGrip },
                new GraphColumn { Key = MessageKey, Name = "Commit message", Visible = true, Head = MessageHead },
                new GraphColumn { Key = AuthorKey, Name = "Author", Default = 112, Min = 48, Head = HAuthor, Grip = AuthorGrip },
                new GraphColumn { Key = DateKey, Name = "Date", Default = 92, Min = 40, Head = HDate, Grip = DateGrip },
                new GraphColumn { Key = BuildKey, Name = "Build", Default = 56, Min = 28, Absent = true, Head = HBuild, Grip = BuildGrip },
                new GraphColumn { Key = ShaKey, Name = "SHA", Default = 64, Min = 40, Head = HSha, Grip = ShaGrip }
            };
            foreach (GraphColumn c in columns) c.Width = c.Default;
            OrderColumns((Settings.Get("columnorder") ?? "").Split(';'));
            double[] saved = Unpack("columns", 3), build = Unpack("buildcolumn", 1);
            if (build != null) ColumnOf(BuildKey).Width = build[0];
            if (saved == null) return;
            ColumnOf(AuthorKey).Width = saved[0];
            ColumnOf(DateKey).Width = saved[1];
            ColumnOf(ShaKey).Width = saved[2];
            foreach (GraphColumn c in columns) c.Width = Math.Max(c.Min, Math.Min(c.Width, 500));
            string[] hidden = (Settings.Get("hiddencolumns") ?? "").Split(';'), chosen = (Settings.Get("chosencolumns") ?? "").Split(';');
            foreach (GraphColumn c in columns)
            {
                c.Hidden = hidden.Contains(c.Key);
                c.Chosen = chosen.Contains(c.Key);
            }
        }

        void SaveColumns()
        {
            try
            {
                Settings.Set("columns", Pack(ColumnOf(AuthorKey).Width, ColumnOf(DateKey).Width, ColumnOf(ShaKey).Width));
                Settings.Set("buildcolumn", Pack(ColumnOf(BuildKey).Width));
                Settings.Set("columnorder", string.Join(";", columns.Select(c => c.Key)));
                Settings.Set("hiddencolumns", string.Join(";", columns.Where(c => c.Hidden).Select(c => c.Key)));
                Settings.Set("chosencolumns", string.Join(";", columns.Where(c => c.Chosen).Select(c => c.Key)));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        double SpaceOf(GraphColumn c) { return c.Hidden || c.Absent ? 0 : c.Key == AuthorKey ? c.Width + HAvatar.Width : c.Width; }

        static bool IsText(GraphColumn c) { return c.Key != RefKey && c.Key != GraphKey && c.Key != MessageKey; }

        /// <summary>Hides the SHA, then the author, the date and the build while the commit message would get too little room.</summary>
        void FitColumns()
        {
            double room = Header.ActualWidth;
            bool hadBuild = ColumnOf(BuildKey).Visible;
            foreach (GraphColumn c in BlockOf(ColumnOf(RefKey)))
            {
                c.Visible = !c.Hidden;
                room -= SpaceOf(c);
            }
            GraphColumn[] optional = { ColumnOf(ShaKey), ColumnOf(AuthorKey), ColumnOf(DateKey), ColumnOf(BuildKey) };
            for (int i = 0; i < optional.Length; i++)
                optional[i].Visible = SpaceOf(optional[i]) > 0 && room - optional.Skip(i).Sum(c => SpaceOf(c)) >= (optional[i].Chosen ? SmallMessage : RoomyMessage);
            SizeColumns();
            bool titled = ColumnOf(GraphKey).Width >= GraphTitleWidth + (columns.Last(c => c.Visible).Key == GraphKey ? ColumnsBtn.ActualWidth : 0);
            HGraphText.Visibility = Vis(titled);
            HGraphIcon.Visibility = Vis(!titled);
            if (hadBuild || !ColumnOf(BuildKey).Visible) return;
            buildDelay.Stop();
            buildDelay.Start();
        }

        /// <summary>A column with text keeps a distance if it is the first one or comes after the graph.</summary>
        void SizeColumns()
        {
            GraphColumn previous = null;
            for (int i = 0; i < columns.Count; i++)
            {
                GraphColumn c = columns[i];
                bool message = c.Key == MessageKey;
                double inset = IsText(c) && (previous == null || previous.Key == GraphKey) ? TextInset : 0;
                Header.ColumnDefinitions[i].MinWidth = message ? 80 : 0;
                Header.ColumnDefinitions[i].Width = message ? new GridLength(1, GridUnitType.Star) : new GridLength(c.Visible ? SpaceOf(c) + inset : 0);
                if (c.Visible) previous = c;
                if (message) continue;
                c.Head.Margin = new Thickness(inset, 0, 0, 0);
                c.Grip.Margin = IsLeftOfMessage(c) ? new Thickness(0, 0, IsText(c) ? 1 : -4, 0) : new Thickness(IsText(c) && inset == 0 ? -10 : -5, 0, 0, 0);
                c.Grip.Visibility = Vis(c.Visible);
            }
        }

        /// <summary>From now on the columns on screen stay there when the message gets narrower, and the SHA does not appear by itself.</summary>
        void KeepVisible()
        {
            foreach (GraphColumn c in columns.Where(c => c.Visible && c.Key != MessageKey)) c.Chosen = true;
            GraphColumn sha = ColumnOf(ShaKey);
            if (!sha.Visible && !sha.Chosen) sha.Hidden = true;
        }

        /// <summary>Moves the edge of a column. A column on the right takes the room from the one before it, or from the message.</summary>
        void ResizeColumn(string key, double dx)
        {
            GraphColumn c = ColumnOf(key);
            KeepVisible();
            double spare = Math.Max(0, MessageHead.ActualWidth - SmallMessage);
            if (IsLeftOfMessage(c)) c.Width += Math.Max(c.Min - c.Width, Math.Min(dx, spare));
            else
            {
                GraphColumn before = columns.TakeWhile(x => x != c).LastOrDefault(x => x.Visible);
                dx = Math.Min(dx, c.Width - c.Min);
                dx = Math.Max(dx, before.Key == MessageKey ? -spare : before.Min - before.Width);
                c.Width -= dx;
                if (before.Key != MessageKey) before.Width += dx;
            }
            FitColumns();
        }

        void Column_DragDelta(object sender, DragDeltaEventArgs e) { ResizeColumn((string)((FrameworkElement)sender).Tag, e.HorizontalChange); }

        void Column_DragCompleted(object sender, DragCompletedEventArgs e) { SaveColumns(); }

        void Columns_Click(object sender, RoutedEventArgs e) { OpenColumnMenu((UIElement)sender, PlacementMode.Bottom); }

        void Header_RightClick(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            OpenColumnMenu((UIElement)sender, PlacementMode.MousePoint);
        }

        /// <summary>The menu stays open, so that several columns can be changed at once.</summary>
        void OpenColumnMenu(UIElement at, PlacementMode placement)
        {
            var m = new ContextMenu { PlacementTarget = at, Placement = placement };
            foreach (GraphColumn column in columns.Where(x => x.Key != MessageKey && (x.Hidden || !x.Absent)))
            {
                GraphColumn c = column;
                MenuItem i = AddItem(m, c.Name, (Func<Task>)null);
                i.IsCheckable = i.StaysOpenOnClick = true;
                i.IsChecked = c.Visible;
                i.Click += (s, e) => { ShowColumn(c.Key, !c.Visible); i.IsChecked = c.Visible; };
            }
            AddLine(m);
            AddItem(m, "Reset columns", () => ResetColumns());
            OpenMenu(m);
        }

        void ShowColumn(string key, bool show)
        {
            GraphColumn c = ColumnOf(key);
            KeepVisible();
            c.Hidden = !show;
            c.Chosen = show;
            HideLabels();
            FitColumns();
            SaveColumns();
            if (show && key == BuildKey) { Task builds = AskBuildsAsync(); }
            if (show && !c.Visible && !c.Absent) StatusText.Text = "There is not enough room for this column. Make the window wider or another column narrower.";
        }

        void ResetColumns()
        {
            foreach (GraphColumn c in columns)
            {
                c.Hidden = c.Chosen = false;
                if (c.Key != GraphKey) c.Width = c.Default;
            }
            OrderColumns(DefaultOrder);
            FitGraphColumn();
            SaveColumns();
            FitColumns();
        }

        /// <summary>Makes the graph as wide as its lines need.</summary>
        void FitGraphColumn()
        {
            if (snap == null) return;
            ColumnOf(GraphKey).Width = Math.Max(ColumnOf(GraphKey).Min, Math.Min(GraphPlace.Pad * 2 + Math.Max(1, snap.LaneCount - 1) * GraphPlace.LaneW, 300));
            FitColumns();
        }
    }
}
