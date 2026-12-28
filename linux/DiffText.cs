using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;

namespace Twigline
{
    /// <summary>Shows a line in a TextBlock, with colored code and a stronger background for the changed words.</summary>
    public class DiffText : AvaloniaObject
    {
        public static readonly AttachedProperty<CodeLine> LineProperty = AvaloniaProperty.RegisterAttached<DiffText, TextBlock, CodeLine>("Line");
        public static CodeLine GetLine(TextBlock o) { return o.GetValue(LineProperty); }
        public static void SetLine(TextBlock o, CodeLine value) { o.SetValue(LineProperty, value); }

        static DiffText() { LineProperty.Changed.AddClassHandler<TextBlock>((box, e) => Show(box, e.NewValue as CodeLine)); }

        static void Show(TextBlock box, CodeLine l)
        {
            List<Mark> marks = l == null || l.Marks == null ? new List<Mark>() : l.Marks;
            List<Token> tokens = l == null || l.Tokens == null ? new List<Token>() : l.Tokens;
            box.Inlines = null;
            box.Text = "";
            if (l == null || marks.Count + tokens.Count == 0) { box.Text = l == null ? "" : l.Text; return; }

            int p = l.Prefix, end = l.Text.Length;
            int[] cuts = new[] { 0, end }.Concat(marks.SelectMany(m => new[] { m.Start + p, m.Start + p + m.Length }))
                .Concat(tokens.SelectMany(t => new[] { t.Start + p, t.Start + p + t.Length })).Where(c => c >= 0 && c <= end).Distinct().OrderBy(c => c).ToArray();
            var runs = new InlineCollection();
            for (int i = 0; i + 1 < cuts.Length; i++)
            {
                int from = cuts[i];
                var run = new Run(l.Text.Substring(from, cuts[i + 1] - from));
                if (marks.Any(m => m.Start + p <= from && from < m.Start + p + m.Length)) run.Background = l.MarkBack;
                else foreach (Token t in tokens.Where(t => t.Start + p <= from && from < t.Start + p + t.Length)) run.Foreground = Syntax.BrushOf(t.Ink);
                runs.Add(run);
            }
            box.Inlines = runs;
        }
    }
}
