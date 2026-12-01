using System.Windows;
using DedupFinder.ViewModels;

namespace DedupFinder.Views;

public partial class RenameWindow : Window
{
    public RenameWindow(IReadOnlyList<string> roots)
    {
        InitializeComponent();
        DataContext = new RenameViewModel(roots);
    }
}
