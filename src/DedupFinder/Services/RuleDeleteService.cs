using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using DedupFinder.Models;

namespace DedupFinder.Services;

/// <summary>按规则匹配文件并生成删除计划（统一移入回收站）。</summary>
public static class RuleDeleteService
{
    public static IReadOnlyList<PlanItem> BuildPlan(
        IEnumerable<string> roots,
        RuleDeleteOptions options,
        CancellationToken token)
    {
        var predicates = BuildPredicates(options);
        if (predicates.Count == 0) return Array.Empty<PlanItem>();

        var matchAll = options.LogicIndex == 0;
        var plan = new List<PlanItem>();

        foreach (var file in FileScanner.EnumerateAll(roots, options.Recursive, token))
        {
            token.ThrowIfCancellationRequested();

            var matched = matchAll
                ? predicates.All(p => p(file))
                : predicates.Any(p => p(file));

            if (!matched) continue;
            if (!PassesProtection(file, options)) continue;

            plan.Add(new PlanItem
            {
                SourcePath = file.FullPath,
                TargetPath = "回收站",
                Size = file.Size,
                SizeText = SizeFormatter.Format(file.Size),
                Kind = FileKindClassifier.ToDisplayName(file.Kind)
            });
        }

        return plan;
    }

    private static List<Func<FileEntry, bool>> BuildPredicates(RuleDeleteOptions options)
    {
        var predicates = new List<Func<FileEntry, bool>>();

        // 文件名
        if (options.NameMode != RuleNameMode.None && !string.IsNullOrWhiteSpace(options.NameText))
        {
            var text = options.NameText.Trim();
            switch (options.NameMode)
            {
                case RuleNameMode.Exact:
                    predicates.Add(f => string.Equals(f.Name, text, StringComparison.OrdinalIgnoreCase));
                    break;

                case RuleNameMode.Contains:
                    predicates.Add(f => f.Name.Contains(text, StringComparison.OrdinalIgnoreCase));
                    break;

                case RuleNameMode.Wildcard:
                    var wildcard = WildcardToRegex(text);
                    predicates.Add(f => wildcard.IsMatch(f.Name));
                    break;

                case RuleNameMode.Regex:
                    try
                    {
                        var regex = new Regex(text, RegexOptions.IgnoreCase | RegexOptions.Compiled);
                        predicates.Add(f => regex.IsMatch(f.Name));
                    }
                    catch
                    {
                        // 正则非法时不加入该条件
                    }
                    break;
            }
        }

        // 扩展名
        var extensions = ParseExtensions(options.ExtText);
        if (options.ExtMode == RuleExtMode.Include && extensions.Count > 0)
        {
            predicates.Add(f => extensions.Contains(GetExtension(f.Name)));
        }
        else if (options.ExtMode == RuleExtMode.Exclude && extensions.Count > 0)
        {
            predicates.Add(f => !extensions.Contains(GetExtension(f.Name)));
        }

        // 大小
        if (options.SizeMode != RuleSizeMode.None)
        {
            var factor = UnitFactor(options.SizeUnit);
            var first = (long)(options.SizeValue * factor);
            var second = (long)(options.SizeMax * factor);
            var min = Math.Min(first, second);
            var max = Math.Max(first, second);

            predicates.Add(options.SizeMode switch
            {
                RuleSizeMode.Greater => f => f.Size > first,
                RuleSizeMode.Less => f => f.Size < first,
                _ => f => f.Size >= min && f.Size <= max
            });
        }

        // 修改时间
        if (options.OlderThanDays > 0)
        {
            var cutoff = DateTime.Now.AddDays(-options.OlderThanDays);
            predicates.Add(f => f.Modified < cutoff);
        }

        return predicates;
    }

    private static bool PassesProtection(FileEntry file, RuleDeleteOptions options)
    {
        if (options.MinAgeMinutes > 0 &&
            (DateTime.Now - file.Modified).TotalMinutes < options.MinAgeMinutes)
        {
            return false;
        }

        FileAttributes attributes;
        try
        {
            attributes = File.GetAttributes(file.FullPath);
        }
        catch
        {
            return false;
        }

        if (options.SkipReadOnly && attributes.HasFlag(FileAttributes.ReadOnly)) return false;
        if (options.SkipHidden && attributes.HasFlag(FileAttributes.Hidden)) return false;
        if (options.SkipSystem && attributes.HasFlag(FileAttributes.System)) return false;

        return true;
    }

    private static HashSet<string> ParseExtensions(string text)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var part in text.Split(new[] { ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
        {
            set.Add(part.TrimStart('.').Trim());
        }

        return set;
    }

    private static string GetExtension(string name)
        => Path.GetExtension(name).TrimStart('.');

    private static long UnitFactor(string unit) => unit switch
    {
        "GB" => 1024L * 1024 * 1024,
        "MB" => 1024L * 1024,
        _ => 1024L
    };

    private static Regex WildcardToRegex(string pattern)
    {
        var builder = new StringBuilder("^");

        foreach (var ch in pattern)
        {
            builder.Append(ch switch
            {
                '*' => ".*",
                '?' => ".",
                _ => Regex.Escape(ch.ToString())
            });
        }

        builder.Append('$');
        return new Regex(builder.ToString(), RegexOptions.IgnoreCase | RegexOptions.Compiled);
    }
}
