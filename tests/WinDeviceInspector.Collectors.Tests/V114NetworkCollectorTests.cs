using WinDeviceInspector.Collectors.Network;
using WinDeviceInspector.Core.Models;
using Xunit;

namespace WinDeviceInspector.Collectors.Tests;

public sealed class V114NetworkCollectorTests
{
    [Fact]
    public async Task NativeNetworkQueryClient_CollectsAdaptersAndActivePorts()
    {
        var client = new NativeNetworkQueryClient();
        var outcome = await client.QueryNetworkAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.True(outcome.Status is CollectionItemStatus.Success or CollectionItemStatus.Partial);
        Assert.NotEmpty(outcome.Snapshot.Adapters);
        Assert.NotEmpty(outcome.Snapshot.ConnectionsAndListeners);
        Assert.Contains(outcome.Snapshot.ConnectionsAndListeners, c => c.Protocol is "TCPv4" or "TCPv6" or "UDPv4" or "UDPv6");
    }
}
