using System;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Twigline
{
    /// <summary>Draws the graph segment of a single commit row, like the control of the same name in the Windows version.</summary>
    public class GraphCell : Control
    {
        const double R = GraphPlace.R, Corner = 8, FadedLine = 0.2, FadedNode = 0.3, EdgeW = 2, Bleed = 1;

        public static readonly StyledProperty<CommitRow> RowProperty = AvaloniaProperty.Register<GraphCell, CommitRow>("Row");
        public CommitRow Row { get { return GetValue(RowProperty); } set { SetValue(RowProperty, value); } }

        public static readonly StyledProperty<Highlight> HighlightProperty = AvaloniaProperty.Register<GraphCell, Highlight>("Highlight");
        public Highlight Highlight { get { return GetValue(HighlightProperty); } set { SetValue(HighlightProperty, value); } }

        /// <summary>The zoom of the text size. A change draws the lines again, because their ends depend on it.</summary>
        public static readonly StyledProperty<ITransform> ZoomProperty = AvaloniaProperty.Register<GraphCell, ITransform>("Zoom");
        public ITransform Zoom { get { return GetValue(ZoomProperty); } set { SetValue(ZoomProperty, value); } }

        /// <summary>Whether the row is selected. Its band is stronger then.</summary>
        public static readonly StyledProperty<bool> SelectedProperty = AvaloniaProperty.Register<GraphCell, bool>("Selected");
        public bool Selected { get { return GetValue(SelectedProperty); } set { SetValue(SelectedProperty, value); } }

        /// <summary>Whether the commit does not fit the search or the author filter. The lines stay as they are.</summary>
        public static readonly StyledProperty<bool> DimmedProperty = AvaloniaProperty.Register<GraphCell, bool>("Dimmed");
        public bool Dimmed { get { return GetValue(DimmedProperty); } set { SetValue(DimmedProperty, value); } }

        static readonly Themed<Pen>[] Solid = Palette.Lane.Select(b => MakePen(b, 2, false)).ToArray();
        static readonly Themed<Pen>[] Dashed = Palette.Lane.Select(b => MakePen(b, 2, true)).ToArray();
        static readonly Themed<Pen>[] Link = Palette.LaneDim.Select(b => MakePen(b, 1.5, false)).ToArray();
        static readonly Themed<Pen> HeadRing = MakePen(Palette.Brush("#FFFFFF", "#1F2430"), 2, false);
        static readonly Themed<SolidColorBrush> Bg = Palette.Brush("#1C1E26", "#FFFFFF");
        static readonly Typeface Face = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);

        static GraphCell() { AffectsRender<GraphCell>(RowProperty, HighlightProperty, SelectedProperty, DimmedProperty, ZoomProperty); }

        static Themed<Pen> MakePen(Themed<SolidColorBrush> b, double w, bool dash)
        {
            return b.Select(x => new Pen(x, w, dash ? new DashStyle(new double[] { 2, 2 }, 0) : null));
        }

        /// <summary>Whether a row ends between two pixels of the screen because of the text size. The lines then go a bit further, so that they have no gaps.</summary>
        double Overlap { get { double end = Bounds.Height * AppTheme.Size / 100 * (TopLevel.GetTopLevel(this)?.RenderScaling ?? 1); return Math.Abs(end - Math.Round(end)) < 0.01 ? 0 : Bleed; } }

        public override void Render(DrawingContext dc)
        {
            CommitRow row = Row;
            if (row == null) return;
            double h = Bounds.Height, mid = h / 2;
            var place = new GraphPlace(row, Bounds.Width);
            double cx = place.Node;
            Highlight on = Highlight;
            bool faded = Dimmed || (on != null && !on.Has(row));

            dc.FillRectangle(Brushes.Transparent, new Rect(0, 0, Bounds.Width, h));
            using (dc.PushClip(new Rect(0, -2 * Bleed, Bounds.Width, h + 4 * Bleed)))
            {
                using (dc.PushOpacity(faded ? FadedLine : 1)) DrawBand(dc, row, cx);
                if (row.MainLabel != null)
                    using (dc.PushOpacity(faded ? FadedLine : 1)) dc.DrawLine((Pen)Link[row.MainLabel.Color], new Point(0, mid), new Point(cx, mid));
                using (dc.PushClip(new Rect(0, -2 * Bleed, place.LinesEnd, h + 4 * Bleed)))
                {
                    if (on != null)
                        using (dc.PushOpacity(FadedLine)) DrawLines(dc, row, s => !on.Has(s));
                    DrawLines(dc, row, s => on == null || on.Has(s));
                }
                if (faded) dc.DrawEllipse((SolidColorBrush)Bg, null, new Point(cx, mid), row.Parents.Length > 1 ? 5.5 : R, row.Parents.Length > 1 ? 5.5 : R);
                using (dc.PushOpacity(faded ? FadedNode : 1)) DrawNode(dc, row, new Point(cx, mid));
            }
        }

        /// <summary>A band in the color of the lane leads from the commit to its message.</summary>
        void DrawBand(DrawingContext dc, CommitRow row, double cx)
        {
            if (row.IsWip) return;
            int lane = row.Column % Palette.Lane.Length;
            double end = Bounds.Width - EdgeW, h = Bounds.Height - 2;
            if (cx < end) dc.FillRectangle((SolidColorBrush)(Selected ? Palette.LaneDim : Palette.LaneBand)[lane], new Rect(cx, 1, end - cx, h));
            if (end > 0) dc.FillRectangle((SolidColorBrush)Palette.Lane[lane], new Rect(end, 1, EdgeW, h));
        }

        void DrawLines(DrawingContext dc, CommitRow row, Func<Seg, bool> which)
        {
            double h = Bounds.Height, mid = h / 2, cx = GraphPlace.X(row.Column), over = Overlap;
            foreach (Seg s in row.Segs.Where(which))
            {
                int lane = s.Kind == SegKind.Out ? s.To : s.From;
                Pen pen = (s.Dashed ? Dashed : Solid)[lane % Palette.Lane.Length];
                double x = GraphPlace.X(lane), end = s.Kind == SegKind.In ? -over : h + over;
                if (s.Kind == SegKind.Pass) dc.DrawLine(pen, new Point(x, -over), new Point(x, h + over));
                else if (x == cx) dc.DrawLine(pen, new Point(x, end), new Point(x, mid));
                else dc.DrawGeometry(null, pen, Elbow(x, end, cx, mid));
            }
        }

        static void DrawNode(DrawingContext dc, CommitRow row, Point c)
        {
            int n = row.Column % Palette.Lane.Length;
            SolidColorBrush fill = Palette.Lane[n], back = Bg;
            Pen dashed = Dashed[n], line = Solid[n], ring = row.IsHead ? HeadRing : null;
            if (row.IsWip) dc.DrawEllipse(back, dashed, c, R - 1, R - 1);
            else if (row.Stash != null)
            {
                dc.DrawRectangle(back, dashed, new Rect(c.X - 9, c.Y - 9, 18, 18));
                dc.DrawLine(line, new Point(c.X - 4, c.Y - 2), new Point(c.X + 4, c.Y - 2));
                dc.DrawLine(line, new Point(c.X - 4, c.Y + 2), new Point(c.X + 4, c.Y + 2));
            }
            else if (row.Parents.Length > 1) dc.DrawEllipse(fill, ring, c, 5.5, 5.5);
            else
            {
                dc.DrawEllipse(fill, ring, c, R, R);
                var t = new FormattedText(row.Initials, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 9, Brushes.White);
                dc.DrawText(t, new Point(c.X - t.Width / 2, c.Y - t.Height / 2));
            }
        }

        /// <summary>Comes down the lane and joins the node horizontally with a rounded corner.</summary>
        static Geometry Elbow(double x, double yEnd, double cx, double mid)
        {
            double sx = cx > x ? 1 : -1, sy = yEnd < mid ? -1 : 1;
            var g = new StreamGeometry();
            using (StreamGeometryContext o = g.Open())
            {
                o.BeginFigure(new Point(x, yEnd), false);
                o.LineTo(new Point(x, mid + sy * Corner));
                o.QuadraticBezierTo(new Point(x, mid), new Point(x + sx * Corner, mid));
                o.LineTo(new Point(cx, mid));
                o.EndFigure(false);
            }
            return g;
        }
    }
}
