using Avalonia.Controls.Templates;

namespace Twigline
{
    /// <summary>Chooses how a row in a list of changed files looks.</summary>
    public class FileRowTemplates : IDataTemplate
    {
        public IDataTemplate File { get; set; }
        public IDataTemplate Folder { get; set; }

        public bool Match(object item) { return item is FileItem || item is FolderRow; }
        public FrameworkElement Build(object item) { return (item is FolderRow ? Folder : File).Build(item); }
    }
}
