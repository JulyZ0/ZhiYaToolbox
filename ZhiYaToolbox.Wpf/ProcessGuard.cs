using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace ZhiYaToolbox;

/// <summary>
/// 进程清理。白名单直接取自原程序内置字符串：
/// [System Process]|System|smss.exe|csrss.exe|winlogon.exe|services.exe|
/// lsass.exe|svchost.exe|…（见 work/feature_inventory.md）
/// 默认提供 dry-run，避免误杀。
/// </summary>
public static class ProcessGuard
{
    public static readonly HashSet<string> SystemWhitelist = new(StringComparer.OrdinalIgnoreCase)
    {
        "[System Process]", "System", "Idle", "Registry", "Memory Compression",
        "smss.exe", "csrss.exe", "wininit.exe", "winlogon.exe", "services.exe",
        "lsass.exe", "lsaiso.exe", "svchost.exe", "fontdrvhost.exe",
        "dwm.exe", "explorer.exe", "sihost.exe", "taskhostw.exe",
        "ctfmon.exe", "RuntimeBroker.exe", "ShellExperienceHost.exe",
        "StartMenuExperienceHost.exe", "SearchHost.exe", "TextInputHost.exe",
        "SecurityHealthService.exe", "MsMpEng.exe", "conhost.exe"
    };

    public sealed record Target(int Pid, string Name, string? Path);

    /// <summary>列出会被结束的进程（不做任何修改）。</summary>
    public static List<Target> Preview()
    {
        var list = new List<Target>();
        foreach (var p in Process.GetProcesses())
        {
            string name = p.ProcessName;
            if (SystemWhitelist.Contains(name) || SystemWhitelist.Contains(name + ".exe"))
                continue;
            if (p.Id <= 4)
                continue;
            string? path = null;
            try { path = p.MainModule?.FileName; } catch { /* 受保护进程 */ }
            list.Add(new Target(p.Id, name, path));
        }
        return list;
    }

    /// <summary>真正结束；调用方必须先让用户确认 Preview 的结果。</summary>
    public static int Execute(IEnumerable<Target> targets)
    {
        int killed = 0;
        foreach (var t in targets)
        {
            try
            {
                var p = Process.GetProcessById(t.Pid);
                p.Kill(entireProcessTree: true);
                p.WaitForExit(2000);
                killed++;
            }
            catch { /* 已退出或无权限 */ }
        }
        return killed;
    }
}
