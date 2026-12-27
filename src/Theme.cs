using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Twigline
{
    /// <summary>A value that is different in the dark and the light theme.</summary>
    public class Themed<T> where T : class
    {
        readonly T dark, light;

        public Themed(T dark, T light) { this.dark = dark; this.light = light; }

        public Themed<U> Select<U>(Func<T, U> make) where U : class { return new Themed<U>(make(dark), make(light)); }

        public static implicit operator T(Themed<T> v) { return v == null ? null : Theme.Light ? v.light : v.dark; }
    }

    /// <summary>The colors and the size of everything in the windows. The XAML files refer to them with DynamicResource, so that a change shows at once.</summary>
    public static class Theme
    {
        /// <summary>The sizes to choose from, in percent.</summary>
        public static readonly int[] Sizes = { 90, 100, 110, 125, 150 };

        static readonly Dictionary<object, Themed<SolidColorBrush>> Colors = new Dictionary<object, Themed<SolidColorBrush>>
        {
            { "Bg", Palette.Brush("#1C1E26", "#FFFFFF") },
            { "Panel", Palette.Brush("#242731", "#F5F6F8") },
            { "Bar", Palette.Brush("#2B2F3B", "#EBEDF1") },
            { "Line", Palette.Brush("#383D4B", "#D0D5DD") },
            { "Fg", Palette.Brush("#D5D8DF", "#1F2430") },
            { "Dim", Palette.Brush("#8A90A0", "#5D6578") },
            { "OnColor", Palette.Brush("#D5D8DF", "#FFFFFF") },
            { "Hover", Palette.Brush("#2F3441", "#E4E8EE") },
            { "Sel", Palette.Brush("#344258", "#CBE0F3") },
            { "Grip", Palette.Brush("#4A5062", "#B3BAC7") },
            { "Accent", Palette.Brush("#2BB6D6", "#1088A8") },
            { "Green", Palette.Brush("#2E8B57", "#2A8250") },
            { "AddedText", Palette.Brush("#5FBF5A", "#25803A") },
            { "RemovedText", Palette.Brush("#E0555A", "#C4303A") },
            { "ErrorText", Palette.Brush("#FF8A90", "#B3262F") },
            { "Red", Palette.Brush("#D0454B", "#D0454B") },
            { "Yellow", Palette.Brush("#D9B43A", "#9A7400") },
            { "SoloBack", Palette.Brush("#1F3A47", "#D5ECF4") },
            { "MergeBack", Palette.Brush("#5A4A22", "#F8E8B8") },
            { SystemColors.ControlBrushKey, Palette.Brush("#1C1E26", "#FFFFFF") }
        };

        public static bool Light { get; private set; }

        /// <summary>The size in percent.</summary>
        public static int Size { get; private set; }

        /// <summary>Takes over the saved choice. Has to be called before the first window is made.</summary>
        public static void Load() { Set(Settings.LightTheme, Settings.TextSize); }

        public static void Set(bool light, int size)
        {
            Light = light;
            Size = Sizes.OrderBy(s => Math.Abs(s - size)).First();
            ResourceDictionary all = Application.Current.Resources;
            foreach (var c in Colors) all[c.Key] = (SolidColorBrush)c.Value;
            var zoom = new ScaleTransform(Size / 100.0, Size / 100.0);
            zoom.Freeze();
            all["Zoom"] = zoom;
            all["TextMode"] = Size == 100 ? TextFormattingMode.Display : TextFormattingMode.Ideal;
        }

        /// <summary>The smallest size of a window, which grows with the text as far as the screen allows.</summary>
        public static void Fit(Window w, double minWidth, double minHeight)
        {
            w.MinWidth = Math.Min(minWidth * Size / 100, SystemParameters.WorkArea.Width);
            w.MinHeight = Math.Min(minHeight * Size / 100, SystemParameters.WorkArea.Height);
        }
    }
}
