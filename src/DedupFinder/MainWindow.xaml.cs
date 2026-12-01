using System.Windows;
using System.Windows.Controls;
using DedupFinder.ViewModels;

namespace DedupFinder;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
    }

    /// <summary>滚动接近底部时加载下一页。</summary>
    private void OnResultScroll(object sender, ScrollChangedEventArgs e)
    {
        if (e.ExtentHeight <= 0 || e.ViewportHeight <= 0) return;
        if (e.ExtentHeight - (e.VerticalOffset + e.ViewportHeight) > 200) return;

        if (DataContext is MainViewModel vm)
        {
            vm.LoadMore();
        }
    }
}
