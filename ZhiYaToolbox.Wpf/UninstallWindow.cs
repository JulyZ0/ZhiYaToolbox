using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using ZhiYaToolbox.UI;

namespace ZhiYaToolbox;

/// <summary>程序卸载窗口：列出已安装程序，选中后可启动其卸载程序。</summary>
public sealed class UninstallWindow : Window
{
    private readonly ListBox _list = new();
    private readonly TextBlock _hint = Ui.Muted("正在读取卸载列表…");

    public UninstallWindow()
    {
        Title = "程序卸载";
        Width = 820;
        Height = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Ui.B("PageBrush");
        Foreground = Ui.B("TextBrush");

        var root = new StackPanel { Margin = new Thickness(18) };

        _list.Height = 400;
        _list.Margin = new Thickness(0, 0, 0, 10);
        _list.DisplayMemberPath = "Display";

        var buttons = new WrapPanel();
        var uninstall = new Button
        {
            Content = "卸载所选",
            Style = (Style)Application.Current.Resources["PrimaryButton"],
            Margin = new Thickness(0, 0, 8, 8)
        };
        uninstall.Click += (_, _) => DoUninstall();
        buttons.Children.Add(uninstall);

        var refresh = new Button
        {
            Content = "刷新",
            Style = (Style)Application.Current.Resources["GhostButton"],
            Margin = new Thickness(0, 0, 8, 8)
        };
        refresh.Click += (_, _) => Load();
        buttons.Children.Add(refresh);

        root.Children.Add(_list);
        root.Children.Add(buttons);
        root.Children.Add(_hint);
        Content = root;

        Load();
    }

    private sealed record Row(string Display, Commands.UninstallEntry Entry);

    private void Load()
    {
        _list.Items.Clear();
        List<Commands.UninstallEntry> entries;
        try { entries = Commands.ListUninstall(); }
        catch (Exception ex)
        {
            _hint.Text = "读取失败：" + ex.Message;
            return;
        }

        foreach (var e in entries)
            _list.Items.Add(new Row(
                $"{e.Name}   {(string.IsNullOrEmpty(e.Version) ? "" : "v" + e.Version)}"
                + $"   {(string.IsNullOrEmpty(e.Publisher) ? "" : "· " + e.Publisher)}",
                e));

        _hint.Text = $"已列出 {entries.Count} 个程序。选中一项后点「卸载所选」会调用其自带卸载程序。";
    }

    private void DoUninstall()
    {
        if (_list.SelectedItem is not Row row) { _hint.Text = "请先在列表中选择一个程序。"; return; }

        var ok = MessageBox.Show(
            $"即将启动卸载程序：\n\n{row.Entry.Name}\n{row.Entry.Uninstall}\n\n继续？",
            "确认卸载", MessageBoxButton.OKCancel, MessageBoxImage.Warning,
            MessageBoxResult.Cancel);
        if (ok != MessageBoxResult.OK) return;

        if (Commands.RunUninstall(row.Entry, out var msg))
        {
            _hint.Text = msg + "　（完成后点「刷新」更新列表）";
            AppState.Current.Report("卸载：" + msg, StatusKind.Success);
        }
        else
        {
            _hint.Text = msg;
            AppState.Current.Report("卸载失败：" + msg, StatusKind.Error);
        }
    }
}
