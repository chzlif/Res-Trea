using System.Windows;
using DedupFinder.ViewModels;

namespace DedupFinder.Views;

public partial class PreviewWindow : Window
{
    public PreviewWindow(PreviewViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.CloseRequested += (_, _) =>
        {
            DialogResult = viewModel.Executed;
            Close();
        };
    }
}
