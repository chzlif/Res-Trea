using DedupFinder.ViewModels;

namespace DedupFinder.Models;

/// <summary>空文件夹清理参数。</summary>
public sealed class EmptyFolderOptions : ObservableObject
{
    private bool _ignoreThumbsDb = true;

    public bool IgnoreThumbsDb
    {
        get => _ignoreThumbsDb;
        set => Set(ref _ignoreThumbsDb, value);
    }

    private bool _ignoreDesktopIni = true;

    public bool IgnoreDesktopIni
    {
        get => _ignoreDesktopIni;
        set => Set(ref _ignoreDesktopIni, value);
    }

    private bool _ignoreHidden = true;

    public bool IgnoreHidden
    {
        get => _ignoreHidden;
        set => Set(ref _ignoreHidden, value);
    }

    private bool _ignoreSystem = true;

    public bool IgnoreSystem
    {
        get => _ignoreSystem;
        set => Set(ref _ignoreSystem, value);
    }

    private int _minDepth = 1;

    /// <summary>只处理深度大于该值的目录（1 表示保护扫描根的直接子目录）。</summary>
    public int MinDepth
    {
        get => _minDepth;
        set => Set(ref _minDepth, Math.Max(0, value));
    }
}
