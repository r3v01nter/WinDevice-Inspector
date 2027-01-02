using System.Collections.Immutable;
using System.Management;
using Microsoft.Win32;
using WinDeviceInspector.Collectors.SystemInfo;
using WinDeviceInspector.Core.Classification;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.Security;

public sealed record SecurityQueryOutcome(
    CollectionItemStatus Status,
    WindowsSecuritySnapshotDto Snapshot,
    ImmutableArray<CollectionErrorDetail> Errors,
    string ExecutionState = "Completed");

public interface ISecurityQueryClient
{
    Task<SecurityQueryOutcome> QuerySecurityAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken);
}

/// <summary>
/// Ch13 Windows 安全状态只读采集客户端（绝不读取密码、恢复密钥、凭据或令牌）。
/// </summary>
public sealed class NativeSecurityQueryClient : ISecurityQueryClient
{
    private readonly INativeSystemQueryClient _cimClient;
    private TimeSpan _defaultTimeout;
    private readonly bool _hasExplicitTimeout;

    public NativeSecurityQueryClient(INativeSystemQueryClient? cimClient = null, TimeSpan? defaultTimeout = null)
    {
        _cimClient = cimClient ?? new WindowsCimSystemQueryClient();
        _hasExplicitTimeout = defaultTimeout is { TotalMilliseconds: > 0 };
        _defaultTimeout = _hasExplicitTimeout ? defaultTimeout!.Value : TimeSpan.FromSeconds(12);
    }

    internal void SetModuleTimeoutIfNotOverridden(TimeSpan timeout)
    {
        if (!_hasExplicitTimeout && timeout > TimeSpan.Zero)
            _defaultTimeout = timeout;
    }

    public Task<SecurityQueryOutcome> QuerySecurityAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
        => QueryCoreAsync(cancellationToken);

