using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Twigline
{
    /// <summary>An open repository.</summary>
    public class RepoTab : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        public string Path { get; set; }
        public string Text { get; set; }
        public bool IsCurrent { get; set; }

        double shift;
        /// <summary>How far the tab is from its place while a tab is dragged.</summary>
        public double Shift
        {
            get { return shift; }
            set
            {
                if (shift == value) return;
                shift = value;
                var h = PropertyChanged;
                if (h != null) h(this, new PropertyChangedEventArgs("Shift"));
            }
        }
    }

    /// <summary>A tab that is moved with the mouse.</summary>
    class TabDrag
    {
        public List<RepoTab> Tabs;
        public double[] Left, Width;
        public int From, To;
        public double Start;
        public bool Moving;

        /// <summary>Puts the tab under the mouse and makes room for it between the other ones.</summary>
        public void MoveTo(double x)
        {
            double w = Width[From], left = Math.Max(0, Math.Min(Left[From] + x - Start, Left.Last() + Width.Last() - w));
            To = From;
            for (int i = 0; i < Tabs.Count; i++)
            {
                double middle = Left[i] + Width[i] / 2;
                bool before = i < From && left < middle, after = i > From && left + w > middle;
                if (before) To--;
                if (after) To++;
                Tabs[i].Shift = i == From ? left - Left[From] : before ? w : after ? -w : 0;
            }
        }
    }

    /// <summary>Lays out tabs from left to right. They get narrower when there is not enough room.</summary>
    public class TabStrip : Panel
    {
        const double Widest = 220, Narrowest = 56;

        protected override Size MeasureOverride(Size room)
        {
            List<UIElement> all = InternalChildren.Cast<UIElement>().ToList();
            foreach (UIElement c in all) c.Measure(new Size(Widest, room.Height));
            if (all.Sum(c => c.DesiredSize.Width) > room.Width)
                foreach (UIElement c in all) c.Measure(new Size(Math.Max(Narrowest, room.Width / all.Count), room.Height));
            return new Size(Math.Min(all.Sum(c => c.DesiredSize.Width), room.Width), all.Select(c => c.DesiredSize.Height).DefaultIfEmpty(0).Max());
        }

        protected override Size ArrangeOverride(Size size)
        {
            double x = 0;
            foreach (UIElement c in InternalChildren)
            {
                c.Arrange(new Rect(x, 0, c.DesiredSize.Width, size.Height));
                x += c.DesiredSize.Width;
            }
            return size;
        }
    }

    /// <summary>The open repositories, as tabs above the toolbar. The + next to them lists the repositories that were closed.</summary>
    public partial class MainWindow
    {
        List<string> tabs;
        TabDrag tabDrag;

        static bool SamePath(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        void LoadTabs()
        {
            string saved = Settings.Get("tabs");
            tabs = saved == null ? store.Repos.ToList() : saved.Split('|').Where(p => p != "").ToList();
            ShowTabs();
        }

        void SaveTabs()
        {
            Settings.Set("tabs", string.Join("|", tabs));
            ShowTabs();
        }

        void ShowTabs()
        {
            EndTabDrag();
            Func<string, string> name = p => Path.GetFileName(p.TrimEnd('\\'));
            Tabs.ItemsSource = tabs.Select(p => new RepoTab
            {
                Path = p, IsCurrent = repo != null && SamePath(p, repo.Root),
                Text = name(p) + (tabs.Count(x => SamePath(name(x), name(p))) > 1 ? "  –  " + name(Path.GetDirectoryName(p) ?? "") : "")
            }).ToList();
        }

        /// <summary>Called when a repository was opened.</summary>
        void AddTab(string path)
        {
            if (!tabs.Any(p => SamePath(p, path))) tabs.Add(path);
            SaveTabs();
        }

        async void Tab_Click(object sender, RoutedEventArgs e)
        {
            var t = Context<RepoTab>(sender);
            if (!t.IsCurrent) await OpenAsync(t.Path, false);
        }

        async void TabClose_Click(object sender, RoutedEventArgs e) { await CloseTabAsync(Context<RepoTab>(sender).Path); }

        async void Tab_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Middle) await CloseTabAsync(Context<RepoTab>(sender).Path);
        }

        void Tabs_MouseDown(object sender, MouseButtonEventArgs e)
        {
            var tab = Context<RepoTab>(e.OriginalSource);
            if (tab != null && !busy && !OnClose(e.OriginalSource)) StartTabDrag(tab, e.GetPosition(Tabs).X);
        }

        static bool OnClose(object source)
        {
            DependencyObject d = VisualOf(source);
            while (d is Visual && !(d is Button)) d = VisualTreeHelper.GetParent(d);
            return d is Button && ((Button)d).Name != "TabBtn";
        }

        void StartTabDrag(RepoTab tab, double x)
        {
            var all = (List<RepoTab>)Tabs.ItemsSource;
            List<FrameworkElement> boxes = all.Select(t => (FrameworkElement)Tabs.ItemContainerGenerator.ContainerFromItem(t)).ToList();
            int i = all.IndexOf(tab);
            tabDrag = new TabDrag
            {
                Tabs = all, From = i, To = i, Start = x,
                Left = boxes.Select(b => b.TranslatePoint(new Point(), Tabs).X).ToArray(), Width = boxes.Select(b => b.ActualWidth).ToArray()
            };
        }

        void Tabs_MouseMove(object sender, MouseEventArgs e)
        {
            if (tabDrag == null) return;
            if (e.LeftButton != MouseButtonState.Pressed) { EndTabDrag(); return; }
            double x = e.GetPosition(Tabs).X;
            if (!tabDrag.Moving && Math.Abs(x - tabDrag.Start) < SystemParameters.MinimumHorizontalDragDistance * 1.5) return;
            if (!tabDrag.Moving) Tabs.CaptureMouse();
            DragTab(x);
        }

        void DragTab(double x)
        {
            tabDrag.Moving = true;
            Panel.SetZIndex((UIElement)Tabs.ItemContainerGenerator.ContainerFromIndex(tabDrag.From), 1);
            tabDrag.MoveTo(x);
        }

        void Tabs_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (tabDrag != null && tabDrag.Moving) e.Handled = true;
            DropTab();
        }

        void DropTab()
        {
            TabDrag d = tabDrag;
            EndTabDrag();
            if (d == null || d.To == d.From) return;
            string path = tabs[d.From];
            tabs.RemoveAt(d.From);
            tabs.Insert(d.To, path);
            SaveTabs();
        }

        void Tabs_LostCapture(object sender, MouseEventArgs e) { if (e.OriginalSource == Tabs) EndTabDrag(); }

        void EndTabDrag()
        {
            TabDrag d = tabDrag;
            tabDrag = null;
            if (d == null || !d.Moving) return;
            foreach (RepoTab t in d.Tabs) t.Shift = 0;
            var box = (UIElement)Tabs.ItemContainerGenerator.ContainerFromIndex(d.From);
            if (box != null) Panel.SetZIndex(box, 0);
            Tabs.ReleaseMouseCapture();
        }

        /// <summary>A closed repository can be opened again with the + next to the tabs.</summary>
        async Task CloseTabAsync(string path)
        {
            int i = tabs.FindIndex(p => SamePath(p, path));
            if (busy || i < 0) return;
            tabs.RemoveAt(i);
            SaveTabs();
            if (repo == null || !SamePath(repo.Root, path)) return;
            if (tabs.Count > 0) await OpenAsync(tabs[Math.Min(i, tabs.Count - 1)], false);
            if (repo != null && SamePath(repo.Root, path)) CloseRepo();
        }

        void CloseRepo()
        {
            SaveDraft();
            CloseDiff();
            CloseSearch();
            EndCompare();
            HideLabels();
            ForgetHighlight();
            DropOffers();
            if (wipCount != null) wipCount.Cancel();
            repo = null;
            snap = null;
            detailSha = null;
            foreach (ListBox l in new[] { UnstagedList, StagedList, DetailFiles }) ClearFiles(l);
            updating = true;
            Commits.ItemsSource = null;
            updating = false;
            filledMessage = null;
            Summary.Text = Description.Text = "";
            Amend.IsChecked = false;
            WipPanel.Visibility = DetailPanel.Visibility = MergeBar.Visibility = SoloBar.Visibility = Visibility.Collapsed;
            Welcome.Visibility = Visibility.Visible;
            RepoName.Text = "No repository selected";
            RepoName.ToolTip = null;
            BranchName.Text = StatusText.Text = "";
            PullText.Text = "Pull";
            PushText.Text = "Push";
            Title = "Twigline";
            store.Last = "";
            store.Save();
            RefreshSide();
            ShowTabs();
            UpdateButtons();
        }

        /// <summary>The repositories without a tab, and the ways to add another one.</summary>
        void TabAdd_Click(object sender, RoutedEventArgs e)
        {
            if (busy) return;
            var m = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = PlacementMode.Bottom };
            List<string> closed = store.Repos.Where(p => !tabs.Any(t => SamePath(t, p))).ToList();
            foreach (string p in closed) AddItem(m, Path.GetFileName(p.TrimEnd('\\')), () => OpenAsync(p, false)).ToolTip = p;
            if (closed.Count > 0) AddLine(m);
            AddRepoItems(m);
            if (closed.Count > 0)
            {
                AddLine(m);
                MenuItem forget = AddItem(m, "Remove from this list", (Func<Task>)null);
                foreach (string p in closed) AddItem(forget, Path.GetFileName(p.TrimEnd('\\')), () => ForgetRepo(p)).ToolTip = p + "\nThe files on disk are not touched";
            }
            m.IsOpen = true;
        }

        Task ForgetRepo(string path)
        {
            store.Repos.RemoveAll(p => SamePath(p, path));
            store.Save();
            return Task.FromResult(0);
        }

        /// <summary>Ctrl+Tab and Ctrl+Shift+Tab.</summary>
        bool TabKey(Key key)
        {
            if (key != Key.Tab || !Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return false;
            StepTab(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1);
            return true;
        }

        async void StepTab(int step)
        {
            int i = repo == null ? -1 : tabs.FindIndex(p => SamePath(p, repo.Root));
            if (tabs.Count == 0 || (i >= 0 && tabs.Count == 1)) return;
            await OpenAsync(tabs[i < 0 ? 0 : (i + step + tabs.Count) % tabs.Count], false);
        }
    }
}
