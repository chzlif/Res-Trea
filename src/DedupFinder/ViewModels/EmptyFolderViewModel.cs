using System.IO;
using System.Windows;
using System.Windows.Input;
using DedupFinder.Models;
using DedupFinder.Services;
using DedupFinder.Views;

namespace DedupFinder.ViewModels;

/// <summary>空文件夹清理窗口：自底向上检测空目录，确认后移入回收站。</summary>
public sealed class EmptyFolderViewModel : ObservableObject
{
    private readonly IReadOnlyList<string> _roots;

    public EmptyFolderViewModel(IReadOnlyList<string> roots)
    {
        _roots = roots;
        PreviewCommand = new RelayCommand(PreviewAsync, () => !_isBusy);
    }

    public EmptyFolderOptions Options { get; } = new();

    public RelayCommand PreviewCommand { get; }

    public bool Executed { get; private set; }

    private string _status = "点「预览并执行」开始扫描空文件夹";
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
        Status = "正在扫描空文件夹…";

        try
        {
            IReadOnlyList<PlanItem> plan;
            try
            {
                plan = await Task.Run(() => EmptyFolderService.BuildPlan(_roots, Options, CancellationToken.None));
            }
            catch (Exception ex)
            {
                Status = "扫描失败：" + ex.Message;
                return;
            }

            if (plan.Count == 0)
            {
                Status = "没有发现可清理的空文件夹";
                return;
            }

            var preview = new PreviewViewModel(
                "空文件夹清理 — 预览确认",
                $"{plan.Count:N0} 个空文件夹 · 全部移入回收站（自底向上）",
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

                            if (!Directory.Exists(item.SourcePath))
                            {
                                item.Status = "已删除";
                                ok++;
                                continue;
                            }

                            if (!EmptyFolderService.IsEmpty(item.SourcePath, Options))
                            {
                                item.Status = "跳过：已非空";
                                continue;
                            }

                            if (RecycleBinService.DeleteDirectory(item.SourcePath))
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

                    return $"完成：成功 {succeeded:N0}，跳过/失败 {plan.Count - succeeded:N0}。";
                });

            var window = new PreviewWindow(preview) { Owner = Application.Current.MainWindow };
            window.ShowDialog();

            if (preview.Executed)
            {
                Executed = true;
                Status = $"已清理 {plan.Count(i => i.Status == "已删除"):N0} 个空文件夹";
            }
        }
        finally
        {
            IsBusy = false;
        }
    }
}
