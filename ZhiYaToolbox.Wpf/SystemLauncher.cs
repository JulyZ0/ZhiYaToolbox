using System;
using System.Diagnostics;
using System.IO;

namespace ZhiYaToolbox;

/// <summary>
/// 打开系统管理单元（.msc）与命令。不依赖文件关联：
/// 直接调用 mmc.exe 传入 msc 绝对路径，失败再退回 explorer 关联。
/// </summary>
public static class SystemLauncher
{
    private static string System32 =>
        Environment.GetFolderPath(Environment.SpecialFolder.System);

    public static string OpenMsc(string fileName)
    {
        var path = Path.Combine(System32, fileName);
        if (!File.Exists(path))
        {
            var alt = Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.Windows), "system32", fileName);
            if (File.Exists(alt)) path = alt;
            else return $"找不到 {fileName}（{path}）";
        }

        try
        {
            Process.Start(new ProcessStartInfo("mmc.exe", $"\"{path}\"")
            { UseShellExecute = true })?.Dispose();
            return "";
        }
        catch (Exception e1)
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"")
                { UseShellExecute = true })?.Dispose();
                return "";
            }
            catch (Exception e2)
            {
                return $"mmc 启动失败：{e1.Message}；回退也失败：{e2.Message}";
            }
        }
    }

    public static string OpenExe(string exe)
    {
        try
        {
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true })?.Dispose();
            return "";
        }
        catch (Exception e)
        {
            return $"{exe} 启动失败：{e.Message}";
        }
    }

    public static string OpenFolder(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"")
            { UseShellExecute = true })?.Dispose();
            return "";
        }
        catch (Exception e)
        {
            return $"打开目录失败：{e.Message}";
        }
    }
}
