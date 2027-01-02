using System.Collections.Immutable;
using System.Management;
using WinDeviceInspector.Collectors.SystemInfo;
using WinDeviceInspector.Core.Classification;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.Storage;

public sealed record StorageQueryOutcome(
    CollectionItemStatus Status,
    StorageSnapshotDto? Snapshot,
    ImmutableArray<CollectionErrorDetail> Errors,
    string ExecutionState = "Completed");

public interface IStorageQueryClient
{
    Task<StorageQueryOutcome> QueryStorageAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken);
}

public sealed class NativeStorageQueryClient : IStorageQueryClient
{
    private readonly Func<bool>? _skipUsbSmartPassThrough;
    private readonly INativeSystemQueryClient _cimClient;
    private TimeSpan _defaultTimeout;
    private readonly bool _hasExplicitTimeout;

    public NativeStorageQueryClient(
        Func<bool>? skipUsbSmartPassThrough = null,
        INativeSystemQueryClient? cimClient = null,
        TimeSpan? defaultTimeout = null)
    {
        _skipUsbSmartPassThrough = skipUsbSmartPassThrough;
        _cimClient = cimClient ?? new WindowsCimSystemQueryClient();
        _hasExplicitTimeout = defaultTimeout is { TotalMilliseconds: > 0 };
        _defaultTimeout = _hasExplicitTimeout ? defaultTimeout!.Value : TimeSpan.FromSeconds(15);
    }

    internal void SetModuleTimeoutIfNotOverridden(TimeSpan timeout)
    {
        if (!_hasExplicitTimeout && timeout > TimeSpan.Zero)
            _defaultTimeout = timeout;
    }

    public Task<StorageQueryOutcome> QueryStorageAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
        => QueryCoreAsync(privilege, _skipUsbSmartPassThrough?.Invoke() == true, cancellationToken);

