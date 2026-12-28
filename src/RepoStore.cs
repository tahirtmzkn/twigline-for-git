using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Twigline
{
    public static class Paths
    {
        /// <summary>Windows does not tell upper and lower case apart in the names of files, Linux does.</summary>
        public static readonly StringComparer Comparer = Path.DirectorySeparatorChar == '\\' ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

        /// <summary>The last part of a path.</summary>
        public static string NameOf(string path) { return Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar)); }
    }

    /// <summary>The list of added repositories: %APPDATA%\Twigline\repos.txt (the first line is the last opened one).</summary>
    public class RepoStore
    {
        public static readonly string Folder = Environment.GetEnvironmentVariable("TWIGLINE_HOME")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Twigline");

        readonly string file;
        public readonly List<string> Repos = new List<string>();
        public string Last = "";

        public RepoStore()
        {
            file = Path.Combine(Folder, "repos.txt");
            if (!File.Exists(file)) return;
            string[] l = File.ReadAllLines(file);
            if (l.Length > 0) Last = l[0];
            Repos.AddRange(l.Skip(1).Where(x => x != ""));
        }

        public void Add(string path)
        {
            if (!Repos.Contains(path, Paths.Comparer)) Repos.Add(path);
        }

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllLines(file, new[] { Last }.Concat(Repos));
        }
    }

    public enum ImageMode { SideBySide, Swipe, Fade }

    /// <summary>Preferences and window layout: %APPDATA%\Twigline\settings.txt, one key=value per line.</summary>
    public static class Settings
    {
        static readonly string FilePath = Path.Combine(RepoStore.Folder, "settings.txt");
        static readonly Dictionary<string, string> values = Read();

        static Dictionary<string, string> Read()
        {
            var d = new Dictionary<string, string>();
            if (File.Exists(FilePath))
                foreach (string[] p in File.ReadAllLines(FilePath).Select(l => l.Split(new[] { '=' }, 2)).Where(p => p.Length == 2)) d[p[0]] = p[1];
            return d;
        }

        /// <summary>Returns null if the value was never saved.</summary>
        public static string Get(string key)
        {
            string v;
            return values.TryGetValue(key, out v) ? v : null;
        }

        public static void Set(string key, string value)
        {
            values[key] = value;
            var all = Read();
            all[key] = value;
            Directory.CreateDirectory(RepoStore.Folder);
            File.WriteAllLines(FilePath, all.Select(p => p.Key + "=" + p.Value));
        }

        public static bool SplitDiff
        {
            get { return Get("diff") != "unified"; }
            set { Set("diff", value ? "split" : "unified"); }
        }

        /// <summary>Shows files from the first to the last line instead of only the changes, in the unified view.</summary>
        public static bool WholeUnified
        {
            get { return Get("wholefile") == "on"; }
            set { Set("wholefile", value ? "on" : "off"); }
        }

        /// <summary>The same for the split view, which shows the whole file unless the user turns it off.</summary>
        public static bool WholeSplit
        {
            get { return Get("wholesplit") != "off"; }
            set { Set("wholesplit", value ? "on" : "off"); }
        }

        /// <summary>Shows changed files in a folder tree instead of a plain list.</summary>
        public static bool FileTree
        {
            get { return Get("filetree") == "on"; }
            set { Set("filetree", value ? "on" : "off"); }
        }

        /// <summary>How the two versions of an image are shown.</summary>
        public static ImageMode ImageMode
        {
            get { ImageMode m; return Enum.TryParse(Get("imagediff"), true, out m) && Enum.IsDefined(typeof(ImageMode), m) ? m : ImageMode.SideBySide; }
            set { Set("imagediff", value.ToString().ToLowerInvariant()); }
        }

        public static bool LightTheme
        {
            get { return Get("theme") == "light"; }
            set { Set("theme", value ? "light" : "dark"); }
        }

        /// <summary>The size of the text and everything else, in percent.</summary>
        public static int TextSize
        {
            get { int n; return int.TryParse(Get("textsize"), out n) ? n : 100; }
            set { Set("textsize", value.ToString()); }
        }

        /// <summary>Looks for new versions of Twigline and tells about them.</summary>
        public static bool TellUpdates
        {
            get { return Get("updates") != "off"; }
            set { Set("updates", value ? "on" : "off"); }
        }

        public static bool AutoFetch
        {
            get { return Get("autofetch") != "off"; }
            set { Set("autofetch", value ? "on" : "off"); }
        }
    }
}
