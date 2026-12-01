using System.Windows;
using DedupFinder.ViewModels;

namespace DedupFinder.Views;

public partial class RuleDeleteWindow : Window
{
    public RuleDeleteWindow(IReadOnlyList<string> roots)
    {
        InitializeComponent();
        DataContext = new RuleDeleteViewModel(roots);
    }
}
