using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Twigline
{
    /// <summary>The column with the results of the builds on GitHub or Gitea.</summary>
    public partial class MainWindow
    {
        const int BuildsAround = 20;

        /// <summary>What is known about the builds of a repository, also while another one is on screen.</summary>
        class RepoBuilds
        {
            public string Remotes;
            public bool SameRemotes;
            public BuildServer Server;
            public DateTime Next;
            public readonly Dictionary<string, BuildResult> Results = new Dictionary<string, BuildResult>();
            public readonly Dictionary<string, DateTime> Due = new Dictionary<string, DateTime>();
            public bool Any { get { return Results.Values.Any(b => b != null); } }
        }

        readonly Dictionary<string, RepoBuilds> builds = new Dictionary<string, RepoBuilds>();
        readonly DispatcherTimer buildDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        bool askingBuilds;

        RepoBuilds BuildsOf(GitRepo r)
        {
            RepoBuilds b;
            if (!builds.TryGetValue(r.Root, out b)) builds[r.Root] = b = new RepoBuilds();
            return b;
        }

        /// <summary>For a new list of commits: shows what is known and asks for the rest. A push can have started a build of the newest ones.</summary>
        async Task ShowBuildsAsync()
        {
            RepoBuilds b = BuildsOf(repo);
            b.SameRemotes = false;
            foreach (CommitRow row in snap.Rows.Where(HasAuthor))
            {
                BuildResult known;
                if (b.Results.TryGetValue(row.Sha, out known) && known != null) row.Build = known;
                else if (IsRecent(row)) b.Due.Remove(row.Sha);
            }
            FitBuilds(b);
            await AskBuildsAsync();
        }

        static bool IsRecent(CommitRow row) { return DateTime.Now - row.Date < TimeSpan.FromDays(1); }

        /// <summary>The column is only there if the repository has builds.</summary>
        void FitBuilds(RepoBuilds b)
        {
            GraphColumn c = ColumnOf(BuildKey);
            if (c.Absent == !b.Any) return;
            c.Absent = !b.Any;
            HideLabels();
            FitColumns();
        }

        /// <summary>Whether the results would be seen. As long as none are known, asking is the only way to find out.</summary>
        bool WantsBuilds()
        {
            GraphColumn c = ColumnOf(BuildKey);
            return c.Visible || c.Absent && !c.Hidden;
        }

        /// <summary>Asks for the commits on screen that are due. Says nothing if the server cannot be reached.</summary>
        async Task AskBuildsAsync()
        {
            GitRepo r = repo;
            if (r == null || snap == null || askingBuilds || !WantsBuilds()) return;
            RepoBuilds b = BuildsOf(r);
            if (b.SameRemotes && DateTime.UtcNow < b.Next) return;
            askingBuilds = true;
            try
            {
                if (!b.SameRemotes)
                {
                    string remotes = string.Join("\n", await r.RemoteUrlsAsync());
                    b.SameRemotes = true;
                    if (remotes != b.Remotes)
                    {
                        b.Remotes = remotes;
                        b.Server = null;
                        b.Next = DateTime.MinValue;
                        b.Results.Clear();
                        b.Due.Clear();
                    }
                }
                if (DateTime.UtcNow < b.Next) return;
                if (b.Server == null) b.Server = await Task.Run(() => BuildServer.Find(b.Remotes.Split('\n'), r.SignInFor));
                if (b.Server == null) b.Next = DateTime.UtcNow.AddMinutes(5);
                if (b.Server == null || r != repo) return;

                List<string> shas = DueBuilds(b);
                if (shas.Count == 0) return;
                BuildServer server = b.Server;
                Dictionary<string, BuildResult> found = await Task.Run(() => server.Ask(shas));
                b.Next = server.Slow ? DateTime.UtcNow.AddMinutes(3) : DateTime.MinValue;
                KeepBuilds(r, b, found);
            }
            catch (WebException) { b.Next = DateTime.UtcNow.AddMinutes(5); }
            catch (IOException) { b.Next = DateTime.UtcNow.AddMinutes(5); }
            catch (GitException) { b.Next = DateTime.UtcNow.AddMinutes(5); }
            finally { askingBuilds = false; }
        }

        /// <summary>The commits on screen, and the ones around them if that costs nothing.</summary>
        List<string> DueBuilds(RepoBuilds b)
        {
            ScrollViewer sv = FindScroll(Commits);
            int first = sv == null ? 0 : (int)sv.VerticalOffset, count = sv == null ? 0 : (int)Math.Ceiling(sv.ViewportHeight) + 1;
            List<CommitRow> rows = snap.Rows.Skip(first).Take(count).ToList();
            if (b.Server.Wide) rows.AddRange(snap.Rows.Skip(Math.Max(0, first - BuildsAround)).Take(count + 2 * BuildsAround));
            DateTime now = DateTime.UtcNow, due;
            return rows.Where(HasAuthor).Select(x => x.Sha).Distinct().Where(s => !b.Due.TryGetValue(s, out due) || due <= now).Take(b.Server.AtOnce).ToList();
        }

        void KeepBuilds(GitRepo r, RepoBuilds b, Dictionary<string, BuildResult> found)
        {
            Dictionary<string, CommitRow> rows = r == repo ? snap.Rows.Where(HasAuthor).ToDictionary(x => x.Sha) : new Dictionary<string, CommitRow>();
            foreach (KeyValuePair<string, BuildResult> f in found)
            {
                CommitRow row;
                rows.TryGetValue(f.Key, out row);
                b.Results[f.Key] = f.Value;
                b.Due[f.Key] = DateTime.UtcNow + (f.Value != null && f.Value.Unfinished ? TimeSpan.FromSeconds(30)
                    : f.Value == null && row != null && IsRecent(row) ? TimeSpan.FromMinutes(1) : TimeSpan.FromMinutes(15));
                if (row != null && !(row.Build == null ? f.Value == null : row.Build.SameAs(f.Value))) row.Build = f.Value;
            }
            if (r == repo) FitBuilds(b);
        }

        /// <summary>The next time the server is asked for everything again.</summary>
        void ForgetBuilds()
        {
            if (repo == null) return;
            RepoBuilds b = BuildsOf(repo);
            b.Next = DateTime.MinValue;
            b.Due.Clear();
        }

        void Build_MouseDown(object sender, MouseButtonEventArgs e)
        {
            var row = ((FrameworkElement)sender).DataContext as CommitRow;
            if (row == null || row.Build == null || row.Build.Link == null) return;
            e.Handled = true;
            if (!Native.OpenLink(row.Build.Link)) ShowError("The page of the build could not be opened. Its address is:\n" + row.Build.Link);
        }
    }
}
