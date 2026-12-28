using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Twigline
{
    /// <summary>Shows a line in a TextBlock, with colored code and a stronger background for the changed words.</summary>
    public static class DiffText
    {
        public static readonly DependencyProperty LineProperty = DependencyProperty.RegisterAttached("Line", typeof(CodeLine), typeof(DiffText), new PropertyMetadata(null, Changed));
        public static CodeLine GetLine(DependencyObject o) { return (CodeLine)o.GetValue(LineProperty); }
        public static void SetLine(DependencyObject o, CodeLine value) { o.SetValue(LineProperty, value); }

        public static readonly DependencyProperty SelectionProperty = DependencyProperty.RegisterAttached("Selection", typeof(Mark?), typeof(DiffText), new PropertyMetadata(null, Changed));
        public static Mark? GetSelection(DependencyObject o) { return (Mark?)o.GetValue(SelectionProperty); }
        public static void SetSelection(DependencyObject o, Mark? value) { o.SetValue(SelectionProperty, value); }

        static readonly Themed<SolidColorBrush> SelectedB = Palette.Brush("#484C9BE8", "#583C8CE0");
        static readonly Dictionary<Brush, Brush> selectedMarks = new Dictionary<Brush, Brush>();

        /// <summary>The selection over the background of a changed word.</summary>
        static Brush OverMark(Brush mark)
        {
            Brush b;
            if (selectedMarks.TryGetValue(mark, out b)) return b;
            Color low = ((SolidColorBrush)mark).Color, top = ((SolidColorBrush)SelectedB).Color;
            double t = top.A / 255.0, u = low.A / 255.0 * (1 - t), a = t + u;
            Func<byte, byte, byte> mix = (x, y) => (byte)Math.Round((x * t + y * u) / a);
            b = new SolidColorBrush(Color.FromArgb((byte)Math.Round(a * 255), mix(top.R, low.R), mix(top.G, low.G), mix(top.B, low.B)));
            b.Freeze();
            return selectedMarks[mark] = b;
        }

        static void Changed(DependencyObject o, DependencyPropertyChangedEventArgs e)
        {
            var box = (TextBlock)o;
            CodeLine l = GetLine(box);
            Mark? selection = GetSelection(box);
            box.Inlines.Clear();
            int marks = l == null || l.Marks == null ? 0 : l.Marks.Count, tokens = l == null || l.Tokens == null ? 0 : l.Tokens.Count;
            if (l == null || (marks + tokens == 0 && selection == null)) { box.Text = l == null ? "" : l.Text; return; }
            Mark sel = selection ?? new Mark { Start = int.MaxValue / 2 };
            for (int pos = 0, m = 0, t = 0; pos < l.Text.Length; )
            {
                while (m < marks && l.Marks[m].Start + l.Marks[m].Length + l.Prefix <= pos) m++;
                while (t < tokens && l.Tokens[t].Start + l.Tokens[t].Length + l.Prefix <= pos) t++;
                int end = l.Text.Length;
                bool mark = m < marks && Reaches(l.Marks[m].Start + l.Prefix, l.Marks[m].Length, pos, ref end);
                bool token = !mark && t < tokens && Reaches(l.Tokens[t].Start + l.Prefix, l.Tokens[t].Length, pos, ref end);
                bool chosen = sel.Start + sel.Length > pos && Reaches(sel.Start, sel.Length, pos, ref end);
                var run = new Run(l.Text.Substring(pos, end - pos));
                if (chosen) run.Background = mark ? OverMark(l.MarkBack) : SelectedB;
                else if (mark) run.Background = l.MarkBack;
                if (token) run.Foreground = Syntax.BrushOf(l.Tokens[t].Ink);
                box.Inlines.Add(run);
                pos = end;
            }
            if (sel.Start + sel.Length > l.Text.Length && sel.Start <= l.Text.Length) box.Inlines.Add(new Run(" ") { Background = SelectedB });
        }

        /// <summary>Whether a part covers the position; moves the end to where the part begins or ends.</summary>
        static bool Reaches(int start, int length, int pos, ref int end)
        {
            end = Math.Min(end, start > pos ? start : start + length);
            return start <= pos;
        }
    }
}
