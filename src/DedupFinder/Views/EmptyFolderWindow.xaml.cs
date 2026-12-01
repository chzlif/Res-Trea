using System.Windows;
using DedupFinder.ViewModels;

namespace DedupFinder.Views;

public partial class EmptyFolderWindow : Window
{
    public EmptyFolderWindow(IReadOnlyList<string> roots)
    {
        InitializeComponent();
        DataContext = new EmptyFolderViewModel(roots);
    }
}
