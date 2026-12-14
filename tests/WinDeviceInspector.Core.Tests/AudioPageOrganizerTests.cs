using System.Collections.Immutable;
using WinDeviceInspector.Core.Classification;
using WinDeviceInspector.Core.Models;
using Xunit;

namespace WinDeviceInspector.Core.Tests;

public sealed class AudioPageOrganizerTests
{
    [Fact]
    public void Organize_SeparatesRenderAndCapture_AndSortsDefaultFirst()
    {
        var dto = new AudioSnapshotDto
        {
            DefaultPlaybackEndpointName = "Speakers (USB)",
            DefaultRecordingEndpointName = "Mic (USB)",
            Endpoints = ImmutableArray.Create(
                new AudioEndpointInfo { EndpointId = "r-2", FriendlyName = "Monitor HDMI", Direction = "Render", EndpointState = "Active", IsDefaultPlayback = false },
                new AudioEndpointInfo { EndpointId = "r-1", FriendlyName = "Speakers (USB)", Direction = "Render", EndpointState = "Active", IsDefaultPlayback = true, FormatNote = "48000 Hz · 24 bit · 2 ch" },
                new AudioEndpointInfo { EndpointId = "c-2", FriendlyName = "Line In", Direction = "Capture", EndpointState = "Active", IsDefaultRecording = false },
                new AudioEndpointInfo { EndpointId = "c-1", FriendlyName = "Mic (USB)", Direction = "Capture", EndpointState = "Active", IsDefaultRecording = true }
            )
        };

        var res = AudioPageOrganizer.Organize(dto);

        Assert.True(res.DefaultPlayback.IsSet);
        Assert.Equal("Speakers (USB)", res.DefaultPlayback.DeviceName);
        Assert.Equal("Active", res.DefaultPlayback.Status);

        Assert.True(res.DefaultRecording.IsSet);
        Assert.Equal("Mic (USB)", res.DefaultRecording.DeviceName);

        Assert.Equal(2, res.ActivePlayback.Length);
        Assert.Equal("r-1", res.ActivePlayback[0].EndpointId);
        Assert.Equal("r-2", res.ActivePlayback[1].EndpointId);

        Assert.Equal(2, res.ActiveRecording.Length);
        Assert.Equal("c-1", res.ActiveRecording[0].EndpointId);
        Assert.Equal("c-2", res.ActiveRecording[1].EndpointId);
    }

    [Fact]
    public void Organize_PreservesAllLowPriorityStatesWithoutConflation()
    {
        var dto = new AudioSnapshotDto
        {
            Endpoints = ImmutableArray.Create(
                new AudioEndpointInfo { EndpointId = "e-dis", FriendlyName = "Disabled Speaker", Direction = "Render", EndpointState = "Disabled" },
                new AudioEndpointInfo { EndpointId = "e-unp", FriendlyName = "Headphones", Direction = "Render", EndpointState = "Unplugged" },
                new AudioEndpointInfo { EndpointId = "e-np", FriendlyName = "Old BT Headset", Direction = "Capture", EndpointState = "NotPresent" },
                new AudioEndpointInfo { EndpointId = "e-unk", FriendlyName = "Mystery Audio", Direction = "Unknown", EndpointState = "Unknown" },
                new AudioEndpointInfo { EndpointId = "e-act-unkdir", FriendlyName = "Active Unknown Dir", Direction = "Unknown", EndpointState = "Active" }
            )
        };

        var res = AudioPageOrganizer.Organize(dto);

        Assert.False(res.DefaultPlayback.IsSet);
        Assert.False(res.DefaultRecording.IsSet);
        Assert.Empty(res.ActivePlayback);
        Assert.Empty(res.ActiveRecording);

        Assert.Single(res.DisabledEndpoints);
        Assert.Equal("Disabled", res.DisabledEndpoints[0].EndpointState);

        Assert.Equal(2, res.DisconnectedEndpoints.Length);
        Assert.Contains(res.DisconnectedEndpoints, x => x.EndpointId == "e-unp" && x.EndpointState == "Unplugged");
        Assert.Contains(res.DisconnectedEndpoints, x => x.EndpointId == "e-np" && x.EndpointState == "NotPresent");

        Assert.Equal(2, res.UnknownEndpoints.Length);
        Assert.Contains(res.UnknownEndpoints, x => x.EndpointId == "e-unk" && x.EndpointState == "Unknown");
        Assert.Contains(res.UnknownEndpoints, x => x.EndpointId == "e-act-unkdir");
    }

