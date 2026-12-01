using System.Collections.ObjectModel;
using System.ComponentModel;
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
    private readonly HashSet<string> _deletedPaths = new(StringComparer.OrdinalIgnoreCase);

    private readonly HashSet<string> _keptHashes = KeptGroupStore.Load();
    private CancellationTokenSource? _cts;
    private IReadOnlyList<ResultRow> _rows = Array.Empty<ResultRow>();
    private bool _isBusy;

    public MainViewModel()
    {
        StartCommand = new RelayCommand(() => ScanAsync(true), () => !_isBusy);
        FullScanCommand = new RelayCommand(() => ScanAsync(false), () => !_isBusy);
        CancelCommand = new RelayCommand(() => _cts?.Cancel(), () => _isBusy);
        DeleteDuplicatesCommand = new RelayCommand(DeleteDuplicatesAsync, () => !_isBusy && _groups.Count > 0);
        RestoreFileCommand = new RelayCommand<ResultRow>(RestoreFileAsync);
        RestoreGroupCommand = new RelayCommand<ResultRow>(RestoreGroupAsync);
        OpenQuarantineCommand = new RelayCommand(OpenQuarantine);
        AddRootsCommand = new RelayCommand(AddRoots);
        RemoveRootCommand = new RelayCommand<string>(RemoveRoot);
        KeepGroupCommand = new RelayCommand<ResultRow>(KeepGroup);
        UnkeepGroupCommand = new RelayCommand<ResultRow>(UnkeepGroup);
        SortCommand = new RelayCommand<string>(SortBy);
        DeleteGroupCommand = new RelayCommand<ResultRow>(DeleteGroupAsync);
        OpenLocationCommand = new RelayCommand<ResultRow>(OpenLocation);
        DeleteFileCommand = new RelayCommand<ResultRow>(DeleteFileAsync);
        OpenSettingsCommand = new RelayCommand(OpenSettings, () => !_isBusy);
        OpenRuleDeleteCommand = new RelayCommand(OpenRuleDelete, () => !_isBusy);
        OpenEmptyFolderCommand = new RelayCommand(OpenEmptyFolder, () => !_isBusy);
        OpenRenameCommand = new RelayCommand(OpenRename, () => !_isBusy);

        foreach (var item in KindFilters)
        {
            item.PropertyChanged += OnKindFilterChanged;
        }
    }

    public RelayCommand AddRootsCommand { get; }

    public RelayCommand<string> RemoveRootCommand { get; }

    public RelayCommand<ResultRow> KeepGroupCommand { get; }

    public RelayCommand<ResultRow> UnkeepGroupCommand { get; }

    public RelayCommand<ResultRow> DeleteGroupCommand { get; }

    public RelayCommand<ResultRow> OpenLocationCommand { get; }

    public RelayCommand<ResultRow> DeleteFileCommand { get; }

    public RelayCommand OpenSettingsCommand { get; }

    public RelayCommand OpenRuleDeleteCommand { get; }

    public RelayCommand OpenEmptyFolderCommand { get; }

    public RelayCommand OpenRenameCommand { get; }

    /// <summary>各类型的判重参数，打开参数设置窗口时编辑。</summary>
    public DedupSettings Settings { get; } = DedupSettings.Load();

    /// <summary>扫描目录，支持多选添加。</summary>
    public ObservableCollection<string> Roots { get; } = new();

    public RelayCommand StartCommand { get; }

    public RelayCommand FullScanCommand { get; }

    public RelayCommand CancelCommand { get; }

    public RelayCommand DeleteDuplicatesCommand { get; }

    public RelayCommand<ResultRow> RestoreFileCommand { get; }

    public RelayCommand<ResultRow> RestoreGroupCommand { get; }

    public RelayCommand OpenQuarantineCommand { get; }

    private string? _sortField;
    private bool _sortAscending = true;

    public string NameHeader => HeaderLabel("文件名");
    public string PathHeader => HeaderLabel("路径");
    public string SizeHeader => HeaderLabel("大小");
    public string TimeHeader => HeaderLabel("修改时间");

    public RelayCommand<string> SortCommand { get; }

    private string HeaderLabel(string field)
        => _sortField == field ? $"{field} {(_sortAscending ? "▲" : "▼")}" : field;

    /// <summary>点击表头排序：升序 → 降序 → 恢复分组视图。</summary>
    private void SortBy(string field)
    {
        if (string.IsNullOrEmpty(field)) return;

        if (_sortField != field)
        {
            _sortField = field;
            _sortAscending = true;
        }
        else if (_sortAscending)
        {
            _sortAscending = false;
        }
        else
        {
            _sortField = null;
            _sortAscending = true;
        }

        OnPropertyChanged(nameof(NameHeader));
        OnPropertyChanged(nameof(PathHeader));
        OnPropertyChanged(nameof(SizeHeader));
        OnPropertyChanged(nameof(TimeHeader));

        RebuildRows();
    }

    /// <summary>类型筛选：多选标签，默认只选中「全部」。</summary>
    public ObservableCollection<KindFilterItem> KindFilters { get; } = new()
    {
        new KindFilterItem("全部", null, true),
        new KindFilterItem("图片", FileKind.Image),
        new KindFilterItem("视频", FileKind.Video),
        new KindFilterItem("文档", FileKind.Document),
        new KindFilterItem("音乐", FileKind.Music),
        new KindFilterItem("其他", FileKind.Other)
    };

    private bool _handlingFilterChange;

    private void OnKindFilterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_handlingFilterChange) return;
        if (e.PropertyName != nameof(KindFilterItem.IsSelected)) return;
        if (sender is not KindFilterItem item) return;

        _handlingFilterChange = true;
        try
        {
            var all = KindFilters.First(f => f.Kind is null);

            if (item.IsSelected)
            {
                if (item.Kind is null)
                {
                    // 选中「全部」则取消其他类型
                    foreach (var other in KindFilters.Where(f => f.Kind is not null && f.IsSelected))
                    {
                        other.IsSelected = false;
                    }
                }
                else if (all.IsSelected)
                {
                    all.IsSelected = false;
                }
            }

            // 至少保持一个选中
            if (!KindFilters.Any(f => f.IsSelected))
            {
                item.IsSelected = true;
            }
        }
        finally
        {
            _handlingFilterChange = false;
        }

        RebuildRows();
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

    private async Task ScanAsync(bool useCache)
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

            Status = useCache ? "正在枚举文件（增量扫描）…" : "正在枚举文件（重新扫描，忽略缓存）…";

            var files = await Task.Run(
                () => FileScanner.Enumerate(roots, Settings, token).ToList(),
                token);

            var cache = HashCache.Load(HashCache.DefaultPath);

            Status = $"已收集 {files.Count:N0} 个文件，正在计算哈希…";
            var progress = new Progress<string>(text => Status = text);
            var result = await DuplicateDetector.DetectAsync(files, Environment.ProcessorCount, cache, progress, token, useCache, Settings);

            cache.SaveIfDirty(true);

            _groups.Clear();
            _groups.AddRange(result.Groups);
            _deletedPaths.Clear();

            for (var i = 0; i < _groups.Count; i++)
            {
                _groups[i].Id = i + 1;
            }
            RebuildRows();

            var waste = result.Groups.Where(g => g.IsVerified).Sum(g => g.WasteBytes);
            var unverified = result.Groups.Count(g => !g.IsVerified);
            Summary = $"重复组 {result.Groups.Count:N0} · 可释放 {SizeFormatter.Format(waste)} · " +
                      $"文件 {files.Count:N0} · 缓存复用 {result.HashReused:N0} · 新算 {result.HashComputed:N0}" +
                      (unverified > 0 ? $" · 未确认 {unverified:N0}" : string.Empty);
            Status = useCache ? "完成（增量扫描）" : "完成（重新扫描）";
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

    /// <summary>统一预览确认：列出全部待删除文件，确认后移入回收站。</summary>
    private async Task DeleteDuplicatesAsync()
    {
        var groups = VisibleGroups()
            .Where(g => g.IsVerified && !_keptHashes.Contains(g.Hash))
            .ToList();

        var items = new List<PlanItem>();

        foreach (var group in groups)
        {
            for (var i = 1; i < group.Files.Count; i++)
            {
                var file = group.Files[i];
                if (_deletedPaths.Contains(file.FullPath)) continue;

                items.Add(new PlanItem
                {
                    SourcePath = file.FullPath,
                    TargetPath = "回收站",
                    Size = file.Size,
                    SizeText = SizeFormatter.Format(file.Size),
                    Kind = FileKindClassifier.ToDisplayName(file.Kind)
                });
            }
        }

        if (items.Count == 0)
        {
            Status = "当前没有需要删除的文件";
            return;
        }

        var totalBytes = items.Sum(i => i.Size);
        var subtitle = $"{items.Count:N0} 个文件 · 合计 {SizeFormatter.Format(totalBytes)} · 全部移入回收站，可在列表右键还原";

        var preview = new PreviewViewModel(
            "删除重复文件 — 预览确认",
            subtitle,
            items,
            async (progress, token) =>
            {
                var ok = await Task.Run(() => DeleteToRecycle(items, progress, token), token);
                return $"完成：成功 {ok:N0}，失败 {items.Count - ok:N0}。文件已移入回收站。";
            });

        var window = new PreviewWindow(preview) { Owner = Application.Current.MainWindow };
        window.ShowDialog();

        if (!preview.Executed) return;

        foreach (var item in items)
        {
            if (item.Status == "已删除") _deletedPaths.Add(item.SourcePath);
        }

        RebuildRows();
        Status = $"已删除 {items.Count(i => i.Status == "已删除"):N0} 个文件到回收站";
    }

    private static int DeleteToRecycle(
        IReadOnlyList<PlanItem> items,
        IProgress<string>? progress,
        CancellationToken token)
    {
        var ok = 0;
        var index = 0;

        foreach (var item in items)
        {
            token.ThrowIfCancellationRequested();

            if (RecycleBinService.Delete(item.SourcePath))
            {
                item.Status = "已删除";
                ok++;
            }
            else
            {
                item.Status = "失败";
            }

            progress?.Report($"已处理 {++index:N0} / {items.Count:N0}");
        }

        return ok;
    }

    /// <summary>组右键：保留全部，保留状态持久化，不参与移出。</summary>
    private void KeepGroup(ResultRow row) => SetKept(row, true);

    private void UnkeepGroup(ResultRow row) => SetKept(row, false);

    private void SetKept(ResultRow row, bool kept)
    {
        if (row is null || !row.IsGroupHeader) return;

        var group = FindGroup(row.GroupId);
        if (group is null) return;

        if (kept) _keptHashes.Add(group.Hash);
        else _keptHashes.Remove(group.Hash);

        KeptGroupStore.Save(_keptHashes);
        RebuildRows();

        Status = kept
            ? $"组 #{row.GroupId} 已标记保留（{group.Files.Count} 个文件），下次扫描仍保留"
            : $"组 #{row.GroupId} 已取消保留标记";
    }

    /// <summary>组右键：删除该组全部文件到回收站，列表保留并标记。</summary>
    private async Task DeleteGroupAsync(ResultRow row)
    {
        if (row is null || !row.IsGroupHeader) return;

        var group = FindGroup(row.GroupId);
        if (group is null) return;

        if (!group.IsVerified)
        {
            Status = "该组未做全文件哈希校验，禁止删除";
            return;
        }

        var targets = group.Files.Where(f => !_deletedPaths.Contains(f.FullPath)).ToList();
        if (targets.Count == 0)
        {
            Status = "该组文件已全部删除";
            return;
        }

        var total = targets.Sum(f => f.Size);
        var answer = MessageBox.Show(
            $"将删除该组 {targets.Count} 个文件到回收站（可还原）。\n合计 {SizeFormatter.Format(total)}\n\n是否继续？",
            "删除整个组",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning);

        if (answer != MessageBoxResult.OK) return;

        var deleted = await Task.Run(() => targets.Count(f => RecycleBinService.Delete(f.FullPath)));

        foreach (var file in targets)
        {
            if (!File.Exists(file.FullPath)) _deletedPaths.Add(file.FullPath);
        }

        RebuildRows();
        Status = $"已删除 {deleted:N0} 个文件到回收站";
    }

    private void OpenLocation(ResultRow row)
    {
        if (row is null || row.IsGroupHeader) return;

        try
        {
            ShellHelper.ShowInExplorer(row.Path);
        }
        catch (Exception ex)
        {
            Status = "打开位置失败：" + ex.Message;
        }
    }

    /// <summary>文件右键：删除当前文件到回收站，列表保留并标记。</summary>
    private async Task DeleteFileAsync(ResultRow row)
    {
        if (row is null || row.IsGroupHeader || row.IsDeleted) return;

        var group = FindGroup(row.GroupId);
        if (group is not null && !group.IsVerified)
        {
            Status = "该组未做全文件哈希校验，禁止删除";
            return;
        }

        var answer = MessageBox.Show(
            $"将下列文件删除到回收站（可还原）：\n\n{row.Path}",
            "删除当前文件",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning);

        if (answer != MessageBoxResult.OK) return;

        var ok = await Task.Run(() => RecycleBinService.Delete(row.Path));

        if (ok)
        {
            _deletedPaths.Add(row.Path);
            RebuildRows();
            Status = "已删除到回收站：" + row.Name;
        }
        else
        {
            Status = "删除失败：" + row.Name;
        }
    }

    /// <summary>文件右键：从回收站还原已删除的文件。</summary>
    private async Task RestoreFileAsync(ResultRow row)
    {
        if (row is null || row.IsGroupHeader) return;

        var ok = await Task.Run(() => RecycleBinService.Restore(row.Path));

        if (ok)
        {
            _deletedPaths.Remove(row.Path);
            RebuildRows();
            Status = "已还原：" + row.Name;
        }
        else
        {
            Status = "还原失败（回收站中未找到）：" + row.Name;
        }
    }

    /// <summary>组右键：还原该组已删除的文件。</summary>
    private async Task RestoreGroupAsync(ResultRow row)
    {
        if (row is null || !row.IsGroupHeader) return;

        var group = FindGroup(row.GroupId);
        if (group is null) return;

        var targets = group.Files.Where(f => _deletedPaths.Contains(f.FullPath)).ToList();
        if (targets.Count == 0)
        {
            Status = "该组没有已删除的文件";
            return;
        }

        var ok = await Task.Run(() => targets.Count(f => RecycleBinService.Restore(f.FullPath)));

        foreach (var file in targets)
        {
            if (File.Exists(file.FullPath)) _deletedPaths.Remove(file.FullPath);
        }

        RebuildRows();
        Status = $"已还原 {ok:N0} 个文件";
    }

    private DuplicateGroup? FindGroup(int groupId)
        => _groups.FirstOrDefault(g => g.Id == groupId);

    private IEnumerable<DuplicateGroup> VisibleGroups()
    {
        if (KindFilters.First(f => f.Kind is null).IsSelected)
        {
            return _groups;
        }

        var kinds = KindFilters
            .Where(f => f.IsSelected && f.Kind is not null)
            .Select(f => f.Kind!.Value)
            .ToHashSet();

        return _groups.Where(g => kinds.Contains(g.Files[0].Kind));
    }

    private void RebuildRows()
    {
        var rows = new List<ResultRow>();
        var groups = VisibleGroups().ToList();
        var groupIndex = 0;

        if (_sortField is not null)
        {
            groups = SortGroups(groups).ToList();
        }

        foreach (var group in groups)
        {
            groupIndex++;
            var band = (groupIndex - 1) % 2;
            var kept = _keptHashes.Contains(group.Hash);
            var matchKind = group.MatchKind;
            var verified = group.IsVerified;
            var files = _sortField is null ? group.Files : SortFiles(group.Files).ToList();

            rows.Add(new ResultRow
            {
                IsGroupHeader = true,
                GroupId = group.Id,
                IsKept = kept,
                IsVerified = verified,
                ColorIndex = band,
                HeaderText = kept
                    ? $"组 #{group.Id} · 已保留（{group.Files.Count} 个文件）"
                    : matchKind == GroupMatchKind.Exact
                        ? $"组 #{group.Id} · {group.Files.Count} 个副本 · 可释放 {SizeFormatter.Format(group.WasteBytes)}"
                        : matchKind == GroupMatchKind.NameSimilar
                            ? $"组 #{group.Id} · 疑似同源（名称相似，{group.Files.Count} 个文件）· 仅提示"
                            : $"组 #{group.Id} · {group.Files.Count} 个副本 · 未确认（仅按大小）"
            });

            for (var i = 0; i < files.Count; i++)
            {
                var deleted = _deletedPaths.Contains(files[i].FullPath);
                rows.Add(CreateFileRow(files[i], group.Id, i + 1, band, kept || i == 0, kept, matchKind, deleted));
            }
        }

        Rows = rows;
    }

    private static ResultRow CreateFileRow(FileEntry file, int groupId, int index, int band, bool keep, bool isKept, GroupMatchKind matchKind, bool deleted)
        => new()
        {
            GroupId = groupId,
            Index = index,
            IsKept = isKept,
            IsVerified = matchKind == GroupMatchKind.Exact,
            ColorIndex = band,
            Name = file.Name,
            Path = file.FullPath,
            Kind = file.Kind,
            Size = file.Size,
            SizeText = SizeFormatter.Format(file.Size),
            ModifiedText = file.Modified.ToString("yy-MM-dd HH:mm"),
            IsDeleted = deleted,
            ActionText = deleted
                ? "已删除"
                : matchKind == GroupMatchKind.NameSimilar
                    ? "疑似"
                    : matchKind == GroupMatchKind.SizeOnly
                        ? "未确认"
                        : keep ? "保留" : "移出"
        };

    /// <summary>按字段对组排序，组内文件保持连续，不会被拆散。</summary>
    private IEnumerable<DuplicateGroup> SortGroups(IEnumerable<DuplicateGroup> groups)
    {
        var asc = _sortAscending;

        return _sortField switch
        {
            "大小" => asc
                ? groups.OrderBy(g => g.Files.Max(f => f.Size))
                : groups.OrderByDescending(g => g.Files.Max(f => f.Size)),
            "修改时间" => asc
                ? groups.OrderBy(g => g.Files.Max(f => f.Modified))
                : groups.OrderByDescending(g => g.Files.Max(f => f.Modified)),
            "路径" => asc
                ? groups.OrderBy(g => g.Files.Min(f => f.FullPath))
                : groups.OrderByDescending(g => g.Files.Min(f => f.FullPath)),
            _ => asc
                ? groups.OrderBy(g => g.Files.Min(f => f.Name))
                : groups.OrderByDescending(g => g.Files.Min(f => f.Name))
        };
    }

    private IEnumerable<FileEntry> SortFiles(IEnumerable<FileEntry> files)
    {
        var asc = _sortAscending;

        return _sortField switch
        {
            "大小" => asc
                ? files.OrderBy(f => f.Size).ThenBy(f => f.Name)
                : files.OrderByDescending(f => f.Size).ThenBy(f => f.Name),
            "修改时间" => asc
                ? files.OrderBy(f => f.Modified).ThenBy(f => f.Name)
                : files.OrderByDescending(f => f.Modified).ThenBy(f => f.Name),
            "路径" => asc
                ? files.OrderBy(f => f.FullPath, StringComparer.CurrentCultureIgnoreCase)
                : files.OrderByDescending(f => f.FullPath, StringComparer.CurrentCultureIgnoreCase),
            _ => asc
                ? files.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase)
                : files.OrderByDescending(f => f.Name, StringComparer.CurrentCultureIgnoreCase)
        };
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

    /// <summary>打开参数设置窗口，按类型调整判重条件。</summary>
    private void OpenSettings()
    {
        var window = new SettingsWindow(Settings) { Owner = Application.Current.MainWindow };
        if (window.ShowDialog() == true)
        {
            Status = "参数已保存，重新扫描后生效";
        }
    }

    private bool TryGetRoots(out List<string> roots)
    {
        roots = Roots.Where(r => Directory.Exists(r)).ToList();

        if (roots.Count == 0)
        {
            Status = "请先添加可用的扫描目录";
            return false;
        }

        return true;
    }

    private void OpenRuleDelete()
    {
        if (!TryGetRoots(out var roots)) return;
        new RuleDeleteWindow(roots) { Owner = Application.Current.MainWindow }.ShowDialog();
    }

    private void OpenEmptyFolder()
    {
        if (!TryGetRoots(out var roots)) return;
        new EmptyFolderWindow(roots) { Owner = Application.Current.MainWindow }.ShowDialog();
    }

    private void OpenRename()
    {
        if (!TryGetRoots(out var roots)) return;
        new RenameWindow(roots) { Owner = Application.Current.MainWindow }.ShowDialog();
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
