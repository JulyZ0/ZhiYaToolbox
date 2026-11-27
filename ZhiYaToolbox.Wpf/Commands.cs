using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace ZhiYaToolbox;

/// <summary>工具页的命令类动作：开关机、资源管理器、系统文件修复、磁盘清理、程序卸载。</summary>
public static class Commands
{
    public static readonly Dictionary<string, (string Desc, Func<bool, Repairs.Outcome> Run)> Actions
        = new(StringComparer.OrdinalIgnoreCase)
        {
            ["开机自启"] = ("把本程序加入开机启动", dry =>
            {
                var o = new Repairs.Outcome();
                o.Steps.Add(@"创建启动文件夹快捷方式：Startup\ZhiYaToolbox.lnk");
                if (dry) return o;
                try
                {
                    Autostart.Set(true);
                    o.Steps.Add("已加入开机自启");
                }
                catch (Exception ex) { o.Errors.Add(ex.Message); }
                return o;
            }),
            ["删除自启"] = ("移除本程序的开机启动项", dry =>
            {
                var o = new Repairs.Outcome();
                o.Steps.Add(@"删除启动文件夹快捷方式：Startup\ZhiYaToolbox.lnk");
                if (dry) return o;
                try
                {
                    Autostart.Set(false);
                    o.Steps.Add("已移除");
                }
                catch (Exception ex) { o.Errors.Add(ex.Message); }
                return o;
            }),
            ["开始"] = ("打开开始菜单", dry =>
            {
                var o = new Repairs.Outcome();
                o.Steps.Add("打开 shell:AppsFolder");
                if (dry) return o;
                try
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", "shell:AppsFolder")
                    { UseShellExecute = true })?.Dispose();
                }
                catch (Exception ex) { o.Errors.Add(ex.Message); }
                return o;
            }),
            ["快速重置系统"] = ("调用系统重置（cleanpc）", dry =>
            {
                var o = new Repairs.Outcome();
                if (Environment.OSVersion.Version.Major < 10)
                {
                    o.Errors.Add("当前系统低于 Windows 10");
                    return o;
                }
                o.Steps.Add("启动 systemreset -cleanpc");
                if (dry) return o;
                try
                {
                    Process.Start(new ProcessStartInfo("systemreset", "-cleanpc")
                    { UseShellExecute = true, Verb = "runas" })?.Dispose();
                }
                catch (Exception ex) { o.Errors.Add(ex.Message); }
                return o;
            }),
                        ["重新部署所有系统软件"] = ("打开「应用和功能」以修复内置应用", dry =>
                Settings("ms-settings:appsfeatures", dry)),
            ["删除系统内置应用"] = ("打开「应用和功能」卸载内置应用", dry =>
                Settings("ms-settings:appsfeatures", dry)),
            ["一键卸载内置应用"] = ("打开「应用和功能」查看可卸载应用", dry =>
                Settings("ms-settings:appsfeatures", dry)),
            ["修复家庭版组策略"] = ("尝试启用组策略编辑器组件", dry =>
            {
                var o = new Repairs.Outcome();
                var gpedit = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.System),
                    "gpedit.msc");
                o.Steps.Add("检查 gpedit.msc 是否存在：" + System.IO.File.Exists(gpedit));
                if (dry) return o;
                if (System.IO.File.Exists(gpedit))
                {
                    o.Steps.Add("组件已存在，直接打开");
                    var err = SystemLauncher.OpenMsc("gpedit.msc");
                    if (!string.IsNullOrEmpty(err)) o.Errors.Add(err);
                    return o;
                }
                o.Steps.Add("在控制台执行 DISM 安装组策略组件（需管理员，耗时数分钟）");
                try
                {
                    Process.Start(new ProcessStartInfo("cmd.exe",
                        "/k dism /online /add-capability " +
                        "/capabilityname:Microsoft.Windows.GroupPolicy.ClientExtensions" +
                        " /capabilityname:Microsoft.Windows.GroupPolicy.ClientTools")
                    { UseShellExecute = true, Verb = "runas" })?.Dispose();
                }
                catch (Exception ex) { o.Errors.Add(ex.Message); }
                return o;
            }),
            ["强制关机"] = ("shutdown /s /f /t 5（强制关机）", dry => PowerForce("s", dry)),
            ["强制重启"] = ("shutdown /r /f /t 5（强制重启）", dry => PowerForce("r", dry)),
            ["强制注销"] = ("logoff（强制注销）", dry => PowerForce("l", dry)),
            ["清空剪贴板"] = ("清空当前剪贴板内容", dry =>
            {
                var o = new Repairs.Outcome();
                o.Steps.Add("cmd /c echo off | clip");
                if (dry) return o;
                try
                {
                    Process.Start(new ProcessStartInfo("cmd.exe", "/c echo off | clip")
                    { UseShellExecute = false, CreateNoWindow = true })?.WaitForExit(4000);
                    o.Steps.Add("剪贴板已清空");
                }
                catch (Exception ex) { o.Errors.Add(ex.Message); }
                return o;
            }),
            ["强制清空回收站"] = ("清空所有驱动器的回收站", dry =>
            {
                var o = new Repairs.Outcome();
                o.Steps.Add("SHEmptyRecycleBin(NULL, NULL, SHERB_NOCONFIRMATION)");
                if (dry) return o;
                try
                {
                    NativeMethods.SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4);
                    o.Steps.Add("回收站已清空");
                }
                catch (Exception ex) { o.Errors.Add(ex.Message); }
                return o;
            }),
            ["窗口总在最前"] = ("切换窗口置顶", dry =>
            {
                var o = new Repairs.Outcome();
                o.Steps.Add("切换主窗口 Topmost");
                if (dry) return o;
                if (System.Windows.Application.Current.MainWindow is { } w)
                {
                    w.Topmost = !w.Topmost;
                    o.Steps.Add("置顶 = " + w.Topmost);
                    ConfigStore.Current.Set("窗口置顶", w.Topmost ? "开启" : "关闭");
                    ConfigStore.Current.Save();
                }
                return o;
            }),
            ["Chkdsk磁盘检查"] = ("对系统盘执行只读检查", dry => Console("chkdsk C:", dry)),
            ["ipconfig"] = ("查看网络配置", dry => Console("ipconfig /all", dry)),
            ["卸载系统秘钥"] = ("slmgr /upk 卸载产品密钥（谨慎）", dry => Console("slmgr /upk", dry)),
            ["卸载注册表秘钥"] = ("slmgr /cpky 清除注册表中的密钥", dry => Console("slmgr /cpky", dry)),
            ["卸载KMS激活"] = ("slmgr /ckms 清除 KMS 设置", dry => Console("slmgr /ckms", dry)),
            ["计划重启"] = ("60 秒后重启（shutdown /r /t 60）", dry => Power("r", dry)),
            ["关显示器"] = ("关闭显示器", dry =>
            {
                var o = new Repairs.Outcome();
                o.Steps.Add("SendMessage(WM_SYSCOMMAND, SC_MONITORPOWER, 2)");
                if (dry) return o;
                try
                {
                    NativeMethods.SendMessage(new IntPtr(-1), 0x0112,
                                              new IntPtr(0xF170), new IntPtr(2));
                    o.Steps.Add("已关闭显示器（移动鼠标或按键恢复）");
                }
                catch (Exception ex) { o.Errors.Add(ex.Message); }
                return o;
            }),
            ["解锁磁盘访问权限"] = ("重置驱动器根目录的安全描述符", dry =>
            {
                var o = new Repairs.Outcome();
                var drive = System.IO.Path.GetPathRoot(
                    AppContext.BaseDirectory) ?? "C:\\\\";
                o.Steps.Add($"icacls {drive} /reset（仅根目录）");
                if (dry) return o;
                try
                {
                    Process.Start(new ProcessStartInfo("icacls",
                        $"{drive} /reset") { UseShellExecute = true,
                                              Verb = "runas" })?.Dispose();
                    o.Steps.Add("已请求管理员权限执行");
                }
                catch (Exception ex) { o.Errors.Add(ex.Message); }
                return o;
            }),
            ["查看活动IP端口"] = ("netstat -ano 列出活动连接", dry => Console("netstat -ano", dry)),
            ["查看电脑配置"] = ("systeminfo 汇总系统信息", dry => Console("systeminfo", dry)),
            ["查询系统是否永久激活"] = ("slmgr /dli 查看激活状态", dry => Console("slmgr /dli", dry)),
            ["查询系统详细授权"] = ("slmgr /dlv 查看详细授权", dry => Console("slmgr /dlv", dry)),
            ["查询系统部分授权"] = ("slmgr /dli 查看授权摘要", dry => Console("slmgr /dli", dry)),
            ["查看安装ID"] = ("slmgr /dli 中的安装 ID", dry => Console("slmgr /dli", dry)),
            ["查看上次登录电脑时间"] = ("quser 查看登录会话", dry => Console("quser", dry)),
            ["激活窗口"] = ("slui 打开激活界面", dry =>
            {
                var o = new Repairs.Outcome();
                o.Steps.Add("启动 slui.exe");
                if (!dry)
                {
                    var err = SystemLauncher.OpenExe("slui.exe");
                    if (!string.IsNullOrEmpty(err)) o.Errors.Add(err);
                }
                return o;
            }),
            ["更改密钥"] = ("slui 3 打开更改产品密钥", dry =>
            {
                var o = new Repairs.Outcome();
                o.Steps.Add("启动 slui.exe 3");
                if (!dry)
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo("slui.exe", "3")
                        { UseShellExecute = true })?.Dispose();
                    }
                    catch (Exception ex) { o.Errors.Add(ex.Message); }
                }
                return o;
            }),
            ["重启资源管理器"] = ("结束并重启 explorer.exe", RestartExplorer),
            ["刷新进程"] = ("重新扫描进程并统计内存占用", dry =>
            {
                var o = new Repairs.Outcome();
                Process[] procs;
                try { procs = Process.GetProcesses(); }
                catch (Exception ex) { o.Errors.Add("枚举进程失败：" + ex.Message); return o; }

                o.Steps.Add($"共 {procs.Length} 个进程");

                long totalWs = 0;
                var top = new List<(string Name, long Ws)>();
                foreach (var p in procs)
                {
                    try
                    {
                        long ws = p.WorkingSet64;
                        totalWs += ws;
                        top.Add((p.ProcessName, ws));
                    }
                    catch { /* 进程可能在枚举途中退出 */ }
                    finally { try { p.Dispose(); } catch { } }
                }

                o.Steps.Add($"总工作集 {totalWs / (1024.0 * 1024 * 1024):F2} GB");
                foreach (var t in top.OrderByDescending(x => x.Ws).Take(10))
                    o.Steps.Add($"  {t.Name} — {t.Ws / (1024.0 * 1024):F1} MB");
                return o;
            }),
            ["系统文件修复"] = ("运行 sfc /scannow 检查并修复系统文件", SystemFileRepair),
            ["磁盘清理"] = ("清理临时目录中的文件（先预览）", DiskCleanup),
            ["电脑强制命令"] = ("关机 / 重启 / 注销命令集", ShutdownCommands),
            ["重启"] = ("重新启动计算机", dry => Power("r", dry)),
            ["关机"] = ("关闭计算机", dry => Power("s", dry)),
            ["注销"] = ("注销当前用户", dry => Power("l", dry)),
            ["重置系统"] = ("调用系统重置（保留或删除文件由用户选择）", ResetSystem),
            ["程序卸载"] = ("读取已安装程序列表（界面上打开卸载窗口）", dry =>
            {
                var o = new Repairs.Outcome();
                List<UninstallEntry> list;
                try { list = ListUninstall(); }
                catch (Exception ex) { o.Errors.Add("读取卸载列表失败：" + ex.Message); return o; }

                o.Steps.Add($"已安装程序 {list.Count} 个");
                foreach (var e in list
                             .OrderByDescending(x => x.Name, StringComparer.OrdinalIgnoreCase)
                             .Take(12))
                {
                    var pub = string.IsNullOrWhiteSpace(e.Publisher) ? "（未知发布者）" : e.Publisher;
                    var ver = string.IsNullOrWhiteSpace(e.Version) ? "" : " " + e.Version;
                    o.Steps.Add($"  {e.Name}{ver} — {pub}");
                }
                if (list.Count > 12) o.Steps.Add($"  …另有 {list.Count - 12} 项");
                o.Steps.Add("界面上会打开卸载窗口，可逐项确认后卸载");
                return o;
            }),
            ["电脑屏幕保护"] = ("打开屏幕保护设置", dry => OpenCpl("desk.cpl,,1", dry)),
            ["网络管理"] = ("打开网络连接", dry => OpenCpl("ncpa.cpl", dry)),
            ["任务计划"] = ("打开任务计划程序", dry => OpenMsc("taskschd.msc", dry)),
            ["本地服务"] = ("打开服务管理", dry => OpenMsc("services.msc", dry)),
            ["系统信息"] = ("打开系统信息", dry => OpenExe2("msinfo32.exe", dry)),
            ["任务管理器"] = ("打开任务管理器", dry => OpenExe2("taskmgr.exe", dry)),
            ["关闭窗口边缘放大"] = ("关闭拖动窗口到屏幕边缘时自动排列", dry =>
            {
                var o = new Repairs.Outcome();
                const string path = @"Control Panel\Desktop";
                const string name = "WindowArrangementActive";
                o.Steps.Add($"写 HKCU\\{path}\\{name} = 0（关闭边缘自动排列 / Aero Snap）");
                if (dry) return o;
                try
                {
                    using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(
                        path, writable: true);
                    k?.SetValue(name, "0", Microsoft.Win32.RegistryValueKind.String);
                    o.Steps.Add("已写入。注销或重启资源管理器后生效。");
                }
                catch (Exception ex) { o.Errors.Add(ex.Message); }
                return o;
            }),
            // ---------------------------------------------------------------
            // 文件名清单（原程序「系统修复」页那组列表按钮）
            // 存储层见 NameList.cs：程序同级目录的「文件名清单.txt」，一行一个。
            // ---------------------------------------------------------------
            ["刷新文件名"] = ("重新读取文件名清单并列出内容", dry =>
            {
                var o = new Repairs.Outcome();
                var list = NameList.Load();
                o.Steps.Add($"清单文件：{NameList.StorePath}");
                o.Steps.Add($"共 {list.Count} 项");
                foreach (var x in list.Take(30)) o.Steps.Add("  " + x);
                if (list.Count > 30) o.Steps.Add($"  …另有 {list.Count - 30} 项");
                return o;
            }),

            ["添加文件名"] = ("把指定的名字加入文件名清单", dry =>
            {
                var o = new Repairs.Outcome();
                var arg = AppState.Current.NameArg;
                if (string.IsNullOrWhiteSpace(arg))
                {
                    o.Errors.Add("需要指定名字：界面会弹框询问，命令行用 --name <名字>");
                    return o;
                }
                o.Steps.Add($"清单文件：{NameList.StorePath}");
                if (dry)
                {
                    o.Steps.Add($"将添加「{arg}」");
                    return o;
                }
                var msg = NameList.Add(arg!, out var err);
                if (err.Length > 0) o.Errors.Add(err);
                else o.Steps.Add(msg);
                return o;
            }),

            ["删除文件名"] = ("从文件名清单移除指定名字（可省略扩展名）", dry =>
            {
                var o = new Repairs.Outcome();
                var arg = AppState.Current.NameArg;
                if (string.IsNullOrWhiteSpace(arg))
                {
                    o.Errors.Add("需要指定名字：界面会弹框询问，命令行用 --name <名字>");
                    return o;
                }
                if (dry)
                {
                    o.Steps.Add($"将从清单移除「{arg}」");
                    return o;
                }
                var msg = NameList.Remove(arg!, out var err);
                if (err.Length > 0) o.Errors.Add(err);
                else o.Steps.Add(msg);
                return o;
            }),

            ["修改文件名"] = ("把清单里的旧名字改掉，参数格式「旧名|新名」", dry =>
            {
                var o = new Repairs.Outcome();
                var arg = AppState.Current.NameArg;
                if (string.IsNullOrWhiteSpace(arg))
                {
                    o.Errors.Add("需要参数「旧名|新名」：界面会弹框询问，命令行用 --name \"旧|新\"");
                    return o;
                }
                if (dry)
                {
                    o.Steps.Add($"将修改：{arg}");
                    return o;
                }
                var msg = NameList.Rename(arg!, out var err);
                if (err.Length > 0) o.Errors.Add(err);
                else o.Steps.Add(msg);
                return o;
            }),

            ["路径文件名"] = ("显示文件名清单的存放位置并打开所在目录", dry =>
            {
                var o = new Repairs.Outcome();
                o.Steps.Add("清单路径：" + NameList.StorePath);
                o.Steps.Add(File.Exists(NameList.StorePath)
                    ? "文件已存在"
                    : "文件尚未创建（添加第一项时自动生成）");
                if (dry) return o;
                try
                {
                    var dir = Path.GetDirectoryName(NameList.StorePath);
                    if (!string.IsNullOrEmpty(dir))
                    {
                        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"")
                        { UseShellExecute = true })?.Dispose();
                        o.Steps.Add("已在资源管理器中打开所在目录");
                    }
                }
                catch (Exception ex) { o.Errors.Add(ex.Message); }
                return o;
            }),

            ["设置生效"] = ("按文件名清单检查本机同名文件，并让外观设置立即生效", dry =>
            {
                var o = new Repairs.Outcome();
                o.Steps.AddRange(NameList.Scan(dry));
                o.Steps.Add("重新应用当前主题，广播 WM_SETTINGCHANGE 让系统刷新外观");
                if (dry) return o;
                try
                {
                    if (System.Windows.Application.Current != null)
                        ThemeManager.Apply(ThemeManager.IsDark, persist: false);
                    o.Steps.Add("主题已重新应用");
                }
                catch (Exception ex) { o.Errors.Add("主题重载失败：" + ex.Message); }

                try
                {
                    NativeMethods.SendMessageTimeout(
                        new IntPtr(0xffff), 0x001A /* WM_SETTINGCHANGE */,
                        IntPtr.Zero, "Environment", 0x0002, 3000, out _);
                    o.Steps.Add("已广播设置变更");
                }
                catch { /* 广播失败不影响结果 */ }
                return o;
            }),

            ["刷新lnk列表"] = ("扫描桌面与开始菜单的快捷方式，报告失效项", dry =>
            {
                var o = new Repairs.Outcome();
                var dirs = new List<string>
                {
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                }.Distinct().ToList();

                var links = new List<string>();
                foreach (var d in dirs)
                {
                    if (!Directory.Exists(d)) continue;
                    try
                    {
                        links.AddRange(Directory.EnumerateFiles(
                            d, "*.lnk", SearchOption.AllDirectories));
                    }
                    catch { /* 个别目录无权限 */ }
                }
                o.Steps.Add($"快捷方式共 {links.Count} 个（扫描 {dirs.Count} 个目录）");
                if (links.Count == 0) return o;

                // 解析 .lnk 目标需要 WScript.Shell 的 CreateShortcut，
                // 用 IDispatch 反射调用，避免引入 COM 互操作程序集。
                object? shell = null;
                var shellType = Type.GetTypeFromProgID("WScript.Shell");
                try
                {
                    if (shellType != null) shell = Activator.CreateInstance(shellType);
                }
                catch { }

                int broken = 0, resolved = 0;
                foreach (var lnk in links.Take(400))
                {
                    string target = "";
                    try
                    {
                        if (shell != null && shellType != null)
                        {
                            var sc = shellType.InvokeMember("CreateShortcut",
                                System.Reflection.BindingFlags.InvokeMethod, null,
                                shell, new object[] { lnk });
                            if (sc != null)
                                target = (sc.GetType().InvokeMember("TargetPath",
                                    System.Reflection.BindingFlags.GetProperty, null,
                                    sc, null) as string) ?? "";
                        }
                    }
                    catch { }

                    if (target.Length == 0) continue;
                    resolved++;
                    if (!File.Exists(target) && !Directory.Exists(target))
                    {
                        broken++;
                        if (broken <= 20)
                            o.Steps.Add($"  失效：{Path.GetFileName(lnk)} → {target}");
                    }
                }

                o.Steps.Add($"已解析目标 {resolved} 个，"
                            + (broken == 0 ? "未发现失效快捷方式" : $"发现 {broken} 个失效快捷方式"));
                if (dry) o.Steps.Add("（dry-run 只读扫描，不改动任何快捷方式）");
                return o;
            }),

            ["其它"] = ("打开 Windows 设置主页", dry => Settings("ms-settings:", dry)),
            ["其它用户"] = ("打开「其他用户」设置页", dry => Settings("ms-settings:otherusers", dry)),

            ["主窗口"] = ("把工具箱主窗口显示并调到前台", dry =>
            {
                var o = new Repairs.Outcome();
                o.Steps.Add("显示主窗口并激活");
                if (dry) return o;
                try
                {
                    var app = System.Windows.Application.Current;
                    var w = app?.MainWindow;
                    if (w == null)
                    {
                        o.Steps.Add("命令行模式下没有主窗口，跳过");
                        return o;
                    }
                    w.Show();
                    if (w.WindowState == System.Windows.WindowState.Minimized)
                        w.WindowState = System.Windows.WindowState.Normal;
                    w.Activate();
                    o.Steps.Add("主窗口已激活");
                }
                catch (Exception ex) { o.Errors.Add(ex.Message); }
                return o;
            }),

            ["我的电脑"] = ("打开此电脑", dry =>
            {
                var o = new Repairs.Outcome();
                o.Steps.Add("打开 shell:MyComputerFolder");
                if (!dry)
                    try
                    {
                        Process.Start(new ProcessStartInfo("explorer.exe",
                            "shell:MyComputerFolder") { UseShellExecute = true })?.Dispose();
                    }
                    catch (Exception ex) { o.Errors.Add(ex.Message); }
                return o;
            }),
        };

    public static bool Contains(string name) => Actions.ContainsKey(name);

    public static Repairs.Outcome Run(string name, bool dry)
    {
        if (!Actions.TryGetValue(name, out var a))
        {
            var o = new Repairs.Outcome();
            o.Errors.Add("未登记的命令：" + name);
            return o;
        }
        try { return a.Run(dry); }
        catch (Exception ex)
        {
            var o = new Repairs.Outcome();
            o.Errors.Add(ex.Message);
            return o;
        }
    }


    /// <summary>在控制台窗口里执行命令并保留结果（cmd /k）。</summary>
    private static Repairs.Outcome Console(string command, bool dry)
    {
        var o = new Repairs.Outcome();
        o.Steps.Add("在控制台执行：" + command);
        if (dry) return o;
        try
        {
            Process.Start(new ProcessStartInfo("cmd.exe", "/k " + command)
            {
                UseShellExecute = true
            })?.Dispose();
            o.Steps.Add("已打开控制台窗口（关闭窗口即结束查看）");
        }
        catch (Exception ex) { o.Errors.Add(ex.Message); }
        return o;
    }

    // ---------------------------------------------------------------- 实现

    private static Repairs.Outcome RestartExplorer(bool dry)
    {
        var o = new Repairs.Outcome();
        o.Steps.Add("结束 explorer.exe");
        o.Steps.Add("重新启动 explorer.exe");
        if (dry) return o;
        try
        {
            foreach (var p in Process.GetProcessesByName("explorer"))
                try { p.Kill(); } catch { }
            System.Threading.Thread.Sleep(1500);
            Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true })
                   ?.Dispose();
            o.Steps.Add("已重启资源管理器");
        }
        catch (Exception ex) { o.Errors.Add(ex.Message); }
        return o;
    }

    private static Repairs.Outcome SystemFileRepair(bool dry)
    {
        var o = new Repairs.Outcome();
        o.Steps.Add("以管理员权限运行 sfc /scannow（耗时 5–20 分钟）");
        if (dry) return o;
        try
        {
            var psi = new ProcessStartInfo("cmd.exe", "/c sfc /scannow & pause")
            {
                UseShellExecute = true,
                Verb = "runas"
            };
            Process.Start(psi)?.Dispose();
            o.Steps.Add("已在独立窗口启动，请等待其完成");
        }
        catch (Exception ex) { o.Errors.Add("需要管理员权限：" + ex.Message); }
        return o;
    }

    private static Repairs.Outcome DiskCleanup(bool dry)
    {
        var o = new Repairs.Outcome();
        var dirs = new[]
        {
            Path.GetTempPath(),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                         @"Microsoft\Windows\INetCache")
        }.Distinct().ToArray();

        // dry-run 只列目标目录，绝不去扫盘。
        // 之前这里在 dry 检查之前就递归 EnumerateFiles 整个 Temp + INetCache，
        // 每个文件还要 new FileInfo 取长度，在慢速环境（虚拟机 / TCG）下会卡几分钟，
        // 表现成"点了没反应"。dry-run 必须便宜。
        if (dry)
        {
            foreach (var d in dirs)
                o.Steps.Add(Directory.Exists(d) ? $"将清理：{d}" : $"跳过（不存在）：{d}");
            o.Steps.Add("dry-run 不统计文件数量，实际执行时才扫描并删除");
            return o;
        }

        // 实际执行：带 20 秒时间预算，避免超大目录把界面拖死。
        // /c 风格的"尽力而为"：超时后停止扫描，已统计的部分照常删除。
        var deadline = DateTime.UtcNow.AddSeconds(20);
        long total = 0;
        int count = 0;
        bool truncated = false;

        foreach (var d in dirs)
        {
            if (!Directory.Exists(d)) continue;
            try
            {
                foreach (var f in Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories))
                {
                    if (DateTime.UtcNow > deadline) { truncated = true; break; }
                    try
                    {
                        total += new FileInfo(f).Length;
                        count++;
                    }
                    catch { }
                }
            }
            catch { }
            if (truncated) break;
        }

        o.Steps.Add($"可清理 {count} 个文件，共 {total / (1024.0 * 1024):F1} MB"
                    + (truncated ? "（已达 20 秒预算上限，仅统计部分）" : ""));

        int deleted = 0;
        var deadline2 = DateTime.UtcNow.AddSeconds(30);
        foreach (var d in dirs)
        {
            if (!Directory.Exists(d)) continue;
            try
            {
                foreach (var f in Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories))
                {
                    if (DateTime.UtcNow > deadline2) break;
                    try { File.Delete(f); deleted++; } catch { }
                }
            }
            catch { }
        }
        o.Steps.Add($"已删除 {deleted} 个文件");
        return o;
    }

    private static Repairs.Outcome ShutdownCommands(bool dry)
    {
        var o = new Repairs.Outcome();
        o.Steps.Add("可用命令：shutdown /s 关机；/r 重启；/l 注销");
        o.Steps.Add("请在功能列表中选择具体项执行（关机 / 重启 / 注销）");
        return o;
    }

    /// <summary>用 URI 协议打开 Windows 设置页。</summary>
    private static Repairs.Outcome Settings(string uri, bool dry)
    {
        var o = new Repairs.Outcome();
        o.Steps.Add("打开 " + uri);
        if (dry) return o;
        try
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) { o.Errors.Add(ex.Message); }
        return o;
    }

    /// <summary>在 PowerShell 窗口中执行命令（保留输出）。</summary>
    private static Repairs.Outcome Appx(string command, bool dry)
    {
        var o = new Repairs.Outcome();
        o.Steps.Add("powershell -NoExit -Command " + command);
        if (dry) return o;
        try
        {
            Process.Start(new ProcessStartInfo("powershell.exe",
                "-NoExit -ExecutionPolicy Bypass -Command \"" + command + "\"")
            { UseShellExecute = true })?.Dispose();
            o.Steps.Add("已在 PowerShell 窗口执行");
        }
        catch (Exception ex) { o.Errors.Add(ex.Message); }
        return o;
    }

    private static Repairs.Outcome PowerForce(string flag, bool dry)
    {
        var o = new Repairs.Outcome();
        o.Steps.Add($"执行 shutdown /{flag} /f /t 5");
        if (dry) return o;
        try
        {
            Process.Start(new ProcessStartInfo("shutdown", $"/{flag} /f /t 5")
            { UseShellExecute = true })?.Dispose();
            o.Steps.Add("已发起，5 秒后执行；shutdown /a 可取消");
        }
        catch (Exception ex) { o.Errors.Add(ex.Message); }
        return o;
    }

    private static Repairs.Outcome Power(string flag, bool dry)
    {
        var o = new Repairs.Outcome();
        var map = new Dictionary<string, string>
        {
            ["s"] = "关机", ["r"] = "重启", ["l"] = "注销"
        };
        o.Steps.Add($"执行 shutdown /{flag} /t 5（{map[flag]}）");
        if (dry) return o;
        try
        {
            Process.Start(new ProcessStartInfo("shutdown", $"/{flag} /t 5")
            { UseShellExecute = true })?.Dispose();
            o.Steps.Add("已发起，5 秒后执行；可用 shutdown /a 取消");
        }
        catch (Exception ex) { o.Errors.Add(ex.Message); }
        return o;
    }

    private static Repairs.Outcome ResetSystem(bool dry)
    {
        var o = new Repairs.Outcome();
        var v = Environment.OSVersion.Version;
        if (v.Major < 10)
        {
            o.Errors.Add("当前系统低于 Windows 10，不支持重置");
            return o;
        }
        o.Steps.Add("调用 systemreset -cleanpc（会进入系统重置向导）");
        if (dry) return o;
        try
        {
            Process.Start(new ProcessStartInfo("systemreset", "-cleanpc")
            { UseShellExecute = true, Verb = "runas" })?.Dispose();
        }
        catch (Exception ex) { o.Errors.Add("需要管理员权限：" + ex.Message); }
        return o;
    }

    private static Repairs.Outcome OpenMsc(string msc, bool dry)
    {
        var o = new Repairs.Outcome();
        o.Steps.Add("打开 " + msc);
        if (!dry) o.Errors.Add(SystemLauncher.OpenMsc(msc));
        o.Errors.RemoveAll(string.IsNullOrEmpty);
        return o;
    }

    private static Repairs.Outcome OpenCpl(string cpl, bool dry)
    {
        var o = new Repairs.Outcome();
        o.Steps.Add("打开 " + cpl);
        if (!dry)
        {
            var path = Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.System), cpl.Split(',')[0]);
            var err = SystemLauncher.OpenExe(path);
            if (!string.IsNullOrEmpty(err)) o.Errors.Add(err);
        }
        return o;
    }

    private static Repairs.Outcome OpenExe2(string exe, bool dry)
    {
        var o = new Repairs.Outcome();
        o.Steps.Add("打开 " + exe);
        if (!dry)
        {
            var err = SystemLauncher.OpenExe(exe);
            if (!string.IsNullOrEmpty(err)) o.Errors.Add(err);
        }
        return o;
    }

    // ---------------------------------------------------------------- 卸载列表

    public sealed record UninstallEntry(string Name, string Version, string Publisher,
                                        string Uninstall, string InstallLocation);

    public static List<UninstallEntry> ListUninstall()
    {
        var list = new List<UninstallEntry>();
        var roots = new (RegistryHive hive, string path)[]
        {
            (RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
            (RegistryHive.LocalMachine,
             @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
            (RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")
        };

        foreach (var (hive, path) in roots)
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
                using var root = baseKey.OpenSubKey(path);
                if (root == null) continue;
                foreach (var sub in root.GetSubKeyNames())
                {
                    using var k = root.OpenSubKey(sub);
                    var name = k?.GetValue("DisplayName") as string;
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    if ((k?.GetValue("SystemComponent") is int sc) && sc == 1) continue;
                    if (k?.GetValue("ParentKeyName") != null) continue;

                    list.Add(new UninstallEntry(
                        name,
                        k?.GetValue("DisplayVersion") as string ?? "",
                        k?.GetValue("Publisher") as string ?? "",
                        k?.GetValue("UninstallString") as string ?? "",
                        k?.GetValue("InstallLocation") as string ?? ""));
                }
            }
            catch { }
        }

        return list.OrderBy(e => e.Name, StringComparer.CurrentCulture).ToList();
    }

    public static bool RunUninstall(UninstallEntry e, out string message)
    {
        if (string.IsNullOrWhiteSpace(e.Uninstall))
        {
            message = "该项没有卸载命令";
            return false;
        }
        try
        {
            string exe, args;
            var s = e.Uninstall.Trim();
            if (s.StartsWith('"'))
            {
                int end = s.IndexOf('"', 1);
                exe = s[1..end];
                args = end + 1 < s.Length ? s[(end + 1)..].Trim() : "";
            }
            else
            {
                int sp = s.IndexOf(' ');
                exe = sp > 0 ? s[..sp] : s;
                args = sp > 0 ? s[(sp + 1)..] : "";
            }

            if (exe.ToLowerInvariant() is "msiexec.exe" or "msiexec")
            {
                Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true })
                       ?.Dispose();
            }
            else
            {
                Process.Start(new ProcessStartInfo(exe, args)
                {
                    UseShellExecute = true,
                    WorkingDirectory = Directory.Exists(e.InstallLocation)
                        ? e.InstallLocation : Path.GetDirectoryName(exe) ?? ""
                })?.Dispose();
            }
            message = "已启动卸载程序：" + Path.GetFileName(exe);
            return true;
        }
        catch (Exception ex)
        {
            message = "启动失败：" + ex.Message;
            return false;
        }
    }
}

internal static class NativeMethods
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    internal static extern IntPtr SendMessage(IntPtr hWnd, int msg,
                                              IntPtr wParam, IntPtr lParam);

    /// <summary>带超时的 SendMessage。广播 WM_SETTINGCHANGE 时必须用它，
    /// 否则只要有窗口不处理消息就会把调用方卡住。</summary>
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet =
        System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    internal static extern IntPtr SendMessageTimeout(
        IntPtr hWnd, uint msg, IntPtr wParam, string lParam,
        uint flags, uint timeout, out IntPtr result);

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet =
        System.Runtime.InteropServices.CharSet.Unicode)]
    internal static extern int SHEmptyRecycleBin(IntPtr hwnd, string? pszRootPath,
                                                 uint dwFlags);
}
