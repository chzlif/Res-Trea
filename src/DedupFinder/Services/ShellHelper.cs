using System.Runtime.InteropServices;

namespace DedupFinder.Services;

/// <summary>
/// 调用系统 Shell 接口打开文件夹并选中指定文件（比 explorer /select 更可靠）。
/// </summary>
public static class ShellHelper
{
    public static void ShowInExplorer(string path)
    {
        var pidl = IntPtr.Zero;

        try
        {
            var hr = SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out _);
            if (hr != 0 || pidl == IntPtr.Zero)
            {
                throw new COMException("无法解析路径", hr);
            }

            hr = SHOpenFolderAndSelectItems(pidl, 0, IntPtr.Zero, 0);
            if (hr != 0)
            {
                throw new COMException("无法打开所在位置", hr);
            }
        }
        finally
        {
            if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(
        string pszName, IntPtr pbc, out IntPtr ppidl, uint sfgaoIn, out uint psfgaoOut);

    [DllImport("shell32.dll")]
    private static extern int SHOpenFolderAndSelectItems(
        IntPtr pidlFolder, uint cidl, IntPtr apidl, uint dwFlags);
}
