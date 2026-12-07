# TASK-0005 独立技术审计报告 R1

- 审计对象：`r3v01nter/WinDevice-Inspector`
- 审计分支：`delivery/TASK-0005-Final-Completion`
- 审计基线 HEAD：`d6fde6992ea45606e6b868e490ba242300c2c38d`
- 审计方式：GitHub 远端提交、文件、源码、测试声明及交付文档静态独立核验
- 审计结论：**暂不批准 v1.0.0 正式发布；可以保留为 Release Candidate，完成本报告要求后再复审。**

> 本报告不是 Windows 本机重新构建或重新运行的声明。当前审计环境能够独立检查远端仓库内容，但无法直接读取 Antigravity 本机未入库的 EXE，也没有重新执行 Windows UI/UAC 实机验证。

## 一、已独立确认的事项

### 1. Git 分支与保护分支隔离

- 远端 `delivery/TASK-0005-Final-Completion` 当前 HEAD 确认为 `d6fde6992ea45606e6b868e490ba242300c2c38d`。
- 该提交父提交为 `a7bc4ab0cee246cbc1f0d00af9bec3e7c4dd868f`。
- TASK-0005 相对 TASK-0004 基线 `322f3c1e1c6b4926681a5b66ec3ec848171d4029` 为 11 个提交 ahead、0 behind。
- 远端 `main` 仍为 `215e85896ccac224d264d2bc555221dec0a2a104`；TASK-0005 与远端 main 的比较结果为 ahead 48、behind 0，未发现 TASK-0005 已合并进 main。
- 远端 `delivery/TASK-0003-StageE-Expanded` 仍为 `22aaafafe30c68c4b6157fc32ac30fc9aded90fb`；TASK-0005 与该分支比较为 ahead 13、behind 0，未发现 TASK-0005 已合并进 StageE。
- 以上验证只证明远端分支引用状态；报告中的本地 main SHA `987930053c1d70eba797eba9057289c6c3c052c6` 无法从远端独立验证。

### 2. 代码与功能增量确实存在

在当前 HEAD 中已确认以下文件及实现存在：

- `NativePowerClient.cs`：包含 7 项电源计划 AC/DC 设置 GUID、`PowerReadACValueIndex` / `PowerReadDCValueIndex` 调用及快速启动只读注册表读取。
- `ScanEngine.cs`：包含从 PnP 结果补充 Ch01 芯片组/蓝牙摘要，以及从 Ch14 VPN 失败事件补充 Ch10 网络摘要的内存联动。
- `BilingualTxtReportGenerator.cs`：包含 Ch10 `[VPN Failures]` 渲染。
- `ElevationBootstrapper.cs` 与 `App.xaml.cs`：包含启动时自动请求管理员权限的配置控制和 UAC 取消错误码 1223 处理路径。
- `ModuleDetailWindow` 与 `ReportDiffWindow`：两个独立 WPF 窗口确实已加入。
- `RuntimeEnvironmentScanner.cs`：新增约 379 行运行库/工具链扫描代码。
- `WinDeviceInspector.App.csproj`：版本属性为 1.0.0。

电源设置 GUID 与读取结构在静态检查中未发现明显错误；AC/DC 两侧分别读取，单侧失败会保留 Partial/具体错误状态。此项仍需以自动化和实机输出为最终证据。

### 3. 当前测试源码声明数

独立读取仓库中全部测试源码并统计 `[Fact]` / `[Theory]` 声明：

| 测试项目 | 源码声明数 |
|---|---:|
| Core | 7 |
| ReportingAndPersistence | 31 |
| Collectors | 39 |
| **合计** | **77** |

因此，用户提交的 77 项测试数量与当前源码中的测试声明数量相符。此统计不等同于本审计环境重新执行了 77 项测试。

### 4. 隐私门禁

- `ReportRedactionService` 明确把 `AllowIpv6AutoRedaction` 强制设为 false，并在分享副本头部声明 IPv6 可能仍未脱敏。
- 这符合 TASK-0003-AUDIT-R7 尚未通过前保持 IPv6 自动脱敏关闭的既定安全要求。
- 原始报告与分享副本在服务层按独立字节缓冲区处理；仍需以真实报告哈希证据确认实际运行结果。

## 二、审计发现

### BLOCKER

#### B-01：历史记录路径校验只做字符串规范化，没有防御目录符号链接/目录联接

涉及：
- `src/WinDeviceInspector.Persistence/LocalScanHistoryStore.cs`
- `ResolveSafePathInsideRoot()`
- 历史记录删除路径

当前实现将 `rootDir + relativePath` 规范化后，使用字符串前缀判断是否位于根目录内。这只能拦截普通的 `..` 路径穿越，不能阻止根目录内部的目录符号链接或 NTFS Junction 指向根目录外部。

如果便携根目录中的某个子目录（例如 Reports 下的子目录）被替换为指向外部目录的 Junction/Symlink，形如 `Reports\\linked\\outside.txt` 的路径仍可能通过当前词法前缀检查；后续文件打开或 `File.Delete` 可能作用于根目录之外的目标。

