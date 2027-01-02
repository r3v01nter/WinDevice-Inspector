using System.Collections.Immutable;

namespace WinDeviceInspector.Core.Models;

// ============================================================================
// E01: GPU & Display Adapters
// ============================================================================
public sealed record GpuAdapterInfo
{
    public string? Name { get; init; }
    public string? Manufacturer { get; init; }
    public string? PnpDeviceId { get; init; }
    public ImmutableArray<string> HardwareIds { get; init; } = ImmutableArray<string>.Empty;
    public ImmutableArray<string> CompatibleIds { get; init; } = ImmutableArray<string>.Empty;
    public string? PciVendorId { get; init; }
    public string? PciDeviceId { get; init; }
    public string? SubsystemId { get; init; }
    public string? RevisionId { get; init; }
    public string? DriverProvider { get; init; }
    public string? DriverVersion { get; init; }
    public string? DriverDateRaw { get; init; }
    public string? InfName { get; init; }
    public string? DeviceInstancePath { get; init; }
    public string? DeviceStatusRaw { get; init; }
    public string? DriverLoadState { get; init; }
    public int? ProblemCode { get; init; }
    public bool IsVirtualAdapter { get; init; }
    public string AdapterTypeClassification { get; init; } = "Unknown";
    public string? PcieLinkSummary { get; init; }
    public string? VideoProcessor { get; init; }
    public string? AdapterDacType { get; init; }
    public ulong? AdapterRamBytes { get; init; }
    public string DataSource { get; init; } = "CIMv2";
}

public sealed record GpuSnapshotDto
{
    public ImmutableArray<GpuAdapterInfo> Adapters { get; init; } = ImmutableArray<GpuAdapterInfo>.Empty;
    public int PhysicalAdapterCount { get; init; }
    public int VirtualAdapterCount { get; init; }
}

// ============================================================================
// E02: PnP Devices & Drivers
// ============================================================================
public sealed record PnpDeviceRecord
{
    public string? Name { get; init; }
    public string? DeviceInstanceId { get; init; }
    public ImmutableArray<string> HardwareIds { get; init; } = ImmutableArray<string>.Empty;
    public ImmutableArray<string> CompatibleIds { get; init; } = ImmutableArray<string>.Empty;
    public string? ClassGuid { get; init; }
    public string? ClassName { get; init; }
    public string? Manufacturer { get; init; }
    public string? Service { get; init; }
    public string? DriverProvider { get; init; }
    public string? DriverVersion { get; init; }
    public string? DriverDateRaw { get; init; }
    public string? InfName { get; init; }
    public ImmutableArray<string> LocationPaths { get; init; } = ImmutableArray<string>.Empty;
    public string? ParentDeviceInstanceId { get; init; }
    public string? ContainerId { get; init; }
    public string? DeviceStatusRaw { get; init; }
    public int? ProblemCode { get; init; }
    public bool? IsPresent { get; init; }
    public bool IsDisabled { get; init; }
    public bool IsStarted { get; init; }
    public string Category { get; init; } = "Other";
    public string? PcieLinkSummary { get; init; }
    public string? CollectionFailureReason { get; init; }
}

public sealed record PnpDevicesSnapshotDto
{
    public ImmutableArray<PnpDeviceRecord> Devices { get; init; } = ImmutableArray<PnpDeviceRecord>.Empty;
    public int TotalCount { get; init; }
    public int PresentCount { get; init; }
    public int NonPresentCount { get; init; }
    public int DisabledCount { get; init; }
    public int NotStartedCount { get; init; }
    public int WithProblemCodeCount { get; init; }
    public int UnknownStatusCount { get; init; }
    public ImmutableDictionary<string, int> CategoryCounts { get; init; } = ImmutableDictionary<string, int>.Empty;
}

