using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.InteropServices;
using WinDeviceInspector.Core.Classification;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.SystemInfo;

/// <summary>
/// D-06 真实基础扫描模块：采集 Windows 版本/Build、计算机名、CPU、总内存、主板/BIOS、架构与权限。
/// 全程在后台隔离异步执行，不阻塞 WPF UI 线程；无法读取或超时字段如实记录状态、耗时与原始错误。
/// </summary>
public sealed class BasicSystemAndHardwareCollector : IDiagnosticCollectorModule
{
    private static readonly TimeSpan PerQueryTimeout = TimeSpan.FromSeconds(6);
    private readonly INativeSystemQueryClient _client;

    public BasicSystemAndHardwareCollector(INativeSystemQueryClient client)
    {
        _client = client;
    }

    public string ModuleId => "basic_system_hardware";
    public int ChapterNumber => 1;
    public string DisplayNameZh => "基础系统与核心硬件（OS/CPU/主板/BIOS/内存）";
    public string DisplayNameEn => "Basic System & Core Hardware (OS/CPU/Board/BIOS/Memory)";
    public TimeSpan DefaultTimeout => TimeSpan.FromSeconds(20);

    public async Task<ModuleExecutionResult> CollectAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var startedUtc = DateTimeOffset.UtcNow;

        var rawFields = ImmutableArray.CreateBuilder<RawEvidenceField>();
        var errors = ImmutableArray.CreateBuilder<CollectionErrorDetail>();
        var notes = ImmutableArray.CreateBuilder<string>();
        var statuses = new List<CollectionItemStatus>();
        bool anyDetachedWorker = false;

        var computerName = _client.GetComputerName();
        var arch = _client.GetOsArchitecture();
        rawFields.Add(RawEvidenceField.FromString("ComputerName", "System.String", computerName, source: "Environment.MachineName"));
        rawFields.Add(RawEvidenceField.FromString("OSArchitecture", "System.String", arch, source: "RuntimeInformation.OSArchitecture"));

        async Task<CimQueryOutcome> RunCimAsync(string cls, string[] props)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var res = await _client.QuerySingleClassAsync(cls, props, PerQueryTimeout, cancellationToken).ConfigureAwait(false);

