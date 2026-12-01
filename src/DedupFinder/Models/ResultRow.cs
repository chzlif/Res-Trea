using System.Windows;
using System.Windows.Media;

namespace DedupFinder.Models;

/// <summary>
/// 结果列表的扁平行模型：组头行与文件行共用一个集合，
/// 避免使用 CollectionView 分组（10 万行时必须保持虚拟化）。
/// </summary>
public sealed class ResultRow
{
    private static readonly Brush BandA = Freeze(Color.FromRgb(0xFF, 0xFF, 0xFF));
    private static readonly Brush BandB = Freeze(Color.FromRgb(0xF4, 0xF6, 0xF8));
    private static readonly Brush BandKeptA = Freeze(Color.FromRgb(0xEF, 0xF6, 0xFF));   // 保留组 - 淡蓝
    private static readonly Brush BandKeptB = Freeze(Color.FromRgb(0xDB, 0xEA, 0xFE));   // 保留组 - 稍深蓝

    public int GroupId { get; init; }

    /// <summary>组内序号，从 1 递增。</summary>
    public int Index { get; init; }

    public bool IsGroupHeader { get; init; }

    public bool IsDeleted { get; init; }

    /// <summary>该文件所在组是否已标记保留，驱动保留组特殊背景色。</summary>
    public bool IsKept { get; init; }

    /// <summary>该组是否经过全文件哈希确认。</summary>
    public bool IsVerified { get; init; } = true;

    public FileKind Kind { get; init; }

    public long Size { get; init; }

    public string HeaderText { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string Path { get; init; } = string.Empty;

    public string SizeText { get; init; } = string.Empty;

    public string ModifiedText { get; init; } = string.Empty;

    public string ActionText { get; init; } = string.Empty;

    /// <summary>0/1 交替，驱动按组交替底色。</summary>
    public int ColorIndex { get; init; }

    public Brush RowBackground
    {
        get
        {
            if (IsKept) return ColorIndex == 0 ? BandKeptA : BandKeptB;
            return ColorIndex == 0 ? BandA : BandB;
        }
    }

    public Visibility HeaderVisibility => IsGroupHeader ? Visibility.Visible : Visibility.Collapsed;

    public Visibility FileVisibility => IsGroupHeader ? Visibility.Collapsed : Visibility.Visible;

    private static Brush Freeze(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
