using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Twigline
{
    /// <summary>Draws one of the Signs over its whole box.</summary>
    public class Sign : Control
    {
        public static readonly StyledProperty<string> ShapeProperty = AvaloniaProperty.Register<Sign, string>("Shape");
        public static readonly StyledProperty<IBrush> ForegroundProperty = TextBlock.ForegroundProperty.AddOwner<Sign>();

        public string Shape { get { return GetValue(ShapeProperty); } set { SetValue(ShapeProperty, value); } }
        public IBrush Foreground { get { return GetValue(ForegroundProperty); } set { SetValue(ForegroundProperty, value); } }

        static Sign() { AffectsRender<Sign>(ShapeProperty, ForegroundProperty); }

        public override void Render(DrawingContext dc)
        {
            Geometry g = Signs.Of(Shape);
            if (g == null) return;
            double k = Math.Min(Bounds.Width, Bounds.Height) / 16;
            bool filled = Shape == Signs.Filled;
            Pen pen = filled ? null : new Pen(Foreground, Signs.Weight, null, PenLineCap.Round, PenLineJoin.Round);
            using (dc.PushTransform(Matrix.CreateScale(k, k) * Matrix.CreateTranslation((Bounds.Width - 16 * k) / 2, (Bounds.Height - 16 * k) / 2)))
                dc.DrawGeometry(filled ? Foreground : null, pen, g);
        }
    }
}
