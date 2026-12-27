using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Twigline
{
    /// <summary>The lists of changed files: as a plain list or as a folder tree, with the number of changed lines.</summary>
    public partial class MainWindow
    {
        readonly Dictionary<ListBox, List<FileItem>> fileLists = new Dictionary<ListBox, List<FileItem>>();
        readonly HashSet<string> closedFolders = new HashSet<string>();
        CancellationTokenSource wipCount, detailCount;

        List<FileItem> FilesOf(ListBox list)
        {
            List<FileItem> f;
            return fileLists.TryGetValue(list, out f) ? f : null;
        }

        void ShowFiles(ListBox list, List<FileItem> files)
        {
            List<FileItem> old = FilesOf(list);
            if (old != null)
            {
                var known = new Dictionary<string, FileItem>();
                foreach (FileItem f in old) known[f.Code + f.Path] = f;
                FileItem o;
                foreach (FileItem f in files) if (known.TryGetValue(f.Code + f.Path, out o)) f.SetCount(o.Added, o.Removed);
            }
            fileLists[list] = files;
            FillFiles(list);
        }

        void ClearFiles(ListBox list)
        {
            fileLists.Remove(list);
            list.ItemsSource = null;
            closedFolders.RemoveWhere(k => k.StartsWith(list.Name + ":"));
            if (list != DetailFiles) return;
            if (detailCount != null) { detailCount.Cancel(); detailCount = null; }
            ShowTotals(new List<FileItem>());
        }

        /// <summary>Shows the added and removed lines of all files next to the title of the list. Like in the rows, a zero is left out.</summary>
        void ShowTotals(List<FileItem> files)
        {
            int added = files.Sum(f => Math.Max(0, f.Added)), removed = files.Sum(f => Math.Max(0, f.Removed));
            DetailAdded.Text = added > 0 ? "+" + added : "";
            DetailRemoved.Text = removed > 0 ? "−" + removed : "";
        }

        /// <summary>Keeps the selected files and the scroll position.</summary>
        void FillFiles(ListBox list)
        {
            List<FileItem> files = FilesOf(list);
            if (files == null) return;
            var chosen = new HashSet<object>(list.SelectedItems.Cast<object>());
            if (diffFile != null) chosen.Add(diffFile);
            ScrollViewer sv = FindScroll(list);
            double off = sv == null ? 0 : sv.VerticalOffset;
            bool was = updating, tree = Settings.FileTree;
            updating = true;
            foreach (FileItem f in files) { f.InTree = tree; f.Depth = 0; }
            list.ItemsSource = tree ? (System.Collections.IEnumerable)FileTree.Build(files, p => closedFolders.Contains(list.Name + ":" + p)) : files.ToList();
            foreach (object o in list.Items.Cast<object>().Where(chosen.Contains).ToList())
            {
                if (list.SelectionMode == SelectionMode.Single) list.SelectedItem = o;
                else list.SelectedItems.Add(o);
            }
            updating = was;
            if (sv != null) sv.ScrollToVerticalOffset(off);
        }

        /// <summary>Selects a file, which opens its diff. In a closed folder the file has no row, but its diff is opened all the same.</summary>
        async void SelectFile(ListBox list, FileItem f, string sha)
        {
            if (list.Items.Contains(f)) list.SelectedItem = f;
            else await ShowDiffAsync(f, sha);
        }

        /// <summary>The selected files. A closed folder stands for everything in it.</summary>
        static List<FileItem> SelectedFiles(ListBox list)
        {
            var folders = list.SelectedItems.OfType<FolderRow>().Where(r => r.Closed).SelectMany(r => r.Files);
            return list.SelectedItems.OfType<FileItem>().Concat(folders).Distinct().ToList();
        }

        /// <summary>The files a button in a row works on: those of its folder, or all selected ones if its file is one of them.</summary>
        List<FileItem> FilesFor(object row)
        {
            var folder = row as FolderRow;
            if (folder != null) return folder.Files;
            var f = (FileItem)row;
            List<FileItem> sel = SelectedFiles(f.Staged ? StagedList : UnstagedList);
            return sel.Contains(f) ? sel : new List<FileItem> { f };
        }

        void FileTree_Click(object sender, RoutedEventArgs e)
        {
            Settings.FileTree = !Settings.FileTree;
            ShowTreeButtons();
            foreach (ListBox l in new[] { UnstagedList, StagedList, DetailFiles }) FillFiles(l);
        }

        void ShowTreeButtons()
        {
            foreach (Button b in new[] { FileTreeBtn, DetailTreeBtn })
            {
                b.Background = (Brush)(Settings.FileTree ? FindResource("Sel") : Brushes.Transparent);
                b.ToolTip = Settings.FileTree ? "Show files as a plain list" : "Show files in a folder tree";
            }
        }

        void ToggleFolder(ListBox list, FolderRow folder)
        {
            string key = list.Name + ":" + folder.Path;
            if (!closedFolders.Remove(key)) closedFolders.Add(key);
            FillFiles(list);
        }

        void SetFolders(ListBox list, bool closed)
        {
            closedFolders.RemoveWhere(k => k.StartsWith(list.Name + ":"));
            if (closed)
                foreach (FolderRow r in FileTree.Build(FilesOf(list), p => false).OfType<FolderRow>()) closedFolders.Add(list.Name + ":" + r.Path);
            FillFiles(list);
        }

        void Files_MouseDown(object sender, MouseButtonEventArgs e)
        {
            var folder = Context<FolderRow>(e.OriginalSource);
            if (folder == null || InButton(e.OriginalSource)) return;
            e.Handled = true;
            ToggleFolder((ListBox)sender, folder);
        }

        /// <summary>Left closes a folder, right opens it.</summary>
        void Files_KeyDown(object sender, KeyEventArgs e)
        {
            var list = (ListBox)sender;
            var folder = list.SelectedItem as FolderRow;
            if (folder == null || list.SelectedItems.Count != 1 || InButton(e.OriginalSource)) return;
            if (e.Key != Key.Enter && e.Key != Key.Space && e.Key != (folder.Closed ? Key.Right : Key.Left)) return;
            e.Handled = true;
            ToggleFolder(list, folder);
            FolderRow now = list.Items.OfType<FolderRow>().FirstOrDefault(r => r.Path == folder.Path);
            if (now == null) return;
            list.UnselectAll();
            list.SelectedItem = now;
            list.UpdateLayout();
            var row = list.ItemContainerGenerator.ContainerFromItem(now) as ListBoxItem;
            if (row != null) row.Focus();
        }

        void AddTreeItems(ContextMenu m, ListBox list)
        {
            AddLine(m);
            AddItem(m, "Expand all folders", () => SetFolders(list, false));
            AddItem(m, "Collapse all folders", () => SetFolders(list, true));
        }

        Task CountWipAsync() { return CountLinesAsync(false, null); }

        /// <param name="details">The files of the shown commit or comparison instead of the working tree.</param>
        async Task CountLinesAsync(bool details, string sha)
        {
            ListBox[] lists = details ? new[] { DetailFiles } : new[] { UnstagedList, StagedList };
            List<FileItem> files = lists.Select(FilesOf).Where(f => f != null).SelectMany(f => f).ToList();
            CancellationTokenSource c = new CancellationTokenSource(), old = details ? detailCount : wipCount;
            if (old != null) old.Cancel();
            if (details) detailCount = c; else wipCount = c;
            try { await repo.CountLinesAsync(files, sha, c.Token); }
            catch (GitException) { }
            if (c.IsCancellationRequested) return;
            if (details) { detailCount = null; ShowTotals(files); } else wipCount = null;
            foreach (FolderRow r in lists.SelectMany(l => l.Items.OfType<FolderRow>())) r.Refresh();
        }
    }
}
