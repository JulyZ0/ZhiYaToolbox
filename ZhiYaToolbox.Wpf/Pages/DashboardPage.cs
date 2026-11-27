using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using ZhiYaToolbox.UI;

namespace ZhiYaToolbox.Pages;

public static class DashboardPage
{
    public static UIElement Create()
    {
        var view = Ui.Shell("概览", "一眼看清系统状态与可执行动作。破坏性操作默认只预览。",
                            out var host);

        int procCount = 0;
        try { procCount = Process.GetProcesses().Length; } catch { }
        int cleanable = 0;
        try { cleanable = ProcessGuard.Preview().Count; } catch { }

        host.Children.Add(Ui.CardGrid(new List<UIElement>
        {
            Ui.StatTile(procCount.ToString(), "运行中进程", "含系统进程", "\uE9D9", "GreenBrush"),
            Ui.StatTile(cleanable.ToString(), "可清理进程", "不在白名单内", "\uE74D", "AmberBrush"),
            Ui.StatTile(Features.All.Count.ToString(), "已登记功能", "见功能清单", "\uE8A5", "GreenBrush"),
        }, 3));

        host.Children.Add(Ui.Section("快捷操作"));
        var quick = new WrapPanel();
        // 只放确实有实现的入口。之前列表里有个「临时目录」在原程序里并不存在，
        // FirstOrDefault 返回 null 后被静默跳过，等于少了一个按钮。
        foreach (var name in new[] { "控制面板", "事件查看器", "打开注册表", "磁盘管理实用程序",
                                     "任务管理器", "磁盘清理" })
        {
            var f = Features.All.FirstOrDefault(x => x.Name == name);
            if (f == null) continue;
            var btn = new Button
            {
                Style = (Style)Application.Current.Resources["GhostButton"],
                Margin = new Thickness(0, 0, 8, 8),
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = f.Glyph,
                            FontFamily = new System.Windows.Media.FontFamily("Segoe Fluent Icons"),
                            FontSize = 13,
                            Margin = new Thickness(0, 0, 8, 0),
                            VerticalAlignment = VerticalAlignment.Center
                        },
                        new TextBlock { Text = f.Name, FontSize = 13 }
                    }
                }
            };
            var captured = f;
            btn.Click += (_, _) => FeatureRunner.Run(captured);
            quick.Children.Add(btn);
        }
        if (quick.Children.Count == 0)
        {
            foreach (var f2 in Features.InSection(Features.Toolbox)
                                       .Where(x => x.Tier == RiskTier.Green)
                                       .Take(6))
            {
                var b2 = new Button
                {
                    Style = (Style)Application.Current.Resources["GhostButton"],
                    Content = f2.Name,
                    Margin = new Thickness(0, 0, 8, 8)
                };
                var cap2 = f2;
                b2.Click += (_, _) => FeatureRunner.Run(cap2);
                quick.Children.Add(b2);
            }
        }
        host.Children.Add(Ui.Card(quick, new Thickness(16, 12, 16, 6)));

        host.Children.Add(Ui.Section("环境"));
        var info = new StackPanel();
        info.Children.Add(Row("操作系统", Environment.OSVersion.VersionString));
        info.Children.Add(Row("运行时", $".NET {Environment.Version}"));
        info.Children.Add(Row("配置存储", ConfigStore.Current.StoreDescription));
        info.Children.Add(Row("dry-run", AppState.Current.DryRun ? "开启" : "关闭"));
        host.Children.Add(Ui.Card(info));

        return view;
    }

    private static UIElement Row(string k, string v)
    {
        var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
        g.ColumnDefinitions.Add(new ColumnDefinition
        { Width = new GridLength(1, GridUnitType.Star) });

        var a = Ui.Muted(k);
        var b = new TextBlock
        {
            Text = v,
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
            Foreground = Ui.B("TextBrush")
        };
        Grid.SetColumn(a, 0);
        Grid.SetColumn(b, 1);
        g.Children.Add(a);
        g.Children.Add(b);
        return g;
    }
}
