using System;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Twigline
{
    /// <summary>Draws two images next to each other, or on top of each other with a handle to go from one to the other.</summary>
    public class ImageCompare : Control
    {
        const double Gap = 16, TrackSpace = 40, TrackWidth = 220, Small = 128;

        static readonly SolidColorBrush HandleB = Palette.Brush("#F2F4F8"), CheckA = Palette.Brush("#6B6F7A"), CheckB = Palette.Brush("#7C818D");
        static readonly Themed<SolidColorBrush> TextB = Palette.Brush("#8A90A0", "#5D6578"), TrackB = Palette.Brush("#383D4B", "#C3C9D4"), KnobB = Palette.Brush("#F2F4F8", "#5D6578");
        static readonly Pen OldPen = new Pen(Palette.Brush("#C0555A")), NewPen = new Pen(Palette.Brush("#4FA36A")), HandlePen = new Pen(Palette.Brush("#F2F4F8"), 2), ShadowPen = new Pen(Palette.Brush("#A0000000"), 4);

        ImagePair pair;
        ImageMode mode;
        double at = 0.5;
        Rect range;

        public ImageCompare()
        {
            Focusable = true;
            ClipToBounds = true;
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
            Cursor = mode == ImageMode.SideBySide ? null : new Cursor(StandardCursorType.SizeWestEast);
            InvalidateVisual();
        }

        /// <summary>The scale both images are drawn with: they are made smaller to fit, and very small ones larger by a whole number.</summary>
        static double ScaleFor(double width, double height, Size room)
        {
            double fit = Math.Min(room.Width / width, room.Height / height);
            if (fit < 1) return Math.Max(fit, 0.001);
            return Math.Max(1, Math.Floor(Math.Min(fit, Small / Math.Max(width, height))));
        }

        public override void Render(DrawingContext dc)
        {
            double full = Bounds.Width, high = Bounds.Height;
            dc.FillRectangle(System.Windows.Media.Brushes.Transparent, new Rect(Bounds.Size));
            if (pair == null) return;
            bool side = mode == ImageMode.SideBySide;
            var all = new[] { pair.Before, pair.After }.Where(v => v != null && v.Image != null).ToList();
            double width = all.Max(v => v.Width), height = all.Max(v => v.Height), cell = side ? full / 2 : full;
            var room = new Size(Math.Max(1, cell - 2 * Gap), Math.Max(1, high - 2 * Gap - (mode == ImageMode.Fade ? TrackSpace : 0)));
            double scale = ScaleFor(width, height, room);
            using (dc.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = scale > 1 ? BitmapInterpolationMode.None : BitmapInterpolationMode.HighQuality }))
            {
                if (side)
                {
                    DrawSide(dc, pair.Before, new Rect(0, 0, cell, high), scale, OldPen, pair.Conflict ? "Deleted in this version" : "The file did not exist");
                    DrawSide(dc, pair.After, new Rect(cell, 0, cell, high), scale, NewPen, pair.Conflict ? "Deleted in this version" : "The file was deleted");
                    return;
                }
                Point corner = Whole(new Point(Gap + (room.Width - width * scale) / 2, Gap + (room.Height - height * scale) / 2));
                Rect a = new Rect(corner, new Size(pair.Before.Width * scale, pair.Before.Height * scale)), b = new Rect(corner, new Size(pair.After.Width * scale, pair.After.Height * scale));
                if (mode == ImageMode.Swipe) DrawSwipe(dc, a, b); else DrawFade(dc, a, b);
            }
        }

        void DrawSwipe(DrawingContext dc, Rect a, Rect b)
        {
            range = a.Union(b);
            double x = Math.Round(range.Left + at * range.Width);
            using (dc.PushClip(new Rect(0, 0, Math.Max(0, x), Bounds.Height))) Draw(dc, pair.Before, a, OldPen);
            using (dc.PushClip(new Rect(x, 0, Math.Max(0, Bounds.Width - x), Bounds.Height))) Draw(dc, pair.After, b, NewPen);
            Point top = new Point(x, range.Top - 6), bottom = new Point(x, range.Bottom + 6);
            dc.DrawLine(ShadowPen, top, bottom);
            dc.DrawLine(HandlePen, top, bottom);
            dc.DrawEllipse(HandleB, ShadowPen, new Point(x, range.Top + range.Height / 2), 6, 6);
        }

        void DrawFade(DrawingContext dc, Rect a, Rect b)
        {
            Draw(dc, pair.Before, a, OldPen);
            using (dc.PushOpacityMask(new SolidColorBrush(Colors.White, at), b.Inflate(3))) Draw(dc, pair.After, b, NewPen);
            FormattedText left = Words(pair.BeforeName), right = Words(pair.AfterName);
            double track = Math.Min(TrackWidth, Math.Max(20, Bounds.Width - 2 * (Math.Max(left.Width, right.Width) + 2 * Gap))), y = Bounds.Height - TrackSpace / 2;
            range = new Rect((Bounds.Width - track) / 2, y - 2, track, 4);
            dc.DrawRectangle((SolidColorBrush)TrackB, null, range, 2, 2);
            dc.DrawEllipse((SolidColorBrush)KnobB, null, new Point(range.Left + at * track, y), 7, 7);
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
            DrawChecks(dc, r);
            dc.DrawImage(v.Image, new Rect(v.Image.Size), r);
            dc.DrawRectangle(null, edge, new Rect(r.Left - 1.5, r.Top - 1.5, r.Width + 3, r.Height + 3));
        }

        /// <summary>Stands for transparent pixels; neither dark nor bright, so that both dark and bright icons are visible on it.</summary>
        static void DrawChecks(DrawingContext dc, Rect r)
        {
            dc.FillRectangle(CheckA, r);
            using (dc.PushClip(r))
                for (int i = 0; i * 8 < r.Width; i++)
                    for (int k = i % 2; k * 8 < r.Height; k += 2)
                        dc.FillRectangle(CheckB, new Rect(r.Left + i * 8, r.Top + k * 8, 8, 8));
        }

        static FormattedText Words(string s) { return new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 12, (SolidColorBrush)TextB); }

        void MoveTo(PointerEventArgs e) { At = (e.GetPosition(this).X - range.Left) / Math.Max(1, range.Width); }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            if (mode == ImageMode.SideBySide || !e.Properties.IsLeftButtonPressed) return;
            Focus();
            e.Pointer.Capture(this);
            MoveTo(e);
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e) { if (mode != ImageMode.SideBySide && e.Pointer.Captured == this) MoveTo(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (mode == ImageMode.SideBySide || (e.Key != Key.Left && e.Key != Key.Right)) return;
            At += e.Key == Key.Left ? -0.05 : 0.05;
            e.Handled = true;
        }
    }
}
