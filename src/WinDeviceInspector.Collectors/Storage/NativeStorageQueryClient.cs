using System.Collections.Immutable;
using System.Management;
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

    public NativeStorageQueryClient(Func<bool>? skipUsbSmartPassThrough = null)
        => _skipUsbSmartPassThrough = skipUsbSmartPassThrough;

    public Task<StorageQueryOutcome> QueryStorageAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
    {
        return Task.Run(() => QueryCore(privilege, _skipUsbSmartPassThrough?.Invoke() == true, cancellationToken), cancellationToken);
    }

    private static StorageQueryOutcome QueryCore(ExecutionPrivilegeLevel privilege, bool skipUsbSmartPassThrough, CancellationToken ct)
    {
        var errors = new List<CollectionErrorDetail>();
        var disks = new List<PhysicalDiskInfo>();
        var partitions = new List<DiskPartitionInfo>();
        var volumes = new List<StorageVolumeInfo>();
        var bitlocker = new List<BitLockerVolumeStatus>();
        var unallocNotes = new List<string>();
        bool anySuccess = false;
        bool anyDenied = false;

        // 1. MSFT_Disk + MSFT_PhysicalDisk + MSFT_StorageReliabilityCounter (ROOT\Microsoft\Windows\Storage)
        var reliabilityByDiskId = new Dictionary<string, SmartHealthInfo>(StringComparer.OrdinalIgnoreCase);
        try
        {
            ct.ThrowIfCancellationRequested();
            using var relSearcher = new ManagementObjectSearcher(@"\\.\ROOT\Microsoft\Windows\Storage",
                "SELECT DeviceId, Temperature, Wear, PowerOnHours, ReadErrorsUncorrected, WriteErrorsUncorrected FROM MSFT_StorageReliabilityCounter");
            foreach (ManagementBaseObject obj in relSearcher.Get())
            {
                var did = obj["DeviceId"]?.ToString();
                if (string.IsNullOrWhiteSpace(did)) continue;
                reliabilityByDiskId[did] = new SmartHealthInfo
                {
                    CollectionStatus = CollectionItemStatus.Success,
                    CalibrationType = "DeviceReportedUncalibrated",
                    TemperatureCelsiusDeviceReported = TryInt(obj["Temperature"]),
                    WearPercentDeviceReported = TryInt(obj["Wear"]),
                    PowerOnHours = TryUlong(obj["PowerOnHours"]),
                    ReadErrorsUncorrected = TryUlong(obj["ReadErrorsUncorrected"]),
                    WriteErrorsUncorrected = TryUlong(obj["WriteErrorsUncorrected"]),
                    LimitationNote = "Device-reported SMART/reliability counters (uncalibrated; does not measure PSU quality)."
                };
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            var st = NativeErrorClassifier.ClassifyException(NativeApiNamespace.ComOrWmi, ex);
            if (st == CollectionItemStatus.PermissionDenied) anyDenied = true;
            errors.Add(MakeErr("Storage:MSFT_StorageReliabilityCounter", ex));
        }

        try
        {
            ct.ThrowIfCancellationRequested();
            var physByNum = new Dictionary<int, (string? Bus, string? Media, string? Health, string? Fw, string? Serial, string? Model, string? Mfg, string? DevId)>();
            using (var pSearcher = new ManagementObjectSearcher(@"\\.\ROOT\Microsoft\Windows\Storage",
                "SELECT DeviceId, FriendlyName, Manufacturer, Model, SerialNumber, FirmwareVersion, BusType, MediaType, HealthStatus FROM MSFT_PhysicalDisk"))
            {
                foreach (ManagementBaseObject obj in pSearcher.Get())
                {
                    var devId = obj["DeviceId"]?.ToString();
                    if (int.TryParse(devId, out var num))
                    {
                        physByNum[num] = (
                            MapBusType(TryInt(obj["BusType"])),
                            MapMediaType(TryInt(obj["MediaType"])),
                            MapHealth(TryInt(obj["HealthStatus"])),
                            obj["FirmwareVersion"]?.ToString()?.Trim(),
                            obj["SerialNumber"]?.ToString()?.Trim(),
                            obj["Model"]?.ToString()?.Trim(),
                            obj["Manufacturer"]?.ToString()?.Trim(),
                            devId);
                    }
                }
            }

            using var dSearcher = new ManagementObjectSearcher(@"\\.\ROOT\Microsoft\Windows\Storage",
                "SELECT Number, FriendlyName, Manufacturer, Model, SerialNumber, FirmwareVersion, BusType, PartitionStyle, Size, AllocatedSize, LogicalSectorSize, OperationalStatus, HealthStatus, IsOffline, IsReadOnly FROM MSFT_Disk");
            foreach (ManagementBaseObject obj in dSearcher.Get())
            {
                anySuccess = true;
                var num = TryInt(obj["Number"]);
                var size = TryUlong(obj["Size"]);
                var alloc = TryUlong(obj["AllocatedSize"]);
                if (size.HasValue && alloc.HasValue && size.Value > alloc.Value && (size.Value - alloc.Value) >= 1024UL * 1024UL)
                {
                    unallocNotes.Add($"Disk #{num}: Unallocated={(size.Value - alloc.Value) / (1024UL * 1024UL)} MiB");
                }

                string? bus = MapBusType(TryInt(obj["BusType"]));
                string? media = null;
                string? devHealth = MapHealth(TryInt(obj["HealthStatus"]));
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
                    FriendlyName = obj["FriendlyName"]?.ToString()?.Trim(),
                    Manufacturer = obj["Manufacturer"]?.ToString()?.Trim(),
                    Model = obj["Model"]?.ToString()?.Trim(),
                    SerialNumber = obj["SerialNumber"]?.ToString()?.Trim(),
                    FirmwareVersion = obj["FirmwareVersion"]?.ToString()?.Trim(),
                    BusType = bus,
                    MediaType = media,
                    PartitionStyle = MapPartitionStyle(TryInt(obj["PartitionStyle"])),
                    SizeBytes = size,
                    LogicalSectorSize = TryUlong(obj["LogicalSectorSize"]) is ulong lss && lss is >= 512 and <= 4096 ? (uint)lss : null,
                    WindowsDiskOperationalStatus = FormatOpStatus(obj["OperationalStatus"]),
                    DeviceReportedHealth = devHealth,
                    SoftwareReferenceCategory = bus == "USB" ? "RemovableOrUsbExternal" : "InternalOrFixed",
                    IsOfflineOrReadOnly = (obj["IsOffline"] is true) || (obj["IsReadOnly"] is true),
                    Smart = smart
                });
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            var st = NativeErrorClassifier.ClassifyException(NativeApiNamespace.ComOrWmi, ex);
            if (st == CollectionItemStatus.PermissionDenied) anyDenied = true;
            errors.Add(MakeErr("Storage:MSFT_Disk", ex));
        }

        // 2. Partitions (MSFT_Partition: WMI exposes MbrType + GptType rather than CDXML-computed Type)
        try
        {
            ct.ThrowIfCancellationRequested();
            using var partSearcher = new ManagementObjectSearcher(@"\\.\ROOT\Microsoft\Windows\Storage",
                "SELECT DiskNumber, PartitionNumber, DriveLetter, Offset, Size, MbrType, GptType, IsHidden, IsBoot, IsSystem FROM MSFT_Partition");
            foreach (ManagementBaseObject obj in partSearcher.Get())
            {
                anySuccess = true;
                var dlObj = obj["DriveLetter"];
                string? dl = dlObj is char ch && ch != '\0' ? $"{ch}:" : (dlObj?.ToString()?.Trim('\0', ' ') is { Length: > 0 } s ? (s.EndsWith(':') ? s : s + ":") : null);
                var gptType = obj["GptType"]?.ToString()?.Trim();
                partitions.Add(new DiskPartitionInfo
                {
                    DiskNumber = TryInt(obj["DiskNumber"]),
                    PartitionNumber = TryInt(obj["PartitionNumber"]),
                    PartitionTypeLabel = MapPartitionTypeLabel(gptType, obj["MbrType"]),
                    DriveLetter = dl,
                    OffsetBytes = TryUlong(obj["Offset"]),
                    SizeBytes = TryUlong(obj["Size"]),
                    IsHidden = obj["IsHidden"] as bool?,
                    IsBoot = obj["IsBoot"] as bool?,
                    IsSystem = obj["IsSystem"] as bool?,
                    GptTypeGuid = gptType
                });
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            errors.Add(MakeErr("Storage:MSFT_Partition", ex));
        }

        // 3. Volumes (MSFT_Volume)
        try
        {
            ct.ThrowIfCancellationRequested();
            using var volSearcher = new ManagementObjectSearcher(@"\\.\ROOT\Microsoft\Windows\Storage",
                "SELECT Path, DriveLetter, FileSystemLabel, FileSystem, FileSystemType, Size, SizeRemaining, HealthStatus, OperationalStatus FROM MSFT_Volume");
            foreach (ManagementBaseObject obj in volSearcher.Get())
            {
                anySuccess = true;
                var dlObj = obj["DriveLetter"];
                string? dl = dlObj is char ch && ch != '\0' ? $"{ch}:" : (dlObj?.ToString()?.Trim('\0', ' ') is { Length: > 0 } s ? (s.EndsWith(':') ? s : s + ":") : null);
                var volPath = obj["Path"]?.ToString()?.Trim();
                var fsName = obj["FileSystem"]?.ToString()?.Trim();
                var rawFsType = obj["FileSystemType"]?.ToString()?.Trim();
                var fsDisplay = !string.IsNullOrWhiteSpace(fsName)
                    ? fsName
                    : MapFileSystemType(rawFsType);
                volumes.Add(new StorageVolumeInfo
                {
                    VolumePath = volPath,
                    DriveLetter = dl,
                    FileSystemLabel = obj["FileSystemLabel"]?.ToString()?.Trim(),
                    FileSystemType = fsDisplay,
                    SizeBytes = TryUlong(obj["Size"]),
                    SizeRemainingBytes = TryUlong(obj["SizeRemaining"]),
                    VolumeMountState = dl is not null ? "MountedWithDriveLetter" : "MountedNoDriveLetter",
                    FileSystemAccessState = string.IsNullOrWhiteSpace(fsDisplay) || fsDisplay == "Unknown" ? "RawOrUnrecognized" : "RecognizedFileSystem",
                    IsDirty = TryQueryVolumeDirtyBit(dl, volPath),
                    HealthStatus = MapHealth(TryInt(obj["HealthStatus"]))
                });
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            errors.Add(MakeErr("Storage:MSFT_Volume", ex));
        }

        // 4. BitLocker status only (NEVER reads recovery keys or protectors!)
        try
        {
            ct.ThrowIfCancellationRequested();
            using var blSearcher = new ManagementObjectSearcher(@"\\.\ROOT\CIMV2\Security\MicrosoftVolumeEncryption",
                "SELECT DriveLetter, ProtectionStatus, ConversionStatus, EncryptionMethod, LockStatus FROM Win32_EncryptableVolume");
            foreach (ManagementBaseObject obj in blSearcher.Get())
            {
                anySuccess = true;
                bitlocker.Add(new BitLockerVolumeStatus
                {
                    DriveLetterOrPath = obj["DriveLetter"]?.ToString()?.Trim(),
                    QueryStatus = CollectionItemStatus.Success,
                    ProtectionStatus = obj["ProtectionStatus"]?.ToString(),
                    ConversionStatus = obj["ConversionStatus"]?.ToString(),
                    EncryptionMethod = obj["EncryptionMethod"]?.ToString(),
                    LockStatus = obj["LockStatus"]?.ToString(),
                    Note = "Status summary only; recovery keys and credentials are never queried."
                });
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (ManagementException mex) when (mex.ErrorCode is ManagementStatus.InvalidClass or ManagementStatus.InvalidNamespace or ManagementStatus.InvalidQuery)
        {
            // BitLocker WMI provider is absent/disabled on Windows Home editions — report honestly as Unsupported and point to Device Encryption UI.
            bitlocker.Add(new BitLockerVolumeStatus
            {
                DriveLetterOrPath = "*",
                QueryStatus = CollectionItemStatus.Unsupported,
                ProtectionStatus = "NotAvailable",
                Note = $"Win32_EncryptableVolume unavailable ({mex.ErrorCode}); on Windows Home editions, check Settings -> Privacy & security -> Device encryption."
            });
        }
        catch (Exception ex)
        {
            var st = NativeErrorClassifier.ClassifyException(NativeApiNamespace.ComOrWmi, ex);
            if (st == CollectionItemStatus.PermissionDenied) anyDenied = true;
            bitlocker.Add(new BitLockerVolumeStatus
            {
                DriveLetterOrPath = "*",
                QueryStatus = st,
                Note = $"BitLocker status query returned {st}: {ex.Message}"
            });
            errors.Add(MakeErr("Storage:Win32_EncryptableVolume", ex));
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
            ? (errors.Count == 0 ? CollectionItemStatus.Success : CollectionItemStatus.Partial)
            : (anyDenied ? CollectionItemStatus.PermissionDenied : CollectionItemStatus.Failed);

        return new StorageQueryOutcome(overall, dto, errors.ToImmutableArray());
    }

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