// ============================================================================
// E03: Displays & Display Connections
// ============================================================================
public sealed record MonitorDisplayInfo
{
    public string? DisplayDeviceName { get; init; }
    public string? MonitorFriendlyName { get; init; }
    public string? PnpInstanceId { get; init; }
    public bool? IsConnected { get; init; }
    public bool IsPrimary { get; init; }
    public bool IsVirtualDisplay { get; init; }
    // Current active display mode (strictly separated from EDID nominal specs)
    public int? CurrentWidthPx { get; init; }
    public int? CurrentHeightPx { get; init; }
    public int? DesktopEffectiveWidthPx { get; init; }
    public int? DesktopEffectiveHeightPx { get; init; }
    public int? ActiveSignalWidthPx { get; init; }
    public int? ActiveSignalHeightPx { get; init; }
    public double? ActiveSignalRefreshHz { get; init; }
    public int? RefreshRateHz { get; init; }
    public string? Orientation { get; init; }
    public int? ScalePercent { get; init; }
    public string? VideoOutputTechnologyRaw { get; init; }
    // EDID / hardware descriptor fields (missing EDID is NOT a hardware fault)
    public string EdidAvailability { get; init; } = "NotAvailable";
    public string? EdidManufacturerId { get; init; }
    public string? EdidProductId { get; init; }
    public string? EdidSerialNumber { get; init; }
    public int? EdidManufactureYear { get; init; }
    public int? EdidManufactureWeek { get; init; }
    public int? EdidRawByteLength { get; init; }
    public int? ColorDepthBits { get; init; }
    public string? HdrStatus { get; init; }
    public string? ConnectedGpuName { get; init; }
    public int? PhysicalWidthCm { get; init; }
    public int? PhysicalHeightCm { get; init; }
    public double? DiagonalInches { get; init; }
    public int? BitsPerColorChannel { get; init; }
    public int? PixelClockKHz { get; init; }
    public int? HTotal { get; init; }
    public int? VTotal { get; init; }
    public int? HFrontPorch { get; init; }
    public int? HSyncWidth { get; init; }
    public string? HPolarity { get; init; }
    public int? VFrontPorch { get; init; }
    public int? VSyncWidth { get; init; }
    public string? VPolarity { get; init; }
    public string? ScanType { get; init; }
    public string? SupportedModesSummary { get; init; }
}

public sealed record DisplaySnapshotDto
{
    public ImmutableArray<MonitorDisplayInfo> Displays { get; init; } = ImmutableArray<MonitorDisplayInfo>.Empty;
    public int ConnectedCount { get; init; }
    public int VirtualDisplayCount { get; init; }
}

// ============================================================================
// E04: Audio Controllers, Physical Devices & Logical Endpoints
// ============================================================================
public sealed record AudioDeviceInfo
{
    public string? Name { get; init; }
    public string? Manufacturer { get; init; }
    public string? PnpInstanceId { get; init; }
    public ImmutableArray<string> HardwareIds { get; init; } = ImmutableArray<string>.Empty;
    public string? DriverProvider { get; init; }
    public string? DriverVersion { get; init; }
    public string? DriverDateRaw { get; init; }
    public string? InfName { get; init; }
    public string? DeviceStatusRaw { get; init; }
    public int? ProblemCode { get; init; }
    public string RoleClassification { get; init; } = "AudioDeviceOrController";
}

public sealed record AudioEndpointInfo
{
    public string? EndpointId { get; init; }
    public string? FriendlyName { get; init; }
    public string Direction { get; init; } = "Unknown"; // Render | Capture
    public string EndpointState { get; init; } = "Unknown"; // Active | Disabled | NotPresent | Unplugged
    public bool IsDefaultPlayback { get; init; }
    public bool IsDefaultRecording { get; init; }
    public bool IsDefaultCommunicationsPlayback { get; init; }
    public bool IsDefaultCommunicationsRecording { get; init; }
    public int? SampleRateHz { get; init; }
    public int? BitsPerSample { get; init; }
    public int? Channels { get; init; }
    public string? FormatNote { get; init; }
    public string? FormFactor { get; init; }
    public string? PnpInstanceId { get; init; }
    public string? ParentPnpInstanceId { get; init; }
    public string? ContainerId { get; init; }
    public string? AdapterOrControllerName { get; init; }
    public string? ConnectionBusType { get; init; }
}

public sealed record AudioSnapshotDto
{
    public ImmutableArray<AudioDeviceInfo> ControllersAndDevices { get; init; } = ImmutableArray<AudioDeviceInfo>.Empty;
    public ImmutableArray<AudioEndpointInfo> Endpoints { get; init; } = ImmutableArray<AudioEndpointInfo>.Empty;
    public string? DefaultPlaybackEndpointName { get; init; }
    public string? DefaultRecordingEndpointName { get; init; }
}

// ============================================================================
// E05: USB Controllers & Device Topology
// ============================================================================
public sealed record UsbHubPortInfo
{
    public required string HubInstanceId { get; init; }
    public required int PortIndex { get; init; }
    public string ConnectionStatus { get; init; } = "Unknown"; // NoDeviceConnected | DeviceConnected | DeviceFailedEnumeration | DeviceGeneralFailure | DeviceCausedOvercurrent | Unknown
    public bool IsOccupied { get; init; }
    public string? DeviceInstanceId { get; init; }
    public string? DeviceName { get; init; }
    public string? VendorId { get; init; }
    public string? ProductId { get; init; }
    public string? SerialNumber { get; init; }
    public string? SerialSource { get; init; }
    public string NegotiatedSpeedTier { get; init; } = "Unknown"; // LowSpeed_1.5Mbps | FullSpeed_12Mbps | HighSpeed_480Mbps | SuperSpeed_5Gbps | SuperSpeedPlus_10Gbps+ | Unknown
    public string SpeedSource { get; init; } = "Unavailable";
    public string? UsbVersionText { get; init; }
    public int? CompanionPortNumber { get; init; }
    public string? CompanionPortNote { get; init; }
    public bool? IsExternalConnector { get; init; }
    public bool? SupportsSuperSpeed { get; init; }
    public bool? SupportsSuperSpeedPlus { get; init; }
    public string? LinkDowngradeNote { get; init; }
    public string? DriverKeyName { get; init; }
    public ImmutableArray<string> LocationPaths { get; init; } = ImmutableArray<string>.Empty;
    public int? ProblemCode { get; init; }
    public string? ErrorDetail { get; init; }
}

