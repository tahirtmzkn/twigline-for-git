using System.Collections.Generic;

namespace Twigline
{
    /// <summary>Assigns commits to lanes. Rows must be ordered with children before parents.</summary>
    public static class GraphLayout
    {
        struct Lane { public string Sha; public bool Dashed, First; public CommitRow Child, Top; }

        /// <returns>The largest number of lanes in use.</returns>
        public static int Compute(IList<CommitRow> rows)
        {
            var lanes = new List<Lane>();   // each lane holds the SHA of the commit it is waiting for
            int max = 1;
            foreach (CommitRow row in rows)
            {
                int col = lanes.FindIndex(l => l.Sha == row.Sha);
                if (col < 0) col = Free(lanes);
                row.LineTop = lanes[col].Top ?? row;

                for (int i = 0; i < lanes.Count; i++)
                {
                    Lane l = lanes[i];
                    if (l.Sha == null) continue;
                    if (l.Sha == row.Sha)
                    {
                        row.Segs.Add(new Seg { From = i, To = col, Kind = SegKind.In, Dashed = l.Dashed, Child = l.Child, Parent = l.Sha, First = l.First });
                        lanes[i] = new Lane();
                    }
                    else row.Segs.Add(new Seg { From = i, To = i, Kind = SegKind.Pass, Dashed = l.Dashed, Child = l.Child, Parent = l.Sha, First = l.First });
                }

                row.Column = col;
                bool dashed = row.IsWip || row.Stash != null;
                for (int p = 0; p < row.Parents.Length; p++)
                {
                    string parent = row.Parents[p];
                    int k = col;
                    if (p > 0)
                    {
                        k = lanes.FindIndex(l => l.Sha == parent);
                        if (k < 0) k = Free(lanes);
                    }
                    if (lanes[k].Sha == null) lanes[k] = new Lane { Sha = parent, Dashed = dashed, Child = row, First = p == 0, Top = p == 0 && !dashed ? row.LineTop : null };
                    row.Segs.Add(new Seg { From = col, To = k, Kind = SegKind.Out, Dashed = dashed, Child = row, Parent = parent, First = p == 0 });
                }

                if (lanes.Count > max) max = lanes.Count;
                while (lanes.Count > 0 && lanes[lanes.Count - 1].Sha == null) lanes.RemoveAt(lanes.Count - 1);
            }
            return max;
        }

        static int Free(List<Lane> lanes)
        {
            int i = lanes.FindIndex(l => l.Sha == null);
            if (i >= 0) return i;
            lanes.Add(new Lane());
            return lanes.Count - 1;
        }
    }
}
