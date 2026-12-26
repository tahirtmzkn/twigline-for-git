using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Twigline
{
    /// <summary>
    /// Interactive rebase. Git asks an editor for the list of steps and for every new message. Two small scripts take the place
    /// of the editor and hand out files that were written before. The first one copies these files into the folder git keeps
    /// for a running rebase, so they are there after a conflict and go away with the rebase.
    /// </summary>
    public partial class GitRepo
    {
        string NewPlan { get { return Path.Combine(gitDir, "twigline-rebase"); } }
        string Plan { get { return Path.Combine(gitDir, "rebase-merge", "twigline"); } }

        /// <param name="newestFirst">Commits that follow each other, without merges.</param>
        public async Task<List<RebaseStep>> RebaseStepsAsync(IList<CommitRow> newestFirst)
        {
            string raw = Need(await GitRunner.RunAsync(Root, "log", "-z", "--no-show-signature", "--topo-order", "-n", newestFirst.Count.ToString(), "--format=%H%x1f%an%x1f%B", newestFirst[0].Sha, "--"));
            List<RebaseStep> steps = raw.Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries).Select(r => r.Split(new[] { '\x1f' }, 3)).Where(p => p.Length == 3)
                .Select(p => new RebaseStep(p[0].Trim(), p[1], p[2].Replace("\r\n", "\n").Trim('\n'))).ToList();
            if (!steps.Select(s => s.Sha).SequenceEqual(newestFirst.Select(c => c.Sha))) throw new GitException("The commits could not be read. Refresh and try again.");
            return steps;
        }

        /// <param name="head">The commit the steps start from; nothing is done if the branch was moved in the meantime.</param>
        /// <param name="onto">The commit below the oldest step, or null if that is the first commit of the repository.</param>
        public async Task InteractiveRebaseAsync(IList<RebaseStep> newestFirst, string head, string onto)
        {
            if (Need(await GitRunner.RunAsync(Root, "rev-parse", "HEAD")).Trim() != head) throw new GitException("The branch was changed in the meantime. Start the rebase again.");
            string comment = WritePlan(newestFirst);
            var env = new Dictionary<string, string> { { "GIT_SEQUENCE_EDITOR", "sh " + ShellPath(Path.Combine(NewPlan, "start")) }, { "GIT_EDITOR", PlanEditor } };
            try
            {
                NeedMerged(await GitRunner.RunAsync(Root, env, "-c", "core.commentChar=" + comment, "-c", "rebase.updateRefs=false", "-c", "rebase.autoSquash=false", "-c", "rebase.missingCommitsCheck=ignore",
                    "rebase", "-i", "--empty=drop", onto ?? "--root"), "The rebase stopped because of conflicts.");
            }
            finally { DeleteNewPlan(); }
        }

        /// <summary>Goes on with a rebase; messages that were written before it started are still used.</summary>
        Task<GitResult> RebaseStepAsync(string step)
        {
            if (!Directory.Exists(Plan)) return GitRunner.RunAsync(Root, "rebase", step);
            return GitRunner.RunAsync(Root, new Dictionary<string, string> { { "GIT_EDITOR", PlanEditor } }, "-c", "core.commentChar=" + ReadLine(Plan, "comment"), "rebase", step);
        }

        string PlanEditor { get { return "sh " + ShellPath(Path.Combine(Plan, "editor")); } }

        /// <summary>Returns the comment character. Git removes lines that start with it from messages, so it must not occur there.</summary>
        string WritePlan(IList<RebaseStep> newestFirst)
        {
            DeleteNewPlan();
            Directory.CreateDirectory(NewPlan);
            Action<string, string> write = (name, text) => File.WriteAllText(Path.Combine(NewPlan, name), text, new UTF8Encoding(false));

            var todo = new StringBuilder();
            foreach (RebaseGroup g in RebaseGroup.Of(newestFirst))
            {
                bool squash = g.Steps.Count > 1, reword = !squash && g.Steps[0].IsChanged;
                foreach (RebaseStep s in g.Steps) todo.Append(s != g.Steps[0] ? "squash " : reword ? "reword " : "pick ").Append(s.Sha).Append('\n');
                if (squash || reword) write(g.Steps.Last().Sha, g.Message.Replace("\r\n", "\n") + "\n");
            }
            foreach (RebaseStep s in newestFirst.Where(s => s.Action == RebaseAction.Drop)) todo.Append("drop ").Append(s.Sha).Append('\n');
            write("todo", todo.ToString());

            var used = new HashSet<char>(newestFirst.SelectMany(s => (s.OldMessage + "\n" + s.Message).Split('\n')).Where(l => l != "").Select(l => l[0]));
            string comment = "#;%@!$^&|".Where(c => !used.Contains(c)).DefaultIfEmpty('#').First().ToString();
            write("comment", comment);

            string to = ShellPath(Plan), dir = ShellPath(Plan + "/");
            write("start", "cp -r " + ShellPath(NewPlan) + " " + to + " && cp " + dir + "todo \"$1\"\n");
            write("editor", "while read -r action sha rest; do a=$action s=$sha; done < " + ShellPath(Path.Combine(gitDir, "rebase-merge", "done")) + "\n"
                + "case $a in reword|squash|r|s) if [ -f " + dir + "\"$s\" ]; then cat " + dir + "\"$s\" > \"$1\"; fi;; esac\n");
            return comment;
        }

        void DeleteNewPlan()
        {
            if (Directory.Exists(NewPlan)) Directory.Delete(NewPlan, true);
        }

        /// <summary>A path as one word of a shell command.</summary>
        static string ShellPath(string path) { return "'" + path.Replace('\\', '/').Replace("'", "'\\''") + "'"; }
    }
}
