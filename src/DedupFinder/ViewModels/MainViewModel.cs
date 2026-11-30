using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using DedupFinder.Models;
using DedupFinder.Services;
using DedupFinder.Views;
using Microsoft.Win32;

namespace DedupFinder.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly List<DuplicateGroup> _groups = new();
    private CancellationTokenSource? _cts;
    private IReadOnlyList<ResultRow> _rows = Array.Empty<ResultRow>();
    private bool _isBusy;

    public MainViewModel()
    {
        StartCommand = new RelayCommand(ScanAsync, () => !_isBusy);
        CancelCommand = new RelayCommand(() => _cts?.Cancel(), () => _isBusy);
        QuarantineCommand = new RelayCommand(QuarantineAsync, () => !_isBusy && _groups.Count > 0);
        OpenQuarantineCommand = new RelayCommand(OpenQuarantine);
        AddRootsCommand = new RelayCommand(AddRoots);
        RemoveRootCommand = new RelayCommand<string>(RemoveRoot);
    }

    public RelayCommand AddRootsCommand { get; }

    public RelayCommand<string> RemoveRootCommand { get; }

    /// <summary>扫描目录，支持多选添加。</summary>
    public ObservableCollection<string> Roots { get; } = new();

    public RelayCommand StartCommand { get; }

    public RelayCommand CancelCommand { get; }

    public RelayCommand QuarantineCommand { get; }

    public RelayCommand OpenQuarantineCommand { get; }

    public IReadOnlyList<string> KindFilters { get; } = new[] { "全部", "图片", "视频", "文档", "音乐", "其他" };

    private string _filter = "全部";
    public string Filter
    {
        get => _filter;
        set
        {
            if (Set(ref _filter, value)) RebuildRows();
        }
    }

    private string _status = "就绪";
    public string Status
    {
        get => _status;
        set => Set(ref _status, value);
    }

    private string _summary = "尚未扫描";
    public string Summary
    {
        get => _summary;
        set => Set(ref _summary, value);
    }

    /// <summary>整体替换而不是逐条 Add，10 万行必须这样做。</summary>
    public IReadOnlyList<ResultRow> Rows
    {
        get => _rows;
        private set
        {
            _rows = value;
            OnPropertyChanged();
        }
    }

    private async Task ScanAsync()
    {
        _cts = new CancellationTokenSource();
        _isBusy = true;
        CommandManager.InvalidateRequerySuggested();

        try
        {
            var token = _cts.Token;
            var roots = Roots.ToArray();
            if (roots.Length == 0)
            {
                Status = "请先添加扫描目录";
                return;
            }

            Status = "正在枚举文件…";
            var files = await Task.Run(() => FileScanner.Enumerate(roots, 1024, token).ToList(), token);

            var cache = HashCache.Load(HashCache.DefaultPath);

            Status = $"已收集 {files.Count:N0} 个文件，正在计算哈希…";
            var progress = new Progress<string>(text => Status = text);
            var result = await DuplicateDetector.DetectAsync(files, Environment.ProcessorCount, cache, progress, token);

            cache.SaveIfDirty(true);

            _groups.Clear();
            _groups.AddRange(result.Groups);
            RebuildRows();

            var waste = result.Groups.Sum(g => g.WasteBytes);
            Summary = $"重复组 {result.Groups.Count:N0} · 可释放 {SizeFormatter.Format(waste)} · " +
                      $"文件 {files.Count:N0} · 缓存复用 {result.HashReused:N0} · 新算 {result.HashComputed:N0}";
            Status = "完成";
        }
        catch (OperationCanceledException)
        {
            Status = "已取消（已计算的哈希已写入缓存，下次扫描可续算）";
        }
        catch (Exception ex)
        {
            Status = "失败：" + ex.Message;
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            _isBusy = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>统一预览确认：先展示全部待操作内容，确认后才移入隔离区。</summary>
    private async Task QuarantineAsync()
    {
        var visible = VisibleGroups().ToList();
        if (visible.Count == 0)
        {
            Status = "没有可处理的重复组";
            return;
        }

        var scanRoot = Roots.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(scanRoot) || !Directory.Exists(scanRoot))
        {
            Status = "扫描根不可用，无法创建隔离区";
            return;
        }

        var batchRoot = QuarantineService.CreateBatchRoot(scanRoot);
        var items = QuarantineService.BuildPlan(visible, batchRoot);
        if (items.Count == 0)
        {
            Status = "当前筛选结果中没有需要移出的文件";
            return;
        }

        var totalBytes = items.Sum(i => i.Size);
        var subtitle = $"{items.Count:N0} 个文件 · 合计 {SizeFormatter.Format(totalBytes)} · 隔离区 {batchRoot}";

        var preview = new PreviewViewModel(
            "移入隔离区 — 预览确认",
            subtitle,
            items,
            async (progress, token) =>
            {
                var (ok, fail) = await QuarantineService.ExecuteAsync(items, batchRoot, progress, token);
                return $"完成：成功 {ok:N0}，失败 {fail:N0}。已生成 undo.json，可还原。";
            });

        var window = new PreviewWindow(preview) { Owner = Application.Current.MainWindow };
        window.ShowDialog();

        if (!preview.Executed) return;

        var moved = new HashSet<string>(
            items.Where(i => i.Status == "已移出").Select(i => i.SourcePath),
            StringComparer.OrdinalIgnoreCase);

        var remaining = _groups
            .Select(g => new DuplicateGroup
            {
                Hash = g.Hash,
                Files = g.Files.Where(f => !moved.Contains(f.FullPath)).ToList()
            })
            .Where(g => g.Files.Count > 1)
            .ToList();

        _groups.Clear();
        _groups.AddRange(remaining);
        RebuildRows();

        Summary = $"重复组 {remaining.Count:N0} · 可释放 {SizeFormatter.Format(remaining.Sum(g => g.WasteBytes))} · 已移出 {moved.Count:N0} 个文件";
        Status = $"已移出 {moved.Count:N0} 个文件到 {batchRoot}";
    }

    private IEnumerable<DuplicateGroup> VisibleGroups()
        => Filter == "全部"
            ? _groups
            : _groups.Where(g => FileKindClassifier.ToDisplayName(g.Files[0].Kind) == Filter);

    private void RebuildRows()
    {
        var rows = new List<ResultRow>();
        var groupIndex = 0;

        foreach (var group in VisibleGroups())
        {
            groupIndex++;
            var band = (groupIndex - 1) % 2;

            rows.Add(new ResultRow
            {
                IsGroupHeader = true,
                GroupId = groupIndex,
                ColorIndex = band,
                HeaderText = $"组 #{groupIndex} · {group.Files.Count} 个副本 · 可释放 {SizeFormatter.Format(group.WasteBytes)}"
            });

            for (var i = 0; i < group.Files.Count; i++)
            {
                var file = group.Files[i];
                rows.Add(new ResultRow
                {
                    GroupId = groupIndex,
                    Index = i + 1,
                    ColorIndex = band,
                    Name = file.Name,
                    Path = file.FullPath,
                    SizeText = SizeFormatter.Format(file.Size),
                    ModifiedText = file.Modified.ToString("yyyy-MM-dd HH:mm"),
                    ActionText = i == 0 ? "保留" : "移出"
                });
            }
        }

        Rows = rows;
    }

    private void OpenQuarantine()
    {
        var root = Roots.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            Status = "扫描根不可用，无法打开隔离区";
            return;
        }

        var path = Path.Combine(root, "_DuplicatesQuarantine");
        Directory.CreateDirectory(path);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", path)
        {
            UseShellExecute = true
        });
    }

    private void AddRoots()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "选择扫描目录（可按住 Ctrl 多选）",
            Multiselect = true
        };

        if (dialog.ShowDialog() != true) return;

        foreach (var folder in dialog.FolderNames)
        {
            if (!Roots.Any(r => string.Equals(r, folder, StringComparison.OrdinalIgnoreCase)))
            {
                Roots.Add(folder);
            }
        }

        Status = $"已选择 {Roots.Count} 个扫描目录";
        CommandManager.InvalidateRequerySuggested();
    }

    private void RemoveRoot(string root)
    {
        if (string.IsNullOrEmpty(root)) return;

        Roots.Remove(root);
        Status = Roots.Count == 0 ? "请先添加扫描目录" : $"已选择 {Roots.Count} 个扫描目录";
    }
}
