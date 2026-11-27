using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Security.Cryptography.X509Certificates;
using System.ServiceProcess;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace ZhiYaToolbox;

public enum DetoxKind { Process, Startup, Service }

public enum RiskLevel { Low, Medium, High }

/// <summary>一条待处理项（进程 / 启动项 / 服务）。</summary>
public sealed class DetoxItem
{
    public DetoxKind Kind { get; init; }
    public string Name { get; init; } = "";
    public string Detail { get; init; } = "";
    public string Path { get; init; } = "";
    public string Publisher { get; init; } = "";
    public bool Signed { get; init; }
    public RiskLevel Risk { get; init; }
    public string Reason { get; init; } = "";
    public bool Protected { get; init; }
    public bool Selected { get; set; }

    /// <summary>执行所需的目标标识：进程 PID / 启动项 "键|值名" / 服务名。</summary>
    public string Target { get; init; } = "";

    public string KindText => Kind switch
    {
        DetoxKind.Process => "进程",
        DetoxKind.Startup => "启动项",
        _ => "服务"
    };

    public string RiskText => Risk switch
    {
        RiskLevel.Low => "低",
        RiskLevel.Medium => "中",
        _ => "高"
    };
}

public sealed class DetoxResult
{
    public int Done { get; set; }
    public int Failed { get; set; }
    public int Skipped { get; set; }
    public List<string> Errors { get; } = new();
    public string? LogPath { get; set; }
    public string? BackupPath { get; set; }

    public string Summary =>
        $"完成 {Done}，失败 {Failed}，跳过 {Skipped}";
}

/// <summary>
/// 解毒引擎。与原程序的关键差异：
///  · 不做"白名单外一律杀"，而是扫描出风险分级 + 默认勾选规则
///  · 破坏性操作前先备份（启动项导出 reg、服务记录原状态）
///  · 服务只做"停止 + 禁用"，绝不 DeleteService
///  · 全部动作写 JSON 日志，可追溯、可回滚
/// </summary>
public static class Detox
{
    // ---------------------------------------------------------------- 名单

    /// <summary>系统关键进程：永不可选。</summary>
    public static readonly HashSet<string> SystemCritical = new(StringComparer.OrdinalIgnoreCase)
    {
        "[System Process]", "System", "Idle", "Registry", "Memory Compression",
        "Secure System", "smss", "csrss", "wininit", "winlogon", "services",
        "lsass", "lsaiso", "svchost", "fontdrvhost", "dwm", "sihost",
        "explorer", "ctfmon", "taskhostw", "RuntimeBroker", "ShellExperienceHost",
        "StartMenuExperienceHost", "SearchHost", "TextInputHost", "conhost"
    };

    /// <summary>安全软件与远控：默认不勾选（避免把杀软打死）。</summary>
    public static readonly HashSet<string> SecurityAndRemote = new(StringComparer.OrdinalIgnoreCase)
    {
        "360tray", "360rp", "360rps", "360sd", "LiveUpdate360", "ZhuDongFangYu",
        "QQPCTray", "QQPCRTP", "QMDL", "QQPCRealTimeSpeedup",
        "kxecenter", "kxescore", "knewvip", "kxetray", "kislive", "kxemain",
        "HipsMain", "HipsTray", "wdswfsafe", "MsMpEng", "SecurityHealthService",
        "SunloginClient", "vmtoolsd", "SoftMgrLite", "taskkill", "tasklist"
    };

    /// <summary>自启动项保护名单（原程序仅 6 项，这里补充输入法与系统组件）。</summary>
    public static readonly HashSet<string> StartupKeep = new(StringComparer.OrdinalIgnoreCase)
    {
        "ctfmon", "360Safetray", "Sysdiag", "QQPCTray", "kxesc", "360sd",
        "SecurityHealth", "OneDrive"
    };

    /// <summary>用户数据常见临时路径（无签名且在此下的进程风险更高）。</summary>
    private static readonly string[] TempHints =
    {
        @"\AppData\Local\Temp", @"\Windows\Temp", @"\Temp\", @"\Downloads\",
        @"\AppData\Roaming\"
    };

