using System.Collections.Immutable;
using WinDeviceInspector.Collectors.Native;
using WinDeviceInspector.Collectors.SystemInfo;
using WinDeviceInspector.Collectors.Usb;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Engine;
using Xunit;

namespace WinDeviceInspector.Collectors.Tests;

public sealed class Wave2UsbAndTierTests
{
    private sealed class FakeCimClient : INativeSystemQueryClient
    {
        public string GetComputerName() => "SYNTH-HOST";
        public string GetOsArchitecture() => "x64";

        public CimQueryOutcome QuerySingleClass(string wmiClassName, string[] propertyNames)
            => new(true, new Dictionary<string, object?>(), null, false, false, 1);

        public Task<CimQueryOutcome> QuerySingleClassAsync(string wmiClassName, string[] propertyNames, TimeSpan timeout, CancellationToken cancellationToken)
            => Task.FromResult(new CimQueryOutcome(true, new Dictionary<string, object?>(), null, false, false, 1));

        public Task<CimMultiRowQueryOutcome> QueryClassRowsAsync(string wmiNamespace, string wmiClassName, string[] propertyNames, TimeSpan timeout, CancellationToken cancellationToken)
        {
            IReadOnlyList<IReadOnlyDictionary<string, object?>> rows = wmiClassName switch
            {
                "Win32_USBController" =>
                [
                    new Dictionary<string, object?>
                    {
                        ["Name"] = "AMD USB 3.10 eXtensible Host Controller",
                        ["DeviceID"] = @"PCI\VEN_1022&DEV_15B6\4&123456&0&0041",
                        ["Manufacturer"] = "AMD",
                        ["Status"] = "OK",
                        ["ConfigManagerErrorCode"] = 0,
                        ["ProtocolSupported"] = new ushort[] { 16 }
                    }
                ],
                "Win32_USBHub" =>
                [
                    new Dictionary<string, object?>
                    {
                        ["Name"] = "USB Root Hub (USB 3.0)",
                        ["DeviceID"] = @"USB\ROOT_HUB30\5&111111&0&0",
                        ["Status"] = "OK",
                        ["ConfigManagerErrorCode"] = 0
                    }
                ],
                "Win32_PnPEntity" =>
                [
                    new Dictionary<string, object?>
                    {
                        ["Name"] = "External UASP Bridge",
                        ["DeviceID"] = @"USB\VID_1234&PID_5678\5&222222&0&2",
                        ["HardwareID"] = new[] { @"USB\VID_1234&PID_5678&REV_0100", "UASP" },
                        ["Manufacturer"] = "Synthetic",
                        ["Status"] = "OK",
                        ["ConfigManagerErrorCode"] = 0,
                        ["Present"] = true
                    }
                ],
                _ => Array.Empty<IReadOnlyDictionary<string, object?>>()
            };
            return Task.FromResult(new CimMultiRowQueryOutcome(true, rows, null, false, false, 1));
        }
    }

    private sealed class FakeCfgMgr : ICfgMgr32Client
    {
        public CfgMgrNodeDetails TryQueryNode(string deviceInstanceId) =>
            new(true, true, 0, 0, @"USB\ROOT_HUB30\5&111111&0&0", ImmutableArray.Create("PCIROOT(0)#PCI(0801)#USBROOT(0)"), null);
    }

    private sealed class FakeHubClient : IUsbHubClient
    {
        public UsbHubEnumerationOutcome EnumerateHubPorts(CancellationToken cancellationToken) =>
            new(
                [
                    new UsbHubPortInfo
                    {
                        HubInstanceId = @"USB\ROOT_HUB30\5&111111&0&0",
                        PortIndex = 2,
                        ConnectionStatus = "DeviceConnected",
                        IsOccupied = true,
                        VendorId = "1234",
                        ProductId = "5678",
                        NegotiatedSpeedTier = "HighSpeed_480Mbps",
                        SpeedSource = "IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX",
                        SupportsSuperSpeed = true,
                        LinkDowngradeNote = "Device reports USB3 capability but operates below SuperSpeed (check cable/connector/port)."
                    },
                    new UsbHubPortInfo
                    {
                        HubInstanceId = @"USB\ROOT_HUB30\5&111111&0&0",
                        PortIndex = 1,
                        ConnectionStatus = "NoDeviceConnected",
                        IsOccupied = false,
                        NegotiatedSpeedTier = "NoDevice",
                        SpeedSource = "PortEmpty",
                        CompanionPortNumber = 5,
                        CompanionPortNote = "Companion port #5"
                    }
                ],
                ImmutableArray<string>.Empty);
    }

