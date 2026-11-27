# 枝桠 系统工具箱

一个用 **C# / .NET 8 + WPF** 编写的 Windows 系统工具箱：文件关联修复、一键解毒、
桌面与外观还原、弹窗拦截、程序卸载、常用目录直达。

界面采用 Fluent 风格 —— 图标导航、圆角卡片、风险徽标、明暗主题（标题栏同步）。

---

## 功能一览

| 模块 | 内容 |
|---|---|
| **修复** | 文件关联（bat / cmd / com / exe / lnk / reg / txt / vbs）、桌面图标与右键菜单、磁盘访问权限、开始菜单电源按钮、字体与缩略图缓存、系统服务、注册表策略 |
| **防护** | 一键解毒（进程 / 启动项 / 服务 + 文件关联）、弹窗拦截（规则引擎 + 强力模式）、截图拦截、进程清理 |
| **工具** | 200+ 系统入口直达（管理单元 / 控制面板项 / 常用目录 / 实用命令） |
| **设置** | 明暗主题、窗口置顶、dry-run、开机自启、配置文件管理 |

功能总数 **354 项**，覆盖率自检 100%（见 [docs/FEATURE-AUDIT.md](docs/FEATURE-AUDIT.md)）。

## 设计要点

### 风险分级

每个功能带风险徽标，决定执行方式：

| 等级 | 含义 | 行为 |
|---|---|---|
| 🟢 只读 | 打开目录 / 管理单元 / 控制面板项 | 直接执行 |
| 🟡 改系统 | 写注册表、改设置 | 先进 dry-run 预览步骤，确认后执行 |
| 🔴 破坏性 | 结束进程、清理、卸载 | 列出受影响对象，二次确认 + 提权 |

### dry-run 是默认状态

启动时 dry-run **默认开启**，破坏性动作只输出"将要做什么"的步骤清单。
这既是安全阀，也让功能可被脚本验证 —— 全部动作都能在零副作用下跑一遍健康检查：

```powershell
ZhiYaToolbox.exe --repair-audit      # 107 个动作全量 dry-run，输出 repair_audit.log
```

### 权限模型

启动清单为 `asInvoker`，不再每次双击都过 UAC。只读入口用普通权限，
需要管理员时由 `Elevation.EnsureFor()` 在动作执行前按需提权。

### dry-run 路径必须便宜

任何枚举目录、读文件属性、验签、查 WMI 的操作都放在 `if (!dry)` 之后。
判断标准：dry 模式下单个动作应在毫秒级返回。违反这条会导致"点了没反应"。

## 构建

需要 **.NET 8 SDK**。

```powershell
# 调试运行
dotnet build -c Debug
dotnet run

# 发布单文件（自包含，目标机无需装 .NET）
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -p:DebugType=none -o dist
```

产物：`dist/ZhiYaToolbox.exe`（约 68 MB，含 .NET 运行时）。

若目标机已装 .NET 8 桌面运行时，可去掉 `--self-contained true`，产物约 1 MB。

> `dist/`、`build/`、`bin/`、`obj/` 都在 `.gitignore` 里，**构建产物不入库**。

## 发布流程（由标签触发）

构建与发布**只由标签驱动**，普通分支推送和 PR 都不会触发流水线。

### 标签格式

```
v<主版本>.<次版本>.<修订号>
```

必须是三段数字，例如 `v1.2.0`。`v1.2`、`v1.2.0-beta`、`release-1.2` 都会被
工作流的第一步拒绝。**标签是版本号的唯一来源** —— 构建时用它覆盖 csproj 里的
`Version` / `FileVersion` / `AssemblyVersion`。

### 发布

```bash
git tag v1.2.0
git push origin v1.2.0
```

推送后 `.github/workflows/release.yml` 会依次执行：

| 步骤 | 内容 | 失败即阻断 |
|---|---|---|
| 1 | 校验标签是否匹配 `^v\d+\.\d+\.\d+$` | ✅ |
| 2 | 安装 .NET 8、还原、构建 | ✅ |
| 3 | **派发自检** —— `--dispatch-audit`，有未接入功能即失败 | ✅ |
| 4 | **动作健康** —— `--repair-audit`，有 `empty` 或 `throws` 即失败 | ✅ |
| 5 | **覆盖率** —— `--coverage`，`missing` 不为 0 即失败 | ✅ |
| 6 | 发布自包含单文件 | ✅ |
| 7 | 打包 zip（含 exe、README、三份自检报告）+ 生成 SHA256SUMS | ✅ |
| 8 | 上传 Actions artifact（保留 30 天） | — |
| 9 | 创建 GitHub Release 并附上 zip 与校验值 | ✅ |

