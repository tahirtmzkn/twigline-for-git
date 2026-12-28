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
        /// <summary>The addresses of the remote repositories; the one named origin comes first.</summary>
        public async Task<string[]> RemoteUrlsAsync()
        {
            GitResult r = await GitRunner.RunAsync(Root, "config", "--get-regexp", @"^remote\..*\.url$");
            return r.Out.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).OrderByDescending(l => l.StartsWith("remote.origin.url ")).Select(l => l.Substring(l.IndexOf(' ') + 1)).ToArray();
        }

        /// <summary>Returns owner/name if a remote repository is on GitHub, else null.</summary>
        public async Task<string> GitHubSlugAsync() { return (await RemoteUrlsAsync()).Select(Avatars.SlugOf).FirstOrDefault(s => s != null); }

        /// <summary>The access token that git has stored for this repository on GitHub, else null. Never opens a sign-in window.</summary>
        /// <param name="slug">owner/name on GitHub.</param>
        public string GitHubToken(string slug)
        {
            Profile who = GitRunner.Current;
            StoredSignIn s = Stored("https", "github.com", slug + ".git", who == null ? "" : who.Username);
            return s != null && Regex.IsMatch(s.Password, @"^[\x21-\x7E]+$") ? s.Password : null;
        }

        /// <summary>What git would use to sign in to this server, else null. Never opens a sign-in window.</summary>
        /// <param name="scheme">http or https.</param>
        /// <param name="host">With the port, if the address has one.</param>
        public StoredSignIn SignInFor(string scheme, string host, RemoteAddress a)
        {
            if (host == "github.com")
            {
                string token = GitHubToken(a.Slug);
                return token == null ? null : new StoredSignIn { User = "", Password = token };
            }
            string path = (a.Folder + "/" + a.Slug).TrimStart('/') + ".git";
            if (!string.IsNullOrEmpty(a.Password)) return new StoredSignIn { User = a.User, Password = a.Password };
            if (!string.IsNullOrEmpty(a.User)) return Stored(scheme, host, path, a.User);
            Profile who = GitRunner.Current;
            return (who == null || who.Username == "" ? null : Stored(scheme, host, path, who.Username)) ?? Stored(scheme, host, path, "");
        }

        /// <param name="user">Empty for any user.</param>
        StoredSignIn Stored(string scheme, string host, string path, string user)
        {
            if (user.Any(char.IsControl)) return null;
            var env = new Dictionary<string, string> { { "GCM_INTERACTIVE", "never" }, { "GIT_ASKPASS", "true" } };
            string input = "path=" + path + "\nprotocol=" + scheme + "\nhost=" + host + (user == "" ? "" : "\nusername=" + user) + "\n\n";
            try
            {
                using (var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20)))
                {
                    GitResult r = GitRunner.RunAsync(Root, limit.Token, input, env, "-c", "credential.interactive=false", "credential", "fill").GetAwaiter().GetResult();
                    Match u = Regex.Match(r.Out, @"^username=([^\r\n]*)", RegexOptions.Multiline), p = Regex.Match(r.Out, @"^password=([^\r\n]+)", RegexOptions.Multiline);
                    return r.Ok && p.Success ? new StoredSignIn { User = u.Groups[1].Value, Password = p.Groups[1].Value } : null;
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
