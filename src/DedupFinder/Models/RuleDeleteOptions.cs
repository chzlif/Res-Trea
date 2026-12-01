using DedupFinder.ViewModels;

namespace DedupFinder.Models;

public enum RuleNameMode
{
    None,
    Exact,
    Contains,
    Wildcard,
    Regex
}

public enum RuleExtMode
{
    None,
    Include,
    Exclude
}

public enum RuleSizeMode
{
    None,
    Greater,
    Less,
    Between
}

/// <summary>规则删除的条件参数。</summary>
public sealed class RuleDeleteOptions : ObservableObject
{
    public static IReadOnlyList<SelectOption> LogicOptions { get; } = new SelectOption[]
    {
        new(0, "全部满足（AND）"),
        new(1, "任一满足（OR）")
    };

    public static IReadOnlyList<SelectOption> NameModeOptions { get; } = new SelectOption[]
    {
        new(RuleNameMode.None, "不限"),
        new(RuleNameMode.Exact, "精确匹配"),
        new(RuleNameMode.Contains, "包含"),
        new(RuleNameMode.Wildcard, "通配符（* ?）"),
        new(RuleNameMode.Regex, "正则表达式")
    };

    public static IReadOnlyList<SelectOption> ExtModeOptions { get; } = new SelectOption[]
    {
        new(RuleExtMode.None, "不限"),
        new(RuleExtMode.Include, "仅这些类型"),
        new(RuleExtMode.Exclude, "排除这些类型")
    };

    public static IReadOnlyList<SelectOption> SizeModeOptions { get; } = new SelectOption[]
    {
        new(RuleSizeMode.None, "不限"),
        new(RuleSizeMode.Greater, "大于"),
        new(RuleSizeMode.Less, "小于"),
        new(RuleSizeMode.Between, "区间")
    };

    public static IReadOnlyList<string> SizeUnits { get; } = new[] { "KB", "MB", "GB" };

    public IReadOnlyList<SelectOption> LogicList => LogicOptions;

    public IReadOnlyList<SelectOption> NameModeList => NameModeOptions;

    public IReadOnlyList<SelectOption> ExtModeList => ExtModeOptions;

    public IReadOnlyList<SelectOption> SizeModeList => SizeModeOptions;

    public IReadOnlyList<string> UnitList => SizeUnits;

    private int _logicIndex;

    /// <summary>0 = 全部满足，1 = 任一满足。</summary>
    public int LogicIndex
    {
        get => _logicIndex;
        set => Set(ref _logicIndex, value);
    }

    private RuleNameMode _nameMode = RuleNameMode.None;

    public RuleNameMode NameMode
    {
        get => _nameMode;
        set => Set(ref _nameMode, value);
    }

    private string _nameText = string.Empty;

    public string NameText
    {
        get => _nameText;
        set => Set(ref _nameText, value);
    }

    private RuleExtMode _extMode = RuleExtMode.None;

    public RuleExtMode ExtMode
    {
        get => _extMode;
        set => Set(ref _extMode, value);
    }

    private string _extText = string.Empty;

    /// <summary>逗号分隔的扩展名列表，例如 jpg,mp4。</summary>
    public string ExtText
    {
        get => _extText;
        set => Set(ref _extText, value);
    }

    private RuleSizeMode _sizeMode = RuleSizeMode.None;

    public RuleSizeMode SizeMode
    {
        get => _sizeMode;
        set => Set(ref _sizeMode, value);
    }

    private double _sizeValue = 10;

    public double SizeValue
    {
        get => _sizeValue;
        set => Set(ref _sizeValue, value);
    }

    private string _sizeUnit = "MB";

    public string SizeUnit
    {
        get => _sizeUnit;
        set => Set(ref _sizeUnit, value);
    }

    private double _sizeMax = 100;

    public double SizeMax
    {
        get => _sizeMax;
        set => Set(ref _sizeMax, value);
    }

    private int _olderThanDays;

    /// <summary>修改时间早于 N 天（0 表示不限）。</summary>
    public int OlderThanDays
    {
        get => _olderThanDays;
        set => Set(ref _olderThanDays, Math.Max(0, value));
    }

    private int _minAgeMinutes;

    /// <summary>最近 N 分钟内修改过的文件跳过，避免误删刚编辑的文件。</summary>
    public int MinAgeMinutes
    {
        get => _minAgeMinutes;
        set => Set(ref _minAgeMinutes, Math.Max(0, value));
    }

    private bool _skipReadOnly = true;

    public bool SkipReadOnly
    {
        get => _skipReadOnly;
        set => Set(ref _skipReadOnly, value);
    }

    private bool _skipHidden = true;

    public bool SkipHidden
    {
        get => _skipHidden;
        set => Set(ref _skipHidden, value);
    }

    private bool _skipSystem = true;

    public bool SkipSystem
    {
        get => _skipSystem;
        set => Set(ref _skipSystem, value);
    }

    private bool _recursive = true;

    public bool Recursive
    {
        get => _recursive;
        set => Set(ref _recursive, value);
    }
}
