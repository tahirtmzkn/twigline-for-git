using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;

namespace Twigline
{
    /// <summary>A line in the list behind the bell.</summary>
    public class Notice
    {
        const int ShownLines = 6;

        public DateTime Time;
        public MessageKind Kind;
        public bool Read;
        public string Repo = "", Version = "";
        public string Title { get; set; }
        public string Details = "";

        /// <summary>Whether the list opened with this one unread.</summary>
        public bool Fresh;

        public Brush Color { get { return Message.ColorOf(Kind); } }
        public string Glyph { get { return Version != "" ? "\uE896" : Message.GlyphOf(Kind); } }
        public string When { get { return Time.ToLocalTime().ToString("d MMM yyyy HH:mm") + (Repo == "" ? "" : "   •   " + Paths.NameOf(Repo)); } }
        public string WhenTip { get { return Repo == "" ? null : Repo; } }
        public string Short
        {
            get
            {
                string[] l = Details.Split('\n');
                return l.Length <= ShownLines ? Details : string.Join("\n", l.Take(ShownLines)) + "\n…";
            }
        }
        public string DetailsTip { get { return Short == Details ? null : Details; } }
        public string LinkText { get { return "Get " + Version; } }
        public Visibility DetailsVis { get { return Details == "" ? Visibility.Collapsed : Visibility.Visible; } }
        public Visibility LinkVis { get { return Version != "" && Updates.IsNewer(Version) ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility FreshVis { get { return Fresh ? Visibility.Visible : Visibility.Collapsed; } }

        /// <summary>Whether the bell counts it: results of the user's own actions were seen when they happened, so only errors and new versions count.</summary>
        public bool Counts { get { return !Read && (Kind == MessageKind.Error || LinkVis == Visibility.Visible); } }

        public bool SameAs(Notice n) { return Kind == n.Kind && Title == n.Title && Details == n.Details && Repo == n.Repo && Version == n.Version; }
    }

    /// <summary>What happened lately, the newest first: %APPDATA%\Twigline\notifications.txt, one per line. Several windows can use the file.</summary>
    public class NoticeStore
    {
        public const int KeepDays = 30;
        const int KeepCount = 100, MaxDetails = 2000;

        static readonly Regex SignIn = new Regex(@"(?<=://)[^/@\s]+@");

        readonly string file = Path.Combine(RepoStore.Folder, "notifications.txt");
        public List<Notice> Items = new List<Notice>();

        public int Unread { get { return Items.Count(n => n.Counts); } }

        /// <summary>Adds one at the top. A new version and an error that comes again right away move up instead of being listed twice.</summary>
        public void Add(Notice n)
        {
            n.Time = DateTime.UtcNow;
            n.Title = Clean(n.Title);
            n.Details = Clean(n.Details ?? "");
            Load();
            if (n.Version != "") Items.RemoveAll(x => x.Version == n.Version);
            else if (n.Kind == MessageKind.Error && Items.Count > 0 && Items[0].SameAs(n))
            {
                if (!Items[0].Read && n.Time - Items[0].Time < TimeSpan.FromMinutes(1)) return;
                Items.RemoveAt(0);
            }
            Items.Insert(0, n);
            Save();
        }

        public void MarkRead()
        {
            Load();
            if (Items.All(n => n.Read)) return;
            foreach (Notice n in Items) n.Read = true;
            Save();
        }

        public void Clear()
        {
            Items.Clear();
            Save();
        }

        /// <summary>If the file cannot be read, the list stays as it is.</summary>
        public void Load()
        {
            try
            {
                if (File.Exists(file)) Items = File.ReadAllLines(file).Select(Parse).Where(n => n != null).ToList();
                Trim();
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void Save()
        {
            Trim();
            try
            {
                Directory.CreateDirectory(RepoStore.Folder);
                File.WriteAllLines(file, Items.Select(n => string.Join("\t", n.Time.ToString("o", CultureInfo.InvariantCulture), n.Kind, n.Read ? "read" : "new",
                    Escape(n.Repo), Escape(n.Version), Escape(n.Title), Escape(n.Details))), new UTF8Encoding(false));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void Trim()
        {
            DateTime oldest = DateTime.UtcNow.AddDays(-KeepDays);
            Items = Items.Where(n => n.Time >= oldest).OrderByDescending(n => n.Time).Take(KeepCount).ToList();
        }

        /// <summary>Returns null for a line that is damaged.</summary>
        static Notice Parse(string line)
        {
            string[] f = line.Split('\t');
            DateTime time;
            MessageKind kind;
            if (f.Length != 7 || !DateTime.TryParse(f[0], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out time) || !Enum.TryParse(f[1], out kind) || !Enum.IsDefined(typeof(MessageKind), kind)) return null;
            return new Notice { Time = time.ToUniversalTime(), Kind = kind, Read = f[2] == "read", Repo = Unescape(f[3]), Version = Unescape(f[4]), Title = Unescape(f[5]), Details = Unescape(f[6]) };
        }

        /// <summary>Leaves out names and passwords in addresses, because the text is saved.</summary>
        static string Clean(string text)
        {
            text = SignIn.Replace(text.Replace("\r\n", "\n"), "");
            return text.Length <= MaxDetails ? text : text.Substring(0, MaxDetails) + "…";
        }

        static string Escape(string s) { return s.Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n"); }

        static string Unescape(string s) { return Regex.Replace(s, @"\\(.)", m => m.Groups[1].Value == "t" ? "\t" : m.Groups[1].Value == "r" ? "\r" : m.Groups[1].Value == "n" ? "\n" : m.Groups[1].Value); }
    }
}
