using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ZhiYaToolbox.UI;

namespace ZhiYaToolbox.Pages;

/// <summary>
/// 防护页：弹窗/截图开关 + 拦截规则 + **解毒**（进程 / 启动项 / 服务）。
///
/// 与原程序的关键差异：
///  · 不自动全杀，先出可勾选清单并标注风险与签名
///  · 默认只勾选"无签名且位于临时/用户目录"的进程
///  · 服务只停止+禁用，永不删除
///  · 执行前备份，可回滚
/// </summary>
public static class ShieldPage
{
    private static List<DetoxItem> _items = new();
    private static StackPanel? _host;
    private static TextBlock? _status;
    private static bool _loaded;

    public static UIElement Create()
    {
        var cfg = ConfigStore.Current;
        var view = Ui.Shell("防护",
            "弹窗与截图拦截开关、拦截规则管理，以及按风险分级的安全清理。执行前可逐项核对，拆解不删除。",
            out var host);
        _host = host;

        // ---------------- 开关 ----------------
        host.Children.Add(Ui.Section("拦截开关"));
        var switches = new StackPanel();
        switches.Children.Add(Ui.ToggleRow("弹窗拦截", "监控新窗口并按规则拦截（800 毫秒一轮）",
            cfg.GetBool("弹窗拦截"), v =>
            {
                cfg.SetBool("弹窗拦截", v);
                cfg.Save();
                PopupBlocker.SyncWithConfig();
                AppState.Current.Report(v ? "弹窗拦截已开启。" : "弹窗拦截已关闭。",
                    v ? StatusKind.Success : StatusKind.Info);
                RefreshRules();
            }));
        switches.Children.Add(Ui.ToggleRow("强力模式", "按广告特征扩大匹配范围（可能影响正常窗口）",
            cfg.GetBool("强力模式"), v =>
            {
                cfg.SetBool("强力模式", v);
                cfg.Save();
                AppState.Current.Report(v ? "强力模式已开启：命中常见广告特征即拦截。"
                                           : "强力模式已关闭。",
                    v ? StatusKind.Warning : StatusKind.Info);
            }));
        switches.Children.Add(Ui.ToggleRow("截图拦截", "阻止截屏工具抓取本程序窗口（Win10 2004+）",
            cfg.GetBool("截图拦截"), v =>
            {
                cfg.SetBool("截图拦截", v);
                cfg.Save();
                var w = Application.Current.MainWindow;
                var h = w == null ? IntPtr.Zero
                    : new System.Windows.Interop.WindowInteropHelper(w).Handle;
                var msg = PopupBlocker.ApplyCaptureProtection(h, v);
                AppState.Current.Report("截图拦截：" + msg, StatusKind.Success);
            }));
        host.Children.Add(Ui.Card(switches));

        // ---------------- 拦截规则 ----------------
        host.Children.Add(Ui.Section("拦截规则"));
        host.Children.Add(BuildRulesPanel());

        // ---------------- 拦截日志 ----------------
        host.Children.Add(Ui.Section("拦截记录"));
        host.Children.Add(BuildLogPanel());

        // ---------------- 解毒 ----------------
        host.Children.Add(Ui.Section("解毒"));
        host.Children.Add(BuildToolbar());
        host.Children.Add(BuildRiskLegend());
        _status = Ui.Muted("尚未扫描。点「重新扫描」开始。");
        _status.Margin = new Thickness(2, 6, 0, 10);
        host.Children.Add(_status);

        var lists = new StackPanel();
        lists.Name = "DetoxLists";
        host.Children.Add(lists);

        if (!_loaded)
        {
            _loaded = true;
            Scan();
        }
        else
        {
            Render();
        }
        return view;
    }

    // ---------------------------------------------------------------- 工具条

