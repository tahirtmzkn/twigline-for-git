using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Twigline
{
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
            if (!Repos.Contains(path, StringComparer.OrdinalIgnoreCase)) Repos.Add(path);
        }

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllLines(file, new[] { Last }.Concat(Repos));
        }
    }

    /// <summary>View preferences: %APPDATA%\Twigline\settings.txt</summary>
    public static class Settings
    {
        static readonly string FilePath = Path.Combine(RepoStore.Folder, "settings.txt");
        static bool splitDiff = !File.Exists(FilePath) || !File.ReadAllLines(FilePath).Contains("diff=unified");

        public static bool SplitDiff
        {
            get { return splitDiff; }
            set
            {
                splitDiff = value;
                Directory.CreateDirectory(RepoStore.Folder);
                File.WriteAllLines(FilePath, new[] { value ? "diff=split" : "diff=unified" });
            }
        }
    }
}
