using System.Collections.Generic;

namespace ZhiYaToolbox;

/// <summary>
/// 手写补充的功能项（不被 features_gen.py 覆盖）。
///
/// 原程序界面只枚举出 353 项，其中"修复"类动作偏少；这里补上重写版自己
/// 实现、原程序没有的 11 个真实系统修复 / 清理动作。全部落在
/// <see cref="Repairs"/> 里，支持 dry-run。
/// </summary>
public static partial class Features
{
    public static readonly List<Feature> Extra = new()
    {
        new(Features.Repair, "服务与驱动", "修复任务栏", RiskTier.Amber,
            "清除任务栏锁定策略并重启资源管理器", "\uE8B9"),
        new(Features.Repair, "服务与驱动", "修复音频服务", RiskTier.Amber,
            "AudioSrv / AudioEndpointBuilder 恢复自动启动", "\uE9D9"),
        new(Features.Repair, "服务与驱动", "修复打印服务", RiskTier.Amber,
            "Spooler 恢复自动启动并清空卡住的打印队列", "\uE749"),
        new(Features.Repair, "服务与驱动", "修复Windows更新服务", RiskTier.Amber,
            "wuauserv / BITS / cryptsvc 恢复自动启动", "\uE9D9"),
        new(Features.Repair, "服务与驱动", "修复时间同步", RiskTier.Amber,
            "w32time 恢复自动启动并重新同步时间", "\uE917"),
        new(Features.Repair, "常用目录", "修复字体缓存", RiskTier.Amber,
            "停止字体缓存服务并清理缓存文件", "\uE8D2"),
        new(Features.Repair, "常用目录", "修复缩略图缓存", RiskTier.Amber,
            "删除 thumbcache 后由资源管理器重建", "\uEB9F"),
        new(Features.Repair, "系统组件", "修复UAC设置", RiskTier.Amber,
            "恢复 UAC 开启与默认提示级别", "\uE72E"),
        new(Features.Repair, "显示与外观", "修复自动播放", RiskTier.Amber,
            "解除自动播放被策略禁用", "\uE768"),
        new(Features.Repair, "系统组件", "修复搜索", RiskTier.Amber,
            "WSearch 恢复自动启动并清理搜索策略", "\uE721"),
        new(Features.Repair, "清理", "清理临时文件", RiskTier.Green,
            "预览并清理用户临时目录中的过期文件", "\uE74D"),
    };
}