**整改要求：**
1. 对路径中从 PortableRoot 到目标文件的每一级目录检查 ReparsePoint。
2. 对文件本身也检查 ReparsePoint。
3. 使用 Windows 最终路径/句柄解析验证真实目标仍处于允许根目录内；不能只依赖 `Path.GetFullPath` 字符串前缀。
4. 对报告打开、历史删除、索引恢复、Diff 文件读取统一使用同一安全路径验证。
5. 新增 Junction/Symlink 越界读取与删除测试；无法创建链接的环境必须明确标记测试未执行，不能用普通 `..` 测试代替。

在该问题修复并通过测试前，不批准正式发布。

### MAJOR

#### M-01：新增运行库扫描器会静默吞掉读取失败，导致采集完整性无法如实表达

涉及：
- `src/WinDeviceInspector.Collectors/WindowsSystem/RuntimeEnvironmentScanner.cs`
- `src/WinDeviceInspector.Collectors/WindowsSystem/WindowsSystemCollector.cs`

扫描器在注册表 Hive、Uninstall 子键、.NET 目录、Framework 注册表、DirectX、系统 DLL、PATH 工具链和时间戳读取等多处使用空 `catch { }`。扫描器只返回运行库列表，不返回错误集合或采集状态；`WindowsSystemCollector` 因而无法把这些失败加入 `CollectionErrorDetail`，最终可能在部分运行库未能读取时仍将 WindowsSystem 模块标记为 Success。

这违反项目既定原则：不可读取、权限不足和接口失败必须留下来源与错误证据，不能静默省略。

**整改要求：**
1. 将扫描结果改为包含 Items、Status、Errors 的结果对象，或以等价方式向 WindowsSystemCollector 传递所有错误。
2. 对每个注册表 Hive、目录扫描、工具链路径读取失败保留 API/路径来源、错误类型、错误码/原始消息。
3. 将可选功能缺失与读取失败区分为 Unsupported、NotFound、PermissionDenied、Unavailable 或 Partial。
4. 增加运行库扫描器单元测试，覆盖注册表缺失、拒绝访问、目录枚举失败、取消、版本为空、时间戳来源和多架构去重。
5. 确保模块整体状态能反映扫描器部分失败，不得在漏采时仍报告完整 Success。

#### M-02：UI 与用户明确指定的 Gemini 客户端风格不一致

用户要求的是参考 Google Gemini 桌面客户端的现代化工作台风格。TASK-0005 任务书据此要求左侧导航 + 右侧主工作区、卡片化布局、合理留白、圆角和现代视觉层级。

但当前代码与 UI 报告明确采用：
- WinRAR / Windows 设备管理器 / AIDA64 经典桌面工具风格；
- Menu + 28px ToolBar + 6 个顶部 TabControl + StatusBar；
- #F0F0F0 经典 Windows 底色、2px 小圆角、零阴影；
- 没有任务书要求的左侧主导航工作台布局。

这不是实现细节差异，而是没有按用户明确指定的 UI 方向交付。当前界面可能适合高密度技术用户，但不能据此宣称已满足 Gemini 风格 UI 验收。

**整改要求：**
1. 将主窗口调整为左侧导航栏 + 右侧工作区。
2. 采用 Gemini-inspired 的现代浅色视觉语言：柔和中性色、明显留白、圆角卡片、层级标题、统一图标与按钮状态。
3. 保留设备清单和诊断明细需要的信息密度，但不要以传统顶部 TabControl 作为整个应用的主导航。
4. About 可以是独立页面或清晰的关于窗口，但必须在文档中准确说明页面结构。
5. 提供真实运行截图，覆盖设备总览、诊断中心、设备清单、报告中心、历史记录、设置。
6. 所有页面与按钮必须仍然绑定真实功能，不允许只交付静态视觉稿。

#### M-03：交付报告与当前源码/EXE 版本信息不一致，审计材料未随最终提交同步更新

当前 HEAD 的提交已更新 `SHA256SUMS.txt` 和 Release Notes，用户提供的最新事实报告给出：
- 77/77 测试；
- EXE 65,374,308 bytes；
- EXE SHA-256 `7a5b699d81558730e7c3c49a45172e48e4f1df4bfa98e006703fc4eeff893ee3`。

但当前仓库中的以下报告仍保留旧数据：
- `TASK-0005-Final-Self-Audit.md`：75 项测试，旧 EXE 65,358,480 bytes / SHA-256 `8f45ef7a...`。
- `TASK-0005-Full-Implementation-Report.md`：75 项测试和旧 EXE 信息。
- `TASK-0005-Test-Report.md`：75 项测试。
- `TASK-0005-Validation-Matrix.md`：75 项测试和旧 EXE 信息。
- `TASK-0005-UI-Redesign-Report.md`：75 项测试和旧 EXE 信息。

因此，当前 `Final-Self-Audit` 不是对最新 HEAD/最新 EXE 的有效最终自审；SHA 清单更新了，但报告正文未同步。

