using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using WinDeviceInspector.Collectors.Native;
using WinDeviceInspector.Collectors.SystemInfo;
using WinDeviceInspector.Core.Classification;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.Gpu;

/// <summary>
/// E01 显卡信息与驱动采集器：区分物理/硬件支持显卡与虚拟显示适配器，绝不将虚拟适配器误报为物理显卡。
/// </summary>
public sealed partial class GpuInfoCollector : IDiagnosticCollectorModule
{
    private readonly INativeSystemQueryClient _cimClient;
    private readonly ICfgMgr32Client _cfgMgr;

    public GpuInfoCollector(INativeSystemQueryClient cimClient, ICfgMgr32Client cfgMgr)
    {
        _cimClient = cimClient;
        _cfgMgr = cfgMgr;
    }

    public string ModuleId => "gpu_info";
    public int ChapterNumber => 3;
    public string DisplayNameZh => "E01 显卡信息与驱动";
    public string DisplayNameEn => "E01 GPU Information & Drivers";
    public TimeSpan DefaultTimeout => TimeSpan.FromSeconds(15);

    public async Task<ModuleExecutionResult> CollectAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var startedUtc = DateTimeOffset.UtcNow;
        var errors = ImmutableArray.CreateBuilder<CollectionErrorDetail>();
        var rawFields = ImmutableArray.CreateBuilder<RawEvidenceField>();

        var vcOutcome = await _cimClient.QueryClassRowsAsync(
            @"\\.\root\cimv2",
            "Win32_VideoController",
            ["Name", "AdapterCompatibility", "PNPDeviceID", "DriverVersion", "DriverDate", "InstalledDisplayDrivers", "InfFilename", "Status", "Availability", "ConfigManagerErrorCode", "VideoProcessor", "AdapterDACType", "AdapterRAM"],
            TimeSpan.FromSeconds(6),
            cancellationToken).ConfigureAwait(false);

        var driverOutcome = await _cimClient.QueryClassRowsAsync(
            @"\\.\root\cimv2",
            "Win32_PnPSignedDriver",
            ["DeviceID", "DriverProviderName", "DriverVersion", "DriverDate", "InfName", "HardwareID", "CompatID", "DeviceClass"],
            TimeSpan.FromSeconds(6),
            cancellationToken).ConfigureAwait(false);

        if (!vcOutcome.Succeeded && vcOutcome.Error is not null)
        {
            var st = NativeErrorClassifier.ClassifyException(NativeApiNamespace.ComOrWmi, vcOutcome.Error);
            errors.Add(new CollectionErrorDetail
            {
                DataSource = "CIM:Win32_VideoController",
                ErrorCode = vcOutcome.TimedOut ? "CIM_GPU_TIMEOUT" : $"CIM_GPU_{st.ToString().ToUpperInvariant()}",
                RawErrorMessage = vcOutcome.Error.Message,
                ExceptionType = vcOutcome.Error.GetType().FullName,
                HResult = vcOutcome.Error.HResult
            });
            return new ModuleExecutionResult
            {
                ModuleId = ModuleId,
                ChapterNumber = ChapterNumber,
                DisplayNameZh = DisplayNameZh,
                DisplayNameEn = DisplayNameEn,
                Status = vcOutcome.TimedOut ? CollectionItemStatus.Failed : st,
                DataSource = "CIMv2 (Win32_VideoController, Win32_PnPSignedDriver) + CfgMgr32",
                StartedAtUtc = startedUtc,
                EndedAtUtc = DateTimeOffset.UtcNow,
                Privilege = privilege,
                ExecutionState = vcOutcome.BackgroundWorkerStillRunning ? "DetachedBackgroundWorkerStillRunning" : "Faulted",
                Errors = errors.ToImmutable()
            };
        }

        var driverMap = new Dictionary<string, IReadOnlyDictionary<string, object?>>(StringComparer.OrdinalIgnoreCase);
        if (driverOutcome.Succeeded)
        {
            foreach (var d in driverOutcome.Rows)
            {
                var id = GetStr(d, "DeviceID");
                if (!string.IsNullOrWhiteSpace(id)) driverMap[id] = d;
            }
        }
        else if (driverOutcome.Error is not null)
        {
            errors.Add(new CollectionErrorDetail
            {
                DataSource = "CIM:Win32_PnPSignedDriver",
                ErrorCode = driverOutcome.TimedOut
                    ? (driverOutcome.BackgroundWorkerStillRunning ? "CIM_DRIVER_TIMEOUT_DETACHED" : "CIM_DRIVER_TIMEOUT")
                    : "CIM_DRIVER_FAILED",
                RawErrorMessage = driverOutcome.Error.Message,
                ExceptionType = driverOutcome.Error.GetType().FullName,
                HResult = driverOutcome.Error.HResult
            });
        }

