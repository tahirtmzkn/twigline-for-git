using System.Collections.Generic;
using System.Windows.Media;

namespace Twigline
{
    /// <summary>The small signs in square boxes: the buttons with a plus or a cross and the state of a changed file. They are drawn in a square of 16 units with the middle at 8,8, so that they sit exactly in the middle of their box.</summary>
    public static class Signs
    {
        /// <summary>The width of the lines, in units.</summary>
        public const double Weight = 1.6;

        /// <summary>A sign that is filled instead of drawn with lines.</summary>
        public const string Filled = "pencil";

        static readonly Dictionary<string, Geometry> Shapes = new Dictionary<string, Geometry>
        {
            { "plus", Geometry.Parse("M8,4 V12 M4,8 H12") },
            { "cross", Geometry.Parse("M5,5 L11,11 M11,5 L5,11") },
            { "minus", Geometry.Parse("M4,8 H12") },
            { Filled, Geometry.Parse("M3.05,12.95 L4.05,9.35 L8.65,4.75 L11.25,7.35 L6.65,11.95 Z M9.55,3.85 L10.35,3.05 L12.95,5.65 L12.15,6.45 Z") },
            { "arrow", Geometry.Parse("M4,8 H12 M8.6,4.6 L12,8 L8.6,11.4") },
            { "copy", Geometry.Parse("M6.5,6.5 H12 V12 H6.5 Z M4,9.5 V4 H9.5") },
            { "alert", Geometry.Parse("M8,3.9 V8.7 M8,11.9 V12.1") }
        };

        public static Geometry Of(string name) { Geometry g; return name != null && Shapes.TryGetValue(name, out g) ? g : null; }
    }
}
