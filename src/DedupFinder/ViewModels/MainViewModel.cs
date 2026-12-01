using System.Collections.ObjectModel;
using System.Diagnostics;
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
    private const int PageSize = 300;

    private readonly List<DuplicateGroup> _groups = new();
    private readonly HashSet<string> _uniqueGroups = new(StringComparer.OrdinalIgnoreCase);
    private List<ResultRow> _allRows = new();
    private int _loaded;
    private CancellationTokenSource? _cts;
    private IReadOnlyList<ResultRow> _rows = Array.Empty<ResultRow>();
    private bool _isBusy;

    public MainViewModel()
    {
        StartCommand = new RelayCommand(ScanAsync, () => !_isBusy);
        CancelCommand = new RelayCommand(() => _cts?.Cancel(), () => _isBusy);
        AddRootsCommand = new RelayCommand(AddRoots);
        RemoveRootCommand = new RelayCommand<string>(RemoveRoot);
        SelectAllCommand = new RelayCommand(() => SetAllChecked(true));
        SelectNoneCommand = new RelayCommand(() => SetAllChecked(false));
        QuarantineCommand = new RelayCommand(QuarantineAsync, () => !_isBusy && _allRows.Count > 0);
        OpenQuarantineCommand = new RelayCommand(OpenQuarantine);
        RestoreQuarantineCommand = new RelayCommand(RestoreQuarantineAsync);
        PurgeQuarantineCommand = new RelayCommand(PurgeQuarantine);
        MarkUniqueCommand = new RelayCommand<ResultRow>(MarkUnique);
        OpenLocationCommand = new RelayCommand<ResultRow>(OpenLocation);
        DeleteFileCommand = new RelayCommand<ResultRow>(DeleteFileAsync);
    }

    public RelayCommand StartCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand AddRootsCommand { get; }
    public RelayCommand<string> RemoveRootCommand { get; }
    public RelayCommand SelectAllCommand { get; }
    public RelayCommand SelectNoneCommand { get; }
    public RelayCommand QuarantineCommand { get; }
    public RelayCommand OpenQuarantineCommand { get; }
    public RelayCommand RestoreQuarantineCommand { get; }
    public RelayCommand PurgeQuarantineCommand { get; }
    public RelayCommand<ResultRow> MarkUniqueCommand { get; }
    public RelayCommand<ResultRow> OpenLocationCommand { get; }
    public RelayCommand<ResultRow> DeleteFileCommand { get; }

    /// <summary>扫描目录，支持多选添加且自动处理包含关系。</summary>
    public ObservableCollection<string> Roots { get; } = new();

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

    private string _pageInfo = string.Empty;
    public string PageInfo
    {
        get => _pageInfo;
        set => Set(ref _pageInfo, value);
    }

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
            _uniqueGroups.Clear();
            RebuildRows();

            Summary = $"重复组 {result.Groups.Count:N0} · 可释放 {SizeFormatter.Format(result.Groups.Sum(g => g.WasteBytes))} · " +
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

    /// <summary>滚动到底部时由视图调用，追加下一页。</summary>
    public void LoadMore()
    {
        if (_loaded >= _allRows.Count) return;

        _loaded = Math.Min(_loaded + PageSize, _allRows.Count);
        ApplyPage();
    }

    private void ApplyPage()
    {
        Rows = _allRows.Take(_loaded).ToList();
        PageInfo = _allRows.Count == 0
            ? string.Empty
            : $"已显示 {Math.Min(_loaded, _allRows.Count):N0} / {_allRows.Count:N0} 行（滚动到底部继续加载）";
    }

    private void RebuildRows()
    {
        var rows = new List<ResultRow>();
        var groupIndex = 0;

        foreach (var group in VisibleGroups())
        {
            groupIndex++;
            var unique = _uniqueGroups.Contains(group.Hash);
            var band = (groupIndex - 1) % 2;

            rows.Add(new ResultRow
            {
                IsGroupHeader = true,
                GroupId = groupIndex,
                ColorIndex = band,
                IsUnique = unique,
                HeaderText = HeaderFor(groupIndex, group, unique)
            });

            for (var i = 0; i < group.Files.Count; i++)
            {
                var file = group.Files[i];
                var row = new ResultRow
                {
                    GroupId = groupIndex,
                    Index = i + 1,
                    ColorIndex = band,
                    Kind = file.Kind,
                    Size = file.Size,
                    IsKeepRow = i == 0,
                    IsUnique = unique,
                    Name = file.Name,
                    Path = file.FullPath,
                    SizeText = SizeFormatter.Format(file.Size),
                    ModifiedText = file.Modified.ToString("yyyy-MM-dd HH:mm")
                };

                row.IsChecked = !unique && i > 0;
                rows.Add(row);
            }
        }

        _allRows = rows;
        _loaded = Math.Min(PageSize, rows.Count);
        ApplyPage();
    }

    private static string HeaderFor(int index, DuplicateGroup group, bool unique)
        => unique
            ? $"组 #{index} · 已标记不重复 · 处置：全部保留"
            : $"组 #{index} · {group.Files.Count} 个副本 · 可释放 {SizeFormatter.Format(group.WasteBytes)}";

    private void SetAllChecked(bool value)
    {
        foreach (var row in _allRows)
        {
            if (row.CanToggle) row.IsChecked = value;
        }
    }

    private void MarkUnique(ResultRow row)
    {
        if (row is null || row.IsGroupHeader) return;

        var group = VisibleGroups().ElementAtOrDefault(row.GroupId - 1);
        if (group is null) return;

        var mark = !_uniqueGroups.Contains(group.Hash);
        if (mark) _uniqueGroups.Add(group.Hash);
        else _uniqueGroups.Remove(group.Hash);

        foreach (var item in _allRows.Where(r => r.GroupId == row.GroupId))
        {
            item.IsUnique = mark;

            if (item.IsGroupHeader)
            {
                item.HeaderText = HeaderFor(row.GroupId, group, mark);
                continue;
            }

            item.IsChecked = mark ? false : item.Index > 1;
        }

        Status = mark ? $"组 #{row.GroupId} 已标记为不重复，处置全部保留" : $"组 #{row.GroupId} 已取消不重复标记";
    }

    private void OpenLocation(ResultRow row)
    {
        if (row is null || row.IsGroupHeader) return;

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{row.Path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Status = "打开位置失败：" + ex.Message;
        }
    }

    /// <summary>页面上的删除按当前安全策略执行：移入隔离区，可在隔离区恢复。</summary>
    private async Task DeleteFileAsync(ResultRow row)
    {
        if (row is null || row.IsGroupHeader) return;

        var answer = MessageBox.Show(
            $"将下列文件移入隔离区（可恢复）：\n\n{row.Path}",
            "删除确认",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning);

        if (answer != MessageBoxResult.OK) return;

        var scanRoot = Roots.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(scanRoot) || !Directory.Exists(scanRoot))
        {
            Status = "扫描根不可用，无法删除";
            return;
        }

        var batchRoot = QuarantineService.CreateBatchRoot(scanRoot);
        var item = QuarantineService.BuildItem(row.Path, row.Size, row.Kind, batchRoot);
        var (ok, fail) = await QuarantineService.ExecuteAsync(new[] { item }, batchRoot, null, CancellationToken.None);

        if (ok > 0)
        {
            RemoveFilesFromGroups(new[] { row.Path });
            Status = $"已移入隔离区：{row.Name}";
        }
        else
        {
            Status = fail > 0 ? "删除失败：" + item.Status : "未处理";
        }
    }

    private async Task QuarantineAsync()
    {
        var checkedRows = _allRows
            .Where(r => !r.IsGroupHeader && r.IsChecked && !r.IsUnique)
            .ToList();

        if (checkedRows.Count == 0)
        {
            Status = "当前没有勾选需要移出的文件";
            return;
        }

        var scanRoot = Roots.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(scanRoot) || !Directory.Exists(scanRoot))
        {
            Status = "扫描根不可用，无法创建隔离区";
            return;
        }

        var batchRoot = QuarantineService.CreateBatchRoot(scanRoot);
        var items = checkedRows
            .Select(r => QuarantineService.BuildItem(r.Path, r.Size, r.Kind, batchRoot))
            .ToList();

        var subtitle = $"{items.Count:N0} 个文件 · 合计 {SizeFormatter.Format(items.Sum(i => i.Size))} · 隔离区 {batchRoot}";

        var preview = new PreviewViewModel(
            "移入隔离区 — 预览确认",
            subtitle,
            items,
            async (selected, progress, token) =>
            {
                var (ok, fail) = await QuarantineService.ExecuteAsync(selected, batchRoot, progress, token);
                return $"完成：成功 {ok:N0}，失败 {fail:N0}。已生成 undo.json，可从隔离区恢复。";
            });

        var window = new PreviewWindow(preview) { Owner = Application.Current.MainWindow };
        window.ShowDialog();

        if (!preview.Executed) return;

        var moved = preview.Items.Where(i => i.Status == "已移出").Select(i => i.SourcePath).ToList();
        RemoveFilesFromGroups(moved);

        Status = $"已移出 {moved.Count:N0} 个文件到 {batchRoot}";
    }

    private void RemoveFilesFromGroups(IEnumerable<string> paths)
    {
        var removed = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);
        if (removed.Count == 0) return;

        var remaining = _groups
            .Select(g => new DuplicateGroup
            {
                Hash = g.Hash,
                Files = g.Files.Where(f => !removed.Contains(f.FullPath)).ToList()
            })
            .Where(g => g.Files.Count > 1)
            .ToList();

        _groups.Clear();
        _groups.AddRange(remaining);

        Summary = $"重复组 {remaining.Count:N0} · 可释放 {SizeFormatter.Format(remaining.Sum(g => g.WasteBytes))} · 已移出 {removed.Count:N0} 个文件";
        RebuildRows();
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
        Process.Start(new ProcessStartInfo("explorer.exe", path) { UseShellExecute = true });
    }

    private async Task RestoreQuarantineAsync()
    {
        var root = Roots.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            Status = "扫描根不可用，无法恢复隔离区";
            return;
        }

        var batches = QuarantineService.GetBatches(root);
        if (batches.Count == 0)
        {
            Status = "隔离区为空，没有可恢复的批次";
            return;
        }

        var latest = batches[0];
        var answer = MessageBox.Show(
            $"将恢复最近一个批次：\n{latest.Name}（{latest.FileCount:N0} 个文件）\n\n是否继续？",
            "恢复隔离区",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question);

        if (answer != MessageBoxResult.OK) return;

        Status = "正在恢复…";
        var count = await QuarantineService.RestoreLatestAsync(root, new Progress<string>(t => Status = t), CancellationToken.None);
        Status = $"已恢复 {count:N0} 个文件";
    }

    private void PurgeQuarantine()
    {
        var root = Roots.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            Status = "扫描根不可用，无法清理隔离区";
            return;
        }

        var batches = QuarantineService.GetBatches(root);
        if (batches.Count == 0)
        {
            Status = "隔离区为空";
            return;
        }

        var answer = MessageBox.Show(
            $"将永久删除隔离区中的 {batches.Count:N0} 个批次、{batches.Sum(b => b.FileCount):N0} 个文件。\n此操作不可撤销，是否继续？",
            "清理隔离区",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning);

        if (answer != MessageBoxResult.OK) return;

        var count = QuarantineService.PurgeAll(root);
        Status = $"已清理 {count:N0} 个隔离批次";
    }

    private IEnumerable<DuplicateGroup> VisibleGroups()
        => Filter == "全部"
            ? _groups
            : _groups.Where(g => FileKindClassifier.ToDisplayName(g.Files[0].Kind) == Filter);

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

        NormalizeRoots();
        Status = $"已选择 {Roots.Count} 个扫描目录";
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>存在包含关系时保留父目录，自动移除子目录。</summary>
    private void NormalizeRoots()
    {
        var ordered = Roots
            .OrderBy(r => r.Length)
            .ToList();

        var kept = new List<string>();
        foreach (var path in ordered)
        {
            var normalized = path.TrimEnd('\\') + "\\";
            var covered = kept.Any(parent =>
            {
                var parentNormalized = parent.TrimEnd('\\') + "\\";
                return normalized.StartsWith(parentNormalized, StringComparison.OrdinalIgnoreCase);
            });

            if (!covered) kept.Add(path);
        }

        if (kept.Count == Roots.Count) return;

        var removed = Roots.Count - kept.Count;
        Roots.Clear();
        foreach (var path in kept) Roots.Add(path);
        Status = $"已自动移除 {removed} 个被父目录包含的子目录";
    }

    private void RemoveRoot(string root)
    {
        if (string.IsNullOrEmpty(root)) return;

        Roots.Remove(root);
        Status = Roots.Count == 0 ? "请先添加扫描目录" : $"已选择 {Roots.Count} 个扫描目录";
    }
}
