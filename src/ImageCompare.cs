using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Twigline
{
    /// <summary>Draws two images next to each other, or on top of each other with a handle to go from one to the other.</summary>
    public class ImageCompare : FrameworkElement
    {
        const double Gap = 16, TrackSpace = 40, TrackWidth = 220, Small = 128;

        static readonly Brush HandleB = Palette.Brush("#F2F4F8");
        static readonly Themed<SolidColorBrush> TextB = Palette.Brush("#8A90A0", "#5D6578"), TrackB = Palette.Brush("#383D4B", "#C3C9D4"), KnobB = Palette.Brush("#F2F4F8", "#5D6578");
        static readonly Pen OldPen = MakePen("#C0555A"), NewPen = MakePen("#4FA36A"), HandlePen = MakePen("#F2F4F8", 2), ShadowPen = MakePen("#A0000000", 4);
        static readonly Brush Checks = MakeChecks();

        ImagePair pair;
        ImageMode mode;
        double at = 0.5;
        Rect range;

        public ImageCompare()
        {
            Focusable = true;
            FocusVisualStyle = null;
            ClipToBounds = true;
            SnapsToDevicePixels = true;
        }

        static Pen MakePen(string color, double width = 1)
        {
            var p = new Pen(Palette.Brush(color), width);
            p.Freeze();
            return p;
        }

        /// <summary>Stands for transparent pixels; neither dark nor bright, so that both dark and bright icons are visible on it.</summary>
        static Brush MakeChecks()
        {
            var g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(Palette.Brush("#6B6F7A"), null, new RectangleGeometry(new Rect(0, 0, 16, 16))));
            g.Children.Add(new GeometryDrawing(Palette.Brush("#7C818D"), null, new RectangleGeometry(new Rect(0, 0, 8, 8))));
            g.Children.Add(new GeometryDrawing(Palette.Brush("#7C818D"), null, new RectangleGeometry(new Rect(8, 8, 8, 8))));
            var b = new DrawingBrush(g) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 16, 16) };
            b.Freeze();
            return b;
        }

        public double At
        {
            get { return at; }
            set { at = Math.Max(0, Math.Min(1, value)); InvalidateVisual(); }
        }

        public void Show(ImagePair p, ImageMode m)
        {
            if (p != pair || m != mode) at = 0.5;
            pair = p;
            mode = p != null && p.Both ? m : ImageMode.SideBySide;
            Cursor = mode == ImageMode.SideBySide ? null : Cursors.SizeWE;
            InvalidateVisual();
        }

        /// <summary>The scale both images are drawn with: they are made smaller to fit, and very small ones larger by a whole number.</summary>
        static double ScaleFor(double width, double height, Size room)
        {
            double fit = Math.Min(room.Width / width, room.Height / height);
            if (fit < 1) return Math.Max(fit, 0.001);
            return Math.Max(1, Math.Floor(Math.Min(fit, Small / Math.Max(width, height))));
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            if (pair == null) return;
            bool side = mode == ImageMode.SideBySide;
            var all = new[] { pair.Before, pair.After }.Where(v => v != null && v.Image != null).ToList();
            double width = all.Max(v => v.Width), height = all.Max(v => v.Height), cell = side ? ActualWidth / 2 : ActualWidth;
            var room = new Size(Math.Max(1, cell - 2 * Gap), Math.Max(1, ActualHeight - 2 * Gap - (mode == ImageMode.Fade ? TrackSpace : 0)));
            double scale = ScaleFor(width, height, room);
            RenderOptions.SetBitmapScalingMode(this, scale > 1 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);

            if (side)
            {
                DrawSide(dc, pair.Before, new Rect(0, 0, cell, ActualHeight), scale, OldPen, pair.Conflict ? "Deleted in this version" : "The file did not exist");
                DrawSide(dc, pair.After, new Rect(cell, 0, cell, ActualHeight), scale, NewPen, pair.Conflict ? "Deleted in this version" : "The file was deleted");
                return;
            }
            Point corner = Whole(new Point(Gap + (room.Width - width * scale) / 2, Gap + (room.Height - height * scale) / 2));
            Rect a = new Rect(corner, new Size(pair.Before.Width * scale, pair.Before.Height * scale)), b = new Rect(corner, new Size(pair.After.Width * scale, pair.After.Height * scale));
            if (mode == ImageMode.Swipe)
            {
                range = Rect.Union(a, b);
                double x = Math.Round(range.Left + at * range.Width);
                dc.PushClip(new RectangleGeometry(new Rect(0, 0, x, ActualHeight)));
                Draw(dc, pair.Before, a, OldPen);
                dc.Pop();
                dc.PushClip(new RectangleGeometry(new Rect(x, 0, Math.Max(0, ActualWidth - x), ActualHeight)));
                Draw(dc, pair.After, b, NewPen);
                dc.Pop();
                Point top = new Point(x, range.Top - 6), bottom = new Point(x, range.Bottom + 6);
                dc.DrawLine(ShadowPen, top, bottom);
                dc.DrawLine(HandlePen, top, bottom);
                dc.DrawEllipse(HandleB, ShadowPen, new Point(x, range.Top + range.Height / 2), 6, 6);
                return;
            }
            Draw(dc, pair.Before, a, OldPen);
            dc.PushOpacity(at);
            Draw(dc, pair.After, b, NewPen);
            dc.Pop();
            FormattedText left = Words(pair.BeforeName), right = Words(pair.AfterName);
            double track = Math.Min(TrackWidth, Math.Max(20, ActualWidth - 2 * (Math.Max(left.Width, right.Width) + 2 * Gap))), y = ActualHeight - TrackSpace / 2;
            range = new Rect((ActualWidth - track) / 2, y - 2, track, 4);
            dc.DrawRoundedRectangle(TrackB, null, range, 2, 2);
            dc.DrawEllipse(KnobB, null, new Point(range.Left + at * track, y), 7, 7);
            dc.DrawText(left, new Point(range.Left - 14 - left.Width, y - left.Height / 2));
            dc.DrawText(right, new Point(range.Right + 14, y - right.Height / 2));
        }

        static Point Whole(Point p) { return new Point(Math.Round(p.X), Math.Round(p.Y)); }

        void DrawSide(DrawingContext dc, ImageVersion v, Rect cell, double scale, Pen edge, string missing)
        {
            if (v != null && v.Image != null)
            {
                var size = new Size(v.Width * scale, v.Height * scale);
                Draw(dc, v, new Rect(Whole(new Point(cell.Left + (cell.Width - size.Width) / 2, (cell.Height - size.Height) / 2)), size), edge);
                return;
            }
            FormattedText t = Words(v == null ? missing : "This version cannot be shown as an image");
            t.MaxTextWidth = Math.Max(20, cell.Width - 2 * Gap);
            t.TextAlignment = TextAlignment.Center;
            dc.DrawText(t, new Point(cell.Left + Gap, (cell.Height - t.Height) / 2));
        }

        static void Draw(DrawingContext dc, ImageVersion v, Rect r, Pen edge)
        {
            dc.DrawRectangle(Checks, null, r);
            dc.DrawImage(v.Image, r);
            dc.DrawRectangle(null, edge, new Rect(r.Left - 1.5, r.Top - 1.5, r.Width + 3, r.Height + 3));
        }

        FormattedText Words(string s)
        {
            return new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, TextB, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }

        void MoveTo(MouseEventArgs e) { At = (e.GetPosition(this).X - range.Left) / Math.Max(1, range.Width); }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (mode == ImageMode.SideBySide) return;
            Focus();
            CaptureMouse();
            MoveTo(e);
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) MoveTo(e); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { ReleaseMouseCapture(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (mode == ImageMode.SideBySide || (e.Key != Key.Left && e.Key != Key.Right)) return;
            At += e.Key == Key.Left ? -0.05 : 0.05;
            e.Handled = true;
        }
    }
}