            if (res.TimedOut)
            {
                statuses.Add(CollectionItemStatus.Failed);
                if (res.BackgroundWorkerStillRunning)
                {
                    anyDetachedWorker = true;
                    notes.Add($"CIM:{cls} timed out after {res.ElapsedMs} ms; isolated background worker still running (DetachedBackgroundWorkerStillRunning).");
                }
                else
                {
                    notes.Add($"CIM:{cls} timed out after {res.ElapsedMs} ms; worker stopped.");
                }

                var rawMsg = res.Error?.Message ?? $"CIM query '{cls}' timed out after {res.ElapsedMs} ms.";
                foreach (var p in props)
                    rawFields.Add(RawEvidenceField.Unavailable($"{cls}.{p}", "CIM", RawFieldUnavailabilityReason.CollectionFailed, rawMsg, $"CIM:{cls}"));

                errors.Add(new CollectionErrorDetail
                {
                    DataSource = $"CIM:{cls}",
                    ErrorCode = res.BackgroundWorkerStillRunning ? "CIM_QUERY_TIMEOUT_DETACHED" : "CIM_QUERY_TIMEOUT",
                    RawErrorMessage = rawMsg,
                    ExceptionType = res.Error?.GetType().FullName ?? nameof(TimeoutException),
                    HResult = res.Error?.HResult,
                    StackTrace = res.Error?.StackTrace
                });
            }
            else if (!res.Succeeded && res.Error is not null)
            {
                var st = NativeErrorClassifier.ClassifyException(NativeApiNamespace.ComOrWmi, res.Error);
                statuses.Add(st);
                var reason = st == CollectionItemStatus.PermissionDenied
                    ? RawFieldUnavailabilityReason.AccessDenied
                    : st == CollectionItemStatus.Unsupported
                        ? RawFieldUnavailabilityReason.Unsupported
                        : RawFieldUnavailabilityReason.CollectionFailed;
                foreach (var p in props)
                    rawFields.Add(RawEvidenceField.Unavailable($"{cls}.{p}", "CIM", reason, res.Error.Message, $"CIM:{cls}"));
                errors.Add(new CollectionErrorDetail
                {
                    DataSource = $"CIM:{cls}",
                    ErrorCode = $"CIM_QUERY_{st.ToString().ToUpperInvariant()}",
                    RawErrorMessage = res.Error.Message,
                    ExceptionType = res.Error.GetType().FullName,
                    HResult = res.Error.HResult,
                    StackTrace = res.Error.StackTrace
                });
            }
            else if (res.Values.Count == 0)
            {
                statuses.Add(CollectionItemStatus.NotFound);
                foreach (var p in props)
                    rawFields.Add(RawEvidenceField.Unavailable($"{cls}.{p}", "CIM", RawFieldUnavailabilityReason.NotFound, "Query returned 0 instances.", $"CIM:{cls}"));
            }
            else
            {
                statuses.Add(CollectionItemStatus.Success);
                foreach (var kv in res.Values)
                {
                    if (kv.Value is null)
                        rawFields.Add(RawEvidenceField.ExplicitNull($"{cls}.{kv.Key}", "CIM", $"CIM:{cls}"));
                    else if (kv.Value is ulong u64)
                        rawFields.Add(RawEvidenceField.FromUInt64($"{cls}.{kv.Key}", "uint64", u64, source: $"CIM:{cls}"));
                    else if (kv.Value is uint u32)
                        rawFields.Add(RawEvidenceField.FromUInt64($"{cls}.{kv.Key}", "uint32", u32, source: $"CIM:{cls}"));
                    else
                        rawFields.Add(RawEvidenceField.FromString($"{cls}.{kv.Key}", kv.Value.GetType().FullName ?? "object", kv.Value.ToString() ?? string.Empty, source: $"CIM:{cls}"));
                }
            }
            return res;
        }

        var osRes   = await RunCimAsync("Win32_OperatingSystem", ["Caption", "Version", "BuildNumber", "OSArchitecture", "LastBootUpTime", "FreePhysicalMemory"]).ConfigureAwait(false);
        var csRes   = await RunCimAsync("Win32_ComputerSystem", ["TotalPhysicalMemory", "Manufacturer", "Model"]).ConfigureAwait(false);
        var cpuRes  = await RunCimAsync("Win32_Processor", ["Name", "Manufacturer", "Architecture", "SocketDesignation", "NumberOfCores", "NumberOfLogicalProcessors", "MaxClockSpeed"]).ConfigureAwait(false);
        var bbRes   = await RunCimAsync("Win32_BaseBoard", ["Manufacturer", "Product", "Version", "SerialNumber"]).ConfigureAwait(false);
        var biosRes = await RunCimAsync("Win32_BIOS", ["Manufacturer", "SMBIOSBIOSVersion", "ReleaseDate", "SerialNumber"]).ConfigureAwait(false);
        var memArrayRes = await RunCimAsync("Win32_PhysicalMemoryArray", ["MemoryDevices"]).ConfigureAwait(false);
        var dimmMultiRes = await _client.QueryClassRowsAsync(
            @"\\.\root\cimv2",
            "Win32_PhysicalMemory",
            ["DeviceLocator", "BankLabel", "Manufacturer", "PartNumber", "SerialNumber", "Capacity", "ConfiguredClockSpeed", "Speed", "SMBIOSMemoryType", "ConfiguredVoltage", "MinVoltage", "MaxVoltage", "FormFactor"],
            PerQueryTimeout,
            cancellationToken).ConfigureAwait(false);

        static string? Str(CimQueryOutcome o, string k) => o.Values.TryGetValue(k, out var v) ? v?.ToString()?.Trim() : null;
        static string? RowStr(IReadOnlyDictionary<string, object?> r, string k) => r.TryGetValue(k, out var v) ? v?.ToString()?.Trim() : null;
        static int? Int(CimQueryOutcome o, string k)
        {
            if (!o.Values.TryGetValue(k, out var v) || v is null) return null;
            if (v is int i) return i;
            return int.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
        }
        static uint? UInt(CimQueryOutcome o, string k)
        {
            if (!o.Values.TryGetValue(k, out var v) || v is null) return null;
            if (v is uint u) return u;
            return uint.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
        }
        static uint? RowUInt(IReadOnlyDictionary<string, object?> r, string k)
        {
            if (!r.TryGetValue(k, out var v) || v is null) return null;
            if (v is uint u) return u;
            return uint.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
        }
        static ulong? ULong(CimQueryOutcome o, string k)
        {
            if (!o.Values.TryGetValue(k, out var v) || v is null) return null;
            if (v is ulong ul) return ul;
            return ulong.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
        }
        static ulong? RowULong(IReadOnlyDictionary<string, object?> r, string k)
        {
            if (!r.TryGetValue(k, out var v) || v is null) return null;
            if (v is ulong ul) return ul;
            return ulong.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
        }

        var cpuArchCode = Int(cpuRes, "Architecture");
        var cpuArchText = cpuArchCode switch
        {
            0 => "x86",
            5 => "ARM",
            9 => "x64",
            12 => "ARM64",
            _ => cpuArchCode?.ToString(CultureInfo.InvariantCulture) ?? arch
        };

        var freeKb = ULong(osRes, "FreePhysicalMemory");
        ulong? availBytes = freeKb.HasValue ? freeKb.Value * 1024UL : null;
        var bootRaw = Str(osRes, "LastBootUpTime");
        string? uptimeText = null;
        if (!string.IsNullOrWhiteSpace(bootRaw))
        {
            try
            {
                var bootDt = System.Management.ManagementDateTimeConverter.ToDateTime(bootRaw);
                var up = DateTime.Now - bootDt;
                if (up >= TimeSpan.Zero)
                    uptimeText = $"{(int)up.TotalDays}d {up.Hours:D2}h {up.Minutes:D2}m";
            }
            catch { }
        }

        var dimms = ImmutableArray.CreateBuilder<MemoryDimmInfo>();
        var emptyDimms = ImmutableArray.CreateBuilder<MemoryDimmInfo>();
        var smbiosAllSlots = Native.NativeSmbiosMemoryReader.TryReadAllMemorySlots();
        var smbiosPopulated = smbiosAllSlots.Where(static s => !s.IsEmptySlot).ToList();
        foreach (var es in smbiosAllSlots.Where(static s => s.IsEmptySlot))
        {
            emptyDimms.Add(new MemoryDimmInfo
            {
                DeviceLocator = es.DeviceLocator,
                BankLabel = es.BankLabel,
                CapacityBytes = 0,
                MemoryTypeLabel = es.MemoryTypeLabel,
                IsEmptySlot = true
            });
        }
        var expansionSlots = Native.NativeSmbiosMemoryReader.TryReadSystemSlots()
            .Select(static sl => new PcieSlotInfo
            {
                SlotDesignation = sl.SlotDesignation,
                SlotType = sl.SlotType,
                DataBusWidth = sl.DataBusWidth,
                CurrentUsage = sl.CurrentUsage,
                SlotLength = sl.SlotLength,
                BusAddress = sl.BusAddress,
                ReliabilityNote = sl.ReliabilityNote
            })
            .ToImmutableArray();

        if (dimmMultiRes.Succeeded)
        {
            foreach (var row in dimmMultiRes.Rows)
            {
                var memTypeCode = RowUInt(row, "SMBIOSMemoryType");
                var memTypeLabel = memTypeCode switch
                {
                    20 => "DDR",
                    21 => "DDR2",
                    24 => "DDR3",
                    26 => "DDR4",
                    27 => "LPDDR",
                    28 => "LPDDR2",
                    29 => "LPDDR3",
                    30 => "LPDDR4",
                    34 => "DDR5",
                    35 => "LPDDR5",
                    { } other => $"SMBIOS:{other}",
                    _ => null
                };
                var devLoc = RowStr(row, "DeviceLocator");
                var sm = smbiosPopulated.FirstOrDefault(s => !string.IsNullOrWhiteSpace(devLoc) && string.Equals(s.DeviceLocator, devLoc, StringComparison.OrdinalIgnoreCase));
                var ffCode = RowUInt(row, "FormFactor");
                var ffLabel = ffCode switch
                {
                    8 => "DIMM",
                    12 => "SODIMM",
                    _ => ffCode?.ToString()
                };
                dimms.Add(new MemoryDimmInfo
                {
                    DeviceLocator = devLoc ?? sm?.DeviceLocator,
                    BankLabel = RowStr(row, "BankLabel") ?? sm?.BankLabel,
                    Manufacturer = RowStr(row, "Manufacturer") ?? sm?.Manufacturer,
                    PartNumber = RowStr(row, "PartNumber") ?? sm?.PartNumber,
                    SerialNumber = RowStr(row, "SerialNumber"),
                    CapacityBytes = RowULong(row, "Capacity"),
                    ConfiguredClockSpeedMhz = RowUInt(row, "ConfiguredClockSpeed") ?? sm?.ConfiguredClockSpeedMhz,
                    SpeedMhz = RowUInt(row, "Speed") ?? sm?.SpeedMhz,
                    MemoryTypeLabel = memTypeLabel ?? sm?.MemoryTypeLabel,
                    ConfiguredVoltageMv = RowUInt(row, "ConfiguredVoltage"),
                    MinVoltageMv = RowUInt(row, "MinVoltage"),
                    MaxVoltageMv = RowUInt(row, "MaxVoltage"),
                    FormFactorLabel = ffLabel
                });
            }
        }
        else if (dimmMultiRes.Error is not null)
        {
            var st = NativeErrorClassifier.ClassifyException(NativeApiNamespace.ComOrWmi, dimmMultiRes.Error);
            statuses.Add(st);
            errors.Add(new CollectionErrorDetail
            {
                DataSource = "CIM:Win32_PhysicalMemory",
                ErrorCode = dimmMultiRes.TimedOut ? "CIM_QUERY_TIMEOUT" : $"CIM_QUERY_{st.ToString().ToUpperInvariant()}",
                RawErrorMessage = dimmMultiRes.Error.Message,
                ExceptionType = dimmMultiRes.Error.GetType().FullName,
                HResult = dimmMultiRes.Error.HResult
            });
        }

        string firmwareMode = DetectFirmwareMode();

        var dto = new BasicSystemSnapshotDto
        {
            ComputerName = computerName,
            OsCaption = Str(osRes, "Caption"),
            OsVersion = Str(osRes, "Version"),
            OsBuildNumber = Str(osRes, "BuildNumber"),
            OsArchitecture = Str(osRes, "OSArchitecture") ?? arch,
            LastBootUpTimeRaw = bootRaw,
            UptimeText = uptimeText,
            CpuName = Str(cpuRes, "Name"),
            CpuManufacturer = Str(cpuRes, "Manufacturer"),
            CpuArchitecture = cpuArchText,
            CpuSocket = Str(cpuRes, "SocketDesignation"),
            CpuCores = Int(cpuRes, "NumberOfCores"),
            CpuLogicalProcessors = Int(cpuRes, "NumberOfLogicalProcessors"),
            CpuMaxClockMhz = UInt(cpuRes, "MaxClockSpeed"),
            TotalPhysicalMemoryBytes = ULong(csRes, "TotalPhysicalMemory"),
            AvailablePhysicalMemoryBytes = availBytes,
            MemorySlotCount = Int(memArrayRes, "MemoryDevices"),
            MemoryModules = dimms.ToImmutable(),
            EmptyMemorySlots = emptyDimms.ToImmutable(),
            ExpansionSlots = expansionSlots,
            SystemManufacturer = Str(csRes, "Manufacturer"),
            SystemModel = Str(csRes, "Model"),
            BaseboardManufacturer = Str(bbRes, "Manufacturer"),
            BaseboardProduct = Str(bbRes, "Product"),
            BaseboardVersion = Str(bbRes, "Version"),
            BaseboardSerialNumber = Str(bbRes, "SerialNumber"),
            BiosManufacturer = Str(biosRes, "Manufacturer"),
            BiosVersion = Str(biosRes, "SMBIOSBIOSVersion"),
            BiosReleaseDateRaw = Str(biosRes, "ReleaseDate"),
            BiosSerialNumber = Str(biosRes, "SerialNumber"),
            FirmwareType = firmwareMode
        };

        var overallStatus = statuses.All(s => s == CollectionItemStatus.Success)
            ? CollectionItemStatus.Success
            : statuses.Any(s => s == CollectionItemStatus.Success)
                ? CollectionItemStatus.Partial
                : statuses.Contains(CollectionItemStatus.PermissionDenied)
                    ? CollectionItemStatus.PermissionDenied
                    : CollectionItemStatus.Failed;

        return new ModuleExecutionResult
        {
            ModuleId = ModuleId,
            ChapterNumber = ChapterNumber,
            DisplayNameZh = DisplayNameZh,
            DisplayNameEn = DisplayNameEn,
            Status = overallStatus,
            DataSource = "Environment + kernel32:GetFirmwareType + CIMv2 (Win32_OperatingSystem, Win32_ComputerSystem, Win32_Processor, Win32_BaseBoard, Win32_BIOS, Win32_PhysicalMemory, Win32_PhysicalMemoryArray)",
            StartedAtUtc = startedUtc,
            EndedAtUtc = DateTimeOffset.UtcNow,
            Privilege = privilege,
            ExecutionState = anyDetachedWorker ? "CompletedWithDetachedCimWorker" : "Completed",
            ParsedData = dto,
            RawPayload = new RawEvidencePayload { Fields = rawFields.ToImmutable() },
            Errors = errors.ToImmutable(),
            Notes = notes.ToImmutable()
        };
    }

    private static string DetectFirmwareMode()
    {
        try
        {
            if (GetFirmwareType(out uint fwType))
            {
                return fwType switch
                {
                    1 => "BIOS",
                    2 => "UEFI",
                    _ => $"Unknown({fwType})"
                };
            }
        }
        catch { }
        return "Unknown";
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFirmwareType(out uint firmwareType);
}
