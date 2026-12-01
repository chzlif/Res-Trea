using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text;
using System.Text.Json;
using DedupFinder.ViewModels;

namespace DedupFinder.Models;

/// <summary>视频「按名称判重」的匹配方式。</summary>
public enum NameMatchMode
{
    /// <summary>名称相同（不区分大小写）。</summary>
    ExactIgnoreCase,

    /// <summary>名称包含（不区分大小写）。</summary>
    ContainsIgnoreCase,

    /// <summary>去除特殊字符后名称包含。</summary>
    NormalizedContains,

    /// <summary>去除特殊字符后按相似度匹配。</summary>
    NormalizedSimilar
}

/// <summary>名称匹配方式的显示项。</summary>
public sealed record NameModeOption(NameMatchMode Mode, string Text);

/// <summary>单个文件类型的判重条件，全部可选。</summary>
public sealed class TypeDedupOptions : ObservableObject
{
    public static IReadOnlyList<NameModeOption> NameModeOptions { get; } = new[]
    {
        new NameModeOption(NameMatchMode.ExactIgnoreCase, "名称相同（不区分大小写）"),
        new NameModeOption(NameMatchMode.ContainsIgnoreCase, "名称包含（不区分大小写）"),
        new NameModeOption(NameMatchMode.NormalizedContains, "去除特殊字符后名称包含"),
        new NameModeOption(NameMatchMode.NormalizedSimilar, "去除特殊字符后相似度匹配")
    };

    public TypeDedupOptions(FileKind kind, string name)
    {
        Kind = kind;
        Name = name;
    }

    public FileKind Kind { get; }

    public string Name { get; }

    public IReadOnlyList<NameModeOption> ModeOptions => NameModeOptions;

    private bool _enabled = true;

    /// <summary>是否参与判重。</summary>
    public bool IsEnabled
    {
        get => _enabled;
        set => Set(ref _enabled, value);
    }

    private int _minSizeKb = 1;

    /// <summary>最小文件大小（KB），小于该值的文件忽略。</summary>
    public int MinSizeKb
    {
        get => _minSizeKb;
        set => Set(ref _minSizeKb, Math.Max(0, value));
    }

    public long MinSizeBytes => (long)_minSizeKb * 1024;

    private bool _useQuickHash = true;

    /// <summary>快速预筛：先比对头尾采样哈希，缩小候选后再做全文件哈希。</summary>
    public bool UseQuickHash
    {
        get => _useQuickHash;
        set => Set(ref _useQuickHash, value);
    }

    private bool _useFullHash = true;

    /// <summary>全文件哈希校验；关闭后仅按大小分组，结果标记「未确认」且禁止删除。</summary>
    public bool UseFullHash
    {
        get => _useFullHash;
        set => Set(ref _useFullHash, value);
    }

    private bool _useNameMatch;

    /// <summary>按名称判重（疑似同源）：仅视频类型支持，结果只提示、禁止删除。</summary>
    public bool UseNameMatch
    {
        get => _useNameMatch;
        set => Set(ref _useNameMatch, value);
    }

    private NameMatchMode _nameMode = NameMatchMode.NormalizedSimilar;

    /// <summary>名称匹配方式。</summary>
    public NameMatchMode NameMode
    {
        get => _nameMode;
        set
        {
            if (Set(ref _nameMode, value))
            {
                OnPropertyChanged(nameof(ShowSimilarityThreshold));
            }
        }
    }

    private int _nameSimilarityPercent = 85;

    /// <summary>名称相似度阈值（百分比），仅相似度匹配方式使用。</summary>
    public int NameSimilarityPercent
    {
        get => _nameSimilarityPercent;
        set => Set(ref _nameSimilarityPercent, Math.Clamp(value, 50, 100));
    }

    /// <summary>是否显示相似度阈值输入框。</summary>
    public bool ShowSimilarityThreshold => _nameMode == NameMatchMode.NormalizedSimilar;

    /// <summary>该类型是否支持「按名称判重」参数（目前仅视频）。</summary>
    public bool SupportsNameMatch => Kind == FileKind.Video;
}

