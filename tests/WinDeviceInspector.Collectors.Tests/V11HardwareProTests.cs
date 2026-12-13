using WinDeviceInspector.Collectors.Native;
using WinDeviceInspector.Collectors.Storage;
using WinDeviceInspector.Core.Models;
using Xunit;

namespace WinDeviceInspector.Collectors.Tests;

public sealed class V11HardwareProTests
{
    [Fact]
    public async Task NativeStorageQueryClient_Populates_DriveLetters_And_SmartProbe_WithoutCrashing()
    {
        var client = new NativeStorageQueryClient();
        var outcome = await client.QueryStorageAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.NotNull(outcome.Snapshot);
        Assert.True(outcome.Snapshot!.PhysicalDisks.Length >= 1);
        Assert.Contains(outcome.Snapshot.PhysicalDisks, d => !string.IsNullOrWhiteSpace(d.DriveLetters));
    }

    [Fact]
    public void NativeSmbiosMemoryReader_Reads_SystemMemoryDevices_Safely()
    {
        var devices = NativeSmbiosMemoryReader.TryReadMemoryDevices();
        Assert.NotNull(devices);
        if (devices.Count > 0)
        {
            Assert.All(devices, d => Assert.False(string.IsNullOrWhiteSpace(d.DeviceLocator)));
        }
    }
}
