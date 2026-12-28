using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Twigline
{
    /// <summary>Adding, changing and deleting remote repositories, and deleting working trees.</summary>
    public partial class GitRepo
    {
        static List<GitRemote> ParseRemotes(string raw)
        {
            var list = new List<GitRemote>();
            foreach (string l in raw.Split('\0'))
            {
                Match m = Regex.Match(l, @"^remote\.([^\n]+)\.(url|pushurl)\n(.*)$", RegexOptions.Singleline);
                if (!m.Success) continue;
                string name = m.Groups[1].Value;
                GitRemote r = list.FirstOrDefault(x => x.Name == name);
                if (r == null) list.Add(r = new GitRemote { Name = name });
                if (m.Groups[2].Value == "url") r.Url = r.Url ?? m.Groups[3].Value;
                else r.PushUrl = r.PushUrl ?? m.Groups[3].Value;
            }
            return list.Where(r => r.Url != null).OrderBy(r => r.Name).ToList();
        }

        /// <summary>Returns an error text or null.</summary>
        public static string RemoteNameError(string n, IEnumerable<GitRemote> others)
        {
            if (n.Contains("/")) return "Not a valid name. Do not use a slash.";
            string error = RefNameError(n, new GitRef[0]);
            if (error != null) return error;
            return others.Any(r => string.Equals(r.Name, n, StringComparison.OrdinalIgnoreCase)) ? "A remote named \"" + n + "\" already exists." : null;
        }

        public async Task AddRemoteAsync(string name, string url) { Need(await GitRunner.RunAsync(Root, "remote", "add", "--", name, url)); }

        /// <summary>Also renames its branches in this repository, and local branches keep tracking them.</summary>
        public async Task RenameRemoteAsync(string name, string newName) { Need(await GitRunner.RunAsync(Root, "remote", "rename", "--", name, newName)); }

        public async Task SetRemoteUrlAsync(string name, string url) { Need(await GitRunner.RunAsync(Root, "remote", "set-url", "--", name, url)); }

        /// <summary>Changes nothing on the server.</summary>
        public async Task RemoveRemoteAsync(string name) { Need(await GitRunner.RunAsync(Root, "remote", "remove", "--", name)); }

        /// <summary>Returns false if the current branch and the other one have no commit in common.</summary>
        public async Task<bool> SharesHistoryAsync(string other) { return (await GitRunner.RunAsync(Root, "merge-base", "HEAD", other)).ExitCode != 1; }

        /// <summary>From now on, Pull and Push use this remote branch.</summary>
        public async Task FollowAsync(string branch, string upstream) { Need(await GitRunner.RunAsync(Root, "branch", "--set-upstream-to=" + upstream, branch)); }

        /// <summary>Merges a remote branch that has no commit in common with this one, or takes it over if there are no commits yet.</summary>
        public async Task JoinAsync(string branch, string upstream)
        {
            GitResult r = await GitRunner.RunAsync(Root, "merge", "--no-edit", "--ff", "--allow-unrelated-histories", upstream);
            if (r.Ok || InOperation) await FollowAsync(branch, upstream);
            NeedMerged(r, "Pull stopped because of conflicts.");
        }

        /// <summary>The number of files with uncommitted changes in another working tree.</summary>
        public static async Task<int> CountChangesAsync(Worktree w)
        {
            GitResult r = await GitRunner.RunAsync(w.Path, "status", "--porcelain", "--untracked-files=all", "--no-renames");
            return Lines(Need(r)).Length;
        }

        /// <summary>Whether a branch or tag leads to this commit.</summary>
        public async Task<bool> IsReachableAsync(string sha)
        {
            return Need(await GitRunner.RunAsync(Root, "for-each-ref", "--count=1", "--contains", sha)).Trim() != "";
        }

        /// <summary>The folder that git keeps the commits of all working trees in.</summary>
        public async Task<string> CommonFolderAsync()
        {
            string p = Need(await GitRunner.RunAsync(Root, "rev-parse", "--git-common-dir")).Trim();
            return Path.GetFullPath(Path.Combine(Root, p));
        }

        /// <summary>The folder goes to the Recycle Bin, so that also ignored files can be recovered.</summary>
        public async Task DeleteWorktreeAsync(Worktree w)
        {
            if (!w.Missing)
            {
                try { await Task.Run(() => Native.Recycle(new[] { w.Path })); }
                catch (GitException ex) { throw new GitException("The working tree was not deleted. A program may be using its folder, such as a terminal or an editor.\n" + w.Path + "\n\n" + ex.Message); }
                if (Directory.Exists(w.Path)) throw new GitException("The folder was not deleted: " + w.Path);
            }
            Need(await GitRunner.RunAsync(Root, "worktree", "remove", "--force", "--", w.Path.Replace(Path.DirectorySeparatorChar, '/')));
        }
    }
}
