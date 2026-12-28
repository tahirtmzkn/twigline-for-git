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
        const string RefKey = "ref", GraphKey = "graph", AuthorKey = "author", DateKey = "date", BuildKey = "build", ShaKey = "sha";

        /// <summary>A column is only shown if the message keeps this width. For a column the user has chosen the smaller one is enough.</summary>
        const double RoomyMessage = 260, SmallMessage = 120;

        /// <summary>A narrower graph column has an icon as its title.</summary>
        const double GraphTitleWidth = 56;

        class GraphColumn
        {
            public string Key, Name;
            public double Default, Min, Width;
            public bool Hidden, Chosen, LeftOfMessage;

            /// <summary>There is nothing to show in it.</summary>
            public bool Absent;
            public ColumnDefinition Definition;
            public UIElement Grip;
            public bool Visible { get { return Definition.Width.Value > 0; } }
        }

        List<GraphColumn> columns;

        GraphColumn ColumnOf(string key) { return columns.First(c => c.Key == key); }

        void LoadColumns()
        {
            columns = new List<GraphColumn>
            {
                new GraphColumn { Key = RefKey, Name = "Branch / tag", Default = 170, Min = 60, LeftOfMessage = true, Definition = RefCol, Grip = RefGrip },
                new GraphColumn { Key = GraphKey, Name = "Graph", Default = 120, Min = GraphPlace.Pad * 2, LeftOfMessage = true, Definition = GraphCol, Grip = GraphGrip },
                new GraphColumn { Key = AuthorKey, Name = "Author", Default = 112, Min = 48, Definition = AuthorCol, Grip = AuthorGrip },
                new GraphColumn { Key = DateKey, Name = "Date", Default = 92, Min = 40, Definition = DateCol, Grip = DateGrip },
                new GraphColumn { Key = BuildKey, Name = "Build", Default = 56, Min = 28, Absent = true, Definition = BuildCol, Grip = BuildGrip },
                new GraphColumn { Key = ShaKey, Name = "SHA", Default = 64, Min = 40, Definition = ShaCol, Grip = ShaGrip }
            };
            foreach (GraphColumn c in columns) c.Width = c.Default;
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
                Settings.Set("hiddencolumns", string.Join(";", columns.Where(c => c.Hidden).Select(c => c.Key)));
                Settings.Set("chosencolumns", string.Join(";", columns.Where(c => c.Chosen).Select(c => c.Key)));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        double SpaceOf(GraphColumn c) { return c.Hidden || c.Absent ? 0 : c.Key == AuthorKey ? c.Width + HAvatar.Width : c.Width; }

        /// <summary>Hides the SHA, then the author, the date and the build while the commit message would get too little room.</summary>
        void FitColumns()
        {
            double room = Header.ActualWidth;
            foreach (GraphColumn c in columns.Where(c => c.LeftOfMessage))
            {
                Show(c, SpaceOf(c));
                room -= SpaceOf(c);
            }
            HGraphText.Visibility = Vis(ColumnOf(GraphKey).Width >= GraphTitleWidth);
            HGraphIcon.Visibility = Vis(ColumnOf(GraphKey).Width < GraphTitleWidth);
            GraphColumn[] optional = { ColumnOf(ShaKey), ColumnOf(AuthorKey), ColumnOf(DateKey), ColumnOf(BuildKey) };
            for (int i = 0; i < optional.Length; i++)
                Show(optional[i], room - optional.Skip(i).Sum(c => SpaceOf(c)) >= (optional[i].Chosen ? SmallMessage : RoomyMessage) ? SpaceOf(optional[i]) : 0);
        }

        /// <summary>From now on the columns on screen stay there when the message gets narrower, and the SHA does not appear by itself.</summary>
        void KeepVisible()
        {
            foreach (GraphColumn c in columns.Where(c => c.Visible)) c.Chosen = true;
            GraphColumn sha = ColumnOf(ShaKey);
            if (!sha.Visible && !sha.Chosen) sha.Hidden = true;
        }

        static void Show(GraphColumn c, double width)
        {
            c.Definition.Width = new GridLength(width);
            c.Grip.Visibility = Vis(width > 0);
        }

        /// <summary>Moves the edge of a column. A column on the right takes the room from the one before it, or from the message.</summary>
        void ResizeColumn(string key, double dx)
        {
            GraphColumn c = ColumnOf(key);
            KeepVisible();
            double spare = Math.Max(0, MessageHead.ActualWidth - SmallMessage);
            if (c.LeftOfMessage) c.Width += Math.Max(c.Min - c.Width, Math.Min(dx, spare));
            else
            {
                GraphColumn before = columns.TakeWhile(x => x != c).LastOrDefault(x => !x.LeftOfMessage && x.Visible);
                dx = Math.Min(dx, c.Width - c.Min);
                dx = Math.Max(dx, before == null ? -spare : before.Min - before.Width);
                c.Width -= dx;
                if (before != null) before.Width += dx;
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
            foreach (GraphColumn column in columns.Where(x => x.Hidden || !x.Absent))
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
