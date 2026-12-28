global using Brush = Avalonia.Media.Brush;
global using Color = Avalonia.Media.Color;
global using FontWeight = Avalonia.Media.FontWeight;
global using ImageSource = Avalonia.Media.IImage;
global using SolidColorBrush = Avalonia.Media.SolidColorBrush;
global using TextDecorationCollection = Avalonia.Media.TextDecorationCollection;
global using TextDecorations = Avalonia.Media.TextDecorations;
global using Thickness = Avalonia.Thickness;

using System.Collections.Generic;

namespace System.Windows
{
    /// <summary>The names that the shared files use from WPF, on top of Avalonia.</summary>
    public enum Visibility { Visible, Hidden, Collapsed }

    public static class FontWeights
    {
        public static FontWeight Normal { get { return FontWeight.Normal; } }
        public static FontWeight SemiBold { get { return FontWeight.SemiBold; } }
        public static FontWeight Bold { get { return FontWeight.Bold; } }
    }
}

namespace System.Windows.Media
{
    public static class ColorConverter
    {
        public static object ConvertFromString(string hex) { return Color.Parse(hex); }
    }

    public static class Brushes
    {
        public static readonly SolidColorBrush Transparent = new SolidColorBrush(Avalonia.Media.Colors.Transparent);
        public static readonly SolidColorBrush White = new SolidColorBrush(Avalonia.Media.Colors.White);
    }

    public static class BrushExtensions
    {
        /// <summary>Avalonia has no frozen brushes; nothing has to be done.</summary>
        public static void Freeze(this SolidColorBrush b) { }
    }
}

namespace Twigline
{
    static class Avatars
    {
        /// <summary>The demo shows no profile pictures.</summary>
        public static string SlugOf(string url) { return null; }
    }

    static class Native
    {
        /// <summary>The demo does not change files.</summary>
        public static void Recycle(ICollection<string> files) { throw new GitException("The Linux demo cannot move files to the trash yet."); }
    }
}
