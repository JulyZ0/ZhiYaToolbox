# 枝桠工具箱 — 实现完整性状态（v1.2.0）

> 更新于 2026-11-27（v1.2.0）。记录"每个功能是否真的有可执行代码"的核查结果。

## 一、功能派发：354 / 354 全覆盖

`Features.All` 共 354 项，全部能解析到一个真实处理方，缺口为 0：

| 处理方 | 数量 | 说明 |
|---|---|---|
| `wellknown` | 228 | `WellKnownActions.Map` — 打开系统工具/管理单元 |
| `repairs` | 61 | `Repairs.Actions` — 系统修复动作 |
| `commands` | 47 | `Commands.Actions` — 命令类动作 |
| `assoc` | 8 | `Associations` — 文件关联修复 |
| `detox` | 6 | 解毒（进程/启动项/服务 + 关联修复） |
| `popup` | 2 | 弹窗拦截 |
| `uninstall` | 2 | 程序卸载窗口 |
| **NONE** | **0** | — |

核查脚本：`tools/vm/audit_features.py` → `FEATURE-AUDIT.md`

**注意**：脚本比较必须**大小写不敏感**，因为 C# 的字典用
`StringComparer.OrdinalIgnoreCase`。早期用大小写敏感比较，把 `修复Cmd`
和 `修复cmd` 误判成未实现。

## 二、动作实现：107 个动作，0 个空壳

### 静态核查（读源码判定调用链）

`tools/vm/audit_impl2.py` → `IMPL-AUDIT.md`

| 项 | 数量 |
|---|---|
| 动作总数 | 107 |
| 真实实现（调用链含副作用） | 104 |
| **纯消息空壳** | **0** |
| 只读动作（本质是查询） | 3 |
| 单薄动作（≤2 行有效代码） | 0 |

3 个只读动作按语义就是查询，不是缺陷：

| 动作 | 为什么是只读 |
|---|---|
| `刷新进程` | 枚举进程并统计内存占用 |
| `程序卸载` | 读取已安装程序列表（卸载需用户在窗口里确认） |
| `刷新lnk列表` | 扫描快捷方式并报告失效项 |

### 运行时核查（dry-run 跑一遍全部动作）

```
total:     107
ok:        103
errors:      0
throws:      0
empty:       0
needs-param: 4     ← 需要外部参数的动作，属正常
## problems
（空）
```

核查命令：`ZhiYaToolbox.exe --repair-audit`

## 三、本轮补齐的实现

### 3.1 文件关联修复（对齐原程序实测行为）

实测原程序「一键解毒」在 `HKLM\SOFTWARE\Classes` 改的正是这三项：

```reg
.vbs                        @ = "vbsfile"      （全小写）
VBSFile\Shell\Open          @ = ""             （补建）
VBSFile\Shell\Open2         @ = "Open with"    （从 "Open &with" 修回）
```

实现要点：

- **必须显式写 `HKLM`**，不能用 `Registry.ClassesRoot`。HKCR 是合并视图，
  HKCU 已有同名键时会解析到 HKCU，机器级那条病毒值永远修不掉。
- **HKCU 里没有这个键属于正常**（沿用机器级默认），只有"存在且不等于规范
  ProgId"才算被篡改。否则干净系统上点一次会白写 8 个键。
- **Open2 判定只看有没有 `&`**，不要求完全等于表里的文字，否则会误覆盖
  Windows 自带的 `Open with Command Prompt`、`Mer&ge`。
- 含 `%SystemRoot%` 的命令值必须用 `RegistryValueKind.ExpandString`，
  写成 `String` 变量不会展开。

新增批量接口 `Associations.RepairAll(dry, onlyExts)`，只修确实不一致的项。

### 3.2 「一键解毒」接入关联修复

原来点「一键解毒」只是跳到解毒面板，不修关联。现在：

```
TryOpenDetox:
  1. Associations.RepairAll(dryRun:false)   ← 检测并修复文件关联
  2. 报告修复了哪些
  3. 打开解毒面板，用户核对进程/启动项/服务后执行
```

### 3.3 新增/补齐的 12 个功能

| 功能 | 实现 |
|---|---|
| `关闭窗口边缘放大` | `HKCU\Control Panel\Desktop\WindowArrangementActive = "0"` |
| `解锁选中` | `takeown /f <路径> /a` + `icacls <路径> /grant <用户>:F /t /c` |
| `刷新文件名` | 读取「文件名清单」并列出内容 |
| `添加文件名` | 往清单加一项（`--name` 或界面弹框） |
| `删除文件名` | 从清单移除（支持省略扩展名） |
| `修改文件名` | 清单内改名，参数格式「旧\|新」 |
| `路径文件名` | 显示清单文件路径并打开所在目录 |
| `设置生效` | 按清单扫描同名文件 + 重载主题 + 广播 `WM_SETTINGCHANGE` |
| `刷新lnk列表` | 扫描桌面/开始菜单快捷方式，用 `WScript.Shell` 解析目标并报告失效项 |
| `其它` | 打开 `ms-settings:` |
| `其它用户` | 打开 `ms-settings:otherusers` |
| `主窗口` | 显示并激活工具箱主窗口 |

存储层：`NameList.cs`，清单落在程序同级目录的 `文件名清单.txt`，一行一个名字。

### 3.4 健壮性修正

