using System.IO;
using System.Windows.Input;
using DedupFinder.Models;
using DedupFinder.Services;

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
        OpenQuarantineCommand = new RelayCommand(OpenQuarantine);
    }

    public RelayCommand StartCommand { get; }

    public RelayCommand CancelCommand { get; }

    public RelayCommand OpenQuarantineCommand { get; }

    public IReadOnlyList<string> KindFilters { get; } = new[] { "全部", "图片", "视频", "文档", "音乐", "其他" };

    private string _rootPath = "D:\\";
    public string RootPath
    {
        get => _rootPath;
        set => Set(ref _rootPath, value);
    }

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
            var roots = SplitRoots(RootPath);

            Status = "正在枚举文件…";
            var files = await Task.Run(() => FileScanner.Enumerate(roots, 1024, token).ToList(), token);

            Status = $"已收集 {files.Count:N0} 个文件，正在计算哈希…";
            var progress = new Progress<int>(done => Status = $"已比对 {done:N0} / {files.Count:N0}");
            var groups = await DuplicateDetector.DetectAsync(files, Environment.ProcessorCount, progress, token);

            _groups.Clear();
            _groups.AddRange(groups);
            RebuildRows();

            var waste = groups.Sum(g => g.WasteBytes);
            Summary = $"重复组 {groups.Count:N0} · 可释放 {FormatSize(waste)} · 文件 {files.Count:N0}";
            Status = "完成";
        }
        catch (OperationCanceledException)
        {
            Status = "已取消";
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

    private void RebuildRows()
    {
        var rows = new List<ResultRow>();
        var groupIndex = 0;

        foreach (var group in _groups)
        {
            if (Filter != "全部" && FileKindClassifier.ToDisplayName(group.Files[0].Kind) != Filter)
            {
                continue;
            }

            groupIndex++;
            var band = (groupIndex - 1) % 2;

            rows.Add(new ResultRow
            {
                IsGroupHeader = true,
                GroupId = groupIndex,
                ColorIndex = band,
                HeaderText = $"组 #{groupIndex} · {group.Files.Count} 个副本 · 可释放 {FormatSize(group.WasteBytes)}"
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
                    SizeText = FormatSize(file.Size),
                    ModifiedText = file.Modified.ToString("yyyy-MM-dd HH:mm"),
                    ActionText = i == 0 ? "保留" : "移出"
                });
            }
        }

        Rows = rows;
    }

    private void OpenQuarantine()
    {
        var root = SplitRoots(RootPath).FirstOrDefault();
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

    private static string[] SplitRoots(string input)
        => input.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string FormatSize(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double value = bytes;
        var unit = 0;

        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return unit == 0 ? $"{bytes} B" : $"{value:0.#} {units[unit]}";
    }
}
