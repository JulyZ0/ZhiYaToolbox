using System;
using System.Linq;
using System.Windows;

namespace ZhiYaToolbox;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var args = Environment.GetCommandLineArgs();

        // 文件名清单类动作的参数通道：--name <值>
        // 让 --repair 添加文件名 / 删除文件名 / 修改文件名 可以在命令行驱动。
        int na = Array.IndexOf(args, "--name");
        if (na >= 0 && na + 1 < args.Length)
            AppState.Current.NameArg = args[na + 1];

        // 「解锁选中」的目标路径：即使走 --repair 也要能拿到
        int ulArg = Array.IndexOf(args, "--unlock");
        if (ulArg >= 0 && ulArg + 1 < args.Length)
            AppState.Current.UnlockTarget = args[ulArg + 1];

        // 自检模式：ZhiYaToolbox.exe --assoc-selftest .txt [--dry]
        int pa = Array.IndexOf(args, "--popup-add");
        if (pa >= 0)
        {
            string target = (pa + 1 < args.Length) ? args[pa + 1] : "";
            string msg;
            if (target.StartsWith("proc:", StringComparison.OrdinalIgnoreCase))
                msg = PopupBlocker.AddRule(new PopupRule
                {
                    ProcessName = target.Substring(5).Trim(),
                    Enabled = true,
                    Action = "hide",
                    Note = "命令行添加"
                });
            else if (target.StartsWith("title:", StringComparison.OrdinalIgnoreCase))
                msg = PopupBlocker.AddPattern(target.Substring(6));
            else
                msg = PopupBlocker.AddPattern(target);
            WriteOut("popup_result.txt", msg);
            ExitCli();
            return;
        }

        if (Array.IndexOf(args, "--popup-scan") >= 0)
        {
            var acted = PopupBlocker.Scan(force: true);
            var lines = new System.Collections.Generic.List<string>();
            lines.Add("rules: " + PopupBlocker.Rules.Count);
            lines.Add("acted: " + acted.Count);
            lines.AddRange(acted);
            WriteOut("popup_scan.txt", lines.ToArray());
            ExitCli();
            return;
        }

        if (Array.IndexOf(args, "--popup-probe") >= 0)
        {
            var hits = PopupBlocker.Probe(force: true, includeSkipped: true);
            var lines = new System.Collections.Generic.List<string>();
            lines.Add("rules: " + PopupBlocker.Rules.Count);
            lines.Add("windows: " + hits.Count);
            lines.Add("hit: " + hits.Count(h => h.Act));
            lines.Add("skipped: " + hits.Count(h => h.Skipped));
            lines.Add("");
            foreach (var h in hits)
                lines.Add($"{(h.Act ? "命中" : (h.Skipped ? "跳过" : "无关"))} | {h.Process} | {h.Title} | "
                          + $"{h.ClassName} | {(h.Action == "close" ? "关闭" : "隐藏")} | {h.Reason}");
            WriteOut("popup_probe.txt", lines.ToArray());
            ExitCli();
            return;
        }

        if (Array.IndexOf(args, "--popup-rules") >= 0)
        {
            var lines = new System.Collections.Generic.List<string>();
            lines.Add("path: " + PopupBlocker.RulePath);
            lines.Add("count: " + PopupBlocker.Rules.Count);
            lines.Add("");
            for (int i = 0; i < PopupBlocker.Rules.Count; i++)
            {
                var r = PopupBlocker.Rules[i];
                lines.Add($"{i}. [{(r.Enabled ? "启用" : "停用")}] 动作={r.ActionText} "
                          + $"{r.TargetText}　{r.Note}");
            }
            WriteOut("popup_rules.txt", lines.ToArray());
            ExitCli();
            return;
        }

        int px = Array.IndexOf(args, "--popup-export");
        if (px >= 0)
        {
            string path = (px + 1 < args.Length) ? args[px + 1] : PopupBlocker.RulePath;
            WriteOut("popup_result.txt", PopupBlocker.Export(path));
            ExitCli();
            return;
        }

        int pi = Array.IndexOf(args, "--popup-import");
        if (pi >= 0)
        {
            string path = (pi + 1 < args.Length) ? args[pi + 1] : "";
            bool replace = Array.IndexOf(args, "--replace") >= 0;
            WriteOut("popup_result.txt", PopupBlocker.Import(path, replace));
            ExitCli();
            return;
        }

        if (Array.IndexOf(args, "--coverage") >= 0)
        {
            var stat = FeatureCoverage.Compute();
            var lines = new System.Collections.Generic.List<string>();
            lines.Add($"total: {stat.Total}");
            lines.Add($"implemented: {stat.Implemented}");
            lines.Add($"missing: {stat.Missing.Count}");
            lines.Add($"rate: {stat.Implemented * 100.0 / Math.Max(1, stat.Total):F1}%");
            lines.Add("");
            lines.Add("## missing");
            foreach (var g in stat.Missing.GroupBy(x => x).OrderBy(g => g.Key))
                lines.Add(g.Key);
            string cp = System.IO.Path.Combine(AppContext.BaseDirectory, "coverage.txt");
            System.IO.File.WriteAllLines(cp, lines, new System.Text.UTF8Encoding(true));
            ExitCli();
            return;
        }

        int rp = Array.IndexOf(args, "--repair");
        if (rp >= 0)
        {
            string name = (rp + 1 < args.Length) ? args[rp + 1] : "";
            bool dry = Array.IndexOf(args, "--dry") >= 0;
            var lines = new System.Collections.Generic.List<string>();
            var outcome = Repairs.Contains(name)
                ? Repairs.Run(name, dry)
                : Commands.Contains(name)
                    ? Commands.Run(name, dry)
                    : new Repairs.Outcome();
            if (!Repairs.Contains(name) && !Commands.Contains(name))
                outcome.Errors.Add("未登记的动作：" + name);

            lines.Add("action: " + name);
            lines.Add("dry-run: " + dry);
            lines.Add("ok: " + outcome.Ok);
            lines.Add("");
            lines.Add("## steps");
            lines.AddRange(outcome.Steps);
            if (outcome.Errors.Count > 0)
            {
                lines.Add("");
                lines.Add("## errors");
                lines.AddRange(outcome.Errors);
            }

            string p2 = System.IO.Path.Combine(AppContext.BaseDirectory,
                                               "repair_result.log");
            System.IO.File.WriteAllLines(p2, lines, new System.Text.UTF8Encoding(true));
            ExitCli();
            return;
        }

        int dr = Array.IndexOf(args, "--detox-report");
        if (dr >= 0)
        {
            string outPath = (dr + 1 < args.Length)
                ? args[dr + 1]
                : System.IO.Path.Combine(AppContext.BaseDirectory, "detox_report.md");
            var lines = new System.Collections.Generic.List<string>();
            lines.Add("# 解毒扫描报告");
            lines.Add("");
            lines.Add("生成时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            lines.Add("");
            foreach (var (kind, name) in new[]
            {
                (DetoxKind.Process, "进程"),
                (DetoxKind.Startup, "启动项"),
                (DetoxKind.Service, "服务")
            })
            {
                var items = kind switch
                {
                    DetoxKind.Process => Detox.ScanProcesses(),
                    DetoxKind.Startup => Detox.ScanStartup(),
                    _ => Detox.ScanServices()
                };
                int high = 0, mid = 0, low = 0, sel = 0, prot = 0;
                foreach (var i in items)
                {
                    if (i.Protected) prot++;
                    else if (i.Risk == RiskLevel.High) high++;
                    else if (i.Risk == RiskLevel.Medium) mid++;
                    else low++;
                    if (i.Selected && !i.Protected) sel++;
                }
                lines.Add($"## {name}：{items.Count} 项（高 {high} / 中 {mid} / 低 {low}，"
                          + $"受保护 {prot}，默认勾选 {sel}）");
                lines.Add("");
                lines.Add("| 风险 | 名称 | 说明 | 路径 | 签名 |");
                lines.Add("|---|---|---|---|---|");
                foreach (var i in items.GetRange(0, Math.Min(items.Count, 40)))
                    lines.Add($"| {(i.Protected ? "受保护" : i.RiskText)} | {i.Name} "
                              + $"| {i.Reason} | {i.Path} | {(i.Signed ? "有" : "无")} |");
                lines.Add("");
            }
            System.IO.File.WriteAllLines(outPath, lines,
                new System.Text.UTF8Encoding(true));
            ExitCli();
            return;
        }

        // 派发自检：不执行任何动作，只判定每个功能会被哪一环接管。
        // 用来确认「控制面板」「打开注册表」这类 Amber 级启动器不会再落到"未接入"。
        if (Array.IndexOf(args, "--dispatch-audit") >= 0)
        {
            var popupNames = new System.Collections.Generic.HashSet<string>(
                StringComparer.OrdinalIgnoreCase)
            { "拦截此程序", "弹窗拦截强力模式", "弹窗拦截配置管理", "删除规则", "规则管理" };
            var detoxNames = new System.Collections.Generic.HashSet<string>(
                StringComparer.OrdinalIgnoreCase)
            {
                "一键解毒", "一键超级解毒", "结束所有非系统进程", "一键优化启动项",
                "刷新启动项", "刷新进程", "解毒",
                "弹窗拦截配置管理", "弹窗拦截强力模式"
            };
            var uninstallNames = new System.Collections.Generic.HashSet<string>(
                StringComparer.OrdinalIgnoreCase)
            { "程序卸载", "卸载程序", "打开系统卸载", "刷新卸载列表" };

            var counts = new System.Collections.Generic.Dictionary<string, int>(
                StringComparer.Ordinal);
            var problems = new System.Collections.Generic.List<string>();

            string Resolve(Feature f)
            {
                if (popupNames.Contains(f.Name)) return "popup";
                if (detoxNames.Contains(f.Name)) return "detox";
                if (uninstallNames.Contains(f.Name)) return "uninstall";
                if (Repairs.Contains(f.Name)) return "repairs";
                if (Commands.Contains(f.Name)) return "commands";
                // 与 AppState.AssocExtMap 的 8 个键一致：修复 + 扩展名 + 文件关联
                if (f.Name.StartsWith("修复", StringComparison.Ordinal)
                    && f.Name.EndsWith("文件关联", StringComparison.Ordinal))
                    return "assoc";
                if (WellKnownActions.Map.ContainsKey(f.Name)) return "wellknown";
                if (f.Tier == RiskTier.Red) return "red-confirm";
                return "NONE";
            }

            var lines = new System.Collections.Generic.List<string>();
            foreach (var f in Features.All)
            {
                var h = Resolve(f);
                counts[h] = counts.TryGetValue(h, out var c) ? c + 1 : 1;
                if (h == "NONE")
                    problems.Add($"{f.Section}/{f.Category}/[{f.Tier}] {f.Name}");
            }

            lines.Add("time: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            lines.Add("features: " + Features.All.Count);
            lines.Add("");
            lines.Add("## by handler");
            foreach (var kv in counts.OrderByDescending(x => x.Value))
                lines.Add($"  {kv.Key}: {kv.Value}");
            lines.Add("");
            lines.Add("## NONE（点击会提示尚未接入）");
            lines.AddRange(problems);
            WriteOut("dispatch_audit.log", lines.ToArray());
            ExitCli(problems.Count == 0 ? 0 : 2);
            return;
        }

        // 动作健康检查：对 Repairs/Commands 里全部动作跑一遍 dry-run，
        // 抓出"抛异常""无步骤""报错误"三类问题。不产生任何系统改动。
        if (Array.IndexOf(args, "--repair-audit") >= 0)
        {
            var lines = new System.Collections.Generic.List<string>();
            var problems = new System.Collections.Generic.List<string>();
            int total = 0, okCount = 0, failCount = 0, throwCount = 0, emptyCount = 0;
            int paramCount = 0;

            // 这些动作本身要求一个外部参数（路径 / 名字），dry-run 时没有参数
            // 就会返回一条"请指定…"的提示。这属于正常行为，不该算成"未实现"。
            var needsParam = new System.Collections.Generic.HashSet<string>(
                StringComparer.OrdinalIgnoreCase)
            {
                "解锁选中", "添加文件名", "删除文件名", "修改文件名"
            };

            // 逐条写进度：万一某个动作在 dry 阶段卡住，这个文件能指出卡在哪一条。
            // 用 AppendAllText 而不是缓冲流，保证进程被强杀时也留有痕迹。
            string progressPath = System.IO.Path.Combine(
                AppContext.BaseDirectory, "repair_audit_progress.log");
            void Progress(string text)
            {
                try
                {
                    System.IO.File.AppendAllText(progressPath,
                        $"{DateTime.Now:HH:mm:ss} {text}{Environment.NewLine}");
                }
                catch { }
            }
            try
            {
                System.IO.File.WriteAllText(progressPath,
                    $"start {DateTime.Now:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}");
            }
            catch { }

            void Aud(string kind, string name, Func<Repairs.Outcome> run)
            {
                total++;
                Progress($"[{kind}] {name}");
                try
                {
                    var o = run();

                    // 需要参数的动作：只回一条提示、没有任何步骤，是正常行为
                    if (needsParam.Contains(name) && o.Steps.Count <= 1 && o.Errors.Count > 0)
                    {
                        paramCount++;
                        Progress($"    -> needs-param ({o.Errors[0]})");
                        return;
                    }

                    if (o.Steps.Count == 0 && o.Errors.Count == 0)
                    {
                        emptyCount++;
                        problems.Add($"[{kind}] {name} → 无步骤也无错误（疑似空实现）");
                    }
                    if (o.Ok) okCount++;
                    else
                    {
                        failCount++;
                        problems.Add($"[{kind}] {name} → 报 {o.Errors.Count} 项错误");
                        foreach (var e in o.Errors.Take(3)) problems.Add("      " + e);
                    }
                    Progress($"    -> ok={o.Ok} steps={o.Steps.Count} errs={o.Errors.Count}");
                }
                catch (Exception ex)
                {
                    throwCount++;
                    problems.Add($"[{kind}] {name} → 抛异常 {ex.GetType().Name}: {ex.Message}");
                    Progress($"    -> THROW {ex.GetType().Name}: {ex.Message}");
                }
            }

            foreach (var kv in Repairs.Actions)
                Aud("repairs", kv.Key, () => Repairs.Run(kv.Key, true));
            foreach (var kv in Commands.Actions)
                Aud("commands", kv.Key, () => Commands.Run(kv.Key, true));

            lines.Add("time: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            lines.Add($"total: {total}");
            lines.Add($"ok: {okCount}");
            lines.Add($"errors: {failCount}");
            lines.Add($"throws: {throwCount}");
            lines.Add($"empty: {emptyCount}");
            lines.Add($"needs-param(正常): {paramCount}");
            lines.Add($"wellknown(未执行,仅计数): {WellKnownActions.Map.Count}");
            lines.Add("");
            lines.Add("## actions inventory");
            lines.Add($"repairs: {Repairs.Actions.Count}");
            lines.Add($"commands: {Commands.Actions.Count}");
            lines.Add($"wellknown: {WellKnownActions.Map.Count}");
            lines.Add("");
            lines.Add("## problems");
            lines.AddRange(problems);

            WriteOut("repair_audit.log", lines.ToArray());
            ExitCli();
            return;
        }

        // 解锁文件/文件夹权限：ZhiYaToolbox.exe --unlock <路径> [--dry]
        // 若同时给了 --repair，则只把路径作为参数传给动作，由 --repair 分支执行，
        // 这样 `--repair 解锁选中 --unlock <路径>` 也能工作。
        int ul = Array.IndexOf(args, "--unlock");
        if (ul >= 0 && Array.IndexOf(args, "--repair") < 0)
        {
            bool dryU = Array.IndexOf(args, "--dry") >= 0;
            string path = (ul + 1 < args.Length) ? args[ul + 1] : "";
            var o = Repairs.UnlockPath(path, dryU);
            var lines = new System.Collections.Generic.List<string>();
            lines.Add("action: 解锁选中");
            lines.Add("target: " + path);
            lines.Add("dry-run: " + dryU);
            lines.Add("ok: " + o.Ok);
            lines.Add("");
            lines.Add("## steps");
            lines.AddRange(o.Steps);
            if (o.Errors.Count > 0)
            {
                lines.Add("");
                lines.Add("## errors");
                lines.AddRange(o.Errors);
            }
            WriteOut("unlock_result.log", lines.ToArray());
            ExitCli(o.Ok ? 0 : 1);
            return;
        }

        if (Array.IndexOf(args, "--assoc-repair-all") >= 0)
        {
            bool dry = Array.IndexOf(args, "--dry") >= 0;
            var only = new System.Collections.Generic.List<string>();
            int oi = Array.IndexOf(args, "--only");
            if (oi >= 0)
                for (int i = oi + 1; i < args.Length && !args[i].StartsWith("--"); i++)
                    only.Add(args[i]);

            var bulk = Associations.RepairAll(dry, only.Count > 0 ? only : null);
            var lines = new System.Collections.Generic.List<string>();
            lines.Add("dry-run: " + dry);
            lines.Add("checked: " + Associations.Table.Count);
            lines.Add("repaired: " + bulk.Repaired.Count);
            lines.Add("already-ok: " + bulk.AlreadyOk.Count);
            lines.Add("errors: " + bulk.Errors.Count);
            lines.Add("");
            lines.Add("## already ok");
            lines.AddRange(bulk.AlreadyOk);
            lines.Add("");
            lines.Add("## repaired");
            lines.AddRange(bulk.Repaired);
            lines.Add("");
            lines.Add("## actions");
            lines.AddRange(bulk.Actions);
            if (bulk.Errors.Count > 0)
            {
                lines.Add("");
                lines.Add("## errors");
                lines.AddRange(bulk.Errors);
            }
            if (bulk.VerifyLog.Count > 0)
            {
                lines.Add("");
                lines.Add("## verify");
                lines.AddRange(bulk.VerifyLog);
            }
            WriteOut("assoc_repair_all.log", lines.ToArray());
            ExitCli();
            return;
        }

        int idx = Array.IndexOf(args, "--assoc-selftest");
        if (idx >= 0)
        {
            string ext = (idx + 1 < args.Length) ? args[idx + 1] : ".txt";
            bool dry = Array.IndexOf(args, "--dry") >= 0;
            var log = new System.Collections.Generic.List<string>();
            log.Add("target: " + ext);
            var entry = Associations.Find(ext);
            if (entry == null) log.Add("未知扩展名");
            else log.AddRange(Associations.SelfTest(entry, dry));

            string outPath = System.IO.Path.Combine(
                AppContext.BaseDirectory, "assoc_selftest.log");
            System.IO.File.WriteAllLines(outPath, log,
                new System.Text.UTF8Encoding(true));
            ExitCli();
            return;
        }

        ThemeManager.Init();
    }

    /// <summary>
    /// 命令行自检结束后直接退出。
    /// 在 OnStartup 里调用 Application.Shutdown() 时，WPF 可能还没来得及进入消息循环，
    /// 进程会变成"没有窗口但不退出"的僵尸；Environment.Exit 才可靠。
    /// </summary>
    private static void ExitCli(int code = 0) => Environment.Exit(code);

    /// <summary>把自检结果写到程序目录（UTF-8 BOM，方便记事本直接看）。</summary>
    private static void WriteOut(string fileName, params string[] lines) =>
        System.IO.File.WriteAllLines(
            System.IO.Path.Combine(AppContext.BaseDirectory, fileName),
            lines, new System.Text.UTF8Encoding(true));
}

/// <summary>明暗主题切换：替换主题字典（必须追加到最后，否则会被默认字典覆盖）。</summary>
public static class ThemeManager
{
    private static ResourceDictionary? _current;

    public static bool IsDark { get; private set; }

    public static void Init()
    {
        var v = ConfigStore.Current.Get("主题", "跟随系统");
        bool dark = v switch
        {
            "深色" => true,
            "浅色" => false,
            _ => IsSystemDark()
        };
        Apply(dark, persist: false);
    }

    public static bool IsSystemDark()
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return Convert.ToInt32(k?.GetValue("AppsUseLightTheme") ?? 1) == 0;
        }
        catch { return false; }
    }

    public static void Apply(bool dark, bool persist = true)
    {
        IsDark = dark;
        var app = Application.Current.Resources;

        // 1) 移除旧的主题字典（含 App.xaml 预合并的那个）
        for (int i = app.MergedDictionaries.Count - 1; i >= 0; i--)
        {
            var src = app.MergedDictionaries[i].Source?.OriginalString ?? "";
            if (src.IndexOf("Themes/", StringComparison.OrdinalIgnoreCase) >= 0)
                app.MergedDictionaries.RemoveAt(i);
        }
        if (_current != null && app.MergedDictionaries.Contains(_current))
            app.MergedDictionaries.Remove(_current);

        // 2) 追加到最后，确保优先级高于 App.xaml 内的样式
        var dict = new ResourceDictionary
        {
            Source = new Uri(dark ? "Themes/Dark.xaml" : "Themes/Light.xaml",
                             UriKind.Relative)
        };
        app.MergedDictionaries.Add(dict);
        _current = dict;

        if (persist)
        {
            ConfigStore.Current.Set("主题", dark ? "深色" : "浅色");
            ConfigStore.Current.Save();
        }

        foreach (Window w in Application.Current.Windows) TitleBar.Apply(w);
    }

    public static void Toggle() => Apply(!IsDark);
}
