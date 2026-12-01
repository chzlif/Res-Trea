using DedupFinder.ViewModels;

namespace DedupFinder.Models;

/// <summary>预览计划中的一个待执行条目。</summary>
public sealed class PlanItem : ObservableObject
{
    public required string SourcePath { get; init; }

    public required string TargetPath { get; init; }

    public required long Size { get; init; }

    public required string SizeText { get; init; }

    public required string Kind { get; init; }

    private bool _isChecked = true;
    public bool IsChecked
    {
        get => _isChecked;
        set => Set(ref _isChecked, value);
    }

    private string _status = "待执行";
    public string Status
    {
        get => _status;
        set => Set(ref _status, value);
    }
}
