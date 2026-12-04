using System.Collections.Immutable;
using WinDeviceInspector.Core.Classification;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.SystemInfo;

/// <summary>
/// D-06 真实基础扫描模块：采集 Windows 版本/Build、计算机名、CPU、总内存、主板/BIOS、架构与权限。
/// 无法读取字段如实记录 RawFieldUnavailabilityReason 与原始错误，绝不填充示例数据。
/// </summary>
public sealed class BasicSystemAndHardwareCollector : IDiagnosticCollectorModule
{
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

    public Task<ModuleExecutionResult> CollectAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var startedUtc = DateTimeOffset.UtcNow;

        var rawFields = ImmutableArray.CreateBuilder<RawEvidenceField>();
        var errors = ImmutableArray.CreateBuilder<CollectionErrorDetail>();
        var statuses = new List<CollectionItemStatus>();

        var computerName = _client.GetComputerName();
        var arch = _client.GetOsArchitecture();
        rawFields.Add(RawEvidenceField.FromString("ComputerName", "System.String", computerName, source: "Environment.MachineName"));
        rawFields.Add(RawEvidenceField.FromString("OSArchitecture", "System.String", arch, source: "RuntimeInformation.OSArchitecture"));

        CimQueryOutcome RunCim(string cls, string[] props)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var res = _client.QuerySingleClass(cls, props);
            if (!res.Succeeded && res.Error is not null)
            {
                var st = NativeErrorClassifier.ClassifyException(NativeApiNamespace.ComOrWmi, res.Error);
                statuses.Add(st);
                var reason = st == CollectionItemStatus.AccessDenied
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

        var osRes   = RunCim("Win32_OperatingSystem", ["Caption", "Version", "BuildNumber", "OSArchitecture"]);
        var csRes   = RunCim("Win32_ComputerSystem", ["TotalPhysicalMemory", "Manufacturer", "Model"]);
        var cpuRes  = RunCim("Win32_Processor", ["Name", "NumberOfCores", "NumberOfLogicalProcessors", "MaxClockSpeed"]);
        var bbRes   = RunCim("Win32_BaseBoard", ["Manufacturer", "Product"]);
        var biosRes = RunCim("Win32_BIOS", ["Manufacturer", "SMBIOSBIOSVersion", "ReleaseDate"]);

        static string? Str(CimQueryOutcome o, string k) => o.Values.TryGetValue(k, out var v) ? v?.ToString() : null;
        static int? Int(CimQueryOutcome o, string k) => o.Values.TryGetValue(k, out var v) && v is not null && int.TryParse(Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture), out var n) ? n : null;
        static uint? UInt(CimQueryOutcome o, string k) => o.Values.TryGetValue(k, out var v) && v is not null && uint.TryParse(Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture), out var n) ? n : null;
        static ulong? ULong(CimQueryOutcome o, string k) => o.Values.TryGetValue(k, out var v) && v is not null && ulong.TryParse(Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture), out var n) ? n : null;

        var dto = new BasicSystemSnapshotDto
        {
            ComputerName = computerName,
            OsCaption = Str(osRes, "Caption"),
            OsVersion = Str(osRes, "Version"),
            OsBuildNumber = Str(osRes, "BuildNumber"),
            OsArchitecture = Str(osRes, "OSArchitecture") ?? arch,
            CpuName = Str(cpuRes, "Name"),
            CpuCores = Int(cpuRes, "NumberOfCores"),
            CpuLogicalProcessors = Int(cpuRes, "NumberOfLogicalProcessors"),
            CpuMaxClockMhz = UInt(cpuRes, "MaxClockSpeed"),
            TotalPhysicalMemoryBytes = ULong(csRes, "TotalPhysicalMemory"),
            BaseboardManufacturer = Str(bbRes, "Manufacturer"),
            BaseboardProduct = Str(bbRes, "Product"),
            BiosManufacturer = Str(biosRes, "Manufacturer"),
            BiosVersion = Str(biosRes, "SMBIOSBIOSVersion"),
            BiosReleaseDateRaw = Str(biosRes, "ReleaseDate")
        };

        var overallStatus = statuses.All(s => s == CollectionItemStatus.Success)
            ? CollectionItemStatus.Success
            : statuses.Any(s => s == CollectionItemStatus.Success)
                ? CollectionItemStatus.PartialSuccess
                : statuses.Contains(CollectionItemStatus.AccessDenied)
                    ? CollectionItemStatus.AccessDenied
                    : CollectionItemStatus.Failed;

        return Task.FromResult(new ModuleExecutionResult
        {
            ModuleId = ModuleId,
            ChapterNumber = ChapterNumber,
            DisplayNameZh = DisplayNameZh,
            DisplayNameEn = DisplayNameEn,
            Status = overallStatus,
            DataSource = "Environment + CIMv2 (Win32_OperatingSystem, Win32_ComputerSystem, Win32_Processor, Win32_BaseBoard, Win32_BIOS)",
            StartedAtUtc = startedUtc,
            EndedAtUtc = DateTimeOffset.UtcNow,
            Privilege = privilege,
            ParsedData = dto,
            RawPayload = new RawEvidencePayload { Fields = rawFields.ToImmutable() },
            Errors = errors.ToImmutable()
        });
    }
}
