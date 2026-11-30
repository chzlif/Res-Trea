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
        long minSizeBytes,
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
                if (size < minSizeBytes) continue;

                yield return new FileEntry(
                    path,
                    info.Name,
                    size,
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
