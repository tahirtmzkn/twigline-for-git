using System.Collections.Generic;
using System.Linq;

namespace Twigline
{
    /// <summary>Colors of the branch and tag labels in the graph. The first label on a line has the color of the line. The other ones get
    /// the color that is used least, so that labels on the same line differ. A branch and its remote branch have the same color.</summary>
    public static class LabelColors
    {
        public static void Assign(IList<CommitRow> rows)
        {
            var colors = new Dictionary<string, int>();
            var used = new int[Palette.Lane.Length];
            var lines = new HashSet<CommitRow>();
            List<CommitRow> labelled = rows.Where(r => r.Labels != null).ToList();
            foreach (CommitRow r in labelled.Where(r => lines.Add(r.LineTop)))
            {
                int c = r.Column % used.Length;
                Paint(r.MainLabel, c);
                used[c]++;
                if (!colors.ContainsKey(KeyOf(r.MainLabel.Ref))) colors[KeyOf(r.MainLabel.Ref)] = c;
            }
            foreach (CommitRow r in labelled)
                foreach (RefLabel l in r.Labels.Where(x => x.Edge == null))
                {
                    int c;
                    if (!colors.TryGetValue(KeyOf(l.Ref), out c))
                    {
                        int line = r.Column % used.Length;
                        c = Enumerable.Range(0, used.Length).Where(x => x != line).OrderBy(x => used[x]).First();
                        used[c]++;
                        colors[KeyOf(l.Ref)] = c;
                    }
                    Paint(l, c);
                }
        }

        static void Paint(RefLabel l, int color)
        {
            l.Color = color;
            l.Back = Palette.LaneDim[color];
            l.Edge = Palette.Lane[color];
        }

        static string KeyOf(GitRef r)
        {
            if (r.Kind == RefKind.Tag) return "tag " + r.Name;
            return r.Kind == RefKind.Remote ? r.Name.Substring(r.Name.IndexOf('/') + 1) : r.Name;
        }
    }
}
