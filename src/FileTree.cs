using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Twigline
{
    /// <summary>A row in a list of changed files: a file, or a folder when the list is shown as a tree.</summary>
    public abstract class FileRow : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        public int Depth;
        public Thickness Indent { get { return new Thickness(Depth * 14, 0, 0, 0); } }

        /// <summary>Changed lines; -1 while they are not known, and for binary files.</summary>
        public abstract int Added { get; }
        public abstract int Removed { get; }
        public string AddedText { get { return Added > 0 ? "+" + Added : ""; } }
        public string RemovedText { get { return Removed > 0 ? "−" + Removed : ""; } }

        /// <summary>Shows every value again.</summary>
        public void Refresh()
        {
            var h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(null));
        }
    }

    public class FolderRow : FileRow
    {
        public string Name { get; set; }   // "src" or, when a folder only holds another folder, "src/app"
        public string Path { get; set; }
        public List<FileItem> Files;       // every file below this folder
        public bool Closed;

        public string Chevron { get { return Closed ? "\uE76C" : "\uE70D"; } }
        public string Glyph { get { return Closed ? "\uF12B" : "\uED25"; } }
        public string CountText { get { return Closed ? Files.Count.ToString() : ""; } }
        public Visibility SumVis { get { return Closed ? Visibility.Visible : Visibility.Collapsed; } }
        public string ActionText { get { return Files[0].ActionText; } }
        public string Tip { get { return Path + "/\n" + Files.Count + (Files.Count == 1 ? " changed file" : " changed files"); } }
        public override int Added { get { return Files.Sum(f => Math.Max(0, f.Added)); } }
        public override int Removed { get { return Files.Sum(f => Math.Max(0, f.Removed)); } }
    }

    /// <summary>Turns a list of files into the rows of a folder tree.</summary>
    public static class FileTree
    {
        public static List<object> Build(IEnumerable<FileItem> files, Func<string, bool> isClosed)
        {
            var rows = new List<object>();
            Add(rows, files.ToList(), 0, 0, isClosed);
            return rows;
        }

        // The paths of all files start with the same folder, which is "start" characters long
        static void Add(List<object> rows, List<FileItem> files, int start, int depth, Func<string, bool> isClosed)
        {
            foreach (var g in files.GroupBy(f => FolderAt(f, start)).Where(g => g.Key != null)
                                   .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.Key, StringComparer.Ordinal))
            {
                List<FileItem> inside = g.ToList();
                int end = start + g.Key.Length;
                for (string only; (only = FolderAt(inside[0], end + 1)) != null && inside.All(f => FolderAt(f, end + 1) == only); ) end += 1 + only.Length;
                string path = inside[0].Path.Substring(0, end);
                var row = new FolderRow { Name = path.Substring(start), Path = path, Depth = depth, Files = inside, Closed = isClosed(path) };
                rows.Add(row);
                if (!row.Closed) Add(rows, inside, end + 1, depth + 1, isClosed);
            }
            foreach (FileItem f in files.Where(f => FolderAt(f, start) == null).OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
            {
                f.Depth = depth;
                rows.Add(f);
            }
        }

        // Name of the folder at this position of the path; null for the name of the file.
        // A repository inside this one is listed as a path that ends with "/".
        static string FolderAt(FileItem f, int start)
        {
            int i = f.Path.IndexOf('/', start);
            return i < 0 || i == f.Path.Length - 1 ? null : f.Path.Substring(start, i - start);
        }
    }

    public class FileRowTemplates : DataTemplateSelector
    {
        public DataTemplate File { get; set; }
        public DataTemplate Folder { get; set; }

        public override DataTemplate SelectTemplate(object item, DependencyObject container) { return item is FolderRow ? Folder : File; }
    }
}
