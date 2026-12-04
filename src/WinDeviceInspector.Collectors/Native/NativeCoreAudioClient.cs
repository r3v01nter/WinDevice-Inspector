using System.Collections.Immutable;
using System.Runtime.InteropServices;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.Native;

public sealed record CoreAudioQueryOutcome(
    bool Succeeded,
    ImmutableArray<AudioEndpointInfo> Endpoints,
    string? DefaultPlaybackName,
    string? DefaultRecordingName,
    Exception? Error = null,
    ImmutableArray<CollectionErrorDetail> Errors = default,
    bool PartialData = false);

public interface ICoreAudioQueryClient
{
    Task<CoreAudioQueryOutcome> QueryEndpointsAsync(CancellationToken cancellationToken);
}

/// <summary>
/// 纯只读 Windows Core Audio (MMDevice API) COM 枚举实现。
/// 严格检查并记录 EnumAudioEndpoints、GetCount、Item、GetDefaultAudioEndpoint 与 OpenPropertyStore 的 HRESULT 失败，
/// 绝不静默吞错后宣称全部枚举成功；所有 COM 对象在 finally 中释放。
/// </summary>
public sealed class NativeCoreAudioClient : ICoreAudioQueryClient
{
    private const int EDataFlowRender = 0;
    private const int EDataFlowCapture = 1;
    private const int ERoleConsole = 0;
    private const int E_NOTFOUND = unchecked((int)0x80070490);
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
            var errors = ImmutableArray.CreateBuilder<CollectionErrorDetail>();
            try
            {
                var comType = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));
                if (comType is null)
                {
                    var pns = new PlatformNotSupportedException("MMDeviceEnumerator CLSID not found.");
                    errors.Add(new CollectionErrorDetail
                    {
                        DataSource = "CoreAudio:IMMDeviceEnumerator",
                        ErrorCode = "COREAUDIO_CLSID_NOT_FOUND",
                        RawErrorMessage = pns.Message,
                        ExceptionType = pns.GetType().FullName
                    });
                    return new CoreAudioQueryOutcome(false, ImmutableArray<AudioEndpointInfo>.Empty, null, null, pns, errors.ToImmutable());
                }

                enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(comType)!;

                string? defaultRenderId = TryGetDefaultEndpointId(enumerator, EDataFlowRender, "Render", errors);
                string? defaultCaptureId = TryGetDefaultEndpointId(enumerator, EDataFlowCapture, "Capture", errors);

                var endpoints = ImmutableArray.CreateBuilder<AudioEndpointInfo>();
                string? defaultRenderName = null;
                string? defaultCaptureName = null;

                bool renderOk = EnumerateFlow(enumerator, EDataFlowRender, "Render", defaultRenderId, endpoints, ref defaultRenderName, errors);
                bool captureOk = EnumerateFlow(enumerator, EDataFlowCapture, "Capture", defaultCaptureId, endpoints, ref defaultCaptureName, errors);

                var errArr = errors.ToImmutable();
                var anyFlowOk = renderOk || captureOk;
                return new CoreAudioQueryOutcome(
                    Succeeded: anyFlowOk && (errArr.Length == 0 || endpoints.Count > 0),
                    Endpoints: endpoints.ToImmutable(),
                    DefaultPlaybackName: defaultRenderName,
                    DefaultRecordingName: defaultCaptureName,
                    Error: null,
                    Errors: errArr,
                    PartialData: errArr.Length > 0 && (endpoints.Count > 0 || anyFlowOk));
            }
            catch (Exception ex)
            {
                errors.Add(new CollectionErrorDetail
                {
                    DataSource = "CoreAudio:IMMDeviceEnumerator",
                    ErrorCode = "COREAUDIO_EXCEPTION",
                    RawErrorMessage = ex.Message,
                    ExceptionType = ex.GetType().FullName,
                    HResult = ex.HResult
                });
                return new CoreAudioQueryOutcome(false, ImmutableArray<AudioEndpointInfo>.Empty, null, null, ex, errors.ToImmutable());
            }
            finally
            {
                if (enumerator is not null) Marshal.ReleaseComObject(enumerator);
            }
        }, cancellationToken);
    }

    private static string? TryGetDefaultEndpointId(
        IMMDeviceEnumerator enumerator,
        int flow,
        string flowLabel,
        ImmutableArray<CollectionErrorDetail>.Builder errors)
    {
        IMMDevice? dev = null;
        try
        {
            var hr = enumerator.GetDefaultAudioEndpoint(flow, ERoleConsole, out dev);
            if (hr == 0 && dev is not null)
            {
                var idHr = dev.GetId(out var id);
                if (idHr == 0) return id;
                errors.Add(new CollectionErrorDetail
                {
                    DataSource = $"CoreAudio:GetDefaultAudioEndpoint({flowLabel}).GetId",
                    ErrorCode = "COREAUDIO_DEFAULT_ID_FAILED",
                    HResult = idHr,
                    RawErrorMessage = $"IMMDevice.GetId failed for default {flowLabel} endpoint with HRESULT 0x{idHr:X8}."
                });
            }
            else if (hr != E_NOTFOUND)
            {
                errors.Add(new CollectionErrorDetail
                {
                    DataSource = $"CoreAudio:GetDefaultAudioEndpoint({flowLabel})",
                    ErrorCode = "COREAUDIO_DEFAULT_ENDPOINT_FAILED",
                    HResult = hr,
                    RawErrorMessage = $"IMMDeviceEnumerator.GetDefaultAudioEndpoint({flowLabel}) failed with HRESULT 0x{hr:X8}."
                });
            }
        }
        catch (Exception ex)
        {
            errors.Add(new CollectionErrorDetail
            {
                DataSource = $"CoreAudio:GetDefaultAudioEndpoint({flowLabel})",
                ErrorCode = "COREAUDIO_DEFAULT_ENDPOINT_EXCEPTION",
                HResult = ex.HResult,
                ExceptionType = ex.GetType().FullName,
                RawErrorMessage = ex.Message
            });
        }
        finally
        {
            if (dev is not null) Marshal.ReleaseComObject(dev);
        }
        return null;
    }

    private static bool EnumerateFlow(
        IMMDeviceEnumerator enumerator,
        int flow,
        string flowLabel,
        string? defaultId,
        ImmutableArray<AudioEndpointInfo>.Builder output,
        ref string? defaultFriendlyName,
        ImmutableArray<CollectionErrorDetail>.Builder errors)
    {
        IMMDeviceCollection? collection = null;
        try
        {
            var enumHr = enumerator.EnumAudioEndpoints(flow, DEVICE_STATEMASK_ALL, out collection);
            if (enumHr != 0 || collection is null)
            {
                errors.Add(new CollectionErrorDetail
                {
                    DataSource = $"CoreAudio:EnumAudioEndpoints({flowLabel})",
                    ErrorCode = "COREAUDIO_ENUM_FAILED",
                    HResult = enumHr,
                    RawErrorMessage = $"IMMDeviceEnumerator.EnumAudioEndpoints({flowLabel}) failed with HRESULT 0x{enumHr:X8}."
                });
                return false;
            }

            var countHr = collection.GetCount(out var count);
            if (countHr != 0)
            {
                errors.Add(new CollectionErrorDetail
                {
                    DataSource = $"CoreAudio:IMMDeviceCollection.GetCount({flowLabel})",
                    ErrorCode = "COREAUDIO_GETCOUNT_FAILED",
                    HResult = countHr,
                    RawErrorMessage = $"IMMDeviceCollection.GetCount({flowLabel}) failed with HRESULT 0x{countHr:X8}."
                });
                return false;
            }

            for (uint i = 0; i < count; i++)
            {
                IMMDevice? dev = null;
                IPropertyStore? store = null;
                try
                {
                    var itemHr = collection.Item(i, out dev);
                    if (itemHr != 0 || dev is null)
                    {
                        errors.Add(new CollectionErrorDetail
                        {
                            DataSource = $"CoreAudio:IMMDeviceCollection.Item({flowLabel}[{i}])",
                            ErrorCode = "COREAUDIO_ITEM_FAILED",
                            HResult = itemHr,
                            RawErrorMessage = $"IMMDeviceCollection.Item({i}) for {flowLabel} failed with HRESULT 0x{itemHr:X8}."
                        });
                        continue;
                    }

                    var idHr = dev.GetId(out var id);
                    if (idHr != 0)
                    {
                        errors.Add(new CollectionErrorDetail
                        {
                            DataSource = $"CoreAudio:IMMDevice.GetId({flowLabel}[{i}])",
                            ErrorCode = "COREAUDIO_GETID_FAILED",
                            HResult = idHr,
                            RawErrorMessage = $"IMMDevice.GetId failed with HRESULT 0x{idHr:X8}."
                        });
                    }

                    var stHr = dev.GetState(out var state);
                    string? friendly = null;
                    int? sampleRate = null;
                    int? bits = null;
                    int? channels = null;
                    string? propNote = null;

                    var propHr = dev.OpenPropertyStore(STGM_READ, out store);
                    if (propHr == 0 && store is not null)
                    {
                        friendly = TryReadStringProperty(store, PKEY_Device_FriendlyName);
                        TryReadWaveFormat(store, PKEY_AudioEngine_DeviceFormat, out sampleRate, out bits, out channels);
                    }
                    else
                    {
                        propNote = $"OpenPropertyStore failed (HRESULT 0x{propHr:X8})";
                        errors.Add(new CollectionErrorDetail
                        {
                            DataSource = $"CoreAudio:OpenPropertyStore({id ?? $"{flowLabel}[{i}]"})",
                            ErrorCode = "COREAUDIO_PROPSTORE_FAILED",
                            HResult = propHr,
                            RawErrorMessage = $"IMMDevice.OpenPropertyStore failed with HRESULT 0x{propHr:X8}."
                        });
                    }

                    bool isDefRender = flow == EDataFlowRender && !string.IsNullOrEmpty(defaultId) && string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase);
                    bool isDefCapture = flow == EDataFlowCapture && !string.IsNullOrEmpty(defaultId) && string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase);
                    if (isDefRender || isDefCapture) defaultFriendlyName = friendly ?? id;

                    output.Add(new AudioEndpointInfo
                    {
                        EndpointId = id,
                        FriendlyName = friendly,
                        Direction = flowLabel,
                        EndpointState = stHr == 0 ? MapState(state) : $"StateQueryFailed(0x{stHr:X8})",
                        IsDefaultPlayback = isDefRender,
                        IsDefaultRecording = isDefCapture,
                        SampleRateHz = sampleRate,
                        BitsPerSample = bits,
                        Channels = channels,
                        FormatNote = sampleRate.HasValue ? null : (propNote ?? "NotAvailable")
                    });
                }
                finally
                {
                    if (store is not null) Marshal.ReleaseComObject(store);
                    if (dev is not null) Marshal.ReleaseComObject(dev);
                }
            }
            return true;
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
            if (store.GetValue(ref key, out pv) == 0 && pv.vt == 31 && pv.ptrVal != IntPtr.Zero)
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
            if (store.GetValue(ref key, out pv) == 0 && pv.vt == 65 && pv.blobSize >= 16 && pv.blobPtr != IntPtr.Zero)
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
