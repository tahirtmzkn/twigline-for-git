using System;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using SkiaSharp;

namespace Twigline
{
    /// <summary>Reads image files.</summary>
    public static class Pictures
    {
        const int MaxPixels = 40 * 1000 * 1000, LargeSide = 4096;

        /// <summary>Reads an image. Very large ones are made smaller; width and height are those of the file.</summary>
        /// <exception cref="Exception">The file is not an image that can be read.</exception>
        public static ImageSource Load(byte[] file, out int width, out int height)
        {
            using (SKCodec c = SKCodec.Create(new MemoryStream(file)))
            {
                if (c == null) throw new InvalidDataException();
                width = c.Info.Width;
                height = c.Info.Height;
            }
            var s = new MemoryStream(file);
            return (long)width * height <= MaxPixels ? new Bitmap(s) : width >= height ? Bitmap.DecodeToWidth(s, LargeSide) : Bitmap.DecodeToHeight(s, LargeSide);
        }

        /// <summary>The part of the pixels that differ, or -1 if the images have different sizes.</summary>
        public static double Difference(ImageSource first, ImageSource second)
        {
            Bitmap a = (Bitmap)first, b = (Bitmap)second;
            PixelSize size = a.PixelSize;
            if (size != b.PixelSize) return -1;
            var x = new int[size.Width];
            var y = new int[size.Width];
            long n = 0;
            for (int row = 0; row < size.Height; row++)
            {
                Copy(a, row, x);
                Copy(b, row, y);
                for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) n++;
            }
            return (double)n / ((long)size.Width * size.Height);
        }

        static void Copy(Bitmap b, int row, int[] pixels)
        {
            GCHandle h = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try { b.CopyPixels(new PixelRect(0, row, pixels.Length, 1), h.AddrOfPinnedObject(), pixels.Length * 4, pixels.Length * 4); }
            finally { h.Free(); }
        }

        /// <summary>Returns null if the data is not an image.</summary>
        public static ImageSource Small(byte[] data, int width)
        {
            try { return Bitmap.DecodeToWidth(new MemoryStream(data), width); }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
            catch (NullReferenceException) { return null; }
        }
    }
}
