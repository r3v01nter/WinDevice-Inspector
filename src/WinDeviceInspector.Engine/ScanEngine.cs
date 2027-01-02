using System.Collections.Immutable;
using System.Diagnostics;
using WinDeviceInspector.Core.Classification;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Engine;

public sealed class ScanEngine : IScanEngine
{
    private static readonly TimeSpan CancellationGraceWindow = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// 若某次定制构造未注册全部采集器，用于按官方 15 章编号诚实标记 NotRun (NotImplementedInCurrentVersion)。
    /// 注：Ch01 采集器同时产出 Ch02/04/05，Ch15 由报告生成器自动汇总。
    /// </summary>
    public static readonly IReadOnlySet<string> FastTierModuleIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "basic_system_hardware",
        "gpu_info",
        "pnp_devices_drivers",
        "usb_topology",
        "storage_disks",
        "display_info",
        "network_diag"
    };

    public static int GetRecommendedConcurrency(ScanMode mode) => mode switch
    {
        ScanMode.Fast => 4,
        ScanMode.Full => 3,
        ScanMode.Deep => 2,
        _ => 2
    };

    private static readonly (string ModuleId, int Chapter, string Zh, string En)[] ExpectedChapterRegistry =
    [
        ("basic_system_hardware", 1, "计算机概述与核心硬件", "Computer Overview & Core Hardware"),
        ("gpu_info", 3, "显卡与显示适配器", "GPU & Display Adapters"),
        ("pnp_devices_drivers", 6, "PnP 设备与拓扑", "PnP Devices & Topology"),
        ("drivers_inventory", 7, "驱动信息", "Drivers"),
        ("storage_disks", 8, "存储设备与磁盘管理", "Storage & Disk Management"),
        ("display_info", 9, "显示器与音频设备", "Displays & Audio"),
        ("network_diag", 10, "网络与当前连接", "Network & Current Connections"),
        ("windows_settings", 11, "Windows 系统设置", "Windows System Configuration"),
        ("power_battery", 12, "电源配置与电池状态", "Power & Battery Status"),
        ("windows_security", 13, "Windows 安全状态", "Windows Security"),
        ("system_events", 14, "定向错误与事件记录", "Relevant Errors & Event Records")
    ];

    private readonly IScanConfirmationGate _confirmationGate;
    private readonly IReadOnlyList<IDiagnosticCollectorModule> _collectors;
    private readonly int _maxConcurrency;
    private readonly bool _useTierConcurrency;
    private readonly ISafeLogger? _logger;

    public ScanEngine(
        IScanConfirmationGate confirmationGate,
        IEnumerable<IDiagnosticCollectorModule> collectors,
        int maxConcurrency = 1,
        ISafeLogger? logger = null)
    {
        _confirmationGate = confirmationGate;
        _collectors = DeduplicateCollectors(collectors);
        _useTierConcurrency = maxConcurrency <= 0;
        _maxConcurrency = _useTierConcurrency ? 0 : Math.Clamp(maxConcurrency, 1, 4);
        _logger = logger;
    }

    private static IReadOnlyList<IDiagnosticCollectorModule> DeduplicateCollectors(IEnumerable<IDiagnosticCollectorModule> collectors)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<IDiagnosticCollectorModule>();
        foreach (var c in collectors)
        {
            if (seen.Add(c.ModuleId))
                list.Add(c);
        }
        return list;
    }

    public async Task<ScanRunOutcome> ExecuteAsync(
        ScanMode mode,
        IReadOnlySet<string>? selectedModuleIds,
        ExecutionPrivilegeLevel privilege,
        string portableRoot,
        string softwareVersion,
        IProgress<ScanProgressUpdate>? progress,
        CancellationToken cancellationToken,
        ElevationAttemptSummary? elevationSummary = null)
    {
        if (mode == ScanMode.Targeted && (selectedModuleIds is null || selectedModuleIds.Count == 0))
            return new ScanRunOutcome(CancelledByUser: true, Snapshot: null);

        var confirmed = await _confirmationGate.ConfirmScanAsync(mode, privilege, cancellationToken).ConfigureAwait(false);
        if (!confirmed)
            return new ScanRunOutcome(CancelledByUser: true, Snapshot: null);

        var effElevation = elevationSummary ?? ElevationAttemptSummary.Unknown(privilege);
        IReadOnlySet<string>? effSelected = mode switch
        {
            ScanMode.Targeted => selectedModuleIds,
            ScanMode.Fast => FastTierModuleIds,
            _ => selectedModuleIds
        };
        int effConcurrency = _useTierConcurrency ? GetRecommendedConcurrency(mode) : _maxConcurrency;
        var prevTier = ScanTierContext.CurrentTier.Value;
        ScanTierContext.CurrentTier.Value = mode;
        _logger?.Log("INFO", "ScanEngine", $"Starting {mode} scan with privilege={privilege}, elevation={effElevation.StatusName}, concurrency={effConcurrency}.");

        var startedLocal = DateTimeOffset.Now;
        var startedUtc = startedLocal.ToUniversalTime();
        var orderedResults = new ModuleExecutionResult[_collectors.Count];
        int completed = 0;
        int total = effSelected is not null
            ? _collectors.Count(c => effSelected.Contains(c.ModuleId))
            : _collectors.Count;

        try
        {
            if (effConcurrency <= 1)
            {
                for (int idx = 0; idx < _collectors.Count; idx++)
                {
                    orderedResults[idx] = await RunSingleCollectorAsync(
                        _collectors[idx], mode, effSelected, privilege, effElevation,
                        () => Interlocked.Increment(ref completed), total, progress, cancellationToken).ConfigureAwait(false);
                }
            }
            else
            {
                using var sem = new SemaphoreSlim(effConcurrency, effConcurrency);
                var tasks = new Task[_collectors.Count];
                for (int idx = 0; idx < _collectors.Count; idx++)
                {
                    var localIdx = idx;
                    var collector = _collectors[localIdx];
                    tasks[localIdx] = Task.Run(async () =>
                    {
                        await sem.WaitAsync(cancellationToken).ConfigureAwait(false);
                        try
                        {
                            orderedResults[localIdx] = await RunSingleCollectorAsync(
                                collector, mode, effSelected, privilege, effElevation,
                                () => Interlocked.Increment(ref completed), total, progress, cancellationToken).ConfigureAwait(false);
                        }
                        finally
                        {
                            sem.Release();
                        }
                    }, cancellationToken);
                }
                await Task.WhenAll(tasks).ConfigureAwait(false);
            }
        }
        finally
        {
            ScanTierContext.CurrentTier.Value = prevTier;
        }

        var results = orderedResults.Where(r => r is not null).ToList();

        // 若定制构造未注册部分章节，按官方 15 章编号诚实标记 NotRun (绝不伪装为 Success)
        var executedChapters = results.Select(r => r.ChapterNumber).ToHashSet();
        var stamp = DateTimeOffset.UtcNow;
        foreach (var (mid, ch, zh, en) in ExpectedChapterRegistry)
        {
            if (executedChapters.Contains(ch)) continue;
            results.Add(new ModuleExecutionResult
            {
                ModuleId = mid,
                ChapterNumber = ch,
                DisplayNameZh = zh,
                DisplayNameEn = en,
                Status = CollectionItemStatus.NotRun,
                NotRunReason = NotRunReason.NotImplementedInCurrentVersion,
                DataSource = "ScanEngine:NotRegistered",
                StartedAtUtc = stamp,
                EndedAtUtc = stamp,
                Privilege = privilege,
                ElevationSummary = effElevation,
                ExecutionState = "NotImplementedInCurrentVersion",
                Notes = ImmutableArray.Create("NOTE:NOT_IMPLEMENTED_CURRENT_VERSION")
            });
        }

        // 纯内存跨模块事实汇总（Ch01 芯片组/蓝牙摘要 + Ch10 VPN 近期失败联动，绝不改写原始证据或虚构数据）
        EnrichCrossModuleSummaries(results);

        var endedLocal = DateTimeOffset.Now;
        var basicDto = results.Select(r => r.ParsedData).OfType<BasicSystemSnapshotDto>().FirstOrDefault();
        var hostName = !string.IsNullOrWhiteSpace(basicDto?.ComputerName) ? basicDto.ComputerName : Environment.MachineName;

        var registry = BuildObjectIdRegistry(hostName, results);

        var criticalModule = results
            .Where(static r => r.Status != CollectionItemStatus.NotRun)
            .OrderByDescending(static r => r.DurationMs)
            .FirstOrDefault();
        long collectionMs = Math.Max(0L, (long)(endedLocal - startedLocal).TotalMilliseconds);

        var snapshot = new DiagnosticScanSnapshot
        {
            ScanId = Guid.NewGuid(),
            ScanMode = mode,
            ComputerName = hostName,
            SoftwareVersion = softwareVersion,
            StartedAtLocal = startedLocal,
            EndedAtLocal = endedLocal,
            TimeZoneId = TimeZoneInfo.Local.Id,
            UtcOffset = startedLocal.Offset,
            StartedAtUtc = startedUtc,
            EndedAtUtc = endedLocal.ToUniversalTime(),
            Privilege = privilege,
            ElevationSummary = effElevation,
            PortableRoot = portableRoot,
            ModuleResults = results.ToImmutableArray(),
            ObjectIds = registry,
            StageTimings = new ScanStageTimings(null, null, collectionMs, null),
            CriticalPathModuleId = criticalModule?.ModuleId,
            CriticalPathDurationMs = criticalModule?.DurationMs,
            TierName = mode.ToString()
        };

        _logger?.Log("INFO", "ScanEngine", $"Completed {mode} scan in {snapshot.DurationMs} ms with {results.Count} module results.");
        return new ScanRunOutcome(CancelledByUser: false, Snapshot: snapshot);
    }

    private static void EnrichCrossModuleSummaries(List<ModuleExecutionResult> results)
    {
        var pnp = results.Select(r => r.ParsedData).OfType<PnpDevicesSnapshotDto>().FirstOrDefault();
        var evts = results.Select(r => r.ParsedData).OfType<TargetedEventsSnapshotDto>().FirstOrDefault();

        // 1. Enrich BasicSystemSnapshotDto (Ch01) ChipsetSummary & BluetoothSummary from PnP inventory
        if (pnp is not null && !pnp.Devices.IsEmpty)
        {
            var basicIdx = results.FindIndex(r => r.ParsedData is BasicSystemSnapshotDto);
            if (basicIdx >= 0 && results[basicIdx].ParsedData is BasicSystemSnapshotDto basic)
            {
                var needChipset = string.IsNullOrWhiteSpace(basic.ChipsetSummary);
                var needBt = string.IsNullOrWhiteSpace(basic.BluetoothSummary);
                if (needChipset || needBt)
                {
                    var chipsetSummary = needChipset ? SummarizeChipsetFromPnp(pnp) : basic.ChipsetSummary;
                    var btSummary = needBt ? SummarizeBluetoothFromPnp(pnp) : basic.BluetoothSummary;
                    results[basicIdx] = results[basicIdx] with
                    {
                        ParsedData = basic with
                        {
                            ChipsetSummary = chipsetSummary,
                            BluetoothSummary = btSummary
                        }
                    };
                }
            }
        }

        // 2. Enrich NetworkSnapshotDto (Ch10) RecentVpnFailures from Ch14 vpn_failures topic
        if (evts is not null && !evts.Topics.IsEmpty)
        {
            var vpnTopic = evts.Topics.FirstOrDefault(t =>
                string.Equals(t.TopicKey, "vpn_failures", StringComparison.OrdinalIgnoreCase));
            if (vpnTopic is not null && !vpnTopic.Events.IsEmpty)
            {
                var netIdx = results.FindIndex(r => r.ParsedData is NetworkSnapshotDto);
                if (netIdx >= 0 && results[netIdx].ParsedData is NetworkSnapshotDto net && net.RecentVpnFailures.IsEmpty)
                {
                    results[netIdx] = results[netIdx] with
                    {
                        ParsedData = net with { RecentVpnFailures = vpnTopic.Events }
                    };
                }
            }
        }
    }

    private static string SummarizeChipsetFromPnp(PnpDevicesSnapshotDto pnp)
    {
        var matched = pnp.Devices
            .Where(d => !string.IsNullOrWhiteSpace(d.Name) && IsChipsetDevice(d))
            .Select(d => d.Name!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (matched.Count == 0)
            return "None detected in PnP inventory";

        var preview = string.Join("; ", matched.Take(3));
        return matched.Count > 3
            ? $"{preview} (+{matched.Count - 3} more, {matched.Count} total)"
            : $"{preview} ({matched.Count} total)";
    }

    private static bool IsChipsetDevice(PnpDeviceRecord d)
    {
        var cls = d.ClassName ?? string.Empty;
        var cat = d.Category ?? string.Empty;
        if (!cls.Equals("System", StringComparison.OrdinalIgnoreCase) &&
            !cat.Equals("Chipset", StringComparison.OrdinalIgnoreCase) &&
            !cat.Equals("System", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var name = d.Name ?? string.Empty;
        return name.Contains("Chipset", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("SMBus", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("LPC", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("PCH", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Host Bridge", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Management Engine", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("PCI Express Root", StringComparison.OrdinalIgnoreCase);
    }

    private static string SummarizeBluetoothFromPnp(PnpDevicesSnapshotDto pnp)
    {
        var matched = pnp.Devices
            .Where(IsBluetoothDevice)
            .ToList();

        if (matched.Count == 0)
            return "None detected in PnP inventory";

        int presentCount = matched.Count(d => d.IsPresent == true);
        var names = matched
            .Where(d => !string.IsNullOrWhiteSpace(d.Name))
            .Select(d => d.Name!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(3)
            .ToList();

        var preview = names.Count > 0 ? string.Join("; ", names) : "Unnamed Bluetooth device";
        return $"{presentCount}/{matched.Count} present: {preview}";
    }

    private static bool IsBluetoothDevice(PnpDeviceRecord d)
    {
        if (string.Equals(d.ClassName, "Bluetooth", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(d.Category, "Bluetooth", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var id = d.DeviceInstanceId ?? string.Empty;
        return id.StartsWith(@"BTH\", StringComparison.OrdinalIgnoreCase) ||
               id.StartsWith(@"BTHENUM\", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<ModuleExecutionResult> RunSingleCollectorAsync(
        IDiagnosticCollectorModule collector,
        ScanMode mode,
        IReadOnlySet<string>? selectedModuleIds,
        ExecutionPrivilegeLevel privilege,
        ElevationAttemptSummary elevation,
        Func<int> incrementCompleted,
        int total,
        IProgress<ScanProgressUpdate>? progress,
        CancellationToken cancellationToken)
    {
        if ((mode == ScanMode.Targeted || mode == ScanMode.Fast) && selectedModuleIds is not null && !selectedModuleIds.Contains(collector.ModuleId))
        {
            var nowUtc = DateTimeOffset.UtcNow;
            bool isTierSkip = mode == ScanMode.Fast;
            return new ModuleExecutionResult
            {
                ModuleId = collector.ModuleId,
                ChapterNumber = collector.ChapterNumber,
                DisplayNameZh = collector.DisplayNameZh,
                DisplayNameEn = collector.DisplayNameEn,
                Status = CollectionItemStatus.NotRun,
                NotRunReason = isTierSkip ? NotRunReason.SkippedByScanTier : NotRunReason.SkippedByTargetedFilter,
                DataSource = "ScanEngine",
                StartedAtUtc = nowUtc,
                EndedAtUtc = nowUtc,
                Privilege = privilege,
                ElevationSummary = elevation,
                ExecutionState = isTierSkip ? "SkippedByFastTier" : "SkippedByTargetedFilter",
                Notes = ImmutableArray.Create(isTierSkip ? "NOTE:FAST_TIER_SKIPPED" : "NOTE:TARGETED_NOT_SELECTED")
            };
        }

        cancellationToken.ThrowIfCancellationRequested();
        progress?.Report(new ScanProgressUpdate(collector.ModuleId, collector.DisplayNameZh, 0, total, "Collecting"));

        var modStart = DateTimeOffset.UtcNow;
        var sw = Stopwatch.StartNew();
        // Give the collector a small outer grace margin past DefaultTimeout so internal deadline-bounded
        // clients can finish returning Partial results with honest Detached metadata before the engine aborts.
        var outerGraceMs = Math.Clamp(collector.DefaultTimeout.TotalMilliseconds * 0.25, 500.0, 2000.0);
        var outerTimeout = collector.DefaultTimeout + TimeSpan.FromMilliseconds(outerGraceMs);
        using var timeoutCts = new CancellationTokenSource(outerTimeout);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        var moduleTask = Task.Factory.StartNew(
            () => collector.CollectAsync(privilege, linkedCts.Token),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default).Unwrap();

        ModuleExecutionResult result;
        try
        {
            var res = await moduleTask.WaitAsync(linkedCts.Token).ConfigureAwait(false);
            sw.Stop();
            result = res with
            {
                ExecutionState = res.ExecutionState ?? "Completed",
                ElevationSummary = res.ElevationSummary ?? elevation
            };
        }
        catch (ScanOperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
        {
            await Task.WhenAny(moduleTask, Task.Delay(CancellationGraceWindow)).ConfigureAwait(false);
            sw.Stop();
            var innerDetached = await FindInnerDetachedExceptionAsync(ex, moduleTask).ConfigureAwait(false);
            var stillRunning = innerDetached is not null || !moduleTask.IsCompleted;
            if (!moduleTask.IsCompleted)
                ObserveDetachedFaults(moduleTask);

            var actualState = stillRunning ? "DetachedBackgroundWorkerStillRunning" : "CooperativelyCancelled";
            var innerDetail = innerDetached is not null ? $" Inner: {innerDetached.Message}" : string.Empty;
            var cancelMsg = stillRunning
                ? $"User cancelled scan while module '{collector.ModuleId}' was running ({sw.ElapsedMilliseconds} ms elapsed), but the isolated background worker did not respond to cancellation and remains detached/running (not falsely marked as stopped).{innerDetail}"
                : $"User cancelled scan during module '{collector.ModuleId}' after {sw.ElapsedMilliseconds} ms; worker stopped cooperatively.";

            throw new ScanOperationCanceledException(cancelMsg, collector.ModuleId, stillRunning, actualState, sw.ElapsedMilliseconds, cancellationToken);
        }
        catch (OperationCanceledException ex)
        {
            await Task.WhenAny(moduleTask, Task.Delay(CancellationGraceWindow)).ConfigureAwait(false);
            sw.Stop();
            var innerDetached = await FindInnerDetachedExceptionAsync(ex, moduleTask).ConfigureAwait(false);
            var stillRunning = innerDetached is not null || !moduleTask.IsCompleted;
            if (!moduleTask.IsCompleted)
                ObserveDetachedFaults(moduleTask);

            var actualState = stillRunning ? "DetachedBackgroundWorkerStillRunning" : "CooperativelyStoppedAfterTimeout";
            var innerDetail = innerDetached is not null ? $" Inner: {innerDetached.Message}" : string.Empty;
            var rawTimeoutMessage = stillRunning
                ? $"Module '{collector.ModuleId}' exceeded timeout of {collector.DefaultTimeout.TotalSeconds:F2}s (elapsed {sw.ElapsedMilliseconds} ms). Isolated background worker did not respond to cancellation and remains detached/running in background; not falsely marked as cancelled.{innerDetail}"
                : $"Module '{collector.ModuleId}' exceeded timeout of {collector.DefaultTimeout.TotalSeconds:F2}s (elapsed {sw.ElapsedMilliseconds} ms) and stopped cooperatively.{innerDetail}";

            result = new ModuleExecutionResult
            {
                ModuleId = collector.ModuleId,
                ChapterNumber = collector.ChapterNumber,
                DisplayNameZh = collector.DisplayNameZh,
                DisplayNameEn = collector.DisplayNameEn,
                Status = CollectionItemStatus.Failed,
                DataSource = "ScanEngine:Timeout",
                StartedAtUtc = modStart,
                EndedAtUtc = DateTimeOffset.UtcNow,
                Privilege = privilege,
                ElevationSummary = elevation,
                ExecutionState = actualState,
                Errors = ImmutableArray.Create(new CollectionErrorDetail
                {
                    DataSource = collector.ModuleId,
                    ErrorCode = stillRunning ? "MODULE_TIMEOUT_DETACHED" : "MODULE_TIMEOUT",
                    RawErrorMessage = rawTimeoutMessage,
                    ExceptionType = nameof(TimeoutException)
                }),
                Notes = ImmutableArray.Create($"NOTE:TIMEOUT_EXECUTION_STATE|{actualState}|{sw.ElapsedMilliseconds}")
            };
        }
        catch (Exception ex)
        {
            sw.Stop();
            var mapped = NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, ex);
            result = new ModuleExecutionResult
            {
                ModuleId = collector.ModuleId,
                ChapterNumber = collector.ChapterNumber,
                DisplayNameZh = collector.DisplayNameZh,
                DisplayNameEn = collector.DisplayNameEn,
                Status = mapped,
                DataSource = collector.ModuleId,
                StartedAtUtc = modStart,
                EndedAtUtc = DateTimeOffset.UtcNow,
                Privilege = privilege,
                ElevationSummary = elevation,
                ExecutionState = "Faulted",
                Errors = ImmutableArray.Create(new CollectionErrorDetail
                {
                    DataSource = collector.ModuleId,
                    ErrorCode = "UNHANDLED_MODULE_EXCEPTION",
                    RawErrorMessage = ex.Message,
                    ExceptionType = ex.GetType().FullName,
                    HResult = ex.HResult,
                    StackTrace = ex.StackTrace
                })
            };
        }

        var done = incrementCompleted();
        progress?.Report(new ScanProgressUpdate(collector.ModuleId, collector.DisplayNameZh, done, total, "Done"));
        return result;
    }

    private static ObjectIdRegistry BuildObjectIdRegistry(string hostName, IReadOnlyList<ModuleExecutionResult> results)
    {
        var reg = new ObjectIdRegistry();
        reg.Register("SYS", 1, $"host:{hostName}", hostName);

        var basic = results.Select(r => r.ParsedData).OfType<BasicSystemSnapshotDto>().FirstOrDefault();
        if (basic is not null)
        {
            if (!string.IsNullOrWhiteSpace(basic.CpuName))
                reg.Register("CPU", 2, $"cpu:{basic.CpuName}", basic.CpuName);
            if (!string.IsNullOrWhiteSpace(basic.BaseboardProduct) || !string.IsNullOrWhiteSpace(basic.BaseboardManufacturer))
                reg.Register("MB", 4, $"mb:{basic.BaseboardManufacturer}|{basic.BaseboardProduct}", $"{basic.BaseboardManufacturer} {basic.BaseboardProduct}".Trim());
            for (int i = 0; i < basic.MemoryModules.Length; i++)
            {
                var dimm = basic.MemoryModules[i];
                reg.Register("RAM", 5, $"ram:{dimm.DeviceLocator ?? i.ToString()}|{dimm.BankLabel}", dimm.DeviceLocator ?? $"DIMM-{i + 1}");
            }
        }

        var gpu = results.Select(r => r.ParsedData).OfType<GpuSnapshotDto>().FirstOrDefault();
        if (gpu is not null)
        {
            foreach (var a in gpu.Adapters)
                reg.Register("GPU", 3, $"gpu:{a.PnpDeviceId ?? a.Name ?? Guid.NewGuid().ToString("N")}", a.Name ?? "GPU");
        }

        var pnp = results.Select(r => r.ParsedData).OfType<PnpDevicesSnapshotDto>().FirstOrDefault();
        if (pnp is not null)
        {
            foreach (var d in pnp.Devices)
                reg.Register("DEV", 6, d.DeviceInstanceId ?? d.Name ?? Guid.NewGuid().ToString("N"), d.Name ?? "PnPDevice");
        }

        var usb = results.Select(r => r.ParsedData).OfType<UsbTopologySnapshotDto>().FirstOrDefault();
        if (usb is not null)
        {
            foreach (var u in usb.HostControllers.Concat(usb.Hubs).Concat(usb.Devices))
                reg.Register("DEV", 6, u.DeviceInstanceId ?? u.Name ?? Guid.NewGuid().ToString("N"), u.Name ?? "UsbNode", subPrefix: "USB");
        }

        var drv = results.Select(r => r.ParsedData).OfType<DriverSnapshotDto>().FirstOrDefault();
        if (drv is not null)
        {
            foreach (var d in drv.Drivers)
            {
                var devRef = !string.IsNullOrWhiteSpace(d.DeviceInstanceId) ? reg.FindByIdentity("DEV", d.DeviceInstanceId) : null;
                reg.Register("DRV", 7, $"drv:{d.DeviceInstanceId ?? d.InfName ?? d.DeviceName ?? Guid.NewGuid().ToString("N")}",
                    d.InfName ?? d.DeviceName ?? "Driver",
                    crossRefs: devRef is null ? null : [devRef]);
            }
        }

        var storage = results.Select(r => r.ParsedData).OfType<StorageSnapshotDto>().FirstOrDefault();
        if (storage is not null)
        {
            foreach (var d in storage.PhysicalDisks)
                reg.Register("DISK", 8, $"disk:{d.DiskNumber?.ToString() ?? d.SerialNumber ?? d.Model ?? Guid.NewGuid().ToString("N")}", d.Model ?? d.FriendlyName ?? "Disk");
            foreach (var p in storage.Partitions)
                reg.Register("DISK", 8, $"part:{p.DiskNumber}:{p.PartitionNumber}:{p.OffsetBytes}", $"Disk{p.DiskNumber}-P{p.PartitionNumber}", subPrefix: "P");
            foreach (var v in storage.Volumes)
                reg.Register("DISK", 8, $"vol:{v.VolumePath ?? v.DriveLetter ?? Guid.NewGuid().ToString("N")}", v.DriveLetter ?? v.VolumePath ?? "Volume", subPrefix: "V");
        }

        var disp = results.Select(r => r.ParsedData).OfType<DisplaySnapshotDto>().FirstOrDefault();
        if (disp is not null)
        {
            foreach (var d in disp.Displays)
                reg.Register("DEV", 9, $"dsp:{d.PnpInstanceId ?? d.DisplayDeviceName ?? Guid.NewGuid().ToString("N")}", d.MonitorFriendlyName ?? d.DisplayDeviceName ?? "Display", subPrefix: "DSP");
        }

        var aud = results.Select(r => r.ParsedData).OfType<AudioSnapshotDto>().FirstOrDefault();
        if (aud is not null)
        {
            foreach (var e in aud.Endpoints)
                reg.Register("DEV", 9, $"aud:{e.EndpointId ?? e.FriendlyName ?? Guid.NewGuid().ToString("N")}", e.FriendlyName ?? "AudioEndpoint", subPrefix: "AUD");
        }

        var net = results.Select(r => r.ParsedData).OfType<NetworkSnapshotDto>().FirstOrDefault();
        if (net is not null)
        {
            foreach (var a in net.Adapters)
                reg.Register("NET", 10, $"nic:{a.InterfaceIndex?.ToString() ?? a.Name ?? Guid.NewGuid().ToString("N")}", a.Name ?? "Adapter");
            foreach (var v in net.VpnConnections)
                reg.Register("NET", 10, $"vpn:{v.Name ?? Guid.NewGuid().ToString("N")}", v.Name ?? "VPN", subPrefix: "VPN");
        }

        if (results.Any(r => r.ParsedData is WindowsSystemSnapshotDto))
            reg.Register("WIN", 11, "win:system", "Windows System Configuration");
        if (results.Any(r => r.ParsedData is PowerAndBatterySnapshotDto))
            reg.Register("PWR", 12, "pwr:power", "Power Management");
        if (results.Any(r => r.ParsedData is WindowsSecuritySnapshotDto))
            reg.Register("SEC", 13, "sec:security", "Windows Security");

        var evts = results.Select(r => r.ParsedData).OfType<TargetedEventsSnapshotDto>().FirstOrDefault();
        if (evts is not null)
        {
            foreach (var topic in evts.Topics)
            {
                foreach (var ev in topic.Events)
                    reg.Register("EVT", 14, $"evt:{ev.Channel}:{ev.RecordId?.ToString() ?? Guid.NewGuid().ToString("N")}", $"{ev.ProviderName}/{ev.EventId}");
            }
        }

        return reg;
    }

    private static async Task<ScanOperationCanceledException?> FindInnerDetachedExceptionAsync(Exception caughtEx, Task moduleTask)
    {
        if (caughtEx is ScanOperationCanceledException direct && direct.UnderlyingWorkerStillRunning)
            return direct;
        if (caughtEx.InnerException is ScanOperationCanceledException nested && nested.UnderlyingWorkerStillRunning)
            return nested;

        if (moduleTask.IsCompleted)
        {
            try { await moduleTask.ConfigureAwait(false); }
            catch (ScanOperationCanceledException soc) when (soc.UnderlyingWorkerStillRunning) { return soc; }
            catch (OperationCanceledException) { /* Caller already handling timeout/cancellation. */ }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Detached worker check ignored {ex.GetType().Name}: {ex.Message}"); }
        }
        return null;
    }

    private static void ObserveDetachedFaults(Task task)
    {
        _ = task.ContinueWith(
            static t => _ = t.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }
}
