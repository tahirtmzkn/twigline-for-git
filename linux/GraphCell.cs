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
        public const double LaneW = 24, Pad = 16;
        const double R = 10, Corner = 8;

        public static readonly StyledProperty<CommitRow> RowProperty = AvaloniaProperty.Register<GraphCell, CommitRow>("Row");
        public CommitRow Row { get { return GetValue(RowProperty); } set { SetValue(RowProperty, value); } }

        static readonly Themed<Pen>[] Solid = Palette.Lane.Select(b => MakePen(b, 2, false)).ToArray();
        static readonly Themed<Pen>[] Dashed = Palette.Lane.Select(b => MakePen(b, 2, true)).ToArray();
        static readonly Themed<Pen>[] Link = Palette.LaneDim.Select(b => MakePen(b, 1.5, false)).ToArray();
        static readonly Themed<Pen> HeadRing = MakePen(Palette.Brush("#FFFFFF", "#1F2430"), 2, false);
        static readonly Themed<SolidColorBrush> Bg = Palette.Brush("#1C1E26", "#FFFFFF");
        static readonly Typeface Face = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);

        static GraphCell() { AffectsRender<GraphCell>(RowProperty); }

        static Themed<Pen> MakePen(Themed<SolidColorBrush> b, double w, bool dash)
        {
            return b.Select(x => new Pen(x, w, dash ? new DashStyle(new double[] { 2, 2 }, 0) : null));
        }

        static double X(int lane) { return Pad + lane * LaneW; }

        public override void Render(DrawingContext dc)
        {
            CommitRow row = Row;
            if (row == null) return;
            double h = Bounds.Height, mid = h / 2, cx = X(row.Column);
            int n = Palette.Lane.Length;
            if (row.MainLabel != null) dc.DrawLine((Pen)Link[row.MainLabel.Color], new Point(0, mid), new Point(cx, mid));
            foreach (Seg s in row.Segs)
            {
                int lane = s.Kind == SegKind.Out ? s.To : s.From;
                Pen pen = (s.Dashed ? Dashed : Solid)[lane % n];
                double x = X(lane), end = s.Kind == SegKind.In ? 0 : h;
                if (s.Kind == SegKind.Pass) dc.DrawLine(pen, new Point(x, 0), new Point(x, h));
                else if (x == cx) dc.DrawLine(pen, new Point(x, end), new Point(x, mid));
                else dc.DrawGeometry(null, pen, Elbow(x, end, cx, mid));
            }
            DrawNode(dc, row, new Point(cx, mid));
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
