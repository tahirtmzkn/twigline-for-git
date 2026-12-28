using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Twigline
{
    /// <summary>For the button under the mouse, which is filled with blue: makes the signs and texts in it white, whatever their own color is. Menus and tooltips of the button keep their colors.</summary>
    public static class LitButton
    {
        static readonly string[] Colors = { "Dim", "Accent", "RemovedText" };

        public static readonly DependencyProperty OnProperty = DependencyProperty.RegisterAttached(
            "On", typeof(bool), typeof(LitButton), new PropertyMetadata(false, Changed));

        public static bool GetOn(DependencyObject d) { return (bool)d.GetValue(OnProperty); }
        public static void SetOn(DependencyObject d, bool on) { d.SetValue(OnProperty, on); }

        static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var button = (ContentControl)d;
            var content = button.Content as FrameworkElement;
            Paint(button, "OnColor", (bool)e.NewValue);
            if (content == null) return;
            foreach (string c in Colors) Paint(content, c, (bool)e.NewValue);
        }

        static void Paint(FrameworkElement on, string color, bool white)
        {
            if (white) on.Resources[color] = Brushes.White; else on.Resources.Remove(color);
        }
    }
}
