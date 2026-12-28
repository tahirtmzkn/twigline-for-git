using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Twigline
{
    /// <summary>Folding the panels on the left and on the right. A folded panel leaves a narrow strip.</summary>
    public partial class MainWindow
    {
        const double StripWidth = 40, SideMin = 140, RightMin = 240;

        const double DetailMin = 112, DetailFilesMin = 120;

        double sideWidth = 240, rightWidth = 350;

        /// <summary>The height of the part above the changed files. It is the same for all commits.</summary>
        double detailHeight = 238;
        bool sideFolded, rightFolded;

        bool FileOpen { get { return DiffPanel.Visibility == Visibility.Visible; } }

        /// <summary>A file needs the room, so the left panel is folded until the file is closed.</summary>
        void ShowFilePanel()
        {
            DiffPanel.Visibility = Visibility.Visible;
            FoldPanels();
        }

        void HideFilePanel()
        {
            DiffPanel.Visibility = Visibility.Collapsed;
            FoldPanels();
        }

        void FoldPanels()
        {
            Fold(SideCol, SidePanel, SideStrip, SideSplit, FileOpen || sideFolded, SideMin, ref sideWidth);
            Fold(RightCol, RightPanel, RightStrip, RightSplit, rightFolded, RightMin, ref rightWidth);
        }

        static void Fold(ColumnDefinition column, UIElement panel, UIElement strip, UIElement splitter, bool fold, double min, ref double width)
        {
            if (fold == (strip.Visibility == Visibility.Visible)) return;
            if (fold) width = WidthOf(column, false, width);
            column.MinWidth = fold ? StripWidth : min;
            column.MaxWidth = fold ? StripWidth : double.PositiveInfinity;
            column.Width = new GridLength(fold ? StripWidth : width);
            panel.Visibility = Vis(!fold);
            strip.Visibility = Vis(fold);
            splitter.IsEnabled = !fold;
        }

        static double WidthOf(ColumnDefinition column, bool folded, double kept)
        {
            return folded ? kept : column.ActualWidth > 0 ? column.ActualWidth : column.Width.Value;
        }

        string PackPanels()
        {
            return Pack(WidthOf(SideCol, SideStrip.Visibility == Visibility.Visible, sideWidth), WidthOf(RightCol, rightFolded, rightWidth), ColumnOf(RefKey).Width);
        }

        /// <summary>In a low window, some of the height is left for the files.</summary>
        double DetailMax { get { return DetailPanel.ActualHeight > 0 ? Math.Max(DetailMin, DetailPanel.ActualHeight - DetailFilesMin) : double.PositiveInfinity; } }

        void FitDetail()
        {
            DetailInfo.Height = Math.Min(detailHeight, DetailMax);
            CompareInfo.MinHeight = DetailInfo.Height + 4;
        }

        void Detail_DragDelta(object sender, DragDeltaEventArgs e)
        {
            detailHeight = Math.Max(DetailMin, Math.Min(DetailInfo.Height + e.VerticalChange, DetailMax));
            FitDetail();
        }

        void Detail_DragCompleted(object sender, DragCompletedEventArgs e)
        {
            try { Settings.Set("detailheight", Pack(detailHeight)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void LoadFolded()
        {
            string[] folded = (Settings.Get("foldedpanels") ?? "").Split(';');
            sideFolded = folded.Contains("left");
            rightFolded = folded.Contains("right");
            FoldPanels();
        }

        void SaveFolded()
        {
            try { Settings.Set("foldedpanels", string.Join(";", new[] { sideFolded ? "left" : null, rightFolded ? "right" : null }.Where(s => s != null))); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>Opening the left panel closes the open file, because there is no room for both.</summary>
        void SidePanel_Click(object sender, RoutedEventArgs e)
        {
            sideFolded = !FileOpen && !sideFolded;
            SaveFolded();
            if (FileOpen) CloseDiff();
            FoldPanels();
        }

        void RightPanel_Click(object sender, RoutedEventArgs e)
        {
            rightFolded = !rightFolded;
            SaveFolded();
            FoldPanels();
        }

        /// <summary>For things the user has to see in the right panel, such as the buttons that finish a merge.</summary>
        void OpenRightPanel()
        {
            if (rightFolded) RightPanel_Click(null, null);
        }

        /// <summary>The strip of the right panel always has the changed files, also while a commit is selected.</summary>
        void ShowFileCounts()
        {
            RightTabs.ItemsSource = snap == null ? null : new[]
            {
                FileCount("\uE70F", "Unstaged files", snap.Status.Unstaged.Count),
                FileCount("\uE73E", "Staged files", snap.Status.Staged.Count)
            };
        }

        static StripTab FileCount(string glyph, string name, int count) { return new StripTab { Glyph = glyph, Count = count.ToString(), Tip = name + ": " + count }; }

        void StripTab_Click(object sender, RoutedEventArgs e)
        {
            var tab = Context<StripTab>(sender);
            if (tab == null) return;
            if (tab.Key != null) OpenSection(tab.Key);
            else OpenChangedFiles();
        }

        /// <summary>Opens the right panel with the changed files. A changed file that is open stays open.</summary>
        void OpenChangedFiles()
        {
            OpenRightPanel();
            if (snap != null && WipPanel.Visibility != Visibility.Visible) GoToCommit(snap.Rows[0].Sha);
        }

        /// <summary>Opens the left panel with this section at the top.</summary>
        void OpenSection(string key)
        {
            sidebar.Open(key);
            RefreshSide();
            SidePanel_Click(null, null);
            Main.UpdateLayout();
            ScrollViewer sv = FindScroll(Side);
            if (sv != null) sv.ScrollToVerticalOffset(Side.Items.Cast<SideNode>().TakeWhile(n => n.Key != key).Count());
        }
    }
}
