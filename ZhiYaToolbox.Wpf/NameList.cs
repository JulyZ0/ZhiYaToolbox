using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ZhiYaToolbox;

/// <summary>
/// 「文件名清单」—— 原程序「系统修复」页里那组按钮（添加/删除/修改/刷新文件名、
/// 路径文件名）操作的就是这么一份清单：用户把可疑文件名登记进来，
/// 「设置生效」时据此检查本机是否存在同名文件。
///
/// 存储位置：程序同级目录的 <c>文件名清单.txt</c>，一行一个名字。
/// 选择同级目录而不是 AppData，是为了让用户能直接编辑、也便于随程序分发。
/// </summary>
public static class NameList
{
    /// <summary>清单文件路径。</summary>
    public static string StorePath =>
        Path.Combine(AppContext.BaseDirectory, "文件名清单.txt");

    /// <summary>读取清单（自动去空行、去重、忽略大小写）。</summary>
    public static List<string> Load()
    {
        var list = new List<string>();
        if (!File.Exists(StorePath)) return list;
        try
        {
            foreach (var raw in File.ReadAllLines(StorePath, Encoding.UTF8))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";"))
                    continue;
                if (!list.Any(x => string.Equals(x, line, StringComparison.OrdinalIgnoreCase)))
                    list.Add(line);
            }
        }
        catch { /* 读失败当空清单 */ }
        return list;
    }

    /// <summary>写回清单。</summary>
    public static bool Save(IEnumerable<string> items, out string error)
    {
        error = "";
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("# 枝桠 文件名清单（UTF-8，一行一个名字，# 开头为注释）");
            foreach (var it in items)
                if (!string.IsNullOrWhiteSpace(it))
                    sb.AppendLine(it.Trim());
            File.WriteAllText(StorePath, sb.ToString(), new UTF8Encoding(true));
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>添加一个名字。已存在则返回提示。</summary>
    public static string Add(string name, out string error)
    {
        error = "";
        name = (name ?? "").Trim();
        if (name.Length == 0) { error = "名字为空"; return ""; }

        var list = Load();
        if (list.Any(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase)))
            return $"「{name}」已在清单中（共 {list.Count} 项）";

        list.Add(name);
        if (!Save(list, out error)) return "";
        return $"已添加「{name}」，清单现有 {list.Count} 项";
    }

    /// <summary>删除一个名字。支持不带扩展名匹配。</summary>
    public static string Remove(string name, out string error)
    {
        error = "";
        name = (name ?? "").Trim();
        if (name.Length == 0) { error = "名字为空"; return ""; }

        var list = Load();
        int before = list.Count;
        var removed = list.Where(x =>
            string.Equals(x, name, StringComparison.OrdinalIgnoreCase)
            || string.Equals(Path.GetFileNameWithoutExtension(x), name,
                             StringComparison.OrdinalIgnoreCase)).ToList();
        if (removed.Count == 0)
            return $"清单里没有「{name}」（当前 {before} 项）";

        list = list.Except(removed, StringComparer.OrdinalIgnoreCase).ToList();
        if (!Save(list, out error)) return "";
        return $"已删除 {removed.Count} 项（{string.Join("、", removed)}），清单现有 {list.Count} 项";
    }

    /// <summary>改名。参数格式 "旧名|新名"。</summary>
    public static string Rename(string spec, out string error)
    {
        error = "";
        spec = spec ?? "";
        int bar = spec.IndexOf('|');
        if (bar <= 0 || bar >= spec.Length - 1)
        {
            error = "参数格式应为「旧名|新名」";
            return "";
        }
        var oldName = spec[..bar].Trim();
        var newName = spec[(bar + 1)..].Trim();

        var list = Load();
        int idx = list.FindIndex(x =>
            string.Equals(x, oldName, StringComparison.OrdinalIgnoreCase));
        if (idx < 0) return $"清单里没有「{oldName}」";
        if (list.Any(x => string.Equals(x, newName, StringComparison.OrdinalIgnoreCase)))
            return $"「{newName}」已存在，未修改";

        list[idx] = newName;
        if (!Save(list, out error)) return "";
        return $"已把「{oldName}」改为「{newName}」";
    }

    /// <summary>
    /// 「设置生效」：按清单在本机常见目录里查找同名文件。
    /// 只报告，不删除 —— 「删除文件名」是清单编辑，「清理」不在这组按钮的语义里。
    /// </summary>
    public static List<string> Scan(bool dry)
    {
        var steps = new List<string>();
        var list = Load();
        if (list.Count == 0)
        {
            steps.Add("清单为空，先把可疑文件名登记进来");
            return steps;
        }

        var roots = new List<string>
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        };
        // 各盘根目录（只扫一层，避免全盘遍历）
        try
        {
            foreach (var d in DriveInfo.GetDrives())
                if (d.IsReady && d.DriveType == DriveType.Fixed)
                    roots.Add(d.RootDirectory.FullName);
        }
        catch { }

        int hit = 0;
        var found = new List<string>();
        var deadline = DateTime.UtcNow.AddSeconds(dry ? 2 : 20);

        foreach (var root in roots.Distinct())
        {
            if (!Directory.Exists(root)) continue;
            foreach (var name in list)
            {
                if (DateTime.UtcNow > deadline) break;
                try
                {
                    // 只在根目录和一级子目录里找同名文件，够用且不会失控
                    var direct = Path.Combine(root, name);
                    if (File.Exists(direct))
                    {
                        hit++;
                        found.Add(direct);
                        continue;
                    }
                    foreach (var sub in Directory.EnumerateDirectories(root))
                    {
                        if (DateTime.UtcNow > deadline) break;
                        var p = Path.Combine(sub, name);
                        if (File.Exists(p))
                        {
                            hit++;
                            found.Add(p);
                            if (found.Count >= 50) break;
                        }
                    }
                }
                catch { /* 个别目录无权限，跳过 */ }
            }
            if (DateTime.UtcNow > deadline) break;
        }

        steps.Add($"清单 {list.Count} 项，在常见目录命中 {hit} 个同名文件");
        foreach (var f in found.Take(30)) steps.Add("  " + f);
        if (hit > 30) steps.Add($"  …另有 {hit - 30} 个");
        if (dry) steps.Add("（dry-run 只扫描不处理）");
        return steps;
    }
}
