using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Twigline
{
    /// <summary>Reads image files with the decoders of Windows.</summary>
    public static class Pictures
    {
        const int MaxPixels = 40 * 1000 * 1000, LargeSide = 4096;

        /// <summary>Reads an image. Very large ones are made smaller; width and height are those of the file.</summary>
        /// <exception cref="Exception">The file is not an image that can be read.</exception>
        public static BitmapSource Load(byte[] file, out int width, out int height)
        {
            var options = BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile;
            BitmapFrame f = BitmapDecoder.Create(new MemoryStream(file), options, BitmapCacheOption.None).Frames.OrderByDescending(x => x.PixelWidth).First();
            width = f.PixelWidth;
            height = f.PixelHeight;
            BitmapSource s = f;
            if ((long)width * height > MaxPixels)
            {
                var small = new BitmapImage();
                small.BeginInit();
                small.StreamSource = new MemoryStream(file);
                small.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                small.CacheOption = BitmapCacheOption.OnLoad;
                if (width >= height) small.DecodePixelWidth = LargeSide; else small.DecodePixelHeight = LargeSide;
                small.EndInit();
                s = small;
            }
            var image = new CachedBitmap(new FormatConvertedBitmap(s, PixelFormats.Pbgra32, null, 0), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            image.Freeze();
            return image;
        }

        /// <summary>The part of the pixels that differ, or -1 if the images have different sizes.</summary>
        public static double Difference(ImageSource first, ImageSource second)
        {
            BitmapSource a = (BitmapSource)first, b = (BitmapSource)second;
            int w = a.PixelWidth, h = a.PixelHeight;
            if (w != b.PixelWidth || h != b.PixelHeight) return -1;
            int[] x = new int[w], y = new int[w];
            long n = 0;
            for (int row = 0; row < h; row++)
            {
                a.CopyPixels(new Int32Rect(0, row, w, 1), x, w * 4, 0);
                b.CopyPixels(new Int32Rect(0, row, w, 1), y, w * 4, 0);
                for (int i = 0; i < w; i++) if (x[i] != y[i]) n++;
            }
            return (double)n / ((long)w * h);
        }

        /// <summary>Returns null if the data is not an image.</summary>
        public static ImageSource Small(byte[] data, int width)
        {
            try
            {
                var b = new BitmapImage();
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.DecodePixelWidth = width;
                b.StreamSource = new MemoryStream(data);
                b.EndInit();
                b.Freeze();
                return b;
            }
            catch (NotSupportedException) { return null; }
            catch (ArgumentException) { return null; }
            catch (FileFormatException) { return null; }
            catch (IOException) { return null; }
            catch (System.Runtime.InteropServices.COMException) { return null; }
        }
    }
}
