using System;
using System.IO;
using System.Threading.Tasks;

namespace Twigline
{
    // Reading both versions of an image file
    public partial class GitRepo
    {
        const int MaxImageBytes = 50 << 20;
        const string OnDisk = "";   // stands for the file on disk where a git object name is expected

        /// <param name="sha">null for changes in the working tree; in a comparison the version it ends at.</param>
        public async Task<ImagePair> ImagesAsync(FileItem f, string sha)
        {
            string old = f.OldPath ?? f.Path, before, after;
            if (f.Code == 'U') { before = ":2:" + f.Path; after = ":3:" + f.Path; }   // the two sides of a conflict
            else if (f.Range != null) { before = f.Range.From + ":" + old; after = f.Range.ToDisk ? OnDisk : f.Range.To + ":" + f.Path; }
            else if (sha != null) { before = sha + "^:" + old; after = sha + ":" + f.Path; }
            else if (f.Staged) { before = "HEAD:" + old; after = ":0:" + f.Path; }
            else { before = ":0:" + old; after = OnDisk; }
            if (f.Code == 'A' || f.Code == '?') before = null;
            if (f.Code == 'D') after = null;

            Task<ImageVersion> a = ImageAsync(before, f), b = ImageAsync(after, f);
            await Task.WhenAll(a, b);
            return await Task.Run(() => new ImagePair(a.Result, b.Result, f.Code == 'U'));
        }

        async Task<ImageVersion> ImageAsync(string name, FileItem f)
        {
            if (name == null) return null;
            if (name == OnDisk) return await Task.Run(() => ImageOnDisk(FullPath(f.Path)));
            GitResult size = await GitRunner.RunAsync(Root, "cat-file", "-s", name);
            if (!size.Ok && f.Code == 'U') return null;   // deleted on this side
            long bytes = long.Parse(Need(size).Trim());
            if (bytes > MaxImageBytes) return new ImageVersion(bytes);
            // --filters: images can be stored with Git LFS
            GitResult r = await GitRunner.RunBytesAsync(Root, "cat-file", "--filters", name);
            Need(r);
            return await Task.Run(() => new ImageVersion(GitRunner.Bytes.GetBytes(r.Out)));
        }

        static ImageVersion ImageOnDisk(string path)
        {
            try
            {
                using (var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (s.Length > MaxImageBytes) return new ImageVersion(s.Length);
                    var m = new MemoryStream();
                    s.CopyTo(m);
                    return new ImageVersion(m.ToArray());
                }
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            catch (IOException ex) { throw new GitException(ex.Message); }
            catch (UnauthorizedAccessException ex) { throw new GitException(ex.Message); }
        }
    }
}