        var adapters = ImmutableArray.CreateBuilder<GpuAdapterInfo>();
        int physCount = 0;
        int virtCount = 0;

        foreach (var row in vcOutcome.Rows)
        {
            var name = GetStr(row, "Name");
            var mfr = GetStr(row, "AdapterCompatibility");
            var pnpId = GetStr(row, "PNPDeviceID");
            driverMap.TryGetValue(pnpId ?? string.Empty, out var drvRow);

            var cfgNode = !string.IsNullOrWhiteSpace(pnpId) ? _cfgMgr.TryQueryNode(pnpId) : null;
            int? probCode = GetInt(row, "ConfigManagerErrorCode") ?? (cfgNode is { Found: true } ? (int)cfgNode.ProblemCode : null);

            var (ven, dev, subsys, rev) = ParsePciIds(pnpId);
            bool isVirtual = IsVirtualGpu(name, pnpId, mfr);
            if (isVirtual) virtCount++; else physCount++;

            var hwIds = SplitStrings(drvRow is not null ? GetStr(drvRow, "HardwareID") : null);
            var compatIds = SplitStrings(drvRow is not null ? GetStr(drvRow, "CompatID") : null);

            adapters.Add(new GpuAdapterInfo
            {
                Name = name,
                Manufacturer = mfr,
                PnpDeviceId = pnpId,
                DeviceInstancePath = pnpId,
                HardwareIds = hwIds,
                CompatibleIds = compatIds,
                PciVendorId = ven,
                PciDeviceId = dev,
                SubsystemId = subsys,
                RevisionId = rev,
                DriverProvider = drvRow is not null ? GetStr(drvRow, "DriverProviderName") : mfr,
                DriverVersion = GetStr(row, "DriverVersion") ?? (drvRow is not null ? GetStr(drvRow, "DriverVersion") : null),
                DriverDateRaw = GetStr(row, "DriverDate") ?? (drvRow is not null ? GetStr(drvRow, "DriverDate") : null),
                InfName = GetStr(row, "InfFilename") ?? (drvRow is not null ? GetStr(drvRow, "InfName") : null),
                DeviceStatusRaw = GetStr(row, "Status"),
                DriverLoadState = MapAvailability(GetInt(row, "Availability")),
                ProblemCode = probCode,
                IsVirtualAdapter = isVirtual,
                AdapterTypeClassification = isVirtual ? "VirtualDisplayAdapter" : (!string.IsNullOrWhiteSpace(ven) ? "PciHardwareAdapter" : "HardwareOrOtherAdapter"),
                PcieLinkSummary = isVirtual ? null : _cfgMgr.GetPcieLinkSummary(pnpId),
                VideoProcessor = GetStr(row, "VideoProcessor"),
                AdapterDacType = GetStr(row, "AdapterDACType"),
                AdapterRamBytes = ResolveAccurateVramBytes(pnpId, row, _cfgMgr),
                DataSource = "CIMv2 (Win32_VideoController, Win32_PnPSignedDriver) + CfgMgr32 + Registry(qwMemorySize)"
            });

            if (!string.IsNullOrWhiteSpace(name))
                rawFields.Add(RawEvidenceField.FromString($"GPU.{pnpId ?? name}.Name", "System.String", name, source: "CIM:Win32_VideoController"));
        }

        var finalStatus = adapters.Count == 0
            ? CollectionItemStatus.NotFound
            : errors.Count > 0
                ? CollectionItemStatus.Partial
                : CollectionItemStatus.Success;

