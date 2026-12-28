using System;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Windows;

namespace Twigline
{
    /// <summary>What the bubble over a commit shows. The text below the subject is loaded when the mouse gets near the commit.</summary>
    public class CommitTip : INotifyPropertyChanged
    {
        const int MaxLines = 26, LineLength = 95;

        public event PropertyChangedEventHandler PropertyChanged;

        readonly CommitRow row;
        string body;

        public CommitTip(CommitRow row)
        {
            this.row = row;
            if (row.Stash != null) body = "";
        }

        public string Subject { get { return row.Subject; } }
        public string Author { get { return row.Author; } }
        public string Date { get { return row.LongDate; } }
        public string Sha { get { return row.ShortSha; } }

        /// <summary>null until it is loaded.</summary>
        public string Body { get { return body; } }
        public Visibility BodyVis { get { return string.IsNullOrEmpty(body) ? Visibility.Collapsed : Visibility.Visible; } }

        /// <param name="message">The full message, with the subject; null if there is none.</param>
        public void SetMessage(string message)
        {
            string[] parts = (message ?? "").Replace("\r\n", "\n").Trim().Split(new[] { "\n\n" }, 2, StringSplitOptions.None);
            body = parts.Length < 2 ? "" : Cut(parts[1].Trim('\n'));
            var h = PropertyChanged;
            if (h == null) return;
            h(this, new PropertyChangedEventArgs("Body"));
            h(this, new PropertyChangedEventArgs("BodyVis"));
        }

        /// <summary>Keeps as much text as the bubble has room for.</summary>
        static string Cut(string text)
        {
            var kept = new StringBuilder();
            int room = MaxLines;
            foreach (string line in text.Split('\n').Select(l => l.TrimEnd()))
            {
                int needed = 1 + Math.Max(0, line.Length - 1) / LineLength;
                if (needed > room) return kept + (room > 0 ? line.Substring(0, room * LineLength - 1).TrimEnd() : "") + "…";
                kept.Append(line).Append('\n');
                room -= needed;
            }
            return kept.ToString().TrimEnd();
        }
    }
}
