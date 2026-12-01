using System.Windows;
using System.Windows.Media;
using DedupFinder.ViewModels;

namespace DedupFinder.Models;

/// <summary>结果列表的扁平行模型：组头行与文件行共用一个集合。</summary>
public sealed class ResultRow : ObservableObject
{
    private static readonly Brush BandA = Freeze(Color.FromRgb(0xFF, 0xFF, 0xFF));
    private static readonly Brush BandB = Freeze(Color.FromRgb(0xF4, 0xF6, 0xF8));
    private static readonly Brush UniqueBand = Freeze(Color.FromRgb(0xEA, 0xF7, 0xEE));

    public int GroupId { get; init; }

    public int Index { get; init; }

    public bool IsGroupHeader { get; init; }

    /// <summary>组内第 1 个文件：默认保留，不可勾选。</summary>
    public bool IsKeepRow { get; init; }

    public FileKind Kind { get; init; }

    public long Size { get; init; }

    public string Name { get; init; } = string.Empty;

    public string Path { get; init; } = string.Empty;

    public string SizeText { get; init; } = string.Empty;

    public string ModifiedText { get; init; } = string.Empty;

    public int ColorIndex { get; init; }

    private string _headerText = string.Empty;
    public string HeaderText
    {
        get => _headerText;
        set => Set(ref _headerText, value);
    }

    private bool _isChecked;
    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (Set(ref _isChecked, value)) OnPropertyChanged(nameof(ActionText));
        }
    }

    private bool _isUnique;
    public bool IsUnique
    {
        get => _isUnique;
        set
        {
            if (!Set(ref _isUnique, value)) return;
            OnPropertyChanged(nameof(RowBackground));
            OnPropertyChanged(nameof(ActionText));
            OnPropertyChanged(nameof(CanToggle));
        }
    }

    public bool CanToggle => !IsGroupHeader && !IsUnique && !IsKeepRow;

    public string ActionText => IsGroupHeader ? string.Empty
        : IsUnique ? "已标记"
        : IsKeepRow ? "保留"
        : IsChecked ? "移出" : "保留";

    public Brush RowBackground => IsUnique ? UniqueBand : (ColorIndex == 0 ? BandA : BandB);

    public Visibility HeaderVisibility => IsGroupHeader ? Visibility.Visible : Visibility.Collapsed;

    public Visibility FileVisibility => IsGroupHeader ? Visibility.Collapsed : Visibility.Visible;

    private static Brush Freeze(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
