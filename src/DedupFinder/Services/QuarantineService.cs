using System.IO;
using System.Text.Json;
using DedupFinder.Models;

namespace DedupFinder.Services;

public sealed record UndoEntry(string Source, string Target);

public sealed record BatchInfo(string Path, string Name, int FileCount, long TotalSize);

/// <summary>隔离区：移出、恢复、清理，全部保留可追溯的 undo.json。</summary>
public static class QuarantineService
{
    private const string FolderName = "_DuplicatesQuarantine";

    public static string CreateBatchRoot(string scanRoot)
        => Path.Combine(scanRoot, FolderName, DateTime.Now.ToString("yyyyMMdd_HHmmss"));

    public static string BuildTargetPath(string sourcePath, string batchRoot)
    {
        var rootLength = Path.GetPathRoot(sourcePath)?.Length ?? 0;
        var relative = sourcePath.Length > rootLength ? sourcePath.Substring(rootLength) : Path.GetFileName(sourcePath);
        return Path.Combine(batchRoot, relative);
    }

    public static PlanItem BuildItem(string path, long size, FileKind kind, string batchRoot)
        => new()
        {
            SourcePath = path,
            TargetPath = BuildTargetPath(path, batchRoot),
            Size = size,
            SizeText = SizeFormatter.Format(size),
            Kind = FileKindClassifier.ToDisplayName(kind)
        };

    public static IReadOnlyList<PlanItem> BuildPlan(IEnumerable<DuplicateGroup> groups, string batchRoot)
    {
        var items = new List<PlanItem>();

        foreach (var group in groups)
        {
            // 组内第 1 个保留，其余移出
            for (var i = 1; i < group.Files.Count; i++)
            {
                var file = group.Files[i];
                items.Add(BuildItem(file.FullPath, file.Size, file.Kind, batchRoot));
            }
        }

        return items;
    }

    public static async Task<(int Ok, int Fail)> ExecuteAsync(
        IReadOnlyList<PlanItem> items,
        string batchRoot,
        IProgress<string>? progress,
        CancellationToken token)
    {
        var ok = 0;
        var fail = 0;
        var undo = new List<UndoEntry>();

        await Task.Run(() =>
        {
            var index = 0;

            foreach (var item in items)
            {
                token.ThrowIfCancellationRequested();

                try
                {
                    var directory = Path.GetDirectoryName(item.TargetPath);
                    if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

                    File.Move(item.SourcePath, item.TargetPath, false);

                    item.Status = "已移出";
                    undo.Add(new UndoEntry(item.SourcePath, item.TargetPath));
                    ok++;
                }
                catch (Exception ex)
                {
                    item.Status = "失败：" + ex.Message;
                    fail++;
                }

                progress?.Report($"已处理 {++index:N0} / {items.Count:N0}");
            }

            if (undo.Count > 0)
            {
                Directory.CreateDirectory(batchRoot);
                var json = JsonSerializer.Serialize(undo, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(Path.Combine(batchRoot, "undo.json"), json);
            }
        }, token).ConfigureAwait(false);

        return (ok, fail);
    }

    public static IReadOnlyList<BatchInfo> GetBatches(string scanRoot)
    {
        var root = Path.Combine(scanRoot, FolderName);
        if (!Directory.Exists(root)) return Array.Empty<BatchInfo>();

        var list = new List<BatchInfo>();
        foreach (var directory in Directory.GetDirectories(root))
        {
            try
            {
                var files = Directory.GetFiles(directory, "*", SearchOption.AllDirectories);
                list.Add(new BatchInfo(
                    directory,
                    Path.GetFileName(directory),
                    files.Length,
                    files.Sum(f => new FileInfo(f).Length)));
            }
            catch
            {
                // 忽略无法访问的批次
            }
        }

        return list.OrderByDescending(b => b.Name).ToList();
    }

    /// <summary>恢复最近一个批次；返回恢复数量。</summary>
    public static async Task<int> RestoreLatestAsync(string scanRoot, IProgress<string>? progress, CancellationToken token)
    {
        var latest = GetBatches(scanRoot).FirstOrDefault();
        if (latest is null) return 0;

        var undoFile = Path.Combine(latest.Path, "undo.json");
        if (!File.Exists(undoFile)) return 0;

        var entries = JsonSerializer.Deserialize<List<UndoEntry>>(File.ReadAllText(undoFile)) ?? new List<UndoEntry>();
        var restored = 0;

        await Task.Run(() =>
        {
            foreach (var entry in entries)
            {
                token.ThrowIfCancellationRequested();

                try
                {
                    if (!File.Exists(entry.Target)) continue;
                    if (File.Exists(entry.Source)) continue;

                    var directory = Path.GetDirectoryName(entry.Source);
                    if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

                    File.Move(entry.Target, entry.Source, false);
                    restored++;
                }
                catch
                {
                    // 单条恢复失败不影响其他条目
                }

                progress?.Report($"已恢复 {restored:N0} / {entries.Count:N0}");
            }
        }, token).ConfigureAwait(false);

        return restored;
    }

    /// <summary>清空所有隔离批次，返回删除的批次数。</summary>
    public static int PurgeAll(string scanRoot)
    {
        var root = Path.Combine(scanRoot, FolderName);
        if (!Directory.Exists(root)) return 0;

        var count = 0;
        foreach (var directory in Directory.GetDirectories(root))
        {
            try
            {
                Directory.Delete(directory, true);
                count++;
            }
            catch
            {
                // 被占用的批次跳过
            }
        }

        return count;
    }
}
