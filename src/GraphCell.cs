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
        const double R = GraphPlace.R, Corner = 8, FadedLine = 0.2, FadedNode = 0.3, EdgeW = 2;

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

        /// <summary>Whether the row is selected. Its band is stronger then.</summary>
        public static readonly DependencyProperty SelectedProperty = DependencyProperty.Register(
            "Selected", typeof(bool), typeof(GraphCell),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

        public bool Selected
        {
            get { return (bool)GetValue(SelectedProperty); }
            set { SetValue(SelectedProperty, value); }
        }

        /// <summary>Whether the commit does not fit the search or the author filter. The lines stay as they are.</summary>
        public static readonly DependencyProperty DimmedProperty = DependencyProperty.Register(
            "Dimmed", typeof(bool), typeof(GraphCell),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

        public bool Dimmed
        {
            get { return (bool)GetValue(DimmedProperty); }
            set { SetValue(DimmedProperty, value); }
        }

        static readonly Themed<Pen>[] Solid = Palette.Lane.Select(b => MakePen(b, 2, false)).ToArray();
        static readonly Themed<Pen>[] Dashed = Palette.Lane.Select(b => MakePen(b, 2, true)).ToArray();
        static readonly Themed<Pen>[] Link = Palette.LaneDim.Select(b => MakePen(b, 1.5, false)).ToArray();
        static readonly Themed<Pen> HeadRing = MakePen(Palette.Brush("#FFFFFF", "#1F2430"), 2, false);
        static readonly Themed<SolidColorBrush> Bg = Palette.Brush("#1C1E26", "#FFFFFF");
        static readonly Typeface Face = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        public GraphCell() { ClipToBounds = true; }

        static Themed<Pen> MakePen(Themed<SolidColorBrush> b, double w, bool dash) { return b.Select(x => MakePen(x, w, dash)); }

        static Pen MakePen(Brush b, double w, bool dash)
        {
            var p = new Pen(b, w);
            if (dash) p.DashStyle = new DashStyle(new double[] { 2, 2 }, 0);
            p.Freeze();
            return p;
        }

        /// <summary>Half a unit above and below the row stays visible. The lines go that far, so that they have no gaps if a row does not fill whole pixels.</summary>
        const double Bleed = 0.5;

        protected override Geometry GetLayoutClip(Size layoutSlotSize) { return new RectangleGeometry(new Rect(0, -Bleed, ActualWidth, ActualHeight + 2 * Bleed)); }

        /// <summary>Whether a row ends between two pixels of the screen because of the text size.</summary>
        double Overlap { get { return ActualHeight * AppTheme.Size % 100 == 0 ? 0 : Bleed; } }

        protected override void OnRender(DrawingContext dc)
        {
            CommitRow row = Row;
            if (row == null) return;
            double h = ActualHeight, mid = h / 2;
            var place = new GraphPlace(row, ActualWidth);
            double cx = place.Node;
            Highlight on = Highlight;
            bool faded = Dimmed || (on != null && !on.Has(row));

            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, h));
            if (faded) dc.PushOpacity(FadedLine);
            DrawBand(dc, row, cx);
            if (row.MainLabel != null) dc.DrawLine(Link[row.MainLabel.Color], new Point(0, mid), new Point(cx, mid));
            if (faded) dc.Pop();

            dc.PushClip(new RectangleGeometry(new Rect(0, -Bleed, place.LinesEnd, h + 2 * Bleed)));
            if (on != null)
            {
                dc.PushOpacity(FadedLine);
                DrawLines(dc, row, s => !on.Has(s));
                dc.Pop();
            }
            DrawLines(dc, row, s => on == null || on.Has(s));
            dc.Pop();

            if (faded)
            {
                dc.DrawEllipse(Bg, null, new Point(cx, mid), row.Parents.Length > 1 ? 5.5 : R, row.Parents.Length > 1 ? 5.5 : R);
                dc.PushOpacity(FadedNode);
            }
            DrawNode(dc, row, new Point(cx, mid));
            if (faded) dc.Pop();
        }

        /// <summary>A band in the color of the lane leads from the commit to its message.</summary>
        void DrawBand(DrawingContext dc, CommitRow row, double cx)
        {
            if (row.IsWip) return;
            int lane = row.Column % Palette.Lane.Length;
            double end = ActualWidth - EdgeW, h = ActualHeight - 2;
            if (cx < end) dc.DrawRectangle((Selected ? Palette.LaneDim : Palette.LaneBand)[lane], null, new Rect(cx, 1, end - cx, h));
            if (end > 0) dc.DrawRectangle(Palette.Lane[lane], null, new Rect(end, 1, EdgeW, h));
        }

        void DrawLines(DrawingContext dc, CommitRow row, Func<Seg, bool> which)
        {
            double h = ActualHeight, mid = h / 2, cx = GraphPlace.X(row.Column), over = Overlap;
            int n = Palette.Lane.Length;
            foreach (Seg s in row.Segs.Where(which))
            {
                int lane = s.Kind == SegKind.Out ? s.To : s.From;
                Pen pen = (s.Dashed ? Dashed : Solid)[lane % n];
                double x = GraphPlace.X(lane);
                if (s.Kind == SegKind.Pass) dc.DrawLine(pen, new Point(x, -over), new Point(x, h + over));
                else
                {
                    double end = s.Kind == SegKind.In ? -over : h + over;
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

        /// <summary>Comes down the lane and joins the node horizontally with a rounded corner.</summary>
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
