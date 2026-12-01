using DedupFinder.ViewModels;

namespace DedupFinder.Models;

public enum RenameCaseMode
{
    Keep,
    Lower,
    Upper,
    Title
}

public enum DatePrefixMode
{
    None,
    Compact,
    Dashed
}

public enum ExtensionCaseMode
{
    Keep,
    Lower,
    Upper
}

public enum RenameSequencePosition
{
    Prefix,
    Suffix
}

public enum ConflictPolicy
{
    Skip,
    AppendSuffix
}

/// <summary>批量重命名参数。</summary>
public sealed class RenameOptions : ObservableObject
{
    public static IReadOnlyList<SelectOption> CaseOptions { get; } = new SelectOption[]
    {
        new(RenameCaseMode.Keep, "保持"),
        new(RenameCaseMode.Lower, "全小写"),
        new(RenameCaseMode.Upper, "全大写"),
        new(RenameCaseMode.Title, "词首大写")
    };

    public static IReadOnlyList<SelectOption> DatePrefixOptions { get; } = new SelectOption[]
    {
        new(DatePrefixMode.None, "不加"),
        new(DatePrefixMode.Compact, "yyyyMMdd"),
        new(DatePrefixMode.Dashed, "yyyy-MM-dd")
    };

    public static IReadOnlyList<SelectOption> ExtensionCaseOptions { get; } = new SelectOption[]
    {
        new(ExtensionCaseMode.Keep, "保持"),
        new(ExtensionCaseMode.Lower, "全小写"),
        new(ExtensionCaseMode.Upper, "全大写")
    };

    public static IReadOnlyList<SelectOption> SequencePositionOptions { get; } = new SelectOption[]
    {
        new(RenameSequencePosition.Prefix, "前缀"),
        new(RenameSequencePosition.Suffix, "后缀")
    };

    public static IReadOnlyList<SelectOption> ConflictOptions { get; } = new SelectOption[]
    {
        new(ConflictPolicy.AppendSuffix, "追加序号（_1、_2）"),
        new(ConflictPolicy.Skip, "跳过")
    };

    public IReadOnlyList<SelectOption> CaseList => CaseOptions;

    public IReadOnlyList<SelectOption> DatePrefixList => DatePrefixOptions;

    public IReadOnlyList<SelectOption> ExtensionCaseList => ExtensionCaseOptions;

    public IReadOnlyList<SelectOption> SequencePositionList => SequencePositionOptions;

    public IReadOnlyList<SelectOption> ConflictList => ConflictOptions;

    private bool _recursive = true;

    public bool Recursive
    {
        get => _recursive;
        set => Set(ref _recursive, value);
    }

    private string _includeExtensions = string.Empty;

    /// <summary>仅处理这些扩展名（逗号分隔，留空表示全部）。</summary>
    public string IncludeExtensions
    {
        get => _includeExtensions;
        set => Set(ref _includeExtensions, value);
    }

    private string _excludePatterns = string.Empty;

    /// <summary>排除的文件名通配符（逗号分隔，例如 *.srt）。</summary>
    public string ExcludePatterns
    {
        get => _excludePatterns;
        set => Set(ref _excludePatterns, value);
    }

    private bool _trimWhitespace = true;

    public bool TrimWhitespace
    {
        get => _trimWhitespace;
        set => Set(ref _trimWhitespace, value);
    }

    private bool _collapseSpaces = true;

    public bool CollapseSpaces
    {
        get => _collapseSpaces;
        set => Set(ref _collapseSpaces, value);
    }

    private bool _spacesToUnderscore;

    public bool SpacesToUnderscore
    {
        get => _spacesToUnderscore;
        set => Set(ref _spacesToUnderscore, value);
    }

    private bool _replaceSpecialChars = true;

    public bool ReplaceSpecialChars
    {
        get => _replaceSpecialChars;
        set => Set(ref _replaceSpecialChars, value);
    }

    private bool _fullWidthToHalfWidth = true;

    public bool FullWidthToHalfWidth
    {
        get => _fullWidthToHalfWidth;
        set => Set(ref _fullWidthToHalfWidth, value);
    }

    private int _maxLength;

    /// <summary>主名最大长度（不含扩展名），0 表示不限制。</summary>
    public int MaxLength
    {
        get => _maxLength;
        set => Set(ref _maxLength, Math.Max(0, value));
    }

    private RenameCaseMode _caseMode = RenameCaseMode.Keep;

    public RenameCaseMode CaseMode
    {
        get => _caseMode;
        set => Set(ref _caseMode, value);
    }

    private DatePrefixMode _datePrefix = DatePrefixMode.None;

    public DatePrefixMode DatePrefix
    {
        get => _datePrefix;
        set => Set(ref _datePrefix, value);
    }

    private bool _sequenceEnabled;

    public bool SequenceEnabled
    {
        get => _sequenceEnabled;
        set => Set(ref _sequenceEnabled, value);
    }

    private int _sequenceWidth = 3;

    public int SequenceWidth
    {
        get => _sequenceWidth;
        set => Set(ref _sequenceWidth, Math.Clamp(value, 1, 9));
    }

    private int _sequenceStart = 1;

    public int SequenceStart
    {
        get => _sequenceStart;
        set => Set(ref _sequenceStart, Math.Max(0, value));
    }

    private RenameSequencePosition _sequencePosition = RenameSequencePosition.Prefix;

    public RenameSequencePosition SequencePosition
    {
        get => _sequencePosition;
        set => Set(ref _sequencePosition, value);
    }

    private ExtensionCaseMode _extensionCase = ExtensionCaseMode.Keep;

    public ExtensionCaseMode ExtensionCase
    {
        get => _extensionCase;
        set => Set(ref _extensionCase, value);
    }

    private ConflictPolicy _conflictPolicy = ConflictPolicy.AppendSuffix;

    public ConflictPolicy ConflictPolicy
    {
        get => _conflictPolicy;
        set => Set(ref _conflictPolicy, value);
    }
}
