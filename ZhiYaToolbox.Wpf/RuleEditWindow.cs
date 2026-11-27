using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ZhiYaToolbox.UI;

namespace ZhiYaToolbox;

/// <summary>新建 / 编辑一条弹窗拦截规则。</summary>
public sealed class RuleEditWindow : Window
{
    private readonly TextBox _proc = new();
    private readonly TextBox _title = new();
    private readonly TextBox _cls = new();
    private readonly TextBox _note = new();
    private readonly ComboBox _action = new();
    private readonly CheckBox _enabled = new();
    private readonly TextBlock _tip;

    public PopupRule Result { get; private set; } = new();

    public RuleEditWindow(PopupRule? rule = null)
    {
        rule ??= new PopupRule();

        Title = rule.HasMatcher ? "编辑拦截规则" : "新建拦截规则";
        Width = 520;
        Height = 460;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Ui.B("PageBrush");
        Foreground = Ui.B("TextBrush");
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;

        var root = new StackPanel { Margin = new Thickness(20) };

        root.Children.Add(Head("匹配条件（同一条规则内各项为「与」关系，留空的项不参与匹配）"));

        _proc.Text = rule.ProcessName;
        root.Children.Add(Label("进程名（不含 .exe，可填片段）"));
        root.Children.Add(Field(_proc, "例：popup_helper"));

        _title.Text = rule.TitlePattern;
        root.Children.Add(Label("窗口标题包含"));
        root.Children.Add(Field(_title, "例：今日特价"));

        _cls.Text = rule.ClassName;
        root.Children.Add(Label("窗口类名包含"));
        root.Children.Add(Field(_cls, "例：#32770"));

        var row = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel();
        left.Children.Add(Label("命中后的动作"));
        _action.Items.Add("隐藏窗口（可恢复）");
        _action.Items.Add("发送关闭消息");
        _action.SelectedIndex = rule.Action == "close" ? 1 : 0;
        _action.Padding = new Thickness(8, 5, 8, 5);
        _action.Margin = new Thickness(0, 0, 0, 0);
        left.Children.Add(_action);
        Grid.SetColumn(left, 0);
        row.Children.Add(left);

        var right = new StackPanel { Margin = new Thickness(18, 0, 0, 0) };
        right.Children.Add(Label("状态"));
        var stateRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 6, 0, 0)
        };
        _enabled.IsChecked = rule.Enabled;
        _enabled.VerticalAlignment = VerticalAlignment.Center;
        _enabled.Style = (Style)Application.Current.Resources["ToggleSwitch"];
        stateRow.Children.Add(_enabled);
        stateRow.Children.Add(new TextBlock
        {
            Text = "启用此规则",
            FontSize = 12.5,
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Ui.B("MutedBrush")
        });
        right.Children.Add(stateRow);
        Grid.SetColumn(right, 1);
        row.Children.Add(right);
        root.Children.Add(row);

        _note.Text = rule.Note;
        root.Children.Add(Label("备注"));
        root.Children.Add(Field(_note, "为什么拦它"));

        _tip = Ui.Muted("提示：只想按进程拦，就只填进程名；想更精准，再加标题关键词。");
        _tip.Margin = new Thickness(0, 12, 0, 0);
        root.Children.Add(_tip);

        var btns = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0)
        };
        var ok = new Button
        {
            Content = "保存",
            Style = (Style)Application.Current.Resources["PrimaryButton"],
            Margin = new Thickness(0, 0, 8, 0),
            MinWidth = 84
        };
        ok.Click += (_, _) => Commit();
        var cancel = new Button
        {
            Content = "取消",
            Style = (Style)Application.Current.Resources["GhostButton"],
            MinWidth = 84
        };
        cancel.Click += (_, _) => { DialogResult = false; Close(); };
        btns.Children.Add(ok);
        btns.Children.Add(cancel);
        root.Children.Add(btns);

        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = root
        };
        Loaded += (_, _) => _proc.Focus();
    }

    private void Commit()
    {
        var r = new PopupRule
        {
            ProcessName = _proc.Text.Trim(),
            TitlePattern = _title.Text.Trim(),
            ClassName = _cls.Text.Trim(),
            Action = _action.SelectedIndex == 1 ? "close" : "hide",
            Enabled = _enabled.IsChecked == true,
            Note = _note.Text.Trim()
        };
        if (!r.HasMatcher)
        {
            _tip.Text = "请至少填写一项匹配条件（进程名 / 标题 / 类名）。";
            _tip.Foreground = Ui.B("RedBrush");
            return;
        }
        Result = r;
        DialogResult = true;
        Close();
    }

    private static TextBlock Head(string t) => new()
    {
        Text = t,
        FontSize = 12.5,
        TextWrapping = TextWrapping.Wrap,
        Foreground = Ui.B("MutedBrush"),
        Margin = new Thickness(0, 0, 0, 10)
    };

    private static TextBlock Label(string t) => new()
    {
        Text = t,
        FontSize = 12.5,
        FontWeight = FontWeights.SemiBold,
        Foreground = Ui.B("TextBrush"),
        Margin = new Thickness(0, 6, 0, 4)
    };

    private static Border Field(TextBox box, string hint)
    {
        box.Padding = new Thickness(8, 6, 8, 6);
        box.FontSize = 13;
        box.BorderThickness = new Thickness(0);
        box.Background = Brushes.Transparent;
        box.Foreground = Ui.B("TextBrush");
        box.ToolTip = hint;
        return new Border
        {
            CornerRadius = new CornerRadius(8),
            Background = Ui.B("TileBrush"),
            Child = box
        };
    }
}
