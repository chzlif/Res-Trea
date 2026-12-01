using System.Windows;
using System.Windows.Input;
using DedupFinder.Models;
using DedupFinder.Services;
using DedupFinder.Views;

namespace DedupFinder.ViewModels;

/// <summary>规则删除窗口：按条件匹配文件，预览确认后移入回收站。</summary>
public sealed class RuleDeleteViewModel : ObservableObject
{
    private readonly IReadOnlyList<string> _roots;

    public RuleDeleteViewModel(IReadOnlyList<string> roots)
    {
        _roots = roots;
        PreviewCommand = new RelayCommand(PreviewAsync, () => !_isBusy);
    }

    public RuleDeleteOptions Options { get; } = new();

    public RelayCommand PreviewCommand { get; }

    public bool Executed { get; private set; }

    private string _status = "设置条件后点「预览并执行」；未设置任何条件时不会匹配";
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
        Status = "正在匹配文件…";

        try
        {
            IReadOnlyList<PlanItem> plan;
            try
            {
                plan = await Task.Run(() => RuleDeleteService.BuildPlan(_roots, Options, CancellationToken.None));
            }
            catch (Exception ex)
            {
                Status = "匹配失败：" + ex.Message;
                return;
            }

            if (plan.Count == 0)
            {
                Status = "没有匹配的文件，请调整条件";
                return;
            }

            var total = plan.Sum(p => p.Size);
            var preview = new PreviewViewModel(
                "规则删除 — 预览确认",
                $"{plan.Count:N0} 个文件 · 合计 {SizeFormatter.Format(total)} · 全部移入回收站",
                plan,
                async (progress, token) =>
                {
                    var succeeded = await Task.Run(() =>
                    {
                        var ok = 0;
                        var index = 0;
                        foreach (var item in plan)
                        {
                            token.ThrowIfCancellationRequested();
                            progress?.Report($"已处理 {++index:N0} / {plan.Count:N0}");

                            if (RecycleBinService.Delete(item.SourcePath))
                            {
                                item.Status = "已删除";
                                ok++;
                            }
                            else
                            {
                                item.Status = "失败";
                            }
                        }

                        return ok;
                    }, token);

                    return $"完成：成功 {succeeded:N0}，失败 {plan.Count - succeeded:N0}。文件已移入回收站。";
                });

            var window = new PreviewWindow(preview) { Owner = Application.Current.MainWindow };
            window.ShowDialog();

            if (preview.Executed)
            {
                Executed = true;
                Status = $"已删除 {plan.Count(i => i.Status == "已删除"):N0} 个文件到回收站";
            }
        }
        finally
        {
            IsBusy = false;
        }
    }
}
