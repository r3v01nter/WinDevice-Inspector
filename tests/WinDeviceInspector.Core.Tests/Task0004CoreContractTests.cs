using WinDeviceInspector.Core.Models;
using Xunit;

namespace WinDeviceInspector.Core.Tests;

public sealed class Task0004CoreContractTests
{
    [Fact]
    public void CollectionItemStatus_HasExactlyEightOfficialStates()
    {
        var values = Enum.GetValues<CollectionItemStatus>();
        Assert.Equal(8, values.Length);
        Assert.Contains(CollectionItemStatus.Success, values);
        Assert.Contains(CollectionItemStatus.Partial, values);
        Assert.Contains(CollectionItemStatus.PermissionDenied, values);
        Assert.Contains(CollectionItemStatus.Unsupported, values);
        Assert.Contains(CollectionItemStatus.Unavailable, values);
        Assert.Contains(CollectionItemStatus.Failed, values);
        Assert.Contains(CollectionItemStatus.NotFound, values);
        Assert.Contains(CollectionItemStatus.NotRun, values);
    }

    [Fact]
    public void ObjectIdRegistry_EnforcesOfficialThirteenPrefixes_AndSupportsCrossRefs()
    {
        Assert.Equal(13, ObjectIdRegistry.OfficialPrefixes.Count);
        var reg = new ObjectIdRegistry();
        var devId = reg.Register("DEV", 6, @"PCI\VEN_10DE&DEV_2684\0001", "NVIDIA GPU");
        var drvId = reg.Register("DRV", 7, "drv:nvlddmkm", "nv_dispig.inf", crossRefs: [devId]);
        var diskId = reg.Register("DISK", 8, "disk:0", "NVMe SSD");
        var partId = reg.Register("DISK", 8, "part:0:1", "EFI", subPrefix: "P", crossRefs: [diskId]);

        Assert.StartsWith("DEV-", devId);
        Assert.StartsWith("DRV-", drvId);
        Assert.StartsWith("DISK-", diskId);
        Assert.StartsWith("DISK-P-", partId);
        Assert.True(reg.TryGet(drvId, out var drvEntry));
        Assert.Contains(devId, drvEntry!.CrossRefs);

        Assert.Throws<ArgumentException>(() => reg.Register("PNP", 6, "bad", "NotOfficial"));
        Assert.Throws<ArgumentException>(() => reg.Register("NIC", 10, "bad", "NotOfficial"));
    }

    [Fact]
    public void InMemorySafeLogger_ScrubsPathsMacIpv4Ipv6AndSerials()
    {
        var logger = new InMemorySafeLogger();
        logger.Log("INFO", "Test",
            @"Path=C:\Users\Alice\report.txt MAC=AA:BB:CC:DD:EE:FF IP=192.168.1.50 V6=fe80::1 SerialNumber=SN998877");

        var msg = Assert.Single(logger.Entries).SanitizedMessage;
        Assert.DoesNotContain("Alice", msg);
        Assert.DoesNotContain("AA:BB:CC:DD:EE:FF", msg);
        Assert.DoesNotContain("192.168.1.50", msg);
        Assert.DoesNotContain("fe80::1", msg);
        Assert.DoesNotContain("SN998877", msg);
        Assert.Contains("<REDACTED_PATH>", msg);
        Assert.Contains("<REDACTED_MAC>", msg);
        Assert.Contains("<REDACTED_IP>", msg);
        Assert.Contains("<REDACTED_SERIAL>", msg);
    }

    [Fact]
    public void ElevationAttemptSummary_PreservesUacDeclinedMetadata()
    {
        var elev = new ElevationAttemptSummary
        {
            StatusName = "UserDeclinedUac",
            IsElevated = false,
            UacDeclined = true,
            NativeErrorCode = 1223,
            ErrorMessage = "The operation was canceled by the user."
        };
        Assert.True(elev.UacDeclined);
        Assert.False(elev.IsElevated);
        Assert.Equal(1223, elev.NativeErrorCode);
    }
}