自检闸门的意义：**功能没实现完就发不出去**。任何一项审计不通过，
Release 不会创建，标签对应的构建永远停在失败状态。

### 下载后校验

```powershell
certutil -hashfile ZhiYaToolbox-1.2.0-portable.zip SHA256
```

与 Release 附件里的 `SHA256SUMS.txt` 比对。

## 命令行

不带参数启动是图形界面；带以下参数则执行对应任务后退出，结果写到 exe 同目录。

| 命令 | 作用 | 输出 |
|---|---|---|
| `--repair <功能名> [--dry]` | 执行任意登记动作 | `repair_result.log` |
| `--repair-audit` | 全部动作 dry-run 健康检查 | `repair_audit.log` |
| `--assoc-selftest <ext> [--dry]` | 单扩展名关联自检（破坏→修复→校验） | `assoc_selftest.log` |
| `--assoc-repair-all [--dry] [--only .vbs .txt]` | 批量检测并修复关联 | `assoc_repair_all.log` |
| `--unlock <路径> [--dry]` | 解除文件/文件夹权限限制 | `unlock_result.log` |
| `--detox-report [路径]` | 扫进程/启动项/服务 | `detox_report.md` |
| `--popup-scan` / `--popup-probe` / `--popup-rules` | 弹窗拦截 | `popup_*.txt` |
| `--popup-export` / `--popup-import <路径>` | 规则导入导出 | `popup_result.txt` |
| `--coverage` | 功能覆盖率统计 | `coverage.txt` |

带参数的动作：

```powershell
ZhiYaToolbox.exe --repair "解锁选中"   --unlock "D:\被锁住的目录" --dry
ZhiYaToolbox.exe --repair "添加文件名" --name "suspicious.exe" --dry
ZhiYaToolbox.exe --repair "修改文件名" --name "旧名.exe|新名.exe" --dry
```

## 项目结构

```
ZhiYaToolbox.Wpf/
├── App.xaml.cs          启动、主题、命令行入口
├── AppState.cs          全局状态 + FeatureRunner（功能派发链）
├── Features.cs          功能目录（Section / Category / Name / Tier / Glyph）
├── FeaturesExtra.cs     手写补充功能项
├── FeatureCoverage.cs   覆盖率统计
├── MainWindow.xaml.cs   导航壳
├── Pages/               概览 / 修复 / 防护 / 工具 / 设置
├── UI/Ui.cs             设计系统（卡片、磁贴、徽标、开关行、功能卡）
├── Repairs.cs           系统修复引擎（注册表 / 缓存 / 服务 / 权限）
├── Commands.cs          命令类动作（开关机、清理、卸载、清单编辑）
├── Associations.cs      文件关联修复
├── Detox.cs             解毒（进程 / 启动项 / 服务扫描与处置）
├── PopupBlocker.cs      弹窗拦截规则引擎
├── ProcessGuard.cs      进程保护白名单
├── SignatureCheck.cs    文件签名校验
├── NameList.cs          文件名清单存储
├── ConfigStore.cs       配置（同级 ini > 用户配置 > 默认值）
└── WellKnownActions.cs  系统工具启动映射
```

### 功能派发链

`FeatureRunner.Run()` 按顺序尝试，命中即返回：

```
TryRunPopup        弹窗拦截相关
TryOpenDetox       解毒 / 关联修复
TryRunAction       程序卸载、Repairs.Actions、Commands.Actions
TryRunAssociation  8 类文件关联
TryOpenWellKnown   WellKnownActions 表（与风险等级无关）
DoRed              红级：列出受影响对象 + 二次确认
```

## 配置

优先级：**程序同级 `枝桠-配置.ini`** > 用户配置目录 `%APPDATA%\ZhiYaToolbox\枝桠-配置.ini` > 内置默认值。

程序自身不写注册表；没有同级 ini 时自动使用用户配置目录，避免安装目录不可写。

## 已知取舍

- `--repair-audit` 里有 4 个动作需要外部参数（解锁选中、添加/删除/修改文件名），
  不带参数时只返回提示，属于正常行为。
- 「修复磁盘访问权限」刻意跳过系统盘，只处理数据盘与可移动盘，避免影响启动。
- 「设置生效」的清单扫描只覆盖系统目录、用户目录和各固定盘根目录的一层子目录，
  不做全盘遍历。

## 文档

- [实现完整性状态](docs/IMPLEMENTATION-STATUS.md) —— 每个功能是否有真实可执行代码
- [功能派发审计](docs/FEATURE-AUDIT.md) —— 354 项功能分别归属哪个模块
- [动作实现审计](docs/IMPL-AUDIT.md) —— 107 个动作的空壳/单薄判定

## 许可

未附带开源许可证。如需使用、修改或分发，请先联系作者。
