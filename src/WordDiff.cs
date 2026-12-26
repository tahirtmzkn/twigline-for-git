using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Twigline
{
    /// <summary>A changed part of a line. The position does not count the +/- at the start.</summary>
    public struct Mark
    {
        public int Start, Length;
    }

    /// <summary>Finds what changed inside a line that was replaced by a similar one.</summary>
    public static class WordDiff
    {
        const int MaxWords = 400;
        const double MinSimilar = 0.4;   // below this the lines are different lines, and marks would only be noise

        /// <summary>Compares each removed line with the added line in the same place of its block, like the split view.</summary>
        public static void MarkLines(List<DiffLine> lines, bool ignoreSpace)
        {
            var dels = new List<DiffLine>();
            var adds = new List<DiffLine>();
            foreach (DiffLine l in lines.Concat(new DiffLine[] { null }))
            {
                if (l != null && l.Kind == 'm') continue;   // "\ No newline at end of file"
                if (l != null && l.Kind == '+') { adds.Add(l); continue; }
                if (l == null || l.Kind != '-' || adds.Count > 0)
                {
                    for (int i = 0; i < Math.Min(dels.Count, adds.Count); i++) MarkPair(dels[i], adds[i], ignoreSpace);
                    dels.Clear();
                    adds.Clear();
                }
                if (l != null && l.Kind == '-') dels.Add(l);
            }
        }

        static void MarkPair(DiffLine del, DiffLine add, bool ignoreSpace)
        {
            List<string> a = Words(del.Text.Substring(1)), b = Words(add.Text.Substring(1));
            Func<string, string, bool> equal = (x, y) => x == y || (ignoreSpace && IsSpace(x) && IsSpace(y));
            bool[] keepA = new bool[a.Count], keepB = new bool[b.Count];
            int start = 0, endA = a.Count, endB = b.Count;
            while (start < endA && start < endB && equal(a[start], b[start])) { keepA[start] = keepB[start] = true; start++; }
            while (endA > start && endB > start && equal(a[endA - 1], b[endB - 1])) { keepA[--endA] = keepB[--endB] = true; }

            int n = endA - start, m = endB - start;
            if (n > 0 && m > 0 && n <= MaxWords && m <= MaxWords)   // the longest common part of what is left
            {
                var len = new int[n + 1, m + 1];
                for (int i = n - 1; i >= 0; i--)
                    for (int j = m - 1; j >= 0; j--)
                        len[i, j] = equal(a[start + i], b[start + j]) ? len[i + 1, j + 1] + 1 : Math.Max(len[i + 1, j], len[i, j + 1]);
                for (int i = 0, j = 0; i < n && j < m; )
                {
                    if (equal(a[start + i], b[start + j])) keepA[start + i++] = keepB[start + j++] = true;
                    else if (len[i + 1, j] >= len[i, j + 1]) i++;
                    else j++;
                }
            }
            int kept = Letters(a, keepA), all = Letters(a, null) + Letters(b, null);
            if (all == 0 || 2.0 * kept / all < MinSimilar) return;
            del.Marks = Marks(a, keepA, ignoreSpace);
            add.Marks = Marks(b, keepB, ignoreSpace);
        }

        static int Letters(List<string> words, bool[] only)
        {
            return words.Where((w, i) => (only == null || only[i]) && !IsSpace(w)).Sum(w => w.Length);
        }

        static List<Mark> Marks(List<string> words, bool[] keep, bool ignoreSpace)
        {
            var list = new List<Mark>();
            int pos = 0, end = -1;   // end: where the last mark ends, -1: a word that did not change came after it
            for (int i = 0; i < words.Count; i++)
            {
                string w = words[i];
                if (!keep[i] && !(ignoreSpace && IsSpace(w)))
                {
                    if (end >= 0) { Mark last = list[list.Count - 1]; last.Length = pos + w.Length - last.Start; list[list.Count - 1] = last; }
                    else list.Add(new Mark { Start = pos, Length = w.Length });
                    end = pos + w.Length;
                }
                else if (!IsSpace(w)) end = -1;   // changed words with only a space between them become one mark
                pos += w.Length;
            }
            return list;
        }

        static bool IsSpace(string w) { return char.IsWhiteSpace(w[0]); }

        /// <summary>Names and numbers, runs of spaces, and every other character on its own.</summary>
        static List<string> Words(string s)
        {
            var list = new List<string>();
            for (int i = 0; i < s.Length; )
            {
                int from = i, kind = KindOf(s[i]);
                do i++; while (i < s.Length && kind != 0 && KindOf(s[i]) == kind);
                list.Add(s.Substring(from, i - from));
            }
            return list;
        }

        /// <summary>1: space, 2: part of a name or number, 0: anything else, which is a word on its own.</summary>
        public static int KindOf(char c)
        {
            return char.IsWhiteSpace(c) ? 1 : char.IsLetterOrDigit(c) || c == '_' || char.IsSurrogate(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark ? 2 : 0;
        }
    }

    /// <summary>Shows a line in a TextBlock, with colored code and a stronger background for the changed words.</summary>
    public static class DiffText
    {
        public static readonly DependencyProperty LineProperty = DependencyProperty.RegisterAttached("Line", typeof(CodeLine), typeof(DiffText), new PropertyMetadata(null, Changed));
        public static CodeLine GetLine(DependencyObject o) { return (CodeLine)o.GetValue(LineProperty); }
        public static void SetLine(DependencyObject o, CodeLine value) { o.SetValue(LineProperty, value); }

        public static readonly DependencyProperty SelectionProperty = DependencyProperty.RegisterAttached("Selection", typeof(Mark?), typeof(DiffText), new PropertyMetadata(null, Changed));
        public static Mark? GetSelection(DependencyObject o) { return (Mark?)o.GetValue(SelectionProperty); }
        public static void SetSelection(DependencyObject o, Mark? value) { o.SetValue(SelectionProperty, value); }

        static readonly SolidColorBrush SelectedB = Palette.Brush("#484C9BE8");
        static readonly Dictionary<Brush, Brush> selectedMarks = new Dictionary<Brush, Brush>();

        /// <summary>The selection over the background of a changed word.</summary>
        static Brush OverMark(Brush mark)
        {
            Brush b;
            if (selectedMarks.TryGetValue(mark, out b)) return b;
            Color low = ((SolidColorBrush)mark).Color, top = SelectedB.Color;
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

        // Whether a part covers the position; moves the end to where the part begins or ends.
        static bool Reaches(int start, int length, int pos, ref int end)
        {
            end = Math.Min(end, start > pos ? start : start + length);
            return start <= pos;
        }
    }
}
