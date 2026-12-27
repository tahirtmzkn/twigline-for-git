using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Twigline
{
    public enum RebaseAction { Pick, Reword, Squash, Drop }

    /// <summary>A commit in an interactive rebase and what happens to it.</summary>
    public class RebaseStep : INotifyPropertyChanged
    {
        static readonly Themed<SolidColorBrush>[] Fores = { Palette.Brush("#8A90A0", "#5D6578"), Palette.Lane[0], Palette.Lane[4], Palette.Lane[7] };
        static readonly Themed<SolidColorBrush>[] Backs = { Palette.Brush("#338A90A0", "#285D6578"), Palette.LaneDim[0], Palette.LaneDim[4], Palette.LaneDim[7] };

        public event PropertyChangedEventHandler PropertyChanged;

        public readonly string Sha, OldMessage;
        public string Author { get; private set; }
        public string ShortSha { get { return Sha.Substring(0, 7); } }

        RebaseAction action;
        string message;

        public RebaseStep(string sha, string author, string text)
        {
            Sha = sha;
            Author = author;
            OldMessage = message = text;
        }

        public RebaseAction Action
        {
            get { return action; }
            set { action = value; Refresh(); }
        }

        public string Message
        {
            get { return message; }
            set { message = value; Refresh(); }
        }

        /// <summary>A new message only counts if the commit is not dropped or kept as it is.</summary>
        public string FinalMessage { get { return (action == RebaseAction.Pick ? OldMessage : message).Trim(); } }

        public bool IsChanged { get { return action == RebaseAction.Reword ? FinalMessage != OldMessage.Trim() : action != RebaseAction.Pick; } }

        public string Subject { get { return FinalMessage.Split('\n')[0]; } }
        public string ActionText { get { return action.ToString(); } }
        public Brush ActionFore { get { return Fores[(int)action]; } }
        public Brush ActionBack { get { return Backs[(int)action]; } }
        public Visibility ArrowVis { get { return action == RebaseAction.Squash ? Visibility.Visible : Visibility.Collapsed; } }
        public TextDecorationCollection Strike { get { return action == RebaseAction.Drop ? TextDecorations.Strikethrough : null; } }
        public double Strength { get { return action == RebaseAction.Drop ? 0.5 : 1; } }

        void Refresh()
        {
            var h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(""));
        }
    }

    /// <summary>A commit after the rebase: the commit that is kept and the ones squashed into it, oldest first.</summary>
    public class RebaseGroup
    {
        public readonly List<RebaseStep> Steps = new List<RebaseStep>();

        public string Message { get { return string.Join("\n\n", Steps.Select(s => s.FinalMessage).Where(m => m != "")); } }

        /// <summary>Squashed commits without a commit below them end up in a group of their own, which Error reports.</summary>
        /// <param name="newestFirst">The steps in the order of the graph.</param>
        public static List<RebaseGroup> Of(IEnumerable<RebaseStep> newestFirst)
        {
            var list = new List<RebaseGroup>();
            foreach (RebaseStep s in newestFirst.Reverse().Where(s => s.Action != RebaseAction.Drop))
            {
                if (s.Action != RebaseAction.Squash || list.Count == 0) list.Add(new RebaseGroup());
                list[list.Count - 1].Steps.Add(s);
            }
            return list;
        }

        /// <summary>Why the rebase cannot be started like this, or null.</summary>
        public static string Error(IEnumerable<RebaseStep> newestFirst)
        {
            List<RebaseGroup> groups = Of(newestFirst);
            if (groups.Count == 0) return "At least one commit has to stay. To go back to an earlier commit, use Reset in the menu of that commit.";
            if (groups[0].Steps[0].Action == RebaseAction.Squash) return "Commit " + groups[0].Steps[0].ShortSha + " cannot be squashed, because there is no commit below it in this list.";
            RebaseGroup empty = groups.FirstOrDefault(g => g.Message == "" && g.Steps.Any(s => s.IsChanged));
            return empty == null ? null : "Write a message for commit " + empty.Steps[0].ShortSha + ".";
        }
    }
}
