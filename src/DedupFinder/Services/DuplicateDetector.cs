using System.Collections.Concurrent;
using System.IO;
using System.Security.Cryptography;
using DedupFinder.Models;

namespace DedupFinder.Services;

public sealed record DetectResult(IReadOnlyList<DuplicateGroup> Groups, int HashReused, int HashComputed);

/// <summary>
/// 按类型的可选判重条件执行判定：
/// 大小分组（必选）→ [快速预筛：头尾采样哈希] → [全文件 SHA-256] → 分组。
/// 关闭全文件哈希的类型只按大小分组，结果标记「未确认」，禁止删除。
/// </summary>
public static class DuplicateDetector
{
    private const int SampleBytes = 64 * 1024;

    public static async Task<DetectResult> DetectAsync(
        IReadOnlyList<FileEntry> files,
        int parallelism,
        HashCache? cache,
        IProgress<string>? progress,
        CancellationToken token,
        bool useCache,
        DedupSettings settings)
    {
        var candidates = files
            .GroupBy(f => (f.Size, f.Kind))
            .Where(g => g.Count() > 1)
            .SelectMany(g => g)
            .ToList();

        if (candidates.Count == 0)
        {
            return new DetectResult(Array.Empty<DuplicateGroup>(), 0, 0);
        }

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Max(1, parallelism),
            CancellationToken = token
        };

        // ---- 快速预筛：仅对同时启用「快速预筛 + 全文件哈希」的类型计算头尾采样哈希 ----
        var quickTargets = candidates
            .Where(f =>
            {
                var option = settings.Get(f.Kind);
                return option.IsEnabled && option.UseFullHash && option.UseQuickHash;
            })
            .ToList();

        var quickHashes = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var quickDone = 0;

        if (quickTargets.Count > 0)
        {
            await Parallel.ForEachAsync(quickTargets, parallelOptions, async (file, ct) =>
            {
                var hash = await SampleHashAsync(file.FullPath, ct).ConfigureAwait(false);
                if (hash is not null) quickHashes[file.FullPath] = hash;

                var done = Interlocked.Increment(ref quickDone);
                if (done % 500 == 0)
                {
                    progress?.Report($"快速预筛 {done:N0} / {quickTargets.Count:N0}");
                }
            }).ConfigureAwait(false);
        }

        // ---- 分桶：同一（大小, 类型, 采样哈希）才进入全文件哈希 ----
        var buckets = new Dictionary<string, List<FileEntry>>(StringComparer.Ordinal);
        foreach (var file in candidates)
        {
            var option = settings.Get(file.Kind);
            if (!option.IsEnabled) continue;

            string key;
            if (option.UseFullHash && option.UseQuickHash)
            {
                if (!quickHashes.TryGetValue(file.FullPath, out var sample)) continue;
                key = $"{file.Size}|{(int)file.Kind}|{sample}";
            }
            else
            {
                key = $"{file.Size}|{(int)file.Kind}|";
            }

            if (!buckets.TryGetValue(key, out var list))
            {
                list = new List<FileEntry>();
                buckets[key] = list;
            }

            list.Add(file);
        }

        var groups = new List<DuplicateGroup>();
        var toHash = new List<(FileEntry File, string Key)>();

        foreach (var pair in buckets)
        {
            if (pair.Value.Count < 2) continue;

            var option = settings.Get(pair.Value[0].Kind);
            if (!option.UseFullHash)
            {
                // 仅按大小分组：结果未确认，禁止删除
                groups.Add(new DuplicateGroup
                {
                    Hash = "size:" + pair.Key,
                    Files = OrderFiles(pair.Value),
                    MatchKind = GroupMatchKind.SizeOnly
                });
                continue;
            }

            foreach (var file in pair.Value) toHash.Add((file, pair.Key));
        }

        // ---- 全文件哈希 ----
        var hashed = new List<(FileEntry File, string Key, string Hash)>(toHash.Count);
        var total = toHash.Count;
        var doneCount = 0;
        var reused = 0;
        var computed = 0;

