using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace ZhiYaToolbox;

/// <summary>
/// 系统修复引擎。全部按 Windows 的规范语义实现（策略键 / 资源管理器设置 / 缓存重建），
/// 不依赖原程序的实现细节。
///
/// 约定：每个动作返回执行步骤清单；dryRun=true 时只返回步骤不落盘。
/// </summary>
public static class Repairs
{
    public sealed class Outcome
    {
        public List<string> Steps { get; } = new();
        public List<string> Errors { get; } = new();
        public bool Ok => Errors.Count == 0;
        public string Message => Ok
            ? $"{Steps.Count} 项操作完成"
            : $"{Steps.Count} 项完成，{Errors.Count} 项失败：" +
              string.Join("；", Errors.Take(3));
    }

    private const string ExplorerAdv =
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private const string ExplorerPol =
        @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";
    private const string SystemPol =
        @"Software\Microsoft\Windows\CurrentVersion\Policies\System";
    private const string HideIcons =
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel";

    // 桌面图标 CLSID
    private const string ClsidThisPc = "{20D04FE0-3AEA-1069-A2D8-08002B30309D}";
    private const string ClsidRecycle = "{645FF040-5081-101B-9F08-00AA002F954E}";
    private const string ClsidNetwork = "{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}";
    private const string ClsidUserFiles = "{59031a47-3f72-44a7-89c5-5595fe6b30ee}";

