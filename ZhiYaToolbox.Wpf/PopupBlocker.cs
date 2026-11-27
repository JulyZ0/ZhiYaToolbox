using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Threading;

namespace ZhiYaToolbox;

/// <summary>一条拦截规则。匹配项（进程 / 标题 / 类名）之间是「与」关系，留空的项不参与匹配。</summary>
public sealed class PopupRule
{
    public string ProcessName { get; set; } = "";
    public string TitlePattern { get; set; } = "";
    public string ClassName { get; set; } = "";
    public bool Enabled { get; set; } = true;
    /// <summary>hide = 隐藏窗口；close = 发送关闭消息。</summary>
    public string Action { get; set; } = "hide";
    public string Note { get; set; } = "";

    /// <summary>是否至少写了一个匹配条件。</summary>
    [JsonIgnore]
    public bool HasMatcher =>
        !string.IsNullOrWhiteSpace(ProcessName)
        || !string.IsNullOrWhiteSpace(TitlePattern)
        || !string.IsNullOrWhiteSpace(ClassName);

    [JsonIgnore]
    public string ActionText => Action == "close" ? "关闭" : "隐藏";

    [JsonIgnore]
    public string TargetText
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(ProcessName)) parts.Add("进程:" + ProcessName);
            if (!string.IsNullOrWhiteSpace(TitlePattern)) parts.Add("标题:" + TitlePattern);
            if (!string.IsNullOrWhiteSpace(ClassName)) parts.Add("类:" + ClassName);
            return parts.Count == 0 ? "（未设置条件）" : string.Join("  ", parts);
        }
    }

    /// <summary>单行描述（命令行与旧版列表使用）。</summary>
    [JsonIgnore]
    public string Display =>
        (Enabled ? "" : "[已停用] ") + TargetText
        + (string.IsNullOrWhiteSpace(Note) ? "" : "  （" + Note + "）");

    public PopupRule Clone() => new()
    {
        ProcessName = ProcessName,
        TitlePattern = TitlePattern,
        ClassName = ClassName,
        Enabled = Enabled,
        Action = Action,
        Note = Note
    };
}

public enum PopupScanStep { Match, Strong, Skipped }

/// <summary>一轮扫描里被判定（或跳过）的窗口，供「预演」面板显示。</summary>
/// <param name="Act">本窗口会被拦截（隐藏 / 关闭）。</param>
/// <param name="Skipped">因为受保护 / 系统外壳 / 无标题而被直接跳过。</param>
public sealed record PopupHit(IntPtr Hwnd, string Process, string Title, string ClassName,
                             string Action, string Reason, bool Act, bool Skipped);

