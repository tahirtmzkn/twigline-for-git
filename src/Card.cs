using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Twigline
{
    /// <summary>A border whose rounded corners also cut off the corners of what is inside.</summary>
    public class Card : Border
    {
        protected override Size ArrangeOverride(Size size)
        {
            Size s = base.ArrangeOverride(size);
            double r = Math.Max(0, CornerRadius.TopLeft - BorderThickness.Left);
            if (Child != null) Child.Clip = new RectangleGeometry(new Rect(Child.RenderSize), r, r);
            return s;
        }
    }
}
