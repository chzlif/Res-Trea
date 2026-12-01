namespace DedupFinder.Models;

/// <summary>内容完全一致的一组文件（L0 完全重复）。</summary>
public sealed class DuplicateGroup
{
    /// <summary>组编号，与组内容绑定，排序后依然指向同一组。</summary>
    public int Id { get; set; }

    public required string Hash { get; init; }

    public required IReadOnlyList<FileEntry> Files { get; init; }

    public long Size => Files.Count > 0 ? Files[0].Size : 0;

    /// <summary>保留一份后可释放的空间。</summary>
    public long WasteBytes => Size * Math.Max(0, Files.Count - 1);
}
