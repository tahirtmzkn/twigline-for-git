# Twigline for Git

A free Git client for Windows and Linux with a visual commit graph.

See your branches, merges and stashes as a graph, review changes side by side, compare any two versions, stage single lines, undo mistakes, see who changed a line, and commit, push, pull, stash, rebase interactively and resolve conflicts from one window. For repositories on GitHub and Gitea the graph also shows whether the build of a commit passed. Dark and light theme. It is a small, open source GitKraken alternative with no account and no telemetry.

![Commit graph with branches, tags, a stash, build results and the staging panel](docs/graph.png)

![Side-by-side diff with two lines selected for staging](docs/diff.png)

![Commit graph with the light theme](docs/light.png)

> **Version 1.2.0.** Discard, reset and force push can remove work. Try the app on a repository that has a backup first. The Linux version has been tried on Ubuntu 24.04 only.

## Requirements

Both versions are on the [Releases](https://github.com/tahirtmzkn/twigline-for-git/releases) page and have the same features.

**Windows**

- Windows 10 or 11 (64-bit); .NET Framework 4.8 is already included in up-to-date versions
- [Git for Windows](https://git-scm.com/download/win)

There is no installer. Download the zip file, extract it to any folder and run `Twigline.exe`. Because the app is not signed, Windows may show a SmartScreen warning the first time.

**Linux**

- Ubuntu 24.04 (64-bit, x86); nothing else has to be installed first

Download the `.deb` file and install it from its folder. This also installs Git if it is missing:

```bash
sudo apt install ./twigline_1.2.0_amd64.deb
```

Then open Twigline from the application menu, or run `twigline`. To remove it, run `sudo apt remove twigline`.

## Profiles

Twigline starts with a login page where you choose a Git profile.

| Field | Used for |
|---|---|
| Name, Email | Author of your commits; overrides the Git config of the repository and the computer |
| GitHub / GitLab username | Selects the account for HTTPS pull and push |
| SSH private key file | Key for SSH remotes; leave empty to use your default key |

A profile is not password protected and Twigline does not store passwords. The server checks who you are. On Windows, Git Credential Manager opens its own sign-in window on the first HTTPS pull or push. Ubuntu does not come with a sign-in window for Git: use an SSH key, or set up a [credential helper](https://git-scm.com/doc/credential-helpers) once, for example with `gh auth login`.

Click your name in the top right corner to switch profiles. "Keep me signed in" skips the login page next time.

Profiles, the repository list and your settings are saved per user in `%APPDATA%\Twigline` on Windows and in `~/.config/Twigline` on Linux, so every computer has its own.

## Usage

- **Repositories**: open repositories are tabs at the top. The green `+` next to them opens a folder that is already on your computer, clones a repository from a URL, creates a new one or opens a closed one again. Drag a tab to move it, and press Ctrl+Tab for the next one. Creating a repository in a folder with files keeps the files. A clone that fails or is cancelled leaves no half-finished folder behind.
- **Graph**: click a commit to see its details and changed files. `// WIP` at the top opens the staging panel. The graph is in the order of the commit dates, and a band in the color of its line leads from each commit to its message. Drag the edge of a column to change its width, and drag its heading to move it; the labels and the graph move together. Choose the columns with the button in the header, which also resets them. In a narrow window the SHA, author and date columns hide to leave room for the message; hover over a message to see all of it, also the text below the first line. Rest the mouse on a label or a line to fade everything that is not part of that branch.
- **Labels**: the filled label with the check mark is the branch you are on. If you checked out a commit without a branch, it is called HEAD. The laptop stands for a branch on your computer, the cloud for a branch on the remote and the price tag for a tag. A branch and its remote branch share one label with both symbols while they are at the same commit. `+3` next to a label means that three more branches or tags are at the same commit: point at it and they open as a list. Double-click one to check it out, or right-click it for its menu.
- **Builds**: if the repository is on GitHub or on a Gitea server and has builds, a column shows how they went: a green dot for passed, a red one for failed, a yellow one while it is running and a dash for skipped or canceled. Rest the mouse on it to see the jobs, and click it to open the page of the build. For a private repository Twigline uses the sign-in that Git has stored for that server and sends it to no other one. Hide the column to stop asking the server.
- **Commit details**: click the ID of a commit to copy it, and the ID of a parent to go to that commit. Drag the bar above the changed files to make more room for the message.
- **Author filter**: the funnel in the author column lists the authors. Search by name or email and choose one or more; the commits of the others are dimmed. **Clear** removes the filter.
- **Solo**: point at a branch or tag in the sidebar and click the eye to show only its commits in the graph. Click the eye of other branches to add them. **Solo** is also in the right-click menu of a branch and of a commit with a branch label. A bar above the graph names the branches shown and tells you when the branch you are on is hidden; **Show all** brings everything back. Solo only changes what you see, search looks only in the commits shown, and each repository keeps its own choice until you close Twigline.
- **Command palette**: press Ctrl+P and type to find a command, branch, tag, working tree or repository. Enter runs the selected line.
- **Search**: press Ctrl+F or the magnifier button. It looks in commit messages, authors, branch and tag names and SHAs, ignores case and accents, and dims commits that do not match. Enter goes to the next match, Shift+Enter to the previous one.
- **Diff**: click a file. **Split** shows the old and new versions side by side, **Unified** shows them in one column. Twigline remembers your choice. Code is colored, and in lines that changed only in part the changed words stand out. Shift and the mouse wheel scroll sideways. The arrows above the diff, or F7 and Shift+F7, go from change to change. **Whole file** shows the file from the first to the last line; it is on in the split view until you turn it off. **Ignore spaces** hides changes in spaces and tabs; lines cannot be staged while it is on.
- **Images**: a changed image is shown next to its old version. **Swipe** and **Fade** put one over the other.
- **File lists**: the numbers next to a file, and for a commit also next to the title, are its added and removed lines. The button above the list switches between a plain list and a folder tree. Stage, discard, stash and ignore also work on a whole folder.
- **Compare**: click a commit and Ctrl+click another one to see everything that differs between them. Click a file for its diff. The `// WIP` row stands for the files on disk. You can also right-click a commit or branch and choose **Compare with** the current branch or **Compare with working tree**. For a branch this shows what merging it would bring; clear the check box in the panel to compare the two versions directly. The arrows in the panel swap the two sides. In a file history, right-click a version to compare it with the file on disk.
- **File history**: right-click a file, or press **History** above its diff. It lists the commits that changed the file, also under its earlier names. Click one to see its change.
- **Blame**: right-click a file, or press **Blame** above its diff, to see who last changed each line and when. Point at a name for the commit message and double-click a line to see that change. The right-click menu goes back to the version before it or shows the commit in the graph.
- **Undo / Redo**: the arrows at the left of the toolbar, or Ctrl+Z and Ctrl+Y. Point at them to see what they will undo or redo. They cover commit, amend, checkout, merge, rebase, pull, cherry-pick, revert, reset, creating, renaming and deleting branches, creating and deleting tags, and deleting stashes. An operation with conflicts counts as one step. Uncommitted changes are never overwritten: if they are in the way, undo stops and tells you. See [Limits](#limits) for what cannot be undone.
- **Stage / Unstage**: use the button on the file, double-click it, or use the "All" buttons. Ctrl/Shift selects several files.
- **Stage lines**: open a changed file and click a line number in the diff. Ctrl+click adds lines, Shift+click or dragging over the numbers selects a range. You can also select part of the code with the mouse to copy it or to stage or discard its lines from the right-click menu. Then stage or discard only those lines with the buttons above the diff or the right-click menu. In the split view a removed line and its replacement are selected together. **Stage hunk** and **Discard hunk** work on a whole block and are there while **Whole file** is off. In a staged file the same steps unstage lines.
- **Discard**: the trash button on a file, the trash button next to "Stage All" for everything, or the right-click menu. Discarding a staged file removes its staged and unstaged changes. The current files go to the Recycle Bin (the trash on Linux) first.
- **File menu**: right-click a staged or unstaged file to discard, stash or ignore it (the file, its extension or its folder), stop tracking it, open it or copy its path.
- **Stash**: the **Stash** button stores all changes, including new files; the commit summary becomes its name. **Pop** restores the newest one. Right-click a stash in the list or graph to apply, pop or delete it. A stash that conflicts is kept.
- **First pull**: if a branch is not connected to the remote yet, **Pull** offers to connect it to the remote branch of the same name. If the two have no commit in common, as with a repository that was created on the server with a README, it offers to join them, so that you can push after that.
- **Pull menu**: the arrow next to **Pull** offers fetch, fast-forward only and rebase.
- **Automatic fetch**: while its window is active, Twigline looks for new commits on the remotes every 5 minutes, so the numbers on **Pull** and **Push** stay current. It only fetches: your branches and files do not change, and it never opens a sign-in window. Turn it off in the Pull menu.
- **Merge / Rebase**: right-click a branch. If there are conflicts, a yellow bar in the right panel shows the progress. Resolve the files with a warning sign, then choose **Continue**, **Skip commit** or **Abort**.
- **Conflicts**: click a file with a warning sign. The current and the incoming version are next to each other and the result is below them. Take one side or both for each conflict, or write the result yourself. **Save and mark as resolved** stages the file. To take one version of the whole file, right-click it.
- **Interactive rebase**: right-click a commit and choose **Interactive rebase from here**. Pick, reword, squash or drop the commits above it and drag them into another order. Undo takes back the whole rebase in one step.
- **Commit menu**: right-click a commit to cherry-pick, revert or reset to it (soft, mixed, hard).
- **Amend previous commit**: the checkbox above the commit button changes the last commit.
- **Force push**: offered when a normal push is rejected after a rebase, amend or reset. It is refused if the remote has commits your branch never had.
- **Create a branch**: the **Branch** button starts it at the current commit. Right-click any commit, branch or tag to start it there. The branch menu also renames and deletes.
- **Tags**: right-click a commit, or use the `+` next to TAGS for the current one. A tag with a message also stores your name and the date. Right-click a tag to push or delete it; a new tag stays on your computer until you push it. Pushing and deleting on the server use `origin`, or the first remote if there is no `origin`.
- **Checkout**: double-click a branch in the list or its label in the graph, or use the right-click menu. Checking out a remote branch creates a local one that tracks it.
- **Changes in the way**: if uncommitted changes stop a checkout, pull, merge, rebase, cherry-pick or revert, a button in the error message stashes them and tries again. **Pop** brings them back.
- **Remotes**: the `+` next to REMOTE connects the repository to one on a server. Right-click a remote to fetch it, change its name or address, or delete it from this repository. Nothing changes on the server.
- **Working trees**: `+` creates one, double-click opens it, and the right-click menu deletes it. Its folder goes to the Recycle Bin (the trash on Linux), and its branch stays. Twigline tells you first if it has uncommitted changes.
- **Messages**: results show up in the lower left corner for a few seconds. Errors stay there until you close them or the same action works.
- **Notifications**: the bell lists what happened in the last 30 days, also after a restart. A number on it counts new errors and new versions.
- **New versions**: Twigline asks GitHub at the start and every 12 hours whether there is a new version, and tells you with a link to its page. It installs nothing by itself and sends nothing about you or your repositories. Turn it off in the list behind the bell.
- **Theme and text size**: the palette button in the toolbar switches between the dark and the light theme and makes everything smaller or larger, from 90% to 150%.
- **Animations**: messages, menus and buttons move briefly. If you turned animations off in the settings of Windows or Ubuntu, Twigline has none either.
- **Profile pictures**: the author column shows the GitHub pictures of authors. Twigline asks GitHub for them with the address of the repository and a commit, or with the user in a GitHub noreply address; it does not send email addresses. For a private repository it uses the GitHub sign-in that Git has stored. The pictures are kept on your computer.
- **Side panels**: the arrow at the top of the left and the right panel folds it into a narrow strip with symbols and counts; click a symbol to open that part again. The left panel folds by itself while a file is open.
- **Layout**: the size and position of the window and the sizes of the panels are kept for the next start.
- **Shortcuts**: F5 refresh, Ctrl+P command palette, Ctrl+Tab next repository, Ctrl+Plus, Ctrl+Minus and Ctrl+0 text size, Ctrl+Z undo, Ctrl+Y or Ctrl+Shift+Z redo (in a text box they undo typing), Ctrl+F search, F3 / Shift+F3 next and previous match, F7 / Shift+F7 next and previous change or conflict, Ctrl+S save a resolved file, Ctrl+C copy the selected code, Ctrl+Enter commit, Esc clear the selected lines or close the diff, the search or the comparison.

## Limits

- The graph and the search cover the newest 5000 commits.
- Undo works on your computer only. It does not take back a push or a deletion on the server, and it does not cover discarding (look in the Recycle Bin or the trash), storing or restoring a stash, or the uncommitted changes that a hard reset removes. The undo list holds the last 50 steps and is empty after a restart. It is also cleared if you try to undo a step after the same branch was changed in another program.
- A file history shows the newest 1000 commits. A diff and blame show the first 20,000 lines; a longer file is not shown whole, only its changes.
- Interactive rebase works on a line of commits without merges.
- The conflict editor opens text files. For images, binary files and files that one side deleted, take one version with the right-click menu.
- Lines with more than 2000 characters are not colored.
- The build column asks the first of the remotes that is on GitHub or Gitea. Without a sign-in, GitHub only shows the newest builds of public repositories.
- On Linux, pulling and pushing over HTTPS need a credential helper if the server asks for a sign-in.
- SSH keys with a passphrase need a running ssh-agent.
- Connect to a new SSH server once in a terminal (`ssh -T git@github.com`) to accept its fingerprint.

## Building

**Windows**: run `build.bat`. It uses the compiler that ships with Windows and creates `bin\Twigline.exe`. There are no third-party dependencies.

**Linux**: install the [.NET 10 SDK](https://dotnet.microsoft.com/download) and run `bash linux/package.sh`. It creates the `.deb` file in `linux/bin/package`. The Linux version uses [Avalonia](https://avaloniaui.net); most of the code in `src` is shared by both versions.

GitHub builds both versions after every push to `main` and for pull requests.

## License and trademarks

Released under the [MIT License](LICENSE).

The Linux package contains Avalonia, SkiaSharp, HarfBuzzSharp, MicroCom, Tmds.DBus and the .NET runtime, which are also under the MIT License. Their notices, and those of the software they use, are installed in `/usr/share/doc/twigline/third-party-notices.txt`.

Twigline for Git is an independent project. It is not affiliated with or endorsed by the Git Project, Software Freedom Conservancy or GitKraken. It runs the copy of Git installed on your computer and does not include Git itself.

Git and the Git logo are either registered trademarks or trademarks of Software Freedom Conservancy, Inc., corporate home of the Git Project, in the United States and/or other countries. GitKraken is a trademark of its owner.
