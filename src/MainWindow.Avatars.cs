using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;

namespace Twigline
{
    /// <summary>Profile pictures next to the names of the authors.</summary>
    public partial class MainWindow
    {
        const double AvatarSpace = 24;
        const int AvatarsAtOnce = 4;

        readonly Dictionary<string, ImageSource> avatars = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> avatarsAsked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        static bool HasAuthor(CommitRow r) { return !r.IsWip && r.Stash == null && !string.IsNullOrEmpty(r.Email); }

        /// <summary>Shows the known pictures at once and the other ones when they arrive.</summary>
        async Task ShowAvatarsAsync()
        {
            GitRepo r = repo;
            foreach (CommitRow row in snap.Rows.Where(HasAuthor))
            {
                ImageSource known;
                if (avatars.TryGetValue(row.Email, out known)) row.Avatar = known;
            }
            FitAvatars();

            List<CommitRow> wanted = snap.Rows.Where(HasAuthor).GroupBy(x => x.Email, StringComparer.OrdinalIgnoreCase)
                .Where(g => !avatars.ContainsKey(g.Key)).Select(g => g.Last()).ToList();
            if (wanted.Count == 0) return;
            string slug = await r.GitHubSlugAsync();
            string asked = (GitRunner.Current == null ? "" : GitRunner.Current.Username) + " " + slug + " ";
            var token = new Lazy<string>(() => r.GitHubToken(slug));
            for (int i = 0; i < wanted.Count; i += AvatarsAtOnce)
            {
                if (r != repo) return;
                List<CommitRow> part = wanted.Skip(i).Take(AvatarsAtOnce).Where(x => avatarsAsked.Add(asked + x.Email)).ToList();
                bool[] reached = await Task.WhenAll(part.Select(x => FindAvatarAsync(x, slug, token)));
                if (reached.All(x => x)) continue;
                foreach (CommitRow x in part) avatarsAsked.Remove(asked + x.Email);
                return;
            }
        }

        /// <returns>false if GitHub cannot be reached.</returns>
        async Task<bool> FindAvatarAsync(CommitRow of, string slug, Lazy<string> token)
        {
            ImageSource image;
            try { image = await Task.Run(() => Avatars.Find(of.Email, slug, of.Sha, () => token.Value)); }
            catch (WebException) { return false; }
            if (image == null) return true;
            avatars[of.Email] = image;
            if (snap == null) return true;
            foreach (CommitRow row in snap.Rows)
                if (HasAuthor(row) && string.Equals(row.Email, of.Email, StringComparison.OrdinalIgnoreCase)) row.Avatar = image;
            FitAvatars();
            return true;
        }

        /// <summary>The names only move to the right if there is a picture to show.</summary>
        void FitAvatars()
        {
            double w = snap.Rows.Any(r => r.Avatar != null) ? AvatarSpace : 0;
            if (HAvatar.Width == w) return;
            HAvatar.Width = w;
            FitColumns();
        }
    }
}
