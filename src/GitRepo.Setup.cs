using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Twigline
{
    /// <summary>Getting a new repository: clone and init.</summary>
    public partial class GitRepo
    {
        /// <summary>Returns owner/name if a remote repository is on GitHub, else null. The remote named origin comes first.</summary>
        public async Task<string> GitHubSlugAsync()
        {
            GitResult r = await GitRunner.RunAsync(Root, "config", "--get-regexp", @"^remote\..*\.url$");
            return r.Out.Split('\n').OrderByDescending(l => l.StartsWith("remote.origin.url ")).Select(l => l.Substring(l.IndexOf(' ') + 1))
                .Select(Avatars.SlugOf).FirstOrDefault(s => s != null);
        }

        /// <summary>The access token that git has stored for this repository on GitHub, else null. Never opens a sign-in window.</summary>
        /// <param name="slug">owner/name on GitHub.</param>
        public string GitHubToken(string slug)
        {
            var env = new Dictionary<string, string> { { "GCM_INTERACTIVE", "never" }, { "GIT_ASKPASS", "true" } };
            var a = new List<string> { "-c", "credential.interactive=false" };
            Profile who = GitRunner.Current;
            if (who != null && who.Username != "") a.AddRange(new[] { "-c", "credential.username=" + who.Username });
            a.AddRange(new[] { "credential", "fill" });
            try
            {
                using (var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20)))
                {
                    GitResult r = GitRunner.RunAsync(Root, limit.Token, "path=" + slug + ".git\nprotocol=https\nhost=github.com\n\n", env, a.ToArray()).GetAwaiter().GetResult();
                    Match m = Regex.Match(r.Out, @"^password=([\x21-\x7E]+)\r?$", RegexOptions.Multiline);
                    return r.Ok && m.Success ? m.Groups[1].Value : null;
                }
            }
            catch (GitException) { return null; }
        }

        /// <summary>Adds the https:// that is easily left out of a web address.</summary>
        public static string CloneUrl(string text)
        {
            bool bare = Regex.IsMatch(text, @"^[\w-]+(\.[\w-]+)+/[^:]*$") && !Directory.Exists(text);
            return bare ? "https://" + text : text;
        }

        /// <summary>The folder that git would create for this address; null if there is none.</summary>
        static string CloneName(string url)
        {
            string n = url.TrimEnd('/', '\\').Split('/', '\\', ':').Last();
            if (n.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
            bool host = Regex.IsMatch(url, @"^\w+://[^/]*/*$");
            return host || n.Trim('.', ' ') == "" || n.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? null : n;
        }

        static string CloneTarget(string url, string parent) { return Path.Combine(parent, CloneName(CloneUrl(url))); }

        /// <summary>Checks the input of the clone dialog; returns an error text or null.</summary>
        public static string CloneError(string url, string parent)
        {
            if (CloneName(CloneUrl(url)) == null) return "Enter the address of a repository, for example https://github.com/owner/name.git";
            if (parent == "") return null;
            if (!Directory.Exists(parent) || !Path.IsPathRooted(parent)) return "Folder not found: " + parent;
            string target = CloneTarget(url, parent);
            return Directory.Exists(target) || File.Exists(target) ? "\"" + target + "\" already exists. Choose another folder." : null;
        }

        /// <summary>Returns the new folder. If the clone fails or is cancelled, the unfinished folder is deleted.</summary>
        public static async Task<string> CloneAsync(string url, string parent, CancellationToken ct)
        {
            string error = CloneError(url, parent);
            if (error != null) throw new GitException(error);
            string target = CloneTarget(url, parent);
            string[] a = (await NetworkArgsAsync(parent)).Concat(new[] { "clone", "--", CloneUrl(url), target }).ToArray();
            await Task.Run(() =>
            {
                GitResult r = null;
                try { r = GitRunner.RunAsync(parent, ct, a).GetAwaiter().GetResult(); }
                finally { if (r == null || !r.Ok) DeleteFolder(target); }
                Need(r);
            });
            return target;
        }

        static void DeleteFolder(string path)
        {
            for (int attempt = 0; Directory.Exists(path) && attempt < 20; attempt++)
            {
                try { DeleteTree(new DirectoryInfo(path)); }
                catch (IOException) { Thread.Sleep(100); }
                catch (UnauthorizedAccessException) { Thread.Sleep(100); }
            }
        }

        /// <summary>Git marks its object files as read-only, which Directory.Delete refuses. Links are removed, not followed.</summary>
        static void DeleteTree(DirectoryInfo dir)
        {
            if (!dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
                foreach (FileSystemInfo f in dir.GetFileSystemInfos())
                {
                    var sub = f as DirectoryInfo;
                    if (sub != null) { DeleteTree(sub); continue; }
                    f.Attributes = FileAttributes.Normal;
                    f.Delete();
                }
            dir.Delete();
        }

        /// <summary>The repository that contains this folder; null if there is none.</summary>
        public static async Task<string> FindRootAsync(string folder)
        {
            GitResult r = await GitRunner.RunAsync(folder, "rev-parse", "--show-toplevel");
            return r.Ok ? r.Out.Trim().Replace('/', Path.DirectorySeparatorChar) : null;
        }

        /// <summary>Turns a folder into a repository. Files that are already in it stay as they are.</summary>
        public static async Task InitAsync(string folder)
        {
            var a = new List<string> { "init" };
            if (await ConfigAsync(folder, "init.defaultBranch") == "") a.AddRange(new[] { "-b", "main" });
            Need(await GitRunner.RunAsync(folder, a.ToArray()));
        }
    }
}
