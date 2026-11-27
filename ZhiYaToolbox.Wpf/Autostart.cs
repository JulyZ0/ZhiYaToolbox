using System;
using System.IO;
using System.Runtime.InteropServices;

namespace ZhiYaToolbox;

/// <summary>
/// 开机自启。在用户启动文件夹创建快捷方式，不写注册表。
/// </summary>
internal static class Autostart
{
    private const string LinkName = "ZhiYaToolbox.lnk";

    private static string LinkPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Startup), LinkName);

    public static bool IsEnabled() => File.Exists(LinkPath);

    public static void Set(bool on)
    {
        if (!on)
        {
            if (File.Exists(LinkPath)) File.Delete(LinkPath);
            return;
        }

        var exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe))
            throw new InvalidOperationException("无法获取程序路径。");

        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("系统不支持创建快捷方式（WScript.Shell 不可用）。");

        object? shell = null;
        try
        {
            shell = Activator.CreateInstance(shellType)
                ?? throw new InvalidOperationException("无法创建 WScript.Shell 实例。");

            dynamic script = shell;
            dynamic link = script.CreateShortcut(LinkPath);
            link.TargetPath = exe;
            link.WorkingDirectory = Path.GetDirectoryName(exe) ?? "";
            link.IconLocation = exe + ",0";
            link.Description = "枝桠 系统工具箱";
            link.Save();
        }
        finally
        {
            if (shell != null && Marshal.IsComObject(shell))
                Marshal.FinalReleaseComObject(shell);
        }
    }
}
