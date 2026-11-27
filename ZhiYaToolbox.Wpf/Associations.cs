using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace ZhiYaToolbox;

/// <summary>
/// 文件关联修复。按 Windows 关联模型的规范语义实现（不依赖原程序的实现细节）：
///
///   HKCR\.ext                    (默认值) = ProgId
///   HKCR\ProgId\shell\open\command (默认值) = 打开命令
///   特殊项：lnkfile 需要 IsShortcut / NeverShowExt
///
/// 同时清理会导致"改了没用"的用户级覆盖：
///   HKCU\Software\Classes\.ext              （用户级覆盖，优先级高于机器级）
///   HKCU\...\Explorer\FileExts\.ext\UserChoice （Win10+ 的默认应用锁定）
///   HKCU\...\Explorer\FileExts\.ext\OpenWithProgids
/// </summary>
public static class Associations
{
    /// <summary>
    /// 一条关联的规范定义。
    ///
    /// OpenName / Open2Name 对应 shell 菜单动作的显示名：
    ///   Shell\Open     的默认值 = 菜单项文字（原程序在解毒时补建为空串）
    ///   Shell\Open2    的默认值 = 第二项文字（VBS 病毒常篡改，含 & 快捷键符）
    ///
    /// vbs 的 ProgId 必须写成全小写 "vbsfile"：原程序「一键解毒」实测写入的
    /// 就是这个精确形式，某些病毒检测工具会比对字符串大小写。
    /// </summary>
    public sealed record Entry(
        string Ext,
        string ProgId,
        string Command,
        string FriendlyName,
        string[]? SpecialValues = null,
        string? OpenName = null,
        string? Open2Name = null);

    /// <summary>规范关联表（8 类 + 常见补充）。</summary>
    public static readonly IReadOnlyList<Entry> Table = new List<Entry>
    {
        new(".bat", "batfile", "\"%1\" %*", "Windows 批处理文件"),
        new(".cmd", "cmdfile", "\"%1\" %*", "Windows 命令脚本"),
        new(".com", "comfile", "\"%1\" %*", "MS-DOS 应用程序"),
        new(".exe", "exefile", "\"%1\" %*", "应用程序"),
        new(".reg", "regfile", "regedit.exe \"%1\"", "注册表项"),

        // vbs 的 ProgId 全小写；补建 Shell\Open 与 Shell\Open2 的显示名。
        // 实测原程序「一键解毒」写入的正是这三个值。
        // 命令用全路径 + %SystemRoot%，不带全路径是劫持的典型特征，会被安全软件报警。
        new(".vbs", "vbsfile",
            "\"%SystemRoot%\\System32\\WScript.exe\" \"%1\" %*",
            "VBScript 脚本文件",
            null, OpenName: "", Open2Name: "Open with"),

        new(".lnk", "lnkfile", "", "快捷方式",
            new[] { "IsShortcut", "NeverShowExt" }),
        new(".txt", "txtfile", "%SystemRoot%\\system32\\NOTEPAD.EXE %1",
            "文本文档"),
    };


    public static Entry? Find(string extOrProgId)
    {
        var key = extOrProgId.StartsWith('.') ? extOrProgId : "." + extOrProgId;
        foreach (var e in Table)
            if (string.Equals(e.Ext, key, StringComparison.OrdinalIgnoreCase))
                return e;
        return null;
    }

    public sealed record Result(List<string> Actions, List<string> Errors)
    {
        public bool Ok => Errors.Count == 0;
    }

    /// <summary>修复一个扩展名的关联。dryRun 只列出将要做的操作。</summary>
    public static Result Repair(Entry e, bool dryRun)
    {
        var actions = new List<string>();
        var errors = new List<string>();

        void Act(string desc, Action a)
        {
            actions.Add(desc);
            if (dryRun) return;
            try { a(); }
            catch (Exception ex) { errors.Add($"{desc}：{ex.Message}"); }
        }

        // ---- 1) 清理用户级覆盖（这是"改了没效果"的头号原因）----
        Act($"删除用户级覆盖 HKCU\\Software\\Classes\\{e.Ext}", () =>
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\" + e.Ext,
                                                  throwOnMissingSubKey: false));

