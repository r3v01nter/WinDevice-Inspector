using System.Collections.Immutable;
using System.Management;
using Microsoft.Win32;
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
    public Task<SecurityQueryOutcome> QuerySecurityAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
    {
        return Task.Run(() => QueryCore(cancellationToken), cancellationToken);
    }

    private static SecurityQueryOutcome QueryCore(CancellationToken ct)
    {
        var errors = new List<CollectionErrorDetail>();
        bool anySuccess = false;

        // 1. Defender status
        var defStatus = CollectionItemStatus.Unavailable;
        bool? defAv = null, defRtp = null;
        string? defSigVer = null, defSigUpd = null;
        try
        {
            ct.ThrowIfCancellationRequested();
            using var s = new ManagementObjectSearcher(@"\\.\ROOT\Microsoft\Windows\Defender",
                "SELECT AntivirusEnabled, RealTimeProtectionEnabled, AntivirusSignatureVersion, AntivirusSignatureLastUpdated FROM MSFT_MpComputerStatus");
            foreach (ManagementBaseObject obj in s.Get())
            {
                anySuccess = true;
                defStatus = CollectionItemStatus.Success;
                defAv = obj["AntivirusEnabled"] as bool?;
                defRtp = obj["RealTimeProtectionEnabled"] as bool?;
                defSigVer = obj["AntivirusSignatureVersion"]?.ToString();
                defSigUpd = obj["AntivirusSignatureLastUpdated"]?.ToString();
                break;
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            defStatus = NativeErrorClassifier.ClassifyException(NativeApiNamespace.ComOrWmi, ex);
            errors.Add(MakeErr("Security:MSFT_MpComputerStatus", ex));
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
        try
        {
            ct.ThrowIfCancellationRequested();
            using var s = new ManagementObjectSearcher(@"\\.\ROOT\CIMV2\Security\MicrosoftTpm",
                "SELECT IsEnabled_InitialValue, SpecVersion FROM Win32_Tpm");
            bool found = false;
            foreach (ManagementBaseObject obj in s.Get())
            {
                found = true;
                anySuccess = true;
                tpmStatus = CollectionItemStatus.Success;
                tpmPresent = true;
                tpmEnabled = obj["IsEnabled_InitialValue"] as bool?;
                tpmSpec = obj["SpecVersion"]?.ToString();
                break;
            }
            if (!found) { tpmStatus = CollectionItemStatus.NotFound; tpmPresent = false; }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            tpmStatus = NativeErrorClassifier.ClassifyException(NativeApiNamespace.TbsTpm, ex);
            errors.Add(MakeErr("Security:Win32_Tpm", ex));
        }

        // 4. Secure Boot (read-only registry)
        var (sbStatus, sbEnabled) = ReadRegBool(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled", errors, "Security:SecureBoot");
        if (sbStatus == CollectionItemStatus.Success) anySuccess = true;

        // 5. UAC (read-only registry)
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
        var (hvciStatus, hvciEnabled) = ReadRegBool(@"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", errors, "Security:HVCI");
        if (hvciStatus != CollectionItemStatus.Success)
        {
            try
            {
                using var dgSearcher = new ManagementObjectSearcher(@"\\.\ROOT\Microsoft\Windows\DeviceGuard",
                    "SELECT SecurityServicesRunning, VirtualizationBasedSecurityStatus FROM Win32_DeviceGuard");
                foreach (ManagementBaseObject obj in dgSearcher.Get())
                {
                    var running = obj["SecurityServicesRunning"] as uint[] ?? Array.Empty<uint>();
                    hvciEnabled = running.Contains(2u);
                    hvciStatus = CollectionItemStatus.Success;
                    break;
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { /* keep original registry status if DeviceGuard WMI is absent/unsupported */ }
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

        var overall = anySuccess
            ? (errors.Count == 0 ? CollectionItemStatus.Success : CollectionItemStatus.Partial)
            : CollectionItemStatus.Failed;

        return new SecurityQueryOutcome(overall, dto, errors.ToImmutableArray());
    }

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
    public WindowsSecurityCollector(ISecurityQueryClient client) => _client = client;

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
            Notes = ImmutableArray.Create("NOTE:SECURITY_STATUS_ONLY_NO_KEYS_OR_CREDENTIALS")
        };
    }
}