    private async Task<SecurityQueryOutcome> QueryCoreAsync(CancellationToken ct)
    {
        var deadlineUtc = DateTimeOffset.UtcNow + _defaultTimeout;
        var errors = new List<CollectionErrorDetail>();
        bool anySuccess = false;
        bool anyDetached = false;
        bool anyTimedOut = false;

        // 1. Defender status
        var defStatus = CollectionItemStatus.Unavailable;
        bool? defAv = null, defRtp = null;
        string? defSigVer = null, defSigUpd = null;
        ct.ThrowIfCancellationRequested();
        var defTimeout = WindowsCimSystemQueryClient.AllocateSubqueryTimeout(deadlineUtc, remainingSubqueries: 3);
        if (defTimeout > TimeSpan.Zero)
        {
            var defRes = await _cimClient.QueryClassRowsAsync(
                @"\\.\ROOT\Microsoft\Windows\Defender",
                "MSFT_MpComputerStatus",
                ["AntivirusEnabled", "RealTimeProtectionEnabled", "AntivirusSignatureVersion", "AntivirusSignatureLastUpdated"],
                defTimeout,
                ct).ConfigureAwait(false);
            if (defRes.Succeeded)
            {
                if (defRes.Rows.Count > 0)
                {
                    var obj = defRes.Rows[0];
                    anySuccess = true;
                    defStatus = CollectionItemStatus.Success;
                    defAv = obj.TryGetValue("AntivirusEnabled", out var avObj) ? avObj as bool? : null;
                    defRtp = obj.TryGetValue("RealTimeProtectionEnabled", out var rtpObj) ? rtpObj as bool? : null;
                    defSigVer = obj.TryGetValue("AntivirusSignatureVersion", out var svObj) ? svObj?.ToString() : null;
                    defSigUpd = obj.TryGetValue("AntivirusSignatureLastUpdated", out var suObj) ? suObj?.ToString() : null;
                }
            }
            else if (defRes.TimedOut)
            {
                anyTimedOut = true;
                if (defRes.BackgroundWorkerStillRunning) anyDetached = true;
                defStatus = CollectionItemStatus.Failed;
                errors.Add(MakeTimeoutErr("Security:MSFT_MpComputerStatus", defRes.Error, defRes.BackgroundWorkerStillRunning));
            }
            else if (defRes.Error is { } defEx)
            {
                defStatus = NativeErrorClassifier.ClassifyException(NativeApiNamespace.ComOrWmi, defEx);
                errors.Add(MakeErr("Security:MSFT_MpComputerStatus", defEx));
            }
        }
        else
        {
            anyTimedOut = true;
            defStatus = CollectionItemStatus.Failed;
            errors.Add(MakeTimeoutErr("Security:MSFT_MpComputerStatus", null, detached: false));
        }

        // 2. Firewall Profiles (read-only registry)
        var fwProfiles = new List<FirewallProfileInfo>();
        foreach (var (profName, regPath) in new[]
        {
            ("Domain", @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\DomainProfile"),
            ("Private", @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\StandardProfile"),
            ("Public", @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\PublicProfile")
        })
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                using var k = Registry.LocalMachine.OpenSubKey(regPath, writable: false);
                var val = k?.GetValue("EnableFirewall");
                if (val is int iv)
                {
                    anySuccess = true;
                    fwProfiles.Add(new FirewallProfileInfo { ProfileName = profName, Enabled = iv != 0, QueryStatus = CollectionItemStatus.Success });
                }
                else
                {
                    fwProfiles.Add(new FirewallProfileInfo { ProfileName = profName, Enabled = null, QueryStatus = CollectionItemStatus.Unavailable });
                }
            }
            catch (Exception ex)
            {
                fwProfiles.Add(new FirewallProfileInfo { ProfileName = profName, Enabled = null, QueryStatus = NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, ex) });
                errors.Add(MakeErr($"Security:Firewall:{profName}", ex));
            }
        }

        // 3. TPM (ROOT\CIMV2\Security\MicrosoftTpm)
        var tpmStatus = CollectionItemStatus.Unavailable;
        bool? tpmPresent = null, tpmEnabled = null;
        string? tpmSpec = null;
        ct.ThrowIfCancellationRequested();
        var tpmTimeout = WindowsCimSystemQueryClient.AllocateSubqueryTimeout(deadlineUtc, remainingSubqueries: 2);
        if (tpmTimeout > TimeSpan.Zero)
        {
            var tpmRes = await _cimClient.QueryClassRowsAsync(
                @"\\.\ROOT\CIMV2\Security\MicrosoftTpm",
                "Win32_Tpm",
                ["IsEnabled_InitialValue", "SpecVersion"],
                tpmTimeout,
                ct).ConfigureAwait(false);
            if (tpmRes.Succeeded)
            {
                if (tpmRes.Rows.Count > 0)
                {
                    var obj = tpmRes.Rows[0];
                    anySuccess = true;
                    tpmStatus = CollectionItemStatus.Success;
                    tpmPresent = true;
                    tpmEnabled = obj.TryGetValue("IsEnabled_InitialValue", out var enObj) ? enObj as bool? : null;
                    tpmSpec = obj.TryGetValue("SpecVersion", out var spObj) ? spObj?.ToString() : null;
                }
                else
                {
                    tpmStatus = CollectionItemStatus.NotFound;
                    tpmPresent = false;
                }
            }
            else if (tpmRes.TimedOut)
            {
                anyTimedOut = true;
                if (tpmRes.BackgroundWorkerStillRunning) anyDetached = true;
                tpmStatus = CollectionItemStatus.Failed;
                errors.Add(MakeTimeoutErr("Security:Win32_Tpm", tpmRes.Error, tpmRes.BackgroundWorkerStillRunning));
            }
            else if (tpmRes.Error is { } tpmEx)
            {
                tpmStatus = NativeErrorClassifier.ClassifyException(NativeApiNamespace.TbsTpm, tpmEx);
                errors.Add(MakeErr("Security:Win32_Tpm", tpmEx));
            }
        }
        else
        {
            anyTimedOut = true;
            tpmStatus = CollectionItemStatus.Failed;
            errors.Add(MakeTimeoutErr("Security:Win32_Tpm", null, detached: false));
        }

        // 4. Secure Boot (read-only registry)
        ct.ThrowIfCancellationRequested();
        var (sbStatus, sbEnabled) = ReadRegBool(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled", errors, "Security:SecureBoot");
        if (sbStatus == CollectionItemStatus.Success) anySuccess = true;

        // 5. UAC (read-only registry)
        ct.ThrowIfCancellationRequested();
        var (uacStatus, uacEnabled) = ReadRegBool(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA", errors, "Security:UAC");
        string? uacPrompt = null;
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", writable: false);
            uacPrompt = k?.GetValue("ConsentPromptBehaviorAdmin")?.ToString();
        }
        catch { }
        if (uacStatus == CollectionItemStatus.Success) anySuccess = true;

        // 6. HVCI / Memory Integrity (read-only registry, fallback to Win32_DeviceGuard WMI)
        ct.ThrowIfCancellationRequested();
        var (hvciStatus, hvciEnabled) = ReadRegBool(@"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", errors, "Security:HVCI");
        if (hvciStatus != CollectionItemStatus.Success)
        {
            var dgTimeout = WindowsCimSystemQueryClient.AllocateSubqueryTimeout(deadlineUtc, remainingSubqueries: 1);
            if (dgTimeout > TimeSpan.Zero)
            {
                var dgRes = await _cimClient.QueryClassRowsAsync(
                    @"\\.\ROOT\Microsoft\Windows\DeviceGuard",
                    "Win32_DeviceGuard",
                    ["SecurityServicesRunning", "VirtualizationBasedSecurityStatus"],
                    dgTimeout,
                    ct).ConfigureAwait(false);
                if (dgRes.Succeeded && dgRes.Rows.Count > 0)
                {
                    var running = dgRes.Rows[0].TryGetValue("SecurityServicesRunning", out var rObj) ? rObj as uint[] ?? Array.Empty<uint>() : Array.Empty<uint>();
                    hvciEnabled = running.Contains(2u);
                    hvciStatus = CollectionItemStatus.Success;
                }
                else if (dgRes.TimedOut)
                {
                    anyTimedOut = true;
                    if (dgRes.BackgroundWorkerStillRunning) anyDetached = true;
                    errors.Add(MakeTimeoutErr("Security:Win32_DeviceGuard", dgRes.Error, dgRes.BackgroundWorkerStillRunning));
                }
            }
            else
            {
                anyTimedOut = true;
                errors.Add(MakeTimeoutErr("Security:Win32_DeviceGuard", null, detached: false));
            }
        }
        if (hvciStatus == CollectionItemStatus.Success) anySuccess = true;

        var dto = new WindowsSecuritySnapshotDto
        {
            DefenderStatus = defStatus,
            DefenderAntivirusEnabled = defAv,
            DefenderRealTimeProtectionEnabled = defRtp,
            DefenderSignatureVersion = defSigVer,
            DefenderSignatureUpdatedRaw = defSigUpd,
            FirewallProfiles = fwProfiles.ToImmutableArray(),
            TpmQueryStatus = tpmStatus,
            TpmPresent = tpmPresent,
            TpmEnabled = tpmEnabled,
            TpmSpecVersion = tpmSpec,
            SecureBootQueryStatus = sbStatus,
            SecureBootEnabled = sbEnabled,
            UacQueryStatus = uacStatus,
            UacEnabled = uacEnabled,
            UacConsentPromptBehavior = uacPrompt,
            HvciQueryStatus = hvciStatus,
            HvciEnabled = hvciEnabled
        };

        bool anyFailed = errors.Count > 0 || anyTimedOut ||
                         defStatus == CollectionItemStatus.Failed ||
                         tpmStatus == CollectionItemStatus.Failed ||
                         sbStatus == CollectionItemStatus.Failed ||
                         uacStatus == CollectionItemStatus.Failed ||
                         hvciStatus == CollectionItemStatus.Failed;
        var overall = anySuccess
            ? (anyFailed ? CollectionItemStatus.Partial : CollectionItemStatus.Success)
            : CollectionItemStatus.Failed;
        var execState = anyDetached
            ? "DetachedBackgroundWorkerStillRunning"
            : (anyTimedOut ? "SubqueryTimedOut" : "Completed");

        return new SecurityQueryOutcome(overall, dto, errors.ToImmutableArray(), execState);
    }

    private static CollectionErrorDetail MakeTimeoutErr(string src, Exception? ex, bool detached) => new()
    {
        DataSource = src,
        ErrorCode = detached ? "MODULE_TIMEOUT_DETACHED" : "SUBQUERY_TIMEOUT",
        RawErrorMessage = ex?.Message ?? $"Module deadline expired before executing {src}.",
        ExceptionType = ex?.GetType().FullName ?? nameof(TimeoutException)
    };

    private static (CollectionItemStatus Status, bool? Value) ReadRegBool(string path, string valName, List<CollectionErrorDetail> errors, string source)
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(path, writable: false);
            var v = k?.GetValue(valName);
            return v is int iv ? (CollectionItemStatus.Success, iv != 0) : (CollectionItemStatus.Unavailable, null);
        }
        catch (Exception ex)
        {
            errors.Add(MakeErr(source, ex));
            return (NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, ex), null);
        }
    }

    private static CollectionErrorDetail MakeErr(string src, Exception ex) => new()
    {
        DataSource = src,
        ErrorCode = ex is ManagementException mex ? $"WMI_{mex.ErrorCode}_0x{ex.HResult:X8}" : $"HResult_0x{ex.HResult:X8}",
        RawErrorMessage = ex.Message,
        ExceptionType = ex.GetType().FullName,
        HResult = ex.HResult
    };
}

