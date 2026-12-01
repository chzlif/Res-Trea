using System.IO;
using System.Security.Cryptography;
using DedupFinder.Models;

namespace DedupFinder.Services;

public sealed record DetectResult(IReadOnlyList<DuplicateGroup> Groups, int HashReused, int HashComputed);

/// <summary>
/// L0 完全重复判定：大小分组 → 全文件 SHA-256 → 哈希分组。
/// 文件名不参与判定；支持哈希缓存（增量扫描 / 断点续扫）。
/// </summary>
public static class DuplicateDetector
{
    public static async Task<DetectResult> DetectAsync(
        IReadOnlyList<FileEntry> files,
        int parallelism,
        HashCache? cache,
        IProgress<string>? progress,
        CancellationToken token,
        bool useCache = true)
    {
        var candidates = files
            .GroupBy(f => f.Size)
            .Where(g => g.Count() > 1)
            .SelectMany(g => g)
            .ToList();

        if (candidates.Count == 0)
        {
            return new DetectResult(Array.Empty<DuplicateGroup>(), 0, 0);
        }

        using var gate = new SemaphoreSlim(Math.Max(1, parallelism));
        var hashed = new List<(FileEntry File, string Hash)>(candidates.Count);
        var completed = 0;
        var reused = 0;
        var computed = 0;

        var tasks = candidates.Select(async file =>
        {
            await gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();

                string? hash = null;

                if (useCache && cache is not null && cache.TryGet(file.FullPath, file.Size, file.Modified, out var cached))
                {
                    hash = cached;
                    Interlocked.Increment(ref reused);
                }
                else
                {
                    hash = await HashAsync(file.FullPath, token).ConfigureAwait(false);
                    if (hash is not null)
                    {
                        cache?.Set(file.FullPath, file.Size, file.Modified, hash);
                        Interlocked.Increment(ref computed);
                    }
                }

                if (hash is not null)
                {
                    lock (hashed)
                    {
                        hashed.Add((file, hash));
                    }
                }
            }
            finally
            {
                gate.Release();
                var done = Interlocked.Increment(ref completed);
                progress?.Report($"已比对 {done:N0} / {candidates.Count:N0}");

                // 每 2000 个落盘一次，扫描中断后重跑可复用已有结果
                if (done % 2000 == 0)
                {
                    cache?.SaveIfDirty();
                }
            }
        });

        await Task.WhenAll(tasks).ConfigureAwait(false);
        cache?.SaveIfDirty();

        var groups = hashed
            .GroupBy(x => x.Hash)
            .Where(g => g.Count() > 1)
            .Select(g => new DuplicateGroup
            {
                Hash = g.Key,
                Files = g.Select(x => x.File)
                         .OrderByDescending(f => f.Modified)
                         .ToList()
            })
            .OrderByDescending(g => g.WasteBytes)
            .ToList();

        return new DetectResult(groups, reused, computed);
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
