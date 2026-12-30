using System;
using System.IO;
using System.Net;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Twigline
{
    /// <summary>The bell with the list of notifications, and the search for new versions.</summary>
    public partial class MainWindow
    {
        const double NoticesWidth = 420;

        static readonly TimeSpan UpdateEvery = TimeSpan.FromHours(12), UpdateRetry = TimeSpan.FromMinutes(30);

        readonly NoticeStore notices = new NoticeStore();
        DateTime nextUpdateCheck = DateTime.MinValue;

        /// <summary>The version that can be downloaded; null if there is none or if it is not known.</summary>
        string newVersion;
        bool updateTold, updateOpened;

        bool NoticesOpen { get { return NoticesLayer.Visibility == Visibility.Visible; } }

        void Bell_Click(object sender, RoutedEventArgs e) { if (NoticesOpen) CloseNotices(); else OpenNotices(); }

        void OpenNotices()
        {
            HideLabels();
            NoticesLayer.Visibility = Visibility.Visible;
            Motion.Pop(NoticesCard);
            UpdateLayout();
            PlaceNotices();
            UpdatesCheck.IsChecked = Settings.TellUpdates;
            NoticesSpan.Text = "Last " + NoticeStore.KeepDays + " days";
            ListNotices();
            NoticesScroll.ScrollToHome();
        }

        /// <summary>Puts the list below the bell. Also called when the size of the window or of the text changes while the list is open.</summary>
        void PlaceNotices()
        {
            Point corner = BellBtn.TranslatePoint(new Point(BellBtn.ActualWidth, BellBtn.ActualHeight), NoticesLayer);
            double left = Math.Max(AuthorsEdge, Math.Min(corner.X, NoticesLayer.ActualWidth - AuthorsEdge) - NoticesWidth);
            NoticesCard.Width = NoticesWidth;
            NoticesCard.Margin = new Thickness(left, corner.Y + 4, 0, AuthorsEdge);
        }

        void CloseNotices()
        {
            NoticesLayer.Visibility = Visibility.Collapsed;
            NoticesList.ItemsSource = null;
        }

        /// <summary>Everything in the open list counts as read, but the new ones keep their mark until it is closed.</summary>
        void ListNotices()
        {
            notices.Load();
            foreach (Notice n in notices.Items) n.Fresh = n.Counts;
            NoticesList.ItemsSource = notices.Items;
            NoticesEmpty.Visibility = Vis(notices.Items.Count == 0);
            NoticesClearBtn.IsEnabled = notices.Items.Count > 0;
            notices.MarkRead();
            ShowUnread();
        }

        void ShowUnread()
        {
            int n = notices.Unread;
            BellCount.Visibility = Vis(n > 0);
            BellText.Text = n > 9 ? "9+" : n.ToString();
            BellBtn.ToolTip = n == 0 ? "Notifications" : n == 1 ? "1 new notification" : n + " new notifications";
        }

        void NoticesClear_Click(object sender, RoutedEventArgs e)
        {
            notices.Clear();
            ListNotices();
        }

        void NoticeLink_Click(object sender, RoutedEventArgs e) { OpenVersion(((Notice)((FrameworkElement)sender).DataContext).Version); }

        /// <summary>Lists a message. Remarks like "Copied" are left out.</summary>
        void Keep(Message m)
        {
            if (m.Kind == MessageKind.Info && m.Version == null) return;
            notices.Add(new Notice { Kind = m.Kind, Title = m.Title, Details = m.Details, Version = m.Version ?? "", Repo = m.Version != null || repo == null ? "" : repo.Root });
            if (NoticesOpen) ListNotices(); else ShowUnread();
        }

        void OpenVersion(string version)
        {
            string page = Updates.PageOf(version);
            if (Native.OpenLink(page)) updateOpened = true;
            else ShowError("The page of the new version could not be opened. Its address is:\n" + page);
        }

        void Updates_Click(object sender, RoutedEventArgs e)
        {
            Settings.TellUpdates = UpdatesCheck.IsChecked == true;
            newVersion = null;
            updateTold = false;
            nextUpdateCheck = DateTime.MinValue;
            Task check = CheckUpdateAsync();
        }

        /// <summary>Called at the start and every few seconds, but asks only after some hours again. Failures stay silent: the user has not asked for anything.</summary>
        async Task CheckUpdateAsync()
        {
            if (!Settings.TellUpdates || DateTime.UtcNow < nextUpdateCheck) return;
            nextUpdateCheck = DateTime.UtcNow + UpdateRetry;
            string found;
            try { found = await Task.Run(() => Updates.Find()); }
            catch (WebException) { return; }
            catch (IOException) { return; }
            if (!Settings.TellUpdates) return;
            nextUpdateCheck = DateTime.UtcNow + UpdateEvery;
            if (found == newVersion) return;
            newVersion = found;
            updateTold = false;
            TellUpdate();
        }

        /// <summary>Waits until the sign-in page is gone, because it covers the message.</summary>
        void TellUpdate()
        {
            if (newVersion == null || updateTold || Login.Visibility == Visibility.Visible) return;
            updateTold = true;
            Show(Message.Update(newVersion));
        }

        /// <summary>Tells about the new version once more when the window closes, unless its page was opened already.</summary>
        void TellUpdateAtEnd()
        {
            if (newVersion != null && !updateOpened) new UpdateNote(newVersion).Show();
        }
    }
}
