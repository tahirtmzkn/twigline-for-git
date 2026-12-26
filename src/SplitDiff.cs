using System;
using System.Collections.Generic;
using System.Linq;

namespace Twigline
{
    /// <summary>Splits a unified diff into two columns with aligned rows (left: old, right: new).</summary>
    public class SplitDiff
    {
        public readonly List<DiffLine> Left = new List<DiffLine>();
        public readonly List<DiffLine> Right = new List<DiffLine>();
        /// <summary>Pixel width of the longest line; shared so that both sides scroll by the same amount.</summary>
        public double Width;

        readonly List<DiffLine> dels = new List<DiffLine>(), adds = new List<DiffLine>();

        /// <summary>Conflict diffs (@@@) contain more than two versions and cannot be split into two columns.</summary>
        public static bool CanSplit(IEnumerable<DiffLine> lines)
        {
            return !lines.Any(l => l.Kind == '@' && l.Text.StartsWith("@@@"));
        }

        public SplitDiff(IEnumerable<DiffLine> lines)
        {
            char last = ' ';
            foreach (DiffLine l in lines)
            {
                bool eof = l.Kind == 'm' && l.Text.StartsWith("\\");   // "\ No newline at end of file"
                if (l.Kind == '-')
                {
                    if (adds.Count > 0) Flush();
                    dels.Add(Side(l, l.OldNo));
                }
                else if (l.Kind == '+') adds.Add(Side(l, l.NewNo));
                else if (eof && last == '-') dels.Add(Side(l, null));
                else if (eof && last == '+') adds.Add(Side(l, null));
                else
                {
                    Flush();
                    Left.Add(Side(l, l.OldNo));
                    Right.Add(Side(l, l.NewNo));
                }
                if (!eof) last = l.Kind;
            }
            Flush();
            int chars = Left.Concat(Right).Select(l => Columns(l.Text)).DefaultIfEmpty(0).Max();
            Width = 54 + 20 + chars * 7.2;   // line number + padding + Consolas at size 13
        }

        // Pairs removed lines with added lines; the shorter side is padded with empty rows.
        void Flush()
        {
            for (int i = 0; i < Math.Max(dels.Count, adds.Count); i++)
            {
                Left.Add(i < dels.Count ? dels[i] : new DiffLine { Kind = 'x', Text = "" });
                Right.Add(i < adds.Count ? adds[i] : new DiffLine { Kind = 'x', Text = "" });
            }
            dels.Clear();
            adds.Clear();
        }

        static DiffLine Side(DiffLine l, string no)
        {
            bool prefixed = l.Kind == '+' || l.Kind == '-' || l.Kind == ' ';
            return new DiffLine { Source = l, Kind = l.Kind, OldNo = no, Marks = l.Marks, Tokens = l.Tokens, Text = prefixed && l.Text.Length > 0 ? l.Text.Substring(1) : l.Text };
        }

        static int Columns(string s)
        {
            int n = 0;
            foreach (char c in s) n += c == '\t' ? 8 : c >= 0x2E80 ? 2 : 1;
            return n;
        }
    }
}