    /// <summary>功能名 → 动作。名称取自原程序界面枚举结果。</summary>
    public static readonly Dictionary<string, (string Desc, Func<bool, Outcome> Run)> Actions
        = new(StringComparer.OrdinalIgnoreCase)
        {
            ["桌面右键添加关机菜单"] = ("在桌面右键菜单加入「关机」", dry =>
                DesktopVerb("关机", "shutdown.exe", "-s -t 5", dry)),
            ["删除桌面右键关机菜单"] = ("移除桌面右键菜单中的「关机」", dry =>
                RemoveDesktopVerb("关机", dry)),
            ["桌面右键添加重启菜单"] = ("在桌面右键菜单加入「重启」", dry =>
                DesktopVerb("重启", "shutdown.exe", "-r -t 5", dry)),
            ["删除桌面右键重启菜单"] = ("移除桌面右键菜单中的「重启」", dry =>
                RemoveDesktopVerb("重启", dry)),
            ["桌面右键添加电源选项"] = ("在桌面右键菜单加入「电源选项」", dry =>
                DesktopVerb("电源选项", "control.exe", "powercfg.cpl", dry)),
            ["删除桌面右键电源选项"] = ("移除桌面右键菜单中的「电源选项」", dry =>
                RemoveDesktopVerb("电源选项", dry)),
            ["禁止文件夹和此电脑"] = ("在本机中隐藏常用文件夹条目", dry =>
                HideThisPcFolders(dry)),
            ["解锁选中"] = ("解除指定文件/文件夹的权限限制（takeown + icacls）", dry =>
                UnlockSelected(dry)),

            ["修复磁盘访问权限"] = ("检查非系统盘根目录的访问权限，被拒时接管并授权", dry =>
                RepairDriveAccess(dry)),

            ["显示开始电源菜单"] = ("清除隐藏开始菜单电源按钮的策略", dry =>
            {
                var o = new Outcome();
                foreach (var v in new[] { "NoClose", "NoLogoff" })
                {
                    Delete(RegistryHive.CurrentUser, ExplorerPol, v, dry, o, "清除策略 " + v);
                    Delete(RegistryHive.LocalMachine,
                           @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer",
                           v, dry, o, "清除策略 " + v + "（机器）");
                }
                Delete(RegistryHive.CurrentUser,
                       @"Software\Microsoft\Windows\CurrentVersion\Policies\System",
                       "NoLogoff", dry, o, "清除 NoLogoff（系统级）");
                o.Steps.Add("注销或重启资源管理器后，开始菜单的电源按钮恢复显示");
                return o;
            }),
            ["删除查看登录电脑时间"] = ("清除本机保存的登录信息", dry =>
            {
                var o = new Outcome();
                Delete(RegistryHive.LocalMachine,
                       @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon",
                       "DefaultUserName", dry, o, "清除默认用户名");
                Delete(RegistryHive.LocalMachine,
                       @"SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\LogonUI",
                       "LastLoggedOnUser", dry, o, "清除上次登录用户");
                Delete(RegistryHive.LocalMachine,
                       @"SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\LogonUI",
                       "LastLoggedOnSAMUser", dry, o, "清除上次登录账户");
                return o;
            }),
            ["菜单右显变左显"] = ("把菜单弹出方向改为左对齐", dry =>
            {
                var o = new Outcome();
                Set(RegistryHive.CurrentUser, ExplorerAdv, "MenuDropAlignment", "1",
                    RegistryValueKind.String, dry, o, "菜单左对齐");
                return o;
            }),
            ["显示扩展名"] = ("把资源管理器的「隐藏已知文件扩展名」关掉", ShowExtensions),
            ["显示托盘图标"] = ("恢复通知区域始终显示所有图标", ShowTrayIcons),
            ["显示桌面图标"] = ("恢复桌面上的常用图标", ShowDesktopIcons),
            ["显示桌面回收站"] = ("在桌面显示回收站", dry => SetHiddenIcon(ClsidRecycle, dry)),
            ["显示桌面此电脑"] = ("在桌面显示「此电脑」", dry => SetHiddenIcon(ClsidThisPc, dry)),
            ["显示桌面网络图标"] = ("在桌面显示「网络」", dry => SetHiddenIcon(ClsidNetwork, dry)),
            ["显示桌面我的电脑"] = ("在桌面显示「此电脑」", dry => SetHiddenIcon(ClsidThisPc, dry)),
            ["显示电脑所有磁盘"] = ("解除对磁盘分区的隐藏（NoDrives）", ShowAllDrives),
            ["显示右键新建菜单"] = ("恢复 .txt 的「新建」菜单项", RestoreShellNew),

            ["修复运行"] = ("解除 Win+R 运行对话框的禁用", dry =>
                ClearPolicy(ExplorerPol, "NoRun", dry, "运行对话框")),
            ["修复任务管理器"] = ("解除任务管理器禁用", dry =>
                ClearPolicy(SystemPol, "DisableTaskMgr", dry, "任务管理器")),
            ["修复控制面板"] = ("解除控制面板禁用", dry =>
                ClearPolicy(ExplorerPol, "NoControlPanel", dry, "控制面板")),
            ["修复系统设置控制面板"] = ("解除控制面板禁用", dry =>
                ClearPolicy(ExplorerPol, "NoControlPanel", dry, "控制面板")),
            ["修复此电脑文件夹选项"] = ("解除文件夹选项禁用", dry =>
                ClearPolicy(ExplorerPol, "NoFolderOptions", dry, "文件夹选项")),
            ["修复桌面右键菜单"] = ("解除桌面右键菜单禁用", dry =>
                ClearPolicy(ExplorerPol, "NoViewContextMenu", dry, "右键菜单")),
            ["修复C盘根目录新建"] = ("解除驱动器根目录的右键菜单禁用", dry =>
                ClearPolicyMachine(ExplorerPol, "NoViewContextMenu", dry, "根目录右键菜单")),
            ["修复开始电源菜单"] = ("解除开始菜单电源按钮禁用", dry =>
                ClearPolicy(ExplorerPol, "NoClose", dry, "电源按钮")),
            ["修复注册表"] = ("解除注册表编辑器禁用", dry =>
                ClearPolicy(SystemPol, "DisableRegistryTools", dry, "注册表编辑器")),
            ["修复桌面壁纸"] = ("解除壁纸锁定并清理被强制的壁纸", RepairWallpaper),
            ["修复组策略"] = ("清理阻止组策略生效的策略值", RepairGroupPolicy),
            ["图标白板修复"] = ("重建图标缓存（白图标）", RebuildIconCache),
            ["修复桌面快捷方式白板"] = ("重建图标缓存（白图标）", RebuildIconCache),
            ["修复Cmd"] = ("重建 cmd 文件关联", RepairCmdAssoc),
            ["卸载注册表残留"] = ("扫描并清理指向不存在路径的卸载项", CleanOrphanUninstall),
            ["删除交互式登录"] = ("清除交互式登录的残留用户名", ClearAutoLogon),

            // ---------------- P3 新增：服务与缓存类修复 ----------------
            ["修复任务栏"] = ("清除任务栏锁定策略", RepairTaskbar),
            ["修复音频服务"] = ("AudioSrv / AudioEndpointBuilder 恢复自动启动", dry =>
                AudioServices(dry)),
            ["修复打印服务"] = ("Spooler 恢复自动启动并清空卡住的打印队列", RepairSpooler),
            ["修复Windows更新服务"] = ("wuauserv / BITS / cryptsvc 恢复自动启动", RepairUpdateServices),
            ["修复时间同步"] = ("w32time 恢复自动启动并重新同步", RepairTimeSync),
            ["修复字体缓存"] = ("停止字体缓存服务并清理缓存文件", RepairFontCache),
            ["修复缩略图缓存"] = ("删除 thumbcache 缓存文件", RepairThumbCache),
            ["修复UAC设置"] = ("恢复 UAC 开启与默认提示级别", RepairUac),
            ["修复自动播放"] = ("解除自动播放被策略禁用", RepairAutoPlay),
            ["修复搜索"] = ("WSearch 恢复自动启动并清理搜索策略", RepairSearch),
            ["清理临时文件"] = ("清理用户临时目录中 24 小时前的文件", CleanTemp),
        };

    public static IEnumerable<string> Names => Actions.Keys;

    public static bool Contains(string name) => Actions.ContainsKey(name);

    public static Outcome Run(string name, bool dryRun)
    {
        if (!Actions.TryGetValue(name, out var a))
        {
            var o = new Outcome();
            o.Errors.Add("未登记的动作：" + name);
            return o;
        }
        try
        {
            return a.Run(dryRun);
        }
        catch (Exception ex)
        {
            // 动作执行中抛异常时，lambda 内部已产生的 Steps 会随异常丢失。
            // 这里补一条提示，避免用户误以为"什么都没做"——前面几步可能已经生效。
            var o = new Outcome();
            o.Steps.Add($"动作「{name}」执行中断（{ex.GetType().Name}）");
            o.Steps.Add("注意：中断前的步骤可能已部分生效，请核对实际状态");
            o.Errors.Add(ex.Message);
            return o;
        }
    }

