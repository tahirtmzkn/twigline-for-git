using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Xml;
using System.Xml.Linq;

namespace Twigline
{
    /// <summary>Of several jobs, the one furthest down decides how the build of a commit went.</summary>
    public enum BuildState { Skipped, Passed, Canceled, Running, Failed }

    public class BuildJob
    {
        public string Name, Link;
        public BuildState State;
    }

    /// <summary>What a build server says about a commit.</summary>
    public class BuildResult
    {
        const int ShownJobs = 12;

        static readonly Themed<SolidColorBrush> Yellow = Palette.Brush("#D9B43A", "#B98A00"), Gray = Palette.Brush("#8A90A0", "#5D6578");

        readonly List<BuildJob> jobs;

        public BuildResult(IEnumerable<BuildJob> jobs)
        {
            this.jobs = jobs.OrderByDescending(j => j.State).ToList();
            State = this.jobs[0].State;
            BuildJob linked = this.jobs.FirstOrDefault(j => j.Link != null);
            Link = linked == null ? null : linked.Link;
        }

        public BuildState State { get; private set; }

        /// <summary>The page of the most important job; null if there is none.</summary>
        public string Link { get; private set; }

        public bool Unfinished { get { return jobs.Any(j => j.State == BuildState.Running); } }

        public string Glyph { get { return State == BuildState.Passed ? "\uE73E" : State == BuildState.Failed ? "\uE711" : State == BuildState.Running ? "" : "\uE738"; } }

        public Brush Color { get { return State == BuildState.Passed ? Message.ColorOf(MessageKind.Done) : State == BuildState.Failed ? Message.ColorOf(MessageKind.Error) : (Brush)(SolidColorBrush)Gray; } }

        /// <summary>A build that is still running has a dot instead of a symbol.</summary>
        public Brush DotColor { get { return State == BuildState.Running ? (SolidColorBrush)Yellow : null; } }

        public string Tip
        {
            get
            {
                string text = "Build " + WordOf(State) + "\n\n" + string.Join("\n", jobs.Take(ShownJobs).Select(j => j.Name + ": " + WordOf(j.State)));
                if (jobs.Count > ShownJobs) text += "\n… and " + (jobs.Count - ShownJobs) + " more";
                return Link == null ? text : text + "\n\nClick to open its page";
            }
        }

        static string WordOf(BuildState s) { return s.ToString().ToLowerInvariant(); }

        public bool SameAs(BuildResult other) { return other != null && other.Tip == Tip && other.Link == Link; }

        /// <summary>Understands the words of GitHub and Gitea.</summary>
        public static BuildState StateOf(string word)
        {
            switch (word.ToLowerInvariant())
            {
                case "success":
                case "warning": return BuildState.Passed;
                case "neutral":
                case "skipped": return BuildState.Skipped;
                case "cancelled":
                case "stale": return BuildState.Canceled;
                case "failure":
                case "error":
                case "timed_out":
                case "action_required":
                case "startup_failure": return BuildState.Failed;
                default: return BuildState.Running;
            }
        }
    }

    /// <summary>A user name and a password or access token that git has stored.</summary>
    public class StoredSignIn
    {
        public string User, Password;
        public string Basic { get { return "Basic " + Convert.ToBase64String(new UTF8Encoding(false).GetBytes(User + ":" + Password)); } }
    }

    /// <summary>The parts of the address of a remote repository.</summary>
    public class RemoteAddress
    {
        static readonly Regex Http = new Regex(@"^(https?)://(?:([^/@]*)@)?([^/@]+)/(.+)$", RegexOptions.IgnoreCase);
        static readonly Regex Ssh = new Regex(@"^(?:git\+)?ssh://(?:[^/@]*@)?([^/:@]+)(?::\d+)?/(.+)$", RegexOptions.IgnoreCase);
        static readonly Regex Scp = new Regex(@"^(?:[^/\\@:]+@)?([^/\\:@]{2,}):(?!//)/?(.+)$");

        /// <summary>http or https; null for SSH.</summary>
        public string Scheme;

        /// <summary>With the port, but only for a web address.</summary>
        public string Host;

