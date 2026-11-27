using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace ZhiYaToolbox;

public enum StatusKind { Info, Success, Warning, Error }

/// <summary>全局状态：配置、dry-run、状态栏消息。</summary>
public sealed class AppState
{
    public static AppState Current { get; } = new();

    public ConfigStore Config { get; } = ConfigStore.Current;

    public bool DryRun { get; set; } = true;

    /// <summary>
    /// 「解锁选中」的目标路径。
    /// 界面上由选择器填入，命令行由 --unlock &lt;路径&gt; 填入。
    /// </summary>
    public string? UnlockTarget { get; set; }

    /// <summary>
    /// 文件名清单类动作的参数（添加/删除/修改文件名用）。
    /// 界面上弹框输入，命令行由 --name &lt;值&gt; 填入。
    /// </summary>
    public string? NameArg { get; set; }

    public event Action<string, StatusKind>? Status;

    public void Report(string message, StatusKind kind = StatusKind.Info) =>
        Status?.Invoke(message, kind);
}

/// <summary>功能执行器：绿=直接做；黄=规格待录制；红=先预览再确认。</summary>
public static class FeatureRunner
{

    private static readonly Dictionary<string, string> AssocExtMap =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["修复bat文件关联"] = ".bat",
            ["修复cmd文件关联"] = ".cmd",
            ["修复com文件关联"] = ".com",
            ["修复exe文件关联"] = ".exe",
            ["修复lnk文件关联"] = ".lnk",
            ["修复reg文件关联"] = ".reg",
            ["修复txt文件关联"] = ".txt",
            ["修复vbs文件关联"] = ".vbs",
        };

    /// <summary>文件关联修复：直接按 Windows 关联语义实现。</summary>
    private static bool TryRunAssociation(Feature f)
    {
        var st = AppState.Current;
        if (!AssocExtMap.TryGetValue(f.Name, out var ext)) return false;
        var entry = Associations.Find(ext);
        if (entry == null) return false;

        if (!st.DryRun && !Elevation.EnsureFor(f.Name)) return true;

        var r = Associations.Repair(entry, st.DryRun);
        if (st.DryRun)
        {
            st.Report($"{f.Name}：预览 {r.Actions.Count} 项操作（dry-run 未执行）。",
                      StatusKind.Info);
            MessageBox.Show(string.Join("\n", r.Actions),
                            $"{f.Name} — 将要执行（dry-run）",
                            MessageBoxButton.OK, MessageBoxImage.Information);
            return true;
        }

        var verify = Associations.Verify(entry);
        st.Report($"{f.Name}：完成 {r.Actions.Count} 项"
                  + (r.Ok ? "，无错误。" : $"，{r.Errors.Count} 项失败。"),
                  r.Ok ? StatusKind.Success : StatusKind.Warning);
        MessageBox.Show(string.Join("\n", verify),
                        f.Name + " — 修复后状态",
                        MessageBoxButton.OK, MessageBoxImage.Information);
        return true;
    }


    private static readonly HashSet<string> DetoxNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "一键解毒", "一键超级解毒", "结束所有非系统进程", "一键优化启动项",
        "刷新启动项", "刷新进程", "解毒",
        "弹窗拦截配置管理", "弹窗拦截强力模式"
    };

    /// <summary>
    /// 解毒类按钮。
    ///
    /// 原程序「一键解毒」实测会先修复被篡改的文件关联（我们抓到的就是 .vbs：
    /// HKLM\SOFTWARE\Classes\.vbs 由 VBSFile 改回 vbsfile，Open2 显示名去掉 & ）。
    /// 所以这里先做一轮"检测 + 修复"，只对不一致的项动手；
    /// 进程/启动项/服务这些破坏性动作仍然打开面板让用户核对后执行。
    /// </summary>
    private static bool TryOpenDetox(Feature f)
    {
        if (!DetoxNames.Contains(f.Name)) return false;
        var st = AppState.Current;

        if (f.Name is "一键解毒" or "一键超级解毒" or "解毒")
        {
            try
            {
                var bulk = Associations.RepairAll(dryRun: false);
                if (bulk.Repaired.Count == 0)
                {
                    st.Report($"{f.Name}：文件关联全部正常（检查 {Associations.Table.Count} 项）。",
                              StatusKind.Success);
                }
                else
                {
                    st.Report($"{f.Name}：已修复 {string.Join(" ", bulk.Repaired)}"
                              + $"（{bulk.Repaired.Count} 项）"
                              + (bulk.Ok ? "，无错误。" : $"，{bulk.Errors.Count} 项失败。"),
                              bulk.Ok ? StatusKind.Success : StatusKind.Warning);
                }
            }
            catch (Exception ex)
            {
                st.Report($"{f.Name}：文件关联修复失败 — {ex.Message}", StatusKind.Warning);
            }
        }

        if (System.Windows.Application.Current.MainWindow is MainWindow mw)
            mw.GoTo(Features.Shield);
        st.Report($"{f.Name}：已打开解毒面板，请核对清单后执行。", StatusKind.Info);
        return true;
    }


    /// <summary>卸载类入口：打开程序卸载窗口。</summary>
    private static readonly HashSet<string> UninstallNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "程序卸载", "卸载程序", "打开系统卸载", "刷新卸载列表"
    };

    /// <summary>系统修复 / 工具命令：统一走 Repairs 与 Commands。</summary>
    private static bool TryRunAction(Feature f)
    {
        var st = AppState.Current;

        if (UninstallNames.Contains(f.Name))
        {
            var w = new UninstallWindow
            {
                Owner = System.Windows.Application.Current.MainWindow
            };
            w.ShowDialog();
            st.Report($"{f.Name}：已打开卸载列表。", StatusKind.Info);
            return true;
        }

        Func<bool, Repairs.Outcome>? run = null;
        if (Repairs.Contains(f.Name))
            run = dry => Repairs.Run(f.Name, dry);
        else if (Commands.Contains(f.Name))
            run = dry => Commands.Run(f.Name, dry);

        if (run == null) return false;

        if (!st.DryRun && !Elevation.EnsureFor(f.Name)) return true;

        var outcome = run(st.DryRun);
        var detail = string.Join("\n", outcome.Steps.Take(24));
        if (outcome.Steps.Count > 24) detail += "\n…";

        if (st.DryRun)
        {
            MessageBox.Show(detail + "\n\n（dry-run：未做任何修改）",
                f.Name + " — 预览", MessageBoxButton.OK,
                MessageBoxImage.Information);
            st.Report($"{f.Name}：预览 {outcome.Steps.Count} 步，未执行。", StatusKind.Info);
            return true;
        }

        if (!outcome.Ok)
        {
            MessageBox.Show(detail + "\n\n错误：\n" + string.Join("\n", outcome.Errors.Take(10)),
                f.Name + " — 部分失败", MessageBoxButton.OK, MessageBoxImage.Warning);
            st.Report($"{f.Name}：{outcome.Message}", StatusKind.Warning);
            return true;
        }

        st.Report($"{f.Name}：{outcome.Message}", StatusKind.Success);
        return true;
    }


    /// <summary>弹窗拦截相关的功能按钮。</summary>
    private static bool TryRunPopup(Feature f)
    {
        var st = AppState.Current;

        if (f.Name == "拦截此程序")
        {
            var msg = PopupBlocker.AddFromForeground();
            st.Report(msg, StatusKind.Success);
            return true;
        }

        if (f.Name == "弹窗拦截强力模式")
        {
            var cfg = ConfigStore.Current;
            bool v = !cfg.GetBool("强力模式");
            cfg.SetBool("强力模式", v);
            cfg.Save();
            st.Report(v ? "强力模式已开启：按广告特征扩大拦截范围。"
                        : "强力模式已关闭。",
                      v ? StatusKind.Warning : StatusKind.Info);
            return true;
        }

        if (f.Name is "删除规则" or "规则管理" or "弹窗拦截配置管理")
        {
            if (System.Windows.Application.Current.MainWindow is MainWindow mw)
                mw.GoTo(Features.Shield);
            st.Report($"{f.Name}：已打开「防护 · 拦截规则」面板。", StatusKind.Info);
            return true;
        }

        return false;
    }

    public static void Run(Feature f)
    {
        var st = AppState.Current;
        if (TryRunPopup(f)) return;
        if (TryOpenDetox(f)) return;
        if (TryRunAction(f)) return;
        if (TryRunAssociation(f)) return;
        // 打开系统工具这类动作只依赖 WellKnownActions 表，与风险等级无关。
        // 之前只在 Green 分支里查它，导致「控制面板」「打开注册表」这些
        // 被标成 Amber 的启动器一律显示"尚未接入实现"。
        if (TryOpenWellKnown(f)) return;
        switch (f.Tier)
        {
            case RiskTier.Green:
            case RiskTier.Amber:
                st.Report($"{f.Name}：该功能尚未接入实现。", StatusKind.Warning);
                return;
            case RiskTier.Red: DoRed(f); return;
        }
    }

    /// <summary>从 WellKnownActions 表打开系统工具。命中返回 true。</summary>
    private static bool TryOpenWellKnown(Feature f)
    {
        if (!WellKnownActions.Map.TryGetValue(f.Name, out var action)) return false;
        var st = AppState.Current;
        string err;
        try { err = action(); }
        catch (Exception e) { err = e.Message; }

        if (string.IsNullOrEmpty(err))
            st.Report($"{f.Name}：已打开。", StatusKind.Success);
        else
            st.Report($"{f.Name} 失败：{err}", StatusKind.Error);
        return true;
    }

    private static void DoRed(Feature f)
    {
        var st = AppState.Current;
        var targets = ProcessGuard.Preview();
        var head = targets.Count == 0
            ? "（没有匹配的进程）"
            : string.Join("\n", targets.Take(24).Select(t => $"PID {t.Pid}\t{t.Name}"));
        var text = $"{f.Name}\n\n将影响 {targets.Count} 个进程：\n\n{head}"
                 + (targets.Count > 24 ? "\n…" : "");

        if (st.DryRun)
        {
            MessageBox.Show(text, "预览（不会执行）", MessageBoxButton.OK,
                            MessageBoxImage.Information);
            st.Report($"{f.Name}：预览 {targets.Count} 项，未执行。");
            return;
        }

        var r = MessageBox.Show(text + "\n\n确认执行？", f.Name,
                                MessageBoxButton.OKCancel, MessageBoxImage.Warning,
                                MessageBoxResult.Cancel);
        if (r != MessageBoxResult.OK)
        {
            st.Report($"{f.Name}：已取消。");
            return;
        }
        if (!Elevation.EnsureFor(f.Name)) return;
        int n = ProcessGuard.Execute(targets);
        st.Report($"{f.Name}：已结束 {n} 个进程。", StatusKind.Success);
    }
}
