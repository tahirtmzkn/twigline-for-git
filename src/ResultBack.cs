using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Twigline
{
    public partial class ResultBack : FrameworkElement
    {
        static readonly Themed<SolidColorBrush> NumberF = Palette.Brush("#B38A90A0", "#D05D6578");
        static readonly Typeface Font = new Typeface("Consolas");

        /// <summary>Consolas with more space between the lines. A TextBox mixes up its lines if TextBlock.LineHeight is used for this.</summary>
        public static FontFamily TallConsolas(double size)
        {
            var f = new FontFamily { LineSpacing = LineHeight / size, Baseline = 1.08 };
            f.FamilyMaps.Add(new FontFamilyMap { Target = "Consolas" });
            return f;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double right = Math.Max(0, ActualWidth - 12);
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, Math.Min(height, ActualHeight))));
            foreach (Band b in bands)
            {
                double top = b.From * LineHeight - offset, bottom = b.To * LineHeight - offset;
                if (bottom < -2 || top > height + 2) continue;
                if (b.To == b.From) dc.DrawRectangle(OtherB, null, new Rect(0, top - 1, right, 3));
                else dc.DrawRectangle(b.Brush, null, new Rect(0, top, right, bottom - top));
            }
            for (int i = (int)(offset / LineHeight); i < lines && i * LineHeight < offset + height; i++)
            {
                var t = new FormattedText((i + 1).ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, 13, NumberF, null, TextOptions.GetTextFormattingMode(this), VisualTreeHelper.GetDpi(this).PixelsPerDip);
                dc.DrawText(t, new Point(46 - t.Width, Math.Round(i * LineHeight - offset + (LineHeight - t.Height) / 2)));
            }
            dc.Pop();
        }
    }
}
