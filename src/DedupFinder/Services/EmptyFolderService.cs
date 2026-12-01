using System.IO;
using DedupFinder.Models;

namespace DedupFinder.Services;

/// <summary>扫描空文件夹（自底向上），生成删除计划。</summary>
public static class EmptyFolderService
{
    public static IReadOnlyList<PlanItem> BuildPlan(
        IEnumerable<string> roots,
        EmptyFolderOptions options,
        CancellationToken token)
    {
        var plan = new List<PlanItem>();

        foreach (var root in roots)
        {
            if (!Directory.Exists(root)) continue;
            if (IsDriveRoot(root)) continue;

            List<string> directories;
            try
            {
                directories = Directory.EnumerateDirectories(root, "*", new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    IgnoreInaccessible = true,
                    AttributesToSkip = FileAttributes.ReparsePoint,
                    ReturnSpecialDirectories = false
                }).ToList();
            }
            catch
            {
                continue;
            }

            // 先深后浅，保证父目录在子目录之后判断与删除
            directories.Sort((a, b) => Depth(b, root).CompareTo(Depth(a, root)));

            var removable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var directory in directories)
            {
                token.ThrowIfCancellationRequested();

                if (Depth(directory, root) <= options.MinDepth) continue;
                if (HasBlockingFiles(directory, options)) continue;

                var hasRemainingChild = false;
                try
                {
                    foreach (var sub in Directory.EnumerateDirectories(directory))
                    {
                        if (!removable.Contains(sub))
                        {
                            hasRemainingChild = true;
                            break;
                        }
                    }
                }
                catch
                {
                    hasRemainingChild = true;
                }

                if (hasRemainingChild) continue;

                removable.Add(directory);
                plan.Add(new PlanItem
                {
                    SourcePath = directory,
                    TargetPath = "回收站",
                    Size = 0,
                    SizeText = "—",
                    Kind = "文件夹"
                });
            }
        }

        return plan;
    }

    /// <summary>执行前复核：目录是否仍然为空（按忽略规则）。</summary>
    public static bool IsEmpty(string directory, EmptyFolderOptions options)
    {
        if (!Directory.Exists(directory)) return false;
        if (HasBlockingFiles(directory, options)) return false;

        try
        {
            return !Directory.EnumerateDirectories(directory).Any();
        }
        catch
        {
            return false;
        }
    }

    private static bool HasBlockingFiles(string directory, EmptyFolderOptions options)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(directory))
            {
                var name = Path.GetFileName(file);

                if (options.IgnoreThumbsDb && name.Equals("thumbs.db", StringComparison.OrdinalIgnoreCase)) continue;
                if (options.IgnoreDesktopIni && name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;

                FileAttributes attributes;
                try
                {
                    attributes = File.GetAttributes(file);
                }
                catch
                {
                    return true;
                }

                if (options.IgnoreHidden && attributes.HasFlag(FileAttributes.Hidden)) continue;
                if (options.IgnoreSystem && attributes.HasFlag(FileAttributes.System)) continue;

                return true;
            }
        }
        catch
        {
            return true;
        }

        return false;
    }

    private static int Depth(string directory, string root)
    {
        var relative = Path.GetRelativePath(root, directory);
        if (relative == "." || relative.StartsWith("..", StringComparison.Ordinal)) return 0;

        return relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries).Length;
    }

    private static bool IsDriveRoot(string path)
        => string.Equals(Path.GetPathRoot(path), path, StringComparison.OrdinalIgnoreCase);
}
