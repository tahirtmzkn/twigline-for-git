using System;

namespace Twigline
{
    /// <summary>Where the lanes and the node of a row are in the graph column. In a narrow column the nodes of the lanes without room stay at its edge.</summary>
    public class GraphPlace
    {
        public const double LaneW = 24, Pad = 16, R = 10;

        readonly CommitRow row;
        readonly bool stacked;

        /// <summary>The center of the node.</summary>
        public readonly double Node;

        /// <summary>The lines are only visible up to here. Without room for two lanes there are no lines, and all nodes are below each other.</summary>
        public readonly double LinesEnd;

        public GraphPlace(CommitRow row, double width)
        {
            this.row = row;
            double last = Math.Max(Pad, width - Pad);
            stacked = row.LaneCount > 1 && last < X(1);
            Node = stacked ? width / 2 : Math.Min(X(row.Column), last);
            LinesEnd = stacked ? 0 : last + 1;
        }

        public static double X(int lane) { return Pad + lane * LaneW; }

        /// <returns>The lane at this position; -1 between two lanes.</returns>
        public int LaneAt(double x)
        {
            if (Math.Abs(x - Node) <= R) return row.Column;
            int lane = (int)Math.Round((x - Pad) / LaneW);
            return lane >= 0 && X(lane) < LinesEnd && Math.Abs(x - X(lane)) <= R ? lane : -1;
        }
    }
}
