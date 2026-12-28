using System;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Windows.Media;

namespace Twigline
{
    /// <summary>One version of an image file.</summary>
    public class ImageVersion
    {
        static readonly string[] Extensions = { ".png", ".jpg", ".jpeg", ".jpe", ".jfif", ".gif", ".bmp", ".dib", ".ico", ".tif", ".tiff", ".webp" };
        public static bool IsImage(string path) { return Extensions.Any(x => path.EndsWith(x, StringComparison.OrdinalIgnoreCase)); }

        public ImageSource Image;
        public int Width, Height;
        public long Bytes;
        public string Hash;

        /// <summary>For a file that is too large to read.</summary>
        public ImageVersion(long bytes) { Bytes = bytes; Hash = bytes.ToString(); }

        public ImageVersion(byte[] file)
        {
            Bytes = file.Length;
            using (SHA256 h = SHA256.Create()) Hash = Convert.ToBase64String(h.ComputeHash(file));
            try { Image = Pictures.Load(file, out Width, out Height); }
            catch (Exception) { Image = null; }
        }

        public string Info
        {
            get
            {
                string size = Bytes < 1024 ? Bytes + " B" : Bytes < 1 << 20 ? (Bytes / 1024.0).ToString("0.#", CultureInfo.InvariantCulture) + " KB" : (Bytes / 1048576.0).ToString("0.#", CultureInfo.InvariantCulture) + " MB";
                return Image == null ? size : Width + " × " + Height + ",  " + size;
            }
        }
    }

    /// <summary>The two versions of an image in a diff. A version is null if the file did not exist in it.</summary>
    public class ImagePair
    {
        public ImageVersion Before, After;
        public readonly bool Conflict;
        public readonly string Result;

        public string BeforeName { get { return Conflict ? "Current version (HEAD)" : "Before"; } }
        public string AfterName { get { return Conflict ? "Incoming version" : "After"; } }

        public bool Any { get { return HasImage(Before) || HasImage(After); } }
        public bool Both { get { return HasImage(Before) && HasImage(After); } }
        static bool HasImage(ImageVersion v) { return v != null && v.Image != null; }

        public ImagePair(ImageVersion before, ImageVersion after, bool conflict)
        {
            Before = before;
            After = after;
            Conflict = conflict;
            if (!Both) { Result = before != null && after != null ? "" : conflict ? "Deleted in one version" : before == null ? "New image" : "Deleted image"; return; }
            if (before.Hash == after.Hash) { Result = "The image did not change"; return; }
            double d = before.Width != after.Width || before.Height != after.Height ? -1 : Pictures.Difference(before.Image, after.Image);
            Result = d < 0 ? "Different sizes" : d == 0 ? "The pixels are the same, only other data in the file changed"
                : (d < 0.001 ? "Less than 0.1" : (d * 100).ToString(d < 0.1 ? "0.0" : "0", CultureInfo.InvariantCulture)) + "% of the pixels changed";
        }

        public bool SameAs(ImagePair o) { return HashOf(Before) == HashOf(o.Before) && HashOf(After) == HashOf(o.After); }
        static string HashOf(ImageVersion v) { return v == null ? null : v.Hash; }
    }
}
