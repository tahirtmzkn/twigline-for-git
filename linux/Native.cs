using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;

namespace Twigline
{
    /// <summary>What the shared files need from the system.</summary>
    static class Native
    {
        /// <summary>Where Recycle puts the files.</summary>
        public const string Bin = "trash";

        /// <summary>The desktop colors the title bar itself.</summary>
        public static void ColorTitleBar(System.Windows.Window w) { }

        /// <summary>Opens a web page in the browser. Returns false if that is not possible.</summary>
        public static Func<string, bool> OpenLink = address =>
        {
            var i = new ProcessStartInfo("xdg-open");
            i.ArgumentList.Add(address);
            try { Process.Start(i); }
            catch (System.ComponentModel.Win32Exception) { return false; }
            return true;
        };

        /// <summary>Moves files to the trash of the desktop.</summary>
        public static void Recycle(ICollection<string> files)
        {
            if (files.Count == 0) return;
            var i = new ProcessStartInfo("gio") { RedirectStandardError = true };
            i.ArgumentList.Add("trash");
            i.ArgumentList.Add("--");
            foreach (string f in files) i.ArgumentList.Add(f);
            Process p;
            try { p = Process.Start(i); }
            catch (System.ComponentModel.Win32Exception) { foreach (string f in files) MoveToTrash(f); return; }
            string error = p.StandardError.ReadToEnd();
            p.WaitForExit();
            if (p.ExitCode != 0) throw new GitException("Some files could not be moved to the trash. Files that were already moved can be restored from there.\n" + error);
        }

        /// <summary>The trash folder as freedesktop.org describes it, for desktops without gio.</summary>
        static void MoveToTrash(string file)
        {
            string data = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            if (string.IsNullOrEmpty(data)) data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
            string trash = Path.Combine(data, "Trash"), name = Path.GetFileName(file);
            try
            {
                Directory.CreateDirectory(Path.Combine(trash, "files"));
                Directory.CreateDirectory(Path.Combine(trash, "info"));
                for (int n = 2; File.Exists(Path.Combine(trash, "info", name + ".trashinfo")) || File.Exists(Path.Combine(trash, "files", name)) || Directory.Exists(Path.Combine(trash, "files", name)); n++) name = Path.GetFileName(file) + "." + n;
                string info = Path.Combine(trash, "info", name + ".trashinfo");
                string from = string.Join("/", file.Split('/').Select(Uri.EscapeDataString));
                File.WriteAllText(info, "[Trash Info]\nPath=" + from + "\nDeletionDate=" + DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss") + "\n");
                if (Directory.Exists(file)) Directory.Move(file, Path.Combine(trash, "files", name));
                else File.Move(file, Path.Combine(trash, "files", name));
            }
            catch (IOException ex) { throw new GitException("\"" + file + "\" could not be moved to the trash. " + ex.Message); }
            catch (UnauthorizedAccessException ex) { throw new GitException("\"" + file + "\" could not be moved to the trash. " + ex.Message); }
        }

        /// <summary>The folder dialog of the desktop. Returns null if canceled.</summary>
        public static string PickFolder(System.Windows.Window owner, string title) { return System.Windows.Waiting.For(PickAsync(owner, title)); }

        static async Task<string> PickAsync(System.Windows.Window owner, string title)
        {
            var picked = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title });
            return picked.Count == 0 ? null : picked[0].TryGetLocalPath();
        }
    }
}
