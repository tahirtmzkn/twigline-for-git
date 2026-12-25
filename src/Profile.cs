using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Twigline
{
    /// <summary>On whose behalf git operations run. Contains no password or token.</summary>
    public class Profile
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Name { get; set; }
        public string Email { get; set; }
        public string Username { get; set; }   // GitHub/GitLab account; can be empty
        public string SshKey { get; set; }     // path of the private key; can be empty

        public Profile() { Name = Email = Username = SshKey = ""; }

        public string Initials
        {
            get
            {
                var w = Name.Split(new[] { ' ', '.', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
                if (w.Length == 0) return "?";
                return (w[0].Substring(0, 1) + (w.Length > 1 ? w[w.Length - 1].Substring(0, 1) : "")).ToUpper();
            }
        }
        public string Detail { get { return Username == "" ? Email : Email + "   •   @" + Username; } }
    }

    /// <summary>%APPDATA%\Twigline\profiles.txt: the first line is the ID of the remembered session, followed by one profile per line.</summary>
    public class ProfileStore
    {
        readonly string file = Path.Combine(RepoStore.Folder, "profiles.txt");
        public readonly List<Profile> Items = new List<Profile>();
        public string RememberedId = "";

        public ProfileStore()
        {
            if (!File.Exists(file)) return;
            string[] l = File.ReadAllLines(file);
            if (l.Length > 0) RememberedId = l[0];
            foreach (string[] f in l.Skip(1).Select(x => x.Split('\t')).Where(x => x.Length == 5))
                Items.Add(new Profile { Id = f[0], Name = f[1], Email = f[2], Username = f[3], SshKey = f[4] });
        }

        public Profile Remembered { get { return Items.FirstOrDefault(p => p.Id == RememberedId); } }

        public void Save()
        {
            Directory.CreateDirectory(RepoStore.Folder);
            File.WriteAllLines(file, new[] { RememberedId }.Concat(
                Items.Select(p => string.Join("\t", p.Id, p.Name, p.Email, p.Username, p.SshKey))), new UTF8Encoding(false));
        }
    }
}
