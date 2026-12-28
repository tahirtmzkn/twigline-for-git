using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Twigline
{
    public enum NodeKind { Section, Folder, Ref, Worktree, Stash }

    public class SideNode
    {
        static readonly Themed<SolidColorBrush> Normal = Palette.Brush("#C3C8D4", "#333A49"), Active = Palette.Brush("#4FD0EC", "#0B7896"), Head = Palette.Brush("#8A90A0", "#5D6578");

        public string Key { get; set; }
        public NodeKind Kind;
        public string Text { get; set; }
        public string Glyph { get; set; }
        public string Extra { get; set; }
        public string Tip { get; set; }
        public int Depth;
        public bool IsCurrent;
        public bool Collapsed;
        /// <summary>A folder without entries.</summary>
        public bool Empty;
        public GitRef Ref;
        public GitRemote Remote;
        public Worktree Tree;
        public Stash Stash;
        public string Path;

        public bool CanToggle { get { return Kind == NodeKind.Section || Kind == NodeKind.Folder; } }
        public string Chevron { get { return !CanToggle || Empty ? "" : Collapsed ? "\uE76C" : "\uE70D"; } }
        public Thickness Indent { get { return new Thickness(6 + Depth * 14, 0, 0, 0); } }
        public Brush Fore { get { return Kind == NodeKind.Section ? Head : IsCurrent ? Active : Normal; } }
        public FontWeight Weight { get { return Kind == NodeKind.Section || IsCurrent ? FontWeights.SemiBold : FontWeights.Normal; } }
        public double Size { get { return Kind == NodeKind.Section ? 11 : 13; } }
        public Visibility AddVis { get; set; }
        public bool CanSolo { get { return Kind == NodeKind.Ref; } }
        public bool IsSolo { get { return Ref != null && Ref.Solo; } }

        public SideNode() { AddVis = Visibility.Collapsed; }
    }

    /// <summary>An icon with a number in the strip that is left when a panel is folded.</summary>
    public class StripTab
    {
        public string Key { get; set; }
        public string Glyph { get; set; }
        public string Count { get; set; }
        public string Tip { get; set; }
    }

    /// <summary>Builds the sidebar as a flat list of collapsible rows.</summary>
    public class Sidebar
    {
        public const string Local = "s:local", Remote = "s:remote", Trees = "s:trees", Tags = "s:tags";
        const string Stashes = "s:stashes";
        readonly HashSet<string> collapsed = new HashSet<string> { Tags };
        static readonly Dictionary<string, string> Glyphs = new Dictionary<string, string>
        {
            { Local, "\uE7F8" }, { Remote, "\uE753" }, { Trees, "\uF12B" }, { Stashes, "\uE7B8" }, { Tags, "\uE8EC" }
        };
        List<SideNode> list;

        public void Toggle(SideNode n)
        {
            if (!collapsed.Remove(n.Key)) collapsed.Add(n.Key);
        }

        /// <summary>Makes sure that the section is not collapsed.</summary>
        public void Open(string key) { collapsed.Remove(key); }

        /// <summary>The sections with the number of their entries.</summary>
        public static List<StripTab> Strip(IEnumerable<SideNode> nodes)
        {
            return nodes.Where(n => n.Kind == NodeKind.Section).Select(n => new StripTab { Key = n.Key, Glyph = Glyphs[n.Key], Count = n.Extra, Tip = n.Text[0] + n.Text.Substring(1).ToLowerInvariant() + ": " + n.Extra }).ToList();
        }

        public List<SideNode> Build(GitRepo repo, Snapshot snap)
        {
            list = new List<SideNode>();
            if (repo == null || snap == null) return list;

            Refs(Local, "LOCAL", RefKind.Local, snap);
            Remotes(snap);
            if (Section(Trees, "WORKING TREES", snap.Worktrees.Count, true))
                foreach (Worktree w in snap.Worktrees)
                    list.Add(new SideNode
                    {
                        Key = "w:" + w.Path, Kind = NodeKind.Worktree, Depth = 1, Tree = w, Path = w.Path, Glyph = Glyphs[Trees],
                        Text = System.IO.Path.GetFileName(w.Path.TrimEnd(System.IO.Path.DirectorySeparatorChar)),
                        Extra = w.Missing ? "missing" : w.Branch ?? "detached",
                        Tip = w.Path + "\nBranch: " + (w.Branch ?? "(detached)") + "\nDouble-click to open, right-click for more",
                        IsCurrent = Paths.Comparer.Equals(w.Path, repo.Root)
                    });
            if (Section(Stashes, "STASHES", snap.Stashes.Count, false))
                foreach (Stash s in snap.Stashes)
                    list.Add(new SideNode
                    {
                        Key = "h:" + s.Sha, Kind = NodeKind.Stash, Depth = 1, Stash = s, Glyph = Glyphs[Stashes], Text = s.Text,
                        Tip = s.Text + "\n" + s.Date.ToString("d MMM yyyy HH:mm") + "\nRight-click to apply, pop or delete"
                    });
            Refs(Tags, "TAGS", RefKind.Tag, snap);
            return list;
        }

        bool Section(string key, string title, int count, bool add)
        {
            bool c = collapsed.Contains(key);
            list.Add(new SideNode
            {
                Key = key, Kind = NodeKind.Section, Text = title, Extra = count.ToString(), Collapsed = c,
                Tip = title, AddVis = add ? Visibility.Visible : Visibility.Collapsed
            });
            return !c;
        }

        void Refs(string key, string title, RefKind kind, Snapshot snap)
        {
            var refs = snap.Refs.Where(r => r.Kind == kind).ToList();
            if (Section(key, title, refs.Count, kind == RefKind.Tag)) Folder(key, refs, 0, 1, Glyphs[key]);
        }

        /// <summary>Every remote repository is a folder with its branches, also if it has none yet.</summary>
        void Remotes(Snapshot snap)
        {
            List<GitRef> refs = snap.Refs.Where(r => r.Kind == RefKind.Remote).ToList();
            if (!Section(Remote, "REMOTE", refs.Count, true)) return;
            ILookup<GitRemote, GitRef> of = refs.ToLookup(r => snap.Remotes.Where(x => r.Name.StartsWith(x.Name + "/")).OrderByDescending(x => x.Name.Length).FirstOrDefault());
            foreach (GitRemote r in snap.Remotes)
            {
                string k = Remote + "/" + r.Name;
                bool empty = !of[r].Any(), c = !empty && collapsed.Contains(k);
                list.Add(new SideNode
                {
                    Key = k, Kind = NodeKind.Folder, Depth = 1, Text = r.Name, Remote = r, Empty = empty, Collapsed = c, Glyph = empty || c ? "\uF12B" : "\uED25",
                    Tip = r.Name + "\n" + r.Address + (empty ? "\nNo branches yet" : "") + "\nRight-click to fetch, edit or delete"
                });
                if (!c) Folder(k, of[r], r.Name.Length + 1, 2, Glyphs[Remote]);
            }
            Folder(Remote, of[null], 0, 1, Glyphs[Remote]);
        }

        /// <summary>Turns names such as "feature/login" into a folder tree.</summary>
        void Folder(string key, IEnumerable<GitRef> refs, int start, int depth, string glyph)
        {
            foreach (var g in refs.GroupBy(r => { int i = r.Name.IndexOf('/', start); return i < 0 ? null : r.Name.Substring(start, i - start); })
                                  .OrderBy(g => g.Key == null ? 1 : 0).ThenBy(g => g.Key))
            {
                if (g.Key == null)
                {
                    foreach (GitRef r in g.OrderBy(x => x.Name))
                        list.Add(new SideNode
                        {
                            Key = key + ":" + r.Name, Kind = NodeKind.Ref, Depth = depth, Ref = r, IsCurrent = r.IsHead,
                            Glyph = r.IsHead ? "\uE73E" : glyph, Text = r.Name.Substring(start),
                            Extra = ((r.Ahead > 0 ? "↑" + r.Ahead + " " : "") + (r.Behind > 0 ? "↓" + r.Behind : "")).Trim(),
                            Tip = r.Name + "\nDouble-click to check out, right-click for more"
                        });
                    continue;
                }
                string k = key + "/" + g.Key;
                bool c = collapsed.Contains(k);
                list.Add(new SideNode { Key = k, Kind = NodeKind.Folder, Depth = depth, Text = g.Key, Glyph = c ? "\uF12B" : "\uED25", Collapsed = c, Tip = g.Key });
                if (!c) Folder(k, g, start + g.Key.Length + 1, depth + 1, glyph);
            }
        }
    }
}
