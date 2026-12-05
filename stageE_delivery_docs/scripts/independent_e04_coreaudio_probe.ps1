<#
.SYNOPSIS
  Independent read-only Core Audio (IMMDeviceEnumerator) probe for E04 verification (TASK-0003-AUDIT-R3).
  Zero reference to any WinDeviceInspector assembly. Compatible with Windows PowerShell 5.1 and PowerShell 7.
#>
param(
    [string]$RawOutPath = "",
    [string]$SanitizedOutPath = ""
)
$ErrorActionPreference = 'Stop'

Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public sealed class IndependentAudioEndpointRow {
    public string Direction { get; set; }
    public string State { get; set; }
    public string FriendlyName { get; set; }
    public string EndpointId { get; set; }
    public bool IsDefaultPlayback { get; set; }
    public bool IsDefaultRecording { get; set; }
}

public static class IndependentCoreAudioProbe {
    private const int eRender = 0;
    private const int eCapture = 1;
    private const int eConsole = 0;
    private const uint DEVICE_STATEMASK_ALL = 0x0000000F;
    private const uint STGM_READ = 0x00000000;

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey {
        public Guid fmtid;
        public int pid;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct PropVariant {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public IntPtr ptrVal;
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant pvar);

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, uint dwStateMask, out IMMDeviceCollection ppDevices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection {
        [PreserveSig] int GetCount(out uint pcDevices);
        [PreserveSig] int Item(uint nDevice, out IMMDevice ppDevice);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice {
        [PreserveSig] int Activate(ref Guid iid, uint dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        [PreserveSig] int OpenPropertyStore(uint stgmAccess, out IPropertyStore ppProperties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
        [PreserveSig] int GetState(out uint pdwState);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore {
        [PreserveSig] int GetCount(out uint cProps);
        [PreserveSig] int GetAt(uint iProp, out PropertyKey pkey);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant pv);
    }

    private static string MapState(uint s) {
        if (s == 1) return "Active";
        if (s == 2) return "Disabled";
        if (s == 4) return "NotPresent";
        if (s == 8) return "Unplugged";
        return string.Format("Unknown(0x{0:X})", s);
    }

    private static string GetDefaultId(IMMDeviceEnumerator en, int flow) {
        IMMDevice dev = null;
        try {
            if (en.GetDefaultAudioEndpoint(flow, eConsole, out dev) == 0 && dev != null) {
                string id;
                if (dev.GetId(out id) == 0) return id;
            }
        } finally {
            if (dev != null) Marshal.ReleaseComObject(dev);
        }
        return null;
    }

    public static List<IndependentAudioEndpointRow> EnumerateAll() {
        var rows = new List<IndependentAudioEndpointRow>();
        IMMDeviceEnumerator en = null;
        try {
            var t = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));
            en = (IMMDeviceEnumerator)Activator.CreateInstance(t);
            string defRender = GetDefaultId(en, eRender);
            string defCapture = GetDefaultId(en, eCapture);

            int[] flows = new int[] { eRender, eCapture };
            foreach (int flow in flows) {
                string flowName = flow == eRender ? "Render" : "Capture";
                IMMDeviceCollection col = null;
                try {
                    if (en.EnumAudioEndpoints(flow, DEVICE_STATEMASK_ALL, out col) != 0 || col == null) continue;
                    uint count;
                    if (col.GetCount(out count) != 0) continue;
                    for (uint i = 0; i < count; i++) {
                        IMMDevice dev = null;
                        IPropertyStore st = null;
                        try {
                            if (col.Item(i, out dev) != 0 || dev == null) continue;
                            string id; dev.GetId(out id);
                            uint state; dev.GetState(out state);
                            string name = null;
                            if (dev.OpenPropertyStore(STGM_READ, out st) == 0 && st != null) {
                                var key = new PropertyKey { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };
                                PropVariant pv;
                                if (st.GetValue(ref key, out pv) == 0) {
                                    try { if (pv.vt == 31 && pv.ptrVal != IntPtr.Zero) name = Marshal.PtrToStringUni(pv.ptrVal); }
                                    finally { PropVariantClear(ref pv); }
                                }
                            }
                            rows.Add(new IndependentAudioEndpointRow {
                                Direction = flowName,
                                State = MapState(state),
                                FriendlyName = name,
                                EndpointId = id,
                                IsDefaultPlayback = (flow == eRender && !string.IsNullOrEmpty(defRender) && string.Equals(id, defRender, StringComparison.OrdinalIgnoreCase)),
                                IsDefaultRecording = (flow == eCapture && !string.IsNullOrEmpty(defCapture) && string.Equals(id, defCapture, StringComparison.OrdinalIgnoreCase))
                            });
                        } finally {
                            if (st != null) Marshal.ReleaseComObject(st);
                            if (dev != null) Marshal.ReleaseComObject(dev);
                        }
                    }
                } finally {
                    if (col != null) Marshal.ReleaseComObject(col);
                }
            }
        } finally {
            if (en != null) Marshal.ReleaseComObject(en);
        }
        return rows;
    }
}
"@

$all = [IndependentCoreAudioProbe]::EnumerateAll()
$pnpEps = @(Get-PnpDevice -Class AudioEndpoint -ErrorAction SilentlyContinue)
$render = @($all | Where-Object { $_.Direction -eq 'Render' })
$capture = @($all | Where-Object { $_.Direction -eq 'Capture' })
$defPlay = ($all | Where-Object { $_.IsDefaultPlayback } | Select-Object -First 1).FriendlyName
$defRec  = ($all | Where-Object { $_.IsDefaultRecording } | Select-Object -First 1).FriendlyName

$summary = [ordered]@{
    probe_source = "Independent COM IMMDeviceEnumerator (DEVICE_STATEMASK_ALL=0x0F, zero WinDeviceInspector DLL)"
    total_endpoints = $all.Count
    render_total = $render.Count
    render_by_state = [ordered]@{
        Active     = @($render | Where-Object { $_.State -eq 'Active' }).Count
        Disabled   = @($render | Where-Object { $_.State -eq 'Disabled' }).Count
        NotPresent = @($render | Where-Object { $_.State -eq 'NotPresent' }).Count
        Unplugged  = @($render | Where-Object { $_.State -eq 'Unplugged' }).Count
    }
    capture_total = $capture.Count
    capture_by_state = [ordered]@{
        Active     = @($capture | Where-Object { $_.State -eq 'Active' }).Count
        Disabled   = @($capture | Where-Object { $_.State -eq 'Disabled' }).Count
        NotPresent = @($capture | Where-Object { $_.State -eq 'NotPresent' }).Count
        Unplugged  = @($capture | Where-Object { $_.State -eq 'Unplugged' }).Count
    }
    default_playback = $defPlay
    default_recording = $defRec
    pnp_audioendpoint_count = $pnpEps.Count
    scope_difference_note = "Get-PnpDevice -Class AudioEndpoint lists currently present PnP endpoint devnodes (typically active/unplugged present endpoints), whereas Core Audio IMMDeviceEnumerator with DEVICE_STATEMASK_ALL (0x0F) additionally enumerates historical NotPresent and Disabled logical MMDevice endpoints stored in Windows Audio Endpoint Builder."
}

$rawPayload = [ordered]@{ summary = $summary; endpoints = $all }
$sanEndpoints = $all | ForEach-Object {
    [ordered]@{
        Direction = $_.Direction
        State = $_.State
        FriendlyName = $_.FriendlyName
        EndpointId = "<REDACTED_ENDPOINT_ID>"
        IsDefaultPlayback = $_.IsDefaultPlayback
        IsDefaultRecording = $_.IsDefaultRecording
    }
}
$sanPayload = [ordered]@{ summary = $summary; endpoints = $sanEndpoints }

$sanJson = $sanPayload | ConvertTo-Json -Depth 5
Write-Output $sanJson

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
if ($RawOutPath) {
    $resolvedRaw = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($RawOutPath)
    [System.IO.File]::WriteAllText($resolvedRaw, ($rawPayload | ConvertTo-Json -Depth 5), $utf8NoBom)
}
if ($SanitizedOutPath) {
    $resolvedSan = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($SanitizedOutPath)
    [System.IO.File]::WriteAllText($resolvedSan, $sanJson, $utf8NoBom)
}
