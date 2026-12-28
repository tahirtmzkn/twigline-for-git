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
            { "\uE76B", Geometry.Parse("M10.5,3 L5.5,8 L10.5,13") },
            { "\uE700", Geometry.Parse("M2,3 H14 V13 H2 Z M6,3 V13") },
            { "\uE70D", Geometry.Parse("M3,5.5 L8,10.5 L13,5.5") },
            { "\uE710", Geometry.Parse("M8,2.5 V13.5 M2.5,8 H13.5") },
            { "\uE738", Geometry.Parse("M2.5,8 H13.5") },
            { "\uE70F", Geometry.Parse("M3,13 L3.8,9.8 L11,2.6 L13.4,5 L6.2,12.2 Z") },
            { "\uE72A", Geometry.Parse("M2.5,8 H13 M8.5,3.5 L13,8 L8.5,12.5") },
            { "\uE8C8", Geometry.Parse("M5.5,5.5 H13.5 V13.5 H5.5 Z M3.5,10.5 H2.5 V2.5 H10.5 V3.5") },
            { "\uE7BA", Geometry.Parse("M8,2.5 L14.5,13.5 H1.5 Z M8,6.5 V9.8 M8,11.5 V11.9") },
            { "\uE72C", Geometry.Parse("M13,8 A5,5 0 1 1 11.2,4.2 M11.5,1.5 V4.5 H8.5") },
            { "\uE706", Geometry.Parse("M8,4.8 A3.2,3.2 0 1 1 7.99,4.8 Z M8,1 V2.6 M8,13.4 V15 M1,8 H2.6 M13.4,8 H15 M3,3 L4.2,4.2 M11.8,11.8 L13,13 M3,13 L4.2,11.8 M11.8,4.2 L13,3") },
            { "\uE711", Geometry.Parse("M3.5,3.5 L12.5,12.5 M12.5,3.5 L3.5,12.5") },
            { "\uE70E", Geometry.Parse("M3,10.5 L8,5.5 L13,10.5") },
            { "\uE71C", Geometry.Parse("M2,3 H14 L9.5,8.5 V13.5 L6.5,11.8 V8.5 Z") },
            { "\uE713", Geometry.Parse("M12.4,8 A4.4,4.4 0 1 1 12.39,7.9 M9.8,8 A1.8,1.8 0 1 1 9.79,7.9 M8,1.4 V3.6 M8,12.4 V14.6 M1.4,8 H3.6 M12.4,8 H14.6 M3.3,3.3 L4.9,4.9 M11.1,11.1 L12.7,12.7 M3.3,12.7 L4.9,11.1 M11.1,4.9 L12.7,3.3") },
            { "\uE721", Geometry.Parse("M10.2,6.4 A3.8,3.8 0 1 1 10.19,6.2 M9.3,9.3 L13.5,13.5") },
            { "\uE74A", Geometry.Parse("M8,13.5 V2.8 M3.5,7.3 L8,2.8 L12.5,7.3") },
            { "\uE74B", Geometry.Parse("M8,2.5 V13.2 M3.5,8.7 L8,13.2 L12.5,8.7") },
            { "\uE74D", Geometry.Parse("M2.5,4.2 H13.5 M6,4 V2.5 H10 V4 M4,4.4 L4.7,13.5 H11.3 L12,4.4 M6.7,6.8 V11 M9.3,6.8 V11") },
            { "\uE756", Geometry.Parse("M1.5,3 H14.5 V13 H1.5 Z M4,6 L6.3,8 L4,10 M7.5,10.5 H11") },
            { "\uE768", Geometry.Parse("M4,2.5 L13,8 L4,13.5 Z") },
            { "\uE77B", Geometry.Parse("M10.8,5 A2.8,2.8 0 1 1 10.79,4.9 M2.5,14 A5.5,5.5 0 0 1 13.5,14") },
            { "\uE783", Geometry.Parse("M14,8 A6,6 0 1 1 13.99,7.9 M8,4.6 V8.6 M8,11 V11.1") },
            { "\uE790", Geometry.Parse("M8,2 A6,6 0 1 0 8,14 C9.6,14 8.6,12.2 9.2,11.2 C10,10 14,11.4 14,8 A6,6 0 0 0 8,2 M4.8,8 V8.1 M6,5 V5.1 M9.6,4.8 V4.9 M11.6,7.4 V7.5") },
            { "\uE7A6", Geometry.Parse("M10.5,2.5 L13.5,5.5 L10.5,8.5 M13.5,5.5 H6.5 A4,4 0 0 0 6.5,13.5 H10") },
            { "\uE7A7", Geometry.Parse("M5.5,2.5 L2.5,5.5 L5.5,8.5 M2.5,5.5 H9.5 A4,4 0 0 1 9.5,13.5 H6") },
            { "\uE7B3", Geometry.Parse("M1.5,8 C4.5,3 11.5,3 14.5,8 C11.5,13 4.5,13 1.5,8 Z M10,8 A2,2 0 1 1 9.99,7.9") },
            { "\uE893", Geometry.Parse("M3,2.5 L10.5,8 L3,13.5 Z M12.8,2.5 V13.5") },
            { "\uE896", Geometry.Parse("M8,2 V10.5 M4.5,7 L8,10.5 L11.5,7 M3,13.5 H13") },
            { "\uE898", Geometry.Parse("M8,11 V2.5 M4.5,6 L8,2.5 L11.5,6 M3,13.5 H13") },
            { "\uE8A7", Geometry.Parse("M7,3.5 H2.5 V13.5 H12.5 V9 M9.5,2.5 H13.5 V6.5 M13.5,2.5 L7.5,8.5") },
            { "\uE8CB", Geometry.Parse("M5,13.5 V2.5 M2,5.5 L5,2.5 L8,5.5 M11,2.5 V13.5 M8,10.5 L11,13.5 L14,10.5") },
            { "\uE8F1", Geometry.Parse("M2.5,2.5 H5 V13.5 H2.5 Z M5,2.5 H7.5 V13.5 H5 M9,3.4 L11.2,2.8 L13.8,12.8 L11.6,13.4 Z") },
            { "\uEA8F", Geometry.Parse("M3,11.5 C4.2,10.3 4.2,9 4.2,6.8 A3.8,3.8 0 0 1 11.8,6.8 C11.8,9 11.8,10.3 13,11.5 Z M8,1.6 V3 M6.6,13.6 A1.6,1.6 0 0 0 9.4,13.6") },
            { "\uE946", Geometry.Parse("M14,8 A6,6 0 1 1 13.99,7.9 M8,7.4 V11.2 M8,4.9 V5") }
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
