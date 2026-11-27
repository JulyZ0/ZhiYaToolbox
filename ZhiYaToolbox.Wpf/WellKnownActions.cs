using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace ZhiYaToolbox;

/// <summary>
/// 控件名 → 真实系统入口的映射。名称取自原程序界面枚举结果，
/// 全部用绝对路径/标准命令直达，不依赖文件关联。
/// 返回值为空字符串表示成功，否则为错误描述。
/// </summary>
public static class WellKnownActions
{
    private static string Sys32(string name) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), name);

    private static string Win(string name) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), name);

    /// <summary>功能名 → 执行动作。</summary>
    public static readonly Dictionary<string, Func<string>> Map =
        new(StringComparer.OrdinalIgnoreCase)
        {
            // ---- 管理单元（mmc）----
            ["事件查看器"] = () => SystemLauncher.OpenMsc("eventvwr.msc"),
            ["磁盘管理实用程序"] = () => SystemLauncher.OpenMsc("diskmgmt.msc"),
            ["证书管理实用程序"] = () => SystemLauncher.OpenMsc("certmgr.msc"),
            ["服务"] = () => SystemLauncher.OpenMsc("services.msc"),
            ["服务列表"] = () => SystemLauncher.OpenMsc("services.msc"),
            ["设备管理器"] = () => SystemLauncher.OpenMsc("devmgmt.msc"),
            ["组件服务"] = () => SystemLauncher.OpenMsc("comexp.msc"),
            ["本地组策略"] = () => SystemLauncher.OpenMsc("gpedit.msc"),
            ["任务计划程序"] = () => SystemLauncher.OpenMsc("taskschd.msc"),
            ["性能监视器"] = () => SystemLauncher.OpenMsc("perfmon.msc"),
            ["共享文件夹"] = () => SystemLauncher.OpenMsc("fsmgmt.msc"),
            ["计算机管理"] = () => SystemLauncher.OpenMsc("compmgmt.msc"),
            ["打印机管理"] = () => SystemLauncher.OpenMsc("printmanagement.msc"),

            // ---- 控制面板项 ----
            ["控制面板"] = () => SystemLauncher.OpenExe("control.exe"),
            ["电源管理"] = () => ControlPanel("powercfg.cpl"),
            ["电源选项"] = () => ControlPanel("powercfg.cpl"),
            ["日期时间"] = () => ControlPanel("timedate.cpl"),
            ["区域和语言"] = () => SystemLauncher.OpenExe("intl.cpl"),
            ["程序和功能"] = () => ControlPanel("appwiz.cpl"),
            ["网络连接"] = () => ControlPanel("ncpa.cpl"),
            ["新建网络连接"] = () => ControlPanel("ncpa.cpl"),
            ["鼠标设置"] = () => ControlPanel("main.cpl"),
            ["键盘设置"] = () => ControlPanel("main.cpl,,1"),
            ["显示设置"] = () => Protocol("ms-settings:display"),
            ["屏幕保护程序"] = () => ControlPanel("desk.cpl,,1"),
            ["声音"] = () => ControlPanel("mmsys.cpl"),
            ["凭据管理器"] = () => ControlPanel("credwiz.exe"),
            ["存储的用户名和密码"] = () => ControlPanel("keymgr.dll"),
            ["管理文件加密证书"] = () => SystemLauncher.OpenExe("rekeywiz.exe"),

            // ---- 独立工具 ----
            ["打开注册表"] = () => SystemLauncher.OpenExe("regedit.exe"),
            ["注册表编辑器"] = () => SystemLauncher.OpenExe("regedit.exe"),
            ["任务管理器"] = () => SystemLauncher.OpenExe("taskmgr.exe"),
            ["远程桌面连接"] = () => SystemLauncher.OpenExe("mstsc.exe"),
            ["文件签名验证程序"] = () => SystemLauncher.OpenExe("sigverif.exe"),
            ["系统配置"] = () => SystemLauncher.OpenExe("msconfig.exe"),
            ["系统信息"] = () => SystemLauncher.OpenExe("msinfo32.exe"),
            ["资源监视器"] = () => SystemLauncher.OpenExe("resmon.exe"),
            ["字符映射表"] = () => SystemLauncher.OpenExe("charmap.exe"),
            ["计算器"] = () => SystemLauncher.OpenExe("calc.exe"),
            ["记事本"] = () => SystemLauncher.OpenExe("notepad.exe"),
            ["截图工具"] = () => SystemLauncher.OpenExe("snippingtool.exe"),
            ["放大镜"] = () => SystemLauncher.OpenExe("magnify.exe"),
            ["讲述人"] = () => SystemLauncher.OpenExe("narrator.exe"),
            ["屏幕键盘"] = () => SystemLauncher.OpenExe("osk.exe"),
            ["投影菜单"] = () => SystemLauncher.OpenExe("DisplaySwitch.exe"),

            // ---- 目录 ----
            ["最近打开的快捷方式"] = () => SystemLauncher.OpenFolder(
                Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.Recent))),
            ["临时目录"] = () => SystemLauncher.OpenFolder(Path.GetTempPath()),
            ["AppData"] = () => SystemLauncher.OpenFolder(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)),
            ["系统目录"] = () => SystemLauncher.OpenFolder(
                Environment.GetFolderPath(Environment.SpecialFolder.Windows)),
            ["启动目录"] = () => SystemLauncher.OpenFolder(
                Environment.GetFolderPath(Environment.SpecialFolder.Startup)),
            ["我的文档"] = () => SystemLauncher.OpenFolder(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
            ["下载"] = () => SystemLauncher.OpenFolder(
                Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.UserProfile), "Downloads")),
            // ---- 设置面板（ms-settings）----
            ["背景"] = () => Protocol("ms-settings:personalization-background"),
            ["颜色"] = () => Protocol("ms-settings:personalization-colors"),
            ["主题"] = () => Protocol("ms-settings:themes"),
            ["锁屏界面"] = () => Protocol("ms-settings:lockscreen"),
            ["任务栏"] = () => Protocol("ms-settings:taskbar"),
            ["笔"] = () => Protocol("ms-settings:pen"),
            ["电池设置"] = () => Protocol("ms-settings:batterysaver"),
            ["登录选项"] = () => Protocol("ms-settings:signinoptions"),
            ["存储"] = () => Protocol("ms-settings:storagesense"),
            ["代理"] = () => Protocol("ms-settings:network-proxy"),
            ["拨号"] = () => SystemLauncher.OpenExe("rasphone.exe"),
            ["打印机和扫描仪"] = () => Protocol("ms-settings:printers"),
            ["打印机迁移"] = () => SystemLauncher.OpenExe("printbrmui.exe"),
            ["笔记本移动中心"] = () => SystemLauncher.OpenExe("mblctr.exe"),
            ["步骤记录器"] = () => SystemLauncher.OpenExe("psr.exe"),
            ["创建共享文件夹向导"] = () => SystemLauncher.OpenExe("shrpubw.exe"),
            ["安装或卸载语言"] = () => Protocol("ms-settings:regionlanguage"),
            ["电脑设置"] = () => Protocol("ms-settings:"),
            ["常规"] = () => Protocol("ms-settings:about"),
            ["设备"] = () => Protocol("ms-settings:bluetooth"),
            ["应用"] = () => Protocol("ms-settings:appsfeatures"),
            ["账户"] = () => Protocol("ms-settings:yourinfo"),
            ["时间和语言"] = () => Protocol("ms-settings:dateandlanguage"),
            ["游戏"] = () => Protocol("ms-settings:gaming-gamebar"),
            ["隐私"] = () => Protocol("ms-settings:privacy"),
            ["更新和安全"] = () => Protocol("ms-settings:windowsupdate"),
            ["轻松使用"] = () => Protocol("ms-settings:easeofaccess"),
            ["搜索设置"] = () => Protocol("ms-settings:search"),
            ["网络和共享中心"] = () => SystemLauncher.OpenExe("control.exe"),
            ["安全中心"] = () => Protocol("windowsdefender:"),
            ["Windows 更新"] = () => Protocol("ms-settings:windowsupdate"),
            ["默认应用"] = () => Protocol("ms-settings:defaultapps"),

            // ---- 管理单元与系统工具 ----
            ["打开组策略"] = () => SystemLauncher.OpenMsc("gpedit.msc"),
            ["本地安全策略"] = () => SystemLauncher.OpenMsc("secpol.msc"),
            ["本机用户管理"] = () => SystemLauncher.OpenMsc("lusrmgr.msc"),
            ["本地用户和组"] = () => SystemLauncher.OpenMsc("lusrmgr.msc"),
            ["本地服务设置"] = () => SystemLauncher.OpenMsc("services.msc"),
            ["本地服务"] = () => SystemLauncher.OpenMsc("services.msc"),
            ["打印管理"] = () => SystemLauncher.OpenMsc("printmanagement.msc"),
            ["设备管理器"] = () => SystemLauncher.OpenMsc("devmgmt.msc"),
            ["磁盘管理"] = () => SystemLauncher.OpenMsc("diskmgmt.msc"),
            ["事件查看器"] = () => SystemLauncher.OpenMsc("eventvwr.msc"),
            ["任务计划"] = () => SystemLauncher.OpenMsc("taskschd.msc"),
            ["任务计划程序"] = () => SystemLauncher.OpenMsc("taskschd.msc"),
            ["打开系统组件服务"] = () => SystemLauncher.OpenMsc("comexp.msc"),
            ["打开cmd"] = () => SystemLauncher.OpenExe("cmd.exe"),
            ["打开任务管理器"] = () => SystemLauncher.OpenExe("taskmgr.exe"),
            ["打开我的电脑"] = () => SystemLauncher.OpenFolder("shell:MyComputerFolder"),
            ["打开自启动目录"] = () => SystemLauncher.OpenFolder("shell:startup"),
            ["打开启动文件夹"] = () => SystemLauncher.OpenFolder("shell:startup"),
            ["打开方式窗口"] = () => Protocol("ms-settings:defaultapps"),
            ["查看开始运行记录"] = () => SystemLauncher.OpenFolder("shell:recent"),
            ["备份"] = () => SystemLauncher.OpenExe("sdclt.exe"),
            ["备份还原"] = () => SystemLauncher.OpenExe("sdclt.exe"),
            ["创建系统修复光盘"] = () => SystemLauncher.OpenExe("recdisc.exe"),
            ["系统还原"] = () => SystemLauncher.OpenExe("rstrui.exe"),
            ["计算机性能监测"] = () => SystemLauncher.OpenExe("perfmon.exe"),
            ["资源监视器"] = () => SystemLauncher.OpenExe("resmon.exe"),
            ["磁盘清理"] = () => SystemLauncher.OpenExe("cleanmgr.exe"),
            ["碎片整理"] = () => SystemLauncher.OpenExe("dfrgui.exe"),
            ["字符映射表"] = () => SystemLauncher.OpenExe("charmap.exe"),
            ["屏幕键盘"] = () => SystemLauncher.OpenExe("osk.exe"),
            ["放大镜"] = () => SystemLauncher.OpenExe("magnify.exe"),
            ["讲述人"] = () => SystemLauncher.OpenExe("narrator.exe"),
            ["轻松访问中心"] = () => SystemLauncher.OpenExe("utilman.exe"),
            ["远程桌面"] = () => SystemLauncher.OpenExe("mstsc.exe"),
            ["Windows 功能"] = () => SystemLauncher.OpenExe("optionalfeatures.exe"),
            ["Windows防火墙"] = () => SystemLauncher.OpenExe("wf.msc"),
            ["用户账户控制设置"] = () => Protocol("ms-settings:privacy"),
            ["系统属性"] = () => SystemLauncher.OpenExe("sysdm.cpl"),
            ["环境变量"] = () => SystemLauncher.OpenExe("rundll32.exe"),
            // ---- 第二批：个性化 / 系统 / 工具 ----
            ["个性化"] = () => Protocol("ms-settings:personalization"),
            ["多任务处理"] = () => Protocol("ms-settings:multitasking"),
            ["电源和睡眠"] = () => Protocol("ms-settings:powersleep"),
            ["更新历史"] = () => Protocol("ms-settings:windowsupdate-history"),
            ["反馈和诊断"] = () => Protocol("ms-settings:feedback"),
            ["飞行模式"] = () => Protocol("ms-settings:network-airplanemode"),
            ["高对比度"] = () => Protocol("ms-settings:easeofaccess-highcontrast"),
            ["后台应用"] = () => Protocol("ms-settings:privacy-backgroundapps"),
            ["管理可选功能"] = () => Protocol("ms-settings:optionalfeatures"),
            ["管理存储"] = () => Protocol("ms-settings:storagesense"),
            ["恢复系统内置应用"] = () => Protocol("ms-settings:appsfeatures"),
            ["工作单位访问"] = () => Protocol("ms-settings:workplace"),
            ["更改电脑用户名"] = () => Protocol("ms-settings:yourinfo"),
            ["电子邮件"] = () => Protocol("ms-settings:appsfeatures"),
            ["通知和操作"] = () => Protocol("ms-settings:notifications"),
            ["显示"] = () => Protocol("ms-settings:display"),
            ["声音设置"] = () => ControlPanel("mmsys.cpl"),
            ["日期和时间"] = () => ControlPanel("timedate.cpl"),
            ["区域设置"] = () => ControlPanel("intl.cpl"),
            ["语言"] = () => Protocol("ms-settings:regionlanguage"),
            ["蓝牙"] = () => Protocol("ms-settings:bluetooth"),
            ["蓝牙文件传送"] = () => SystemLauncher.OpenExe("fsquirt.exe"),
            ["添加设备"] = () => Protocol("ms-settings:bluetooth"),
            ["添加硬件向导"] = () => SystemLauncher.OpenExe("hdwwiz.exe"),
            ["VPN"] = () => Protocol("ms-settings:network-vpn"),
            ["以太网"] = () => Protocol("ms-settings:network-ethernet"),
            ["网络和Internet"] = () => Protocol("ms-settings:network"),
            ["网络状态"] = () => Protocol("ms-settings:network-status"),
            ["系统"] = () => Protocol("ms-settings:about"),
            ["系统激活"] = () => SystemLauncher.OpenExe("slui.exe"),
            ["系统配置实用程序"] = () => SystemLauncher.OpenExe("msconfig.exe"),
            ["系统快速助手"] = () => SystemLauncher.OpenExe("msra.exe"),
            ["Windows远程协助"] = () => SystemLauncher.OpenExe("msra.exe"),
            ["Windows功能"] = () => SystemLauncher.OpenExe("optionalfeatures.exe"),
            ["资源管理器"] = () => SystemLauncher.OpenFolder("shell:MyComputerFolder"),
            ["自启动文件夹"] = () => SystemLauncher.OpenFolder("shell:startup"),
            ["桌面图标设置"] = () => ControlPanel("desk.cpl,,0"),
            ["显示颜色校准"] = () => SystemLauncher.OpenExe("colorcpl.exe"),
            ["颜色管理"] = () => SystemLauncher.OpenExe("colorcpl.exe"),
            ["写字板"] = () => SystemLauncher.OpenExe("write.exe"),
            ["media player"] = () => SystemLauncher.OpenExe("wmplayer.exe"),
            ["ODBC数据源管理器"] = () => SystemLauncher.OpenExe("odbcad32.exe"),
            ["PowerShell"] = () => SystemLauncher.OpenExe("powershell.exe"),
            ["powershell_ise"] = () => SystemLauncher.OpenExe("powershell_ise.exe"),
            ["TPM管理"] = () => SystemLauncher.OpenMsc("tpm.msc"),
            ["组策略结果集"] = () => SystemLauncher.OpenMsc("rsop.msc"),
            ["组策略用户配置"] = () => SystemLauncher.OpenMsc("gpedit.msc"),
            ["资源和性能监视器"] = () => SystemLauncher.OpenExe("perfmon.exe"),
            ["优化驱动器"] = () => SystemLauncher.OpenExe("dfrgui.exe"),
            ["内存诊断"] = () => SystemLauncher.OpenExe("mdsched.exe"),
            ["平板电脑模式"] = () => Protocol("ms-settings:tabletmode"),
            ["投影此电脑"] = () => Protocol("ms-settings:proximity"),
            ["已连接的设备"] = () => Protocol("ms-settings:connecteddevices"),
            ["其它设备"] = () => Protocol("ms-settings:connecteddevices"),
            ["同步你的设置"] = () => Protocol("ms-settings:sync"),
            ["账户信息"] = () => Protocol("ms-settings:yourinfo"),
            ["你的电子邮件和账户"] = () => Protocol("ms-settings:emailandaccounts"),
            ["应用和功能"] = () => Protocol("ms-settings:appsfeatures"),
            ["自动播放"] = () => Protocol("ms-settings:autoplay"),
            ["位置"] = () => Protocol("ms-settings:privacy-location"),
            ["麦克风"] = () => Protocol("ms-settings:privacy-microphone"),
            ["相机"] = () => Protocol("ms-settings:privacy-webcam"),
            ["语音"] = () => Protocol("ms-settings:speech"),
            ["语音识别"] = () => ControlPanel("speechux\\speechux.cpl"),
            ["输入"] = () => Protocol("ms-settings:typing"),
            ["墨迹书写和键入个性化"] = () => Protocol("ms-settings:pen"),
            ["隐藏式字幕"] = () => Protocol("ms-settings:easeofaccess-closedcaptioning"),
            ["显示开始电源菜单"] = () => new string("show-power"),
            ["开发者选项"] = () => Protocol("ms-settings:developers"),
            ["预览计划"] = () => Protocol("ms-settings:windowsinsider"),
            ["游戏控制器"] = () => SystemLauncher.OpenExe("joy.cpl"),
            ["屏幕分辨率"] = () => Protocol("ms-settings:display"),
            ["屏幕软键盘"] = () => SystemLauncher.OpenExe("osk.exe"),
            ["颜色校准"] = () => SystemLauncher.OpenExe("colorcpl.exe"),
            ["音频"] = () => ControlPanel("mmsys.cpl"),

            // ---- 目录类（44 项）----
            ["目录_用户_桌面"] = () => Folder(Environment.SpecialFolder.Desktop),
            ["目录_用户_文档"] = () => Folder(Environment.SpecialFolder.MyDocuments),
            ["目录_用户_我的音乐"] = () => Folder(Environment.SpecialFolder.MyMusic),
            ["目录_用户_我的图片"] = () => Folder(Environment.SpecialFolder.MyPictures),
            ["目录_用户_我的视频"] = () => Folder(Environment.SpecialFolder.MyVideos),
            ["目录_用户_收藏夹"] = () => Folder(Environment.SpecialFolder.Favorites),
            ["目录_用户_最近文档"] = () => Folder(Environment.SpecialFolder.Recent),
            ["目录_用户_发送到"] = () => Folder(Environment.SpecialFolder.SendTo),
            ["目录_用户_开始菜单"] = () => Folder(Environment.SpecialFolder.StartMenu),
            ["目录_用户_程序菜单"] = () => Folder(Environment.SpecialFolder.Programs),
            ["目录_用户_启动菜单"] = () => Folder(Environment.SpecialFolder.Startup),
            ["目录_用户_工具菜单"] = () => SystemLauncher.OpenFolder(
                System.IO.Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.Programs),
                    "Administrative Tools")),
            ["目录_用户_临时数据"] = () => Folder(Environment.SpecialFolder.LocalApplicationData),
            ["目录_用户_临时目录"] = () => Folder(Environment.SpecialFolder.LocalApplicationData),
            ["目录_用户_程序数据"] = () => Folder(Environment.SpecialFolder.ApplicationData),
            ["目录_用户_用户数据"] = () => Folder(Environment.SpecialFolder.UserProfile),
            ["目录_用户_浏览历史"] = () => SystemLauncher.OpenFolder(
                System.IO.Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                    @"Microsoft\Windows\History")),
            ["目录_用户_网页缓存"] = () => SystemLauncher.OpenFolder(
                System.IO.Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                    @"Microsoft\Windows\INetCache")),
            ["目录_用户_Cookies"] = () => SystemLauncher.OpenFolder(
                System.IO.Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                    @"Microsoft\Windows\INetCookies")),
            ["目录_用户_使用习惯"] = () => SystemLauncher.OpenFolder(
                System.IO.Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                    @"Microsoft\Windows\Explorer")),
            ["目录_用户_打印缓存"] = () => SystemLauncher.OpenFolder(
                System.IO.Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.System), @"spool\PRINTERS")),
            ["目录_公共_桌面"] = () => Folder(Environment.SpecialFolder.CommonDesktopDirectory),
            ["目录_公共_文档"] = () => Folder(Environment.SpecialFolder.CommonDocuments),
            ["目录_公共_我的音乐"] = () => Folder(Environment.SpecialFolder.CommonMusic),
            ["目录_公共_我的图片"] = () => Folder(Environment.SpecialFolder.CommonPictures),
            ["目录_公共_我的视频"] = () => Folder(Environment.SpecialFolder.CommonVideos),
            ["目录_公共_收藏夹"] = () => SystemLauncher.OpenFolder(
                System.IO.Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.CommonStartMenu), "..")),
            ["目录_公共_开始菜单"] = () => Folder(Environment.SpecialFolder.CommonStartMenu),
            ["目录_公共_程序菜单"] = () => Folder(Environment.SpecialFolder.CommonPrograms),
            ["目录_公共_启动菜单"] = () => Folder(Environment.SpecialFolder.CommonStartup),
            ["目录_公共_工具菜单"] = () => SystemLauncher.OpenFolder(
                System.IO.Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.CommonPrograms),
                    "Administrative Tools")),
            ["目录_公共_程序数据"] = () => Folder(Environment.SpecialFolder.CommonApplicationData),
            ["目录_公共_临时文件"] = () => SystemLauncher.OpenFolder(
                System.IO.Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.Windows), "Temp")),
            ["目录_系统_安装目录"] = () => Folder(Environment.SpecialFolder.Windows),
            ["目录_系统_系统目录"] = () => Folder(Environment.SpecialFolder.System),
            ["目录_系统_程序目录"] = () => Folder(Environment.SpecialFolder.ProgramFiles),
            ["目录_系统_公共运行库"] = () => Folder(Environment.SpecialFolder.System),
            ["目录_系统_字体目录"] = () => SystemLauncher.OpenFolder(
                System.IO.Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.Windows), "Fonts")),
            ["目录_系统_主题目录"] = () => SystemLauncher.OpenFolder(
                System.IO.Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.Windows), @"Resources\Themes")),
            // ---- 第三批：别名与补充入口 ----
            ["画图板"] = () => SystemLauncher.OpenExe("mspaint.exe"),
            ["检查Windows版本"] = () => SystemLauncher.OpenExe("winver.exe"),
            ["计算机性能监测程序"] = () => SystemLauncher.OpenExe("perfmon.exe"),
            ["恶意软件删除工具"] = () => SystemLauncher.OpenExe("mrt.exe"),
            ["恢复驱动器"] = () => SystemLauncher.OpenExe("recoverydrive.exe"),
            ["恢复系统"] = () => SystemLauncher.OpenExe("rstrui.exe"),
            ["环境变量设置"] = () => SystemLauncher.OpenExe("sysdm.cpl"),
            ["更改密钥窗口"] = () => SystemLauncher.OpenExe("slui.exe"),
            ["共享文件夹管理"] = () => SystemLauncher.OpenMsc("fsmgmt.msc"),
            ["高级选项"] = () => SystemLauncher.OpenExe("sysdm.cpl"),
            ["复制特殊字符"] = () => SystemLauncher.OpenExe("charmap.exe"),
            ["发送到桌面快捷方式"] = () => SystemLauncher.OpenFolder("shell:sendto"),
            ["调用记事本另存为"] = () => SystemLauncher.OpenExe("notepad.exe"),
            ["调用系统创建快捷方式"] = () => SystemLauncher.OpenFolder("shell:sendto"),
            ["电脑更多命令"] = () => SystemLauncher.OpenExe("cmd.exe"),
            ["电脑桌面图标设置"] = () => ControlPanel("desk.cpl,,0"),
            ["电脑字体文件夹"] = () => SystemLauncher.OpenFolder(
                System.IO.Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.Windows), "Fonts")),
            ["电脑性能选项"] = () => SystemLauncher.OpenExe("sysdm.cpl"),
            ["定位文件"] = () => SystemLauncher.OpenFolder(System.IO.Path.GetTempPath()),
            ["定位System32目录"] = () => Folder(Environment.SpecialFolder.System),
            ["打开运行所在目录"] = () => Folder(Environment.SpecialFolder.System),
            ["查询系统详细信息"] = () => SystemLauncher.OpenExe("msinfo32.exe"),
            ["键盘"] = () => ControlPanel("main.cpl,,1"),
            ["鼠标"] = () => ControlPanel("main.cpl"),
            ["鼠标和触摸板"] = () => ControlPanel("main.cpl"),
            ["截图添加"] = () => Protocol("ms-screenclip:"),
            ["显示添加或删除程序"] = () => ControlPanel("appwiz.cpl"),
            ["音量合成器"] = () => SystemLauncher.OpenExe("sndvol.exe"),
            ["无线电收发器"] = () => Protocol("ms-settings:network-airplanemode"),
            ["无线收发器"] = () => Protocol("ms-settings:network-airplanemode"),
            ["离线地图"] = () => Protocol("bingmaps:"),
            ["联系人"] = () => Protocol("ms-people:"),
            ["日历"] = () => Protocol("outlookcal:"),
            ["消息传送"] = () => Protocol("ms-chat:"),
            ["通话记录"] = () => Protocol("ms-phone:"),
            ["全新启动"] = () => Protocol("ms-settings:recovery"),
            ["设置默认程序"] = () => Protocol("ms-settings:defaultapps"),
            ["搜索"] = () => Protocol("ms-settings:search"),
            ["ID激活窗口"] = () => SystemLauncher.OpenExe("slui.exe"),
            ["SQL实用程序"] = () => SystemLauncher.OpenExe("odbcad32.exe"),
            ["USB"] = () => SystemLauncher.OpenMsc("devmgmt.msc"),
            ["屏幕显示清晰文字"] = () => SystemLauncher.OpenExe("cttune.exe"),
            ["设置工作文件夹"] = () => Protocol("ms-settings:workplace"),
            ["修复磁盘访问权限"] = () => SystemLauncher.OpenExe("icacls.exe"),
            ["修复允许打开文件夹"] = () => Protocol(
                "ms-settings:privacy-broadfilesystemaccess"),
            ["关于"] = () => SystemLauncher.OpenExe("winver.exe"),
            ["关于本程序"] = () => SystemLauncher.OpenExe("winver.exe"),
            ["此页帮助"] = () => Protocol("ms-settings:help"),
            ["显示我的电脑所有磁盘"] = () => Protocol("ms-settings:storagesense"),
            ["电脑下滑关机"] = () => SystemLauncher.OpenExe("shutdown.exe"),
            ["安全和维护"] = () => ControlPanel("wscui.cpl"),
        };

    private static string Folder(Environment.SpecialFolder f)
    {
        var p = Environment.GetFolderPath(f);
        return string.IsNullOrEmpty(p) ? "路径不存在" : SystemLauncher.OpenFolder(p);
    }

    private static string ControlPanel(string cpl)
    {
        var p = Sys32(cpl);
        if (!File.Exists(p)) p = Win("system32\\" + cpl);
        return File.Exists(p)
            ? SystemLauncher.OpenExe(p)
            : SystemLauncher.OpenFolder("shell:" + cpl);
    }

    private static string Protocol(string uri)
    {
        try
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })?.Dispose();
            return "";
        }
        catch (Exception e)
        {
            return $"{uri} 打开失败：{e.Message}";
        }
    }
}
