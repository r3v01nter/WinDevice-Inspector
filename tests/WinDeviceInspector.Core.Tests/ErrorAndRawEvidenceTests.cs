using WinDeviceInspector.Core.Classification;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Engine;
using Xunit;

namespace WinDeviceInspector.Core.Tests;

public sealed class ErrorAndRawEvidenceTests
{
    private sealed class StubGate(bool ok) : IScanConfirmationGate
    {
        public Task<bool> ConfirmScanAsync(ScanMode mode, ExecutionPrivilegeLevel privilege, CancellationToken ct) => Task.FromResult(ok);
    }

    [Fact]
    public void Tbs_ErrorCodes_Map_Strictly_Per_Microsoft_Learn()
    {
        Assert.Equal(CollectionItemStatus.Failed, NativeErrorClassifier.ClassifyHResult(NativeApiNamespace.TbsTpm, NativeErrorClassifier.TbsInternalError));
        Assert.Equal(CollectionItemStatus.PermissionDenied, NativeErrorClassifier.ClassifyHResult(NativeApiNamespace.TbsTpm, NativeErrorClassifier.TbsAccessDenied));
        Assert.Equal(CollectionItemStatus.Partial, NativeErrorClassifier.ClassifyWin32Code(NativeErrorClassifier.Win32ErrorNotAllAssigned, downstreamTargetFailed: false));
        Assert.Equal(CollectionItemStatus.PermissionDenied, NativeErrorClassifier.ClassifyWin32Code(NativeErrorClassifier.Win32ErrorNotAllAssigned, downstreamTargetFailed: true));
        Assert.Equal(CollectionItemStatus.PermissionDenied, NativeErrorClassifier.ClassifyWmiStatusName("AccessDenied"));
        Assert.Equal(CollectionItemStatus.Unsupported, NativeErrorClassifier.ClassifyWmiStatusName("NotSupported"));
        Assert.Equal(CollectionItemStatus.NotFound, NativeErrorClassifier.ClassifyWmiStatusName("NotFound"));
        Assert.Equal(CollectionItemStatus.Failed, NativeErrorClassifier.ClassifyWmiStatusName("Failed"));
    }

    [Fact]
    public void RawEvidenceField_Distinguishes_Null_EmptyString_ZeroBytes_And_Unavailable()
    {
        var fNull  = RawEvidenceField.ExplicitNull("A", "string");
        var fEmpty = RawEvidenceField.FromString("B", "string", "");
        var fZero  = RawEvidenceField.FromBytes("C", "byte[]", ReadOnlySpan<byte>.Empty);
        var fUnav  = RawEvidenceField.Unavailable("D", "uint64", RawFieldUnavailabilityReason.AccessDenied);

        Assert.Equal(RawFieldAvailability.ExplicitNull, fNull.Availability);
        Assert.Equal(RawFieldAvailability.Present, fEmpty.Availability);
        Assert.Equal("", fEmpty.RawString);
        Assert.Equal(RawFieldAvailability.Present, fZero.Availability);
        Assert.Empty(fZero.RawBytes);
        Assert.Equal(RawFieldAvailability.Unavailable, fUnav.Availability);
        Assert.Equal(RawFieldUnavailabilityReason.AccessDenied, fUnav.UnavailabilityReason);
    }

    [Fact]
    public async Task ScanEngine_Cancel_Gate_Executes_Zero_Modules_And_Marks_Unimplemented_NotExecuted()
    {
        var engCancel = new ScanEngine(new StubGate(false), []);
        var cancelled = await engCancel.ExecuteAsync(ScanMode.Full, null, ExecutionPrivilegeLevel.StandardUser, @"E:\", "0.1.0", null, CancellationToken.None);
        Assert.True(cancelled.CancelledByUser);
        Assert.Null(cancelled.Snapshot);

        var engRun = new ScanEngine(new StubGate(true), []);
        var ran = await engRun.ExecuteAsync(ScanMode.Full, null, ExecutionPrivilegeLevel.StandardUser, @"E:\", "0.1.0", null, CancellationToken.None);
        Assert.False(ran.CancelledByUser);
        Assert.NotNull(ran.Snapshot);
        Assert.All(ran.Snapshot!.ModuleResults, m => Assert.Equal(CollectionItemStatus.NotRun, m.Status));
    }
}
