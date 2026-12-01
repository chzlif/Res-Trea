using System.Windows;
using DedupFinder.Models;

namespace DedupFinder.Views;

public partial class SettingsWindow : Window
{
    private readonly DedupSettings _settings;

    public SettingsWindow(DedupSettings settings)
    {
        InitializeComponent();
        _settings = settings;
        DataContext = settings;
    }

    private void OnResetDefaults(object sender, RoutedEventArgs e)
    {
        _settings.ResetToDefaults();
    }

    private void OnConfirm(object sender, RoutedEventArgs e)
    {
        _settings.Save();
        DialogResult = true;
    }
}
