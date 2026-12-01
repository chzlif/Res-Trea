namespace DedupFinder.Models;

/// <summary>重复组的判定方式。</summary>
public enum GroupMatchKind
{
    /// <summary>全文件哈希一致（L0 完全重复）。</summary>
    Exact,

    /// <summary>仅按大小分组，未做哈希确认。</summary>
    SizeOnly,

    /// <summary>名称相似（L1 疑似同源），仅提示、禁止删除。</summary>
    NameSimilar
}

/// <summary>内容完全一致的一组文件（L0 完全重复）。</summary>
public sealed class DuplicateGroup
{
    /// <summary>组编号，与组内容绑定，排序后依然指向同一组。</summary>
    public int Id { get; set; }

    public required string Hash { get; init; }

    public required IReadOnlyList<FileEntry> Files { get; init; }

    /// <summary>该组的判定方式。</summary>
    public GroupMatchKind MatchKind { get; init; } = GroupMatchKind.Exact;

    /// <summary>是否经过全文件哈希确认；false 表示未确认或疑似同源，禁止删除。</summary>
    public bool IsVerified => MatchKind == GroupMatchKind.Exact;

    public long Size => Files.Count > 0 ? Files[0].Size : 0;

    /// <summary>保留一份后可释放的空间。</summary>
    public long WasteBytes => Size * Math.Max(0, Files.Count - 1);
}
