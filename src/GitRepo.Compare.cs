using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Twigline
{
    /// <summary>The two versions a file is compared in, when they are not a commit and its parent.</summary>
    public class DiffRange
    {
        /// <summary>Stands for the files on disk where a commit SHA is expected.</summary>
        public const string WorkingTree = "working tree";

        public string From;
        public string To;   // SHA or WorkingTree

        public bool ToDisk { get { return To == WorkingTree; } }
        public string Text { get { return From.Substring(0, 7) + "  →  " + (ToDisk ? To : To.Substring(0, 7)); } }

        public static bool Same(DiffRange a, DiffRange b)
        {
            return a == b || (a != null && b != null && a.From == b.From && a.To == b.To);
        }
    }

    /// <summary>How two versions are related.</summary>
    public class Relation
    {
        public string Base;                  // the newest commit both have; null if they have no history in common
        public int OnlyInFrom, OnlyInTo;     // commits
    }

    // Comparing two versions
    public partial class GitRepo
    {
        public async Task<Relation> RelationAsync(string from, string to)
        {
            Task<GitResult> mergeBase = GitRunner.RunAsync(Root, "merge-base", from, to);
            Task<GitResult> count = GitRunner.RunAsync(Root, "rev-list", "--left-right", "--count", from + "..." + to);
            await Task.WhenAll(mergeBase, count);
            string[] n = Need(count.Result).Trim().Split('\t');
            return new Relation { Base = mergeBase.Result.Ok ? mergeBase.Result.Out.Trim() : null, OnlyInFrom = int.Parse(n[0]), OnlyInTo = int.Parse(n[1]) };
        }

        public async Task<List<FileItem>> CompareFilesAsync(DiffRange r)
        {
            string raw = Need(await GitRunner.RunAsync(Root, new[] { "diff", "--no-ext-diff", "--name-status", "-M", "-z", r.From, r.ToDisk ? null : r.To, "--" }.Where(x => x != null).ToArray()));
            // A file with conflicts is listed twice
            List<FileItem> list = ParseNameStatus(raw).GroupBy(f => f.Path).Select(g => g.First()).ToList();
            foreach (FileItem f in list) f.Range = r;
            return list;
        }
    }
}
