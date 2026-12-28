using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Twigline
{
    /// <summary>The order of the columns of the commit graph. A column is moved by dragging its heading.</summary>
    public partial class MainWindow
    {
        static readonly string[] DefaultOrder = { RefKey, GraphKey, MessageKey, AuthorKey, DateKey, BuildKey, ShaKey };

        /// <summary>Columns that move together: a line leads from the labels to the commits in the graph.</summary>
        class ColumnBlock
        {
            public List<GraphColumn> Columns;
            public double Left, Right;
        }

        class ColumnDrag
        {
            public GraphColumn Column;
            public double Start;
            public bool Moving;

            /// <summary>False while the column would stay where it is.</summary>
            public bool Moves;

            /// <summary>The column that comes after the dropped one; null at the end.</summary>
            public GraphColumn Next;
        }

        ColumnDrag columnDrag;

        List<GraphColumn> BlockOf(GraphColumn c)
        {
            return c.Key == RefKey || c.Key == GraphKey ? new List<GraphColumn> { ColumnOf(RefKey), ColumnOf(GraphKey) } : new List<GraphColumn> { c };
        }

        bool IsLeftOfMessage(GraphColumn c) { return columns.IndexOf(c) < columns.IndexOf(ColumnOf(MessageKey)); }

        /// <summary>The blocks on screen, from left to right.</summary>
        List<ColumnBlock> ShownBlocks()
        {
            var blocks = new List<ColumnBlock>();
            double x = 0;
            for (int i = 0; i < columns.Count; i++)
            {
                double right = x + Header.ColumnDefinitions[i].ActualWidth;
                if (columns[i].Visible)
                {
                    ColumnBlock last = blocks.LastOrDefault();
                    if (last != null && BlockOf(last.Columns[0]).Contains(columns[i])) { last.Columns.Add(columns[i]); last.Right = right; }
                    else blocks.Add(new ColumnBlock { Columns = new List<GraphColumn> { columns[i] }, Left = x, Right = right });
                }
                x = right;
            }
            return blocks;
        }

        /// <summary>Uses a saved order only if every column is in it and the labels are next to the graph.</summary>
        void OrderColumns(string[] keys)
        {
            bool fits = keys.Length == columns.Count && columns.All(c => keys.Contains(c.Key)) && Array.IndexOf(keys, GraphKey) == Array.IndexOf(keys, RefKey) + 1;
            string[] order = fits ? keys : DefaultOrder;
            columns = columns.OrderBy(c => Array.IndexOf(order, c.Key)).ToList();
            PlaceColumns();
        }

        /// <summary>Puts the headings where their columns are. The rows follow the headings. The edge of a column is on the side of the message.</summary>
        void PlaceColumns()
        {
            for (int i = 0; i < columns.Count; i++)
            {
                GraphColumn c = columns[i];
                Grid.SetColumn(c.Head, i);
                if (c.Grip == null) continue;
                Grid.SetColumn(c.Grip, i);
                c.Grip.HorizontalAlignment = IsLeftOfMessage(c) ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            }
        }

        void MoveColumn(GraphColumn moved, GraphColumn next)
        {
            List<GraphColumn> block = BlockOf(moved);
            columns.RemoveAll(block.Contains);
            columns.InsertRange(next == null ? columns.Count : columns.IndexOf(BlockOf(next)[0]), block);
            PlaceColumns();
            HideLabels();
            FitColumns();
            SaveColumns();
        }

        void Header_MouseDown(object sender, MouseButtonEventArgs e) { StartColumnDrag(e.GetPosition(Header).X); }

        void StartColumnDrag(double x)
        {
            ColumnBlock at = ShownBlocks().FirstOrDefault(b => x >= b.Left && x < b.Right);
            if (at != null) columnDrag = new ColumnDrag { Column = at.Columns[0], Start = x };
        }

        void Header_MouseMove(object sender, MouseEventArgs e)
        {
            if (columnDrag == null) return;
            if (e.LeftButton != MouseButtonState.Pressed) { EndColumnDrag(); return; }
            double x = e.GetPosition(Header).X;
            if (!columnDrag.Moving && Math.Abs(x - columnDrag.Start) < SystemParameters.MinimumHorizontalDragDistance * 1.5) return;
            if (!columnDrag.Moving) HeaderBar.CaptureMouse();
            DragColumn(x);
        }

        /// <summary>Shows the heading under the mouse and a line where the column would go.</summary>
        void DragColumn(double x)
        {
            ColumnDrag d = columnDrag;
            List<GraphColumn> block = BlockOf(d.Column);
            if (!d.Moving)
            {
                d.Moving = true;
                foreach (GraphColumn c in block) c.Head.Opacity = 0.4;
                DragTitleText.Text = string.Join("  +  ", block.Where(c => c.Visible).Select(c => c.Name.ToUpperInvariant()));
                DropLayer.Visibility = Visibility.Visible;
                DropLayer.UpdateLayout();
            }
            List<ColumnBlock> all = ShownBlocks();
            int from = all.FindIndex(b => b.Columns.Contains(d.Column)), to = all.FindIndex(b => x < (b.Left + b.Right) / 2);
            if (to < 0) to = all.Count;
            d.Next = to == all.Count ? null : all[to].Columns[0];
            d.Moves = to != from && to != from + 1;

            double top = HeaderBar.TranslatePoint(new Point(), DropLayer).Y, width = DragTitle.ActualWidth;
            double line = d.Next == null ? all.Last().Right : all[to].Left;
            if (d.Next != null && IsText(d.Next) && line > 0) line -= TextGap;
            DragTitle.Margin = new Thickness(Math.Max(0, Math.Min(x - width / 2, DropLayer.ActualWidth - width)), top + 1, 0, 0);
            DropLine.Margin = new Thickness(Math.Max(0, line - DropLine.Width / 2), top, 0, 0);
            DropLine.Visibility = Vis(d.Moves);
        }

        void Header_MouseUp(object sender, MouseButtonEventArgs e) { DropColumn(); }

        void DropColumn()
        {
            ColumnDrag d = columnDrag;
            EndColumnDrag();
            if (d != null && d.Moves) MoveColumn(d.Column, d.Next);
        }

        void Header_LostCapture(object sender, MouseEventArgs e) { if (e.OriginalSource == HeaderBar) EndColumnDrag(); }

        void EndColumnDrag()
        {
            ColumnDrag d = columnDrag;
            columnDrag = null;
            if (d == null || !d.Moving) return;
            foreach (GraphColumn c in BlockOf(d.Column)) c.Head.Opacity = 1;
            DropLayer.Visibility = Visibility.Collapsed;
            HeaderBar.ReleaseMouseCapture();
        }
    }
}
