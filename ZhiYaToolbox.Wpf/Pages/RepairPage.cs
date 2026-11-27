using System.Collections.Generic;
using System.Linq;
using System.Windows;
using ZhiYaToolbox.UI;

namespace ZhiYaToolbox.Pages;

public static class RepairPage
{
    public static UIElement Create()
    {
        var view = Ui.Shell("修复",
            "文件关联、桌面与系统组件的还原。每个动作都会先给出步骤预览，"
          + "确认后再写入注册表。",
            out var host);

        Ui.FeatureGroups(host, Features.Repair);
        return view;
    }
}
