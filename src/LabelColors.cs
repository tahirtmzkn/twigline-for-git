using System.Collections.Generic;
using System.Linq;

namespace Twigline
{
    /// <summary>Colors of the branch and tag labels in the graph. The first label on a line has the color of the line. The other ones get
    /// the color that is used least, so that labels on the same line differ. A branch and its remote branch have the same color. HEAD has the
    /// color of its line and does not change the colors of the others.</summary>
    public static class LabelColors
    {
        public static void Assign(IList<CommitRow> rows)
        {
            var colors = new Dictionary<string, int>();
            var used = new int[Palette.Lane.Length];
            var lines = new HashSet<CommitRow>();
            foreach (CommitRow r in rows.Where(r => r.MainLabel != null && r.MainLabel.Ref.Kind == RefKind.Head)) r.MainLabel.Color = r.Column % used.Length;
            List<CommitRow> labelled = rows.Where(r => First(r) != null).ToList();
            foreach (CommitRow r in labelled.Where(r => lines.Add(r.LineTop)))
            {
                int c = r.Column % used.Length;
                RefLabel first = First(r);
                first.Color = c;
                used[c]++;
                if (!colors.ContainsKey(KeyOf(first.Ref))) colors[KeyOf(first.Ref)] = c;
            }
            foreach (CommitRow r in labelled)
                foreach (RefLabel l in r.Labels.Where(x => x.Color < 0))
                {
                    int c;
                    if (!colors.TryGetValue(KeyOf(l.Ref), out c))
                    {
                        int line = r.Column % used.Length;
                        c = Enumerable.Range(0, used.Length).Where(x => x != line).OrderBy(x => used[x]).First();
                        used[c]++;
                        colors[KeyOf(l.Ref)] = c;
                    }
                    l.Color = c;
                }
        }

        static RefLabel First(CommitRow r) { return r.Labels == null ? null : r.Labels.FirstOrDefault(l => l.Ref.Kind != RefKind.Head); }

        static string KeyOf(GitRef r)
        {
            return r.Kind == RefKind.Tag ? "tag " + r.Name : r.ShortName;
        }
    }
}
