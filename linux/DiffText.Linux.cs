using System;
using System.Globalization;
using System.Windows.Media;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Twigline
{
    public static partial class DiffText
    {
        /// <summary>The font for code: the first one of these that is installed.</summary>
        public static readonly FontFamily Mono = new FontFamily("Ubuntu Sans Mono, Ubuntu Mono, DejaVu Sans Mono, Liberation Mono, Noto Sans Mono, Consolas, monospace");

        /// <summary>The width of a character in the size of the diff.</summary>
        public static readonly double CharWidth =
            new FormattedText(new string('0', 100), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Mono), 13, System.Windows.Media.Brushes.White).Width / 100;

        public static readonly AttachedProperty<CodeLine> LineProperty = AvaloniaProperty.RegisterAttached<TextBlock, CodeLine>("Line", typeof(DiffText));
        public static CodeLine GetLine(TextBlock o) { return o.GetValue(LineProperty); }
        public static void SetLine(TextBlock o, CodeLine value) { o.SetValue(LineProperty, value); }

        public static readonly AttachedProperty<Mark?> SelectionProperty = AvaloniaProperty.RegisterAttached<TextBlock, Mark?>("Selection", typeof(DiffText));
        public static Mark? GetSelection(TextBlock o) { return o.GetValue(SelectionProperty); }
        public static void SetSelection(TextBlock o, Mark? value) { o.SetValue(SelectionProperty, value); }

        static DiffText()
        {
            LineProperty.Changed.AddClassHandler<TextBlock>((box, e) => Show(box, GetLine(box), GetSelection(box)));
            SelectionProperty.Changed.AddClassHandler<TextBlock>((box, e) => Show(box, GetLine(box), GetSelection(box)));
        }

        static void Clear(TextBlock box)
        {
            if (box.Inlines != null) box.Inlines.Clear();
            box.Text = "";
        }
    }
}