| 问题 | 修正 |
|---|---|
| `DiskCleanup` 在 `if (dry)` 之前递归扫 Temp/INetCache，慢环境卡几分钟 | dry 直接返回只列目录；实际执行带 20 秒扫描预算 + 30 秒删除预算 |
| `Directory.Exists(d) ? Directory.GetFiles(d,p) : ...` 看似安全，无权限时仍抛 `UnauthorizedAccessException` | 新增 `SafeGetFiles`，打印队列/字体缓存/缩略图缓存全部改用它 |
| `Repairs.Run` 捕获异常时丢掉已产生的 Steps，用户以为"什么都没做" | 补两条步骤：动作名 + 「中断前的步骤可能已部分生效」 |
| `--repair-audit` 把需要参数的动作算成"未实现" | 区分 `needs-param`，只对「无步骤且无错误」判定为空实现 |
| 审计卡住时无法定位是哪个动作 | 每条动作前 `AppendAllText` 写 `repair_audit_progress.log` |

## 四、命令行接口

| 命令 | 作用 | 输出文件 |
|---|---|---|
| `--assoc-selftest <ext> [--dry]` | 单扩展名关联自检（破坏→修复→校验） | `assoc_selftest.log` |
| `--assoc-repair-all [--dry] [--only .vbs .txt]` | 批量检测并修复所有登记关联 | `assoc_repair_all.log` |
| `--unlock <路径> [--dry]` | 解除文件/文件夹权限限制 | `unlock_result.log` |
| `--repair <功能名> [--dry] [--name <值>] [--unlock <路径>]` | 执行任意登记动作 | `repair_result.log` |
| `--repair-audit` | 全部动作 dry-run 健康检查 | `repair_audit.log` + `repair_audit_progress.log` |
| `--coverage` | 功能覆盖率统计 | `coverage.txt` |
| `--detox-report [路径]` | 扫进程/启动项/服务并生成报告 | `detox_report.md` |
| `--popup-scan` / `-probe` / `-rules` | 弹窗拦截相关 | `popup_*.txt` |
| `--popup-add <proc:x\|title:x>` | 添加拦截规则 | `popup_result.txt` |
| `--popup-export` / `--popup-import <路径> [--replace]` | 规则导入导出 | `popup_result.txt` |

输出文件都落在 exe 所在目录。

参数化动作的驱动方式：

```
ZhiYaToolbox.exe --repair "解锁选中"   --unlock "C:\某个锁住的目录" --dry
ZhiYaToolbox.exe --repair "添加文件名" --name "virus.exe" --dry
ZhiYaToolbox.exe --repair "修改文件名" --name "旧名.exe|新名.exe" --dry
```

## 五、剩余已知限制

| 项 | 说明 |
|---|---|
| `wellknown` 233 项 | 只是启动器（打开 mmc/cpl/exe），不是修复动作。原程序这些按钮也是如此 |
| `主窗口` 在 CLI 下 | 没有主窗口，动作会跳过并说明 |
| `设置生效` 的清单扫描 | 只扫系统目录 + 用户目录 + 各固定盘根目录的一层子目录，避免全盘遍历 |
| `修复打印服务` 清空队列 | 需要管理员权限；无权限时降级为提示，不再中断整个动作 |

## 六、v1.2.0 变更

### 修复的派发缺陷

FeatureRunner.Run() 原来只在 **Green** 分支里查 WellKnownActions，
导致被标成 Amber 的启动器类功能（控制面板、打开注册表）一律显示
"尚未接入实现"。现在改为**与风险等级无关**地先查这张表（TryOpenWellKnown），
并删除了因此变为死代码的 DoGreen。

派发自检结果（--dispatch-audit）：

```
features: 354
wellknown: 228   repairs: 61   commands: 47   assoc: 8
detox: 6   popup: 2   uninstall: 2   NONE: 0
```

### 新增的两个修复动作

| 动作 | 实现 |
|---|---|
| 修复磁盘访问权限 | 枚举非系统盘（固定盘/可移动盘），用探针文件测试可写性；被拒时 	akeown /f <root> /a + icacls <root> /grant <用户>:F。**刻意跳过系统盘**，避免影响启动 |
| 显示开始电源菜单 | 清除 NoClose / NoLogoff 策略（HKCU + HKLM 两处 + Policies\System） |

### 移除「系统修复」整组

按界面精简要求，删除 Repair / 系统修复 下的全部 10 项：

解锁选中、修复允许打开文件夹、搜索、窗口总在最前、刷新lnk列表、此页帮助、
修改文件名、删除文件名、刷新文件名、添加文件名。

功能总数 364 → **354**。底层动作仍保留在 Repairs.Actions / Commands.Actions，
可用命令行 --repair <名字> 调用，只是不再出现在界面上。

### 前端精简

| 项 | 处理 |
|---|---|
| ToggleRow 在 SettingsPage 和 ShieldPage 各写了一份（完全相同） | 合并为 Ui.ToggleRow，两处私有副本删除（共 7 个调用点改指 Ui.） |
| RepairPage / ToolboxPage 的"按分类铺卡片"循环完全重复 | 合并为 Ui.FeatureGroups(host, section) |
| DoGreen 在派发改造后无人调用 | 删除 |
| 概览页快捷操作里的「临时目录」在原程序功能表里不存在，一直被静默跳过 | 换成已实现的「磁盘清理」 |

### 仓库整理

- 新增 .gitignore：排除 bin/ obj/ dist/、本地运行产物
- 审计报告归档到 docs/
- 版本号 1.1.0 → **1.2.0**
- 纳入版本控制的文件：**42 个**（纯源码 + 文档 + 图标/清单）
