using System.IO;
using System.Text.Json;
using DedupFinder.Models;

namespace DedupFinder.Services;

/// <summary>生成"移入隔离区"的预览计划并执行；执行后写 undo.json 支持还原。</summary>
public static class QuarantineService
{
    private sealed record UndoEntry(string Source, string Target);

    public static string CreateBatchRoot(string scanRoot)
        => Path.Combine(scanRoot, "_DuplicatesQuarantine", DateTime.Now.ToString("yyyyMMdd_HHmmss"));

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
                var rootLength = Path.GetPathRoot(file.FullPath)?.Length ?? 0;
                var relative = file.FullPath.Length > rootLength
                    ? file.FullPath.Substring(rootLength)
                    : file.Name;

                items.Add(new PlanItem
                {
                    SourcePath = file.FullPath,
                    TargetPath = Path.Combine(batchRoot, relative),
                    Size = file.Size,
                    SizeText = SizeFormatter.Format(file.Size),
                    Kind = FileKindClassifier.ToDisplayName(file.Kind)
                });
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
}
