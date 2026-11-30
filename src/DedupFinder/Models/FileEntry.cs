namespace DedupFinder.Models;

public enum FileKind
{
    Other = 0,
    Image = 1,
    Video = 2,
    Document = 3,
    Music = 4
}

/// <summary>扫描阶段产生的单个文件条目。</summary>
public sealed record FileEntry(string FullPath, string Name, long Size, DateTime Modified, FileKind Kind);
