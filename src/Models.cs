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
        static readonly string[] LightHex = { "#1391B1", "#8A52D3", "#CC4585", "#CB6420", "#A67F0E", "#3B943A", "#3A70DC", "#C9414A", "#1F8F76", "#94694A" };
        public static readonly Themed<SolidColorBrush>[] Lane = Hex.Zip(LightHex, (d, l) => Brush(d, l)).ToArray();
        public static readonly Themed<SolidColorBrush>[] LaneDim = Hex.Zip(LightHex, (d, l) => Brush("#55" + d.Substring(1), "#38" + l.Substring(1))).ToArray();

        /// <summary>For the band between a commit in the graph and its message.</summary>
        public static readonly Themed<SolidColorBrush>[] LaneBand = Hex.Zip(LightHex, (d, l) => Brush("#2A" + d.Substring(1), "#22" + l.Substring(1))).ToArray();

        /// <summary>For a sign on LaneDim.</summary>
        public static readonly Themed<SolidColorBrush>[] LaneSign = Hex.Zip(LightHex, (d, l) => Brush(Mix(d, 255, 0.45), Mix(l, 0, 0.25))).ToArray();

        /// <summary>Moves a color toward white (255) or black (0).</summary>
        static string Mix(string hex, int end, double part)
        {
            return "#" + string.Concat(new[] { 1, 3, 5 }.Select(i => System.Convert.ToInt32(hex.Substring(i, 2), 16)).Select(v => ((int)(v + (end - v) * part)).ToString("X2")));
        }

        public static Themed<SolidColorBrush> Brush(string dark, string light) { return new Themed<SolidColorBrush>(Brush(dark), Brush(light)); }

        public static SolidColorBrush Brush(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }
    }

    /// <summary>A commit that can be clicked to go to it.</summary>
    public class ShaLink
    {
        public string Sha { get; set; }
        public string Short { get { return Sha.Substring(0, 7); } }
    }

    /// <summary>Head is only used for the label of a commit that is checked out without a branch.</summary>
    public enum RefKind { Local, Remote, Tag, Head }

    public class GitRef
    {
        public string Name;
        public RefKind Kind;
        public string Sha;
        public bool IsHead;
        public int Ahead, Behind;
        public bool Solo;
        /// <summary>The name without the remote: origin/main is main.</summary>
        public string ShortName { get { return Kind == RefKind.Remote ? Name.Substring(Name.IndexOf('/') + 1) : Name; } }
        public string FullName { get { return (Kind == RefKind.Local ? "refs/heads/" : Kind == RefKind.Remote ? "refs/remotes/" : "refs/tags/") + Name; } }
    }

    /// <summary>A repository on a server that this one knows by a name.</summary>
    public class GitRemote
    {
        public string Name, Url;

        /// <summary>null if pushes go to the same address.</summary>
        public string PushUrl;

        /// <summary>The address without a user name and password.</summary>
        public string Address { get { return System.Text.RegularExpressions.Regex.Replace(Url, "^(https?://)[^/@]*@", "$1"); } }
    }

    public class Worktree
    {
        public string Path;
        public string Branch;
        public string Sha;
        public bool Bare, Locked, Missing;

        /// <summary>The folder of the repository itself. It cannot be deleted.</summary>
        public bool Main;
    }

    public class RefLabel
    {
        public GitRef Ref;
        /// <summary>The remote branch of the same name on the same commit; null when there is none.</summary>
        public GitRef Remote;
        /// <summary>The number of the color; -1 until LabelColors has chosen one.</summary>
        public int Color = -1;
        public string Text { get; set; }
        public string Glyph { get; set; }
        public string RemoteGlyph { get; set; }
        public FontWeight Weight { get; set; }
        static readonly Themed<SolidColorBrush> Ink = Palette.Brush("#D5D8DF", "#1F2430"), HeadInk = Palette.Brush("#11141B", "#FFFFFF"), Quiet = Palette.Brush("#8A90A0", "#5D6578");

        /// <summary>The branch that is checked out, or HEAD if there is none, is filled with its color.</summary>
        public Brush Back { get { return (Ref.IsHead ? Palette.Lane : Palette.LaneDim)[Color]; } }
        public Brush Fore { get { return Ref.IsHead ? HeadInk : Ink; } }
        public Brush ExtraFore { get { return Ref.IsHead ? HeadInk : Quiet; } }
        public Brush Edge { get { return Palette.Lane[Color]; } }
        public string Extra { get { return ((Ref.Ahead > 0 ? "↑" + Ref.Ahead + " " : "") + (Ref.Behind > 0 ? "↓" + Ref.Behind : "")).Trim(); } }
    }

    public enum SegKind { Pass, In, Out }

    public struct Seg
    {
        public int From, To;
        public SegKind Kind;
        public bool Dashed;
        public CommitRow Child;
        public string Parent;
        public bool First;
    }

    public class CommitRow : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        public string Sha { get; set; }
        public string[] Parents = new string[0];
        public string Author { get; set; }
        public string Email;
        /// <summary>When the commit was made or last rewritten, for example by a rebase. The graph is in this order.</summary>
        public DateTime Date;
        /// <summary>When the change was first written.</summary>
        public DateTime Authored;
        public bool IsWip { get; set; }
        public bool IsHead;
        public Stash Stash;
        public List<GitRef> Refs = new List<GitRef>();

        public int Column;
        /// <summary>The number of lanes in the whole graph.</summary>
        public int LaneCount;
        public CommitRow LineTop;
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
        /// <summary>true if this commit does not fit the search or the author filter.</summary>
        public bool Faded
        {
            get { return faded; }
            set
            {
                if (faded == value) return;
                faded = value;
                var h = PropertyChanged;
                if (h == null) return;
                h(this, new PropertyChangedEventArgs("TextOpacity"));
                h(this, new PropertyChangedEventArgs("Faded"));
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
        BuildResult build;
        /// <summary>The result of the build of this commit; null if there is none or if it is not known.</summary>
        public BuildResult Build
        {
            get { return build; }
            set
            {
                if (build == value) return;
                build = value;
                var h = PropertyChanged;
                if (h != null) h(this, new PropertyChangedEventArgs("Build"));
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
        /// <summary>Short for the list: the time for this year, the year for older commits. Tip has both.</summary>
        public string DateText { get { return IsWip ? "" : Date.ToString(Date.Year == DateTime.Now.Year ? "d MMM HH:mm" : "d MMM yyyy"); } }
        /// <summary>Has both dates if they are different.</summary>
        public string LongDate { get { return Authored == Date ? Long(Date) : "authored " + Long(Authored) + "\ncommitted " + Long(Date); } }
        /// <summary>The same dates in one line.</summary>
        public string LineDate { get { return Authored == Date ? Long(Date) : Middle(Authored) + ", committed " + Middle(Date); } }
        CommitTip tip;
        /// <summary>null for the working tree.</summary>
        public CommitTip Tip { get { return IsWip ? null : tip ?? (tip = new CommitTip(this)); } }
        static string Long(DateTime d) { return d.ToString("d MMMM yyyy HH:mm"); }
        static string Middle(DateTime d) { return d.ToString("d MMM yyyy HH:mm"); }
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
        public List<RefLabel> Labels { get; private set; }
        public string MoreText { get; private set; }
        public string RefsTip { get; private set; }

        /// <summary>A branch and its remote branch share a label when both are on this commit. LabelColors sets the colors.</summary>
        /// <param name="manyRemotes">Keeps the names of the remotes in the labels, except for origin.</param>
        /// <param name="detached">Adds a HEAD label, because this commit is checked out without a branch.</param>
        public void BuildLabels(bool manyRemotes, bool detached)
        {
            List<GitRef> refs = Refs;
            if (detached) refs = refs.Concat(new[] { new GitRef { Kind = RefKind.Head, Name = "HEAD", Sha = Sha, IsHead = true } }).ToList();
            if (refs.Count == 0) return;
            Labels = refs.OrderByDescending(r => r.IsHead).ThenBy(r => r.Kind).ThenBy(r => r.Name).Select(r => new RefLabel
            {
                Ref = r,
                Text = manyRemotes && !r.Name.StartsWith("origin/") ? r.Name : r.ShortName,
                Glyph = GlyphOf(r),
                Weight = r.IsHead ? FontWeights.Bold : FontWeights.Normal
            }).ToList();
            foreach (RefLabel local in Labels.Where(l => l.Ref.Kind == RefKind.Local).ToList())
            {
                RefLabel remote = Labels.FirstOrDefault(l => l.Ref.Kind == RefKind.Remote && l.Ref.ShortName == local.Text && l.Text == local.Text);
                if (remote == null) continue;
                local.Remote = remote.Ref;
                local.RemoteGlyph = remote.Glyph;
                Labels.Remove(remote);
            }
            MainLabel = Labels[0];
            if (Labels.Count > 1) MoreText = "+" + (Labels.Count - 1);
            else RefsTip = MainLabel.Ref.Name + (MainLabel.Remote == null ? "" : "\n" + MainLabel.Remote.Name) + (detached ? "\nNo branch is checked out" : MainLabel.Ref.IsHead ? "" : "\nDouble-click to check out");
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
        public string OldPath;
        public char Code;
        public bool Staged;
        public string Conflict;
        public DiffRange Range;
        public string Sha;
        public bool InTree;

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
            public string Name, Sign;
            public int Color;
            public Look(string name, string sign, int color) { Name = name; Sign = sign; Color = color; }
        }

        static readonly Dictionary<char, Look> Looks = new Dictionary<char, Look>
        {
            { '?', new Look("New file", "plus", 5) }, { 'A', new Look("Added", "plus", 5) }, { 'M', new Look("Modified", "pencil", 4) },
            { 'D', new Look("Deleted", "minus", 7) }, { 'R', new Look("Renamed", "arrow", 6) }, { 'C', new Look("Copied", "copy", 6) },
            { 'U', new Look("Conflict", "alert", 3) }
        };

        Look State { get { Look l; return Looks.TryGetValue(Code, out l) ? l : Looks['M']; } }
        public string StateName { get { return State.Name; } }
        public string StateSign { get { return State.Sign; } }
        public Brush StateFore { get { return Palette.LaneSign[State.Color]; } }
        public Brush StateBack { get { return Palette.LaneDim[State.Color]; } }
        public string ActionText { get { return Staged ? "Unstage" : "Stage"; } }
    }

    /// <summary>A line of a file as it is drawn by DiffText.</summary>
    public class CodeLine
    {
        public string Text { get; set; }
        public List<Mark> Marks;
        public List<Token> Tokens;
        public virtual int Prefix { get { return 0; } }
        public virtual Brush MarkBack { get { return null; } }
    }

    public class DiffLine : CodeLine, INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        static readonly Themed<SolidColorBrush> AddB = Palette.Brush("#223D2C", "#DFF4E4"), DelB = Palette.Brush("#472529", "#FBE3E4"), HunkB = Palette.Brush("#25303F", "#E4ECF7"), FillB = Palette.Brush("#15171D", "#ECEEF2");
        static readonly Themed<SolidColorBrush> TextF = Palette.Brush("#D5D8DF", "#1F2430"), HunkF = Palette.Brush("#7FA6D8", "#35609A"), MetaF = Palette.Brush("#8A90A0", "#5D6578");
        static readonly Themed<SolidColorBrush> AddPickedB = Palette.Brush("#264533", "#D0EDD8"), DelPickedB = Palette.Brush("#4E292E", "#F7D3D6");
        static readonly Themed<SolidColorBrush> NoF = Palette.Brush("#B38A90A0", "#D05D6578"), PickedB = Palette.Brush("#2A5268", "#A9D3EA"), PickedF = Palette.Brush("#FFFFFF", "#1F2430");
        static readonly Themed<SolidColorBrush> AddMarkB = Palette.Brush("#6048D080", "#703CB868"), DelMarkB = Palette.Brush("#70FF6B78", "#60EE5564");

        public string OldNo { get; set; }
        public string NewNo { get; set; }
        public char Kind;
        public string Raw;
        public DiffLine Source;
        public string HunkText { get; set; }
        public Visibility HunkVis { get { return HunkText == null ? Visibility.Collapsed : Visibility.Visible; } }
        public Visibility DiscardVis { get; set; }

        public bool IsChange { get { return Kind == '+' || Kind == '-'; } }
        public override int Prefix { get { return Source == null && (IsChange || Kind == ' ') ? 1 : 0; } }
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
        public Brush NoFore { get { return picked ? PickedF : NoF; } }
        public Brush Back { get { return Kind == '+' ? picked ? AddPickedB : AddB : Kind == '-' ? picked ? DelPickedB : DelB : Kind == '@' ? HunkB : Kind == 'x' ? FillB : Brushes.Transparent; } }
        public Brush Fore { get { return Kind == '@' ? HunkF : Kind == 'm' ? MetaF : TextF; } }
    }
}
