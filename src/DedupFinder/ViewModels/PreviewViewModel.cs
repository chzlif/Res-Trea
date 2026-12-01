using System.Collections.ObjectModel;
using DedupFinder.Models;

namespace DedupFinder.ViewModels;

/// <summary>统一预览确认：可逐条勾选、全选、取消全选、移除选中项，确认后才执行。</summary>
public sealed class PreviewViewModel : ObservableObject
{
    private readonly Func<IReadOnlyList<PlanItem>, IProgress<string>, CancellationToken, Task<string>> _execute;
    private bool _executed;

    public PreviewViewModel(
        string title,
        string subtitle,
        IEnumerable<PlanItem> items,
        Func<IReadOnlyList<PlanItem>, IProgress<string>, CancellationToken, Task<string>> execute)
    {
        Title = title;
        Subtitle = subtitle;
        Items = new ObservableCollection<PlanItem>(items);
        _execute = execute;

        ConfirmCommand = new RelayCommand(ExecuteAsync, () => !IsBusy);
        CancelCommand = new RelayCommand(() => CloseRequested?.Invoke(this, EventArgs.Empty));
        SelectAllCommand = new RelayCommand(() => SetAll(true));
        SelectNoneCommand = new RelayCommand(() => SetAll(false));
        RemoveSelectedCommand = new RelayCommand(RemoveSelected);

        UpdateCount();
    }

    public string Title { get; }

    public string Subtitle { get; }

    public ObservableCollection<PlanItem> Items { get; }

    public RelayCommand ConfirmCommand { get; }

    public RelayCommand CancelCommand { get; }

    public RelayCommand SelectAllCommand { get; }

    public RelayCommand SelectNoneCommand { get; }

    public RelayCommand RemoveSelectedCommand { get; }

    public bool Executed => _executed;

    public event EventHandler? CloseRequested;

    private string _status = string.Empty;
    public string Status
    {
        get => _status;
        set => Set(ref _status, value);
    }

    private bool _isBusy;
    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (Set(ref _isBusy, value))
            {
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    private void SetAll(bool value)
    {
        foreach (var item in Items) item.IsChecked = value;
        UpdateCount();
    }

    private void RemoveSelected()
    {
        var removed = Items.Where(i => i.IsChecked).ToList();
        foreach (var item in removed) Items.Remove(item);
        UpdateCount();
    }

    private void UpdateCount()
        => Status = $"已选 {Items.Count(i => i.IsChecked):N0} / {Items.Count:N0} 项";

    private async Task ExecuteAsync()
    {
        if (_executed || IsBusy) return;

        var selected = Items.Where(i => i.IsChecked).ToList();
        if (selected.Count == 0)
        {
            Status = "没有选中任何条目";
            return;
        }

        IsBusy = true;
        try
        {
            var progress = new Progress<string>(text => Status = text);
            Status = await _execute(selected, progress, CancellationToken.None).ConfigureAwait(true);
            _executed = true;
        }
        catch (Exception ex)
        {
            Status = "失败：" + ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
