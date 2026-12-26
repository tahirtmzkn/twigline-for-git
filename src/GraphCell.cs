using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Twigline
{
    /// <summary>Draws the graph segment of a single commit row.</summary>
    public class GraphCell : FrameworkElement
    {
        public const double LaneW = 24, Pad = 16;
        const double R = 10, Corner = 8, FadedLine = 0.2, FadedNode = 0.3;

        public static readonly DependencyProperty RowProperty = DependencyProperty.Register(
            "Row", typeof(CommitRow), typeof(GraphCell),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public CommitRow Row
        {
            get { return (CommitRow)GetValue(RowProperty); }
            set { SetValue(RowProperty, value); }
        }

        public static readonly DependencyProperty HighlightProperty = DependencyProperty.Register(
            "Highlight", typeof(Highlight), typeof(GraphCell),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public Highlight Highlight
        {
            get { return (Highlight)GetValue(HighlightProperty); }
            set { SetValue(HighlightProperty, value); }
        }

        static readonly Pen[] Solid = Palette.Lane.Select(b => MakePen(b, 2, false)).ToArray();
        static readonly Pen[] Dashed = Palette.Lane.Select(b => MakePen(b, 2, true)).ToArray();
        static readonly Pen[] Link = Palette.LaneDim.Select(b => MakePen(b, 1.5, false)).ToArray();
        static readonly Pen HeadRing = MakePen(Brushes.White, 2, false);
        static readonly Brush Bg = Palette.Brush("#1C1E26");
        static readonly Typeface Face = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        public GraphCell() { ClipToBounds = true; }

        static Pen MakePen(Brush b, double w, bool dash)
        {
            var p = new Pen(b, w);
            if (dash) p.DashStyle = new DashStyle(new double[] { 2, 2 }, 0);
            p.Freeze();
            return p;
        }

        static double X(int lane) { return Pad + lane * LaneW; }

        /// <returns>The lane at this position; -1 between two lanes.</returns>
        public static int LaneAt(double x)
        {
            int lane = (int)Math.Round((x - Pad) / LaneW);
            return lane >= 0 && Math.Abs(x - X(lane)) <= R ? lane : -1;
        }

        protected override void OnRender(DrawingContext dc)
        {
            CommitRow row = Row;
            if (row == null) return;
            double h = ActualHeight, mid = h / 2, cx = X(row.Column);
            int n = Palette.Lane.Length;
            Highlight on = Highlight;
            bool faded = on != null && !on.Has(row);

            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, h));   // the mouse is also noticed next to a thin line
            if (faded) dc.PushOpacity(FadedLine);
            if (row.MainLabel != null) dc.DrawLine(Link[row.MainLabel.Color], new Point(0, mid), new Point(cx, mid));
            if (faded) dc.Pop();

            if (on != null)
            {
                dc.PushOpacity(FadedLine);
                DrawLines(dc, row, s => !on.Has(s));
                dc.Pop();
            }
            DrawLines(dc, row, s => on == null || on.Has(s));

            if (faded)
            {
                dc.DrawEllipse(Bg, null, new Point(cx, mid), row.Parents.Length > 1 ? 5.5 : R, row.Parents.Length > 1 ? 5.5 : R);   // hides the lines below
                dc.PushOpacity(FadedNode);
            }
            DrawNode(dc, row, new Point(cx, mid));
            if (faded) dc.Pop();
        }

        void DrawLines(DrawingContext dc, CommitRow row, Func<Seg, bool> which)
        {
            double h = ActualHeight, mid = h / 2, cx = X(row.Column);
            int n = Palette.Lane.Length;
            foreach (Seg s in row.Segs.Where(which))
            {
                int lane = s.Kind == SegKind.Out ? s.To : s.From;
                Pen pen = (s.Dashed ? Dashed : Solid)[lane % n];
                double x = X(lane);
                if (s.Kind == SegKind.Pass) dc.DrawLine(pen, new Point(x, 0), new Point(x, h));
                else
                {
                    double end = s.Kind == SegKind.In ? 0 : h;
                    if (x == cx) dc.DrawLine(pen, new Point(x, end), new Point(x, mid));
                    else dc.DrawGeometry(null, pen, Elbow(x, end, cx, mid));
                }
            }
        }

        static void DrawNode(DrawingContext dc, CommitRow row, Point c)
        {
            double cx = c.X, mid = c.Y;
            int n = Palette.Lane.Length;
            Brush fill = Palette.Lane[row.Column % n];
            if (row.IsWip) dc.DrawEllipse(Bg, Dashed[row.Column % n], c, R - 1, R - 1);
            else if (row.Stash != null)
            {
                // Stash: a small drawer inside a dashed box
                Pen edge = Dashed[row.Column % n], line = Solid[row.Column % n];
                dc.DrawRectangle(Bg, edge, new Rect(cx - 9, mid - 9, 18, 18));
                dc.DrawLine(line, new Point(cx - 4, mid - 2), new Point(cx + 4, mid - 2));
                dc.DrawLine(line, new Point(cx - 4, mid + 2), new Point(cx + 4, mid + 2));
            }
            else if (row.Parents.Length > 1) dc.DrawEllipse(fill, row.IsHead ? HeadRing : null, c, 5.5, 5.5);
            else
            {
                dc.DrawEllipse(fill, row.IsHead ? HeadRing : null, c, R, R);
#pragma warning disable 618
                var t = new FormattedText(row.Initials, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, 9, Brushes.White);
#pragma warning restore 618
                dc.DrawText(t, new Point(cx - t.Width / 2, mid - t.Height / 2));
            }
        }

        // Comes down the lane and joins the node horizontally with a rounded corner.
        static Geometry Elbow(double x, double yEnd, double cx, double mid)
        {
            double sx = cx > x ? 1 : -1, sy = yEnd < mid ? -1 : 1;
            var g = new StreamGeometry();
            using (var o = g.Open())
            {
                o.BeginFigure(new Point(x, yEnd), false, false);
                o.LineTo(new Point(x, mid + sy * Corner), true, false);
                o.QuadraticBezierTo(new Point(x, mid), new Point(x + sx * Corner, mid), true, false);
                o.LineTo(new Point(cx, mid), true, false);
            }
            g.Freeze();
            return g;
        }
    }
}
