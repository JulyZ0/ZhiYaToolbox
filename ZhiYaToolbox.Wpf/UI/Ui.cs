using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace ZhiYaToolbox.UI;

/// <summary>设计系统：圆角卡片、统计磁贴、风险徽标、等宽网格。样式键见 App.xaml。</summary>
public static class Ui
{
    public static Brush B(string key) => (Brush)Application.Current.Resources[key];

    public static Border Card(UIElement child, Thickness? padding = null)
    {
        var b = new Border
        {
            Style = (Style)Application.Current.Resources["Card"],
            Child = child
        };
        if (padding.HasValue) b.Padding = padding.Value;
        return b;
    }

    public static TextBlock PageTitle(string t) =>
        new() { Text = t, Style = (Style)Application.Current.Resources["PageTitle"] };

    public static TextBlock PageSub(string t) =>
        new() { Text = t, Style = (Style)Application.Current.Resources["PageSub"] };

    public static TextBlock Section(string t) =>
        new() { Text = t, Style = (Style)Application.Current.Resources["Section"] };

    public static TextBlock Muted(string t) =>
        new() { Text = t, Style = (Style)Application.Current.Resources["Muted"] };

    public static TextBlock Glyph(string g, double size, string colorKey) => new()
    {
        Text = g,
        FontSize = size,
        FontFamily = new FontFamily("Segoe Fluent Icons"),
        Foreground = B(colorKey),
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center
    };

    public static Border Pill(string text, string colorKey) => new()
    {
        Background = B("TileBrush"),
        CornerRadius = new CornerRadius(999),
        Padding = new Thickness(8, 2, 8, 2),
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock
        {
            Text = text,
            FontSize = 11,
            Foreground = B(colorKey)
        }
    };

    public static Border IconCircle(string glyph, string colorKey, double size = 36) => new()
    {
        Width = size,
        Height = size,
        CornerRadius = new CornerRadius(size / 2),
        Background = B("TileBrush"),
        VerticalAlignment = VerticalAlignment.Center,
        Child = Glyph(glyph, size * 0.45, colorKey)
    };

    private static (string colorKey, string tag) TierOf(RiskTier t) => t switch
    {
        RiskTier.Green => ("GreenBrush", "只读"),
        RiskTier.Amber => ("AmberBrush", "改系统"),
        _ => ("RedBrush", "破坏性")
    };

    /// <summary>功能卡：图标 + 标题 + 说明 + 风险徽标，整卡可点击。</summary>
    public static Border FeatureCard(Feature f, Action<Feature> onClick)
    {
        var (colorKey, tag) = TierOf(f.Tier);

        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition
        { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = IconCircle(f.Glyph, colorKey);
        icon.Margin = new Thickness(0, 0, 12, 0);
        Grid.SetColumn(icon, 0);
        g.Children.Add(icon);

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock
        {
            Text = f.Name,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = B("TextBrush")
        });
        text.Children.Add(Muted(f.Desc));
        Grid.SetColumn(text, 1);
        g.Children.Add(text);

        var badge = Pill(tag, colorKey);
        badge.Margin = new Thickness(10, 0, 0, 0);
        Grid.SetColumn(badge, 2);
        g.Children.Add(badge);

        var card = Card(g);
        card.Cursor = Cursors.Hand;
        card.MouseLeftButtonUp += (_, _) => onClick(f);
        return card;
    }

    /// <summary>统计磁贴。</summary>
    public static Border StatTile(string value, string label, string hint,
                                  string glyph, string colorKey)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition
        { Width = new GridLength(1, GridUnitType.Star) });

        var icon = IconCircle(glyph, colorKey, 40);
        icon.Margin = new Thickness(0, 0, 12, 0);
        Grid.SetColumn(icon, 0);
        g.Children.Add(icon);

        var st = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        st.Children.Add(new TextBlock
        {
            Text = value,
            FontSize = 22,
            FontWeight = FontWeights.SemiBold,
            Foreground = B("TextBrush")
        });
        st.Children.Add(Muted(label));
        if (!string.IsNullOrEmpty(hint)) st.Children.Add(Muted(hint));
        Grid.SetColumn(st, 1);
        g.Children.Add(st);

        return Card(g, new Thickness(16, 14, 16, 14));
    }

    /// <summary>等宽多列布局。</summary>
    public static UniformGrid CardGrid(IReadOnlyList<UIElement> items, int columns,
                                       double margin = 6)
    {
        var grid = new UniformGrid { Columns = columns, Margin = new Thickness(-margin) };
        foreach (var it in items)
        {
            if (it is FrameworkElement fe) fe.Margin = new Thickness(margin);
            grid.Children.Add(it);
        }
        return grid;
    }

    /// <summary>页面外壳：标题 + 副标题 + 内容宿主。</summary>
    public static ScrollViewer Shell(string title, string subtitle,
                                     out StackPanel host)
    {
        var root = new StackPanel();
        root.Children.Add(PageTitle(title));
        root.Children.Add(PageSub(subtitle));
        host = new StackPanel();
        root.Children.Add(host);

        return new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(28, 20, 28, 28),
            Content = root
        };
    }

    /// <summary>
    /// 按分类小节铺开某个页面的全部功能卡。
    /// 「修复」「工具」两页的渲染逻辑本来各写了一份，完全相同。
    /// </summary>
    public static void FeatureGroups(StackPanel host, string section,
                                     Action<Feature>? onClick = null)
    {
        onClick ??= f => FeatureRunner.Run(f);

        foreach (var group in Features.InSection(section).GroupBy(f => f.Category))
        {
            host.Children.Add(Section(group.Key));
            var cards = group.Select(f => (UIElement)FeatureCard(f, onClick)).ToList();
            host.Children.Add(CardGrid(cards, 2));
        }
    }

    /// <summary>
    /// 一行开关：左侧标题 + 说明，右侧 ToggleSwitch。
    /// 初始赋值不应触发回调，否则启动时会白写一遍配置并刷状态栏消息。
    /// </summary>
    public static UIElement ToggleRow(string title, string desc, bool value,
                                      Action<bool> onChanged)
    {
        var g = new Grid { Margin = new Thickness(0, 6, 0, 6) };
        g.ColumnDefinitions.Add(new ColumnDefinition
        { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = B("TextBrush")
        });
        text.Children.Add(Muted(desc));
        Grid.SetColumn(text, 0);
        g.Children.Add(text);

        var cb = new CheckBox
        {
            IsChecked = value,
            VerticalAlignment = VerticalAlignment.Center,
            MinWidth = 0,
            Style = (Style)Application.Current.Resources["ToggleSwitch"]
        };
        bool ready = false;
        cb.Checked += (_, _) => { if (ready) onChanged(true); };
        cb.Unchecked += (_, _) => { if (ready) onChanged(false); };
        cb.Loaded += (_, _) => ready = true;
        Grid.SetColumn(cb, 1);
        g.Children.Add(cb);
        return g;
    }
}