/// <summary>
/// 弹窗拦截引擎。
///
/// 设计：定时枚举顶层窗口 → 跳过系统/自带/白名单进程 → 命中规则就隐藏或关闭。
/// 规则可手工编辑（JSON），也可用「拦截此窗口」把前台窗口一键加进来。
/// 强力模式额外按常见广告特征（标题关键词 + 对话框类名）扩大拦截范围。
/// 所有动作写日志；不结束进程、不删文件，隐藏随时可由用户还原。
/// </summary>
public static class PopupBlocker
{
    private const int SW_HIDE = 0;
    private const int WM_CLOSE = 0x0010;
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr hWnd, StringBuilder text, int max);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr hWnd, StringBuilder text, int max);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int cmd);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr w, IntPtr l);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int index);

    // ---------------------------------------------------------------- 存储

    public static string RulePath =>
        Path.Combine(AppContext.BaseDirectory, "popup", "rules.json");

    public static string LogDir => Detox.DataDir;

    public static string TodayLog =>
        Path.Combine(LogDir, $"popup-{DateTime.Now:yyyyMMdd}.log");

    private static List<PopupRule>? _rules;
    private static DispatcherTimer? _timer;
    private static readonly HashSet<IntPtr> Handled = new();
    private static readonly HashSet<string> HandledKeys = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Gate = new();

    /// <summary>本次运行已拦截次数。</summary>
    public static int BlockedToday { get; private set; }

    public static string LastEvent { get; private set; } = "";

    public static DateTime? StartedAt { get; private set; }

    public static List<PopupRule> Rules
    {
        get
        {
            if (_rules != null) return _rules;
            try
            {
                if (File.Exists(RulePath))
                {
                    _rules = JsonSerializer.Deserialize<List<PopupRule>>(
                        File.ReadAllText(RulePath, Encoding.UTF8),
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                }
            }
            catch { }
            _rules ??= Defaults();
            return _rules;
        }
    }

    /// <summary>内置示例规则：默认停用，作为编写参考。</summary>
    private static List<PopupRule> Defaults() => new()
    {
        new PopupRule
        {
            ProcessName = "", TitlePattern = "今日特价", ClassName = "",
            Enabled = false, Action = "hide", Note = "示例规则（默认停用）"
        }
    };

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(RulePath)!);
            File.WriteAllText(RulePath,
                JsonSerializer.Serialize(Rules,
                    new JsonSerializerOptions
                    {
                        WriteIndented = true,
                        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                    }),
                new UTF8Encoding(false));
        }
        catch { }
    }

    public static void Reload()
    {
        _rules = null;
        _ = Rules;
    }

    // ---------------------------------------------------------------- 启停

    public static bool IsRunning => _timer != null;

    public static void Start()
    {
        if (_timer != null) return;
        Handled.Clear();
        HandledKeys.Clear();
        StartedAt = DateTime.Now;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _timer.Tick += (_, _) => Scan();
        _timer.Start();
    }

    public static void Stop()
    {
        if (_timer == null) return;
        _timer.Stop();
        _timer = null;
        lock (Gate)
        {
            Handled.Clear();
            HandledKeys.Clear();
        }
    }

    /// <summary>按配置同步引擎状态（配置变了但不想重启程序时用）。</summary>
    public static void SyncWithConfig()
    {
        bool on = ConfigStore.Current.GetBool("弹窗拦截");
        if (on && !IsRunning) Start();
        else if (!on && IsRunning) Stop();
    }

    // ---------------------------------------------------------------- 扫描

    /// <summary>执行一轮扫描并执行动作，返回本轮被处理的窗口描述。</summary>
    public static List<string> Scan(bool force = false)
    {
        var acted = new List<string>();
        foreach (var hit in Probe(force).Where(h => h.Act))
        {
            if (!Apply(hit, out var line)) continue;
            acted.Add(line);
        }
        return acted;
    }

    /// <summary>只探测不执行（供「预演」面板与命令行自检使用）。</summary>
    public static List<PopupHit> Probe(bool force = false, bool includeSkipped = false)
    {
        var hits = new List<PopupHit>();
        if (!force && !ConfigStore.Current.GetBool("弹窗拦截")) return hits;

        bool strong = ConfigStore.Current.GetBool("强力模式");
        int self = Environment.ProcessId;

        var alive = new HashSet<IntPtr>();

        EnumWindows((hwnd, _) =>
        {
            alive.Add(hwnd);
            if (!IsWindowVisible(hwnd)) return true;

            var title = GetText(hwnd);
            var cls = GetClass(hwnd);
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0) return true;

            string proc = "";
            try { proc = Process.GetProcessById((int)pid).ProcessName; }
            catch { return true; }

            if (pid == self || IsProtectedProcess(proc))
            {
                if (includeSkipped)
                    hits.Add(new PopupHit(hwnd, proc, Trim(title), cls, "",
                                          "受保护进程（系统/本程序）", false, true));
                return true;
            }

            if (IsSystemWindow(cls))
            {
                if (includeSkipped)
                    hits.Add(new PopupHit(hwnd, proc, Trim(title), cls, "",
                                          "系统外壳窗口", false, true));
                return true;
            }

            if (string.IsNullOrWhiteSpace(title))
            {
                if (includeSkipped)
                    hits.Add(new PopupHit(hwnd, proc, "（无标题）", cls, "",
                                          "无标题窗口（多半是工具窗）", false, true));
                return true;
            }

            var rule = Match(proc, title, cls);
            if (rule != null)
            {
                hits.Add(new PopupHit(hwnd, proc, Trim(title), cls, rule.Action,
                                      "命中规则：" + rule.TargetText, true, false));
                return true;
            }

            if (strong && LooksLikeAd(proc, title, cls))
            {
                hits.Add(new PopupHit(hwnd, proc, Trim(title), cls, "hide",
                                      "强力模式：广告特征", true, false));
                return true;
            }

            if (includeSkipped)
            {
                bool owned = GetWindow(hwnd, 4 /*GW_OWNER*/) != IntPtr.Zero;
                bool noActivate = (GetWindowLong(hwnd, GWL_EXSTYLE) & WS_EX_NOACTIVATE) != 0;
                hits.Add(new PopupHit(hwnd, proc, Trim(title), cls, "",
                                      owned || noActivate ? "附属/不可激活窗口" : "未命中规则",
                                      false, false));
            }
            return true;
        }, IntPtr.Zero);

        // 清理已经消失的窗口句柄
        lock (Gate)
        {
            foreach (var h in Handled.ToList())
            {
                if (!alive.Contains(h)) Handled.Remove(h);
                if (!IsWindow(h)) Handled.Remove(h);
            }
        }

        return hits;
    }

    private static bool Apply(PopupHit hit, out string line)
    {
        line = "";

        // 同一个窗口只处理一次；同一进程+标题在处理后 10 秒内不重复动作
        var key = $"{hit.Process}|{hit.Title}";
        lock (Gate)
        {
            if (Handled.Contains(hit.Hwnd)) return false;
            Handled.Add(hit.Hwnd);
            if (!HandledKeys.Add(key)) return false;
        }

        var action = hit.Action == "close" ? "close" : "hide";
        try
        {
            if (action == "close") PostMessage(hit.Hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            else ShowWindow(hit.Hwnd, SW_HIDE);

            BlockedToday++;
            line = (action == "close" ? "关闭 " : "隐藏 ") + hit.Process + " · " + hit.Title;
            LastEvent = $"{DateTime.Now:HH:mm:ss} {line}";
            Log(LastEvent + "　(" + hit.Reason + ")");
        }
        catch (Exception ex)
        {
            Log("动作失败：" + hit.Process + " · " + ex.Message);
            return false;
        }
        return true;
    }

    /// <summary>永不拦截的进程：系统外壳、输入、安全中心、以及本程序。</summary>
    private static readonly HashSet<string> NeverBlock = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "dwm", "csrss", "winlogon", "wininit", "services", "lsass",
        "smss", "svchost", "sihost", "taskhostw", "ctfmon", "fontdrvhost",
        "SearchHost", "StartMenuExperienceHost", "ShellExperienceHost",
        "TextInputHost", "SecurityHealthSystray", "SecurityHealthService",
        "Widgets", "WidgetService", "ApplicationFrameHost", "SystemSettings",
        "LockApp", "LogonUI", "ZhiYaToolbox"
    };

    private static bool IsProtectedProcess(string proc) =>
        !string.IsNullOrEmpty(proc) && NeverBlock.Contains(proc);

    private static bool IsSystemWindow(string cls)
    {
        if (string.IsNullOrEmpty(cls)) return true;
        switch (cls)
        {
            case "Progman":
            case "WorkerW":
            case "Shell_TrayWnd":
            case "Shell_SecondaryTrayWnd":
            case "NotifyIconOverflowWindow":
            case "TopLevelWindowForOverflowXamlIsland":
            case "Windows.UI.Core.CoreWindow":
            case "ApplicationFrameWindow":
            case "XamlExplorerHostIslandWindow":
            case "TaskListThumbnailWnd":
            case "tooltips_class32":
            case "IME":
            case "MSCTFIME UI":
            case "JianXiaQuan":
                return true;
        }
        return false;
    }

    private static PopupRule? Match(string proc, string title, string cls)
    {
        foreach (var r in Rules)
        {
            if (!r.Enabled || !r.HasMatcher) continue;
            bool hit = true;

            if (!string.IsNullOrWhiteSpace(r.ProcessName) &&
                !proc.Contains(r.ProcessName, StringComparison.OrdinalIgnoreCase))
                hit = false;
            if (hit && !string.IsNullOrWhiteSpace(r.TitlePattern) &&
                !title.Contains(r.TitlePattern, StringComparison.OrdinalIgnoreCase))
                hit = false;
            if (hit && !string.IsNullOrWhiteSpace(r.ClassName) &&
                !cls.Contains(r.ClassName, StringComparison.OrdinalIgnoreCase))
                hit = false;

            if (hit) return r;
        }
        return null;
    }

    private static readonly string[] AdTitleHints =
    {
        "广告", "推广", "抽奖", "红包", "活动", "弹窗", "今日特价", "立即领取",
        "限时", "下载安装", "升级提示", "开机助手", "新闻推荐", "恭喜您", "免费领取",
        "领取福利", "点击查看", "惊喜", "会员专享"
    };

    private static bool LooksLikeAd(string proc, string title, string cls)
    {
        if (string.IsNullOrWhiteSpace(title)) return false;
        bool adClass = cls is "#32770" or "Chrome_WidgetWin_1" or "Chrome_WidgetWin_0"
                            or "MozillaWindowClass" or "IEFrame";
        if (!adClass) return false;
        foreach (var k in AdTitleHints)
            if (title.Contains(k, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    // ---------------------------------------------------------------- 规则操作

    /// <summary>把当前前台窗口加入规则。</summary>
    public static string AddFromForeground()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return "没有前台窗口";

        var title = GetText(hwnd);
        var cls = GetClass(hwnd);
        GetWindowThreadProcessId(hwnd, out uint pid);

        string proc = "";
        try { proc = Process.GetProcessById((int)pid).ProcessName; }
        catch { }

        if (string.IsNullOrEmpty(proc)) return "无法识别前台窗口所属进程";
        if (IsProtectedProcess(proc))
            return $"{proc} 属于受保护进程，不允许加入拦截规则。";

        Rules.Add(new PopupRule
        {
            ProcessName = proc,
            TitlePattern = "",
            ClassName = "",
            Enabled = true,
            Action = "hide",
            Note = "来自：" + Trim(title)
        });
        Save();
        return $"已添加规则：进程 {proc}（{Trim(title)}）";
    }

    public static string AddPattern(string titlePattern, string action = "hide")
    {
        if (string.IsNullOrWhiteSpace(titlePattern)) return "标题关键词不能为空";
        Rules.Add(new PopupRule
        {
            TitlePattern = titlePattern.Trim(),
            Enabled = true,
            Action = action,
            Note = "按标题关键词拦截"
        });
        Save();
        return "已添加标题规则：" + titlePattern.Trim();
    }

    public static string AddRule(PopupRule rule)
    {
        if (!rule.HasMatcher) return "至少要填写进程名、标题关键词或窗口类名之一。";
        if (!string.IsNullOrWhiteSpace(rule.ProcessName) && IsProtectedProcess(rule.ProcessName.Trim()))
            return $"{rule.ProcessName} 属于受保护进程，不允许加入拦截规则。";
        Rules.Add(rule);
        Save();
        return "已添加规则：" + rule.TargetText;
    }

    public static string UpdateAt(int index, PopupRule rule)
    {
        if (index < 0 || index >= Rules.Count) return "索引无效";
        if (!rule.HasMatcher) return "至少要填写进程名、标题关键词或窗口类名之一。";
        Rules[index] = rule;
        Save();
        return "已更新规则：" + rule.TargetText;
    }

    public static string RemoveAt(int index)
    {
        if (index < 0 || index >= Rules.Count) return "索引无效";
        var name = Rules[index].TargetText;
        Rules.RemoveAt(index);
        Save();
        return "已删除规则：" + name;
    }

    public static string SetEnabled(int index, bool enabled)
    {
        if (index < 0 || index >= Rules.Count) return "索引无效";
        Rules[index].Enabled = enabled;
        Save();
        return $"规则已{(enabled ? "启用" : "停用")}：{Rules[index].TargetText}";
    }

    public static string ToggleAction(int index)
    {
        if (index < 0 || index >= Rules.Count) return "索引无效";
        var r = Rules[index];
        r.Action = r.Action == "close" ? "hide" : "close";
        Save();
        return $"规则动作改为「{r.ActionText}」：{r.TargetText}";
    }

    public static string Move(int index, int delta)
    {
        if (index < 0 || index >= Rules.Count) return "索引无效";
        int to = index + delta;
        if (to < 0 || to >= Rules.Count) return "已经在边界上";
        var r = Rules[index];
        Rules.RemoveAt(index);
        Rules.Insert(to, r);
        Save();
        return "规则顺序已调整";
    }

    public static void Clear()
    {
        Rules.Clear();
        Save();
    }

    public static string Export(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path)) path = RulePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path,
                JsonSerializer.Serialize(Rules, new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                }),
                new UTF8Encoding(false));
            return $"已导出 {Rules.Count} 条规则 → {path}";
        }
        catch (Exception ex) { return "导出失败：" + ex.Message; }
    }

    public static string Import(string path, bool replace)
    {
        try
        {
            if (!File.Exists(path)) return "文件不存在：" + path;
            var loaded = JsonSerializer.Deserialize<List<PopupRule>>(
                File.ReadAllText(path, Encoding.UTF8),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
            loaded = loaded.Where(r => r != null && r.HasMatcher).ToList();
            if (replace) Rules.Clear();
            Rules.AddRange(loaded);
            Save();
            return $"已导入 {loaded.Count} 条规则（{(replace ? "覆盖" : "追加")}）。";
        }
        catch (Exception ex) { return "导入失败：" + ex.Message; }
    }

    // ---------------------------------------------------------------- 日志

    /// <summary>读取今天（或最近一个存在日志的日子）的最后若干行。</summary>
    public static List<string> ReadLog(int max = 60)
    {
        try
        {
            var dir = new DirectoryInfo(LogDir);
            if (!dir.Exists) return new List<string>();
            var f = dir.GetFiles("popup-*.log")
                       .OrderByDescending(x => x.LastWriteTime)
                       .FirstOrDefault();
            if (f == null) return new List<string>();
            var lines = File.ReadAllLines(f.FullName, Encoding.UTF8);
            var tail = lines.Skip(Math.Max(0, lines.Length - max)).ToList();
            tail.Insert(0, $"# {f.Name}　共 {lines.Length} 条");
            return tail;
        }
        catch (Exception ex) { return new List<string> { "读取日志失败：" + ex.Message }; }
    }

    // ---------------------------------------------------------------- 工具

    private static string GetText(IntPtr h)
    {
        var sb = new StringBuilder(512);
        GetWindowTextW(h, sb, sb.Capacity);
        return sb.ToString();
    }

    private static string GetClass(IntPtr h)
    {
        var sb = new StringBuilder(256);
        GetClassNameW(h, sb, sb.Capacity);
        return sb.ToString();
    }

    private static string Trim(string s) =>
        string.IsNullOrEmpty(s) ? "（无标题）"
            : (s.Length > 40 ? s[..37] + "…" : s);

    private static void Log(string line)
    {
        try
        {
            Directory.CreateDirectory(LogDir);
            File.AppendAllText(TodayLog, line + Environment.NewLine,
                               new UTF8Encoding(false));
        }
        catch { }
    }

    // ---------------------------------------------------------------- 截图拦截

    [DllImport("user32.dll")]
    private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint affinity);

    private const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;
    private const uint WDA_NONE = 0x00000000;

    /// <summary>阻止本程序窗口被截屏工具抓取（Win10 2004+）。</summary>
    public static string ApplyCaptureProtection(IntPtr hwnd, bool on)
    {
        if (hwnd == IntPtr.Zero) return "窗口句柄无效";
        bool ok = SetWindowDisplayAffinity(hwnd,
            on ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE);
        return ok
            ? (on ? "已开启截图拦截" : "已关闭截图拦截")
            : "当前系统不支持（需 Windows 10 2004 及以上）";
    }
}
