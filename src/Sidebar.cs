using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Twigline
{
    public enum NodeKind { Section, Folder, Repo, Ref, Worktree, Stash }

    public class SideNode
    {
        static readonly Brush Normal = Palette.Brush("#C3C8D4"), Active = Palette.Brush("#4FD0EC"), Head = Palette.Brush("#8A90A0");

        public string Key { get; set; }
        public NodeKind Kind;
        public string Text { get; set; }
        public string Glyph { get; set; }
        public string Extra { get; set; }
        public string Tip { get; set; }
        public int Depth;
        public bool IsCurrent;
        public bool Collapsed;
        public GitRef Ref;
        public Worktree Tree;
        public Stash Stash;
        public string Path;

        public bool CanToggle { get { return Kind == NodeKind.Section || Kind == NodeKind.Folder; } }
        public string Chevron { get { return !CanToggle ? "" : Collapsed ? "\uE76C" : "\uE70D"; } }
        public Thickness Indent { get { return new Thickness(6 + Depth * 14, 0, 0, 0); } }
        public Brush Fore { get { return Kind == NodeKind.Section ? Head : IsCurrent ? Active : Normal; } }
        public FontWeight Weight { get { return Kind == NodeKind.Section || IsCurrent ? FontWeights.SemiBold : FontWeights.Normal; } }
        public double Size { get { return Kind == NodeKind.Section ? 11 : 13; } }
        public Visibility AddVis { get; set; }
        public bool CanSolo { get { return Kind == NodeKind.Ref; } }
        public bool IsSolo { get { return Ref != null && Ref.Solo; } }
        public Visibility RemoveVis { get { return Kind == NodeKind.Repo ? Visibility.Visible : Visibility.Collapsed; } }

        public SideNode() { AddVis = Visibility.Collapsed; }
    }

    /// <summary>Builds the sidebar as a flat list of collapsible rows.</summary>
    public class Sidebar
    {
        public const string Repos = "s:repos", Local = "s:local", Trees = "s:trees", Tags = "s:tags";
        readonly HashSet<string> collapsed = new HashSet<string> { Tags };
        List<SideNode> list;

        public void Toggle(SideNode n)
        {
            if (!collapsed.Remove(n.Key)) collapsed.Add(n.Key);
        }

        public List<SideNode> Build(RepoStore store, GitRepo repo, Snapshot snap)
        {
            list = new List<SideNode>();
            if (Section(Repos, "REPOSITORIES", store.Repos.Count, repo != null || store.Repos.Count > 0))
                foreach (string p in store.Repos)
                    list.Add(new SideNode
                    {
                        Key = "r:" + p, Kind = NodeKind.Repo, Depth = 1, Path = p, Tip = p, Glyph = "\uE8F1",
                        Text = System.IO.Path.GetFileName(p.TrimEnd('\\')),
                        IsCurrent = string.Equals(store.Last, p, StringComparison.OrdinalIgnoreCase)
                    });
            if (repo == null || snap == null) return list;

            Refs(Local, "LOCAL", RefKind.Local, "\uE7F8", snap);
            Refs("s:remote", "REMOTE", RefKind.Remote, "\uE753", snap);
            if (Section(Trees, "WORKING TREES", snap.Worktrees.Count, true))
                foreach (Worktree w in snap.Worktrees)
                    list.Add(new SideNode
                    {
                        Key = "w:" + w.Path, Kind = NodeKind.Worktree, Depth = 1, Tree = w, Path = w.Path, Glyph = "\uF12B",
                        Text = System.IO.Path.GetFileName(w.Path.TrimEnd('\\')),
                        Extra = w.Missing ? "missing" : w.Branch ?? "detached",
                        Tip = w.Path + "\nBranch: " + (w.Branch ?? "(detached)") + "\nDouble-click to open",
                        IsCurrent = string.Equals(w.Path, repo.Root, StringComparison.OrdinalIgnoreCase)
                    });
            if (Section("s:stashes", "STASHES", snap.Stashes.Count, false))
                foreach (Stash s in snap.Stashes)
                    list.Add(new SideNode
                    {
                        Key = "h:" + s.Sha, Kind = NodeKind.Stash, Depth = 1, Stash = s, Glyph = "\uE7B8", Text = s.Text,
                        Tip = s.Text + "\n" + s.Date.ToString("d MMM yyyy HH:mm") + "\nRight-click to apply, pop or delete"
                    });
            Refs(Tags, "TAGS", RefKind.Tag, "\uE8EC", snap);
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

        void Refs(string key, string title, RefKind kind, string glyph, Snapshot snap)
        {
            var refs = snap.Refs.Where(r => r.Kind == kind).ToList();
            if (Section(key, title, refs.Count, kind != RefKind.Remote)) Folder(key, refs, 0, 1, glyph);
        }

        // Turns names such as "feature/login" into a folder tree.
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
