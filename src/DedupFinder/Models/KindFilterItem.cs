using DedupFinder.ViewModels;

namespace DedupFinder.Models;

/// <summary>类型筛选标签：多选样式，默认只选中「全部」。</summary>
public sealed class KindFilterItem : ObservableObject
{
    public KindFilterItem(string name, FileKind? kind, bool isSelected = false)
    {
        Name = name;
        Kind = kind;
        _isSelected = isSelected;
    }

    public string Name { get; }

    /// <summary>null 表示「全部」。</summary>
    public FileKind? Kind { get; }

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }
}
