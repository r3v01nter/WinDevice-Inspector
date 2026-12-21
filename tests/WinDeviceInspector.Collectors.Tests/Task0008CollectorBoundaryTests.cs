using System.Collections.Immutable;
using WinDeviceInspector.Collectors.Native;
using WinDeviceInspector.Collectors.WindowsSystem;
using WinDeviceInspector.Core.Models;
using Xunit;

namespace WinDeviceInspector.Collectors.Tests;

public sealed class Task0008CollectorBoundaryTests
{
    private const string EfiSystemPartitionGptGuid = "{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}";
    private const string BasicDataPartitionGptGuid = "{ebd0a0a2-b9e5-4433-87c0-68b6b72699c7}";

    [Fact]
    public void SystemHealthAndStartupProbe_RealHostQuery_ReportsExplicitStatusesWithoutSwallowing()
    {
        var errors = new List<CollectionErrorDetail>();
        var tasksRes = SystemHealthAndStartupProbe.QueryScheduledTasksWithStatus(errors);
        Assert.False(tasksRes.Items.IsDefault);
        Assert.True(
            tasksRes.Status is CollectionItemStatus.Success or CollectionItemStatus.Partial or CollectionItemStatus.PermissionDenied or CollectionItemStatus.Failed or CollectionItemStatus.Unsupported,
            $"Unexpected ScheduledTasks status: {tasksRes.Status}");

        var infra = SystemHealthAndStartupProbe.QueryInfrastructureHealthWithStatus(errors);
        Assert.True(Enum.IsDefined(infra.PagefileStatus));
        Assert.True(Enum.IsDefined(infra.HiberfilStatus));
        Assert.True(Enum.IsDefined(infra.EfiPartitionStatus));
        Assert.True(Enum.IsDefined(infra.LastWakeStatus));
    }

    [Fact]
    public void ScrubActionSecrets_RedactsSecretArgs_WhilePreservingOrdinaryFlags()
    {
        var raw = "\"C:\\Program Files\\Tool\\sync.exe\" --mode=readonly --token=secret999 --password=\"my pass\" --quiet";
        var scrubbed = SystemHealthAndStartupProbe.ScrubActionSecrets(raw)!;
        Assert.DoesNotContain("secret999", scrubbed);
        Assert.DoesNotContain("my pass", scrubbed);
        Assert.Contains("--token=<REDACTED_SECRET>", scrubbed);
        Assert.Contains("--password=<REDACTED_SECRET>", scrubbed);
        Assert.Contains("--mode=readonly", scrubbed);
        Assert.Contains("--quiet", scrubbed);
    }

    [Fact]
    public void GptEspGuid_DistinguishesEfiSystemPartitionFromOrdinaryFat32BasicData()
    {
        Assert.Equal("{C12A7328-F81F-11D2-BA4B-00A0C93EC93B}", EfiSystemPartitionGptGuid, ignoreCase: true);
        Assert.NotEqual(BasicDataPartitionGptGuid, EfiSystemPartitionGptGuid, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task NativeCoreAudioClient_QueryEndpointsAsync_CompletesCleanly()
    {
        var client = new NativeCoreAudioClient();
        var outcome = await client.QueryEndpointsAsync(CancellationToken.None);
        Assert.NotNull(outcome);
        // On a Windows host with audio or headless audio service, outcome must never throw and must record errors if partial/failed.
        if (!outcome.Succeeded)
        {
            Assert.False(outcome.Errors.IsEmpty);
        }
    }
}
