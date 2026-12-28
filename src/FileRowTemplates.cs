using System.Windows;
using System.Windows.Controls;

namespace Twigline
{
    /// <summary>Chooses how a row in a list of changed files looks.</summary>
    public class FileRowTemplates : DataTemplateSelector
    {
        public DataTemplate File { get; set; }
        public DataTemplate Folder { get; set; }

        public override DataTemplate SelectTemplate(object item, DependencyObject container) { return item is FolderRow ? Folder : File; }
    }
}
