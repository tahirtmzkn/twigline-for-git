using Avalonia;
using Avalonia.Styling;

namespace Twigline
{
    /// <summary>Puts the shared colors into the resources of the application.</summary>
    public static partial class Theme
    {
        public static void Set(bool light)
        {
            Light = light;
            Size = 100;
            foreach (var c in Colors) Application.Current.Resources[c.Key] = (SolidColorBrush)c.Value;
            Application.Current.RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
        }
    }
}
