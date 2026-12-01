using System.Windows;
using System.Windows.Input;
using DedupFinder.Models;
using DedupFinder.Services;
using DedupFinder.Views;

namespace DedupFinder.ViewModels;

/// <summary>批量重命名窗口：按策略生成新名称，预览确认后执行。</summary>
public sealed class RenameViewModel : ObservableObject
{
    private readonly IReadOnlyList<string> _roots;

    public RenameViewModel(IReadOnlyList<string> roots)
    {
        _roots = roots;
        PreviewCommand = new RelayCommand(PreviewAsync, () => !_isBusy);
    }

    public RenameOptions Options { get; } = new();

    public RelayCommand PreviewCommand { get; }

    public bool Executed { get; private set; }

    private string _status = "设置策略后点「预览并执行」；执行前会展示每条改名结果";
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
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    private async Task PreviewAsync()
    {
        IsBusy = true;
        Status = "正在生成重命名方案…";

        try
        {
            IReadOnlyList<PlanItem> plan;
            try
            {
                plan = await Task.Run(() => BatchRenameService.BuildPlan(_roots, Options, CancellationToken.None));
            }
            catch (Exception ex)
            {
                Status = "生成方案失败：" + ex.Message;
                return;
            }

            if (plan.Count == 0)
            {
                Status = "目录下没有符合条件的文件";
                return;
            }

            var actionable = plan.Count(p => p.Status == "待执行");
            if (actionable == 0)
            {
                Status = $"没有需要重命名的文件（{plan.Count:N0} 个均跳过）";
                return;
            }

            var muted = plan.Count - actionable;
            var preview = new PreviewViewModel(
                "批量重命名 — 预览确认",
                $"待重命名 {actionable:N0} 个 · 跳过 {muted:N0} 个 · 冲突不覆盖",
                plan,
                async (progress, token) =>
                {
                    var ok = await Task.Run(() => BatchRenameService.Execute(plan, progress, token), token);
                    return $"完成：成功重命名 {ok:N0} 个，跳过/失败 {plan.Count - ok:N0} 个。";
                });

            var window = new PreviewWindow(preview) { Owner = Application.Current.MainWindow };
            window.ShowDialog();

            if (preview.Executed)
            {
                Executed = true;
                Status = $"已重命名 {plan.Count(i => i.Status == "已重命名"):N0} 个文件";
            }
        }
        finally
        {
            IsBusy = false;
        }
    }
}
