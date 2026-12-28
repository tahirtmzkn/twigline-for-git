using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;

namespace Twigline
{
    /// <summary>Profile pictures of commit authors, from GitHub. Email addresses are never sent: the address of a picture comes from the
    /// user number in a GitHub noreply address, or from GitHub's description of a commit.
    /// If GitHub shows the repository only to its members, the token that git has stored for GitHub is used, and sent only to GitHub.
    /// Pictures are kept in %APPDATA%\Twigline\avatars.</summary>
    public static class Avatars
    {
        const int Pixels = 48, MaxBytes = 1 << 20, KeepDays = 14;

        static readonly string Folder = Path.Combine(RepoStore.Folder, "avatars");
        static readonly Regex Noreply = new Regex(@"^(?:(\d+)\+)?([a-z0-9-]+(?:\[bot\])?)@users\.noreply\.github\.com$", RegexOptions.IgnoreCase);
        static readonly Regex GitHub = new Regex(@"(?:^|[/@])github\.com(?::\d+)?[:/]+([\w.-]+)/([\w.-]+?)(?:\.git)?/?$", RegexOptions.IgnoreCase);
        static readonly Regex Author = new Regex("\"author\"\\s*:\\s*\\{\\s*\"login\"\\s*:[^{}]*?\"avatar_url\"\\s*:\\s*\"(https://avatars\\.githubusercontent\\.com/[^\"\\\\]+)\"");

        /// <summary>Where GitHub describes commits.</summary>
        public static string Api = "https://api.github.com";

        /// <summary>Repositories GitHub does not show without signing in, or not any more for now.</summary>
        static readonly HashSet<string> closed = new HashSet<string>();

        /// <summary>Repositories GitHub does not show to an account either.</summary>
        static readonly HashSet<string> refused = new HashSet<string>();

        /// <summary>Returns owner/name for the address of a GitHub repository, else null.</summary>
        public static string SlugOf(string url)
        {
            Match m = GitHub.Match(url.Trim());
            return m.Success ? m.Groups[1].Value + "/" + m.Groups[2].Value : null;
        }

        /// <summary>The address of the picture if the email address tells it, else null.</summary>
        public static string UrlOf(string email)
        {
            Match m = Noreply.Match(email);
            if (!m.Success) return null;
            if (m.Groups[1].Success) return "https://avatars.githubusercontent.com/u/" + m.Groups[1].Value + "?v=4";
            return m.Groups[2].Value.EndsWith("]") ? null : "https://github.com/" + m.Groups[2].Value + ".png";
        }

        /// <summary>The picture of the author in GitHub's description of a commit, else null.</summary>
        public static string UrlInCommit(string json)
        {
            Match m = Author.Match(json);
            return m.Success ? m.Groups[1].Value : null;
        }

        /// <summary>Returns null if the author has no picture. Runs outside of the UI thread.</summary>
        /// <param name="slug">The repository on GitHub; null if it is not there.</param>
        /// <param name="sha">A commit of this author.</param>
        /// <param name="token">Gives the access token for GitHub, or null. Called only if GitHub does not answer without it.</param>
        /// <exception cref="WebException">GitHub cannot be reached.</exception>
        public static ImageSource Find(string email, string slug, string sha, Func<string> token)
        {
            string file = Path.Combine(Folder, NameOf(email));
            ImageSource kept = null;
            try
            {
                if (File.Exists(file)) kept = Pictures.Small(File.ReadAllBytes(file), Pixels);
                if (kept != null && File.GetLastWriteTimeUtc(file) > DateTime.UtcNow.AddDays(-KeepDays)) return kept;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            try
            {
                string url = UrlOf(email) ?? Ask(slug, sha, token);
                byte[] data = url == null ? null : Get(url + (url.Contains("?") ? "&" : "?") + "s=" + Pixels, "image/*");
                ImageSource image = data == null ? null : Pictures.Small(data, Pixels);
                if (image == null) return kept;
                Directory.CreateDirectory(Folder);
                File.WriteAllBytes(file, data);
                return image;
            }
            catch (WebException ex)
            {
                if (ex.Response == null && kept == null) throw;
                return kept;
            }
            catch (IOException) { return kept; }
            catch (UnauthorizedAccessException) { return kept; }
        }

        public static string NameOf(string email)
        {
            using (SHA256 h = SHA256.Create())
                return string.Concat(h.ComputeHash(Encoding.UTF8.GetBytes(email.ToLowerInvariant())).Take(16).Select(b => b.ToString("x2"))) + ".img";
        }

        static string Ask(string slug, string sha, Func<string> token)
        {
            if (slug == null) return null;
            Profile who = GitRunner.Current;
            string account = (who == null ? "" : who.Username) + " " + slug, url;
            bool open;
            lock (closed)
            {
                if (refused.Contains(account)) return null;
                open = !closed.Contains(slug);
            }
            if (open && Describe(slug, sha, null, out url)) return url;
            lock (closed) closed.Add(slug);
            string key = token();
            if (key != null && Describe(slug, sha, key, out url)) return url;
            lock (closed) refused.Add(account);
            return null;
        }

        /// <param name="url">The picture of the author, or null.</param>
        /// <returns>false if GitHub does not show the repository this way.</returns>
        static bool Describe(string slug, string sha, string key, out string url)
        {
            url = null;
            try
            {
                url = UrlInCommit(Encoding.UTF8.GetString(Get(Api + "/repos/" + slug + "/commits/" + sha + "?per_page=1", "application/vnd.github+json", key)));
                return true;
            }
            catch (WebException ex)
            {
                var r = ex.Response as HttpWebResponse;
                if (r == null) throw;
                int code = (int)r.StatusCode;
                return code != 401 && code != 403 && code != 404 && code != 429;
            }
        }

        /// <summary>Downloads something small.</summary>
        /// <param name="key">An access token for this address, or null.</param>
        internal static byte[] Get(string url, string accept, string key = null)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var q = (HttpWebRequest)WebRequest.Create(url);
            q.UserAgent = "Twigline";
            q.Accept = accept;
            if (key != null) q.Headers["Authorization"] = "Bearer " + key;
            q.Timeout = q.ReadWriteTimeout = 10000;
            using (WebResponse r = q.GetResponse())
            using (Stream s = r.GetResponseStream())
            using (var m = new MemoryStream())
            {
                var part = new byte[16384];
                for (int n; (n = s.Read(part, 0, part.Length)) > 0; )
                {
                    m.Write(part, 0, n);
                    if (m.Length > MaxBytes) throw new IOException("The answer is too large.");
                }
                return m.ToArray();
            }
        }
    }
}