public sealed record UsbNodeInfo
{
    public string NodeRole { get; init; } = "UsbDevice"; // HostController | RootHub | Hub | UsbDevice
    public string? Name { get; init; }
    public string? DeviceInstanceId { get; init; }
    public ImmutableArray<string> HardwareIds { get; init; } = ImmutableArray<string>.Empty;
    public string? Manufacturer { get; init; }
    public string? VendorId { get; init; }
    public string? ProductId { get; init; }
    public string? SerialNumber { get; init; }
    public string? SerialSource { get; init; }
    public string? ParentDeviceInstanceId { get; init; }
    public ImmutableArray<string> LocationPaths { get; init; } = ImmutableArray<string>.Empty;
    public string ConnectionState { get; init; } = "Unknown";
    public string? DeviceStatusRaw { get; init; }
    public int? ProblemCode { get; init; }
    public string? ProtocolOrSpeedInfo { get; init; }
    public string? NegotiatedSpeedTier { get; init; }
    public string? SpeedSource { get; init; }
    public string? ProtocolHintIsInferredNote { get; init; }
    public string TopologyRelationNote { get; init; } = "Unknown";
}

public sealed record UsbTopologySnapshotDto
{
    public ImmutableArray<UsbNodeInfo> HostControllers { get; init; } = ImmutableArray<UsbNodeInfo>.Empty;
    public ImmutableArray<UsbNodeInfo> Hubs { get; init; } = ImmutableArray<UsbNodeInfo>.Empty;
    public ImmutableArray<UsbNodeInfo> Devices { get; init; } = ImmutableArray<UsbNodeInfo>.Empty;
    public ImmutableArray<UsbHubPortInfo> Ports { get; init; } = ImmutableArray<UsbHubPortInfo>.Empty;
    public int NodesWithKnownParent { get; init; }
    public int NodesWithUnknownParent { get; init; }
    public string Usb4SupportNote { get; init; } = "Unsupported (USB4 Connection Manager API not queried in MVP)";
    public ImmutableArray<string> HubEnumerationWarnings { get; init; } = ImmutableArray<string>.Empty;
}

// ============================================================================
// E06: Windows Power Configuration & Battery Status
// ============================================================================
public sealed record BatteryUnitInfo
{
    public string? Name { get; init; }
    public string? Manufacturer { get; init; }
    public string? Chemistry { get; init; }
    public uint? DesignCapacityMwh { get; init; }
    public uint? FullChargedCapacityMwh { get; init; }
    public uint? RemainingCapacityMwh { get; init; }
    public int? EstimatedChargePercent { get; init; }
    public string? BatteryStatusRaw { get; init; }
    public uint? CycleCount { get; init; }
    public string? PowerAdapterInfo { get; init; }
}

public sealed record DevicePowerPolicyItem(
    string InstanceName,
    bool? AllowPowerOff,
    bool? AllowWake);

public sealed record PowerAndBatterySnapshotDto
{
    public string? ActivePowerPlanName { get; init; }
    public string? ActivePowerPlanGuid { get; init; }
    public string PowerPlanStatus { get; init; } = "Unknown";
    public string AcDcLineStatus { get; init; } = "Unknown"; // ACOnline | DCBattery | Unknown
    public string BatteryPresence { get; init; } = "Unknown"; // Present | NotPresent | Unknown
    public ImmutableArray<BatteryUnitInfo> Batteries { get; init; } = ImmutableArray<BatteryUnitInfo>.Empty;
    public ImmutableDictionary<string, string> PowerManagementSettings { get; init; } = ImmutableDictionary<string, string>.Empty;
    public string PlatformLimitationCode { get; init; } = "DESKTOP_PSU_NOT_READABLE_VIA_WINDOWS_API";
    public ImmutableArray<PowerSettingItem> PowerSettings { get; init; } = ImmutableArray<PowerSettingItem>.Empty;
    public ImmutableArray<DevicePowerPolicyItem> DevicePowerPolicies { get; init; } = ImmutableArray<DevicePowerPolicyItem>.Empty;
}
