using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace Twigline
{
    /// <summary>Interactive rebase: changing, joining, moving and removing the newest commits of the current branch.</summary>
    public partial class MainWindow
    {
        void AddRebaseItem(ItemsControl m, CommitRow row)
        {
            MenuItem i = AddItem(m, "Interactive rebase from here…", () => InteractiveRebaseAsync(row), snap.Status.Op == RepoOp.None && ChainTo(row) != null);
            i.ToolTip = i.IsEnabled ? "Reword, squash, move or drop this commit and the ones above it" : "Only for commits of the current branch with no merge above them";
            ToolTipService.SetShowOnDisabled(i, true);
        }

        /// <summary>The commits from the newest one of the current branch down to this one, or null if there is a merge in between or it is not part of the branch.</summary>
        List<CommitRow> ChainTo(CommitRow row)
        {
            Dictionary<string, CommitRow> all = snap.Rows.Where(r => r.Stash == null && !r.IsWip).ToDictionary(r => r.Sha);
            var list = new List<CommitRow>();
            CommitRow at;
            for (string sha = snap.Status.Head; sha != null && all.TryGetValue(sha, out at) && at.Parents.Length <= 1; sha = at.Parents.FirstOrDefault())
            {
                list.Add(at);
                if (at.Sha == row.Sha) return list;
            }
            return null;
        }

        async Task InteractiveRebaseAsync(CommitRow row)
        {
            if (busy) return;
            RepoStatus st = snap.Status;
            if (st.Staged.Concat(st.Unstaged).Any(f => f.Code != '?'))
            {
                Show(new Message
                {
                    Kind = MessageKind.Error, Source = "interactive rebase", Title = "You have uncommitted changes.",
                    Details = "Commit them before the rebase, or stash them and pop the stash afterwards.",
                    ActionText = "Stash and go on",
                    Action = async () => { await StashAsync(null); if (snap.Status.Staged.Count + snap.Status.Unstaged.Count == 0) await InteractiveRebaseAsync(row); }
                });
                return;
            }
            ForgetErrors("interactive rebase");
            List<CommitRow> chain = ChainTo(row);
            if (chain == null) return;
            GitRepo r = repo;
            List<RebaseStep> steps;
            try { steps = await r.RebaseStepsAsync(chain); }
            catch (GitException ex) { ShowError(ex.Message); return; }
            if (r != repo || busy) return;

            int pushed = st.Upstream == null ? 0 : chain.Count - st.Ahead;
            var d = new RebaseDialog(this, steps, Current ?? "HEAD", pushed > 0 ? st.Upstream : null, pushed);
            if (d.ShowDialog() != true) return;
            string onto = row.Parents.FirstOrDefault();
            await UndoableOp(new UndoEntry { Text = "interactive rebase" }, "Rebasing…", "Rebased " + (Current ?? "HEAD") + ".", ct => repo.InteractiveRebaseAsync(d.Steps, chain[0].Sha, onto));
        }
    }
}