    [Fact]
    public void Organize_NeverMergesDistinctEndpointIdsWithSameFriendlyName()
    {
        var dto = new AudioSnapshotDto
        {
            Endpoints = ImmutableArray.Create(
                new AudioEndpointInfo { EndpointId = "{0.0.0.00000000}.{1111}", FriendlyName = "Realtek Digital Output", Direction = "Render", EndpointState = "Active" },
                new AudioEndpointInfo { EndpointId = "{0.0.0.00000000}.{2222}", FriendlyName = "Realtek Digital Output", Direction = "Render", EndpointState = "Active" }
            )
        };

        var res = AudioPageOrganizer.Organize(dto);

        Assert.Equal(2, res.ActivePlayback.Length);
        Assert.NotEqual(res.ActivePlayback[0].EndpointId, res.ActivePlayback[1].EndpointId);
    }

    [Theory]
    [InlineData(1200, 3)]
    [InlineData(920, 3)]
    [InlineData(750, 2)]
    [InlineData(580, 2)]
    [InlineData(450, 1)]
    public void ComputeResponsiveColumns_ReturnsExpectedColumns(double width, int expected)
    {
        Assert.Equal(expected, AudioPageOrganizer.ComputeResponsiveColumns(width));
    }

    [Fact]
    public void Organize_EmptyEndpointId_IsDeterministicAndDoesNotMergeSameNames()
    {
        var dto = new AudioSnapshotDto
        {
            Endpoints = ImmutableArray.Create(
                new AudioEndpointInfo { EndpointId = null, FriendlyName = "USB Audio", Direction = "Render", EndpointState = "Active" },
                new AudioEndpointInfo { EndpointId = "", FriendlyName = "USB Audio", Direction = "Render", EndpointState = "Active" },
                new AudioEndpointInfo { EndpointId = null, FriendlyName = "USB Audio", Direction = "Capture", EndpointState = "Active" }
            )
        };

        var r1 = AudioPageOrganizer.Organize(dto);
        var r2 = AudioPageOrganizer.Organize(dto);

        Assert.Equal(2, r1.ActivePlayback.Length);
        Assert.Single(r1.ActiveRecording);
        Assert.Equal(r1.ActivePlayback[0].PhysicalGroupKey, r2.ActivePlayback[0].PhysicalGroupKey);
        Assert.Equal(r1.ActivePlayback[1].PhysicalGroupKey, r2.ActivePlayback[1].PhysicalGroupKey);
        Assert.NotEqual(r1.ActivePlayback[0].PhysicalGroupKey, r1.ActivePlayback[1].PhysicalGroupKey);
        Assert.Equal(r1.ActiveRecording[0].PhysicalGroupKey, r2.ActiveRecording[0].PhysicalGroupKey);
    }

    [Fact]
    public void Organize_NullOrEmpty_ReturnsUnsetDefaultsAndEmptyLists()
    {
        var rNull = AudioPageOrganizer.Organize(null);
        Assert.False(rNull.DefaultPlayback.IsSet);
        Assert.False(rNull.DefaultRecording.IsSet);
        Assert.Empty(rNull.ActivePlayback);
        Assert.Empty(rNull.ActiveRecording);

        var rEmpty = AudioPageOrganizer.Organize(new AudioSnapshotDto());
        Assert.False(rEmpty.DefaultPlayback.IsSet);
        Assert.False(rEmpty.DefaultRecording.IsSet);
        Assert.Empty(rEmpty.ActivePlayback);
    }

    [Theory]
    [InlineData("Speakers (Realtek(R) Audio)", "Render", AudioIconKind.Speakers)]
    [InlineData("扬声器 (HECATE G1500 BAR)", "Render", AudioIconKind.Speakers)]
    [InlineData("Headphones (Sony WH-1000XM5)", "Render", AudioIconKind.Headphones)]
    [InlineData("DELL U2723QE (AMD High Definition Audio)", "Render", AudioIconKind.DisplayAudio)]
    [InlineData("HDMI Output (NVIDIA)", "Render", AudioIconKind.DisplayAudio)]
    [InlineData("USB Audio DAC", "Render", AudioIconKind.UsbAudio)]
    [InlineData("Headset (AirPods Pro Hands-Free AG Audio)", "Capture", AudioIconKind.BluetoothAudio)]
    [InlineData("Microphone (Blue Yeti)", "Capture", AudioIconKind.Microphone)]
    [InlineData("线路输入 (Realtek)", "Capture", AudioIconKind.LineIn)]
    [InlineData("Generic Output Device", "Render", AudioIconKind.GenericPlayback)]
    [InlineData("Generic Capture Device", "Capture", AudioIconKind.GenericRecording)]
    [InlineData("Unknown Node", "Unknown", AudioIconKind.UnknownAudio)]
    public void ClassifyEndpointIconKind_MapsAllDeviceCategories(string name, string direction, AudioIconKind expected)
    {
        Assert.Equal(expected, AudioPageOrganizer.ClassifyEndpointIconKind(name, direction));
    }