/// <summary>各文件类型的判重参数，持久化到 %LOCALAPPDATA%\DedupFinder\settings.json。</summary>
public sealed class DedupSettings : ObservableObject
{
    public DedupSettings()
    {
        foreach (var type in Types)
        {
            type.PropertyChanged += OnTypeChanged;
        }
    }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DedupFinder",
        "settings.json");

    public ObservableCollection<TypeDedupOptions> Types { get; } = new()
    {
        new TypeDedupOptions(FileKind.Image, "图片"),
        new TypeDedupOptions(FileKind.Video, "视频"),
        new TypeDedupOptions(FileKind.Document, "文档"),
        new TypeDedupOptions(FileKind.Music, "音乐"),
        new TypeDedupOptions(FileKind.Other, "其他")
    };

    /// <summary>当前参数下各类型的判重规则说明，任一参数变化时自动刷新。</summary>
    public string RuleSummary => BuildSummary();

    public TypeDedupOptions Get(FileKind kind)
        => Types.FirstOrDefault(t => t.Kind == kind) ?? Types[^1];

    private void OnTypeChanged(object? sender, PropertyChangedEventArgs e)
        => OnPropertyChanged(nameof(RuleSummary));

    private string BuildSummary()
    {
        var builder = new StringBuilder();

        foreach (var type in Types)
        {
            if (builder.Length > 0) builder.AppendLine();
            builder.Append(Describe(type));
        }

        return builder.ToString();
    }

    private static string Describe(TypeDedupOptions type)
    {
        if (!type.IsEnabled) return $"{type.Name}：不参与判重";

        var sizeHint = type.MinSizeKb > 0 ? $"，小于 {type.MinSizeKb} KB 忽略" : string.Empty;

        string rule;
        if (type.UseFullHash)
        {
            rule = type.UseQuickHash
                ? $"{type.Name}：大小相同 → 头尾采样一致 → SHA-256 一致，才判定重复{sizeHint}"
                : $"{type.Name}：大小相同 → SHA-256 一致，才判定重复{sizeHint}";
        }
        else
        {
            rule = $"{type.Name}：仅按大小分组，未确认（禁止删除）{sizeHint}";
        }

        if (type.SupportsNameMatch)
        {
            if (type.UseNameMatch)
            {
                var mode = type.NameMode switch
                {
                    NameMatchMode.ExactIgnoreCase => "名称相同（不区分大小写）",
                    NameMatchMode.ContainsIgnoreCase => "一方名称包含另一方（不区分大小写）",
                    NameMatchMode.NormalizedContains => "去除特殊字符后一方包含另一方",
                    _ => $"去除特殊字符后相似度 ≥ {type.NameSimilarityPercent}%"
                };
                rule += $"\n    └ 名称判重：{mode} → 疑似同源，仅提示";
            }
            else
            {
                rule += "；名称判重未启用";
            }
        }

        return rule;
    }

    public static DedupSettings Load()
    {
        var settings = new DedupSettings();

        try
        {
            if (!File.Exists(DefaultPath)) return settings;

            var dto = JsonSerializer.Deserialize<SettingsDto>(File.ReadAllText(DefaultPath));
            if (dto?.Types is null) return settings;

            foreach (var item in dto.Types)
            {
                if (!Enum.TryParse<FileKind>(item.Kind, out var kind)) continue;

                var option = settings.Types.FirstOrDefault(t => t.Kind == kind);
                if (option is null) continue;

                option.IsEnabled = item.Enabled;
                option.MinSizeKb = item.MinSizeKb;
                option.UseQuickHash = item.QuickHash;
                option.UseFullHash = item.FullHash;
                if (item.NameMatch.HasValue) option.UseNameMatch = item.NameMatch.Value;
                if (item.NameSimilarity.HasValue) option.NameSimilarityPercent = item.NameSimilarity.Value;
                if (!string.IsNullOrEmpty(item.NameMode) && Enum.TryParse<NameMatchMode>(item.NameMode, out var mode))
                {
                    option.NameMode = mode;
                }
            }
        }
        catch
        {
            // 配置损坏时回退默认值
        }

        return settings;
    }

    public void Save()
    {
        try
        {
            var directory = Path.GetDirectoryName(DefaultPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            var dto = new SettingsDto(Types
                .Select(t => new TypeDto(t.Kind.ToString(), t.IsEnabled, t.MinSizeKb, t.UseQuickHash, t.UseFullHash,
                    t.UseNameMatch, t.NameSimilarityPercent, t.NameMode.ToString()))
                .ToList());

            File.WriteAllText(DefaultPath, JsonSerializer.Serialize(dto, new JsonSerializerOptions
            {
                WriteIndented = true
            }));
        }
        catch
        {
            // 保存失败不影响当前会话
        }
    }

    /// <summary>恢复各类型默认判重条件。</summary>
    public void ResetToDefaults()
    {
        foreach (var option in Types)
        {
            var isOther = option.Kind == FileKind.Other;
            option.IsEnabled = !isOther;
            option.MinSizeKb = 1;
            option.UseQuickHash = option.Kind != FileKind.Document && !isOther;
            option.UseFullHash = true;
            option.UseNameMatch = false;
            option.NameMode = NameMatchMode.NormalizedSimilar;
            option.NameSimilarityPercent = 85;
        }
    }

    private sealed record TypeDto(string Kind, bool Enabled, int MinSizeKb, bool QuickHash, bool FullHash,
        bool? NameMatch, int? NameSimilarity, string? NameMode);

    private sealed record SettingsDto(List<TypeDto>? Types);
}
