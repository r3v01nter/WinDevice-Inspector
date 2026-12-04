# TASK-0002 Stage D MVP｜完整文件清单与 SHA-256

- **交付分支**：`delivery/TASK-0002-StageD-MVP`（经 Windows 11 x64 本机真实编译、测试、发布与冒烟回填）
- **基线 Commit**：`fee1aca9e3fad1c08c5dca92a9a7c200a04e0bf1`（目标分支 `delivery/TASK-0002-StageD-MVP`）
- **源码与测试文件总数**：37 份（另附本清单与 `SHA256SUMS.txt`）

| 相对路径 | 模块 | 类型 | 字节数 | SHA-256 | 说明 |
| :--- | :---: | :---: | :---: | :--- | :--- |
| `.editorconfig` | Solution | Config | 191 | `0941d7e0ad1001bcc02ff32217dc0a2b2b45d3b46d340a5d3c6b880ba9a8425d` | 统一编码与格式配置 |
| `Directory.Build.props` | Solution | MSBuild | 212 | `78b785a5cb4808cec49e7357ca9ed7d700ac5d366428fba3b23631c979c195f2` | 统一 .NET 10 编译配置 |
| `WinDeviceInspector.sln` | Solution | Solution | 6337 | `cdaf88525b88113a2f2e21c24de222e22fef2679dbac9336fa26a7c47190d8ab` | 根目录解决方案：6 源码项目 + 3 测试项目 |
| `src/WinDeviceInspector.App/App.xaml` | App | XAML | 213 | `ef067d222e9f19823d2affd9d8dedba99e7e0fd002cc3bb8cb106cc0c347bcfd` | WPF Application 入口（在 OnStartup 中执行 R3-01 提权引导） |
| `src/WinDeviceInspector.App/App.xaml.cs` | App | C# | 1020 | `48a35635bc5e8ed48af2ee59daeb9dc7bb9b2648ffbff5a04d4b02a888f15c92` | WPF OnStartup：提权成功旧进程退出，取消/失败无缝降级启动主窗口 |
| `src/WinDeviceInspector.App/Properties/PublishProfiles/PortableWinX64.pubxml` | App | PublishProfile | 723 | `d1afbe347759cf3b8d4e0cfb43c13115fc772c2cf98af53bc04fbe18f4c6a3e2` | D-08 Self-Contained win-x64 单文件便携发布配置 |
| `src/WinDeviceInspector.App/Startup/ElevationBootstrapper.cs` | App | C# | 3558 | `716c326dcb24f7f1cc258c4d934e55660ec9534bfbef258eef9b8aebdaf3375d` | D-02 默认主动 UAC 提权（ArgumentList + 1223 降级 + 失败独立记录） |
| `src/WinDeviceInspector.App/ViewModels/MainViewModel.cs` | App | C# | 5852 | `938672617d8fb3659431faa25220217acb7c43ad48813c0966a8875ea1345557` | D-01 WPF MainViewModel（跟随系统语言 + 手动切换 + 真实扫描与回退保存） |
| `src/WinDeviceInspector.App/Views/MainWindow.xaml` | App | XAML | 2357 | `7e588b9b16127b67c1818f3bdee17aa8353fdbd5fa1f003b669c6a9311911327` | WPF 主窗口：语言切换、权限与便携路径横幅、全面/专项扫描、真实进度表 |
| `src/WinDeviceInspector.App/Views/MainWindow.xaml.cs` | App | C# | 3448 | `e45686ec7f33fd78e314800777a5d430b1ef54e4245725f99590299f30e2a460` | WPF 主窗口代码后置：扫描确认门禁与只读介质回退保存框 |
| `src/WinDeviceInspector.App/WinDeviceInspector.App.csproj` | App | Project | 947 | `918301ff05ee84411660814e13cfced5ce634512730581470d9d5b5332efcab5` | WPF 便携桌面主程序（组合根，强制 asInvoker） |
| `src/WinDeviceInspector.App/app.manifest` | App | Manifest | 465 | `1621d7f7138fe5b5d4d49e61746ccce694d39aefd010c8a1ec8bef0f74f11da0` | 强制 asInvoker，配合启动主动 UAC 提权与拒绝降级 |
| `src/WinDeviceInspector.Collectors/SystemInfo/BasicSystemAndHardwareCollector.cs` | Collectors | C# | 7915 | `077641e2e526ead904059762fedf93c55be2dbda077d715cb71b4eee15c2ba2e` | D-06 真实基础硬件与系统采集模块 |
| `src/WinDeviceInspector.Collectors/SystemInfo/INativeSystemQueryClient.cs` | Collectors | C# | 382 | `3322d389c43408cc0805c47ddcad2e3caa8cbd9d97541977388bcd7f9c14f508` | 原生系统与 CIM 查询抽象接口（支持离线测试与真机实现分离） |
| `src/WinDeviceInspector.Collectors/SystemInfo/WindowsCimSystemQueryClient.cs` | Collectors | C# | 1418 | `c86ad06695838be66ca90eb5576a9d14fcb237b17590097fe5b3e614aaa5c15c` | D-06 真实 Windows 只读 CIM/WMI 查询客户端 |
| `src/WinDeviceInspector.Collectors/WinDeviceInspector.Collectors.csproj` | Collectors | Project | 486 | `15258cba739cb0578d85a5fa5cae0273d33c923b040b8d85ccffbad500a99a85` | Windows 原生只读采集模块（CIM/WMI + 原生系统接口） |
| `src/WinDeviceInspector.Core/Classification/NativeErrorClassifier.cs` | Core | C# | 4545 | `ce00da1bd0f1773f18557c8f59ac232bf8d182b45ea26cfbc59c16bbfc7fe651` | R2-01 与 R3-02 分 API 命名空间原生错误分类器 |
| `src/WinDeviceInspector.Core/Interfaces/CoreInterfaces.cs` | Core | C# | 1636 | `b35307ffbace30ecdf7b7bed7457f6183490a73085d8a6dabbc94de9138b9701` | 核心接口契约（采集模块、引擎、确认门禁、TXT 报告器、便携存储） |
| `src/WinDeviceInspector.Core/Models/CollectionStatusModels.cs` | Core | C# | 866 | `74a705ccb8c6b96425329eeada3c5ac1f4a7cae7d18edd8b359532f84b15b572` | 统一 7 态枚举、权限枚举、扫描模式、语言枚举与完整错误元数据 |
| `src/WinDeviceInspector.Core/Models/RawEvidenceModels.cs` | Core | C# | 5331 | `f1bad10a97027132d2067002f3674969821c9cd6a1c3b19d1e2085abfb1f530a` | R3-04 强化无损原始数据模型（ImmutableArray<byte> + 机器可读不可用原因） |
| `src/WinDeviceInspector.Core/Models/ScanSnapshotModels.cs` | Core | C# | 3525 | `5497ba2195b13a1af0c77a496702c634ef7ba5dbd8642516f6f53158eb47f160` | 扫描快照、模块执行结果、基础硬件 DTO 与便携路径模型 |
| `src/WinDeviceInspector.Core/WinDeviceInspector.Core.csproj` | Core | Project | 245 | `b9c7731727def4a643d044a880e89911bf1f997020d350424a0ea08c2072caaa` | 纯领域模型、7态、无损原始数据、多源错误映射与接口（零 WPF/Win32/IO 依赖） |
| `src/WinDeviceInspector.Engine/ScanEngine.cs` | Engine | C# | 8681 | `f562695b11b5eeca58e048b133f1053caa9bcec7f666dc24333664a982327b4a` | D-05 扫描调度引擎：确认门禁、单模块超时/取消/异常隔离、未实现模块显式 NotExecuted |
| `src/WinDeviceInspector.Engine/WinDeviceInspector.Engine.csproj` | Engine | Project | 371 | `3b75f2cba82c0d881fc12f8cc415e81e7abe692f3e4aaf1ccc7de4182bb168be` | 扫描调度引擎：隔离、超时、取消、全面/专项编排 |
| `src/WinDeviceInspector.Persistence/PortableReportStore.cs` | Persistence | C# | 5225 | `e440175c773a57976ca4a10ca2d00002d19fc4fcd03931b19624723f140a4fa7` | D-03 U 盘路径识别 + D-04 Reports 目录探测、空间检查、只读回退与原子写入 |
| `src/WinDeviceInspector.Persistence/WinDeviceInspector.Persistence.csproj` | Persistence | Project | 381 | `63edc1c878741f232eb83aadcffaf8f1786e92a994cdcdecbc765ea1ba8bed18` | 独立持久化项目：U 盘路径识别、Reports 探测、只读/满盘另选路径与原子写入 |
| `src/WinDeviceInspector.Reporting.Txt/BilingualTxtReportGenerator.cs` | Reporting.Txt | C# | 10046 | `0ea27c60cced9fc00a3c448d58d8345ee4cda2c5f2560761f563b66ab8676fc6` | D-07 双语 14 章 TXT 报告生成器（UTF-8 with BOM + 纯 CRLF + 语言一致） |
| `src/WinDeviceInspector.Reporting.Txt/WinDeviceInspector.Reporting.Txt.csproj` | Reporting.Txt | Project | 385 | `ec279bb9697c8815727d336c5e746901cc0a753b80a23f42ba28e9dedeee1165` | 双语 14 章 TXT 正式报告生成器（UTF-8 with BOM + CRLF） |
| `stageD_delivery_docs/TASK-0002_StageD_执行记录与完成回执.md` | Docs | Markdown | 2206 | `367ba9607dd5a4c16754dd66466b661347ff0ea585442eff8966f58b80ec564e` | Stage D 完成回执 |
| `stageD_delivery_docs/TASK-0002_StageD_未完成项目与已知问题清单.md` | Docs | Markdown | 2826 | `0d4ecdc488ec7c465c17fcbb0f9dbf2233c4c4559acf6cb5750edb975087a815` | 未完成项与已知问题清单 |
| `stageD_delivery_docs/TASK-0002_StageD_构建与测试日志_NotRun.md` | Docs | Markdown | 7032 | `c7ae8b092249e98875c051c632bca99a814e2147f854a91b807c99a6dd865c68` | D-T01 至 D-T14 测试台账与 Windows 11 x64 真实日志回填 |
| `tests/WinDeviceInspector.Collectors.Tests/BasicCollectorStubTests.cs` | Tests | C# | 1483 | `85c7480150231a7f8952fa39a7b1903978bbc6be50a1890cb62935cc6a3ac534` | Collectors 离线桩测试（验证局部权限拒绝降级与原始错误保留） |
| `tests/WinDeviceInspector.Collectors.Tests/WinDeviceInspector.Collectors.Tests.csproj` | Tests | Project | 857 | `a3898661db3d5d9619b268193d5a5fdbea6218f0f80f2b5e17502a44e3380f93` | Collectors 离线桩与真机基础采集测试项目 |
| `tests/WinDeviceInspector.Core.Tests/ErrorAndRawEvidenceTests.cs` | Tests | C# | 3020 | `0662eb377304b3e3a87ed75b1348d93c5d60367c1b80c94e53b151fcf20a439a` | Core + Engine 单测（R2-01/R3-02/R3-04/扫描确认与 NotExecuted） |
| `tests/WinDeviceInspector.Core.Tests/WinDeviceInspector.Core.Tests.csproj` | Tests | Project | 841 | `c54907ceda6642966743cedd271246226ba61c4e2c189ea848d96474dadd627d` | Core + Engine xUnit 测试项目 |
| `tests/WinDeviceInspector.ReportingAndPersistence.Tests/TxtAndPortableStoreTests.cs` | Tests | C# | 3159 | `2d1d8046ca61e7d8e1539ebb1af00e88998405a9e1e1fd42a802763396f84f49` | D-T12 TXT BOM/CRLF 与 14 章字节级断言 + U 盘路径优先级测试 |
| `tests/WinDeviceInspector.ReportingAndPersistence.Tests/WinDeviceInspector.ReportingAndPersistence.Tests.csproj` | Tests | Project | 969 | `1905cae3b11ea23b21b262e77ad1cd20f8e982d58a316e1f56f37d0a9d8035f7` | Reporting.Txt + Persistence xUnit 测试项目 |