    [Fact]
    public void ClassifyEndpointIcon_PrioritizesAuthoritativeProperties_AndAvoidsBrandOrSubstringTraps()
    {
        // Brand-only name without Speaker/FormFactor must NOT be hard-classified as Speakers
        var brandOnly = AudioPageOrganizer.ClassifyEndpointIcon("HECATE G1500 BAR", "Render");
        Assert.Equal(AudioIconKind.GenericPlayback, brandOnly.Kind);
        Assert.Equal("DirectionFallback", brandOnly.Confidence);

        // Short substring traps: "Micro" != Microphone, "HeaDPhones" != DisplayAudio
        Assert.Equal(AudioIconKind.GenericRecording, AudioPageOrganizer.ClassifyEndpointIconKind("Micro-Adapter", "Capture"));
        Assert.Equal(AudioIconKind.Headphones, AudioPageOrganizer.ClassifyEndpointIconKind("HeaDPhones", "Render"));

        // Authoritative FormFactor overrides weak FriendlyName
        var usbHeadset = AudioPageOrganizer.ClassifyEndpointIcon(
            "USB Audio Device", "Render",
            formFactor: "Headphones",
            pnpInstanceId: @"USB\VID_1234&PID_5678\0001",
            connectionBusType: "USB");
        Assert.Equal(AudioIconKind.Headphones, usbHeadset.Kind);
        Assert.Equal("Authoritative", usbHeadset.Confidence);

        // Bluetooth bus + Speakers FormFactor -> BluetoothAudio
        var btSpeaker = AudioPageOrganizer.ClassifyEndpointIcon(
            "Portable Device", "Render",
            formFactor: "Speakers",
            pnpInstanceId: @"BTHENUM\{0000110B}\0001",
            connectionBusType: "Bluetooth");
        Assert.Equal(AudioIconKind.BluetoothAudio, btSpeaker.Kind);
        Assert.Equal("Authoritative", btSpeaker.Confidence);
    }

    [Fact]
    public void Organize_HandlesCommunicationRoles_UnconfirmedAssociations_AndDistinctCounts()
    {
        var dto = new AudioSnapshotDto
        {
            Endpoints = ImmutableArray.Create(
                new AudioEndpointInfo
                {
                    EndpointId = "ep-console",
                    FriendlyName = "Speakers (Onboard)",
                    Direction = "Render",
                    EndpointState = "Active",
                    IsDefaultPlayback = true,
                    ContainerId = "{11111111-1111-1111-1111-111111111111}"
                },
                new AudioEndpointInfo
                {
                    EndpointId = "ep-comm",
                    FriendlyName = "Headset (USB)",
                    Direction = "Render",
                    EndpointState = "Active",
                    IsDefaultCommunicationsPlayback = true,
                    ContainerId = "{22222222-2222-2222-2222-222222222222}"
                },
                new AudioEndpointInfo
                {
                    EndpointId = "ep-mic",
                    FriendlyName = "Headset (USB)",
                    Direction = "Capture",
                    EndpointState = "Active",
                    IsDefaultRecording = true,
                    IsDefaultCommunicationsRecording = true,
                    ContainerId = "{22222222-2222-2222-2222-222222222222}"
                },
                new AudioEndpointInfo
                {
                    EndpointId = "ep-no-container",
                    FriendlyName = "Line In",
                    Direction = "Capture",
                    EndpointState = "Disabled"
                }),
            ControllersAndDevices = ImmutableArray.Create(
                new AudioDeviceInfo { Name = "Realtek High Definition Audio", PnpInstanceId = @"HDAUDIO\FUNC_01" })
        };

        var res = AudioPageOrganizer.Organize(dto, isEnglish: true);
        Assert.True(res.DefaultPlayback.IsSet);
        Assert.True(res.DefaultPlayback.IsCommunicationSet);
        Assert.Equal("Speakers (Onboard)", res.DefaultPlayback.DeviceName);
        Assert.Equal("Headset (USB)", res.DefaultPlayback.CommunicationDeviceName);

        Assert.True(res.DefaultRecording.IsSet);
        Assert.True(res.DefaultRecording.IsCommunicationSet);
        Assert.Contains("Same as Console", res.DefaultRecording.CommunicationRoleNote);

        // Statistics: 4 endpoints, 2 distinct ContainerIds, 1 controller
        Assert.Equal(4, res.Statistics.TotalEndpoints);
        Assert.Equal(2, res.Statistics.ConfirmedPhysicalDeviceCount);
        Assert.Equal(1, res.Statistics.ControllerCount);

        // Unconfirmed association when no ContainerId / PnpInstanceId match
        Assert.Equal("Unconfirmed", res.DisabledEndpoints[0].PhysicalDeviceAssociation);
    }
}
