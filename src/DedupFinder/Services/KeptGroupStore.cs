using System.IO;

namespace DedupFinder.Services;

/// <summary>
/// 持久化「已保留」的重复组（按内容哈希），下次扫描仍保持保留状态。
/// </summary>
public static class KeptGroupStore
{
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DedupFinder",
        "kept-groups.txt");

    public static HashSet<string> Load()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            if (!File.Exists(DefaultPath)) return set;

            foreach (var line in File.ReadLines(DefaultPath))
            {
                var value = line.Trim();
                if (value.Length > 0) set.Add(value);
            }
        }
        catch
        {
            // 读取失败按无保留处理
        }

        return set;
    }

    public static void Save(IEnumerable<string> hashes)
    {
        try
        {
            var directory = Path.GetDirectoryName(DefaultPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            File.WriteAllLines(DefaultPath, hashes);
        }
        catch
        {
            // 保存失败不影响当前会话
        }
    }
}
