using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace Twigline
{
    /// <summary>Loads the messages for the bubbles over the commits.</summary>
    public partial class MainWindow
    {
        const int TipsAround = 40;

        CommitRow tipRow;
        bool tipsLoading;

        void Commit_MouseEnter(object sender, MouseEventArgs e)
        {
            object item = ((FrameworkElement)sender).DataContext;
            var version = item as HistoryRow;
            tipRow = version != null ? version.Commit : item as CommitRow;
            LoadTips();
        }

        /// <summary>Loads the commits above and below too, so that their bubbles are complete at once.</summary>
        async void LoadTips()
        {
            if (tipsLoading) return;
            tipsLoading = true;
            try
            {
                while (tipRow != null && tipRow.Tip != null && tipRow.Tip.Body == null)
                {
                    List<CommitRow> near = Near(tipRow).Where(r => r.Tip != null && r.Tip.Body == null).ToList();
                    Dictionary<string, string> messages = await repo.MessagesAsync(near.Select(r => r.Sha));
                    foreach (CommitRow r in near)
                    {
                        string message;
                        messages.TryGetValue(r.Sha, out message);
                        r.Tip.SetMessage(message);
                    }
                }
            }
            catch (GitException) { }
            finally { tipsLoading = false; }
        }

        List<CommitRow> Near(CommitRow row)
        {
            var versions = HistoryList.ItemsSource as IEnumerable<HistoryRow>;
            foreach (List<CommitRow> list in new[] { snap.Rows, versions == null ? new List<CommitRow>() : versions.Select(v => v.Commit).ToList() })
            {
                int i = list.IndexOf(row);
                if (i >= 0) return list.Skip(Math.Max(0, i - TipsAround)).Take(2 * TipsAround).ToList();
            }
            return new List<CommitRow> { row };
        }
    }
}
