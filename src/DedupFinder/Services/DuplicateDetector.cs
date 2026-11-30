using System.IO;
using System.Security.Cryptography;
using DedupFinder.Models;

namespace DedupFinder.Services;

/// <summary>
/// L0 完全重复判定：大小分组 → 全文件 SHA-256 → 哈希分组。
/// 文件名为空不参与判定。
/// </summary>
public static class DuplicateDetector
{
    public static async Task<IReadOnlyList<DuplicateGroup>> DetectAsync(
        IReadOnlyList<FileEntry> files,
        int parallelism,
        IProgress<int>? progress,
        CancellationToken token)
    {
        var candidates = files
            .GroupBy(f => f.Size)
            .Where(g => g.Count() > 1)
            .SelectMany(g => g)
            .ToList();

        if (candidates.Count == 0)
        {
            return Array.Empty<DuplicateGroup>();
        }

        using var gate = new SemaphoreSlim(Math.Max(1, parallelism));
        var hashed = new List<(FileEntry File, string Hash)>(candidates.Count);
        var completed = 0;

        var tasks = candidates.Select(async file =>
        {
            await gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();

                var hash = await HashAsync(file.FullPath, token).ConfigureAwait(false);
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
                progress?.Report(Interlocked.Increment(ref completed));
            }
        });

        await Task.WhenAll(tasks).ConfigureAwait(false);

        return hashed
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
