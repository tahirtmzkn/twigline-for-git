using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Twigline
{
    // Adding repositories, and remembering the size of the window and its panels
    public partial class MainWindow
    {
        // ---------- Open / clone / create ----------

        void AddRepo_Click(object sender, RoutedEventArgs e)
        {
            var m = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = PlacementMode.Bottom };
            AddRepoItems(m);
            m.IsOpen = true;
        }

        void AddRepoItems(ContextMenu m)
        {
            AddItem(m, "Open a folder…", () => OpenFolder_Click(null, null));
            AddItem(m, "Clone from a URL…", () => CloneAsync());
            AddItem(m, "Create a new repository…", () => CreateRepo_Click(null, null));
        }

        async void OpenFolder_Click(object sender, RoutedEventArgs e)
        {
            string p = Native.PickFolder(this, "Select a Git repository folder");
            if (p != null) await OpenAsync(p, true);
        }

        async void Clone_Click(object sender, RoutedEventArgs e) { await CloneAsync(); }

        async Task CloneAsync()
        {
            if (busy) return;
            var d = new InputDialog(this, "Clone repository", "Downloads a repository into a new folder. For a private repository, Git may open its own sign-in window.",
                "Repository URL", "Create the new folder in", "Clone") { B = CloneParent() };
            d.Validate = url => GitRepo.CloneError(url, d.B);
            d.ShowBrowse();
            if (d.ShowDialog() != true) return;
            string address = d.A, parent = d.B, path = null;
            if (!await RunAsync("Cloning " + address + "…", null, async ct => path = await GitRepo.CloneAsync(address, parent, ct), true)) return;
            Settings.Set("clonefolder", parent);
            await OpenAsync(path, true);
        }

        /// <summary>The folder of the last clone, or else the one next to the last opened repository.</summary>
        string CloneParent()
        {
            string last = store.Last == "" ? null : Path.GetDirectoryName(store.Last.TrimEnd('\\'));
            return new[] { Settings.Get("clonefolder"), last }.FirstOrDefault(p => p != null && Directory.Exists(p))
                ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        async void CreateRepo_Click(object sender, RoutedEventArgs e)
        {
            string p = Native.PickFolder(this, "Select or create a folder for the new repository");
            if (p != null) await CreateRepoAsync(p);
        }

        async Task CreateRepoAsync(string folder)
        {
            string root = null;
            if (!await RunAsync("Checking the folder…", null, async ct => root = await GitRepo.FindRootAsync(folder))) return;
            if (!string.Equals(root, folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))   // otherwise it is one already: just open it
            {
                if (root != null && !InputDialog.Confirm(this, "Create repository", "This folder is inside the repository \"" + root
                    + "\". A repository inside another one is tracked separately. Create it anyway?", "Create")) return;
                if (!await RunAsync("Creating repository…", null, ct => GitRepo.InitAsync(folder))) return;
            }
            await OpenAsync(folder, true);
        }

        // ---------- Window layout ----------

        static string Pack(params double[] v) { return string.Join(";", v.Select(x => Math.Round(x).ToString(CultureInfo.InvariantCulture))); }

        /// <summary>Returns null unless the setting holds exactly this many numbers.</summary>
        static double[] Unpack(string key, int count)
        {
            string[] parts = (Settings.Get(key) ?? "").Split(';');
            var v = new double[count];
            if (parts.Length != count) return null;
            for (int i = 0; i < count; i++)
                if (!double.TryParse(parts[i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out v[i])) return null;
            return v;
        }

        /// <summary>Hides the SHA, then the author, then the date while the commit message would get too little room.</summary>
        void FitColumns()
        {
            const double message = 260;
            var cols = new[] { ShaCol, AuthorCol, DateCol };
            var widths = new double[] { 64, 112, 92 };
            double room = Header.ActualWidth - HRef.ActualWidth - HGraph.ActualWidth;
            for (int i = 0; i < cols.Length; i++)
                cols[i].Width = new GridLength(room - widths.Skip(i).Sum() >= message ? widths[i] : 0);
        }

        void SaveLayout()
        {
            Rect r = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
            if (r.IsEmpty) return;
            try
            {
                Settings.Set("window", Pack(r.Left, r.Top, r.Width, r.Height, WindowState == WindowState.Maximized ? 1 : 0));
                Settings.Set("panels", Pack(SideCol.ActualWidth, RightCol.ActualWidth, RefCol.ActualWidth));
            }
            catch (IOException) { }   // not worth an error while closing
            catch (UnauthorizedAccessException) { }
        }

        void RestoreLayout()
        {
            double[] p = Unpack("panels", 3), w = Unpack("window", 5);
            if (p != null)
            {
                SideCol.Width = new GridLength(Math.Max(SideCol.MinWidth, Math.Min(p[0], 700)));
                RightCol.Width = new GridLength(Math.Max(RightCol.MinWidth, Math.Min(p[1], 900)));
                RefCol.Width = new GridLength(Math.Max(RefCol.MinWidth, Math.Min(p[2], 500)));
            }
            if (w == null) return;
            Width = Math.Max(MinWidth, w[2]);
            Height = Math.Max(MinHeight, w[3]);
            // The monitor it was on may be gone: keep the position only if enough of the title bar is still on a screen.
            var title = new Rect(w[0], w[1], Width, 32);
            title.Intersect(new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight));
            if (!title.IsEmpty && title.Width >= 150 && title.Height >= 20)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = w[0];
                Top = w[1];
            }
            if (w[4] == 1) WindowState = WindowState.Maximized;
        }
    }
}
