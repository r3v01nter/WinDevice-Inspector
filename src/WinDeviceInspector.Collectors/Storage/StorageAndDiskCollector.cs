using System.Collections.Immutable;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.Storage;

public sealed class StorageAndDiskCollector : IDiagnosticCollectorModule
{
    private readonly IStorageQueryClient _client;

    public StorageAndDiskCollector(IStorageQueryClient client)
    {
        _client = client;
        if (client is NativeStorageQueryClient native)
            native.SetModuleTimeoutIfNotOverridden(DefaultTimeout);
    }

    public string ModuleId => "storage_disks";
    public int ChapterNumber => 8;
    public string DisplayNameZh => "存储设备与磁盘管理";
    public string DisplayNameEn => "Storage & Disk Management";
    public TimeSpan DefaultTimeout => TimeSpan.FromSeconds(15);

    public async Task<ModuleExecutionResult> CollectAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
    {
        var started = DateTimeOffset.UtcNow;
        var res = await _client.QueryStorageAsync(privilege, cancellationToken).ConfigureAwait(false);
        var ended = DateTimeOffset.UtcNow;
        var count = (res.Snapshot?.PhysicalDisks.Length ?? 0) + (res.Snapshot?.Volumes.Length ?? 0);

        return new ModuleExecutionResult
        {
            ModuleId = ModuleId,
            ChapterNumber = ChapterNumber,
            DisplayNameZh = DisplayNameZh,
            DisplayNameEn = DisplayNameEn,
            Status = res.Status,
            DataSource = "WMI:MSFT_Storage+Win32_EncryptableVolume",
            StartedAtUtc = started,
            EndedAtUtc = ended,
            Privilege = privilege,
            ExecutionState = res.ExecutionState,
            ParsedData = res.Snapshot,
            MatchedCount = count,
            Errors = res.Errors,
            Notes = ImmutableArray.Create("NOTE:SMART_DEVICE_REPORTED_UNCALIBRATED", "NOTE:BITLOCKER_NO_RECOVERY_KEY"),
            EvidenceSources = ImmutableArray.Create(new EvidenceSourceRecord
            {
                ApiName = "ROOT\\Microsoft\\Windows\\Storage + MicrosoftVolumeEncryption",
                QueryTarget = "MSFT_PhysicalDisk/MSFT_Disk/MSFT_Partition/MSFT_Volume/MSFT_StorageReliabilityCounter/Win32_EncryptableVolume",
                PrivilegeUsed = privilege,
                StartedAtUtc = started,
                DurationMs = (long)(ended - started).TotalMilliseconds,
                RecordCount = count,
                CalibrationType = "DeviceReportedUncalibrated"
            })
        };
    }
}
