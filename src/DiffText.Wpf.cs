using System.Windows;
using System.Windows.Controls;

namespace Twigline
{
    public static partial class DiffText
    {
        /// <summary>The width of a character of Consolas in the size of the diff.</summary>
        public const double CharWidth = 7.2;

        public static readonly DependencyProperty LineProperty = DependencyProperty.RegisterAttached("Line", typeof(CodeLine), typeof(DiffText), new PropertyMetadata(null, Changed));
        public static CodeLine GetLine(DependencyObject o) { return (CodeLine)o.GetValue(LineProperty); }
        public static void SetLine(DependencyObject o, CodeLine value) { o.SetValue(LineProperty, value); }

        public static readonly DependencyProperty SelectionProperty = DependencyProperty.RegisterAttached("Selection", typeof(Mark?), typeof(DiffText), new PropertyMetadata(null, Changed));
        public static Mark? GetSelection(DependencyObject o) { return (Mark?)o.GetValue(SelectionProperty); }
        public static void SetSelection(DependencyObject o, Mark? value) { o.SetValue(SelectionProperty, value); }

        static void Changed(DependencyObject o, DependencyPropertyChangedEventArgs e) { Show((TextBlock)o, GetLine(o), GetSelection(o)); }

        static void Clear(TextBlock box) { box.Inlines.Clear(); }
    }
}
