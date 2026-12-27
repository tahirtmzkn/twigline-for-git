using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace Twigline
{
    public enum Side { Current, Incoming }

    /// <summary>One conflict in a file: the lines of both sides and the place in the result where the answer goes.</summary>
    public class ConflictPart
    {
        public readonly string[] Lines = new string[2];
        public string Open;
        public int Start, End;

        /// <summary>The sides that were taken, in the order they were taken.</summary>
        public List<Side> Taken = new List<Side>();
        public bool Resolved, Edited;

        /// <summary>The text for a choice of sides. The last line of a file may have no line break; it needs one if something follows.</summary>
        public string TextOf(IList<Side> sides, string newLine)
        {
            var sb = new StringBuilder();
            foreach (Side s in sides)
            {
                if (sb.Length > 0 && Lines[(int)s] != "" && sb[sb.Length - 1] != '\n') sb.Append(newLine);
                sb.Append(Lines[(int)s]);
            }
            return sides.Count == 0 ? Open : sb.ToString();
        }

        /// <summary>Finds out from the text whether the conflict is resolved and how.</summary>
        public void Look(string text, string newLine)
        {
            Resolved = !text.Contains(Open.TrimEnd('\r', '\n'));
            Edited = false;
            if (!Resolved) { Taken = new List<Side>(); return; }
            if (Taken.Count > 0 && TextOf(Taken, newLine) == text) return;
            Side c = Side.Current, i = Side.Incoming;
            Taken = new[] { new List<Side> { c }, new List<Side> { i }, new List<Side> { c, i }, new List<Side> { i, c } }.FirstOrDefault(t => TextOf(t, newLine) == text) ?? new List<Side>();
            Edited = Taken.Count == 0;
        }
    }

    /// <summary>A file with conflict markers, taken apart into common text and conflicts.</summary>
    public class ConflictFile
    {
        const string Middle = "=======";

        public readonly byte[] Original;
        readonly Encoding encoding;
        /// <summary>The line break of the file, or null if it has more than one kind. The parts and the result only use \n unless it is null.</summary>
        readonly string eol;

        /// <summary>Common text (string) and conflicts (ConflictPart) in the order of the file.</summary>
        public readonly List<object> Pieces = new List<object>();
        public readonly List<ConflictPart> Parts = new List<ConflictPart>();
        public readonly string[] Labels = new string[2];

        /// <summary>The result with everything that was chosen or written so far.</summary>
        public string Result { get; private set; }
        public bool Touched { get { return Parts.Any(p => p.Resolved); } }
        public int Open { get { return Parts.Count(p => !p.Resolved); } }
        public string NewLine { get { return eol == null ? "\r\n" : "\n"; } }

        ConflictFile(byte[] data, Encoding e, string text)
        {
            Original = data;
            encoding = e;
            bool crlf = text.Contains("\r\n"), lone = text.Replace("\r\n", "").IndexOfAny(new[] { '\r', '\n' }) >= 0;
            eol = !crlf ? text.Contains("\r") ? null : "\n" : lone ? null : "\r\n";
        }

        public bool SameAs(ConflictFile o) { return Original.SequenceEqual(o.Original); }

        /// <summary>Returns null for binary files and files without complete conflict markers.</summary>
        public static ConflictFile Parse(byte[] data)
        {
            if (Array.IndexOf(data, (byte)0) >= 0) return null;
            Encoding e = new Encoding[] { new UTF8Encoding(false), Encoding.Default, GitRunner.Bytes }.First(x => x.GetBytes(x.GetString(data)).SequenceEqual(data));
            string text = e.GetString(data);
            var f = new ConflictFile(data, e, text);
            return f.Read(f.eol == null ? text : text.Replace("\r\n", "\n")) ? f : null;
        }

        /// <summary>Reads the markers. The older version that some settings add between them is left out.</summary>
        bool Read(string text)
        {
            StringBuilder common = new StringBuilder(), result = new StringBuilder();
            StringBuilder[] sides = null;
            int at = -1;
            foreach (string line in SplitLines(text))
            {
                string l = line.TrimEnd('\r', '\n');
                if (at < 0 && IsMarker(l, '<'))
                {
                    AddCommon(common, result);
                    sides = new[] { new StringBuilder(), new StringBuilder() };
                    if (Labels[0] == null) Labels[0] = l.Substring(7).Trim();
                    at = 0;
                }
                else if (at == 0 && IsMarker(l, '|')) at = 2;
                else if ((at == 0 || at == 2) && l == Middle) at = 1;
                else if (at == 1 && IsMarker(l, '>'))
                {
                    if (Labels[1] == null) Labels[1] = l.Substring(7).Trim();
                    var p = new ConflictPart { Open = "<<< Conflict " + (Parts.Count + 1) + ": take a side above or write the result here >>>" + NewLine, Start = result.Length };
                    for (int i = 0; i < 2; i++) p.Lines[i] = sides[i].ToString();
                    result.Append(p.Open);
                    p.End = result.Length;
                    Parts.Add(p);
                    Pieces.Add(p);
                    at = -1;
                }
                else if (at < 0) common.Append(line);
                else if (at < 2) sides[at].Append(line);
            }
            AddCommon(common, result);
            Result = result.ToString();
            return at < 0 && Parts.Count > 0;
        }

        void AddCommon(StringBuilder common, StringBuilder result)
        {
            if (common.Length > 0) Pieces.Add(common.ToString());
            result.Append(common);
            common.Clear();
        }

        static bool IsMarker(string line, char c) { return line.StartsWith(new string(c, 7), StringComparison.Ordinal) && (line.Length == 7 || line[7] == ' '); }

        /// <summary>The lines with their line breaks.</summary>
        public static IEnumerable<string> SplitLines(string text)
        {
            for (int i = 0, end; i < text.Length; i = end)
            {
                end = text.IndexOf('\n', i) + 1;
                if (end == 0) end = text.Length;
                yield return text.Substring(i, end - i);
            }
        }

        /// <summary>Moves the conflicts along with a change of the result.</summary>
        public void Change(int at, int removed, int added)
        {
            foreach (ConflictPart p in Parts)
            {
                if (at > p.End || (at == p.End && p.End > p.Start)) continue;
                if (at + removed <= p.Start && (at < p.Start || removed > 0)) { p.Start += added - removed; p.End += added - removed; continue; }
                p.End = Math.Max(at + added, p.End + added - removed);
                if (at < p.Start) p.Start = Math.Min(p.End, at + added);
            }
        }

        public void SetResult(string text)
        {
            Result = text;
            foreach (ConflictPart p in Parts)
            {
                p.End = Math.Min(p.End, text.Length);
                p.Start = Math.Min(p.Start, p.End);
                p.Look(text.Substring(p.Start, p.End - p.Start), NewLine);
            }
        }

        /// <summary>Whether one of the lines that stand for an open conflict is still in the result.</summary>
        public bool IsDone { get { return Open == 0 && !Parts.Any(p => Result.Contains(p.Open.TrimEnd('\r', '\n'))); } }

        public byte[] ToBytes()
        {
            string text = eol == null ? Result : Result.Replace("\r\n", "\n").Replace("\n", eol);
            byte[] data = encoding.GetBytes(text);
            if (encoding.GetString(data) != text) throw new GitException("The result has characters that the encoding of this file (" + encoding.WebName + ") cannot store.");
            return data;
        }
    }

    /// <summary>A line in one of the two columns of the conflict view.</summary>
    public class ConflictRow : CodeLine, INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        /// <summary>The background of each side, also used in the result.</summary>
        public static readonly Themed<SolidColorBrush>[] Backs = { Palette.Brush("#1F3A47", "#D8EEF6"), Palette.Brush("#372C50", "#EAE1F9") };
        static readonly Themed<SolidColorBrush>[] MarkBacks = { Palette.Brush("#702BB6D6", "#602BA8CC"), Palette.Brush("#70A06BE0", "#609A66E0") };
        static readonly Themed<SolidColorBrush> HeadB = Palette.Brush("#2A2E3A", "#E6E9EE"), FillB = Palette.Brush("#15171D", "#ECEEF2");

        public Side Side;
        /// <summary>Null for lines that both sides have in common.</summary>
        public ConflictPart Part;
        public int Number;
        public string No { get; set; }
        public bool IsHead { get; set; }
        public bool IsFill;

        bool current;
        public bool Current { get { return current; } set { if (current != value) { current = value; Refresh(); } } }

        public override Brush MarkBack { get { return MarkBacks[(int)Side]; } }
        public Brush Back { get { return IsHead ? HeadB : IsFill ? FillB : Part == null ? Brushes.Transparent : Backs[(int)Side]; } }
        public Brush Strip { get { return current ? Palette.Lane[4] : Brushes.Transparent; } }
        public double RowHeight { get { return IsHead ? 26 : 19; } }
        public Visibility HeadVis { get { return IsHead ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility CodeVis { get { return IsHead ? Visibility.Collapsed : Visibility.Visible; } }

        public bool IsTaken { get { return IsHead && Part.Taken.Contains(Side); } }
        public string TakeText { get { return !IsHead ? "" : (Side == Side.Current ? "Take current" : "Take incoming") + (Part.Taken.Count < 2 ? "" : Part.Taken[0] == Side ? " (first)" : " (second)"); } }
        public string StateText { get { return !IsHead ? "" : "Conflict " + Number + (Part.Edited ? "  •  written by hand" : Part.Resolved ? "  •  resolved" : ""); } }

        public void Refresh()
        {
            var h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(""));
        }
    }
}
