using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Twigline
{
    // Solo: showing only some branches in the graph
    public partial class MainWindow
    {
        readonly Dictionary<string, List<string>> solos = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);   // by repository, until Twigline is closed

        List<string> SoloOf(GitRepo r)
        {
            List<string> solo;
            if (!solos.TryGetValue(r.Root, out solo)) solos[r.Root] = solo = new List<string>();
            return solo;
        }

        void AddSoloItems(ItemsControl m, GitRef r)
        {
            if (r.Solo) AddItem(m, repo.Solo.Count > 1 ? "Remove " + r.Name + " from solo" : "Stop solo", () => SetSoloAsync(repo.Solo.Where(x => x != r.FullName)));
            else
            {
                AddItem(m, "Solo " + r.Name, () => SetSoloAsync(new[] { r.FullName }));
                if (repo.Solo.Count > 0) AddItem(m, "Add " + r.Name + " to solo", () => SetSoloAsync(repo.Solo.Concat(new[] { r.FullName })));
            }
        }

        /// <summary>For the branches at a commit. "origin/x" is left out next to "x": both show the same commits.</summary>
        void AddSoloItems(ItemsControl m, CommitRow row)
        {
            List<GitRef> locals = row.Refs.Where(r => r.Kind == RefKind.Local).ToList();
            foreach (GitRef r in locals.OrderBy(r => r.IsHead ? 0 : 1).ThenBy(r => r.Name)) AddSoloItems(m, r);
            foreach (GitRef r in row.Refs.Where(r => r.Kind == RefKind.Remote).OrderBy(r => r.Name))
                if (r.Solo || !locals.Any(l => r.Name.EndsWith("/" + l.Name))) AddSoloItems(m, r);
        }

        async Task SetSoloAsync(IEnumerable<string> names)
        {
            if (busy) return;
            List<string> next = names.ToList();
            CloseDiff();
            await GitOp("Updating the graph…", null, ct =>
            {
                repo.Solo.Clear();
                repo.Solo.AddRange(next);
                return Task.FromResult(0);
            });
            if (Commits.SelectedItem != null) Commits.ScrollIntoView(Commits.SelectedItem);
        }

        async void Solo_Click(object sender, RoutedEventArgs e)
        {
            GitRef r = NodeOf(sender).Ref;
            if (r.Solo) await SetSoloAsync(repo.Solo.Where(x => x != r.FullName));
            else await SetSoloAsync(repo.Solo.Concat(new[] { r.FullName }));
        }

        async void SoloClose_Click(object sender, RoutedEventArgs e) { await SetSoloAsync(new string[0]); }

        void ShowSolo()
        {
            List<string> names = snap.Refs.Where(r => r.Solo).Select(r => r.Name).ToList();
            SoloBar.Visibility = Vis(names.Count > 0);
            if (names.Count == 0) return;
            bool hidden = snap.Status.Head != null && !snap.Rows.Any(r => r.IsHead);
            SoloText.Text = "Solo: " + string.Join(", ", names) + (hidden ? "   •   " + (Current ?? "The current commit") + " is checked out but hidden" : "");
            SoloText.ToolTip = "Only the commits of these branches are shown:\n" + string.Join("\n", names);
        }

        /// <summary>Explains why a commit cannot be selected.</summary>
        void TellMissing(string sha)
        {
            StatusText.Text = "Commit " + sha.Substring(0, 7) + (repo.Solo.Count > 0 ? " is hidden by solo. Choose \"Show all\" above the graph to see it." : " is older than the commits in the graph.");
        }
    }
}
