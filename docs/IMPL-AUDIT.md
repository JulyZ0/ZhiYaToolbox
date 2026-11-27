# 动作实现完整性审计

递归解析辅助方法后的判定结果。

| 项 | 数量 |
|---|---|
| 动作总数 | 107 |
| 真实实现（有副作用） | 104 |
| **纯消息空壳** | **0** |
| 只读（查状态不修复） | 3 |
| 单薄（≤2 行有效代码） | 0 |

## 纯消息空壳

只往 Steps 写文字，调用链里没有任何副作用。

| 模块 | 动作名 |
|---|---|

## 只读动作

会查询系统状态但不做任何修改。若名字是「修复/显示」类则属于缺陷。

| 模块 | 动作名 |
|---|---|
| `commands` | **刷新进程** |
| `commands` | **程序卸载** |
| `commands` | **刷新lnk列表** |

## 单薄动作

有副作用但有效代码不超过 2 行。

| 模块 | 动作名 | 有效行 |
|---|---|---|

## 空壳与只读动作源码

### [commands] 刷新进程

```csharp
("重新扫描进程并统计内存占用", dry =>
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
   
```

### [commands] 程序卸载

调用链：ListUninstall

```csharp
("读取已安装程序列表（界面上打开卸载窗口）", dry =>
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
            
```

### [commands] 刷新lnk列表

```csharp
("扫描桌面与开始菜单的快捷方式，报告失效项", dry =>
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
                        links.AddRang
```
