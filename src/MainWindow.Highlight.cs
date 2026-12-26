using System;
using System.Windows.Input;
using System.Windows.Threading;

namespace Twigline
{
    // Fades everything except one branch while the mouse is on its label or its line in the graph
    public partial class MainWindow
    {
        const int HighlightDelay = 180, HighlightChange = 60;

        DispatcherTimer highlightTimer;
        BranchLines branchLines;              // null: not needed since the graph was loaded
        Highlight highlight, nextHighlight;   // what is shown, and what the mouse is on

        BranchLines Lines { get { return branchLines ?? (branchLines = new BranchLines(snap.Rows)); } }

        void Graph_MouseMove(object sender, MouseEventArgs e)
        {
            var cell = (GraphCell)sender;
            if (cell.Row == null || snap == null) return;
            int lane = GraphCell.LaneAt(e.GetPosition(cell).X);
            AskHighlight(lane < 0 ? null : Lines.FromLane(cell.Row, lane));
        }

        void Graph_MouseLeave(object sender, MouseEventArgs e) { AskHighlight(null); }

        // The delay keeps the graph calm while the mouse only passes over it
        void AskHighlight(Highlight h)
        {
            if (Highlight.Same(h, nextHighlight)) return;
            nextHighlight = h;
            if (highlightTimer == null)
            {
                highlightTimer = new DispatcherTimer();
                highlightTimer.Tick += (s, e) => { highlightTimer.Stop(); ShowHighlight(nextHighlight); };
            }
            highlightTimer.Stop();
            highlightTimer.Interval = TimeSpan.FromMilliseconds(highlight == null ? HighlightDelay : HighlightChange);
            highlightTimer.Start();
        }

        void ShowHighlight(Highlight h)
        {
            if (Highlight.Same(h, highlight)) return;
            highlight = h;
            foreach (CommitRow r in snap.Rows) r.Highlight = h;
        }

        /// <summary>Called when the rows of the graph are replaced.</summary>
        void ForgetHighlight()
        {
            if (highlightTimer != null) highlightTimer.Stop();
            highlight = nextHighlight = null;
            branchLines = null;
        }
    }
}
