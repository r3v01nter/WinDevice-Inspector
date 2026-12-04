using System.Collections.Immutable;
using System.Runtime.InteropServices;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.Native;

public sealed record CoreAudioQueryOutcome(
    bool Succeeded,
    ImmutableArray<AudioEndpointInfo> Endpoints,
    string? DefaultPlaybackName,
    string? DefaultRecordingName,
    Exception? Error = null);

public interface ICoreAudioQueryClient
{
    Task<CoreAudioQueryOutcome> QueryEndpointsAsync(CancellationToken cancellationToken);
}

/// <summary>
/// 纯只读 Windows Core Audio (MMDevice API) COM 枚举实现。
/// 严禁播放音频、严禁打开麦克风录音、严禁采集用户音频流；所有 COM 对象均在 finally 中释放。
/// </summary>
public sealed class NativeCoreAudioClient : ICoreAudioQueryClient
{
    private const int EDataFlowRender = 0;
    private const int EDataFlowCapture = 1;
    private const int ERoleConsole = 0;
    private const uint DEVICE_STATE_ACTIVE = 0x00000001;
    private const uint DEVICE_STATE_DISABLED = 0x00000002;
    private const uint DEVICE_STATE_NOTPRESENT = 0x00000004;
    private const uint DEVICE_STATE_UNPLUGGED = 0x00000008;
    private const uint DEVICE_STATEMASK_ALL = 0x0000000F;
    private const uint STGM_READ = 0x00000000;

