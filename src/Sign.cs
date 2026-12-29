using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Twigline
{
    /// <summary>Draws one of the Signs over its whole box.</summary>
    public class Sign : FrameworkElement
    {
        public static readonly DependencyProperty ShapeProperty = DependencyProperty.Register("Shape", typeof(string), typeof(Sign), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty ForegroundProperty = Control.ForegroundProperty.AddOwner(typeof(Sign), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

        public string Shape { get { return (string)GetValue(ShapeProperty); } set { SetValue(ShapeProperty, value); } }
        public Brush Foreground { get { return (Brush)GetValue(ForegroundProperty); } set { SetValue(ForegroundProperty, value); } }

        protected override void OnRender(DrawingContext dc)
        {
            Geometry g = Signs.Of(Shape);
            if (g == null) return;
            double k = Math.Min(ActualWidth, ActualHeight) / 16;
            bool filled = Shape == Signs.Filled;
            Pen pen = filled ? null : new Pen(Foreground, Signs.Weight) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            dc.PushTransform(new MatrixTransform(k, 0, 0, k, (ActualWidth - 16 * k) / 2, (ActualHeight - 16 * k) / 2));
            dc.DrawGeometry(filled ? Foreground : null, pen, g);
            dc.Pop();
        }
    }
}