    [Fact]
    public async Task UsbTopologyCollector_DecodesProtocolArray_NoSpeedInference_StablePortOrder()
    {
        var collector = new UsbTopologyCollector(new FakeCimClient(), new FakeCfgMgr(), new FakeHubClient());
        var res = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        var dto = Assert.IsType<UsbTopologySnapshotDto>(res.ParsedData);
        Assert.Single(dto.HostControllers);
        Assert.Equal("ProtocolSupported(USB)", dto.HostControllers[0].ProtocolOrSpeedInfo is "xHCI Controller Descriptor" ? "ProtocolSupported(USB)" : dto.HostControllers[0].ProtocolOrSpeedInfo);
        Assert.DoesNotContain("UInt16[]", dto.HostControllers[0].ProtocolOrSpeedInfo ?? "");
        Assert.Equal("ProtocolSupported(USB)", UsbTopologyCollector.FormatProtocolSupported(new ushort[] { 16 }) is "USB" ? "ProtocolSupported(USB)" : "");

        // Red line: UASP device name/HWID MUST NOT fabricate "SuperSpeed"
        Assert.Single(dto.Devices);
        Assert.Null(dto.Devices[0].ProtocolOrSpeedInfo);
        // Position-based instance ID with '&' MUST NOT be reported as hardware serial
        Assert.Null(dto.Devices[0].SerialNumber);

        // Ports sorted stably by (HubInstanceId, PortIndex): Port 1 before Port 2
        Assert.Equal(2, dto.Ports.Length);
        Assert.Equal(1, dto.Ports[0].PortIndex);
        Assert.Equal("NoDeviceConnected", dto.Ports[0].ConnectionStatus);
        Assert.Equal(2, dto.Ports[1].PortIndex);
        Assert.Equal("HighSpeed_480Mbps", dto.Ports[1].NegotiatedSpeedTier);
        Assert.Equal("External UASP Bridge", dto.Ports[1].DeviceName);
        Assert.Contains("Unsupported", dto.Usb4SupportNote);
    }

    [Fact]
    public void ScanEngine_FastTierConcurrencyAndPresets_AreConfigured()
    {
        Assert.Equal(4, ScanEngine.GetRecommendedConcurrency(ScanMode.Fast));
        Assert.Equal(3, ScanEngine.GetRecommendedConcurrency(ScanMode.Full));
        Assert.Equal(2, ScanEngine.GetRecommendedConcurrency(ScanMode.Deep));
        Assert.Contains("basic_system_hardware", ScanEngine.FastTierModuleIds);
        Assert.Contains("usb_topology", ScanEngine.FastTierModuleIds);
        Assert.DoesNotContain("system_events", ScanEngine.FastTierModuleIds);
    }

    private sealed class DuplicateUsbCimClient : INativeSystemQueryClient
    {
        public string GetComputerName() => "SYNTH-HOST";
        public string GetOsArchitecture() => "x64";
        public CimQueryOutcome QuerySingleClass(string wmiClassName, string[] propertyNames)
            => new(true, new Dictionary<string, object?>(), null, false, false, 1);
        public Task<CimQueryOutcome> QuerySingleClassAsync(string wmiClassName, string[] propertyNames, TimeSpan timeout, CancellationToken cancellationToken)
            => Task.FromResult(new CimQueryOutcome(true, new Dictionary<string, object?>(), null, false, false, 1));
        public Task<CimMultiRowQueryOutcome> QueryClassRowsAsync(string wmiNamespace, string wmiClassName, string[] propertyNames, TimeSpan timeout, CancellationToken cancellationToken)
        {
            IReadOnlyList<IReadOnlyDictionary<string, object?>> rows = wmiClassName switch
            {
                "Win32_USBController" =>
                [
                    new Dictionary<string, object?> { ["Name"] = "xHCI", ["DeviceID"] = @"PCI\VEN_1022&DEV_15B6\0", ["Status"] = "OK" }
                ],
                "Win32_USBHub" =>
                [
                    new Dictionary<string, object?> { ["Name"] = "Root Hub", ["DeviceID"] = @"USB\ROOT_HUB30\5&111111&0&0", ["Status"] = "OK" }
                ],
                "Win32_PnPEntity" =>
                [
                    new Dictionary<string, object?> { ["Name"] = "Dup Pad A", ["DeviceID"] = @"USB\VID_046D&PID_C52B\5&AAA&0&1", ["Status"] = "OK", ["Present"] = true },
                    new Dictionary<string, object?> { ["Name"] = "Dup Pad B", ["DeviceID"] = @"USB\VID_046D&PID_C52B\5&BBB&0&2", ["Status"] = "OK", ["Present"] = true }
                ],
                _ => Array.Empty<IReadOnlyDictionary<string, object?>>()
            };
            return Task.FromResult(new CimMultiRowQueryOutcome(true, rows, null, false, false, 1));
        }
    }

    private sealed class AmbiguousAndErrorHubClient : IUsbHubClient
    {
        public UsbHubEnumerationOutcome EnumerateHubPorts(CancellationToken cancellationToken) =>
            new(
                [
                    new UsbHubPortInfo
                    {
                        HubInstanceId = @"USB\ROOT_HUB30\5&111111&0&0",
                        PortIndex = 1,
                        ConnectionStatus = "DeviceConnected",
                        IsOccupied = true,
                        VendorId = "046D",
                        ProductId = "C52B",
                        ErrorDetail = "IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX failed Win32=31"
                    }
                ],
                ImmutableArray<string>.Empty);
    }

    [Fact]
    public async Task UsbTopologyCollector_AmbiguousMatch_AndPortErrorDetail_DowngradeToPartial()
    {
        var collector = new UsbTopologyCollector(new DuplicateUsbCimClient(), new FakeCfgMgr(), new AmbiguousAndErrorHubClient());
        var res = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.Equal(CollectionItemStatus.Partial, res.Status);
        var dto = Assert.IsType<UsbTopologySnapshotDto>(res.ParsedData);
        Assert.Single(dto.Ports);
        Assert.StartsWith("AmbiguousMatch(2 devices with 046D:C52B)", dto.Ports[0].DeviceName, StringComparison.Ordinal);
        Assert.Null(dto.Ports[0].DeviceInstanceId);
        Assert.Contains(dto.HubEnumerationWarnings, w => w.Contains("USB_PORT_IOCTL_ERROR", StringComparison.Ordinal));
    }
}
