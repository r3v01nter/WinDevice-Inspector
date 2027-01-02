using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Text;

namespace WinDeviceInspector.Collectors.Native;

public sealed record CfgMgrNodeDetails(
    bool Found,
    bool IsPresent,
    uint StatusFlags,
    uint ProblemCode,
    string? ParentInstanceId,
    ImmutableArray<string> LocationPaths,
    string? ContainerId,
    uint ConfigRetCode = 0);

public interface ICfgMgr32Client
{
    CfgMgrNodeDetails TryQueryNode(string deviceInstanceId);
    string? GetPcieLinkSummary(string? deviceInstanceId) => null;
}

/// <summary>
/// 纯只读 cfgmgr32.dll P/Invoke 封装，用于获取 PnP 设备父节点、实时存在状态、问题代码、LocationPaths 与 ContainerId。
/// </summary>
public sealed class NativeCfgMgr32Client : ICfgMgr32Client
{
    private const uint CR_SUCCESS = 0x00000000;
    private const uint CM_LOCATE_DEVNODE_NORMAL = 0x00000000;
    private const uint CM_LOCATE_DEVNODE_PHANTOM = 0x00000001;
    private const uint CR_BUFFER_SMALL = 0x0000001A;

    private static readonly DEVPROPKEY DEVPKEY_Device_LocationPaths =
        new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 37);
    private static readonly DEVPROPKEY DEVPKEY_Device_ContainerId =
        new(new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), 2);
    private static readonly DEVPROPKEY DEVPKEY_PciDevice_CurrentLinkSpeed =
        new(new Guid("3ab22e31-8264-4b4e-9af5-a8d2d8e33e62"), 9);
    private static readonly DEVPROPKEY DEVPKEY_PciDevice_CurrentLinkWidth =
        new(new Guid("3ab22e31-8264-4b4e-9af5-a8d2d8e33e62"), 10);
    private static readonly DEVPROPKEY DEVPKEY_PciDevice_MaxLinkSpeed =
        new(new Guid("3ab22e31-8264-4b4e-9af5-a8d2d8e33e62"), 11);
    private static readonly DEVPROPKEY DEVPKEY_PciDevice_MaxLinkWidth =
        new(new Guid("3ab22e31-8264-4b4e-9af5-a8d2d8e33e62"), 12);
    internal static readonly DEVPROPKEY DEVPKEY_Device_Driver =
        new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 11);

    public string? GetPcieLinkSummary(string? deviceInstanceId)
    {
        if (string.IsNullOrWhiteSpace(deviceInstanceId) ||
            !deviceInstanceId.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase))
            return null;

        try
        {
            var crLoc = CM_Locate_DevNodeW(out var devInst, deviceInstanceId, CM_LOCATE_DEVNODE_NORMAL);
            if (crLoc != CR_SUCCESS)
            {
                if (crLoc == 0x00000033 /* CR_ACCESS_DENIED */) return "PCIe Link: PermissionDenied";
                return null;
            }

            var curSpeed = TryGetUInt32Property(devInst, DEVPKEY_PciDevice_CurrentLinkSpeed);
            var maxSpeed = TryGetUInt32Property(devInst, DEVPKEY_PciDevice_MaxLinkSpeed);
            var curWidth = TryGetUInt32Property(devInst, DEVPKEY_PciDevice_CurrentLinkWidth);
            var maxWidth = TryGetUInt32Property(devInst, DEVPKEY_PciDevice_MaxLinkWidth);

            return FormatPcieLinkSummary(curSpeed, curWidth, maxSpeed, maxWidth);
        }
        catch (UnauthorizedAccessException)
        {
            return "PCIe Link: PermissionDenied";
        }
        catch (Exception ex)
        {
            return $"PCIe Link: QueryFailed ({ex.GetType().Name})";
        }
    }

    public static string? FormatPcieLinkSummary(uint? curSpeed, uint? curWidth, uint? maxSpeed, uint? maxWidth)
    {
        if (curSpeed is null && curWidth is null && maxSpeed is null && maxWidth is null)
            return null;

        static string FmtGen(uint? s) => s switch
        {
            1 => "Gen1",
            2 => "Gen2",
            3 => "Gen3",
            4 => "Gen4",
            5 => "Gen5",
            6 => "Gen6",
            _ => s.HasValue ? $"Gen{s.Value}" : "Gen?"
        };

        var curText = $"{FmtGen(curSpeed)} x{(curWidth?.ToString() ?? "?")}";
        var maxText = maxSpeed.HasValue || maxWidth.HasValue
            ? $" (Max {FmtGen(maxSpeed)} x{(maxWidth?.ToString() ?? "?")})"
            : string.Empty;
        var downgraded = (curSpeed.HasValue && maxSpeed.HasValue && curSpeed.Value < maxSpeed.Value) ||
                         (curWidth.HasValue && maxWidth.HasValue && curWidth.Value < maxWidth.Value);
        return $"PCIe {curText}{maxText}{(downgraded ? " [Downgraded]" : string.Empty)}";
    }

    public string? TryGetDeviceDriverKey(string? deviceInstanceId)
    {
        if (string.IsNullOrWhiteSpace(deviceInstanceId)) return null;
        try
        {
            if (CM_Locate_DevNodeW(out var devInst, deviceInstanceId, CM_LOCATE_DEVNODE_NORMAL) != CR_SUCCESS)
                return null;
            uint propType = 0;
            uint size = 0;
            var key = DEVPKEY_Device_Driver;
            var cr = CM_Get_DevNode_PropertyW(devInst, ref key, out propType, null, ref size, 0);
            if ((cr != CR_BUFFER_SMALL && cr != CR_SUCCESS) || size == 0 || size > 4096)
                return null;
            var buffer = new byte[size];
            cr = CM_Get_DevNode_PropertyW(devInst, ref key, out propType, buffer, ref size, 0);
            if (cr != CR_SUCCESS) return null;
            return Encoding.Unicode.GetString(buffer, 0, (int)size).TrimEnd('\0');
        }
        catch { return null; }
    }

    public CfgMgrNodeDetails TryQueryNode(string deviceInstanceId)
    {
        if (string.IsNullOrWhiteSpace(deviceInstanceId))
            return new CfgMgrNodeDetails(false, false, 0, 0, null, ImmutableArray<string>.Empty, null);

        try
        {
            uint devInst = 0;
            bool isPresent = true;
            var cr = CM_Locate_DevNodeW(out devInst, deviceInstanceId, CM_LOCATE_DEVNODE_NORMAL);
            if (cr != CR_SUCCESS)
            {
                isPresent = false;
                cr = CM_Locate_DevNodeW(out devInst, deviceInstanceId, CM_LOCATE_DEVNODE_PHANTOM);
                if (cr != CR_SUCCESS)
                    return new CfgMgrNodeDetails(false, false, 0, 0, null, ImmutableArray<string>.Empty, null, cr);
            }

            uint status = 0;
            uint prob = 0;
            uint statusCr = CR_SUCCESS;
            if (isPresent)
            {
                statusCr = CM_Get_DevNode_Status(out status, out prob, devInst, 0);
            }

            string? parentId = null;
            if (CM_Get_Parent(out var parentInst, devInst, 0) == CR_SUCCESS)
            {
                var buf = new char[512];
                if (CM_Get_Device_IDW(parentInst, buf, buf.Length, 0) == CR_SUCCESS)
                {
                    var zeroIdx = Array.IndexOf(buf, '\0');
                    parentId = zeroIdx >= 0 ? new string(buf, 0, zeroIdx) : new string(buf);
                }
            }

            var locations = TryGetMultiStringProperty(devInst, DEVPKEY_Device_LocationPaths);
            var containerId = TryGetGuidProperty(devInst, DEVPKEY_Device_ContainerId);

            return new CfgMgrNodeDetails(true, isPresent, status, prob, parentId, locations, containerId, statusCr);
        }
        catch
        {
            return new CfgMgrNodeDetails(false, false, 0, 0, null, ImmutableArray<string>.Empty, null);
        }
    }

    private static ImmutableArray<string> TryGetMultiStringProperty(uint devInst, DEVPROPKEY key)
    {
        uint propType = 0;
        uint size = 0;
        var cr = CM_Get_DevNode_PropertyW(devInst, ref key, out propType, null, ref size, 0);
        if ((cr != CR_BUFFER_SMALL && cr != CR_SUCCESS) || size == 0 || size > 65536)
            return ImmutableArray<string>.Empty;

        var buffer = new byte[size];
        cr = CM_Get_DevNode_PropertyW(devInst, ref key, out propType, buffer, ref size, 0);
        if (cr != CR_SUCCESS)
            return ImmutableArray<string>.Empty;

        var decoded = Encoding.Unicode.GetString(buffer, 0, (int)size);
        var parts = decoded.Split('\0', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.ToImmutableArray();
    }

    private static string? TryGetGuidProperty(uint devInst, DEVPROPKEY key)
    {
        uint propType = 0;
        uint size = 16;
        var buffer = new byte[16];
        var cr = CM_Get_DevNode_PropertyW(devInst, ref key, out propType, buffer, ref size, 0);
        if (cr == CR_SUCCESS && size == 16)
            return new Guid(buffer).ToString("B").ToUpperInvariant();
        return null;
    }

    private static uint? TryGetUInt32Property(uint devInst, DEVPROPKEY key)
    {
        uint propType = 0;
        uint size = 4;
        var buffer = new byte[4];
        var cr = CM_Get_DevNode_PropertyW(devInst, ref key, out propType, buffer, ref size, 0);
        if (cr == CR_SUCCESS && size == 4)
            return BitConverter.ToUInt32(buffer, 0);
        return null;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct DEVPROPKEY(Guid fmtid, uint pid)
    {
        public Guid fmtid = fmtid;
        public uint pid = pid;
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Locate_DevNodeW(out uint pdnDevInst, string pDeviceID, uint ulFlags);

    [DllImport("cfgmgr32.dll")]
    private static extern uint CM_Get_Parent(out uint pdnDevInst, uint dnDevInst, uint ulFlags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_Device_IDW(uint dnDevInst, [Out] char[] Buffer, int BufferLen, uint ulFlags);

    [DllImport("cfgmgr32.dll")]
    private static extern uint CM_Get_DevNode_Status(out uint pulStatus, out uint pulProblemNumber, uint dnDevInst, uint ulFlags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_DevNode_PropertyW(
        uint dnDevInst,
        ref DEVPROPKEY PropertyKey,
        out uint PropertyType,
        [Out] byte[]? PropertyBuffer,
        ref uint PropertyBufferSize,
        uint ulFlags);
}
