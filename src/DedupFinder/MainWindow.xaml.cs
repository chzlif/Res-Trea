using System.Windows;
using DedupFinder.ViewModels;

namespace DedupFinder;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
    }
}
