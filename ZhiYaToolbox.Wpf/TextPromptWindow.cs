using System.Windows;
using System.Windows.Controls;
using ZhiYaToolbox.UI;

namespace ZhiYaToolbox;

/// <summary>单行文本输入对话框。</summary>
public sealed class TextPromptWindow : Window
{
    private readonly TextBox _box = new();
    public string Value => _box.Text.Trim();

    public TextPromptWindow(string title, string prompt)
    {
        Title = title;
        Width = 460;
        Height = 190;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Ui.B("PageBrush");
        Foreground = Ui.B("TextBrush");

        var root = new StackPanel { Margin = new Thickness(18) };
        root.Children.Add(new TextBlock
        {
            Text = prompt,
            Margin = new Thickness(0, 0, 0, 8),
            Foreground = Ui.B("TextBrush")
        });
        _box.Padding = new Thickness(6, 4, 6, 4);
        _box.Margin = new Thickness(0, 0, 0, 12);
        root.Children.Add(_box);

        var btns = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        var ok = new Button
        {
            Content = "确定",
            Style = (Style)Application.Current.Resources["PrimaryButton"],
            Margin = new Thickness(0, 0, 8, 0),
            MinWidth = 72
        };
        ok.Click += (_, _) => { DialogResult = true; Close(); };
        var cancel = new Button
        {
            Content = "取消",
            Style = (Style)Application.Current.Resources["GhostButton"],
            MinWidth = 72
        };
        cancel.Click += (_, _) => { DialogResult = false; Close(); };
        btns.Children.Add(ok);
        btns.Children.Add(cancel);
        root.Children.Add(btns);

        Content = root;
        Loaded += (_, _) => _box.Focus();
    }
}