        /// <summary>The folder of the server that the repositories are in, with a slash in front; usually empty.</summary>
        public string Folder;

        /// <summary>owner/name.</summary>
        public string Slug;

        /// <summary>What the address itself has for signing in, or null.</summary>
        public string User, Password;

        /// <summary>Returns null for a folder or an address without owner and name.</summary>
        public static RemoteAddress Of(string url)
        {
            url = url.Trim();
            var a = new RemoteAddress();
            string path;
            Match m = Http.Match(url);
            if (m.Success)
            {
                a.Scheme = m.Groups[1].Value.ToLowerInvariant();
                a.Host = m.Groups[3].Value;
                path = m.Groups[4].Value;
                if (m.Groups[2].Success)
                {
                    string[] who = m.Groups[2].Value.Split(new[] { ':' }, 2);
                    a.User = Uri.UnescapeDataString(who[0]);
                    if (who.Length > 1) a.Password = Uri.UnescapeDataString(who[1]);
                }
            }
            else
            {
                m = Ssh.Match(url);
                if (!m.Success && !url.Contains("://")) m = Scp.Match(url);
                if (!m.Success) return null;
                a.Host = m.Groups[1].Value;
                path = m.Groups[2].Value;
            }
            path = path.TrimEnd('/');
            if (path.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) path = path.Substring(0, path.Length - 4);
            string[] parts = path.Split('/');
            if (parts.Length < 2 || parts.Any(p => p == "" || p == "." || p == "..")) return null;
            a.Slug = parts[parts.Length - 2] + "/" + parts[parts.Length - 1];
            a.Folder = string.Concat(parts.Take(parts.Length - 2).Select(p => "/" + p));
            return a;
        }
    }

    /// <summary>Asks GitHub or a Gitea server how the builds of commits went. Works outside of the UI thread. The sign-in that git has stored
    /// for the server is sent only to this server.</summary>
    public class BuildServer
    {
        const string Json = "application/json";
        const int GiteaPort = 3000, GiteaAtOnce = 4, RunsOfGitHub = 40, MaxBytes = 8 << 20;

        static readonly string[] Others = { "gitlab.com", "bitbucket.org", "dev.azure.com", "ssh.dev.azure.com", "codecommit" };

        readonly bool gitHub;
        readonly string api, slug;
        readonly Func<StoredSignIn> look;
        StoredSignIn signIn;
        bool looked;

        BuildServer(bool gitHub, string api, string slug, Func<StoredSignIn> look)
        {
            this.gitHub = gitHub;
            this.api = api;
            this.slug = slug;
            this.look = look;
        }

        /// <summary>The number of commits to ask about in one go.</summary>
        public int AtOnce { get { return gitHub ? 50 : 60; } }

        /// <summary>true if one request answers for all commits, so that the ones around the visible ones can be asked as well.</summary>
        public bool Wide { get { return gitHub; } }

        /// <summary>GitHub allows only 60 requests an hour without signing in.</summary>
        public bool Slow { get { return gitHub && looked && signIn == null; } }

