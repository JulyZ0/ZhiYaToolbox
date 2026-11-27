using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ZhiYaToolbox;

/// <summary>
/// 配置存储。只使用文件，不写注册表。
/// 优先级：程序同级目录的配置文件 &gt; 用户配置目录的配置文件 &gt; 内置默认值。
/// 同级存在 `枝桠-配置.ini` 时优先使用它（用户可手动编辑/随程序分发）。
/// </summary>
public sealed class ConfigStore
{
    public static ConfigStore Current { get; } = new();

    private const string FileName = "枝桠-配置.ini";

    private static readonly string LocalFile = Path.Combine(
        AppContext.BaseDirectory, FileName);
    private static readonly string UserFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "ZhiYaToolbox", FileName);

    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _defaults =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["主题"] = "跟随系统",
            ["弹窗拦截"] = "关闭",
            ["强力模式"] = "关闭",
            ["窗口置顶"] = "关闭",
            ["截图拦截"] = "关闭",
            ["dry-run"] = "开启",
        };

    private string _path = LocalFile;

    public bool UsingLocalFile =>
        string.Equals(_path, LocalFile, StringComparison.OrdinalIgnoreCase);

    public string StoreDescription => File.Exists(_path)
        ? "配置文件：" + _path
        : "内置默认值（保存后写入：" + _path + "）";

    public string LocalFilePath => LocalFile;
    public string ConfigFilePath => _path;

    private ConfigStore() => Load();

    private void Load()
    {
        // 便携版优先读程序同级文件；否则使用用户配置目录，避免写入安装目录失败。
        _path = File.Exists(LocalFile) ? LocalFile : UserFile;
        if (!File.Exists(_path)) return;

        try
        {
            foreach (var raw in File.ReadAllLines(_path, Encoding.UTF8))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";"))
                    continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                _values[line[..eq].Trim()] = line[(eq + 1)..].Trim();
            }
        }
        catch { /* 读取失败则回落到默认值 */ }
    }

    public string Get(string key, string? fallback = null)
    {
        if (_values.TryGetValue(key, out var v)) return v;
        if (_defaults.TryGetValue(key, out var d)) return d;
        return fallback ?? "";
    }

    public bool GetBool(string key) => Get(key) is "开启" or "开" or "是" or "true" or "1";

    public void Set(string key, string value) => _values[key] = value;

    public void SetBool(string key, bool on) => _values[key] = on ? "开启" : "关闭";

    public void Save() => Write(_path);

    /// <summary>在程序同级生成配置文件；之后所有读写都走该文件。</summary>
    public bool CreateLocalFile()
    {
        var previous = _path;
        _path = LocalFile;
        if (Write(LocalFile)) return true;
        _path = previous;
        return false;
    }

    private bool Write(string path)
    {
        try
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var sb = new StringBuilder();
            sb.AppendLine("# 枝桠 系统工具箱 配置文件（UTF-8）");
            foreach (var key in AllKeys())
                sb.AppendLine($"{key}={Get(key)}");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
            return true;
        }
        catch { return false; }
    }

    private IEnumerable<string> AllKeys()
    {
        var set = new HashSet<string>(_defaults.Keys, StringComparer.OrdinalIgnoreCase);
        foreach (var k in _values.Keys) set.Add(k);
        return set;
    }
}
