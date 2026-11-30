using System.IO;
using System.Text;

namespace DedupFinder.Services;

/// <summary>
/// 基于 TSV 的哈希缓存：文件大小与修改时间都未变化时复用已有哈希，
/// 从而实现增量扫描与断点续扫（扫描中断后重跑无需重算）。
/// </summary>
public sealed class HashCache
{
    private readonly record struct Entry(long Size, long ModifiedTicks, string Hash);

    private readonly Dictionary<string, Entry> _map = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();
    private readonly string _path;
    private int _dirty;

    private HashCache(string path) => _path = path;

    public int Count
    {
        get { lock (_gate) return _map.Count; }
    }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DedupFinder",
        "hashcache.tsv");

    public static HashCache Load(string path)
    {
        var cache = new HashCache(path);
        if (!File.Exists(path)) return cache;

        try
        {
            foreach (var line in File.ReadLines(path))
            {
                var parts = line.Split('\t');
                if (parts.Length != 4) continue;
                if (!long.TryParse(parts[0], out var size)) continue;
                if (!long.TryParse(parts[1], out var ticks)) continue;

                cache._map[parts[3]] = new Entry(size, ticks, parts[2]);
            }
        }
        catch
        {
            // 缓存损坏时直接忽略，按全量扫描处理
        }

        return cache;
    }

    public bool TryGet(string path, long size, DateTime modified, out string hash)
    {
        lock (_gate)
        {
            if (_map.TryGetValue(path, out var entry) &&
                entry.Size == size &&
                entry.ModifiedTicks == modified.Ticks)
            {
                hash = entry.Hash;
                return true;
            }
        }

        hash = string.Empty;
        return false;
    }

    public void Set(string path, long size, DateTime modified, string hash)
    {
        lock (_gate)
        {
            _map[path] = new Entry(size, modified.Ticks, hash);
            _dirty++;
        }
    }

    /// <summary>把缓存落盘；扫描过程中每隔若干条调用一次即可实现断点续扫。</summary>
    public void SaveIfDirty(bool force = false)
    {
        lock (_gate)
        {
            if (!force && _dirty == 0) return;

            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            var temp = _path + ".tmp";
            using (var writer = new StreamWriter(temp, false, Encoding.UTF8))
            {
                foreach (var pair in _map)
                {
                    writer.WriteLine($"{pair.Value.Size}\t{pair.Value.ModifiedTicks}\t{pair.Value.Hash}\t{pair.Key}");
                }
            }

            File.Copy(temp, _path, true);
            File.Delete(temp);
            _dirty = 0;
        }
    }
}