    private async Task<StorageQueryOutcome> QueryCoreAsync(ExecutionPrivilegeLevel privilege, bool skipUsbSmartPassThrough, CancellationToken ct)
    {
        var deadlineUtc = DateTimeOffset.UtcNow + _defaultTimeout;
        var errors = new List<CollectionErrorDetail>();
        var disks = new List<PhysicalDiskInfo>();
        var partitions = new List<DiskPartitionInfo>();
        var volumes = new List<StorageVolumeInfo>();
        var bitlocker = new List<BitLockerVolumeStatus>();
        var unallocNotes = new List<string>();
        bool anySuccess = false;
        bool anyDenied = false;
        bool anyTimedOut = false;
        bool anyDetached = false;

        object? GetVal(IReadOnlyDictionary<string, object?> row, string key) =>
            row.TryGetValue(key, out var v) ? v : null;

        async Task<CimMultiRowQueryOutcome?> QueryStorageClassAsync(string ns, string cls, string[] props, string sourceLabel, int remainingSubqueries)
        {
            ct.ThrowIfCancellationRequested();
            var rem = WindowsCimSystemQueryClient.AllocateSubqueryTimeout(deadlineUtc, remainingSubqueries);
            if (rem <= TimeSpan.Zero)
            {
                anyTimedOut = true;
                errors.Add(MakeTimeoutErr(sourceLabel, null, detached: false));
                return null;
            }
            var res = await _cimClient.QueryClassRowsAsync(ns, cls, props, rem, ct).ConfigureAwait(false);
            if (res.TimedOut)
            {
                anyTimedOut = true;
                if (res.BackgroundWorkerStillRunning) anyDetached = true;
                errors.Add(MakeTimeoutErr(sourceLabel, res.Error, res.BackgroundWorkerStillRunning));
                return null;
            }
            return res;
        }

        // 1. MSFT_Disk + MSFT_PhysicalDisk + MSFT_StorageReliabilityCounter (ROOT\Microsoft\Windows\Storage)
        var reliabilityByDiskId = new Dictionary<string, SmartHealthInfo>(StringComparer.OrdinalIgnoreCase);
        var relRes = await QueryStorageClassAsync(
            @"\\.\ROOT\Microsoft\Windows\Storage",
            "MSFT_StorageReliabilityCounter",
            ["DeviceId", "Temperature", "Wear", "PowerOnHours", "ReadErrorsUncorrected", "WriteErrorsUncorrected"],
            "Storage:MSFT_StorageReliabilityCounter", 6).ConfigureAwait(false);
        if (relRes is { Succeeded: true })
        {
            foreach (var obj in relRes.Rows)
            {
                var did = GetVal(obj, "DeviceId")?.ToString();
                if (string.IsNullOrWhiteSpace(did)) continue;
                reliabilityByDiskId[did] = new SmartHealthInfo
                {
                    CollectionStatus = CollectionItemStatus.Success,
                    CalibrationType = "DeviceReportedUncalibrated",
                    TemperatureCelsiusDeviceReported = TryInt(GetVal(obj, "Temperature")),
                    WearPercentDeviceReported = TryInt(GetVal(obj, "Wear")),
                    PowerOnHours = TryUlong(GetVal(obj, "PowerOnHours")),
                    ReadErrorsUncorrected = TryUlong(GetVal(obj, "ReadErrorsUncorrected")),
                    WriteErrorsUncorrected = TryUlong(GetVal(obj, "WriteErrorsUncorrected")),
                    LimitationNote = "Device-reported SMART/reliability counters (uncalibrated; does not measure PSU quality)."
                };
            }
        }
        else if (relRes?.Error is { } relEx)
        {
            var st = NativeErrorClassifier.ClassifyException(NativeApiNamespace.ComOrWmi, relEx);
            if (st == CollectionItemStatus.PermissionDenied) anyDenied = true;
            errors.Add(MakeErr("Storage:MSFT_StorageReliabilityCounter", relEx));
        }

        var physByNum = new Dictionary<int, (string? Bus, string? Media, string? Health, string? Fw, string? Serial, string? Model, string? Mfg, string? DevId)>();
        var pRes = await QueryStorageClassAsync(
            @"\\.\ROOT\Microsoft\Windows\Storage",
            "MSFT_PhysicalDisk",
            ["DeviceId", "FriendlyName", "Manufacturer", "Model", "SerialNumber", "FirmwareVersion", "BusType", "MediaType", "HealthStatus"],
            "Storage:MSFT_PhysicalDisk", 5).ConfigureAwait(false);
        if (pRes is { Succeeded: true })
        {
            foreach (var obj in pRes.Rows)
            {
                var devId = GetVal(obj, "DeviceId")?.ToString();
                if (int.TryParse(devId, out var num))
                {
                    physByNum[num] = (
                        MapBusType(TryInt(GetVal(obj, "BusType"))),
                        MapMediaType(TryInt(GetVal(obj, "MediaType"))),
                        MapHealth(TryInt(GetVal(obj, "HealthStatus"))),
                        GetVal(obj, "FirmwareVersion")?.ToString()?.Trim(),
                        GetVal(obj, "SerialNumber")?.ToString()?.Trim(),
                        GetVal(obj, "Model")?.ToString()?.Trim(),
                        GetVal(obj, "Manufacturer")?.ToString()?.Trim(),
                        devId);
                }
            }
        }
        else if (pRes?.Error is { } pEx)
        {
            var st = NativeErrorClassifier.ClassifyException(NativeApiNamespace.ComOrWmi, pEx);
            if (st == CollectionItemStatus.PermissionDenied) anyDenied = true;
            errors.Add(MakeErr("Storage:MSFT_PhysicalDisk", pEx));
        }

        var dRes = await QueryStorageClassAsync(
            @"\\.\ROOT\Microsoft\Windows\Storage",
            "MSFT_Disk",
            ["Number", "FriendlyName", "Manufacturer", "Model", "SerialNumber", "FirmwareVersion", "BusType", "PartitionStyle", "Size", "AllocatedSize", "LogicalSectorSize", "OperationalStatus", "HealthStatus", "IsOffline", "IsReadOnly"],
            "Storage:MSFT_Disk", 4).ConfigureAwait(false);
        if (dRes is { Succeeded: true })
        {
            foreach (var obj in dRes.Rows)
            {
                anySuccess = true;
                var num = TryInt(GetVal(obj, "Number"));
                var size = TryUlong(GetVal(obj, "Size"));
                var alloc = TryUlong(GetVal(obj, "AllocatedSize"));
                if (size.HasValue && alloc.HasValue && size.Value > alloc.Value && (size.Value - alloc.Value) >= 1024UL * 1024UL)
                {
                    unallocNotes.Add($"Disk #{num}: Unallocated={(size.Value - alloc.Value) / (1024UL * 1024UL)} MiB");
                }

                string? bus = MapBusType(TryInt(GetVal(obj, "BusType")));
                string? media = null;
                string? devHealth = MapHealth(TryInt(GetVal(obj, "HealthStatus")));
                SmartHealthInfo smart;
                if (num.HasValue && physByNum.TryGetValue(num.Value, out var ph))
                {
                    bus ??= ph.Bus;
                    media = ph.Media;
                    devHealth ??= ph.Health;
                }

                if (num.HasValue && reliabilityByDiskId.TryGetValue(num.Value.ToString(), out var foundSmart))
                {
                    smart = foundSmart with { DeviceReportedHealthStatus = devHealth };
                }
                else
                {
                    var isUsbOrRaid = string.Equals(bus, "USB", StringComparison.OrdinalIgnoreCase) ||
                                      string.Equals(bus, "RAID", StringComparison.OrdinalIgnoreCase);
                    smart = new SmartHealthInfo
                    {
                        CollectionStatus = isUsbOrRaid ? CollectionItemStatus.Unsupported :
                            (privilege == ExecutionPrivilegeLevel.StandardUser ? CollectionItemStatus.PermissionDenied : CollectionItemStatus.Unavailable),
                        CalibrationType = "DeviceReportedUncalibrated",
                        DeviceReportedHealthStatus = devHealth,
                        LimitationNote = isUsbOrRaid
                            ? "USB bridge or RAID controller did not pass through SMART counters."
                            : "SMART reliability counters unavailable or require elevated access."
                    };
                }

                disks.Add(new PhysicalDiskInfo
                {
                    DiskNumber = num,
                    FriendlyName = GetVal(obj, "FriendlyName")?.ToString()?.Trim(),
                    Manufacturer = GetVal(obj, "Manufacturer")?.ToString()?.Trim(),
                    Model = GetVal(obj, "Model")?.ToString()?.Trim(),
                    SerialNumber = GetVal(obj, "SerialNumber")?.ToString()?.Trim(),
                    FirmwareVersion = GetVal(obj, "FirmwareVersion")?.ToString()?.Trim(),
                    BusType = bus,
                    MediaType = media,
                    PartitionStyle = MapPartitionStyle(TryInt(GetVal(obj, "PartitionStyle"))),
                    SizeBytes = size,
                    LogicalSectorSize = TryUlong(GetVal(obj, "LogicalSectorSize")) is ulong lss && lss is >= 512 and <= 4096 ? (uint)lss : null,
                    WindowsDiskOperationalStatus = FormatOpStatus(GetVal(obj, "OperationalStatus")),
                    DeviceReportedHealth = devHealth,
                    SoftwareReferenceCategory = bus == "USB" ? "RemovableOrUsbExternal" : "InternalOrFixed",
                    IsOfflineOrReadOnly = (GetVal(obj, "IsOffline") is true) || (GetVal(obj, "IsReadOnly") is true),
                    Smart = smart
                });
            }
        }
        else if (dRes?.Error is { } dEx)
        {
            var st = NativeErrorClassifier.ClassifyException(NativeApiNamespace.ComOrWmi, dEx);
            if (st == CollectionItemStatus.PermissionDenied) anyDenied = true;
            errors.Add(MakeErr("Storage:MSFT_Disk", dEx));
        }

        // 2. Partitions (MSFT_Partition: WMI exposes MbrType + GptType rather than CDXML-computed Type)
        var partRes = await QueryStorageClassAsync(
            @"\\.\ROOT\Microsoft\Windows\Storage",
            "MSFT_Partition",
            ["DiskNumber", "PartitionNumber", "DriveLetter", "Offset", "Size", "MbrType", "GptType", "IsHidden", "IsBoot", "IsSystem"],
            "Storage:MSFT_Partition", 3).ConfigureAwait(false);
        if (partRes is { Succeeded: true })
        {
            foreach (var obj in partRes.Rows)
            {
                anySuccess = true;
                var dlObj = GetVal(obj, "DriveLetter");
                string? dl = dlObj is char ch && ch != '\0' ? $"{ch}:" : (dlObj?.ToString()?.Trim('\0', ' ') is { Length: > 0 } s ? (s.EndsWith(':') ? s : s + ":") : null);
                var gptType = GetVal(obj, "GptType")?.ToString()?.Trim();
                partitions.Add(new DiskPartitionInfo
                {
                    DiskNumber = TryInt(GetVal(obj, "DiskNumber")),
                    PartitionNumber = TryInt(GetVal(obj, "PartitionNumber")),
                    PartitionTypeLabel = MapPartitionTypeLabel(gptType, GetVal(obj, "MbrType")),
                    DriveLetter = dl,
                    OffsetBytes = TryUlong(GetVal(obj, "Offset")),
                    SizeBytes = TryUlong(GetVal(obj, "Size")),
                    IsHidden = GetVal(obj, "IsHidden") as bool?,
                    IsBoot = GetVal(obj, "IsBoot") as bool?,
                    IsSystem = GetVal(obj, "IsSystem") as bool?,
                    GptTypeGuid = gptType
                });
            }
        }
        else if (partRes?.Error is { } partEx)
        {
            errors.Add(MakeErr("Storage:MSFT_Partition", partEx));
        }

        // 3. Volumes (MSFT_Volume)
        var volRes = await QueryStorageClassAsync(
            @"\\.\ROOT\Microsoft\Windows\Storage",
            "MSFT_Volume",
            ["Path", "DriveLetter", "FileSystemLabel", "FileSystem", "FileSystemType", "Size", "SizeRemaining", "HealthStatus", "OperationalStatus"],
            "Storage:MSFT_Volume", 2).ConfigureAwait(false);
        if (volRes is { Succeeded: true })
        {
            foreach (var obj in volRes.Rows)
            {
                anySuccess = true;
                var dlObj = GetVal(obj, "DriveLetter");
                string? dl = dlObj is char ch && ch != '\0' ? $"{ch}:" : (dlObj?.ToString()?.Trim('\0', ' ') is { Length: > 0 } s ? (s.EndsWith(':') ? s : s + ":") : null);
                var volPath = GetVal(obj, "Path")?.ToString()?.Trim();
                var fsName = GetVal(obj, "FileSystem")?.ToString()?.Trim();
                var rawFsType = GetVal(obj, "FileSystemType")?.ToString()?.Trim();
                var fsDisplay = !string.IsNullOrWhiteSpace(fsName)
                    ? fsName
                    : MapFileSystemType(rawFsType);
                volumes.Add(new StorageVolumeInfo
                {
                    VolumePath = volPath,
                    DriveLetter = dl,
                    FileSystemLabel = GetVal(obj, "FileSystemLabel")?.ToString()?.Trim(),
                    FileSystemType = fsDisplay,
                    SizeBytes = TryUlong(GetVal(obj, "Size")),
                    SizeRemainingBytes = TryUlong(GetVal(obj, "SizeRemaining")),
                    VolumeMountState = dl is not null ? "MountedWithDriveLetter" : "MountedNoDriveLetter",
                    FileSystemAccessState = string.IsNullOrWhiteSpace(fsDisplay) || fsDisplay == "Unknown" ? "RawOrUnrecognized" : "RecognizedFileSystem",
                    IsDirty = TryQueryVolumeDirtyBit(dl, volPath),
                    HealthStatus = MapHealth(TryInt(GetVal(obj, "HealthStatus")))
                });
            }
        }
        else if (volRes?.Error is { } volEx)
        {
            errors.Add(MakeErr("Storage:MSFT_Volume", volEx));
        }

        // 4. BitLocker status only (NEVER reads recovery keys or protectors!)
        var blRes = await QueryStorageClassAsync(
            @"\\.\ROOT\CIMV2\Security\MicrosoftVolumeEncryption",
            "Win32_EncryptableVolume",
            ["DriveLetter", "ProtectionStatus", "ConversionStatus", "EncryptionMethod", "LockStatus"],
            "Storage:Win32_EncryptableVolume", 1).ConfigureAwait(false);
        if (blRes is { Succeeded: true })
        {
            foreach (var obj in blRes.Rows)
            {
                anySuccess = true;
                bitlocker.Add(new BitLockerVolumeStatus
                {
                    DriveLetterOrPath = GetVal(obj, "DriveLetter")?.ToString()?.Trim(),
                    QueryStatus = CollectionItemStatus.Success,
                    ProtectionStatus = GetVal(obj, "ProtectionStatus")?.ToString(),
                    ConversionStatus = GetVal(obj, "ConversionStatus")?.ToString(),
                    EncryptionMethod = GetVal(obj, "EncryptionMethod")?.ToString(),
                    LockStatus = GetVal(obj, "LockStatus")?.ToString(),
                    Note = "Status summary only; recovery keys and credentials are never queried."
                });
            }
        }
        else if (blRes?.Error is ManagementException mex && mex.ErrorCode is ManagementStatus.InvalidClass or ManagementStatus.InvalidNamespace or ManagementStatus.InvalidQuery)
        {
            bitlocker.Add(new BitLockerVolumeStatus
            {
                DriveLetterOrPath = "*",
                QueryStatus = CollectionItemStatus.Unsupported,
                ProtectionStatus = "NotAvailable",
                Note = $"Win32_EncryptableVolume unavailable ({mex.ErrorCode}); on Windows Home editions, check Settings -> Privacy & security -> Device encryption."
            });
        }
        else if (blRes?.Error is { } blEx)
        {
            var st = NativeErrorClassifier.ClassifyException(NativeApiNamespace.ComOrWmi, blEx);
            if (st == CollectionItemStatus.PermissionDenied) anyDenied = true;
            bitlocker.Add(new BitLockerVolumeStatus
            {
                DriveLetterOrPath = "*",
                QueryStatus = st,
                Note = $"BitLocker status query returned {st}: {blEx.Message}"
            });
            errors.Add(MakeErr("Storage:Win32_EncryptableVolume", blEx));
        }

        // 5. Enrich PhysicalDisks with DriveLetters and DeviceIoControl NVMe/SATA SMART attributes
        for (int i = 0; i < disks.Count; i++)
        {
            var d = disks[i];
            if (!d.DiskNumber.HasValue) continue;
            ct.ThrowIfCancellationRequested();

            var letters = partitions
                .Where(p => p.DiskNumber == d.DiskNumber && !string.IsNullOrWhiteSpace(p.DriveLetter))
                .Select(p => p.DriveLetter!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            string? driveLetters = letters.Count > 0 ? string.Join(" ", letters) : null;

            var probe = NativeStorageSmartProbe.TryQueryPhysicalDrive(
                d.DiskNumber.Value,
                d.BusType,
                d.MediaType,
                skipUsbPassThrough: skipUsbSmartPassThrough,
                diskSizeBytes: d.SizeBytes,
                operationalStatus: d.WindowsDiskOperationalStatus,
                logicalSectorBytes: d.LogicalSectorSize,
                cancellationToken: ct);
            var smart = d.Smart;
            if (probe.Supported && probe.Smart is { } ps)
            {
                smart = ps with
                {
                    DeviceReportedHealthStatus = ps.DeviceReportedHealthStatus ?? d.Smart.DeviceReportedHealthStatus ?? d.DeviceReportedHealth,
                    TemperatureCelsiusDeviceReported = ps.TemperatureCelsiusDeviceReported ?? d.Smart.TemperatureCelsiusDeviceReported,
                    WearPercentDeviceReported = ps.WearPercentDeviceReported ?? d.Smart.WearPercentDeviceReported,
                    PowerOnHours = ps.PowerOnHours ?? d.Smart.PowerOnHours,
                    ReadErrorsUncorrected = ps.ReadErrorsUncorrected ?? d.Smart.ReadErrorsUncorrected,
                    WriteErrorsUncorrected = ps.WriteErrorsUncorrected ?? d.Smart.WriteErrorsUncorrected
                };
            }
            else if (probe.AccessDenied && smart.CollectionStatus != CollectionItemStatus.Success)
            {
                smart = smart with
                {
                    CollectionStatus = CollectionItemStatus.PermissionDenied,
                    LimitationNote = probe.DiagnosticNote ?? smart.LimitationNote
                };
            }
            else if (!probe.Supported && !string.IsNullOrWhiteSpace(probe.DiagnosticNote) && smart.CollectionStatus != CollectionItemStatus.Success)
            {
                smart = smart with
                {
                    LimitationNote = probe.DiagnosticNote
                };
            }

            string? transferMode = d.BusType switch
            {
                "NVMe" => "NVM Express (PCIe)",
                "SATA" => "SATA / Serial ATA",
                "USB" => "USB Mass Storage",
                _ => d.BusType
            };

            disks[i] = d with
            {
                DriveLetters = driveLetters,
                TransferModeText = transferMode,
                StandardText = probe.StandardText ?? (string.Equals(d.BusType, "NVMe", StringComparison.OrdinalIgnoreCase) ? "NVM Express" : d.BusType),
                SupportedFeaturesText = probe.SupportedFeaturesText ?? (probe.Supported ? "S.M.A.R.T." : null),
                RotationRateText = probe.RotationRateText ?? (string.Equals(d.MediaType, "SSD", StringComparison.OrdinalIgnoreCase) || string.Equals(d.BusType, "NVMe", StringComparison.OrdinalIgnoreCase) ? "---- (SSD)" : null),
                Smart = smart
            };
        }

        // Sort physical disks alphabetically by primary drive letter (C:, D:, ..., X:, then unlettered by DiskNumber)
        disks.Sort((a, b) =>
        {
            var da = string.IsNullOrWhiteSpace(a.DriveLetters) ? "~" : a.DriveLetters;
            var db = string.IsNullOrWhiteSpace(b.DriveLetters) ? "~" : b.DriveLetters;
            int cmp = string.Compare(da, db, StringComparison.OrdinalIgnoreCase);
            return cmp != 0 ? cmp : (a.DiskNumber ?? int.MaxValue).CompareTo(b.DiskNumber ?? int.MaxValue);
        });

        var dto = new StorageSnapshotDto
        {
            PhysicalDisks = disks.ToImmutableArray(),
            Partitions = partitions.ToImmutableArray(),
            Volumes = volumes.ToImmutableArray(),
            BitLockerVolumes = bitlocker.ToImmutableArray(),
            UnallocatedSpaceNotes = unallocNotes.ToImmutableArray()
        };

        var overall = anySuccess
            ? (errors.Count == 0 && !anyTimedOut ? CollectionItemStatus.Success : CollectionItemStatus.Partial)
            : (anyDenied ? CollectionItemStatus.PermissionDenied : CollectionItemStatus.Failed);
        var execState = anyDetached
            ? "DetachedBackgroundWorkerStillRunning"
            : (anyTimedOut ? "SubqueryTimedOut" : "Completed");

        return new StorageQueryOutcome(overall, dto, errors.ToImmutableArray(), execState);
    }

    private static CollectionErrorDetail MakeTimeoutErr(string src, Exception? ex, bool detached) => new()
    {
        DataSource = src,
        ErrorCode = detached ? "MODULE_TIMEOUT_DETACHED" : "SUBQUERY_TIMEOUT",
        RawErrorMessage = ex?.Message ?? $"Module deadline expired before executing {src}.",
        ExceptionType = ex?.GetType().FullName ?? nameof(TimeoutException)
    };

    private static CollectionErrorDetail MakeErr(string src, Exception ex)
    {
        var errCode = ex is ManagementException mex
            ? $"WMI_{mex.ErrorCode}_0x{ex.HResult:X8}"
            : $"HResult_0x{ex.HResult:X8}";
        return new CollectionErrorDetail
        {
            DataSource = src,
            ErrorCode = errCode,
            RawErrorMessage = ex.Message,
            ExceptionType = ex.GetType().FullName,
            HResult = ex.HResult
        };
    }

    internal static string? MapPartitionTypeLabel(string? gptType, object? mbrType)
    {
        if (!string.IsNullOrWhiteSpace(gptType))
        {
            if (gptType.Equals("{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}", StringComparison.OrdinalIgnoreCase)) return "EFI";
            if (gptType.Equals("{e3c9e316-0b5c-4db8-817d-f92df00215ae}", StringComparison.OrdinalIgnoreCase)) return "MSR";
            if (gptType.Equals("{de94bba4-06d1-4d40-a16a-bfd50179d6ac}", StringComparison.OrdinalIgnoreCase)) return "Recovery";
            if (gptType.Equals("{ebd0a0a2-b9e5-4433-87c0-68b6b72699c7}", StringComparison.OrdinalIgnoreCase)) return "BasicData";
            return $"GPT:{gptType}";
        }
        return TryInt(mbrType) switch
        {
            7 => "IFS",
            11 or 12 => "FAT32",
            27 => "Recovery",
            66 => "LDM",
            239 => "EFI",
            { } other => $"MBR:{other}",
            _ => null
        };
    }

    private static int? TryInt(object? v) => v is null ? null : int.TryParse(v.ToString(), out var i) ? i : null;
    private static ulong? TryUlong(object? v) => v is null ? null : ulong.TryParse(v.ToString(), out var u) ? u : null;
    private static string? MapPartitionStyle(int? s) => s switch { 1 => "MBR", 2 => "GPT", 0 => "RAW", _ => s?.ToString() };
    private static string? MapHealth(int? h) => h switch { 0 => "Healthy", 1 => "Warning", 2 => "Unhealthy", _ => "Unknown" };
    private static string? MapMediaType(int? m) => m switch { 3 => "HDD", 4 => "SSD", 5 => "SCM", 0 => "Unspecified", _ => m?.ToString() };
    private static string? MapBusType(int? b) => b switch
    {
        1 => "SCSI", 3 => "ATA", 7 => "USB", 8 => "RAID", 10 => "SAS", 11 => "SATA", 14 => "Virtual", 17 => "NVMe", _ => b?.ToString()
    };
    private static string FormatOpStatus(object? v)
    {
        if (v is ushort[] arr && arr.Length > 0)
        {
            return string.Join(",", arr.Select(c => c switch
            {
                2 => "OK(2)",
                3 => "Degraded(3)",
                53264 => "Online(53264)",
                53265 => "NotReady(53265)",
                53266 => "NoMedia(53266)",
                53267 => "Offline(53267)",
                _ => c.ToString()
            }));
        }
        return v?.ToString() ?? "Unknown";
    }

    public static string? MapFileSystemType(string? rawType) => rawType?.Trim() switch
    {
        null or "" => null,
        "0" => "Unknown",
        "2" => "UFS",
        "3" => "HFS",
        "4" => "FAT",
        "5" => "FAT16",
        "6" => "FAT32",
        "7" => "NTFS4",
        "8" => "NTFS5",
        "9" => "XFS",
        "10" => "AFS",
        "11" => "EXT2",
        "12" => "EXT3",
        "13" => "ReiserFS",
        "14" => "NTFS",
        "15" => "ReFS",
        "32768" or "0x8000" => "CSVFS_NTFS",
        "32769" or "0x8001" => "CSVFS_ReFS",
        var other => other
    };

    private static bool? TryQueryVolumeDirtyBit(string? driveLetter, string? volumePath = null)
    {
        string? targetPath = null;
        if (!string.IsNullOrWhiteSpace(driveLetter) && driveLetter.Length >= 2 && char.IsLetter(driveLetter[0]))
        {
            targetPath = $"\\\\.\\{char.ToUpperInvariant(driveLetter[0])}:";
        }
        else if (!string.IsNullOrWhiteSpace(volumePath) && volumePath.StartsWith(@"\\?\Volume{", StringComparison.OrdinalIgnoreCase))
        {
            targetPath = volumePath.TrimEnd('\\');
        }
        if (targetPath is null) return null;

        try
        {
            // FSCTL_IS_VOLUME_DIRTY requires GENERIC_READ on a volume root handle; FILE_READ_ATTRIBUTES alone returns ERROR_INVALID_FUNCTION (1) on NTFS.
            const uint GENERIC_READ = 0x80000000;
            const uint FILE_SHARE_READ_WRITE_DELETE = 0x00000001 | 0x00000002 | 0x00000004;
            const uint OPEN_EXISTING = 3;
            const uint FSCTL_IS_VOLUME_DIRTY = 0x00090078;

            using var handle = CreateFileW(
                targetPath,
                GENERIC_READ,
                FILE_SHARE_READ_WRITE_DELETE,
                IntPtr.Zero,
                OPEN_EXISTING,
                0,
                IntPtr.Zero);

            if (handle.IsInvalid) return null;

            if (DeviceIoControl(handle, FSCTL_IS_VOLUME_DIRTY, IntPtr.Zero, 0, out uint flags, 4, out uint bytesReturned, IntPtr.Zero) &&
                bytesReturned >= 4)
            {
                return (flags & 0x00000001) != 0; // VOLUME_IS_DIRTY
            }
            return null;
        }
        catch
        {
            return null;
        }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(
        Microsoft.Win32.SafeHandles.SafeFileHandle hDevice,
        uint dwIoControlCode,
        IntPtr lpInBuffer,
        uint nInBufferSize,
        out uint lpOutBuffer,
        uint nOutBufferSize,
        out uint lpBytesReturned,
        IntPtr lpOverlapped);
}
