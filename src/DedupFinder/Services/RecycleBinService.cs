using System.IO;

namespace DedupFinder.Services;

/// <summary>删除到 Windows 回收站，并支持从回收站还原。</summary>
public static class RecycleBinService
{
    public static bool Delete(string path)
    {
        try
        {
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(
                path,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);

            return !File.Exists(path);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>把整个目录移入回收站（空文件夹清理使用）。</summary>
    public static bool DeleteDirectory(string path)
    {
        try
        {
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(
                path,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);

            return !Directory.Exists(path);
        }
        catch
        {
            return false;
        }
    }

    public static bool Restore(string originalPath)
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType is null) return false;

            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic bin = shell.NameSpace(10);
            dynamic items = bin.Items();
            var count = (int)items.Count;

            for (var i = 0; i < count; i++)
            {
                dynamic item = items.Item(i);
                var location = (string?)bin.GetDetailsOf(item, 1) ?? string.Empty;
                var name = (string?)item.Name ?? string.Empty;

                if (!string.Equals(Path.Combine(location, name), originalPath, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                dynamic verbs = item.Verbs();
                var verbCount = (int)verbs.Count;

                for (var j = 0; j < verbCount; j++)
                {
                    dynamic verb = verbs.Item(j);
                    var verbName = (string?)verb.Name ?? string.Empty;

                    if (verbName.Contains("还原") || verbName.Contains("Restore") || verbName.Contains("恢复"))
                    {
                        verb.DoIt();
                        return true;
                    }
                }
            }
        }
        catch
        {
            // 回收站交互失败按还原失败处理
        }

        return false;
    }
}
