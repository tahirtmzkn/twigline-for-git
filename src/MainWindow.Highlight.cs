using System;
using System.Windows.Input;
using System.Windows.Threading;

namespace Twigline
{
    /// <summary>Fades everything except one branch while the mouse is on its label or its line in the graph.</summary>
    public partial class MainWindow
    {
        const int HighlightDelay = 180, HighlightChange = 60;

        DispatcherTimer highlightTimer;
        BranchLines branchLines;
        Highlight highlight, nextHighlight;

        BranchLines Lines { get { return branchLines ?? (branchLines = new BranchLines(snap.Rows)); } }

        void Graph_MouseMove(object sender, MouseEventArgs e)
        {
            var cell = (GraphCell)sender;
            if (cell.Row == null || snap == null) return;
            int lane = new GraphPlace(cell.Row, cell.ActualWidth).LaneAt(e.GetPosition(cell).X);
            AskHighlight(lane < 0 ? null : Lines.FromLane(cell.Row, lane));
        }

        void Graph_MouseLeave(object sender, MouseEventArgs e) { AskHighlight(null); }

        /// <summary>The delay keeps the graph calm while the mouse only passes over it.</summary>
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
