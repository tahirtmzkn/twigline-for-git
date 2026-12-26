using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Twigline
{
    /// <summary>The diff of an image file. It takes the place of the lines in the diff panel.</summary>
    public partial class MainWindow
    {
        ImagePair images;

        /// <summary>Returns false if neither version can be shown as an image.</summary>
        async Task<bool> ShowImagesAsync(FileItem f, string sha, bool same, int run)
        {
            ImagePair p = await repo.ImagesAsync(f, sha);
            if (diffFile != f || run != diffRun || blameOn) return true;
            if (!p.Any) return false;
            if (same && images != null && images.SameAs(p)) return true;
            images = p;
            CloseConflict();
            diff = null;
            DiffList.ItemsSource = LeftList.ItemsSource = RightList.ItemsSource = null;
            ClearPicks();
            ShowDiffTitle(f, sha);
            ImageLeftTitle.Text = TitleOf(p.BeforeName, p.Before, p.Before == null ? null : f.OldPath);
            ImageRightTitle.Text = TitleOf(p.AfterName, p.After, f.OldPath == null ? null : f.Path);
            ImageText.Text = p.Result;
            DiffPanel.Visibility = Visibility.Visible;
            UpdateFileView();
            ShowImageMode();
            return true;
        }

        static string TitleOf(string side, ImageVersion v, string path)
        {
            return string.Join("   ", new[] { side, v == null ? null : v.Info, path }.Where(x => x != null));
        }

        void ShowImageMode()
        {
            ImageMode mode = images.Both ? Settings.ImageMode : ImageMode.SideBySide;
            foreach (Button b in ImageModes.Children)
            {
                b.IsEnabled = images.Both;
                b.Background = (Brush)((ImageMode)b.Tag == mode ? FindResource("Sel") : Brushes.Transparent);
            }
            ImageView.Show(images, mode);
        }

        void ImageMode_Click(object sender, RoutedEventArgs e)
        {
            Settings.ImageMode = (ImageMode)((Button)sender).Tag;
            if (images != null) ShowImageMode();
        }
    }
}