        if (total > 0)
        {
            await Parallel.ForEachAsync(toHash, parallelOptions, async (item, ct) =>
            {
                string? hash = null;

                if (useCache && cache is not null &&
                    cache.TryGet(item.File.FullPath, item.File.Size, item.File.Modified, out var cached))
                {
                    hash = cached;
                    Interlocked.Increment(ref reused);
                }
                else
                {
                    hash = await HashAsync(item.File.FullPath, ct).ConfigureAwait(false);
                    if (hash is not null)
                    {
                        cache?.Set(item.File.FullPath, item.File.Size, item.File.Modified, hash);
                        Interlocked.Increment(ref computed);
                    }
                }

                if (hash is not null)
                {
                    lock (hashed) hashed.Add((item.File, item.Key, hash));
                }

                var done = Interlocked.Increment(ref doneCount);
                progress?.Report($"已比对 {done:N0} / {total:N0}");

                // 每 2000 个落盘一次，扫描中断后重跑可复用已有结果
                if (done % 2000 == 0) cache?.SaveIfDirty();
            }).ConfigureAwait(false);
        }

        cache?.SaveIfDirty();

        foreach (var group in hashed.GroupBy(x => (x.Key, x.Hash)).Where(g => g.Count() > 1))
        {
            groups.Add(new DuplicateGroup
            {
                Hash = group.Key.Hash,
                Files = OrderFiles(group.Select(x => x.File))
            });
        }

        // ---- 名称相似（L1 疑似同源）：仅视频、可选、只提示 ----
        var videoOption = settings.Get(FileKind.Video);
        if (videoOption.IsEnabled && videoOption.UseNameMatch)
        {
            var groupedPaths = new HashSet<string>(
                groups.SelectMany(g => g.Files).Select(f => f.FullPath),
                StringComparer.OrdinalIgnoreCase);

            var videoFiles = files
                .Where(f => f.Kind == FileKind.Video && !groupedPaths.Contains(f.FullPath))
                .ToList();

            if (videoFiles.Count > 1)
            {
                var threshold = videoOption.NameSimilarityPercent / 100.0;
                var mode = videoOption.NameMode;
                var clusters = await Task.Run(
                    () => NameSimilarityMatcher.FindClusters(videoFiles, mode, threshold), token).ConfigureAwait(false);

                foreach (var cluster in clusters)
                {
                    var ordered = cluster
                        .OrderBy(f => f.FullPath, StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    groups.Add(new DuplicateGroup
                    {
                        Hash = "name:" + ordered[0].FullPath,
                        Files = OrderFiles(ordered),
                        MatchKind = GroupMatchKind.NameSimilar
                    });
                }
            }
        }

        return new DetectResult(
            groups
                .OrderBy(g => g.MatchKind == GroupMatchKind.Exact ? 0 : 1)
                .ThenByDescending(g => g.WasteBytes)
                .ToList(),
            reused,
            computed);
    }

    private static List<FileEntry> OrderFiles(IEnumerable<FileEntry> files)
        => files.OrderByDescending(f => f.Modified).ToList();

    /// <summary>头尾采样哈希：用于在完整哈希前快速排除不可能重复的文件。</summary>
    private static async Task<string?> SampleHashAsync(string path, CancellationToken token)
    {
        try
        {
            await using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                64 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan);

            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var length = stream.Length;

            var headLength = (int)Math.Min(SampleBytes, length);
            if (headLength > 0)
            {
                var head = new byte[headLength];
                await stream.ReadExactlyAsync(head, token).ConfigureAwait(false);
                hash.AppendData(head);
            }

            if (length > SampleBytes)
            {
                stream.Seek(-SampleBytes, SeekOrigin.End);
                var tail = new byte[SampleBytes];
                await stream.ReadExactlyAsync(tail, token).ConfigureAwait(false);
                hash.AppendData(tail);
            }

            return Convert.ToHexString(hash.GetHashAndReset());
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // 文件被占用、权限不足或网络中断：跳过该文件
            return null;
        }
    }

    private static async Task<string?> HashAsync(string path, CancellationToken token)
    {
        try
        {
            await using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                128 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan);

            using var sha = SHA256.Create();
            var hash = await sha.ComputeHashAsync(stream, token).ConfigureAwait(false);
            return Convert.ToHexString(hash);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // 文件被占用、权限不足或网络中断：跳过该文件
            return null;
        }
    }
}