    private static readonly PropertyKey PKEY_Device_FriendlyName =
        new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);
    private static readonly PropertyKey PKEY_AudioEngine_DeviceFormat =
        new(new Guid("f19f064d-082c-4e27-bc73-6882a1bb8e4c"), 0);

    public Task<CoreAudioQueryOutcome> QueryEndpointsAsync(CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            IMMDeviceEnumerator? enumerator = null;
            try
            {
                var comType = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));
                if (comType is null)
                    return new CoreAudioQueryOutcome(false, ImmutableArray<AudioEndpointInfo>.Empty, null, null, new PlatformNotSupportedException("MMDeviceEnumerator CLSID not found."));

                enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(comType)!;

                string? defaultRenderId = TryGetDefaultEndpointId(enumerator, EDataFlowRender);
                string? defaultCaptureId = TryGetDefaultEndpointId(enumerator, EDataFlowCapture);

                var endpoints = ImmutableArray.CreateBuilder<AudioEndpointInfo>();
                string? defaultRenderName = null;
                string? defaultCaptureName = null;

                EnumerateFlow(enumerator, EDataFlowRender, "Render", defaultRenderId, endpoints, ref defaultRenderName);
                EnumerateFlow(enumerator, EDataFlowCapture, "Capture", defaultCaptureId, endpoints, ref defaultCaptureName);

                return new CoreAudioQueryOutcome(true, endpoints.ToImmutable(), defaultRenderName, defaultCaptureName);
            }
            catch (Exception ex)
            {
                return new CoreAudioQueryOutcome(false, ImmutableArray<AudioEndpointInfo>.Empty, null, null, ex);
            }
            finally
            {
                if (enumerator is not null) Marshal.ReleaseComObject(enumerator);
            }
        }, cancellationToken);
    }

    private static string? TryGetDefaultEndpointId(IMMDeviceEnumerator enumerator, int flow)
    {
        IMMDevice? dev = null;
        try
        {
            if (enumerator.GetDefaultAudioEndpoint(flow, ERoleConsole, out dev) == 0 && dev is not null)
            {
                if (dev.GetId(out var id) == 0) return id;
            }
        }
        catch { }
        finally
        {
            if (dev is not null) Marshal.ReleaseComObject(dev);
        }
        return null;
    }

    private static void EnumerateFlow(
        IMMDeviceEnumerator enumerator,
        int flow,
        string flowLabel,
        string? defaultId,
        ImmutableArray<AudioEndpointInfo>.Builder output,
        ref string? defaultFriendlyName)
    {
        IMMDeviceCollection? collection = null;
        try
        {
            if (enumerator.EnumAudioEndpoints(flow, DEVICE_STATEMASK_ALL, out collection) != 0 || collection is null)
                return;

            if (collection.GetCount(out var count) != 0) return;

            for (uint i = 0; i < count; i++)
            {
                IMMDevice? dev = null;
                IPropertyStore? store = null;
                try
                {
                    if (collection.Item(i, out dev) != 0 || dev is null) continue;
                    dev.GetId(out var id);
                    dev.GetState(out var state);
                    string? friendly = null;
                    int? sampleRate = null;
                    int? bits = null;
                    int? channels = null;

                    if (dev.OpenPropertyStore(STGM_READ, out store) == 0 && store is not null)
                    {
                        friendly = TryReadStringProperty(store, PKEY_Device_FriendlyName);
                        TryReadWaveFormat(store, PKEY_AudioEngine_DeviceFormat, out sampleRate, out bits, out channels);
                    }

                    bool isDefRender = flow == EDataFlowRender && !string.IsNullOrEmpty(defaultId) && string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase);
                    bool isDefCapture = flow == EDataFlowCapture && !string.IsNullOrEmpty(defaultId) && string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase);
                    if (isDefRender || isDefCapture) defaultFriendlyName = friendly ?? id;

                    output.Add(new AudioEndpointInfo
                    {
                        EndpointId = id,
                        FriendlyName = friendly,
                        Direction = flowLabel,
                        EndpointState = MapState(state),
                        IsDefaultPlayback = isDefRender,
                        IsDefaultRecording = isDefCapture,
                        SampleRateHz = sampleRate,
                        BitsPerSample = bits,
                        Channels = channels,
                        FormatNote = sampleRate.HasValue ? null : "NotAvailable"
                    });
                }
                finally
                {
                    if (store is not null) Marshal.ReleaseComObject(store);
                    if (dev is not null) Marshal.ReleaseComObject(dev);
                }
            }
        }
        finally
        {
            if (collection is not null) Marshal.ReleaseComObject(collection);
        }
    }

    private static string MapState(uint state) => state switch
    {
        DEVICE_STATE_ACTIVE => "Active",
        DEVICE_STATE_DISABLED => "Disabled",
        DEVICE_STATE_NOTPRESENT => "NotPresent",
        DEVICE_STATE_UNPLUGGED => "Unplugged",
        _ => $"Unknown(0x{state:X})"
    };

    private static string? TryReadStringProperty(IPropertyStore store, PropertyKey key)
    {
        var pv = new PropVariant();
        try
        {
            if (store.GetValue(ref key, out pv) == 0 && pv.vt == 31 && pv.ptrVal != IntPtr.Zero) // VT_LPWSTR
                return Marshal.PtrToStringUni(pv.ptrVal);
        }
        catch { }
        finally
        {
            PropVariantClear(ref pv);
        }
        return null;
    }

    private static void TryReadWaveFormat(IPropertyStore store, PropertyKey key, out int? sampleRate, out int? bits, out int? channels)
    {
        sampleRate = null;
        bits = null;
        channels = null;
        var pv = new PropVariant();
        try
        {
            if (store.GetValue(ref key, out pv) == 0 && pv.vt == 65 && pv.blobSize >= 16 && pv.blobPtr != IntPtr.Zero) // VT_BLOB
            {
                channels = Marshal.ReadInt16(pv.blobPtr, 2);
                sampleRate = Marshal.ReadInt32(pv.blobPtr, 4);
                bits = Marshal.ReadInt16(pv.blobPtr, 14);
            }
        }
        catch { }
        finally
        {
            PropVariantClear(ref pv);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey(Guid fmtid, int pid)
    {
        public Guid fmtid = fmtid;
        public int pid = pid;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct PropVariant
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public IntPtr ptrVal;
        [FieldOffset(8)] public int blobSize;
        [FieldOffset(16)] public IntPtr blobPtr;
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant pvar);

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, uint dwStateMask, out IMMDeviceCollection? ppDevices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice? ppEndpoint);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint pcDevices);
        [PreserveSig] int Item(uint nDevice, out IMMDevice? ppDevice);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, uint dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object? ppInterface);
        [PreserveSig] int OpenPropertyStore(uint stgmAccess, out IPropertyStore? ppProperties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string? ppstrId);
        [PreserveSig] int GetState(out uint pdwState);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint cProps);
        [PreserveSig] int GetAt(uint iProp, out PropertyKey pkey);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant pv);
    }
}