        Act($"删除默认应用锁定 FileExts\\{e.Ext}\\UserChoice", () =>
        {
            if (!KillUserChoice(e.Ext))
                throw new InvalidOperationException(
                    "UserChoice 受系统保护，需在「设置 > 默认应用」中手动更改");
        });

        Act($"清理 OpenWithProgids\\{e.Ext}", () =>
            Registry.CurrentUser.DeleteSubKeyTree(
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\"
                + e.Ext + @"\OpenWithProgids", throwOnMissingSubKey: false));

        // ---- 2) 用户级写入（无需管理员，优先级最高）----
        Act($"写 HKCU\\Software\\Classes\\{e.Ext} = {e.ProgId}", () =>
        {
            using var ext = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + e.Ext);
            ext?.SetValue(null, e.ProgId, RegistryValueKind.String);
        });

        Act($"写 HKCU\\Software\\Classes\\{e.ProgId}\\shell\\open\\command", () =>
        {
            using var c = Registry.CurrentUser.CreateSubKey(
                $@"Software\Classes\{e.ProgId}\shell\open\command");
            if (c != null && e.Command.Length > 0)
                c.SetValue(null, e.Command,
                    e.Command.IndexOf('%') >= 0
                        ? RegistryValueKind.ExpandString
                        : RegistryValueKind.String);
        });

        if (e.SpecialValues != null)
        {
            foreach (var name in e.SpecialValues)
                Act($"写 HKCU\\Software\\Classes\\{e.ProgId}\\{name}", () =>
                {
                    using var k = Registry.CurrentUser.CreateSubKey(
                        $@"Software\\Classes\\{e.ProgId}");
                    k?.SetValue(name, "", RegistryValueKind.String);
                });
        }

        // ---- 2b) shell 菜单动作显示名（VBS 病毒重点篡改处）----
        // 病毒会创建 Open2 动作并故意在显示名里塞 &（菜单快捷键符），
        // 导致"打开方式"菜单显示错乱。原程序解毒时会把它们改回正常文字。
        // 必须显式写 HKLM（机器级），不能用 HKCR —— HKCR 是合并视图，
        // 当 HKCU 已有同名键时会解析到 HKCU，导致机器级那条病毒值永远修不掉。
        if (e.OpenName != null)
        {
            Act($"写 HKLM\\SOFTWARE\\Classes\\{e.ProgId}\\shell\\open 显示名 = \"{e.OpenName}\"", () =>
            {
                using var k = Registry.LocalMachine.CreateSubKey(
                    $@"SOFTWARE\Classes\{e.ProgId}\shell\open");
                k?.SetValue(null, e.OpenName, RegistryValueKind.String);
            });
            Act($"写 HKCU\\Software\\Classes\\{e.ProgId}\\shell\\open 显示名", () =>
            {
                using var k = Registry.CurrentUser.CreateSubKey(
                    $@"Software\Classes\{e.ProgId}\shell\open");
                k?.SetValue(null, e.OpenName, RegistryValueKind.String);
            });
        }

        if (e.Open2Name != null)
        {
            Act($"写 HKLM\\SOFTWARE\\Classes\\{e.ProgId}\\shell\\Open2 显示名 = \"{e.Open2Name}\"", () =>
            {
                using var k = Registry.LocalMachine.CreateSubKey(
                    $@"SOFTWARE\Classes\{e.ProgId}\shell\Open2");
                k?.SetValue(null, e.Open2Name, RegistryValueKind.String);
            });
            Act($"写 HKCU\\Software\\Classes\\{e.ProgId}\\shell\\Open2 显示名", () =>
            {
                using var k = Registry.CurrentUser.CreateSubKey(
                    $@"Software\Classes\{e.ProgId}\shell\Open2");
                k?.SetValue(null, e.Open2Name, RegistryValueKind.String);
            });
        }

        // ---- 3) 机器级写入（需要管理员；失败只记录，不影响用户级）----
        // 显式用 HKLM，不用 HKCR：原程序「一键解毒」改的就是 HKLM 那一份，
        // 而且只有修好 HKLM，HKCU 被清掉后病毒值才不会复活。
        Act($"写 HKLM\\SOFTWARE\\Classes\\{e.Ext} = {e.ProgId}", () =>
        {
            using var ext = Registry.LocalMachine.CreateSubKey(
                @"SOFTWARE\Classes\" + e.Ext);
            ext?.SetValue(null, e.ProgId, RegistryValueKind.String);
        });

        if (e.Command.Length > 0)
            Act($"写 HKLM\\SOFTWARE\\Classes\\{e.ProgId}\\shell\\open\\command", () =>
            {
                using var c = Registry.LocalMachine.CreateSubKey(
                    $@"SOFTWARE\Classes\{e.ProgId}\shell\open\command");
                // 含 %SystemRoot% 这类变量的必须用 ExpandString，否则不会展开
                c?.SetValue(null, e.Command,
                    e.Command.IndexOf('%') >= 0
                        ? RegistryValueKind.ExpandString
                        : RegistryValueKind.String);
            });

        Act($"写 HKLM\\SOFTWARE\\Classes\\{e.ProgId} 友好名", () =>
        {
            using var k = Registry.LocalMachine.CreateSubKey(
                @"SOFTWARE\Classes\" + e.ProgId);
            k?.SetValue(null, e.FriendlyName, RegistryValueKind.String);
        });

        // ---- 4) 解除组策略对关联的封锁 ----
        // 组策略值可能受保护，失败不算错误
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer",
                writable: true);
            if (k?.GetValue("NoFileAssociate") != null)
            {
                actions.Add("清除 Policies\\Explorer\\NoFileAssociate");
                if (!dryRun) k.DeleteValue("NoFileAssociate", false);
            }
        }
        catch { /* 受保护，忽略 */ }

        return new Result(actions, errors);
    }

    /// <summary>批量修复的结果：分别记录"修了什么"和"本来就正常"的项。</summary>
    public sealed record BulkResult(
        List<string> Actions,
        List<string> Errors,
        List<string> Repaired,
        List<string> AlreadyOk,
        List<string> VerifyLog)
    {
        public bool Ok => Errors.Count == 0;
    }

    /// <summary>
    /// 读取一个扩展名当前"生效"的 ProgId。
    /// 优先级：HKCU\Software\Classes &gt; HKLM\SOFTWARE\Classes &gt; UserChoice。
    /// </summary>
    public static string? EffectiveProgId(string ext, out string? userVal,
                                          out string? machineVal)
    {
        userVal = machineVal = null;
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + ext);
            userVal = k?.GetValue(null) as string;
        }
        catch { }
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Classes\" + ext);
            machineVal = k?.GetValue(null) as string;
        }
        catch { }
        return userVal ?? machineVal;
    }

    /// <summary>
    /// 检测并修复所有登记的文件关联（原程序「一键解毒」的核心动作之一）。
    ///
    /// 只修"确实不一致"的项：用户级和机器级都要等于规范 ProgId 才算正常。
    /// 这样在干净系统上点一次不会产生任何写入，符合原程序"检测+修复"的行为
    /// （我们实测干净系统上点一键解毒，只有本来就坏的 .vbs 被改动）。
    /// </summary>
    public static BulkResult RepairAll(bool dryRun, IEnumerable<string>? onlyExts = null)
    {
        var actions = new List<string>();
        var errors = new List<string>();
        var repaired = new List<string>();
        var okList = new List<string>();
        var verify = new List<string>();

        var wanted = onlyExts == null
            ? null
            : new HashSet<string>(onlyExts.Select(x =>
                x.StartsWith('.') ? x : "." + x), StringComparer.OrdinalIgnoreCase);

        foreach (var e in Table)
        {
            if (wanted != null && !wanted.Contains(e.Ext)) continue;

            var eff = EffectiveProgId(e.Ext, out var userVal, out var machineVal);

            // 关键：HKCU 里"没有"这个键是正常的（表示沿用机器级默认）。
            // 只有"存在且不等于规范 ProgId"才算被篡改。否则在干净系统上
            // 点一次就会无谓地写 8 个 HKCU 键，跟原程序"检测+修复"的行为不符。
            bool userOk = userVal == null
                          || string.Equals(userVal, e.ProgId, StringComparison.OrdinalIgnoreCase);
            bool machineOk = string.Equals(machineVal, e.ProgId,
                                           StringComparison.OrdinalIgnoreCase);
            bool nameOk = e.Open2Name == null || CheckOpen2Name(e);

            if (userOk && machineOk && nameOk)
            {
                okList.Add(e.Ext);
                continue;
            }

            repaired.Add(e.Ext);
            var r = Repair(e, dryRun);
            var why = new List<string>();
            if (!userOk) why.Add($"用户级={userVal}");
            if (!machineOk) why.Add($"机器级={machineVal ?? "（无）"}");
            if (!nameOk) why.Add("Open2 显示名异常");
            actions.Add($"[{e.Ext}] {string.Join(" ", why)}"
                        + $" → {(dryRun ? "将修复" : "已修复")} {r.Actions.Count} 项");
            actions.AddRange(r.Actions.Select(a => "    " + a));
            errors.AddRange(r.Errors.Select(x => $"[{e.Ext}] {x}"));

            if (!dryRun) verify.AddRange(Verify(e));
        }

        if (repaired.Count == 0 && errors.Count == 0)
            actions.Add("所有登记的文件关联均正确，无需修复。");

        return new BulkResult(actions, errors, repaired, okList, verify);
    }

    /// <summary>
    /// Open2 显示名是否正常。
    ///
    /// 判定标准不是"完全等于规范值"，而是"有没有病毒特征"：
    /// VBS 病毒会在显示名里塞 & （菜单快捷键修饰符），把菜单文字拆成
    /// "Open " 和 "with" 两段加速键，导致"打开方式"显示错乱。
    /// 所以：
    ///   * 键不存在        → 不正常（病毒常直接删除该项）
    ///   * 值为空          → 不正常
    ///   * 含 & 或 &amp;    → 不正常（被篡改）
    ///   * 其它任何文字     → 正常（包括 Windows 自带的
    ///                       "Open with Command Prompt"、"Mer&amp;ge" 之类，
    ///                       不去覆盖成我们表里的文字）
    /// </summary>
    private static bool CheckOpen2Name(Entry e)
    {
        if (e.Open2Name == null) return true;
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(
                $@"SOFTWARE\Classes\{e.ProgId}\shell\Open2");
            if (k == null) return false;
            var v = k.GetValue(null) as string;
            if (string.IsNullOrWhiteSpace(v)) return false;
            return v!.IndexOf('&') < 0;
        }
        catch { return false; }
    }

    /// <summary>
    /// 删除受保护的 UserChoice 键：直接删除会被 ACL 拒绝，先夺取所有权再删，
    /// 仍失败时用 PowerShell 兜底。
    /// </summary>
    private static bool KillUserChoice(string ext)
    {
        string path = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\"
                      + ext + @"\UserChoice";

        try
        {
            using var probe = Registry.CurrentUser.OpenSubKey(path);
            if (probe == null) return true;          // 不存在即视为成功
        }
        catch { }

        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
            using var after = Registry.CurrentUser.OpenSubKey(path);
            if (after == null) return true;
        }
        catch { }

        // 夺取所有权 + 放宽删除权限，再删
        string ps =
            "try{$k=[Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('" + path + "'," +
            "'ReadWriteSubTree','TakeOwnership');" +
            "if($k){$acl=$k.GetAccessControl();" +
            "$acl.SetOwner([System.Security.Principal.NTAccount]$env:USERNAME);" +
            "$k.SetAccessControl($acl);$k.Close()}}catch{};" +
            "try{[Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree('" + path + "',$false)}catch{};" +
            "if([Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('" + path + "')){'FAIL'}else{'OK'}";

        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "powershell",
                Arguments = "-NoProfile -ExecutionPolicy Bypass -Command \"" + ps + "\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };
            using var p = System.Diagnostics.Process.Start(psi);
            if (p != null)
            {
                string outp = p.StandardOutput.ReadToEnd();
                p.WaitForExit(8000);
                if (outp.Contains("OK", StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        catch { }
        return false;
    }

    /// <summary>校验：报告当前生效的关联来源与命令。</summary>
    public static List<string> Verify(Entry e)
    {
        var lines = new List<string>();

        string? userExt = null, machineExt = null;
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + e.Ext);
            userExt = k?.GetValue(null) as string;
        }
        catch { }
        // 显式读 HKLM 的原始值：HKCR 是合并视图，HKCU 存在时就看不到机器级那份，
        // 而机器级正是原程序「一键解毒」修改的位置，必须单独汇报。
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Classes\" + e.Ext);
            machineExt = k?.GetValue(null) as string;
        }
        catch { }
        string? hkcrExt = null;
        try
        {
            using var k = Registry.ClassesRoot.OpenSubKey(e.Ext);
            hkcrExt = k?.GetValue(null) as string;
        }
        catch { }

        lines.Add($"HKCU\\Software\\Classes\\{e.Ext} = {userExt ?? "（无）"}");
        lines.Add($"HKLM\\SOFTWARE\\Classes\\{e.Ext} = {machineExt ?? "（无）"}");
        lines.Add($"HKCR\\{e.Ext}（合并生效值）= {hkcrExt ?? "（无）"}");

        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(
                $@"Software\Classes\{e.ProgId}\shell\open\command");
            lines.Add($"用户级命令 = {(k?.GetValue(null) as string) ?? "（无）"}");
        }
        catch { }
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(
                $@"SOFTWARE\Classes\{e.ProgId}\shell\open\command");
            lines.Add($"机器级命令 = {(k?.GetValue(null) as string) ?? "（无）"}");
        }
        catch { }

        // shell 菜单动作显示名（VBS 病毒篡改点）
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(
                $@"SOFTWARE\Classes\{e.ProgId}\shell\Open2");
            if (k != null)
                lines.Add($"机器级 Open2 显示名 = {k.GetValue(null) as string ?? "（无）"}");
        }
        catch { }
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(
                $@"SOFTWARE\Classes\{e.ProgId}\shell\Open");
            if (k != null)
                lines.Add($"机器级 Open 显示名 = {(k.GetValue(null) as string) ?? "（空）"}");
        }
        catch { }

        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\"
                + e.Ext + @"\UserChoice");
            lines.Add(k == null
                ? "UserChoice = （无，未锁定）"
                : "UserChoice = " + (k.GetValue("ProgId") as string ?? "（存在）"));
        }
        catch { }

        var eff = userExt ?? machineExt;
        lines.Add(eff == e.ProgId
            ? $"结论：生效 ProgId = {eff}（正确）"
            : $"结论：生效 ProgId = {eff ?? "（无）"}（应为 {e.ProgId}）");
        // 机器级单独判定：这是病毒常驻的位置
        lines.Add(machineExt == e.ProgId
            ? $"机器级：{e.ProgId}（正确）"
            : $"机器级：{machineExt ?? "（无）"}（应为 {e.ProgId}）");
        return lines;
    }

    /// <summary>
    /// 自检：故意破坏用户级**和机器级**关联，再修复，验证两侧都被修好。
    /// 只破坏用户级的话，会漏掉"HKLM 里的病毒值没被修"这种情况。
    /// </summary>
    public static List<string> SelfTest(Entry e, bool dryRun)
    {
        var log = new List<string>();
        log.Add("== 1) 制造故障：用户级与机器级都指向错误的 ProgId ==");
        if (!dryRun)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + e.Ext))
                k?.SetValue(null, e.ProgId + "_BROKEN", RegistryValueKind.String);
            try
            {
                using var km = Registry.LocalMachine.CreateSubKey(
                    @"SOFTWARE\Classes\" + e.Ext);
                km?.SetValue(null, e.ProgId + "_VIRUS", RegistryValueKind.String);
            }
            catch { /* 非管理员时无法破坏机器级，忽略 */ }
        }
        log.AddRange(Verify(e));

        log.Add("== 2) 修复 ==");
        var r = Repair(e, dryRun);
        log.AddRange(r.Actions);
        foreach (var err in r.Errors) log.Add("错误：" + err);

        log.Add("== 3) 修复后校验 ==");
        log.AddRange(Verify(e));
        return log;
    }
}
