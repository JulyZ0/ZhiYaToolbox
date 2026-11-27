using System;
using System.Collections.Generic;
using System.Linq;

namespace ZhiYaToolbox;

/// <summary>统计功能覆盖率：哪些界面项已经有真实实现。</summary>
public static class FeatureCoverage
{
    private static readonly HashSet<string> AssocNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "修复bat文件关联", "修复cmd文件关联", "修复com文件关联", "修复exe文件关联",
        "修复lnk文件关联", "修复reg文件关联", "修复txt文件关联", "修复vbs文件关联"
    };

    private static readonly HashSet<string> DetoxNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "一键解毒", "一键超级解毒", "结束所有非系统进程", "一键优化启动项",
        "刷新启动项", "刷新进程", "解毒"
    };

    private static readonly HashSet<string> UninstallNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "程序卸载", "卸载程序", "打开系统卸载", "刷新卸载列表"
    };

    /// <summary>弹窗拦截：规则管理、强力模式、前景窗口收录，都在「防护」页落地。</summary>
    private static readonly HashSet<string> PopupNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "弹窗拦截配置管理", "弹窗拦截强力模式", "拦截此程序",
        "删除规则", "规则管理"
    };

    /// <summary>
    /// 纯界面控件：不承载独立系统动作。
    ///
    /// 现在只剩「开始」—— 原程序枚举时抓到的一个分组标签，没有点击语义。
    /// 其余曾经列在这里的项都已补上真实实现：
    ///   解锁选中、关闭窗口边缘放大、禁止文件夹和此电脑  → Repairs.Actions
    ///   添加/删除/修改/刷新文件名、路径文件名、设置生效、刷新lnk列表
    ///   其它、其它用户、主窗口                          → Commands.Actions
    /// </summary>
    private static readonly HashSet<string> UiOnly = new(StringComparer.OrdinalIgnoreCase)
    {
        "开始"
    };

    public static bool IsImplemented(string name) =>
        AssocNames.Contains(name)
        || DetoxNames.Contains(name)
        || UninstallNames.Contains(name)
        || PopupNames.Contains(name)
        || Repairs.Contains(name)
        || Commands.Contains(name)
        || WellKnownActions.Map.ContainsKey(name)
        || UiOnly.Contains(name);

    public sealed record Stat(int Total, int Implemented, List<string> Missing);

    public static Stat Compute()
    {
        var all = Features.All;
        var missing = new List<string>();
        int implemented = 0;
        void Count(Feature f)
        {
            if (IsImplemented(f.Name)) implemented++;
            else missing.Add(f.Name);
        }
        foreach (var f in all) Count(f);
        return new Stat(all.Count, implemented, missing);
    }
}
