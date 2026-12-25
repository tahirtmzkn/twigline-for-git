using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Twigline
{
    // Undo and redo
    public partial class MainWindow
    {
        readonly Dictionary<string, UndoLog> undoLogs = new Dictionary<string, UndoLog>(StringComparer.OrdinalIgnoreCase);

        UndoLog LogOf(GitRepo r)
        {
            UndoLog log;
            if (!undoLogs.TryGetValue(r.Root, out log)) undoLogs[r.Root] = log = new UndoLog();
            return log;
        }

        static string Quoted(string text) { return "\"" + (text.Length > 50 ? text.Substring(0, 50).TrimEnd() + "…" : text) + "\""; }

        /// <summary>A git operation that can be undone.</summary>
        /// <param name="entry">Its name, as in "Undo merge main", and how to undo it.</param>
        Task<bool> UndoableOp(UndoEntry entry, string text, string done, Func<CancellationToken, Task> action, bool cancellable = false)
        {
            return GitOp(text, done, ct => RecordAsync(entry, () => action(ct)), cancellable);
        }

        /// <summary>
        /// Remembers the state before and after the action. If it stops because of conflicts, the steps up to
        /// Continue, Commit or Abort count as one operation.
        /// </summary>
        async Task RecordAsync(UndoEntry entry, Func<Task> action)
        {
            GitRepo r = repo;
            UndoLog log = LogOf(r);
            if (r.InOperation)
            {
                // Null if it was started outside Twigline: the state before it is not known
                entry = log.Pending;
                RefState now = entry == null ? null : await r.RefStateAsync();
                if (now != null && (now.Head != entry.Stopped.Head || now.Branch != entry.Stopped.Branch)) entry = null;   // continued elsewhere
            }
            else if (entry != null)
            {
                entry.Before = await r.RefStateAsync();
                if (entry.Move == UndoMove.Mixed) entry.Index = await r.IndexTreeAsync();
            }

            ExceptionDispatchInfo error = null;
            try { await action(); }
            catch (Exception ex) { error = ExceptionDispatchInfo.Capture(ex); }

            log.Pending = null;
            if (entry != null && r.InOperation)
            {
                try
                {
                    entry.Stopped = await r.RefStateAsync();
                    log.Pending = entry;
                }
                catch (GitException) { }   // it only cannot be undone
            }
            else if (entry != null && (error == null || entry.Dropped == null))
            {
                try
                {
                    entry.After = await r.RefStateAsync();
                    if (entry.HasEffect) log.Add(entry);
                }
                catch (GitException) { if (error == null) throw; }
            }
            if (error != null) error.Throw();
        }

        async Task UndoAsync(bool redo)
        {
            if (busy || repo == null || snap == null || snap.Status.Op != RepoOp.None) return;
            UndoLog log = LogOf(repo);
            List<UndoEntry> list = redo ? log.Redo : log.Undo, other = redo ? log.Undo : log.Redo;
            if (list.Count == 0) return;
            UndoEntry e = list[list.Count - 1];
            await GitOp(redo ? "Redoing…" : "Undoing…", (redo ? "Redid " : "Undid ") + e.Text + ".", async ct =>
            {
                try { await repo.ApplyUndoAsync(e, redo); }
                catch (UndoStaleException) { log.Clear(); throw; }
                list.RemoveAt(list.Count - 1);
                other.Add(e);
                if (e.Message == null) return;
                // The message of an undone commit goes back to the commit box, so that it can be committed again
                if (!redo && Summary.Text == "" && Description.Text == "") { Summary.Text = e.Message[0]; Description.Text = e.Message[1]; }
                else if (redo && Summary.Text == e.Message[0] && Description.Text == e.Message[1]) Summary.Text = Description.Text = "";
            });
        }

        void UpdateUndoButtons(bool ready)
        {
            UndoLog log = repo == null ? new UndoLog() : LogOf(repo);
            bool can = ready && snap.Status.Op == RepoOp.None;
            UndoBtn.IsEnabled = can && log.Undo.Count > 0;
            RedoBtn.IsEnabled = can && log.Redo.Count > 0;
            UndoBtn.ToolTip = log.Undo.Count == 0 ? "Nothing to undo" : "Undo " + log.Undo[log.Undo.Count - 1].Text + " (Ctrl+Z)";
            RedoBtn.ToolTip = log.Redo.Count == 0 ? "Nothing to redo" : "Redo " + log.Redo[log.Redo.Count - 1].Text + " (Ctrl+Y)";
        }

        async void Undo_Click(object sender, RoutedEventArgs e) { await UndoAsync(false); }
        async void Redo_Click(object sender, RoutedEventArgs e) { await UndoAsync(true); }

        /// <summary>In a text box these keys undo typing.</summary>
        bool UndoKey(Key key)
        {
            var box = Keyboard.FocusedElement as TextBox;
            if (box != null && !box.IsReadOnly) return false;
            bool shift = Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift), ctrl = Keyboard.Modifiers == ModifierKeys.Control;
            if (key == Key.Z && ctrl) Undo_Click(null, null);
            else if ((key == Key.Y && ctrl) || (key == Key.Z && shift)) Redo_Click(null, null);
            else return false;
            return true;
        }
    }
}
