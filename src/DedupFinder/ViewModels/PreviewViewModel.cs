using DedupFinder.Models;

namespace DedupFinder.ViewModels;

/// <summary>统一预览确认：展示将要操作的每一条内容，确认后才允许执行。</summary>
public sealed class PreviewViewModel : ObservableObject
{
    private readonly Func<IProgress<string>, CancellationToken, Task<string>> _execute;
    private bool _executed;

    public PreviewViewModel(
        string title,
        string subtitle,
        IReadOnlyList<PlanItem> items,
        Func<IProgress<string>, CancellationToken, Task<string>> execute)
    {
        Title = title;
        Subtitle = subtitle;
        Items = items;
        _execute = execute;

        ConfirmCommand = new RelayCommand(ExecuteAsync, () => !IsBusy);
        CancelCommand = new RelayCommand(() => CloseRequested?.Invoke(this, EventArgs.Empty));
    }

    public string Title { get; }

    public string Subtitle { get; }

    public IReadOnlyList<PlanItem> Items { get; }

    public RelayCommand ConfirmCommand { get; }

    public RelayCommand CancelCommand { get; }

    public bool Executed => _executed;

    public event EventHandler? CloseRequested;

    private string _status = "确认后才会执行，执行前不会改动任何文件";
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

    private async Task ExecuteAsync()
    {
        if (_executed || IsBusy) return;

        IsBusy = true;
        try
        {
            var progress = new Progress<string>(text => Status = text);
            Status = await _execute(progress, CancellationToken.None).ConfigureAwait(true);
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
