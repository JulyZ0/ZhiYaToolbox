using System.Windows;
using ZhiYaToolbox.UI;

namespace ZhiYaToolbox.Pages;

public static class ToolboxPage
{
    public static UIElement Create()
    {
        var view = Ui.Shell("工具",
            "常用目录与系统入口一键直达；命令类动作带确认。",
            out var host);

        Ui.FeatureGroups(host, Features.Toolbox);
        return view;
    }
}
