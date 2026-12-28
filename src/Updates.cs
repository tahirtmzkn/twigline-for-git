using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace Twigline
{
    /// <summary>Finds newer versions of Twigline in the public list of releases on GitHub. Nothing about the user or the repositories is sent.</summary>
    public static class Updates
    {
        const string Releases = "https://github.com/tahirtmzkn/twigline-for-git/releases/tag/";

        static readonly Regex Parts = new Regex(@"^v?(\d{1,6})\.(\d{1,6})(?:\.(\d{1,6}))?(?:-([0-9A-Za-z.-]+))?$");
        static readonly Regex Tag = new Regex("\"tag_name\"\\s*:\\s*\"([^\"\\\\]+)\"");

        /// <summary>Where the list of releases is.</summary>
        public static string Address = "https://api.github.com/repos/tahirtmzkn/twigline-for-git/releases?per_page=30";

        /// <summary>The version of this program, for example 1.0.0-beta.</summary>
        public static string Own = ((AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(typeof(Updates).Assembly, typeof(AssemblyInformationalVersionAttribute))).InformationalVersion;

        /// <summary>The page of a version, where it can be downloaded.</summary>
        public static string PageOf(string version) { return Releases + "v" + Uri.EscapeDataString(version); }

        /// <summary>Returns the newest version if it is newer than this one, else null. Runs outside of the UI thread.</summary>
        /// <exception cref="WebException">GitHub cannot be reached or does not answer.</exception>
        /// <exception cref="IOException">The answer is not complete.</exception>
        public static string Find() { return Newest(Encoding.UTF8.GetString(Avatars.Get(Address, "application/vnd.github+json"))); }

        /// <summary>The newest version in GitHub's list of releases that is newer than this one, else null. Test versions are only offered to those who use one.</summary>
        public static string Newest(string json)
        {
            bool tests = Own.Contains("-");
            string best = null;
            foreach (string tag in Tag.Matches(json).Cast<Match>().Select(m => m.Groups[1].Value))
                if (tag.StartsWith("v") && Parts.IsMatch(tag) && (tests || !tag.Contains("-")) && Compare(tag, best ?? Own) > 0) best = tag.Substring(1);
            return best;
        }

        public static bool IsNewer(string version) { return Compare(version, Own) > 0; }

        /// <summary>Greater than 0 if the first version is newer. 1.0.0 is newer than 1.0.0-beta.2, which is newer than 1.0.0-beta. Text that is no version is older than any version.</summary>
        public static int Compare(string a, string b)
        {
            Match x = Parts.Match(a), y = Parts.Match(b);
            if (!x.Success || !y.Success) return x.Success.CompareTo(y.Success);
            for (int i = 1; i <= 3; i++)
            {
                int c = Number(x.Groups[i]).CompareTo(Number(y.Groups[i]));
                if (c != 0) return c;
            }
            string p = x.Groups[4].Value, q = y.Groups[4].Value;
            if (p == "" || q == "") return (p == "").CompareTo(q == "");
            string[] s = p.Split('.'), t = q.Split('.');
            for (int i = 0; i < Math.Min(s.Length, t.Length); i++)
            {
                int m, n;
                bool left = int.TryParse(s[i], out m), right = int.TryParse(t[i], out n);
                int c = left && right ? m.CompareTo(n) : left != right ? right.CompareTo(left) : string.CompareOrdinal(s[i], t[i]);
                if (c != 0) return c;
            }
            return s.Length.CompareTo(t.Length);
        }

        static int Number(Group g) { return g.Success ? int.Parse(g.Value) : 0; }
    }
}
