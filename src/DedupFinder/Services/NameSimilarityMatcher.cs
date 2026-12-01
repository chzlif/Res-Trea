using System.Text.RegularExpressions;
using DedupFinder.Models;

namespace DedupFinder.Services;

/// <summary>
/// 视频「按名称判重」：支持名称相同 / 名称包含 / 去特殊字符后包含 / 去特殊字符后相似度，
/// 集数或年份冲突的文件强制排除。结果仅用于「疑似同源」提示，禁止删除。
/// </summary>
public static class NameSimilarityMatcher
{
    private static readonly Regex CopySuffix = new(
        @"(?:\s*[-_]?\s*副本(?:\s*\(\d+\))?)|(?:\(\d+\))|(?:_copy)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Brackets = new(@"\[[^\]]*\]|\([^)]*\)", RegexOptions.Compiled);

    private static readonly Regex Noise = new(
        @"\b(1080p|720p|2160p|4k|8k|x264|x265|h264|h265|hevc|avc|aac|ac3|dts|ddp5\.1|ddp|truehd|web-?dl|webrip|bluray|bdrip|hdtv|remux)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly string[] ChineseNoise =
    {
        "中英字幕", "国粤双语", "中字", "双语", "简繁", "内嵌", "外挂", "国语", "粤语", "高清", "超清"
    };

    private static readonly Regex NonWord = new(@"[^\p{L}\p{Nd}]+", RegexOptions.Compiled);

    private static readonly Regex Space = new(@"\s+", RegexOptions.Compiled);

    private static readonly Regex Episode = new(@"s(\d{1,2})[\s._-]*e(\d{1,3})", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Year = new(@"(19|20)\d{2}", RegexOptions.Compiled);

    public static IReadOnlyList<List<FileEntry>> FindClusters(
        IReadOnlyList<FileEntry> files,
        NameMatchMode mode,
        double threshold)
    {
        var items = files
            .Select(f =>
            {
                var raw = System.IO.Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant().Trim();
                return new Item(f, raw, Normalize(f.Name), ExtractEpisode(f.Name), ExtractYear(f.Name));
            })
            .Where(x => x.Raw.Length > 0)
            .ToList();

        var clusters = new List<Cluster>();

        foreach (var item in items)
        {
            Cluster? target = null;

            foreach (var cluster in clusters)
            {
                if (item.Episode is not null && cluster.Episode is not null && item.Episode != cluster.Episode) continue;
                if (item.Year is not null && cluster.Year is not null && item.Year != cluster.Year) continue;
                if (!Matches(item, cluster, mode, threshold)) continue;

                target = cluster;
                break;
            }

            if (target is null)
            {
                clusters.Add(new Cluster(item));
            }
            else
            {
                target.Files.Add(item.File);
            }
        }

        return clusters.Where(c => c.Files.Count > 1).Select(c => c.Files).ToList();
    }

    private static bool Matches(Item item, Cluster cluster, NameMatchMode mode, double threshold)
    {
        switch (mode)
        {
            case NameMatchMode.ExactIgnoreCase:
                return item.Raw == cluster.Raw;

            case NameMatchMode.ContainsIgnoreCase:
                return item.Raw.Contains(cluster.Raw, StringComparison.Ordinal) ||
                       cluster.Raw.Contains(item.Raw, StringComparison.Ordinal);

            case NameMatchMode.NormalizedContains:
                if (item.Key.Length == 0 || cluster.Key.Length == 0) return false;
                return item.Key.Contains(cluster.Key, StringComparison.Ordinal) ||
                       cluster.Key.Contains(item.Key, StringComparison.Ordinal);

            default:
                if (item.Key.Length == 0 || cluster.Key.Length == 0) return false;

                var min = Math.Min(item.Key.Length, cluster.Key.Length);
                var max = Math.Max(item.Key.Length, cluster.Key.Length);
                if (max > min * 2 + 4) return false;   // 长度差过大直接排除，减少无谓计算

                return Similarity(item.Key, cluster.Key) >= threshold;
        }
    }

    private static string Normalize(string fileName)
    {
        var name = System.IO.Path.GetFileNameWithoutExtension(fileName).ToLowerInvariant();

        name = CopySuffix.Replace(name, " ");
        name = Brackets.Replace(name, " ");

        foreach (var word in ChineseNoise)
        {
            name = name.Replace(word, " ", StringComparison.Ordinal);
        }

        name = Noise.Replace(name, " ");
        name = NonWord.Replace(name, " ");
        name = Space.Replace(name, " ").Trim();

        return name;
    }

    private static string? ExtractEpisode(string fileName)
    {
        var match = Episode.Match(fileName);
        return match.Success
            ? $"S{int.Parse(match.Groups[1].Value):D2}E{int.Parse(match.Groups[2].Value):D2}"
            : null;
    }

    private static int? ExtractYear(string fileName)
    {
        var match = Year.Match(fileName);
        return match.Success ? int.Parse(match.Value) : null;
    }

    private static double Similarity(string a, string b)
    {
        if (a == b) return 1;

        var aLength = a.Length >= 2 ? a.Length - 1 : 0;
        var bLength = b.Length >= 2 ? b.Length - 1 : 0;
        if (aLength == 0 || bLength == 0) return 0;

        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < aLength; i++)
        {
            var gram = a.Substring(i, 2);
            counts[gram] = counts.TryGetValue(gram, out var n) ? n + 1 : 1;
        }

        var intersection = 0;
        for (var i = 0; i < bLength; i++)
        {
            var gram = b.Substring(i, 2);
            if (counts.TryGetValue(gram, out var n) && n > 0)
            {
                counts[gram] = n - 1;
                intersection++;
            }
        }

        return 2.0 * intersection / (aLength + bLength);
    }

    private sealed record Item(FileEntry File, string Raw, string Key, string? Episode, int? Year);

    private sealed class Cluster
    {
        public Cluster(Item item)
        {
            Raw = item.Raw;
            Key = item.Key;
            Episode = item.Episode;
            Year = item.Year;
            Files = new List<FileEntry> { item.File };
        }

        public string Raw { get; }

        public string Key { get; }

        public string? Episode { get; }

        public int? Year { get; }

        public List<FileEntry> Files { get; }
    }
}