        return new ModuleExecutionResult
        {
            ModuleId = ModuleId,
            ChapterNumber = ChapterNumber,
            DisplayNameZh = DisplayNameZh,
            DisplayNameEn = DisplayNameEn,
            Status = finalStatus,
            DataSource = "CIMv2 (Win32_VideoController, Win32_PnPSignedDriver) + CfgMgr32",
            StartedAtUtc = startedUtc,
            EndedAtUtc = DateTimeOffset.UtcNow,
            Privilege = privilege,
            ExecutionState = driverOutcome.BackgroundWorkerStillRunning
                ? "CompletedWithDetachedCimWorker"
                : driverOutcome.TimedOut
                    ? "CompletedWithTimeout"
                    : "Completed",
            ParsedData = new GpuSnapshotDto
            {
                Adapters = adapters.ToImmutable(),
                PhysicalAdapterCount = physCount,
                VirtualAdapterCount = virtCount
            },
            RawPayload = new RawEvidencePayload { Fields = rawFields.ToImmutable() },
            Errors = errors.ToImmutable()
        };
    }

    private static ulong? ResolveAccurateVramBytes(string? pnpId, IReadOnlyDictionary<string, object?> row, ICfgMgr32Client cfgMgr)
    {
        ulong? wmiRam = row.TryGetValue("AdapterRAM", out var ramObj) && ramObj is not null && ulong.TryParse(ramObj.ToString(), out var ramBytes)
            ? ramBytes
            : null;

        // Win32_VideoController.AdapterRAM is uint32 and caps at ~4 GiB (0xFFF00000).
        // Prefer 64-bit HardwareInformation.qwMemorySize matched via DEVPKEY_Device_Driver registry subkey.
        if (cfgMgr is NativeCfgMgr32Client nativeCfg && !string.IsNullOrWhiteSpace(pnpId))
        {
            var driverRelKey = nativeCfg.TryGetDeviceDriverKey(pnpId);
            if (!string.IsNullOrWhiteSpace(driverRelKey))
            {
                try
                {
                    using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Control\Class\{driverRelKey}", writable: false);
                    var qwObj = key?.GetValue("HardwareInformation.qwMemorySize");
                    if (qwObj is long l && l > 0) return (ulong)l;
                    if (qwObj is ulong u && u > 0) return u;
                    if (qwObj is byte[] bytes && bytes.Length >= 8)
                    {
                        var val = BitConverter.ToUInt64(bytes, 0);
                        if (val > 0) return val;
                    }
                    var memObj = key?.GetValue("HardwareInformation.MemorySize");
                    if (memObj is byte[] mBytes && mBytes.Length >= 4)
                    {
                        var val = BitConverter.ToUInt32(mBytes, 0);
                        if (val > 0 && (wmiRam is null || val > wmiRam.Value)) return val;
                    }
                }
                catch { }
            }
        }
        return wmiRam;
    }

    private static bool IsVirtualGpu(string? name, string? pnpId, string? mfr)
    {
        if (!string.IsNullOrWhiteSpace(pnpId) &&
            (pnpId.StartsWith(@"ROOT\", StringComparison.OrdinalIgnoreCase) ||
             pnpId.StartsWith(@"SWD\", StringComparison.OrdinalIgnoreCase)))
            return true;

        var combined = $"{name} {mfr}";
        string[] virtualTokens = ["Microsoft Basic Display", "Remote Desktop", "RDPDD", "Indirect Display", "Parsec", "Virtual Display", "VMware SVGA", "VirtualBox", "OrayIddDriver", "IddSampleDriver", "Citrix Indirect"];
        return virtualTokens.Any(t => combined.Contains(t, StringComparison.OrdinalIgnoreCase));
    }

    private static (string? Ven, string? Dev, string? Subsys, string? Rev) ParsePciIds(string? pnpId)
    {
        if (string.IsNullOrWhiteSpace(pnpId)) return (null, null, null, null);
        var ven = VenRegex().Match(pnpId);
        var dev = DevRegex().Match(pnpId);
        var sub = SubsysRegex().Match(pnpId);
        var rev = RevRegex().Match(pnpId);
        return (
            ven.Success ? ven.Groups[1].Value.ToUpperInvariant() : null,
            dev.Success ? dev.Groups[1].Value.ToUpperInvariant() : null,
            sub.Success ? sub.Groups[1].Value.ToUpperInvariant() : null,
            rev.Success ? rev.Groups[1].Value.ToUpperInvariant() : null);
    }

    private static string? MapAvailability(int? a) => a switch
    {
        3 => "Running/FullPower",
        8 => "OffLine",
        10 => "Degraded",
        11 => "NotInstalled",
        _ => a.HasValue ? $"Availability({a.Value})" : null
    };

    private static ImmutableArray<string> SplitStrings(string? raw) =>
        string.IsNullOrWhiteSpace(raw) ? ImmutableArray<string>.Empty : ImmutableArray.Create(raw);

    private static string? GetStr(IReadOnlyDictionary<string, object?> r, string k) =>
        r.TryGetValue(k, out var v) ? v?.ToString() : null;

    private static int? GetInt(IReadOnlyDictionary<string, object?> r, string k) =>
        r.TryGetValue(k, out var v) && v is not null && int.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out var i) ? i : null;

    [GeneratedRegex(@"VEN_([0-9A-Fa-f]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex VenRegex();
    [GeneratedRegex(@"DEV_([0-9A-Fa-f]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex DevRegex();
    [GeneratedRegex(@"SUBSYS_([0-9A-Fa-f]{8})", RegexOptions.IgnoreCase)]
    private static partial Regex SubsysRegex();
    [GeneratedRegex(@"REV_([0-9A-Fa-f]{2})", RegexOptions.IgnoreCase)]
    private static partial Regex RevRegex();
}
