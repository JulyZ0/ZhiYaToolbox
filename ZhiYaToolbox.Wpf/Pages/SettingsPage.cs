using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using ZhiYaToolbox.UI;

namespace ZhiYaToolbox.Pages;

public static class SettingsPage
{
    public static UIElement Create()
    {
        var st = AppState.Current;
        var cfg = ConfigStore.Current;
        var view = Ui.Shell("设置", "外观、行为与配置存储位置。", out var host);

        // ---- 外观 ----
        host.Children.Add(Ui.Section("外观"));
        var look = new StackPanel();
        look.Children.Add(Ui.ToggleRow("深色主题", "切换浅色 / 深色（标题栏同步）",
            ThemeManager.IsDark, v =>
            {
                ThemeManager.Apply(v);
                foreach (Window w in Application.Current.Windows) TitleBar.Apply(w);
            }));
        look.Children.Add(Ui.ToggleRow("窗口置顶", "始终显示在最前面",
            cfg.GetBool("窗口置顶"), v =>
            {
                if (Application.Current.MainWindow is { } mw) mw.Topmost = v;
                cfg.SetBool("窗口置顶", v);
                cfg.Save();
            }));
        host.Children.Add(Ui.Card(look));

        // ---- 行为 ----
        host.Children.Add(Ui.Section("行为"));
        var behavior = new StackPanel();
        behavior.Children.Add(Ui.ToggleRow("dry-run", "开启后破坏性动作只预览，不真正执行",
            st.DryRun, v =>
            {
                st.DryRun = v;
                st.Report(v ? "dry-run 已开启。" : "dry-run 已关闭，请谨慎操作。",
                          v ? StatusKind.Info : StatusKind.Warning);
            }));
        behavior.Children.Add(Ui.ToggleRow("开机自启", "在用户启动文件夹创建快捷方式",
            Autostart.IsEnabled(), v =>
            {
                try
                {
                    Autostart.Set(v);
                    st.Report(v ? "已加入开机自启。" : "已取消开机自启。",
                              StatusKind.Success);
                }
                catch (Exception ex)
                {
                    st.Report("设置失败：" + ex.Message, StatusKind.Error);
                }
            }));
        host.Children.Add(Ui.Card(behavior));

        // ---- 权限 ----
        host.Children.Add(Ui.Section("权限"));
        var elev = new StackPanel();
        elev.Children.Add(new TextBlock
        {
            Text = Elevation.StatusText,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = Ui.B(Elevation.IsElevated ? "GreenBrush" : "AmberBrush")
        });
        elev.Children.Add(Ui.Muted(
            "普通权限下只读功能照常可用（打开目录 / 管理单元 / 预览）。"
            + "写 HKLM、结束他人进程、改服务时会提示提权；也可在这里手动切换。"));

        var elevBtn = new Button
        {
            Content = Elevation.IsElevated ? "以普通权限重启" : "以管理员身份重启",
            Style = (Style)Application.Current.Resources["PrimaryButton"],
            Margin = new Thickness(0, 10, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        elevBtn.Click += (_, _) =>
        {
            bool ok = Elevation.IsElevated
                ? RelaunchNormal()
                : Elevation.RelaunchElevated();
            if (ok) Application.Current.Shutdown(0);
            else st.Report("提权被取消或失败。", StatusKind.Warning);
        };
        elev.Children.Add(elevBtn);
        host.Children.Add(Ui.Card(elev));

        // ---- 配置存储 ----
        host.Children.Add(Ui.Section("配置存储"));
        var cfgPanel = new StackPanel();
        cfgPanel.Children.Add(new TextBlock
        {
            Text = cfg.StoreDescription,
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
            Foreground = Ui.B("TextBrush")
        });
        cfgPanel.Children.Add(Ui.Muted(
            "配置只保存为文件，不写注册表。"
            + "优先级：程序同级配置文件 > 用户配置目录 > 内置默认值；"
            + "在同级放置 枝桠-配置.ini 即可随程序分发固定配置。"));

        var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };

        var makeBtn = new Button
        {
            Content = "在程序目录生成配置文件",
            Style = (Style)Application.Current.Resources["GhostButton"],
            Margin = new Thickness(0, 0, 8, 8)
        };
        makeBtn.Click += (_, _) =>
        {
            if (cfg.CreateLocalFile())
                st.Report("已生成：" + cfg.LocalFilePath, StatusKind.Success);
            else
                st.Report("生成失败（目录可能不可写）。", StatusKind.Error);
        };
        buttons.Children.Add(makeBtn);

        var openBtn = new Button
        {
            Content = "打开配置目录",
            Style = (Style)Application.Current.Resources["GhostButton"],
            Margin = new Thickness(0, 0, 8, 8)
        };
        openBtn.Click += (_, _) =>
        {
            var dir = System.IO.Path.GetDirectoryName(cfg.ConfigFilePath)!;
            try { System.IO.Directory.CreateDirectory(dir); } catch { }
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"")
                { UseShellExecute = true })?.Dispose();
            }
            catch { }
        };
        buttons.Children.Add(openBtn);

        cfgPanel.Children.Add(buttons);
        host.Children.Add(Ui.Card(cfgPanel));

        // ---- 关于 ----
        host.Children.Add(Ui.Section("关于"));
        host.Children.Add(Ui.Card(new StackPanel
        {
            Children =
            {
                new TextBlock
                {
                    Text = "枝桠 系统工具箱",
                    FontSize = 13.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Ui.B("TextBrush")
                },
                Ui.Muted("Windows 维护工具箱：系统修复、弹窗拦截、进程清理、常用工具。")
            }
        }));

        return view;
    }

    /// <summary>用 explorer 重新拉起自身，从而丢掉管理员令牌。</summary>
    private static bool RelaunchNormal()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return false;
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{exe}\"")
            { UseShellExecute = true })?.Dispose();
            return true;
        }
        catch { return false; }
    }

}
