using System;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace Twigline
{
    /// <summary>The colors and the size of everything in the windows. The XAML files refer to them with DynamicResource, so that a change shows at once.</summary>
    public static partial class AppTheme
    {
        /// <summary>Takes over the saved choice. Has to be called before the first window is made.</summary>
        public static void Load() { Set(Settings.LightTheme, Settings.TextSize); }

        public static void Set(bool light, int size)
        {
            Light = light;
            Size = Sizes.OrderBy(s => Math.Abs(s - size)).First();
            var all = Application.Current.Resources;
            foreach (var c in Colors) all[c.Key] = (SolidColorBrush)c.Value;
            all["Zoom"] = new ScaleTransform(Size / 100.0, Size / 100.0);
            Application.Current.RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
        }

        /// <summary>The smallest size of a window, which grows with the text as far as the screen allows.</summary>
        public static void Fit(System.Windows.Window w, double minWidth, double minHeight)
        {
            Rect screen = System.Windows.SystemParameters.WorkArea;
            w.MinWidth = Math.Min(minWidth * Size / 100, screen.Width);
            w.MinHeight = Math.Min(minHeight * Size / 100, screen.Height);
        }
    }
}
