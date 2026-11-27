using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ZhiYaToolbox.Pages;

namespace ZhiYaToolbox;

public partial class MainWindow : Window
{
    private readonly Dictionary<string, UIElement> _pages = new();
    private string _current = Features.Dashboard;

    public MainWindow()
    {
        InitializeComponent();

        BuildNav();
        SourceInitialized += (_, _) => TitleBar.Apply(this);

        AppState.Current.Status += ShowStatus;

        // 权限提示：非管理员时给出可操作的一句话，而不是让写注册表静默失败
        if (!Elevation.IsElevated)
            AppState.Current.Report("当前非管理员运行，只读功能可用；写系统设置时会提示提权。",
                                    StatusKind.Info);

        // 启动拦截引擎（按配置）
        if (ConfigStore.Current.GetBool("弹窗拦截")) PopupBlocker.Start();

        // 截图拦截：给本窗口加防抓取
        Loaded += (_, _) =>
        {
            if (!ConfigStore.Current.GetBool("截图拦截")) return;
            var h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var r = PopupBlocker.ApplyCaptureProtection(h, true);
            AppState.Current.Report("截图拦截：" + r, StatusKind.Info);
        };

        var last = ConfigStore.Current.Get("上次分区", Features.Dashboard);
        bool known = false;
        foreach (var (name, _) in Features.Sections)
            if (name == last) { known = true; break; }
        Select(known ? last : Features.Dashboard);
    }

    private void BuildNav()
    {
        foreach (var (name, glyph) in Features.Sections)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(new TextBlock
            {
                Text = glyph,
                FontFamily = new FontFamily("Segoe Fluent Icons"),
                FontSize = 15,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            });
            content.Children.Add(new TextBlock
            {
                Text = name,
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center
            });

            var rb = new RadioButton
            {
                Content = content,
                Style = (Style)Application.Current.Resources["NavItem"],
                GroupName = "nav",
                Tag = name
            };
            rb.Checked += (_, _) => Select(name);
            NavHost.Children.Add(rb);
        }
    }

    /// <summary>跳转到指定分区（供功能按钮跨页调用）。</summary>
    public void GoTo(string section)
    {
        foreach (var child in NavHost.Children)
        {
            if (child is RadioButton rb && (string)rb.Tag == section)
            {
                if (rb.IsChecked != true) rb.IsChecked = true;
                break;
            }
        }
        Select(section);
    }

    private void Select(string name)
    {
        _current = name;
        ConfigStore.Current.Set("上次分区", name);
        ConfigStore.Current.Save();
        if (!_pages.TryGetValue(name, out var page))
        {
            page = name switch
            {
                Features.Dashboard => DashboardPage.Create(),
                Features.Repair => RepairPage.Create(),
                Features.Shield => ShieldPage.Create(),
                Features.Toolbox => ToolboxPage.Create(),
                Features.Settings => SettingsPage.Create(),
                _ => DashboardPage.Create()
            };
            _pages[name] = page;
        }
        ContentHost.Content = page;
    }

    private void ShowStatus(string message, StatusKind kind)
    {
        StatusText.Text = message;
        StatusBar.Background = kind switch
        {
            StatusKind.Success => (Brush)Application.Current.Resources["GreenBrush"],
            StatusKind.Warning => (Brush)Application.Current.Resources["AmberBrush"],
            StatusKind.Error => (Brush)Application.Current.Resources["RedBrush"],
            _ => (Brush)Application.Current.Resources["TileBrush"]
        };
        StatusText.Foreground = kind == StatusKind.Info
            ? (Brush)Application.Current.Resources["TextBrush"]
            : Brushes.White;
        StatusBar.Visibility = Visibility.Visible;
    }

    private void OnToggleTheme(object sender, RoutedEventArgs e)
    {
        ThemeManager.Toggle();
        TitleBar.Apply(this);
        _pages.Clear();
        Select(_current);
    }
}
