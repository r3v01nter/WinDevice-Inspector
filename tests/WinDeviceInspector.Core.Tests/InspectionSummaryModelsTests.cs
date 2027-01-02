using System.Collections.Immutable;
using WinDeviceInspector.Core.Models;
using Xunit;

namespace WinDeviceInspector.Core.Tests;

public sealed class InspectionSummaryModelsTests
{
    [Fact]
    public void BuildBatteryHealth_ComputesHealthPercentageAndFlagsWear()
    {
        var power = new PowerAndBatterySnapshotDto
        {
            Batteries =
            [
                new BatteryUnitInfo { Name = "BAT0", DesignCapacityMwh = 50000, FullChargedCapacityMwh = 44000, CycleCount = 120 },
                new BatteryUnitInfo { Name = "BAT1", DesignCapacityMwh = 50000, FullChargedCapacityMwh = 35000, CycleCount = 500 },
                new BatteryUnitInfo { Name = "BAT2", DesignCapacityMwh = 50000, FullChargedCapacityMwh = 25000, CycleCount = 900 },
                new BatteryUnitInfo { Name = "BAT3", DesignCapacityMwh = null, FullChargedCapacityMwh = 40000 }
            ]
        };

        var result = InspectionSummaryBuilder.BuildBatteryHealth(power);
        Assert.Equal(4, result.Length);
        Assert.Equal(88.0, result[0].HealthPercent);
        Assert.Equal("Good", result[0].StatusNote);
        Assert.Equal(70.0, result[1].HealthPercent);
        Assert.Equal("Degraded", result[1].StatusNote);
        Assert.Equal(50.0, result[2].HealthPercent);
        Assert.Equal("HighWear", result[2].StatusNote);
        Assert.Null(result[3].HealthPercent);
        Assert.Equal("CapacityUnavailable", result[3].StatusNote);
    }

    [Fact]
    public void BuildDriverAgeSummary_BucketsCorrectlyAndReturnsOldestTen()
    {
        var refUtc = new DateTimeOffset(2027, 1, 2, 0, 0, 0, TimeSpan.Zero);
        var drivers = new List<DriverInventoryRecord>();
        for (int i = 0; i < 12; i++)
        {
            drivers.Add(new DriverInventoryRecord
            {
                DeviceName = $"Dev-{i:D2}",
                DriverProvider = "SyntheticVendor",
                DriverVersion = $"1.0.{i}.0",
                DriverDateRaw = $"{2014 + i}0101000000.000000+000"
            });
        }
        drivers.Add(new DriverInventoryRecord
        {
            DeviceName = "Dev-NoDate",
            DriverProvider = "SyntheticVendor",
            DriverVersion = "0.1.0.0",
            DriverDateRaw = null
        });
        drivers.Add(new DriverInventoryRecord
        {
            DeviceName = "Dev-Recent",
            DriverProvider = "SyntheticVendor",
            DriverVersion = "9.9.9.9",
            DriverDateRaw = "20261001000000.000000+000"
        });

        var summary = InspectionSummaryBuilder.BuildDriverAgeSummary(
            new DriverSnapshotDto { Drivers = drivers.ToImmutableArray() },
            refUtc);

        Assert.Equal(10, summary.OldestDrivers.Length);
        Assert.Equal("Dev-00", summary.OldestDrivers[0].DeviceName);
        Assert.Equal(1, summary.UnknownDate);
        Assert.True(summary.Under1Year >= 1);
        Assert.True(summary.OverFiveYears >= 8);
    }

    [Fact]
    public void FeasibilityNotes_AreExplicitlyHonestAndUnsupported()
    {
        Assert.Equal("Unsupported", InspectionFeasibilityNotes.SensorLimitationStatus);
        Assert.Contains("内核驱动", InspectionFeasibilityNotes.SensorLimitationNoteZh);
        Assert.Contains("kernel driver", InspectionFeasibilityNotes.SensorLimitationNoteEn, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("M.2", InspectionFeasibilityNotes.EmptyStoragePortNoteZh);
        Assert.Contains("M.2", InspectionFeasibilityNotes.EmptyStoragePortNoteEn);
    }
}
