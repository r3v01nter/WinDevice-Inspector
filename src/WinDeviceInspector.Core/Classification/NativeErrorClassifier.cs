using System.ComponentModel;
using System.Security;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Core.Classification;

public enum NativeApiNamespace
{
    Win32 = 0,
    ComOrWmi = 1,
    TbsTpm = 2,
    CfgMgr32 = 3,
    EventLog = 4
}

/// <summary>
/// 分 API 命名空间独立解释原生错误码（对齐严格八态 CollectionItemStatus）：
/// - TBS 0x80284001 (TBS_E_INTERNAL_ERROR) -> Failed（绝非 PermissionDenied）
/// - TBS 0x80284012 (TBS_E_ACCESS_DENIED)  -> PermissionDenied
/// - Win32 1300 (ERROR_NOT_ALL_ASSIGNED)   -> 仅当后续目标操作因缺权失败时判 PermissionDenied，否则 Partial
/// - EventLog：按真实异常类型 + HResult/Win32 错误码联合判断
/// </summary>
public static class NativeErrorClassifier
{
    public const int Win32ErrorAccessDenied = 5;
    public const int Win32ErrorPrivilegeNotHeld = 1314;
    public const int Win32ErrorNotAllAssigned = 1300;
    public const int Win32ErrorInvalidFunction = 1;
    public const int Win32ErrorNotSupported = 50;
    public const int Win32ErrorFileNotFound = 2;
    public const int Win32ErrorNotFound = 1168;
    public const int Win32ErrorEvtChannelNotFound = 15007;

    public const int HResultAccessDenied = unchecked((int)0x80070005);
    public const int HResultWbemAccessDenied = unchecked((int)0x80041003);
    public const int HResultPrivilegeNotHeld = unchecked((int)0x80070522);
    public const int HResultWbemNotSupported = unchecked((int)0x8004100C);
    public const int TbsInternalError = unchecked((int)0x80284001);
    public const int TbsAccessDenied = unchecked((int)0x80284012);
    public const int TbsTpmNotFound = unchecked((int)0x8028400F);

    public const uint CfgMgrAccessDenied = 0x00000033;
    public const uint CfgMgrNoSuchDevNode = 0x0000000D;

    public static CollectionItemStatus ClassifyException(
        NativeApiNamespace apiNamespace,
        Exception ex,
        bool downstreamTargetFailed = true)
    {
        ArgumentNullException.ThrowIfNull(ex);

        if (ex is UnauthorizedAccessException or SecurityException)
            return CollectionItemStatus.PermissionDenied;

        if (ex is PlatformNotSupportedException or NotSupportedException)
            return CollectionItemStatus.Unsupported;

        if (ex is FileNotFoundException)
            return CollectionItemStatus.NotFound;

        if (ex is Win32Exception w32)
            return ClassifyWin32Code(w32.NativeErrorCode, downstreamTargetFailed);

        if (ex.GetType().FullName == "System.Management.ManagementException")
        {
            var errCode = ex.GetType().GetProperty("ErrorCode")?.GetValue(ex)?.ToString();
            return ClassifyWmiStatusName(errCode, ex.HResult);
        }

        if (apiNamespace == NativeApiNamespace.EventLog &&
            ex.GetType().Name.Equals("EventLogNotFoundException", StringComparison.Ordinal))
            return CollectionItemStatus.NotFound;

        return ClassifyHResult(apiNamespace, ex.HResult);
    }

    public static CollectionItemStatus ClassifyWmiStatusName(string? wmiStatusName, int fallbackHResult = unchecked((int)0x80131501)) =>
        wmiStatusName switch
        {
            "AccessDenied" or "PrivilegeNotHeld" => CollectionItemStatus.PermissionDenied,
            "NotSupported" or "ProviderNotCapable" or "InvalidClass" => CollectionItemStatus.Unsupported,
            "NotFound" or "InvalidNamespace" => CollectionItemStatus.NotFound,
            _ => ClassifyHResult(NativeApiNamespace.ComOrWmi, fallbackHResult)
        };

    public static CollectionItemStatus ClassifyWin32Code(int nativeErrorCode, bool downstreamTargetFailed = true) =>
        nativeErrorCode switch
        {
            Win32ErrorAccessDenied or Win32ErrorPrivilegeNotHeld => CollectionItemStatus.PermissionDenied,
            Win32ErrorNotAllAssigned => downstreamTargetFailed ? CollectionItemStatus.PermissionDenied : CollectionItemStatus.Partial,
            Win32ErrorInvalidFunction or Win32ErrorNotSupported => CollectionItemStatus.Unsupported,
            Win32ErrorFileNotFound or Win32ErrorNotFound or Win32ErrorEvtChannelNotFound => CollectionItemStatus.NotFound,
            _ => CollectionItemStatus.Failed
        };

    public static CollectionItemStatus ClassifyHResult(NativeApiNamespace apiNamespace, int hresult)
    {
        if (apiNamespace == NativeApiNamespace.TbsTpm)
        {
            return hresult switch
            {
                TbsInternalError => CollectionItemStatus.Failed,
                TbsAccessDenied => CollectionItemStatus.PermissionDenied,
                TbsTpmNotFound => CollectionItemStatus.NotFound,
                _ => CollectionItemStatus.Failed
            };
        }

        return hresult switch
        {
            HResultAccessDenied or HResultWbemAccessDenied or HResultPrivilegeNotHeld => CollectionItemStatus.PermissionDenied,
            HResultWbemNotSupported => CollectionItemStatus.Unsupported,
            _ => CollectionItemStatus.Failed
        };
    }

    public static CollectionItemStatus ClassifyCfgMgr32(uint configRet) => configRet switch
    {
        CfgMgrAccessDenied => CollectionItemStatus.PermissionDenied,
        CfgMgrNoSuchDevNode => CollectionItemStatus.NotFound,
        _ => CollectionItemStatus.Failed
    };
}
