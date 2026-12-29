using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace Twigline
{
    /// <summary>A value that is different in the dark and the light theme.</summary>
    public class Themed<T> where T : class
    {
        readonly T dark, light;

        public Themed(T dark, T light) { this.dark = dark; this.light = light; }

        public Themed<U> Select<U>(Func<T, U> make) where U : class { return new Themed<U>(make(dark), make(light)); }

        public static implicit operator T(Themed<T> v) { return v == null ? null : AppTheme.Light ? v.light : v.dark; }
    }

    public static partial class AppTheme
    {
        /// <summary>The sizes to choose from, in percent.</summary>
        public static readonly int[] Sizes = { 90, 100, 110, 125, 150 };

        static readonly Dictionary<string, Themed<SolidColorBrush>> Colors = new Dictionary<string, Themed<SolidColorBrush>>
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
            { "TextSel", Palette.Brush("#6E4C9BE8", "#663C8CE0") },
            { "Grip", Palette.Brush("#4A5062", "#B3BAC7") },
            { "Accent", Palette.Brush("#2BB6D6", "#1088A8") },
            { "Avatar", Palette.Brush("#2BB6D6", "#1088A8") },
            { "Lit", Palette.Brush("#1583A6", "#1088A8") },
            { "Green", Palette.Brush("#2E8B57", "#2A8250") },
            { "AddedText", Palette.Brush("#5FBF5A", "#25803A") },
            { "RemovedText", Palette.Brush("#E0555A", "#C4303A") },
            { "ErrorText", Palette.Brush("#FF8A90", "#B3262F") },
            { "Red", Palette.Brush("#D0454B", "#D0454B") },
            { "Yellow", Palette.Brush("#D9B43A", "#9A7400") },
            { "SoloBack", Palette.Brush("#1F3A47", "#D5ECF4") },
            { "MergeBack", Palette.Brush("#5A4A22", "#F8E8B8") }
        };

        public static bool Light { get; private set; }

        /// <summary>The size in percent.</summary>
        public static int Size { get; private set; }
    }
}