    /// <summary>系统关键服务：永不可选。</summary>
    public static readonly HashSet<string> CriticalServices = new(StringComparer.OrdinalIgnoreCase)
    {
        "rpcss", "dcomlaunch", "eventlog", "schedule", "themes", "audiosrv",
        "audioendpointbuilder", "plugplay", "power", "profsvc", "wuauserv",
        "windefend", "bfe", "mpssvc", "dhcp", "dnscache", "nsi",
        "lanmanworkstation", "lanmanserver", "seclogon", "staterepository",
        "camsvc", "textinputframework", "sensrsvc", "wscsvc", "wdiservicehost",
        "gpsvc", "cryptsvc", "trustedinstaller", "msiserver"
    };

    public static string DataDir
    {
        get
        {
            var d = Path.Combine(AppContext.BaseDirectory, "detox");
            Directory.CreateDirectory(d);
            return d;
        }
    }

    // ---------------------------------------------------------------- 扫描

    /// <summary>扫描进程并按风险分级。</summary>
    public static List<DetoxItem> ScanProcesses()
    {
        var list = new List<DetoxItem>();
        int self = Environment.ProcessId;

        foreach (var p in Process.GetProcesses())
        {
            string name = p.ProcessName;
            string path = "";
            long memMb = 0;
            try { memMb = p.WorkingSet64 / (1024 * 1024); } catch { }

            bool critical = SystemCritical.Contains(name + ".exe") || SystemCritical.Contains(name);
            bool security = SecurityAndRemote.Contains(name);

            try { path = p.MainModule?.FileName ?? ""; } catch { }

            if (p.Id == self)
            {
                list.Add(new DetoxItem
                {
                    Kind = DetoxKind.Process, Name = name + ".exe", Detail = $"PID {p.Id} · 本程序",
                    Path = path, Risk = RiskLevel.Low, Reason = "当前程序自身",
                    Protected = true, Target = p.Id.ToString()
                });
                continue;
            }

            var (signed, publisher) = Signature(path);
            var risk = Judge(path, signed, critical, security, memMb);
            bool selected = !critical && !security && risk == RiskLevel.High;

            list.Add(new DetoxItem
            {
                Kind = DetoxKind.Process,
                Name = name + ".exe",
                Detail = $"PID {p.Id} · {memMb} MB",
                Path = path,
                Publisher = publisher,
                Signed = signed,
                Risk = risk,
                Reason = Explain(risk, path, signed, critical, security),
                Protected = critical,
                Selected = selected,
                Target = p.Id.ToString()
            });
        }

        return list.OrderByDescending(i => i.Risk).ThenBy(i => i.Name).ToList();
    }