public sealed class WindowsSecurityCollector : IDiagnosticCollectorModule
{
    private readonly ISecurityQueryClient _client;
    public WindowsSecurityCollector(ISecurityQueryClient client)
    {
        _client = client;
        if (client is NativeSecurityQueryClient native)
            native.SetModuleTimeoutIfNotOverridden(DefaultTimeout);
    }

    public string ModuleId => "windows_security";
    public int ChapterNumber => 13;
    public string DisplayNameZh => "Windows 安全状态";
    public string DisplayNameEn => "Windows Security";
    public TimeSpan DefaultTimeout => TimeSpan.FromSeconds(12);

    public async Task<ModuleExecutionResult> CollectAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
    {
        var started = DateTimeOffset.UtcNow;
        var res = await _client.QuerySecurityAsync(privilege, cancellationToken).ConfigureAwait(false);
        var ended = DateTimeOffset.UtcNow;
        return new ModuleExecutionResult
        {
            ModuleId = ModuleId,
            ChapterNumber = ChapterNumber,
            DisplayNameZh = DisplayNameZh,
            DisplayNameEn = DisplayNameEn,
            Status = res.Status,
            DataSource = "WMI:Defender+TPM+ReadOnlyRegistry",
            StartedAtUtc = started,
            EndedAtUtc = ended,
            Privilege = privilege,
            ExecutionState = res.ExecutionState,
            ParsedData = res.Snapshot,
            MatchedCount = res.Snapshot.FirewallProfiles.Length,
            Errors = res.Errors,
            Notes = ImmutableArray.Create(
                "NOTE:SECURITY_STATUS_ONLY_NO_KEYS_OR_CREDENTIALS",
                "NOTE:TPM_ENABLED_SOURCE=Win32_Tpm.IsEnabled_InitialValue(boot-time initial value, not guaranteed live runtime state)")
        };
    }
}