        /// <summary>Finds the server of the first remote repository that is on GitHub or Gitea; null if there is none.</summary>
        /// <param name="urls">The addresses of the remote repositories, the most important one first.</param>
        /// <param name="look">Gives the stored sign-in for scheme, host and address, or null.</param>
        public static BuildServer Find(IEnumerable<string> urls, Func<string, string, RemoteAddress, StoredSignIn> look)
        {
            foreach (string url in urls)
            {
                string name = Avatars.SlugOf(url);
                RemoteAddress a = RemoteAddress.Of(url);
                if (name != null) return new BuildServer(true, Avatars.Api, name, () => look("https", "github.com", a));
                if (a == null || Others.Any(o => a.Host.IndexOf(o, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                string[] places = a.Scheme != null ? new[] { a.Scheme + "://" + a.Host + a.Folder }
                    : new[] { "https://" + a.Host, "http://" + a.Host + ":" + GiteaPort, "http://" + a.Host };
                BuildServer found = places.Select(p => Gitea(p, a, look)).FirstOrDefault(s => s != null);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>Returns null if there is no Gitea at this address, or if it does not show the repository.</summary>
        static BuildServer Gitea(string place, RemoteAddress a, Func<string, string, RemoteAddress, StoredSignIn> look)
        {
            const string version = "/api/v1/version";
            var asked = new Uri(place);
            Func<StoredSignIn> sign = () => asked.Scheme == "https" || a.Scheme == "http" ? look(asked.Scheme, asked.Authority, a) : null;
            string slug = string.Join("/", a.Slug.Split('/').Select(p => Uri.EscapeDataString(Uri.UnescapeDataString(p))));
            StoredSignIn signIn = null;
            Uri from = asked;
            try
            {
                string answer = null;
                try { answer = Encoding.UTF8.GetString(Web.Get(place + version, Json, null, null, MaxBytes, out from)); }
                catch (WebException ex)
                {
                    int code = Web.CodeOf(ex);
                    if (code != 401 && code != 403) return null;
                    signIn = sign();
                    if (signIn == null) return null;
                    answer = Encoding.UTF8.GetString(Web.Get(place + version, Json, signIn.Basic));
                    from = new Uri(place + version);
                }
                if (!Regex.IsMatch(answer, "^\\s*\\{\\s*\"version\"\\s*:\\s*\"")) return null;
                bool moved = from.Host != asked.Host || (asked.Scheme == "https" && from.Scheme != "https") || !from.AbsolutePath.EndsWith(version);
                if (moved) return null;
                string api = from.GetLeftPart(UriPartial.Path);
                api = api.Substring(0, api.Length - "/version".Length);
                if (signIn == null && !Shows(api, slug, null)) signIn = sign();
                else if (signIn == null) return new BuildServer(false, api, slug, null);
                if (signIn == null || !Shows(api, slug, signIn)) return null;
                return new BuildServer(false, api, slug, sign) { signIn = signIn, looked = true };
            }
            catch (WebException) { return null; }
            catch (IOException) { return null; }
        }

        static bool Shows(string api, string slug, StoredSignIn signIn)
        {
            try { Web.Get(api + "/repos/" + slug, Json, signIn == null ? null : signIn.Basic); }
            catch (WebException ex)
            {
                if (Web.CodeOf(ex) == 0) throw;
                return false;
            }
            return true;
        }

        /// <summary>Has an entry for each of these commits, null if it has no build; without signing in to GitHub also for other commits.</summary>
        /// <exception cref="WebException">The server cannot be reached or does not answer now.</exception>
        /// <exception cref="IOException">The answer is not as expected.</exception>
        public Dictionary<string, BuildResult> Ask(IList<string> shas)
        {
            if (!looked && look != null) signIn = look();
            looked = true;
            try { return Send(shas); }
            catch (WebException ex)
            {
                if (Web.CodeOf(ex) != 401 || signIn == null) throw;
                signIn = look();
                return Send(shas);
            }
            catch (XmlException ex) { throw new IOException(ex.Message, ex); }
        }

        Dictionary<string, BuildResult> Send(IList<string> shas)
        {
            var all = shas.ToDictionary(s => s, s => (BuildResult)null);
            if (!gitHub) AskGitea(shas, all);
            else if (signIn != null) AskGitHub(shas, all);
            else ListGitHub(all);
            return all;
        }

        /// <summary>One question about all commits; needs a sign-in.</summary>
        void AskGitHub(IList<string> shas, Dictionary<string, BuildResult> all)
        {
            string[] name = slug.Split('/');
            var q = new StringBuilder("query{repository(owner:\\\"" + name[0] + "\\\",name:\\\"" + name[1] + "\\\"){");
            for (int i = 0; i < shas.Count; i++) q.Append("c" + i + ":object(oid:\\\"" + shas[i] + "\\\"){...B}");
            q.Append("}}fragment B on Commit{statusCheckRollup{contexts(first:100){nodes{...on CheckRun{name status conclusion detailsUrl}...on StatusContext{context state targetUrl}}}}}");
            XElement repository = Read(Web.Get(api + "/graphql", Json, "Bearer " + signIn.Password, "{\"query\":\"" + q + "\"}", MaxBytes)).Elements("data").Elements("repository").FirstOrDefault();
            if (repository == null) return;
            for (int i = 0; i < shas.Count; i++)
                all[shas[i]] = ResultOf(repository.Elements("c" + i).Elements("statusCheckRollup").Elements("contexts").Elements("nodes").Elements("item").Select(n => new BuildJob
                {
                    Name = TextOf(n, "name") ?? TextOf(n, "context"),
                    State = BuildResult.StateOf(TextOf(n, "conclusion") ?? TextOf(n, "state") ?? ""),
                    Link = LinkOf(TextOf(n, "detailsUrl") ?? TextOf(n, "targetUrl"), null)
                }));
        }

        /// <summary>The newest builds of GitHub Actions, whatever their commit is.</summary>
        void ListGitHub(Dictionary<string, BuildResult> all)
        {
            XElement runs = Read(Web.Get(api + "/repos/" + slug + "/actions/runs?per_page=" + RunsOfGitHub, "application/vnd.github+json", null, null, MaxBytes));
            foreach (var commit in runs.Elements("workflow_runs").Elements("item").GroupBy(r => TextOf(r, "head_sha") ?? ""))
                all[commit.Key] = ResultOf(commit.GroupBy(r => TextOf(r, "workflow_id") + " " + TextOf(r, "event")).Select(g => g.First()).Select(r => new BuildJob
                {
                    Name = TextOf(r, "name"),
                    State = BuildResult.StateOf(TextOf(r, "conclusion") ?? ""),
                    Link = LinkOf(TextOf(r, "html_url"), null)
                }));
        }

        void AskGitea(IList<string> shas, Dictionary<string, BuildResult> all)
        {
            for (int i = 0; i < shas.Count; i += GiteaAtOnce)
            {
                string[] part = shas.Skip(i).Take(GiteaAtOnce).ToArray();
                BuildResult[] found = Task.WhenAll(part.Select(s => Task.Run(() => AskGitea(s)))).GetAwaiter().GetResult();
                for (int k = 0; k < part.Length; k++) all[part[k]] = found[k];
            }
        }

        BuildResult AskGitea(string sha)
        {
            byte[] answer;
            try { answer = Web.Get(api + "/repos/" + slug + "/commits/" + sha + "/status?limit=50", Json, signIn == null ? null : signIn.Basic, null, MaxBytes); }
            catch (WebException ex)
            {
                if (Web.CodeOf(ex) == 404) return null;
                throw;
            }
            return ResultOf(Read(answer).Elements("statuses").Elements("item").Select(s => new BuildJob
            {
                Name = TextOf(s, "context"),
                State = BuildResult.StateOf(TextOf(s, "status") ?? ""),
                Link = LinkOf(TextOf(s, "target_url"), new Uri(api))
            }));
        }

        static BuildResult ResultOf(IEnumerable<BuildJob> jobs)
        {
            List<BuildJob> all = jobs.ToList();
            foreach (BuildJob j in all) if (string.IsNullOrEmpty(j.Name)) j.Name = "Build";
            return all.Count == 0 ? null : new BuildResult(all);
        }

        /// <summary>null if it is missing, null or empty.</summary>
        static string TextOf(XElement of, string name)
        {
            XElement e = of.Element(name);
            return e == null || e.Value == "" ? null : e.Value;
        }

        /// <summary>Only web addresses; anything can report a build, and the link goes to the browser.</summary>
        /// <param name="server">Gitea can leave out its own address.</param>
        static string LinkOf(string link, Uri server)
        {
            Uri u;
            if (link == null || !(server == null ? Uri.TryCreate(link, UriKind.Absolute, out u) : Uri.TryCreate(server, link, out u))) return null;
            return u.Scheme == "http" || u.Scheme == "https" ? u.AbsoluteUri : null;
        }

        static XElement Read(byte[] json)
        {
            using (XmlDictionaryReader r = JsonReaderWriterFactory.CreateJsonReader(json, XmlDictionaryReaderQuotas.Max)) return XElement.Load(r);
        }
    }
}
