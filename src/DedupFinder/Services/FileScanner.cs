using System.IO;
using DedupFinder.Models;

namespace DedupFinder.Services;

/// <summary>递归枚举扫描根下的文件，跳过系统目录、链接与常见缓存目录。</summary>
public static class FileScanner
{
    private static readonly string[] ExcludedSegments =
    {
        "\\node_modules\\",
        "\\.git\\",
        "\\.svn\\",
        "\\$Recycle.Bin\\",
        "\\System Volume Information\\"
    };

    public static IEnumerable<FileEntry> Enumerate(
        IEnumerable<string> roots,
        DedupSettings settings,
        CancellationToken token)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.System | FileAttributes.ReparsePoint,
            ReturnSpecialDirectories = false
        };

        foreach (var root in roots)
        {
            if (!Directory.Exists(root)) continue;

            foreach (var path in Directory.EnumerateFiles(root, "*", options))
            {
                token.ThrowIfCancellationRequested();

                if (IsExcluded(path)) continue;

                // 先按扩展名分类，未启用判重的类型直接跳过，不读取元数据
                var kind = FileKindClassifier.Classify(path);
                var typeOptions = settings.Get(kind);
                if (!typeOptions.IsEnabled) continue;

                FileInfo info;
                try
                {
                    info = new FileInfo(path);
                }
                catch
                {
                    continue;
                }

                var size = info.Length;
                if (size < typeOptions.MinSizeBytes) continue;

                yield return new FileEntry(
                    path,
                    info.Name,
                    size,
                    info.LastWriteTime,
                    kind);
            }
        }
    }

    /// <summary>枚举扫描根下的全部文件（供规则删除、批量重命名等工具使用）。</summary>
    public static IEnumerable<FileEntry> EnumerateAll(
        IEnumerable<string> roots,
        bool recursive,
        CancellationToken token)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = recursive,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            ReturnSpecialDirectories = false
        };

        foreach (var root in roots)
        {
            if (!Directory.Exists(root)) continue;

            foreach (var path in Directory.EnumerateFiles(root, "*", options))
            {
                token.ThrowIfCancellationRequested();

                if (IsExcluded(path)) continue;

                FileInfo info;
                try
                {
                    info = new FileInfo(path);
                }
                catch
                {
                    continue;
                }

                yield return new FileEntry(
                    path,
                    info.Name,
                    info.Length,
                    info.LastWriteTime,
                    FileKindClassifier.Classify(path));
            }
        }
    }

    private static bool IsExcluded(string path)
    {
        foreach (var segment in ExcludedSegments)
        {
            if (path.Contains(segment, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