    // ---------------------------------------------------------------- 基础

    private static void Set(RegistryHive hive, string path, string name, object value,
                            RegistryValueKind kind, bool dryRun, Outcome o, string desc)
    {
        o.Steps.Add($"{desc} → {hive}\\{path}\\{name} = {value}");
        if (dryRun) return;
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
            using var k = baseKey.CreateSubKey(path, writable: true);
            k?.SetValue(name, value, kind);
        }
        catch (Exception ex) { o.Errors.Add($"{desc}：{ex.Message}"); }
    }

    private static void Delete(RegistryHive hive, string path, string name, bool dryRun,
                               Outcome o, string desc)
    {
        o.Steps.Add($"{desc} → 删除 {hive}\\{path}\\{name}");
        if (dryRun) return;
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
            using var k = baseKey.OpenSubKey(path, writable: true);
            if (k?.GetValue(name) != null) k.DeleteValue(name, false);
        }
        catch (Exception ex) { o.Errors.Add($"{desc}：{ex.Message}"); }
    }

    private static Outcome ClearPolicy(string sub, string value, bool dry, string what)
    {
        var o = new Outcome();
        Delete(RegistryHive.CurrentUser, sub, value, dry, o, "解除" + what + "限制(用户)");
        Delete(RegistryHive.LocalMachine, sub, value, dry, o, "解除" + what + "限制(机器)");
        return o;
    }

    private static Outcome ClearPolicyMachine(string sub, string value, bool dry, string what)
    {
        var o = new Outcome();
        Delete(RegistryHive.LocalMachine, sub, value, dry, o, "解除" + what + "限制");
        return o;
    }


    private const string DesktopBackground =
        @"DesktopBackground\Shell";

    /// <summary>在桌面右键菜单加入一个命令项。</summary>
    private static Outcome DesktopVerb(string title, string exe, string args, bool dry)
    {
        var o = new Outcome();
        o.Steps.Add(@"新建 HKCR\" + DesktopBackground + @"\" + title + @"\command");
        if (dry) return o;
        try
        {
            using var cmd = Registry.ClassesRoot.CreateSubKey(
                $@"{DesktopBackground}\{title}\command");
            cmd?.SetValue(null, $"\"{exe}\" {args}", RegistryValueKind.String);
            using var item = Registry.ClassesRoot.CreateSubKey(
                $@"{DesktopBackground}\{title}");
            item?.SetValue("Icon", exe, RegistryValueKind.String);
        }
        catch (Exception ex) { o.Errors.Add("需要管理员权限：" + ex.Message); }
        return o;
    }

    private static Outcome RemoveDesktopVerb(string title, bool dry)
    {
        var o = new Outcome();
        o.Steps.Add(@"删除 HKCR\" + DesktopBackground + @"\" + title);
        if (dry) return o;
        try
        {
            Registry.ClassesRoot.DeleteSubKeyTree(
                $@"{DesktopBackground}\{title}", throwOnMissingSubKey: false);
        }
        catch (Exception ex) { o.Errors.Add("需要管理员权限：" + ex.Message); }
        return o;
    }

    // ---------------------------------------------------------------
    // 解锁文件 / 文件夹权限
    // ---------------------------------------------------------------

    /// <summary>
    /// 「解锁选中」的真实动作：接管所有权，再给当前用户完全控制。
    ///
    /// 用两条系统自带命令完成，不依赖第三方权限库：
    ///   takeown /f &lt;path&gt; /a      把所有者设为 Administrators 组
    ///   icacls  &lt;path&gt; /grant ...   递归授予当前用户 F（完全控制）
    ///
    /// /c 是"继续处理错误"，/t 是递归（对目录生效，对文件无害）。
    /// </summary>
    public static Outcome UnlockPath(string path, bool dry)
    {
        var o = new Outcome();
        if (string.IsNullOrWhiteSpace(path))
        {
            o.Errors.Add("未指定路径");
            return o;
        }
        path = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
        bool isDir = Directory.Exists(path);
        bool isFile = File.Exists(path);
        if (!isDir && !isFile)
        {
            o.Errors.Add("路径不存在：" + path);
            return o;
        }

        var user = Environment.UserDomainName + "\\" + Environment.UserName;
        o.Steps.Add($"接管所有权：takeown /f \"{path}\" /a");
        o.Steps.Add($"授予完全控制：icacls \"{path}\" /grant \"{user}\":F /t /c");
        if (dry) return o;

        var (code1, out1) = RunHidden("takeown", $"/f \"{path}\" /a");
        o.Steps.Add($"takeown 退出码 {code1}"
                    + (string.IsNullOrWhiteSpace(out1) ? "" : "：" + FirstLine(out1)));
        if (code1 != 0 && code1 != 1)
            o.Errors.Add($"takeown 失败（{code1}）：{FirstLine(out1)}");

        var (code2, out2) = RunHidden("icacls", $"\"{path}\" /grant \"{user}\":F /t /c");
        o.Steps.Add($"icacls 退出码 {code2}"
                    + (string.IsNullOrWhiteSpace(out2) ? "" : "：" + FirstLine(out2)));
        if (code2 != 0)
            o.Errors.Add($"icacls 失败（{code2}）：{FirstLine(out2)}");
        else
            o.Steps.Add("权限已恢复：当前用户对该路径拥有完全控制");

        return o;
    }

    /// <summary>
    /// 「修复磁盘访问权限」：检查非系统盘根目录是否可写，被拒绝时接管所有权并授权。
    ///
    /// 刻意跳过系统盘 —— 改系统盘根目录 ACL 有影响启动的风险，
    /// 而这类"访问被拒绝"绝大多数发生在 U 盘 / 移动硬盘 / 数据盘上。
    /// </summary>
    private static Outcome RepairDriveAccess(bool dry)
    {
        var o = new Outcome();
        var sysRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";

        var targets = new List<string>();
        try
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady) continue;
                    if (d.DriveType != DriveType.Fixed &&
                        d.DriveType != DriveType.Removable) continue;
                    var root = d.RootDirectory.FullName;
                    if (string.Equals(root, sysRoot, StringComparison.OrdinalIgnoreCase))
                        continue;
                    targets.Add(root);
                }
                catch { /* 单个磁盘读取失败不影响其它 */ }
            }
        }
        catch (Exception ex) { o.Errors.Add("枚举磁盘失败：" + ex.Message); }

        if (targets.Count == 0)
        {
            o.Steps.Add($"没有非系统盘需要检查（系统盘 {sysRoot} 不在本动作范围内）");
            return o;
        }

        var user = Environment.UserDomainName + "\\" + Environment.UserName;
        int fixedCount = 0;

        foreach (var root in targets)
        {
            bool writable = CanWriteTo(root);
            o.Steps.Add($"{root}：{(writable ? "访问正常" : "访问受限，需要修复")}");
            if (writable) continue;

            o.Steps.Add($"  接管所有权：takeown /f \"{root}\" /a");
            o.Steps.Add($"  授予完全控制：icacls \"{root}\" /grant \"{user}\":F");
            if (dry) continue;

            var (c1, m1) = RunHidden("takeown", $"/f \"{root}\" /a");
            if (c1 != 0) o.Errors.Add($"takeown {root} 失败（{c1}）：{FirstLine(m1)}");

            var (c2, m2) = RunHidden("icacls", $"\"{root}\" /grant \"{user}\":F");
            if (c2 != 0) o.Errors.Add($"icacls {root} 失败（{c2}）：{FirstLine(m2)}");
            else fixedCount++;
        }

        if (!dry)
            o.Steps.Add(fixedCount > 0
                ? $"已恢复 {fixedCount} 个磁盘的访问权限"
                : "所有磁盘访问均正常，未做改动");
        return o;
    }

    /// <summary>能不能在指定目录里创建并删除一个探针文件。</summary>
    private static bool CanWriteTo(string dir)
    {
        try
        {
            var probe = Path.Combine(dir, ".zhiya_write_probe");
            File.WriteAllText(probe, "probe");
            File.Delete(probe);
            return true;
        }
        catch { return false; }
    }

    /// <summary>「解锁选中」入口：路径来自界面输入或命令行 --unlock。</summary>
    private static Outcome UnlockSelected(bool dry)
    {
        var target = AppState.Current.UnlockTarget;
        if (string.IsNullOrWhiteSpace(target))
        {
            var o = new Outcome();
            o.Errors.Add("请先在界面上选择文件/文件夹，或用命令行 --unlock <路径> 指定目标");
            return o;
        }
        return UnlockPath(target!, dry);
    }

    /// <summary>后台运行控制台程序，返回退出码和输出首行。</summary>
    private static (int Code, string Output) RunHidden(string exe, string args)
    {
        try
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardErrorEncoding = System.Text.Encoding.UTF8,
            };
            using var p = Process.Start(psi);
            if (p == null) return (-1, "无法启动 " + exe);
            var so = p.StandardOutput.ReadToEnd();
            var se = p.StandardError.ReadToEnd();
            if (!p.WaitForExit(60_000))
            {
                try { p.Kill(entireProcessTree: true); } catch { }
                return (-2, "超时未结束");
            }
            var text = string.IsNullOrWhiteSpace(so) ? se : so;
            return (p.ExitCode, text ?? "");
        }
        catch (Exception ex) { return (-1, ex.Message); }
    }

    private static string FirstLine(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var line = s.Split('\n').Select(x => x.Trim())
                    .FirstOrDefault(x => x.Length > 0) ?? "";
        return line.Length > 160 ? line.Substring(0, 160) : line;
    }

    /// <summary>在本机(此电脑)中隐藏六个常用文件夹。</summary>
    private static Outcome HideThisPcFolders(bool dry)
    {
        var o = new Outcome();
        // FolderDescriptions 的 GUID
        var guids = new[]
        {
            "{0DB7E03F-FC29-4DC6-9020-FF41B59E513A}", // 3D Objects
            "{FDD39AD0-238F-46AF-ADB4-6C85480369C7}", // Documents
            "{374DE290-123F-4565-9164-39C4925E467B}", // Downloads
            "{4BD8D571-6D19-48D3-BE97-422220080E43}", // Music
            "{33E28130-4E1E-4676-835A-98395C3BC3BB}", // Pictures
            "{18989B1D-99B5-455B-841C-AB7C74E4DDFC}"  // Videos
        };

        foreach (var g in guids)
        {
            var path = $@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\FolderDescriptions\{g}\PropertyBag";
            Set(RegistryHive.LocalMachine, path, "ThisPCPolicy", "Hide",
                RegistryValueKind.String, dry, o, "隐藏文件夹 " + g);
        }
        return o;
    }

    // ---------------------------------------------------------------- 显示类

    private static Outcome ShowExtensions(bool dry)
    {
        var o = new Outcome();
        Set(RegistryHive.CurrentUser, ExplorerAdv, "HideFileExt", 0,
            RegistryValueKind.DWord, dry, o, "显示已知文件扩展名");
        return o;
    }

    private static Outcome ShowTrayIcons(bool dry)
    {
        var o = new Outcome();
        Set(RegistryHive.CurrentUser, ExplorerAdv, "EnableAutoTray", 0,
            RegistryValueKind.DWord, dry, o, "通知区域显示所有图标");
        return o;
    }

    private static Outcome ShowDesktopIcons(bool dry)
    {
        var o = new Outcome();
        foreach (var clsid in new[] { ClsidThisPc, ClsidRecycle, ClsidNetwork, ClsidUserFiles })
        {
            Set(RegistryHive.CurrentUser, HideIcons, clsid, 0,
                RegistryValueKind.DWord, dry, o, "显示桌面图标 " + clsid);
        }
        return o;
    }

    private static Outcome SetHiddenIcon(string clsid, bool dry)
    {
        var o = new Outcome();
        Set(RegistryHive.CurrentUser, HideIcons, clsid, 0,
            RegistryValueKind.DWord, dry, o, "显示桌面图标 " + clsid);
        return o;
    }

    private static Outcome ShowAllDrives(bool dry)
    {
        var o = new Outcome();
        Set(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer",
            "NoDrives", 0, RegistryValueKind.DWord, dry, o, "解除磁盘隐藏(用户)");
        Set(RegistryHive.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer",
            "NoDrives", 0, RegistryValueKind.DWord, dry, o, "解除磁盘隐藏(机器)");
        return o;
    }

    private static Outcome RestoreShellNew(bool dry)
    {
        var o = new Outcome();
        o.Steps.Add(@"恢复 HKCR\.txt 的 ShellNew\NullFile");
        if (dry) return o;
        try
        {
            using var ext = Registry.ClassesRoot.CreateSubKey(@".txt");
            ext?.SetValue(null, "txtfile", RegistryValueKind.String);
            using var sn = Registry.ClassesRoot.CreateSubKey(@".txt\ShellNew");
            sn?.SetValue("NullFile", "", RegistryValueKind.String);
        }
        catch (Exception ex) { o.Errors.Add(ex.Message); }
        return o;
    }

    private static Outcome RepairWallpaper(bool dry)
    {
        var o = new Outcome();
        Delete(RegistryHive.CurrentUser, SystemPol, "Wallpaper", dry, o, "清除被强制指定的壁纸");
        Delete(RegistryHive.CurrentUser, SystemPol, "NoDispBackgroundPage", dry, o,
               "解除背景设置禁用");
        Set(RegistryHive.CurrentUser, @"Control Panel\Desktop", "WallpaperStyle", "10",
            RegistryValueKind.String, dry, o, "壁纸填充方式");
        return o;
    }

    private static Outcome RepairGroupPolicy(bool dry)
    {
        var o = new Outcome();
        foreach (var (sub, name) in new[]
                 {
                     (ExplorerPol, "NoGPOListChanges"),
                     (ExplorerPol, "NoManageMyComputerVerb"),
                     (SystemPol, "DisableGPO"),
                     (SystemPol, "EnableULEX")
                 })
            Delete(RegistryHive.LocalMachine, sub, name, dry, o, "清除策略值 " + name);

        o.Steps.Add(@"确保 HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies 可写");
        if (!dry)
        {
            try
            {
                using var k = Registry.LocalMachine.CreateSubKey(
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies");
                k?.Flush();
            }
            catch (Exception ex) { o.Errors.Add("需要管理员权限：" + ex.Message); }
        }
        return o;
    }

    private static Outcome RepairCmdAssoc(bool dry)
    {
        var o = new Outcome();
        var r = Associations.Repair(Associations.Find(".cmd")!, dry);
        o.Steps.AddRange(r.Actions);
        o.Errors.AddRange(r.Errors);
        return o;
    }

    // ---------------------------------------------------------------- 缓存/清理

    private static Outcome RebuildIconCache(bool dry)
    {
        var o = new Outcome();
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var targets = new[]
        {
            Path.Combine(local, @"IconCache.db"),
            Path.Combine(local, @"Microsoft\Windows\Explorer\iconcache_*.db"),
            Path.Combine(local, @"Microsoft\Windows\Explorer\thumbcache_*.db")
        };

        var files = new List<string>();
        foreach (var t in targets)
        {
            var dir = Path.GetDirectoryName(t) ?? "";
            var pat = Path.GetFileName(t);
            if (!Directory.Exists(dir)) continue;
            try { files.AddRange(Directory.GetFiles(dir, pat)); } catch { }
        }

        o.Steps.Add($"删除图标缓存 {files.Count} 个文件");
        if (!dry)
        {
            foreach (var f in files)
            {
                try { File.Delete(f); }
                catch (Exception ex) { o.Errors.Add(Path.GetFileName(f) + "：" + ex.Message); }
            }
            try
            {
                var psi = new ProcessStartInfo("ie4uinit.exe", "-show")
                { UseShellExecute = false, CreateNoWindow = true };
                Process.Start(psi)?.WaitForExit(5000);
                o.Steps.Add("已刷新图标缓存");
            }
            catch { }
        }
        return o;
    }

    private static Outcome CleanOrphanUninstall(bool dry)
    {
        var o = new Outcome();
        var roots = new (RegistryHive hive, string path)[]
        {
            (RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
            (RegistryHive.LocalMachine,
             @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
            (RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")
        };

        var orphans = new List<(RegistryHive hive, string root, string key, string name)>();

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
                    var loc = k?.GetValue("InstallLocation") as string;
                    var unins = k?.GetValue("UninstallString") as string;
                    var display = k?.GetValue("DisplayName") as string;
                    if (string.IsNullOrEmpty(display)) continue;

                    bool broken = false;
                    if (!string.IsNullOrEmpty(loc))
                    {
                        var p = Environment.ExpandEnvironmentVariables(loc.Trim('"', ' '));
                        if (p.Length > 3 && !Directory.Exists(p)) broken = true;
                    }
                    else if (!string.IsNullOrEmpty(unins))
                    {
                        var exe = ExtractExe(unins);
                        var p = Environment.ExpandEnvironmentVariables(exe.Trim('"', ' '));
                        if (p.Length > 3 && !File.Exists(p)) broken = true;
                    }

                    if (broken) orphans.Add((hive, path, sub, display));
                }
            }
            catch { }
        }

        o.Steps.Add($"发现 {orphans.Count} 条无效卸载项");
        foreach (var x in orphans.Take(10))
            o.Steps.Add("  · " + x.name);

        if (!dry && orphans.Count > 0)
        {
            // 先备份
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            var backup = Path.Combine(Detox.DataDir, $"uninstall-{stamp}.reg");
            try
            {
                var lines = new List<string> { "Windows Registry Editor Version 5.00", "" };
                foreach (var g in orphans.GroupBy(x => (x.hive, x.root)))
                {
                    var hiveName = g.Key.hive == RegistryHive.CurrentUser
                        ? "HKEY_CURRENT_USER" : "HKEY_LOCAL_MACHINE";
                    var tmp = Path.Combine(Path.GetTempPath(), $"u_{stamp}.reg");
                    var psi = new ProcessStartInfo("reg")
                    {
                        Arguments = $"export \"{hiveName}\\{g.Key.root}\" \"{tmp}\" /y",
                        UseShellExecute = false, CreateNoWindow = true
                    };
                    Process.Start(psi)?.WaitForExit(8000);
                    if (File.Exists(tmp))
                    {
                        lines.Add(File.ReadAllText(tmp, System.Text.Encoding.Unicode));
                        File.Delete(tmp);
                    }
                }
                File.WriteAllText(backup, string.Join("\n", lines),
                                  System.Text.Encoding.Unicode);
                o.Steps.Add("备份：" + backup);
            }
            catch { }

            foreach (var x in orphans)
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(x.hive, RegistryView.Default);
                    baseKey.DeleteSubKeyTree(x.root + "\\" + x.key, false);
                }
                catch (Exception ex) { o.Errors.Add(x.name + "：" + ex.Message); }
            }
        }
        return o;
    }

    private static Outcome ClearAutoLogon(bool dry)
    {
        var o = new Outcome();
        var winlogon = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon";
        Delete(RegistryHive.LocalMachine, winlogon, "DefaultUserName", dry, o, "清除默认用户名");
        Delete(RegistryHive.LocalMachine, winlogon, "AutoAdminLogon", dry, o, "关闭自动登录");
        Delete(RegistryHive.LocalMachine, winlogon, "DefaultPassword", dry, o, "清除保存的密码");
        try
        {
            var last = Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.UserProfile), @"..\..\");
            o.Steps.Add("提示：登录界面历史用户名由系统维护，清理后需注销或重启生效");
        }
        catch { }
        return o;
    }

    private static string ExtractExe(string cmd)
    {
        cmd = cmd.Trim();
        if (cmd.StartsWith('"'))
        {
            int e = cmd.IndexOf('"', 1);
            return e > 0 ? cmd[1..e] : cmd;
        }
        int sp = cmd.IndexOf(' ');
        return sp > 0 ? cmd[..sp] : cmd;
    }

    // ---------------------------------------------------------------- 服务与缓存（P3 新增）

    /// <summary>执行一个控制台程序，返回输出；失败时把输出记进 errors。</summary>
    private static string RunTool(string exe, string args, Outcome o, bool tolerateFailure = false)
    {
        try
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p == null) { o.Errors.Add($"{exe} 无法启动"); return ""; }
            string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            p.WaitForExit(20000);
            output = output.Trim();
            if (p.ExitCode != 0 && !tolerateFailure)
                o.Errors.Add($"{exe} {args} 返回 {p.ExitCode}：{Shorten(output)}");
            return output;
        }
        catch (Exception ex)
        {
            o.Errors.Add($"{exe} 执行失败：{ex.Message}");
            return "";
        }
    }

    private static string Shorten(string s) =>
        string.IsNullOrWhiteSpace(s) ? "（无输出）"
        : (s.Length > 160 ? s[..157] + "…" : s.Replace("\r\n", " ").Replace('\n', ' '));

    /// <summary>sc config &lt;name&gt; start= auto（可选立即启动）。</summary>
    private static void ServiceAuto(string name, bool startNow, bool dry, Outcome o, string what)
    {
        o.Steps.Add($"{what}：sc config {name} start= auto");
        if (dry) return;
        RunTool("sc.exe", $"config {name} start= auto", o);
        if (!startNow) return;
        var r = RunTool("sc.exe", $"start {name}", o, tolerateFailure: true);
        o.Steps.Add($"{what}：sc start {name} → {Shorten(r)}");
    }

    private static void ServiceStop(string name, bool dry, Outcome o, string what)
    {
        o.Steps.Add($"{what}：sc stop {name}");
        if (dry) return;
        RunTool("sc.exe", $"stop {name}", o, tolerateFailure: true);
    }

    private static Outcome AudioServices(bool dry)
    {
        var o = new Outcome();
        ServiceAuto("Audiosrv", true, dry, o, "Windows 音频");
        ServiceAuto("AudioEndpointBuilder", true, dry, o, "音频终结点生成器");
        o.Steps.Add("提示：若仍无声，检查设备管理器中声卡驱动状态");
        return o;
    }

    private static Outcome RepairUpdateServices(bool dry)
    {
        var o = new Outcome();
        ServiceAuto("wuauserv", true, dry, o, "Windows 更新");
        ServiceAuto("bits", true, dry, o, "后台智能传输");
        ServiceAuto("cryptsvc", true, dry, o, "加密服务");
        ServiceAuto("msiserver", false, dry, o, "Windows Installer");
        return o;
    }

    /// <summary>
    /// 安全枚举目录下的文件。目录不存在或没有权限时返回空数组。
    ///
    /// 之前写成 `Directory.Exists(d) ? Directory.GetFiles(d, p) : ...`，
    /// 看似安全其实不然：目录存在但当前进程无读取权限时 GetFiles 会抛
    /// UnauthorizedAccessException（打印队列 spool\PRINTERS 就是典型），
    /// 整个动作会因此中断。
    /// </summary>
    private static string[] SafeGetFiles(string dir, string pattern)
    {
        try
        {
            return Directory.Exists(dir)
                ? Directory.GetFiles(dir, pattern)
                : Array.Empty<string>();
        }
        catch { return Array.Empty<string>(); }
    }

    private static Outcome RepairSpooler(bool dry)
    {
        var o = new Outcome();
        ServiceAuto("Spooler", true, dry, o, "打印后台处理");

        var queue = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            @"System32\spool\PRINTERS");

        var shd = SafeGetFiles(queue, "*.shd");
        var spl = SafeGetFiles(queue, "*.spl");
        int files = shd.Length + spl.Length;

        bool readable;
        try { readable = Directory.Exists(queue); } catch { readable = false; }
        if (readable && files == 0)
            o.Steps.Add($"打印队列残留 0 个作业文件（{queue}）");
        else if (files > 0)
            o.Steps.Add($"打印队列残留 {files} 个作业文件（将清空）");
        else
            o.Steps.Add($"打印队列目录不可读或不存在（{queue}）——清空需要管理员权限");

        if (!dry && files > 0)
        {
            foreach (var f in shd.Concat(spl))
            {
                try { File.Delete(f); }
                catch (Exception ex) { o.Errors.Add(Path.GetFileName(f) + "：" + ex.Message); }
            }
        }
        return o;
    }

    private static Outcome RepairTimeSync(bool dry)
    {
        var o = new Outcome();
        ServiceAuto("w32time", true, dry, o, "Windows 时间");
        o.Steps.Add("w32tm /config /manualpeerlist:time.windows.com,0x9 /syncfromflags:manual /update");
        if (dry) return o;
        RunTool("w32tm.exe",
            "/config /manualpeerlist:time.windows.com,0x9 /syncfromflags:manual /update", o);
        o.Steps.Add("w32tm /resync");
        var r = RunTool("w32tm.exe", "/resync", o, tolerateFailure: true);
        o.Steps.Add("同步结果：" + Shorten(r));
        return o;
    }

    private static Outcome RepairSearch(bool dry)
    {
        var o = new Outcome();
        ServiceAuto("WSearch", true, dry, o, "Windows 搜索");

        const string searchPol = @"SOFTWARE\Policies\Microsoft\Windows\Windows Search";
        foreach (var v in new[] { "AllowCortana", "ConnectedSearchUseWeb", "DisableWebSearch" })
            Delete(RegistryHive.LocalMachine, searchPol, v, dry, o, "清除搜索策略 " + v);

        Delete(RegistryHive.CurrentUser,
               @"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled",
               dry, o, "恢复搜索框网络建议");
        return o;
    }

    private static Outcome RepairFontCache(bool dry)
    {
        var o = new Outcome();
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var dir = Path.Combine(windows, @"ServiceProfiles\LocalService\AppData\Local\FontCache");

        ServiceStop("FontCache", dry, o, "字体缓存服务");
        var files = SafeGetFiles(dir, "*.dat");
        o.Steps.Add($"字体缓存目录：{dir}（{files.Length} 个缓存文件）");

        if (!dry)
        {
            foreach (var f in files)
            {
                try { File.Delete(f); }
                catch (Exception ex) { o.Errors.Add(Path.GetFileName(f) + "：" + ex.Message); }
            }
            o.Steps.Add("提示：重启后字体渲染恢复正常");
        }
        return o;
    }

    private static Outcome RepairThumbCache(bool dry)
    {
        var o = new Outcome();
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var dir = Path.Combine(local, @"Microsoft\Windows\Explorer");
        var files = SafeGetFiles(dir, "thumbcache_*.db");

        o.Steps.Add($"缩略图缓存 {files.Length} 个文件（{dir}）");
        if (dry) return o;

        foreach (var f in files)
        {
            try { File.Delete(f); }
            catch (Exception ex) { o.Errors.Add(Path.GetFileName(f) + "：" + ex.Message); }
        }
        o.Steps.Add("提示：资源管理器会按需重建缩略图缓存");
        return o;
    }

    private static Outcome RepairUac(bool dry)
    {
        var o = new Outcome();
        Set(RegistryHive.LocalMachine, SystemPol, "EnableLUA", 1,
            RegistryValueKind.DWord, dry, o, "开启用户账户控制");
        Set(RegistryHive.LocalMachine, SystemPol, "ConsentPromptBehaviorAdmin", 5,
            RegistryValueKind.DWord, dry, o, "管理员提权提示（默认级别）");
        Set(RegistryHive.LocalMachine, SystemPol, "PromptOnSecureDesktop", 1,
            RegistryValueKind.DWord, dry, o, "提权对话框使用安全桌面");
        Set(RegistryHive.LocalMachine, SystemPol, "EnableInstallerDetection", 1,
            RegistryValueKind.DWord, dry, o, "开启安装程序检测");
        o.Steps.Add("提示：需要重启才能完全生效");
        return o;
    }

    private static Outcome RepairAutoPlay(bool dry)
    {
        var o = new Outcome();
        Set(RegistryHive.CurrentUser,
            @"Software\Microsoft\Windows\CurrentVersion\Explorer\AutoplayHandlers",
            "DisableAutoplay", 0, RegistryValueKind.DWord, dry, o, "恢复自动播放");
        Delete(RegistryHive.CurrentUser, ExplorerPol, "NoDriveTypeAutoRun", dry, o,
               "解除驱动器自动运行限制(用户)");
        Delete(RegistryHive.LocalMachine, ExplorerPol, "NoDriveTypeAutoRun", dry, o,
               "解除驱动器自动运行限制(机器)");
        Delete(RegistryHive.CurrentUser, ExplorerPol, "NoAutorun", dry, o, "解除禁止自动运行");
        return o;
    }

    private static Outcome RepairTaskbar(bool dry)
    {
        var o = new Outcome();
        foreach (var v in new[] { "NoToolbarCustomize", "NoSetTaskbar", "NoTrayItemsDisplay",
                                  "HideClock", "NoTrayContextMenu" })
        {
            Delete(RegistryHive.CurrentUser, ExplorerPol, v, dry, o, "清除任务栏策略 " + v);
            Delete(RegistryHive.LocalMachine, ExplorerPol, v, dry, o, "清除任务栏策略(机器) " + v);
        }
        Delete(RegistryHive.CurrentUser, ExplorerAdv, "TaskbarNoNotification", dry, o,
               "恢复任务栏通知区域");
        o.Steps.Add("提示：重启资源管理器（或注销）后任务栏恢复默认外观");
        return o;
    }

    private static Outcome CleanTemp(bool dry)
    {
        var o = new Outcome();
        var temp = Path.GetTempPath();
        var cutoff = DateTime.Now.AddHours(-24);

        long bytes = 0;
        int files = 0, dirs = 0, failed = 0;

        try
        {
            foreach (var f in Directory.EnumerateFiles(temp))
            {
                try
                {
                    var fi = new FileInfo(f);
                    if (fi.LastWriteTime > cutoff) continue;
                    bytes += fi.Length;
                    files++;
                    if (!dry) { try { fi.Delete(); } catch { failed++; } }
                }
                catch { }
            }
            foreach (var d in Directory.EnumerateDirectories(temp))
            {
                try
                {
                    var di = new DirectoryInfo(d);
                    if (di.LastWriteTime > cutoff) continue;
                    dirs++;
                    if (!dry) { try { di.Delete(true); } catch { failed++; } }
                }
                catch { }
            }
        }
        catch (Exception ex) { o.Errors.Add(ex.Message); }

        o.Steps.Add($"临时目录 {temp}");
        o.Steps.Add($"待清理：{files} 个文件 / {dirs} 个目录，合计 {bytes / 1024.0 / 1024.0:F1} MB"
                    + "（只处理 24 小时前的项）");
        if (!dry) o.Steps.Add($"已清理，{failed} 个项被占用跳过");
        return o;
    }
}
