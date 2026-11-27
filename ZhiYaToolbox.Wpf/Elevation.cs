using System;
using System.Diagnostics;
using System.Security.Principal;
using System.Windows;

namespace ZhiYaToolbox;

/// <summary>
/// 管理员权限检测与自提权。
///
/// 设计取舍：程序不再强制以管理员启动（manifest = asInvoker），
/// 只读功能（打开目录 / 管理单元 / 查询）在普通权限下即可用；
/// 需要写 HKLM、结束他人进程、改服务时再提示一键提权，
/// 避免每次双击都要过一遍 UAC。
/// </summary>
public static class Elevation
{
    public static bool IsElevated { get; } = Detect();

    private static bool Detect()
    {
        try
        {
            using var id = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    public static string StatusText => IsElevated
        ? "管理员权限：已获取"
        : "管理员权限：未获取（写系统设置 / 结束进程会失败）";

    /// <summary>以管理员身份重启自身；返回是否成功发起。</summary>
    public static bool RelaunchElevated(string extraArgs = "")
    {
        try
        {
            var exe = Environment.ProcessPath
                      ?? Process.GetCurrentProcess().MainModule?.FileName ?? "";
            if (string.IsNullOrEmpty(exe)) return false;

            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                Verb = "runas",
                Arguments = extraArgs
            };
            Process.Start(psi);
            return true;
        }
        catch { return false; }
    }

    /// <summary>需要管理员时提示一次；用户同意则发起提权重启并返回 false（调用方应中止当前动作）。</summary>
    public static bool EnsureFor(string action)
    {
        if (IsElevated) return true;

        var r = MessageBox.Show(
            $"「{action}」需要管理员权限。\n\n是否以管理员身份重启本程序？",
            "需要管理员权限", MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.Yes);
        if (r != MessageBoxResult.Yes) return false;

        if (RelaunchElevated())
        {
            AppState.Current.Report("已发起管理员重启，确认 UAC 后新窗口会打开。", StatusKind.Info);
            Application.Current.Shutdown(0);
        }
        else
        {
            AppState.Current.Report("提权被取消或失败。", StatusKind.Warning);
        }
        return false;
    }
}
