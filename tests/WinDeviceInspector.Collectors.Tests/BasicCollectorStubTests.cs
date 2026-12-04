using WinDeviceInspector.Collectors.SystemInfo;
using WinDeviceInspector.Core.Models;
using Xunit;

namespace WinDeviceInspector.Collectors.Tests;

public sealed class BasicCollectorStubTests
{
    private sealed class StubSystemClient(bool denyBios) : INativeSystemQueryClient
    {
        public string GetComputerName() => "TEST-WIN11-HOST";
        public string GetOsArchitecture() => "X64";
        public CimQueryOutcome QuerySingleClass(string cls, string[] props)
        {
            if (denyBios && cls == "Win32_BIOS")
                return new CimQueryOutcome(false, new Dictionary<string, object?>(), new UnauthorizedAccessException("Access denied"));
            return new CimQueryOutcome(true, new Dictionary<string, object?> { [props[0]] = $"Val_{cls}" });
        }
    }

    [Fact]
    public async Task Partial_AccessDenied_Returns_PartialSuccess_And_Preserves_RawError()
    {
        var collector = new BasicSystemAndHardwareCollector(new StubSystemClient(denyBios: true));
        var res = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.Equal(CollectionItemStatus.PartialSuccess, res.Status);
        Assert.Single(res.Errors);
        Assert.Contains(res.RawPayload.Fields, f =>
            f.FieldName == "Win32_BIOS.Manufacturer" &&
            f.Availability == RawFieldAvailability.Unavailable &&
            f.UnavailabilityReason == RawFieldUnavailabilityReason.AccessDenied);
    }
}
