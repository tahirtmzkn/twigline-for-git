using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Twigline
{
    public partial class ResultBack : Control
    {
        static readonly Themed<SolidColorBrush> NumberF = Palette.Brush("#B38A90A0", "#D05D6578");

        /// <summary>The space between the lines is set in the text box itself.</summary>
        public static FontFamily TallConsolas(double size) { return DiffText.Mono; }

        public override void Render(DrawingContext dc)
        {
            double right = Math.Max(0, Bounds.Width - 12);
            using (dc.PushClip(new Rect(0, 0, Bounds.Width, Math.Min(height, Bounds.Height))))
            {
                foreach (Band b in bands)
                {
                    double top = b.From * LineHeight - offset, bottom = b.To * LineHeight - offset;
                    if (bottom < -2 || top > height + 2) continue;
                    if (b.To == b.From) dc.DrawRectangle((SolidColorBrush)OtherB, null, new Rect(0, top - 1, right, 3));
                    else dc.DrawRectangle((SolidColorBrush)b.Brush, null, new Rect(0, top, right, bottom - top));
                }
                for (int i = (int)(offset / LineHeight); i < lines && i * LineHeight < offset + height; i++)
                {
                    var t = new FormattedText((i + 1).ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(DiffText.Mono), 13, (SolidColorBrush)NumberF);
                    dc.DrawText(t, new Point(46 - t.Width, Math.Round(i * LineHeight - offset + (LineHeight - t.Height) / 2)));
                }
            }
        }
    }
}
