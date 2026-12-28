using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Twigline
{
    /// <summary>Draws a symbol. The shared files name the symbols by their place in the Windows icon font, which Linux does not have.</summary>
    public class Icon : Control
    {
        /// <summary>Lines in a square of 16 units.</summary>
        static readonly Dictionary<string, Geometry> Shapes = new Dictionary<string, Geometry>
        {
            { "\uE73E", Geometry.Parse("M2.5,8.5 L6.5,12.5 L13.5,4") },
            { "\uE7F8", Geometry.Parse("M3.5,3.5 H12.5 V10.5 H3.5 Z M1.5,13 H14.5") },
            { "\uE753", Geometry.Parse("M4.5,12.5 A3,3 0 0 1 4.5,6.8 A4,4 0 0 1 11.8,6.4 A3.1,3.1 0 0 1 11.6,12.5 Z") },
            { "\uE8EC", Geometry.Parse("M2.5,2.5 H8 L13.5,8 L8,13.5 L2.5,8 Z M5.2,5.2 H5.8") },
            { "\uF12B", Geometry.Parse("M1.5,3.5 H6 L7.5,5.5 H14.5 V12.5 H1.5 Z") },
            { "\uED25", Geometry.Parse("M1.5,12.5 V3.5 H6 L7.5,5.5 H13 V7.5 M1.5,12.5 L4,7.5 H15 L12.5,12.5 Z") },
            { "\uE7B8", Geometry.Parse("M2,3 H14 V6 H2 Z M3,6 V13 H13 V6 M6.5,8.5 H9.5") },
            { "\uE76C", Geometry.Parse("M5.5,3 L10.5,8 L5.5,13") },
            { "\uE70D", Geometry.Parse("M3,5.5 L8,10.5 L13,5.5") },
            { "\uE710", Geometry.Parse("M8,2.5 V13.5 M2.5,8 H13.5") },
            { "\uE738", Geometry.Parse("M2.5,8 H13.5") },
            { "\uE70F", Geometry.Parse("M3,13 L3.8,9.8 L11,2.6 L13.4,5 L6.2,12.2 Z") },
            { "\uE72A", Geometry.Parse("M2.5,8 H13 M8.5,3.5 L13,8 L8.5,12.5") },
            { "\uE8C8", Geometry.Parse("M5.5,5.5 H13.5 V13.5 H5.5 Z M3.5,10.5 H2.5 V2.5 H10.5 V3.5") },
            { "\uE7BA", Geometry.Parse("M8,2.5 L14.5,13.5 H1.5 Z M8,6.5 V9.8 M8,11.5 V11.9") },
            { "\uE72C", Geometry.Parse("M13,8 A5,5 0 1 1 11.2,4.2 M11.5,1.5 V4.5 H8.5") },
            { "\uE706", Geometry.Parse("M8,4.8 A3.2,3.2 0 1 1 7.99,4.8 Z M8,1 V2.6 M8,13.4 V15 M1,8 H2.6 M13.4,8 H15 M3,3 L4.2,4.2 M11.8,11.8 L13,13 M3,13 L4.2,11.8 M11.8,4.2 L13,3") },
            { "\uE711", Geometry.Parse("M3.5,3.5 L12.5,12.5 M12.5,3.5 L3.5,12.5") }
        };

        public static readonly StyledProperty<string> GlyphProperty = AvaloniaProperty.Register<Icon, string>("Glyph");
        public static readonly StyledProperty<IBrush> ForegroundProperty = TextBlock.ForegroundProperty.AddOwner<Icon>();

        public string Glyph { get { return GetValue(GlyphProperty); } set { SetValue(GlyphProperty, value); } }
        public IBrush Foreground { get { return GetValue(ForegroundProperty); } set { SetValue(ForegroundProperty, value); } }

        static Icon() { AffectsRender<Icon>(GlyphProperty, ForegroundProperty); }

        public override void Render(DrawingContext dc)
        {
            Geometry g;
            if (string.IsNullOrEmpty(Glyph) || !Shapes.TryGetValue(Glyph, out g)) return;
            double k = Math.Min(Bounds.Width, Bounds.Height) / 16;
            using (dc.PushTransform(Matrix.CreateScale(k, k) * Matrix.CreateTranslation((Bounds.Width - 16 * k) / 2, (Bounds.Height - 16 * k) / 2)))
                dc.DrawGeometry(null, new Pen(Foreground, 1.2 / k, null, PenLineCap.Round, PenLineJoin.Round), g);
        }
    }
}