    private static UIElement BuildToolbar()
    {
        var panel = new WrapPanel();

        void Add(string text, bool primary, Action act)
        {
            var b = new Button
            {
                Content = text,
                Style = (Style)Application.Current.Resources[
                    primary ? "PrimaryButton" : "GhostButton"],
                Margin = new Thickness(0, 0, 8, 8)
            };
            b.Click += (_, _) => act();
            panel.Children.Add(b);
        }

        Add("重新扫描", true, Scan);
        Add("全选高风险", false, () =>
        {
            foreach (var i in _items)
                if (!i.Protected) i.Selected = i.Risk == RiskLevel.High;
            Render();
        });
        Add("全不选", false, () =>
        {
            foreach (var i in _items) i.Selected = false;
            Render();
        });
        Add("执行所选", false, () => Execute(dryRun: AppState.Current.DryRun));
        Add("打开日志目录", false, () =>
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Detox.DataDir}\"")
                { UseShellExecute = true })?.Dispose();
            }
            catch { }
        });
        Add("回滚启动项", false, Rollback);

        return Ui.Card(panel, new Thickness(16, 12, 16, 6));
    }

    private static UIElement BuildRiskLegend()
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 0, 0, 6) };
        sp.Children.Add(new TextBlock { Text = "风险：", FontSize = 12, Foreground = Ui.B("MutedBrush"), VerticalAlignment = VerticalAlignment.Center });
        sp.Children.Add(new Border { Child = Ui.Pill("高 无签名+临时目录", "RedBrush"), Margin = new Thickness(0, 0, 6, 0) });
        sp.Children.Add(new Border { Child = Ui.Pill("中 无签名/位置可疑", "AmberBrush"), Margin = new Thickness(0, 0, 6, 0) });
        sp.Children.Add(new Border { Child = Ui.Pill("低 已签名/受保护", "GreenBrush") });
        return sp;
    }

    // ---------------------------------------------------------------- 规则面板

    private static StackPanel? _ruleHost;
    private static TextBlock? _ruleStat;
    private static int _selectedRule = -1;

    private static UIElement BuildRulesPanel()
    {
        var sp = new StackPanel();

        var bar = new WrapPanel();

        void Btn(string text, Action act, bool primary = false)
        {
            var b = new Button
            {
                Content = text,
                Style = (Style)Application.Current.Resources[
                    primary ? "PrimaryButton" : "GhostButton"],
                Margin = new Thickness(0, 0, 8, 8)
            };
            b.Click += (_, _) => { act(); RefreshRules(); };
            bar.Children.Add(b);
        }

        Btn("拦截前台窗口", CaptureForeground, primary: true);

        Btn("新建规则", () =>
        {
            var w = new RuleEditWindow { Owner = Application.Current.MainWindow };
            if (w.ShowDialog() != true) return;
            AppState.Current.Report(PopupBlocker.AddRule(w.Result), StatusKind.Success);
            _selectedRule = PopupBlocker.Rules.Count - 1;
        });

        Btn("编辑所选", () =>
        {
            var rule = SelectedRule();
            if (rule == null) { WarnEmpty(); return; }
            var w = new RuleEditWindow(rule) { Owner = Application.Current.MainWindow };
            if (w.ShowDialog() != true) return;
            AppState.Current.Report(PopupBlocker.UpdateAt(_selectedRule, w.Result),
                                    StatusKind.Success);
        });

        Btn("启用 / 停用", () =>
        {
            var rule = SelectedRule();
            if (rule == null) { WarnEmpty(); return; }
            AppState.Current.Report(
                PopupBlocker.SetEnabled(_selectedRule, !rule.Enabled), StatusKind.Success);
        });

        Btn("切换动作", () =>
        {
            if (SelectedRule() == null) { WarnEmpty(); return; }
            AppState.Current.Report(PopupBlocker.ToggleAction(_selectedRule),
                                    StatusKind.Success);
        });

        Btn("上移", () =>
        {
            if (SelectedRule() == null) { WarnEmpty(); return; }
            AppState.Current.Report(PopupBlocker.Move(_selectedRule, -1), StatusKind.Success);
            _selectedRule = Math.Max(0, _selectedRule - 1);
        });

        Btn("下移", () =>
        {
            if (SelectedRule() == null) { WarnEmpty(); return; }
            AppState.Current.Report(PopupBlocker.Move(_selectedRule, +1), StatusKind.Success);
            _selectedRule = Math.Min(PopupBlocker.Rules.Count - 1, _selectedRule + 1);
        });

        Btn("删除所选", () =>
        {
            if (SelectedRule() == null) { WarnEmpty(); return; }
            AppState.Current.Report(PopupBlocker.RemoveAt(_selectedRule), StatusKind.Success);
            _selectedRule = -1;
        });

        Btn("清空规则", () =>
        {
            if (MessageBox.Show("确定清空全部拦截规则？", "确认",
                                MessageBoxButton.OKCancel, MessageBoxImage.Warning,
                                MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
            PopupBlocker.Clear();
            _selectedRule = -1;
            AppState.Current.Report("规则已清空。", StatusKind.Success);
        });

        Btn("立即扫描一次", () =>
        {
            var acted = PopupBlocker.Scan();
            AppState.Current.Report(acted.Count == 0
                ? "本次扫描未发现需要拦截的窗口。"
                : $"已拦截 {acted.Count} 个窗口：" + string.Join("；", acted.Take(3)),
                acted.Count == 0 ? StatusKind.Info : StatusKind.Success);
        });

        Btn("预演扫描", Preview);

        Btn("导入规则", ImportRules);

        Btn("导出规则", ExportRules);

        Btn("打开规则文件", () =>
        {
            try
            {
                PopupBlocker.Save();
                Process.Start(new ProcessStartInfo("explorer.exe",
                    $"/select,\"{PopupBlocker.RulePath}\"") { UseShellExecute = true })
                    ?.Dispose();
            }
            catch (Exception ex)
            {
                AppState.Current.Report("打开失败：" + ex.Message, StatusKind.Error);
            }
        });

        sp.Children.Add(bar);

        _ruleStat = Ui.Muted("");
        _ruleStat.Margin = new Thickness(2, 0, 0, 8);
        sp.Children.Add(_ruleStat);

        _ruleHost = new StackPanel();
        sp.Children.Add(_ruleHost);

        RefreshRules();
        return Ui.Card(sp);
    }

    private static PopupRule? SelectedRule()
    {
        var rules = PopupBlocker.Rules;
        return _selectedRule >= 0 && _selectedRule < rules.Count ? rules[_selectedRule] : null;
    }

    private static void WarnEmpty() =>
        AppState.Current.Report("请先在列表中选中一条规则。", StatusKind.Warning);

    private static void CaptureForeground()
    {
        var msg = PopupBlocker.AddFromForeground();
        AppState.Current.Report(msg, StatusKind.Success);
        _selectedRule = PopupBlocker.Rules.Count - 1;
    }

    private static void Preview()
    {
        var hits = PopupBlocker.Probe(force: true, includeSkipped: true);
        var toAct = hits.Where(h => h.Act).ToList();
        var skipped = hits.Count(h => h.Skipped);

        var lines = new List<string>
        {
            $"预演：可见顶层窗口 {hits.Count} 个，会命中 {toAct.Count} 个，受保护跳过 {skipped} 个",
            ""
        };
        foreach (var h in toAct.Take(30))
            lines.Add($"[命中] {h.Process} · {h.Title}　→ "
                      + (h.Action == "close" ? "关闭" : "隐藏") + $"　{h.Reason}");
        if (toAct.Count > 30) lines.Add($"… 其余 {toAct.Count - 30} 个命中项省略");

        if (skipped > 0)
        {
            lines.Add("");
            lines.Add("— 受保护 / 系统窗口（不会拦截）—");
            foreach (var h in hits.Where(x => x.Skipped).Take(12))
                lines.Add($"[跳过] {h.Process} · {h.Title}　{h.Reason}");
        }

        SetLog(lines);
        AppState.Current.Report(toAct.Count == 0
            ? $"预演完成：{hits.Count} 个窗口都不需要拦截。"
            : $"预演完成：将拦截 {toAct.Count} 个窗口（未执行）。",
            toAct.Count == 0 ? StatusKind.Info : StatusKind.Warning);
    }

    private static void ImportRules()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "导入拦截规则",
            Filter = "规则文件 (*.json)|*.json|所有文件 (*.*)|*.*",
            InitialDirectory = Path.GetDirectoryName(PopupBlocker.RulePath) ?? ""
        };
        if (dlg.ShowDialog() != true) return;
        AppState.Current.Report(PopupBlocker.Import(dlg.FileName, replace: false),
                                StatusKind.Success);
    }

    private static void ExportRules()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "导出拦截规则",
            Filter = "规则文件 (*.json)|*.json",
            FileName = $"popup-rules-{DateTime.Now:yyyyMMdd-HHmm}.json"
        };
        if (dlg.ShowDialog() != true) return;
        AppState.Current.Report(PopupBlocker.Export(dlg.FileName), StatusKind.Success);
    }

    private static void RefreshRules()
    {
        if (_ruleHost == null) return;
        _ruleHost.Children.Clear();

        var rules = PopupBlocker.Rules;
        if (_selectedRule >= rules.Count) _selectedRule = -1;

        if (rules.Count == 0)
        {
            _ruleHost.Children.Add(Ui.Muted("还没有规则。点「拦截前台窗口」可以把当前窗口的进程一键加入。"));
        }

        for (int i = 0; i < rules.Count; i++)
            _ruleHost.Children.Add(RuleRow(i, rules[i]));

        if (_ruleStat != null)
        {
            bool running = PopupBlocker.IsRunning;
            int enabled = rules.Count(r => r.Enabled);
            var sb = new System.Text.StringBuilder();
            sb.Append($"规则 {rules.Count} 条（启用 {enabled}）　·　引擎{(running ? "运行中" : "已停止")}");
            sb.Append($"　·　本次启动已拦截 {PopupBlocker.BlockedToday} 次");
            if (PopupBlocker.StartedAt.HasValue)
                sb.Append($"　·　启动于 {PopupBlocker.StartedAt:HH:mm:ss}");
            if (!string.IsNullOrEmpty(PopupBlocker.LastEvent))
                sb.Append("　·　最近：" + PopupBlocker.LastEvent);
            _ruleStat.Text = sb.ToString();
        }
    }

    private static UIElement RuleRow(int index, PopupRule rule)
    {
        bool selected = index == _selectedRule;
        var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var cb = new CheckBox
        {
            IsChecked = rule.Enabled,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
            Style = (Style)Application.Current.Resources["ListCheck"],
            ToolTip = "启用 / 停用这条规则"
        };
        cb.Checked += (_, _) =>
        {
            PopupBlocker.SetEnabled(index, true);
            _selectedRule = index;
            RefreshRules();
        };
        cb.Unchecked += (_, _) =>
        {
            PopupBlocker.SetEnabled(index, false);
            _selectedRule = index;
            RefreshRules();
        };
        Grid.SetColumn(cb, 0);
        g.Children.Add(cb);

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock
        {
            Text = rule.TargetText,
            FontSize = 13,
            Foreground = Ui.B(rule.Enabled ? "TextBrush" : "MutedBrush")
        });
        if (!string.IsNullOrWhiteSpace(rule.Note))
            text.Children.Add(Ui.Muted(rule.Note));
        Grid.SetColumn(text, 1);
        g.Children.Add(text);

        var pill = Ui.Pill(rule.ActionText, rule.Action == "close" ? "AmberBrush" : "GreenBrush");
        pill.Margin = new Thickness(8, 0, 8, 0);
        Grid.SetColumn(pill, 2);
        g.Children.Add(pill);

        var ops = new StackPanel { Orientation = Orientation.Horizontal };
        ops.Children.Add(MiniButton("编辑", () =>
        {
            var w = new RuleEditWindow(rule) { Owner = Application.Current.MainWindow };
            if (w.ShowDialog() != true) return;
            AppState.Current.Report(PopupBlocker.UpdateAt(index, w.Result), StatusKind.Success);
            _selectedRule = index;
            RefreshRules();
        }));
        ops.Children.Add(MiniButton("删除", () =>
        {
            AppState.Current.Report(PopupBlocker.RemoveAt(index), StatusKind.Success);
            _selectedRule = -1;
            RefreshRules();
        }));
        Grid.SetColumn(ops, 3);
        g.Children.Add(ops);

        var card = new Border
        {
            Child = g,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 2, 0, 2),
            Background = selected ? Ui.B("NavCheckBrush") : Ui.B("TileBrush"),
            BorderBrush = selected ? Ui.B("AccentBrush") : Brushes.Transparent,
            BorderThickness = new Thickness(1)
        };
        card.MouseLeftButtonUp += (_, _) =>
        {
            _selectedRule = index;
            RefreshRules();
        };
        return card;
    }

    private static Button MiniButton(string text, Action act)
    {
        var b = new Button
        {
            Content = text,
            Style = (Style)Application.Current.Resources["GhostButton"],
            Padding = new Thickness(10, 4, 10, 4),
            FontSize = 12,
            Margin = new Thickness(4, 0, 0, 0)
        };
        b.Click += (_, _) => act();
        return b;
    }

    // ---------------------------------------------------------------- 日志面板

    private static TextBox? _logBox;

    private static UIElement BuildLogPanel()
    {
        var sp = new StackPanel();

        var bar = new WrapPanel();
        void Btn(string text, Action act, bool primary = false)
        {
            var b = new Button
            {
                Content = text,
                Style = (Style)Application.Current.Resources[
                    primary ? "PrimaryButton" : "GhostButton"],
                Margin = new Thickness(0, 0, 8, 8)
            };
            b.Click += (_, _) => act();
            bar.Children.Add(b);
        }

        Btn("刷新日志", LoadLog, primary: true);
        Btn("预演扫描", Preview);
        Btn("清空今日记录", () =>
        {
            try
            {
                if (File.Exists(PopupBlocker.TodayLog)) File.Delete(PopupBlocker.TodayLog);
                AppState.Current.Report("今日拦截日志已清空。", StatusKind.Success);
            }
            catch (Exception ex)
            {
                AppState.Current.Report("清空失败：" + ex.Message, StatusKind.Error);
            }
            LoadLog();
        });
        Btn("打开日志目录", () =>
        {
            try
            {
                Directory.CreateDirectory(PopupBlocker.LogDir);
                Process.Start(new ProcessStartInfo("explorer.exe",
                    $"\"{PopupBlocker.LogDir}\"") { UseShellExecute = true })?.Dispose();
            }
            catch { }
        });
        sp.Children.Add(bar);

        _logBox = new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Height = 170,
            FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
            FontSize = 12,
            Padding = new Thickness(10, 8, 10, 8),
            BorderThickness = new Thickness(0),
            Background = Ui.B("TileBrush"),
            Foreground = Ui.B("TextBrush")
        };
        sp.Children.Add(_logBox);

        LoadLog();
        return Ui.Card(sp);
    }

    private static void SetLog(IEnumerable<string> lines)
    {
        if (_logBox == null) return;
        _logBox.Text = string.Join(Environment.NewLine, lines);
        _logBox.ScrollToEnd();
    }

    private static void LoadLog()
    {
        var lines = PopupBlocker.ReadLog(80);
        if (lines.Count == 0)
            SetLog(new[] { "今天还没有拦截记录。开启「弹窗拦截」并命中规则后，这里会按时间列出每次动作。" });
        else
            SetLog(lines);
    }

    // ---------------------------------------------------------------- 扫描

    private static void Scan()
    {
        if (_status != null) _status.Text = "扫描中…";
        _items = new List<DetoxItem>();
        try { _items.AddRange(Detox.ScanProcesses()); } catch (Exception e) { Note("进程扫描失败：" + e.Message); }
        try { _items.AddRange(Detox.ScanStartup()); } catch (Exception e) { Note("启动项扫描失败：" + e.Message); }
        try { _items.AddRange(Detox.ScanServices()); } catch (Exception e) { Note("服务扫描失败：" + e.Message); }
        Render();
    }

    private static void Note(string s)
    {
        if (_status != null) _status.Text = s;
    }

    // ---------------------------------------------------------------- 渲染

    private static void Render()
    {
        var host = _host;
        if (host == null) return;
        var lists = host.Children.OfType<StackPanel>()
                         .FirstOrDefault(x => x.Name == "DetoxLists");
        if (lists == null) return;
        lists.Children.Clear();

        int high = _items.Count(i => i.Risk == RiskLevel.High && !i.Protected);
        int selected = _items.Count(i => i.Selected && !i.Protected);

        if (_status != null)
        {
            _status.Text = $"共 {_items.Count} 项（高风险 {high}，已勾选 {selected}）"
                         + (AppState.Current.DryRun ? "　·　dry-run 开启：执行只预览" : "");
        }

        lists.Children.Add(Section(DetoxKind.Process, "进程"));
        lists.Children.Add(Section(DetoxKind.Startup, "启动项"));
        lists.Children.Add(Section(DetoxKind.Service, "服务（仅停止+禁用，不删除）"));
    }

    private static UIElement Section(DetoxKind kind, string title)
    {
        var list = _items.Where(i => i.Kind == kind).ToList();
        var box = new StackPanel();

        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 12, 0, 6) };
        head.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = Ui.B("TextBrush")
        });
        head.Children.Add(new TextBlock
        {
            Text = $"   {list.Count} 项",
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Ui.B("MutedBrush")
        });
        box.Children.Add(head);

        if (list.Count == 0)
        {
            box.Children.Add(Ui.Muted("（无）"));
            return box;
        }

        // 只显示前 60 条，避免界面过重
        foreach (var item in list.Take(60))
            box.Children.Add(Row(item));

        if (list.Count > 60)
            box.Children.Add(Ui.Muted($"… 其余 {list.Count - 60} 项已省略（执行时仍会按勾选取用）"));

        return Ui.Card(box);
    }

    private static UIElement Row(DetoxItem item)
    {
        var grid = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var cb = new CheckBox
        {
            IsChecked = item.Selected,
            IsEnabled = !item.Protected,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
            Style = (Style)Application.Current.Resources["ListCheck"]
        };
        cb.Checked += (_, _) => item.Selected = true;
        cb.Unchecked += (_, _) => item.Selected = false;
        Grid.SetColumn(cb, 0);
        grid.Children.Add(cb);

        var text = new StackPanel();
        var line1 = new StackPanel { Orientation = Orientation.Horizontal };
        line1.Children.Add(new TextBlock
        {
            Text = item.Name,
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = Ui.B("TextBrush")
        });
        line1.Children.Add(new TextBlock
        {
            Text = "   " + item.Detail,
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Ui.B("MutedBrush")
        });
        text.Children.Add(line1);

        var pathText = item.Path.Length > 90 ? item.Path[..87] + "…" : item.Path;
        text.Children.Add(new TextBlock
        {
            Text = string.IsNullOrEmpty(pathText)
                ? item.Reason
                : item.Reason + "　" + pathText
                      + (item.Signed && item.Publisher.Length > 0
                          ? "　[" + item.Publisher + "]" : ""),
            FontSize = 11.5,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = Ui.B("MutedBrush")
        });
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        var riskKey = item.Protected ? "GreenBrush"
            : item.Risk == RiskLevel.High ? "RedBrush"
            : item.Risk == RiskLevel.Medium ? "AmberBrush" : "GreenBrush";
        var pill = Ui.Pill(item.Protected ? "受保护" : item.RiskText, riskKey);
        pill.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(pill, 2);
        grid.Children.Add(pill);

        return grid;
    }

    // ---------------------------------------------------------------- 执行

    private static void Execute(bool dryRun)
    {
        var picked = _items.Where(i => i.Selected && !i.Protected).ToList();
        if (picked.Count == 0)
        {
            Note("没有勾选任何项目。");
            return;
        }

        var preview = string.Join("\n", picked.Take(20)
            .Select(i => $"[{i.KindText}] {i.Name}　{i.RiskText}风险　{i.Reason}"));
        var more = picked.Count > 20 ? $"\n… 共 {picked.Count} 项" : "";

        if (dryRun)
        {
            var r0 = Detox.Execute(picked, dryRun: true);
            MessageBox.Show(preview + more + "\n\n（dry-run：未做任何修改）",
                            "预览", MessageBoxButton.OK, MessageBoxImage.Information);
            Note($"预览 {picked.Count} 项，未执行。");
            return;
        }

        var confirm = MessageBox.Show(
            preview + more +
            "\n\n服务只会被「停止 + 禁用」，不会被删除；启动项已做备份，可回滚。\n确认执行？",
            "确认清理", MessageBoxButton.OKCancel, MessageBoxImage.Warning,
            MessageBoxResult.Cancel);
        if (confirm != MessageBoxResult.OK) { Note("已取消。"); return; }
        if (!Elevation.EnsureFor("解毒（结束进程 / 停用服务）")) { Note("已取消（缺少管理员权限）。"); return; }

        var r = Detox.Execute(picked, dryRun: false);
        Note($"{r.Summary}　日志：{Path.GetFileName(r.LogPath ?? "")}"
             + (r.BackupPath != null ? $"　备份：{Path.GetFileName(r.BackupPath)}" : ""));

        if (r.Errors.Count > 0)
            MessageBox.Show(string.Join("\n", r.Errors.Take(15)), "部分失败",
                            MessageBoxButton.OK, MessageBoxImage.Warning);

        Scan();
    }

    private static void Rollback()
    {
        var dir = new DirectoryInfo(Detox.DataDir);
        var files = dir.GetFiles("startup-*.reg")
                       .OrderByDescending(f => f.LastWriteTime).ToList();
        if (files.Count == 0) { Note("没有可用的启动项备份。"); return; }
        var f0 = files[0];
        if (MessageBox.Show($"将导入备份：\n{f0.Name}（{f0.LastWriteTime:yyyy-MM-dd HH:mm}）\n\n继续？",
                            "回滚启动项", MessageBoxButton.OKCancel,
                            MessageBoxImage.Question, MessageBoxResult.Cancel)
            != MessageBoxResult.OK) return;
        bool ok = Detox.RollbackStartup(f0.FullName, out var msg);
        MessageBox.Show(msg, "回滚", MessageBoxButton.OK,
                        ok ? MessageBoxImage.Information : MessageBoxImage.Error);
        Note("回滚：" + msg);
        Scan();
    }

    // ---------------------------------------------------------------- 公共行

}
