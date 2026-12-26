using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

namespace Twigline
{
    /// <summary>Resolving the conflicts of a file. The conflict view takes the place of the lines in the diff panel.</summary>
    public partial class MainWindow
    {
        ConflictFile conflict;

        /// <summary>Unfinished answers, so that they are still there after looking at another file.</summary>
        readonly Dictionary<string, ConflictFile> answers = new Dictionary<string, ConflictFile>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Returns false if the file has no conflicts that can be shown side by side.</summary>
        async Task<bool> ShowConflictAsync(FileItem f, bool same, int run)
        {
            GitRepo r = repo;
            ConflictFile c = await r.ReadConflictAsync(f);
            if (diffFile != f || run != diffRun || blameOn || r != repo) return true;
            if (c == null) return false;
            if (same && conflict != null && (conflict.SameAs(c) || conflict.Touched)) return true;

            string key = r.FullPath(f.Path);
            ConflictFile old;
            if (answers.TryGetValue(key, out old) && old.SameAs(c)) c = old; else answers[key] = c;
            conflict = c;
            diff = null;
            images = null;
            DiffList.ItemsSource = LeftList.ItemsSource = RightList.ItemsSource = null;
            ClearPicks();
            DiffTitle.Text = f.Tip + "   (conflict)";
            DiffPanel.Visibility = Visibility.Visible;
            UpdateFileView();
            bool rebase = snap.Status.Op == RepoOp.Rebase;
            ConflictBody.Show(c, f.Path, new[] { rebase ? "the branch you rebase onto" : null, rebase ? "your commit" : null });
            return true;
        }

        void CloseConflict()
        {
            if (conflict == null) return;
            conflict = null;
            ConflictBody.Show(null, null, null);
        }

        async void Conflict_SaveAsked()
        {
            FileItem f = diffFile;
            ConflictFile c = conflict;
            if (busy || f == null || c == null) return;
            GitRepo r = repo;
            if (!await GitOp("Saving…", f.Name + " is resolved and staged.", ct => r.SaveConflictAsync(f, c)) || r != repo) return;
            answers.Remove(r.FullPath(f.Path));
            FileItem next = snap.Status.Unstaged.FirstOrDefault(x => x.Code == 'U');
            if (next != null && diffFile == null) SelectFile(UnstagedList, next, null);
        }

        /// <summary>F7, Shift+F7 and Ctrl+S.</summary>
        bool ConflictKey(Key key)
        {
            if (conflict == null || blameOn) return false;
            if (key == Key.F7) ConflictBody.Step(Keyboard.Modifiers == ModifierKeys.Shift ? -1 : 1);
            else if (key == Key.S && Keyboard.Modifiers == ModifierKeys.Control) ConflictBody.Save();
            else return false;
            return true;
        }
    }

    public partial class GitRepo
    {
        const int MaxConflictBytes = 2 << 20;

        /// <summary>Returns null if the file is deleted on one side, binary, very large, or has no conflict markers any more.</summary>
        public Task<ConflictFile> ReadConflictAsync(FileItem f)
        {
            return Task.Run(() =>
            {
                string p = FullPath(f.Path);
                if ((f.Conflict != "UU" && f.Conflict != "AA") || !File.Exists(p) || new FileInfo(p).Length > MaxConflictBytes) return null;
                try { return ConflictFile.Parse(File.ReadAllBytes(p)); }
                catch (IOException ex) { throw new GitException(ex.Message); }
                catch (UnauthorizedAccessException ex) { throw new GitException(ex.Message); }
            });
        }

        /// <summary>Writes the result and stages it. Nothing is written if another program changed the file.</summary>
        public async Task SaveConflictAsync(FileItem f, ConflictFile c)
        {
            byte[] data = c.ToBytes();
            await Task.Run(() =>
            {
                string p = FullPath(f.Path);
                try
                {
                    if (!File.Exists(p) || !File.ReadAllBytes(p).SequenceEqual(c.Original))
                        throw new GitException("The file was changed by another program after it was opened here.\nNothing was saved. Close it and open it again to see the new version.");
                    File.WriteAllBytes(p, data);
                }
                catch (IOException ex) { throw new GitException(ex.Message); }
                catch (UnauthorizedAccessException ex) { throw new GitException(ex.Message); }
            });
            Need(await GitRunner.RunAsync(Root, "add", "--", f.Path));
        }
    }
}