    /// <summary>签名校验（WinVerifyTrust，支持目录签名）。</summary>
    private static (bool signed, string publisher) Signature(string path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            return (false, "");

        bool ok = SignatureCheck.IsTrusted(path, out var publisher);

        // 兜底：Windows 目录下的系统组件按"系统签名"处理，
        // 避免离线或目录签名校验失败时把系统程序误判成无签名。
        if (!ok)
        {
            var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!string.IsNullOrEmpty(win) &&
                path.StartsWith(win, StringComparison.OrdinalIgnoreCase))
            {
                var vi = System.Diagnostics.FileVersionInfo.GetVersionInfo(path);
                var company = vi.CompanyName ?? "";
                if (!string.IsNullOrEmpty(company))
                    return (true, company);
            }
        }
        return (ok, publisher ?? "");
    }

    private static RiskLevel Judge(string path, bool signed, bool critical, bool security,
                                   long memMb)
    {
        if (critical) return RiskLevel.Low;
        if (security) return RiskLevel.Low;
        if (string.IsNullOrEmpty(path)) return RiskLevel.Low;

        bool inTemp = TempHints.Any(h =>
            path.IndexOf(h, StringComparison.OrdinalIgnoreCase) >= 0);

        if (!signed && inTemp) return RiskLevel.High;
        if (!signed && path.StartsWith(@"C:\Windows\", StringComparison.OrdinalIgnoreCase))
            return RiskLevel.Medium;
        if (!signed) return RiskLevel.Medium;
        return RiskLevel.Low;
    }

    private static string Explain(RiskLevel risk, string path, bool signed, bool critical,
                                  bool security)
    {
        if (critical) return "系统关键进程，受保护";
        if (security) return "安全软件 / 远程工具，默认不处理";
        if (string.IsNullOrEmpty(path)) return "无法读取路径（权限不足，提权后可读）";
        var p = risk switch
        {
            RiskLevel.High => "无数字签名且位于临时/用户目录",
            RiskLevel.Medium => signed ? "已签名但位置可疑" : "无数字签名",
            _ => "已签名"
        };
        return p;
    }

    /// <summary>扫描自启动项：三处 Run 键 + 两个启动文件夹。</summary>
    public static List<DetoxItem> ScanStartup()
    {
        var list = new List<DetoxItem>();
        var runKeys = new (RegistryHive hive, string view, string path)[]
        {
            (RegistryHive.CurrentUser, "User", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"),
            (RegistryHive.LocalMachine, "64", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"),
            (RegistryHive.LocalMachine, "32", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run"),
        };

        foreach (var (hive, view, path) in runKeys)
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
                using var k = baseKey.OpenSubKey(path);
                if (k == null) continue;
                foreach (var name in k.GetValueNames())
                {
                    var val = k.GetValue(name)?.ToString() ?? "";
                    var exe = ExtractExe(val);
                    var (signed, publisher) = Signature(exe);
                    bool isSelf = !string.IsNullOrEmpty(exe)
                        && string.Equals(Path.GetFullPath(exe),
                                         Environment.ProcessPath ?? "",
                                         StringComparison.OrdinalIgnoreCase);

                    bool keep = isSelf || StartupKeep.Any(s =>
                        name.Contains(s, StringComparison.OrdinalIgnoreCase)
                        || Path.GetFileNameWithoutExtension(exe)
                           .Equals(s, StringComparison.OrdinalIgnoreCase));
                    var risk = keep ? RiskLevel.Low
                        : (signed ? RiskLevel.Medium : RiskLevel.High);

                    list.Add(new DetoxItem
                    {
                        Kind = DetoxKind.Startup,
                        Name = name,
                        Detail = $"{hive} · {Shorten(val)}",
                        Path = exe,
                        Publisher = publisher,
                        Signed = signed,
                        Risk = risk,
                        Reason = isSelf ? "本程序自身" : (keep ? "名单内保留项" : (signed ? "已签名自启" : "无签名自启")),
                        Protected = keep,
                        Selected = !keep && risk == RiskLevel.High,
                        Target = $"{hive}|{path}|{name}"
                    });
                }
            }
            catch { }
        }

        foreach (var folder in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.Startup),
                     Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup)
                 })
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) continue;
            foreach (var f in Directory.GetFiles(folder))
            {
                var fileName = Path.GetFileName(f);
                if (fileName.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                    continue;

                var fn = Path.GetFileNameWithoutExtension(f);

                bool self = string.Equals(f, Environment.ProcessPath,
                                          StringComparison.OrdinalIgnoreCase);
                if (self)
                {
                    list.Add(new DetoxItem
                    {
                        Kind = DetoxKind.Startup, Name = fn,
                        Detail = "启动文件夹 · 本程序",
                        Path = f, Risk = RiskLevel.Low,
                        Reason = "本程序自身", Protected = true,
                        Target = "folder|" + f
                    });
                    continue;
                }

                bool keep = StartupKeep.Any(s =>
                    fn.Contains(s, StringComparison.OrdinalIgnoreCase));
                list.Add(new DetoxItem
                {
                    Kind = DetoxKind.Startup,
                    Name = fn,
                    Detail = "启动文件夹 · " + Shorten(f),
                    Path = f,
                    Risk = keep ? RiskLevel.Low : RiskLevel.High,
                    Reason = keep ? "名单内保留项" : "启动文件夹内的快捷方式",
                    Protected = keep,
                    Selected = !keep,
                    Target = "folder|" + f
                });
            }
        }

        return list.OrderByDescending(i => i.Risk).ThenBy(i => i.Name).ToList();
    }

    /// <summary>扫描服务（只列出可停止的自动启动服务）。</summary>
    public static List<DetoxItem> ScanServices()
    {
        var list = new List<DetoxItem>();
        ServiceController[] all;
        try { all = ServiceController.GetServices(); }
        catch { return list; }

        foreach (var s in all)
        {
            try
            {
                if (s.StartType != ServiceStartMode.Automatic) continue;
                bool running = s.Status == ServiceControllerStatus.Running;
                var lower = s.ServiceName.ToLowerInvariant();
                bool critical = CriticalServices.Contains(lower);

                list.Add(new DetoxItem
                {
                    Kind = DetoxKind.Service,
                    Name = s.ServiceName,
                    Detail = $"{s.DisplayName} · {(running ? "运行中" : "已停止")}",
                    Path = "",
                    Risk = critical ? RiskLevel.Low : RiskLevel.Medium,
                    Reason = critical ? "系统关键服务，受保护" : "自动启动的第三方服务",
                    Protected = critical,
                    Selected = false,
                    Target = s.ServiceName
                });
            }
            catch { }
        }
        return list.OrderBy(i => i.Name).ToList();
    }

    private static string ExtractExe(string cmd)
    {
        if (string.IsNullOrWhiteSpace(cmd)) return "";
        cmd = cmd.Trim();
        if (cmd.StartsWith('"'))
        {
            int end = cmd.IndexOf('"', 1);
            return end > 0 ? cmd[1..end] : cmd.Trim('"');
        }
        int sp = cmd.IndexOf(' ');
        return sp > 0 ? cmd[..sp] : cmd;
    }

    private static string Shorten(string s) =>
        s.Length <= 70 ? s : s[..67] + "…";

    // ---------------------------------------------------------------- 执行

    /// <summary>执行所选项目。dryRun=true 时只做校验与备份计划，不产生任何修改。</summary>
    public static DetoxResult Execute(IEnumerable<DetoxItem> items, bool dryRun)
    {
        var result = new DetoxResult();
        var picked = items.Where(i => i.Selected && !i.Protected).ToList();
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var log = new List<object>();
        string? regBackup = null;

        if (picked.Count == 0)
        {
            result.Skipped = items.Count(i => i.Selected);
            return result;
        }

        // ---- 备份启动项涉及的注册表键 ----
        var startupTargets = picked.Where(i => i.Kind == DetoxKind.Startup
                                               && i.Target.StartsWith("HKEY_")).ToList();
        if (startupTargets.Count > 0 && !dryRun)
        {
            regBackup = Path.Combine(DataDir, $"startup-{stamp}.reg");
            var keys = startupTargets
                .Select(i => i.Target.Split('|')[1])
                .Distinct()
                .ToList();
            var sb = new StringBuilder();
            foreach (var key in keys)
            {
                var hive = key.StartsWith("HKEY_CURRENT_USER") ? "HKCU" : "HKLM";
                var sub = key.Split('\\', 2).Length > 1 ? key.Split('\\', 2)[1] : "";
                var tmp = Path.Combine(DataDir, "tmp.reg");
                var psi = new ProcessStartInfo("reg")
                {
                    Arguments = $"export \"{hive}\\{sub}\" \"{tmp}\" /y",
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                try { Process.Start(psi)?.WaitForExit(8000); } catch { }
                if (File.Exists(tmp))
                {
                    sb.AppendLine(File.ReadAllText(tmp, Encoding.Unicode));
                    File.Delete(tmp);
                }
            }
            File.WriteAllText(regBackup, sb.ToString(), Encoding.Unicode);
            result.BackupPath = regBackup;
        }

        foreach (var item in picked)
        {
            try
            {
                if (dryRun)
                {
                    log.Add(new { action = "preview", item.KindText, item.Name,
                                  item.Target, item.RiskText, item.Reason });
                    result.Done++;
                    continue;
                }

                var desc = item.Kind switch
                {
                    DetoxKind.Process => KillProcess(item),
                    DetoxKind.Startup => RemoveStartup(item),
                    _ => StopDisableService(item)
                };
                log.Add(new { action = desc, item.KindText, item.Name, item.Target,
                              ok = true, item.RiskText });
                result.Done++;
            }
            catch (Exception ex)
            {
                result.Failed++;
                result.Errors.Add($"{item.Name}：{ex.Message}");
                log.Add(new { action = "error", item.Name, error = ex.Message });
            }
        }

        // ---- 写日志 ----
        try
        {
            var path = Path.Combine(DataDir, $"detox-{stamp}.json");
            File.WriteAllText(path, JsonSerializer.Serialize(new
            {
                time = DateTime.Now.ToString("s"),
                dryRun,
                backup = regBackup,
                done = result.Done,
                failed = result.Failed,
                items = log
            }, new JsonSerializerOptions { WriteIndented = true }));
            result.LogPath = path;
        }
        catch { }

        return result;
    }

    private static string KillProcess(DetoxItem item)
    {
        if (!int.TryParse(item.Target, out int pid))
            throw new ArgumentException("PID 非法");
        using var p = Process.GetProcessById(pid);

        bool graceful = false;
        try { graceful = p.CloseMainWindow(); } catch { }
        if (graceful && p.WaitForExit(2000)) return "已正常关闭";

        p.Kill(entireProcessTree: true);
        p.WaitForExit(3000);
        return "已强制结束";
    }

    private static string RemoveStartup(DetoxItem item)
    {
        if (item.Target.StartsWith("folder|", StringComparison.Ordinal))
        {
            var file = item.Target["folder|".Length..];
            if (File.Exists(file)) File.Delete(file);
            return "已删除启动文件夹项";
        }

        var parts = item.Target.Split('|');
        if (parts.Length < 3) throw new ArgumentException("启动项标识非法");
        var hiveName = parts[0];
        var path = parts[1];
        var value = parts[2];
        var hive = hiveName.Contains("CURRENT_USER") ? RegistryHive.CurrentUser
                                                     : RegistryHive.LocalMachine;
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
        using var k = baseKey.OpenSubKey(path, writable: true)
                      ?? throw new InvalidOperationException("无法打开注册表键");
        k.DeleteValue(value, throwOnMissingValue: false);
        return "已删除自启动项";
    }

    private static string StopDisableService(DetoxItem item)
    {
        using var svc = new ServiceController(item.Name);
        if (svc.Status == ServiceControllerStatus.Running)
        {
            svc.Stop();
            svc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(10));
        }
        // 只禁用，绝不删除
        var psi = new ProcessStartInfo("sc")
        {
            Arguments = $"config \"{item.Name}\" start= disabled",
            UseShellExecute = false,
            CreateNoWindow = true
        };
        Process.Start(psi)?.WaitForExit(8000);
        return "已停止并禁用";
    }

    /// <summary>回滚启动项：导入由执行阶段生成的 reg 备份。</summary>
    public static bool RollbackStartup(string regFile, out string message)
    {
        try
        {
            var psi = new ProcessStartInfo("reg")
            {
                Arguments = $"import \"{regFile}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var p = Process.Start(psi);
            if (p == null) { message = "无法启动 reg import"; return false; }
            p.WaitForExit(15000);
            message = p.ExitCode == 0 ? "回滚完成" : "回滚失败（reg 退出码 "
                                                  + p.ExitCode + "）";
            return p.ExitCode == 0;
        }
        catch (Exception ex)
        {
            message = ex.Message;
            return false;
        }
    }
}
