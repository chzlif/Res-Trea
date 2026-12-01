using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using DedupFinder.Models;

namespace DedupFinder.Services;

/// <summary>批量重命名：按策略生成新名称并执行，冲突不覆盖。</summary>
public static class BatchRenameService
{
    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    private static readonly Regex MultiSpace = new(@"\s+", RegexOptions.Compiled);

    public static IReadOnlyList<PlanItem> BuildPlan(
        IEnumerable<string> roots,
        RenameOptions options,
        CancellationToken token)
    {
        var includeExtensions = ParseList(options.IncludeExtensions)
            .Select(e => e.TrimStart('.'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var excludePatterns = ParseList(options.ExcludePatterns);

        var files = FileScanner.EnumerateAll(roots, options.Recursive, token)
            .Where(f => includeExtensions.Count == 0 ||
                        includeExtensions.Contains(Path.GetExtension(f.Name).TrimStart('.')))
            .Where(f => !excludePatterns.Any(p => IsWildcardMatch(f.Name, p)))
            .OrderBy(f => f.FullPath, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var plan = new List<PlanItem>();
        var usedTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sequence = options.SequenceStart;

        foreach (var file in files)
        {
            token.ThrowIfCancellationRequested();

            var currentSequence = options.SequenceEnabled ? sequence++ : 0;
            var directory = Path.GetDirectoryName(file.FullPath) ?? string.Empty;
            var extension = Path.GetExtension(file.Name);
            var mainName = Path.GetFileNameWithoutExtension(file.Name);

            var renamed = Transform(mainName, file, options, currentSequence);
            if (string.IsNullOrWhiteSpace(renamed))
            {
                plan.Add(Skipped(file, file.FullPath, "跳过：名称为空"));
                continue;
            }

            var newName = renamed + TransformExtension(extension, options.ExtensionCase);
            var target = Path.Combine(directory, newName);

            if (string.Equals(file.Name, newName, StringComparison.Ordinal))
            {
                plan.Add(Skipped(file, target, "跳过：名称未变化"));
                continue;
            }

            if (target.Length > 259)
            {
                plan.Add(Skipped(file, target, "跳过：路径过长"));
                continue;
            }

            var conflict = usedTargets.Contains(target) ||
                           (File.Exists(target) &&
                            !string.Equals(target, file.FullPath, StringComparison.OrdinalIgnoreCase));

            if (conflict)
            {
                if (options.ConflictPolicy == ConflictPolicy.Skip)
                {
                    plan.Add(Skipped(file, target, "跳过：目标已存在"));
                    continue;
                }

                var unique = BuildUniqueTarget(directory, renamed, Path.GetExtension(newName), usedTargets);
                if (unique is null)
                {
                    plan.Add(Skipped(file, file.FullPath, "跳过：无法生成唯一名称"));
                    continue;
                }

                target = unique;
            }

            usedTargets.Add(target);

            plan.Add(new PlanItem
            {
                SourcePath = file.FullPath,
                TargetPath = target,
                Size = file.Size,
                SizeText = SizeFormatter.Format(file.Size),
                Kind = FileKindClassifier.ToDisplayName(file.Kind)
            });
        }

        return plan;
    }

    /// <summary>执行重命名；仅处理状态为「待执行」的条目。</summary>
    public static int Execute(
        IReadOnlyList<PlanItem> items,
        IProgress<string>? progress,
        CancellationToken token)
    {
        var succeeded = 0;
        var index = 0;

        foreach (var item in items)
        {
            token.ThrowIfCancellationRequested();
            var done = ++index;
            progress?.Report($"已处理 {done:N0} / {items.Count:N0}");

            if (item.Status != "待执行") continue;

            try
            {
                var source = item.SourcePath;
                var target = item.TargetPath;

                if (!File.Exists(source))
                {
                    item.Status = "跳过：源文件不存在";
                    continue;
                }

                var caseOnly = string.Equals(source, target, StringComparison.OrdinalIgnoreCase) &&
                               !string.Equals(source, target, StringComparison.Ordinal);

                if (caseOnly)
                {
                    // 仅大小写变化：先改到临时名，再改到目标名
                    var temp = target + ".renaming_tmp";
                    File.Move(source, temp);
                    File.Move(temp, target);
                }
                else
                {
                    if (File.Exists(target))
                    {
                        item.Status = "跳过：目标已存在";
                        continue;
                    }

                    File.Move(source, target);
                }

                item.Status = "已重命名";
                succeeded++;
            }
            catch (Exception ex)
            {
                item.Status = "失败：" + ex.Message;
            }
        }

        return succeeded;
    }

    private static string Transform(string name, FileEntry file, RenameOptions options, int sequence)
    {
        var result = name;

        if (options.FullWidthToHalfWidth) result = ToHalfWidth(result);

        if (options.ReplaceSpecialChars)
        {
            var builder = new StringBuilder(result.Length);
            foreach (var ch in result)
            {
                builder.Append(IsAllowedNameChar(ch) ? ch : '_');
            }

            result = builder.ToString();
        }

        if (options.TrimWhitespace) result = result.Trim();
        if (options.CollapseSpaces) result = MultiSpace.Replace(result, " ");
        if (options.SpacesToUnderscore) result = result.Replace(' ', '_');

        if (options.MaxLength > 0 && result.Length > options.MaxLength)
        {
            result = result[..options.MaxLength];
        }

        result = options.CaseMode switch
        {
            RenameCaseMode.Lower => result.ToLowerInvariant(),
            RenameCaseMode.Upper => result.ToUpperInvariant(),
            RenameCaseMode.Title => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(result.ToLowerInvariant()),
            _ => result
        };

        if (options.DatePrefix != DatePrefixMode.None)
        {
            var prefix = file.Modified.ToString(options.DatePrefix == DatePrefixMode.Compact ? "yyyyMMdd" : "yyyy-MM-dd");
            result = prefix + "_" + result;
        }

        if (options.SequenceEnabled)
        {
            var number = sequence.ToString().PadLeft(options.SequenceWidth, '0');
            result = options.SequencePosition == RenameSequencePosition.Prefix
                ? number + "_" + result
                : result + "_" + number;
        }

        result = result.TrimEnd('.', ' ');

        if (ReservedNames.Contains(result)) result = "_" + result;

        return result;
    }

    private static string TransformExtension(string extension, ExtensionCaseMode mode)
    {
        if (string.IsNullOrEmpty(extension)) return extension;

        return mode switch
        {
            ExtensionCaseMode.Lower => extension.ToLowerInvariant(),
            ExtensionCaseMode.Upper => extension.ToUpperInvariant(),
            _ => extension
        };
    }

    private static string ToHalfWidth(string text)
    {
        var chars = text.ToCharArray();

        for (var i = 0; i < chars.Length; i++)
        {
            var ch = chars[i];
            if (ch >= 0xFF01 && ch <= 0xFF5E) chars[i] = (char)(ch - 0xFEE0);
            else if (ch == 0x3000) chars[i] = ' ';
        }

        return new string(chars);
    }

    private static bool IsAllowedNameChar(char ch)
        => char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' || ch == ' ' || ch == '.';

    private static string? BuildUniqueTarget(
        string directory,
        string mainName,
        string extension,
        HashSet<string> usedTargets)
    {
        for (var i = 1; i <= 999; i++)
        {
            var candidate = Path.Combine(directory, $"{mainName}_{i}{extension}");
            if (!usedTargets.Contains(candidate) && !File.Exists(candidate)) return candidate;
        }

        return null;
    }

    private static PlanItem Skipped(FileEntry file, string target, string reason) => new()
    {
        SourcePath = file.FullPath,
        TargetPath = target,
        Size = file.Size,
        SizeText = SizeFormatter.Format(file.Size),
        Kind = FileKindClassifier.ToDisplayName(file.Kind),
        Status = reason
    };

    private static List<string> ParseList(string text)
        => text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
               .Select(s => s.Trim())
               .Where(s => s.Length > 0)
               .ToList();

    private static bool IsWildcardMatch(string name, string pattern)
    {
        var regex = "^" + Regex.Escape(pattern).Replace(@"\*", ".*").Replace(@"\?", ".") + "$";
        return Regex.IsMatch(name, regex, RegexOptions.IgnoreCase);
    }
}