**整改要求：**
1. 以当前最终源码和最终 EXE 为唯一版本基线。
2. 同步更新所有报告中的测试总数、分项目数量、EXE 大小、SHA-256、构建时间和 UI 描述。
3. 对所有文档重新生成 SHA256SUMS。
4. 最终自审必须引用最终 HEAD 和最终 EXE，不得保留旧构建产物信息。
5. 附上真实 dotnet build/test/publish 输出或 TRX/日志文件，便于独立复核。

### MINOR

#### m-01：报告 Diff 使用 HashSet 成员比较，无法正确识别重复行数量变化

涉及：`src/WinDeviceInspector.App/Views/ReportDiffWindow.xaml.cs`

当前逻辑使用 `HashSet<string>` 判断行是否存在，忽略行的重复次数和相对顺序。例如旧报告含两条完全相同的行，新报告只含一条时，当前实现仍可能将其判定为无差异。

**整改要求：**改为能保留重复行数量的序列差异算法（如 LCS/Myers），并增加重复行增删测试。文件读取失败或编码异常时应给出用户可理解的错误提示，不能让弹窗构造异常直接冒泡到 UI 线程。

#### m-02：运行库“安装/更新日期”字段混用了文件最后写入时间

涉及：`RuntimeEnvironmentScanner.ResolveDate()`

当注册表 InstallDate 缺失时，代码回退到 `File.GetLastWriteTime` 或 `Directory.GetLastWriteTime`，但 DTO 字段为 `InstallOrUpdateDate`。文件最后写入时间不等于软件安装日期或更新时间。

**整改要求：**保留 `FileTimestamp` / `DirectoryTimestamp` 来源，但在字段标签和报告中明确标记为“文件/目录最后写入日期（参考）”，不能显示成已确认安装日期。

#### m-03：报告中“零写入 API / 零副作用”表述过宽

软件本身会写入本地 TXT 报告、分享副本、历史索引和 `.wdi_config/settings.json`。准确表述应为“系统采集只读、不修改 Windows 系统设置；软件会按用户操作写入自己的报告和配置文件”。

## 三、NOT VERIFIED 项

1. **UAC 同意路径**：尚未完成真实 Windows 安全桌面人工点击验证。
2. **UAC 拒绝路径**：尚未完成真实点击“否”后继续普通用户模式的人工验证。
3. **ModuleDetailWindow**：未提供独立弹窗实测证据。
4. **ReportDiffWindow**：未提供独立弹窗实测证据；且其当前差异算法另有 m-01 缺陷。
5. **最终 EXE 实物**：当前 EXE 位于 Antigravity 本机路径且未入库，本审计环境无法读取二进制，因此不能独立复算其 SHA-256 或重新启动验证。
6. **构建/测试原始日志**：当前仓库提供了摘要报告，但未见与最新 77 项测试和最新 EXE 对应的完整控制台日志或 TRX 文件。
7. **Gemini 风格 UI 实际视觉效果**：当前源码显示为经典顶部菜单/工具栏/TabControl，不符合原要求；也未提供可复核的六页面实际截图。

## 四、修复优先级与最终放行条件

按以下顺序完成，不要再拆成大量小任务：

1. 修复 B-01 路径 Junction/Symlink 越界问题并增加真实测试。
2. 修复 M-01 运行库扫描器静默吞错及其状态/证据链。
3. 按 M-02 完成 Gemini-inspired 左侧导航 + 工作区 UI 重构。
4. 修复 m-01 Diff 算法及错误处理。
5. 修复 m-02 日期字段语义。
6. 全量 Release 构建、77 项以上测试及新增测试全部重新执行。
7. 重新生成最新 EXE，记录 SHA-256，并将二进制作为可访问的 GitHub Release 附件或提供可核验交付文件。
8. 更新全部报告与 SHA256SUMS。
9. 完成 UAC 同意/拒绝和两个新增窗口的真实人工点检，保留证据。
10. 提交最终自审，等待 ChatGPT 对修复提交和最终产物再次独立审计。

**当前审计结论：不批准正式发布。** 在 BLOCKER/MAJOR 项修复、报告同步、未验证人工项目完成之前，不得把当前版本标记为正式 v1.0.0 Release。可以保留为开发分支上的 Release Candidate，不得合并 main。

## 五、当前审计引用文件

- `src/WinDeviceInspector.Persistence/LocalScanHistoryStore.cs`
- `src/WinDeviceInspector.Collectors/WindowsSystem/RuntimeEnvironmentScanner.cs`
- `src/WinDeviceInspector.Collectors/WindowsSystem/WindowsSystemCollector.cs`
- `src/WinDeviceInspector.App/Views/MainWindow.xaml`
- `src/WinDeviceInspector.App/Themes/ModernTheme.xaml`
- `src/WinDeviceInspector.App/Views/ReportDiffWindow.xaml.cs`
- `DELIVERY/TASK-0005/TASK-0005-Final-Self-Audit.md`
- `DELIVERY/TASK-0005/TASK-0005-Test-Report.md`
- `DELIVERY/TASK-0005/TASK-0005-Validation-Matrix.md`
- `DELIVERY/TASK-0005/SHA256SUMS.txt`
