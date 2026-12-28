using System;
using System.Collections.Generic;
using System.Linq;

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
        const double MinSimilar = 0.4;

        /// <summary>Compares each removed line with the added line in the same place of its block, like the split view.</summary>
        public static void MarkLines(List<DiffLine> lines, bool ignoreSpace)
        {
            var dels = new List<DiffLine>();
            var adds = new List<DiffLine>();
            foreach (DiffLine l in lines.Concat(new DiffLine[] { null }))
            {
                if (l != null && l.Kind == 'm') continue;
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

        /// <summary>Marks the differences between two lines, unless they have too little in common.</summary>
        public static void MarkPair(CodeLine del, CodeLine add, bool ignoreSpace)
        {
            List<string> a = Words(del.Text.Substring(del.Prefix)), b = Words(add.Text.Substring(add.Prefix));
            Func<string, string, bool> equal = (x, y) => x == y || (ignoreSpace && IsSpace(x) && IsSpace(y));
            bool[] keepA = new bool[a.Count], keepB = new bool[b.Count];
            int start = 0, endA = a.Count, endB = b.Count;
            while (start < endA && start < endB && equal(a[start], b[start])) { keepA[start] = keepB[start] = true; start++; }
            while (endA > start && endB > start && equal(a[endA - 1], b[endB - 1])) { keepA[--endA] = keepB[--endB] = true; }

            int n = endA - start, m = endB - start;
            if (n > 0 && m > 0 && n <= MaxWords && m <= MaxWords)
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
            int pos = 0, end = -1;
            for (int i = 0; i < words.Count; i++)
            {
                string w = words[i];
                if (!keep[i] && !(ignoreSpace && IsSpace(w)))
                {
                    if (end >= 0) { Mark last = list[list.Count - 1]; last.Length = pos + w.Length - last.Start; list[list.Count - 1] = last; }
                    else list.Add(new Mark { Start = pos, Length = w.Length });
                    end = pos + w.Length;
                }
                else if (!IsSpace(w)) end = -1;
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
}
