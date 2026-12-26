using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Twigline
{
    public static class Palette
    {
        static readonly string[] Hex = { "#2BB6D6", "#A06BE0", "#E0609B", "#E8823A", "#D9B43A", "#5FBF5A", "#4E86F0", "#E0555A", "#35B79A", "#B48A6A" };
        public static readonly SolidColorBrush[] Lane = Hex.Select(h => Brush(h)).ToArray();
        public static readonly SolidColorBrush[] LaneDim = Hex.Select(h => Brush("#55" + h.Substring(1))).ToArray();

        public static SolidColorBrush Brush(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }
    }

    public enum RefKind { Local, Remote, Tag }

    public class GitRef
    {
        public string Name;        // main, origin/main, v1.0
        public RefKind Kind;
        public string Sha;
        public bool IsHead;
        public int Ahead, Behind;
        public bool Solo;          // the graph shows only this branch and other ones with this mark
        public string FullName { get { return (Kind == RefKind.Local ? "refs/heads/" : Kind == RefKind.Remote ? "refs/remotes/" : "refs/tags/") + Name; } }
    }

    public class Worktree
    {
        public string Path;
        public string Branch;      // null: detached
        public string Sha;
        public bool Bare, Locked, Missing;
    }

    public class RefLabel
    {
        public GitRef Ref;
        public int Color;
        public string Text { get; set; }
        public string Glyph { get; set; }
        public FontWeight Weight { get; set; }
        public Brush Back { get; set; }
        public Brush Edge { get; set; }
        public string Extra { get { return ((Ref.Ahead > 0 ? "↑" + Ref.Ahead + " " : "") + (Ref.Behind > 0 ? "↓" + Ref.Behind : "")).Trim(); } }
    }

    public enum SegKind { Pass, In, Out }

    public struct Seg
    {
        public int From, To;
        public SegKind Kind;
        public bool Dashed;
        public CommitRow Child;    // the line runs from this commit…
        public string Parent;      // …down to this one
        public bool First;         // to its first parent; false for the lines of a merge
    }

    public class CommitRow : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        public string Sha { get; set; }
        public string[] Parents = new string[0];
        public string Author { get; set; }
        public string Email;
        public DateTime Date;
        public bool IsWip { get; set; }
        public bool IsHead;
        public Stash Stash;        // if not null, this row is a stash
        public List<GitRef> Refs = new List<GitRef>();

        public int Column;
        public CommitRow LineTop;  // the newest commit on the line this one is on
        public List<Seg> Segs = new List<Seg>();

        string subject;
        public string Subject
        {
            get { return subject; }
            set
            {
                subject = value;
                var h = PropertyChanged;
                if (h != null) h(this, new PropertyChangedEventArgs("Subject"));
            }
        }

        /// <summary>Message, author and branches in the form used by the search; null until the search is opened.</summary>
        public string SearchText;

        bool faded;
        /// <summary>true while a search is open and this commit is not a match.</summary>
        public bool Faded
        {
            get { return faded; }
            set
            {
                if (faded == value) return;
                faded = value;
                var h = PropertyChanged;
                if (h != null) h(this, new PropertyChangedEventArgs("TextOpacity"));
            }
        }
        Highlight highlight;
        /// <summary>The branch the mouse is on; null: nothing is faded because of it.</summary>
        public Highlight Highlight
        {
            get { return highlight; }
            set
            {
                if (highlight == value) return;
                highlight = value;
                var h = PropertyChanged;
                if (h == null) return;
                h(this, new PropertyChangedEventArgs("Highlight"));
                h(this, new PropertyChangedEventArgs("TextOpacity"));
            }
        }
        ImageSource avatar;
        /// <summary>The profile picture of the author; null if there is none.</summary>
        public ImageSource Avatar
        {
            get { return avatar; }
            set
            {
                if (avatar == value) return;
                avatar = value;
                var h = PropertyChanged;
                if (h != null) h(this, new PropertyChangedEventArgs("Avatar"));
            }
        }
        bool compared;
        /// <summary>true for the version that is compared with the selected one.</summary>
        public bool Compared
        {
            get { return compared; }
            set
            {
                if (compared == value) return;
                compared = value;
                var h = PropertyChanged;
                if (h != null) h(this, new PropertyChangedEventArgs("Compared"));
            }
        }
        public double TextOpacity { get { return faded || (highlight != null && !highlight.Has(this)) ? 0.35 : 1; } }

        public string ShortSha { get { return IsWip ? "" : Sha.Substring(0, 7); } }
        /// <summary>Short for the list: the time for this year, the year for older commits. RowTip has both.</summary>
        public string DateText { get { return IsWip ? "" : Date.ToString(Date.Year == DateTime.Now.Year ? "d MMM HH:mm" : "d MMM yyyy"); } }
        public string RowTip { get { return IsWip ? null : Subject + "\n\n" + Author + "\n" + Date.ToString("d MMMM yyyy HH:mm") + "\n" + ShortSha; } }
        public FontWeight SubjectWeight { get { return IsHead ? FontWeights.SemiBold : FontWeights.Normal; } }

        public string Initials
        {
            get
            {
                var w = (Author ?? "").Split(new[] { ' ', '.', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
                if (w.Length == 0) return "?";
                string s = w[0].Substring(0, 1) + (w.Length > 1 ? w[w.Length - 1].Substring(0, 1) : "");
                return s.ToUpper();
            }
        }

        public RefLabel MainLabel { get; private set; }
        public List<RefLabel> Labels { get; private set; }   // the main label and the ones behind "+3"
        public string MoreText { get; private set; }
        public string RefsTip { get; private set; }

        /// <summary>LabelColors sets the colors.</summary>
        public void BuildLabels()
        {
            if (Refs.Count == 0) return;
            Labels = Refs.OrderByDescending(r => r.IsHead).ThenBy(r => r.Kind).ThenBy(r => r.Name).Select(r => new RefLabel
            {
                Ref = r,
                Text = r.Name,
                Glyph = GlyphOf(r),
                Weight = r.IsHead ? FontWeights.Bold : FontWeights.Normal
            }).ToList();
            MainLabel = Labels[0];
            // Several labels open as a list instead of a tip
            if (Labels.Count > 1) MoreText = "+" + (Labels.Count - 1);
            else RefsTip = MainLabel.Text + (MainLabel.Ref.IsHead ? "" : "\nDouble-click to check out");
        }

        static string GlyphOf(GitRef r)
        {
            if (r.IsHead) return "\uE73E";
            return r.Kind == RefKind.Local ? "\uE7F8" : r.Kind == RefKind.Remote ? "\uE753" : "\uE8EC";
        }
    }

    public class FileItem : FileRow
    {
        public string Path;
        public string OldPath;     // old path of a renamed file
        public char Code;          // M A D R C T U ?
        public bool Staged;
        public string Conflict;    // git's XY code for a conflict: UU, DU, UD…
        public DiffRange Range;    // set in a comparison of two versions
        public string Sha;         // set when the diff must be read from another commit (untracked files in a stash)
        public bool InTree;        // the row above it shows the folder

        int added = -1, removed = -1;
        public override int Added { get { return added; } }
        public override int Removed { get { return removed; } }
        public void SetCount(int plus, int minus) { added = plus; removed = minus; Refresh(); }

        public string Name { get { return System.IO.Path.GetFileName(Path.TrimEnd('/')); } }
        public string Dir
        {
            get { int i = Path.TrimEnd('/').LastIndexOf('/'); return i < 0 ? "" : Path.Substring(0, i); }
        }
        public string DirText { get { return InTree ? "" : Dir; } }
        public string Tip { get { return OldPath == null ? Path : OldPath + "  →  " + Path; } }

        class Look
        {
            public string Name, Glyph;
            public Brush Fore, Back;
            public Look(string name, string glyph, int color) { Name = name; Glyph = glyph; Fore = Palette.Lane[color]; Back = Palette.LaneDim[color]; }
        }

        static readonly Dictionary<char, Look> Looks = new Dictionary<char, Look>
        {
            { '?', new Look("New file", "\uE710", 5) }, { 'A', new Look("Added", "\uE710", 5) }, { 'M', new Look("Modified", "\uE70F", 4) },
            { 'D', new Look("Deleted", "\uE738", 7) }, { 'R', new Look("Renamed", "\uE72A", 6) }, { 'C', new Look("Copied", "\uE8C8", 6) },
            { 'U', new Look("Conflict", "\uE7BA", 3) }
        };

        Look State { get { Look l; return Looks.TryGetValue(Code, out l) ? l : Looks['M']; } }
        public string StateName { get { return State.Name; } }
        public string StateGlyph { get { return State.Glyph; } }
        public Brush StateFore { get { return State.Fore; } }
        public Brush StateBack { get { return State.Back; } }
        public string ActionText { get { return Staged ? "Unstage" : "Stage"; } }
    }

    /// <summary>A line of a file as it is drawn by DiffText.</summary>
    public class CodeLine
    {
        public string Text { get; set; }
        public List<Mark> Marks;     // the words that changed; null: the whole line
        public List<Token> Tokens;   // the colored parts; null: none
        public virtual int Prefix { get { return 0; } }   // characters before the code
        public virtual Brush MarkBack { get { return null; } }
    }

    public class DiffLine : CodeLine, INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        static readonly Brush AddB = Palette.Brush("#223D2C"), DelB = Palette.Brush("#472529"), HunkB = Palette.Brush("#25303F"), FillB = Palette.Brush("#15171D");
        static readonly Brush TextF = Palette.Brush("#D5D8DF"), HunkF = Palette.Brush("#7FA6D8"), MetaF = Palette.Brush("#8A90A0");
        static readonly Brush AddPickedB = Palette.Brush("#264533"), DelPickedB = Palette.Brush("#4E292E");
        static readonly Brush NoF = Palette.Brush("#B38A90A0"), PickedB = Palette.Brush("#2A5268");
        // Half transparent, so that they also work on a selected line
        static readonly Brush AddMarkB = Palette.Brush("#6048D080"), DelMarkB = Palette.Brush("#70FF6B78");

        public string OldNo { get; set; }
        public string NewNo { get; set; }
        public char Kind;          // '+', '-', ' ', '@', 'm' (info), 'x' (filler in the split view)
        public string Raw;         // the line as git printed it, one character per byte
        public DiffLine Source;    // in the split view: the line of the diff this one was made from
        public string HunkText { get; set; }       // label of the hunk button; null: no buttons
        public Visibility HunkVis { get { return HunkText == null ? Visibility.Collapsed : Visibility.Visible; } }
        public Visibility DiscardVis { get; set; }

        public bool IsChange { get { return Kind == '+' || Kind == '-'; } }
        public override int Prefix { get { return Source == null && (IsChange || Kind == ' ') ? 1 : 0; } }   // the split view has no +/-
        public override Brush MarkBack { get { return Kind == '+' ? AddMarkB : DelMarkB; } }

        bool current;
        /// <summary>Part of the change that was jumped to.</summary>
        public bool Current
        {
            get { return current; }
            set
            {
                if (current == value) return;
                current = value;
                var h = PropertyChanged;
                if (h != null) h(this, new PropertyChangedEventArgs("Strip"));
            }
        }
        public Brush Strip { get { return current ? Palette.Lane[0] : Brushes.Transparent; } }

        Mark? selected;
        /// <summary>The part of the text that is selected with the mouse. One character more than the text stands for the line break.</summary>
        public Mark? Selected
        {
            get { return selected; }
            set
            {
                if (Nullable.Equals(selected, value)) return;
                selected = value;
                var h = PropertyChanged;
                if (h != null) h(this, new PropertyChangedEventArgs("Selected"));
            }
        }

        bool picked;
        /// <summary>Selected for staging, unstaging or discarding.</summary>
        public bool Picked
        {
            get { return picked; }
            set
            {
                if (picked == value) return;
                picked = value;
                var h = PropertyChanged;
                if (h == null) return;
                foreach (string p in new[] { "Back", "NoBack", "NoFore" }) h(this, new PropertyChangedEventArgs(p));
            }
        }

        /// <summary>The line numbers show the selection, so that the code itself stays easy to read.</summary>
        public Brush NoBack { get { return picked ? PickedB : Brushes.Transparent; } }
        public Brush NoFore { get { return picked ? Brushes.White : NoF; } }
        public Brush Back { get { return Kind == '+' ? picked ? AddPickedB : AddB : Kind == '-' ? picked ? DelPickedB : DelB : Kind == '@' ? HunkB : Kind == 'x' ? FillB : Brushes.Transparent; } }
        public Brush Fore { get { return Kind == '@' ? HunkF : Kind == 'm' ? MetaF : TextF; } }
    }
}
