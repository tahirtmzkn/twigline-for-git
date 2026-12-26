using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Twigline
{
    public enum LineAction { Stage, Unstage, Discard }

    /// <summary>The diff of one file, with what is needed to turn some of its lines into a patch.</summary>
    public class FileDiff
    {
        public readonly List<DiffLine> Lines = new List<DiffLine>();
        /// <summary>Raw header lines; null if the diff does not have them.</summary>
        public string OldName, NewName, NewFile, DeletedFile;
        public int Files;
        public bool Truncated, Special;   // Special: a submodule or a symbolic link
        public bool Whole;                // shows the file from the first to the last line
        public bool IgnoresSpace;         // some changes are not shown, so the lines cannot be used for a patch

        /// <summary>Whether single lines can be staged. Conflict diffs (@@@) and binary files cannot be split.</summary>
        public bool CanPick
        {
            get { return Files == 1 && !Truncated && !Special && !IgnoresSpace && OldName != null && NewName != null && Lines.Any(l => l.Kind == '@') && SplitDiff.CanSplit(Lines); }
        }

        public bool SameAs(FileDiff o) { return Lines.Select(l => l.Raw).SequenceEqual(o.Lines.Select(l => l.Raw)); }

        /// <summary>The lines of the hunk that contains the given line, without its header.</summary>
        public List<DiffLine> HunkOf(DiffLine line)
        {
            int start = Lines.IndexOf(line);
            while (start > 0 && Lines[start].Kind != '@') start--;
            return Lines.Skip(start + 1).TakeWhile(l => l.Kind != '@').ToList();
        }
    }

    /// <summary>Builds a patch that contains only the picked lines of a diff.</summary>
    public static class PartialPatch
    {
        static bool IsMarker(DiffLine l) { return l.Kind == 'm'; }   // "\ No newline at end of file"

        /// <summary>Splits lines into runs of changed lines and runs of unchanged lines.</summary>
        static IEnumerable<List<DiffLine>> Runs(IEnumerable<DiffLine> lines)
        {
            var run = new List<DiffLine>();
            foreach (DiffLine l in lines)
            {
                if (run.Count > 0 && !IsMarker(l) && l.IsChange != run[0].IsChange) { yield return run; run = new List<DiffLine>(); }
                run.Add(l);
            }
            if (run.Count > 0) yield return run;
        }

        /// <summary>
        /// The changed lines to use for a selection. A change at the end of a file without a final newline cannot be divided,
        /// because its lines would be joined together; picking one of its lines picks all of them.
        /// </summary>
        public static HashSet<DiffLine> Expand(FileDiff d, IEnumerable<DiffLine> selection)
        {
            var picked = new HashSet<DiffLine>(selection.Where(l => l.IsChange));
            foreach (List<DiffLine> run in Runs(d.Lines.Where(l => l.Kind != '@')))
                if (run[0].IsChange && run.Any(IsMarker) && run.Any(picked.Contains)) picked.UnionWith(run.Where(l => l.IsChange));
            return picked;
        }

        /// <param name="reverse">
        /// true if the patch will be applied with -R. The side that must match the target is then the new one,
        /// so lines that are not picked are kept as they are in the new version instead of the old one.
        /// </param>
        public static string Build(FileDiff d, HashSet<DiffLine> picked, bool reverse)
        {
            string name = (d.DeletedFile == null ? d.NewName : d.OldName).Substring(4);
            string a = Side(name, 'a'), b = Side(name, 'b');
            var sb = new StringBuilder("diff --git " + a.TrimEnd('\t') + " " + b.TrimEnd('\t') + "\n");
            // Keep "new file" or "deleted file" only if the target does not have the file yet; otherwise it is an ordinary change.
            bool create = !reverse && d.NewFile != null, recreate = reverse && d.DeletedFile != null;
            if (create) sb.Append(d.NewFile + "\n");
            if (recreate) sb.Append(d.DeletedFile + "\n");
            sb.Append("--- " + (create ? "/dev/null" : a) + "\n+++ " + (recreate ? "/dev/null" : b) + "\n");

            int shift = 0;   // how far the earlier hunks move this one
            for (int i = 0; i < d.Lines.Count; )
            {
                DiffLine head = d.Lines[i++];
                if (head.Kind != '@') continue;
                var hunk = d.Lines.Skip(i).TakeWhile(l => l.Kind != '@').ToList();
                i += hunk.Count;
                if (!hunk.Any(picked.Contains)) continue;

                var body = new StringBuilder();
                int oldCount = 0, newCount = 0;
                bool left = false;   // the previous line was left out, so its "no newline" marker is too
                foreach (DiffLine l in Runs(hunk).SelectMany(r => Order(r)))
                {
                    char k = l.Kind;
                    if (IsMarker(l) && left) continue;
                    left = l.IsChange && !picked.Contains(l) && k == (reverse ? '-' : '+');
                    if (left) continue;
                    if (l.IsChange && !picked.Contains(l)) k = ' ';
                    body.Append(k == l.Kind || IsMarker(l) ? l.Raw : k + l.Raw.Substring(1)).Append('\n');
                    if (k == ' ' || k == '-') oldCount++;
                    if (k == ' ' || k == '+') newCount++;
                }
                // The side that matches the target keeps its position. A count of 0 means "after this line", so it is one less.
                Match m = Regex.Match(head.Raw, @"^@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@");
                Group start = m.Groups[reverse ? 3 : 1], count = m.Groups[reverse ? 4 : 2];
                int first = int.Parse(start.Value) + (count.Value == "0" ? 1 : 0);
                int other = first + (reverse ? -shift : shift);
                int oldStart = (reverse ? other : first) - (oldCount == 0 ? 1 : 0), newStart = (reverse ? first : other) - (newCount == 0 ? 1 : 0);
                sb.Append("@@ -" + oldStart + "," + oldCount + " +" + newStart + "," + newCount + " @@\n").Append(body);
                shift += newCount - oldCount;
            }
            return sb.ToString();
        }

        /// <summary>
        /// Puts each added line next to the removed line it replaces. If only one replacement of a block is picked,
        /// the new line then lands in its own place and not after the whole block.
        /// </summary>
        static IEnumerable<DiffLine> Order(List<DiffLine> run)
        {
            if (!run[0].IsChange || run.Any(IsMarker)) return run;
            var dels = run.Where(l => l.Kind == '-').ToList();
            var adds = run.Where(l => l.Kind == '+').ToList();
            var list = new List<DiffLine>();
            for (int i = 0; i < dels.Count || i < adds.Count; i++)
            {
                if (i < dels.Count) list.Add(dels[i]);
                if (i < adds.Count) list.Add(adds[i]);
            }
            return list;
        }

        // Names look like a/path or, with special characters, "a/path".
        static string Side(string name, char side)
        {
            int i = name[0] == '"' ? 1 : 0;
            return name.Remove(i, 1).Insert(i, side.ToString());
        }
    }
}
