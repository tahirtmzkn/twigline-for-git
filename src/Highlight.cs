using System;
using System.Collections.Generic;
using System.Linq;

namespace Twigline
{
    /// <summary>The commits of one branch. They stand out in the graph while the mouse is on the branch.</summary>
    public class Highlight
    {
        readonly CommitRow start;
        readonly HashSet<CommitRow> rows;

        public Highlight(CommitRow start, HashSet<CommitRow> rows) { this.start = start; this.rows = rows; }

        public bool Has(CommitRow r) { return rows.Contains(r); }
        public bool Has(Seg s) { return s.First && rows.Contains(s.Child); }

        public static bool Same(Highlight a, Highlight b) { return a == b || (a != null && b != null && a.start == b.start); }
    }

    /// <summary>
    /// Finds the commits that belong to a branch: its first parents down to the commit where it left the main branch.
    /// For the main branch these are all first parents.
    /// </summary>
    public class BranchLines
    {
        readonly IList<CommitRow> rows;
        readonly Dictionary<string, CommitRow> bySha = new Dictionary<string, CommitRow>();
        readonly HashSet<CommitRow> trunk = new HashSet<CommitRow>();
        readonly List<CommitRow> trunkTips;

        public BranchLines(IList<CommitRow> rows)
        {
            this.rows = rows;
            foreach (CommitRow r in rows) if (!r.IsWip) bySha[r.Sha] = r;
            trunkTips = rows.Where(r => r.Refs.Any(IsTrunk)).ToList();
            foreach (CommitRow tip in trunkTips)
                for (CommitRow r = tip; r != null && trunk.Add(r); ) r = Next(r);
        }

        static bool IsTrunk(GitRef r)
        {
            string n = r.Kind == RefKind.Remote ? r.Name.Substring(r.Name.IndexOf('/') + 1) : r.Name;
            return r.Kind != RefKind.Tag && (n == "main" || n == "master");
        }

        CommitRow Find(string sha)
        {
            CommitRow r;
            return sha != null && bySha.TryGetValue(sha, out r) ? r : null;
        }

        CommitRow Next(CommitRow r) { return r.Parents.Length == 0 ? null : Find(r.Parents[0]); }

        /// <summary>The branch or tag whose label is on this commit.</summary>
        public Highlight FromLabel(CommitRow row) { return From(row); }

        /// <summary>The branch whose line is in this lane; null if the lane is empty.</summary>
        public Highlight FromLane(CommitRow row, int lane)
        {
            CommitRow c = At(row, lane);
            if (c != null && (c.IsWip || c.Stash != null)) c = Next(c);   // belongs to the branch it was made on
            if (c == null) return null;
            return From(trunk.Contains(c) ? trunkTips.First(t => Reaches(t, c)) : c.LineTop ?? c);
        }

        CommitRow At(CommitRow row, int lane)
        {
            if (lane == row.Column) return row;
            foreach (Seg s in row.Segs)
                if ((s.Kind == SegKind.Out ? s.To : s.From) == lane) return s.First ? s.Child : Find(s.Parent) ?? s.Child;
            return null;
        }

        bool Reaches(CommitRow from, CommitRow to)
        {
            for (CommitRow r = from; r != null; r = Next(r)) if (r == to) return true;
            return false;
        }

        Highlight From(CommitRow start)
        {
            var set = new HashSet<CommitRow>();
            bool whole = trunk.Contains(start);
            for (CommitRow r = start; r != null && (whole || !trunk.Contains(r)); r = Next(r)) set.Add(r);
            if (start.IsHead) set.Add(rows[0]);   // uncommitted changes go on top of the checked out commit
            return new Highlight(start, set);
        }
    }
}
