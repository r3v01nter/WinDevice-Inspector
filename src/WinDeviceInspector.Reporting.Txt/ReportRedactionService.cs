using System.Collections.Immutable;
using System.Text;
using System.Text.RegularExpressions;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Reporting.Txt;

/// <summary>
/// 原始报告与脱敏分享副本隔离服务。
/// 严格遵守 TASK-0003-AUDIT-R7 安全门禁：在独立审查通过前，IPv6 自动脱敏强制保持关闭并在副本头部显式警告。
/// </summary>
public sealed class ReportRedactionService : IReportRedactionService
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(2);
    private static readonly Encoding Utf8WithBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
    private static readonly Regex WinAbsPathRe = new(@"[A-Za-z]:[\\/][^\r\n|""';]+", RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex UncPathRe = new(@"\\\\(?!\.\\)[^\r\n|""';]+", RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex MacRe = new(@"(?<![0-9A-Fa-f])(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}(?![0-9A-Fa-f])", RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex Ipv4Re = new(@"(?<![\d.])(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)(?![\d.])", RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex Ipv4VersionContextRe = new(@"(?i)(?:(?:[A-Za-z_]*(?:version|ver(?:\s*/\s*date)?|build|driver|sdk|runtime|release|assembly|bios|firmware|windows|dotnet|oid|schema)|驱动版本(?:\s*/\s*日期)?|版本)[""'`>]?\s*[:=#>""'`-]?\s*[""'`]?\s*|Driver=[^|\r\n]+?\s+|\bv)$", RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex SerialKvRe = new(@"((?:(?:Board|Disk|Drive|Monitor|Baseboard|System|EDID|Volume|BIOS|Chassis|DIMM)\s*)?(?:Serial(?:\s*Number)?|S/N|Service\s*Tag|Asset\s*Tag|(?:硬盘|主板)?序列号)\s*[:=]\s*)((?:(?!\s+[A-Za-z_][A-Za-z0-9_/-]*[:=])[^\r\n|,;])+)", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex UserKvRe = new(@"((?:\b(?:User(?:Name)?|LogonUser|Owner|Account)|用户名|当前用户|登录用户|账户|所有者)\s*[:=]\s*)((?:(?!\s+[A-Za-z_][A-Za-z0-9_/-]*[:=])[^\r\n|,;])+)", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex ProxyCredRe = new(@"(\b(?:https?|socks4a?|socks5h?|ftp)://)([^\s:/|]+:[^\s/|]+@)", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex ProxySecretKvRe = new(@"(\b(?:ProxyPassword|ProxyPass|ProxySecret|ProxyAuth|ProxyCred(?:ential)?s?)\s*[:=]\s*|Bearer\s+)((?:(?!\s+[A-Za-z_][A-Za-z0-9_/-]*[:=])[^\r\n|,;])+)", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex SsidKvRe = new(@"(\b(?:WLAN\s+|Wi-?Fi\s+)?SSID\s*[:=]\s*)((?:(?!\s+[A-Za-z_][A-Za-z0-9_/-]*[:=])[^\r\n|,;])+)", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex PnpInstRe = new(@"\b((?:PCI|USB|HID|HDAUDIO|ACPI|MONITOR|SCSI|IDE|STORAGE|SWD|BTH|BTHENUM|BTHLE|BTHLEDEVICE|DISPLAY|USBSTOR|WPDBUSENUMROOT|UMB|VMBUS|MMDEVAPI|WPD|PRINTENUM|AVCTP|BTHHFENUM|ROOT)\\[^\\\r\n|\s]+\\)([^\r\n|\s;,]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex PnpHashInstRe = new(@"(\\\\\?\\(?:SWD|USB|HID|HDAUDIO|PCI|BTH|BTHENUM|BTHLE|DISPLAY|STORAGE|MONITOR|ROOT)#[^#\r\n|\s]+#)([^\r\n|\s;,]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);

    private static readonly HashSet<string> GenericSystemAccounts = new(StringComparer.OrdinalIgnoreCase)
    {
        "SYSTEM", "LOCAL SERVICE", "NETWORK SERVICE", "DEFAULT", "PUBLIC", "GUEST",
        "ADMIN", "ADMINISTRATOR", "USER", "ALL USERS", "N/A", "UNKNOWN", "-"
    };

    // Guard standalone Environment.UserName replacement so common diagnostic English words
    // (when a user's Windows account happens to be named e.g. "Home", "Work", or "Disk") do not wreck the report.
    private static readonly HashSet<string> CommonDiagnosticStopwords = new(StringComparer.OrdinalIgnoreCase)
    {
        "HOME", "WORK", "DISK", "HOST", "MODE", "READ", "TRUE", "FALSE", "DATA", "TEST",
        "MAIN", "INFO", "NONE", "AUTO", "PORT", "ROOT", "NAME", "PATH", "TYPE", "FILE",
        "CODE", "CORE", "PLAY", "LINK", "LOAD", "TIME", "DATE", "SIZE", "FREE", "USED",
        "GOOD", "HIGH", "OPEN", "STOP", "BASE", "BOOT", "COPY", "DONE", "IDLE", "LIST",
        "NEXT", "NOTE", "PASS", "SCAN", "SEND", "SHOW", "TEXT", "VIEW", "WAIT", "ZERO",
        "WIN", "DEV", "PRO", "SYS", "USB", "MAC", "CPU", "GPU", "RAM", "LAN", "WAN", "NET"
    };

    public ReportRedactionResult CreateShareableRedactedCopy(
        byte[] rawUtf8BomCrlfBytes,
        DiagnosticScanSnapshot snapshot,
        RedactionPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(rawUtf8BomCrlfBytes);
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(policy);

        // 绝不修改原始字节数组；解码为独立字符串处理
        bool hasBom = rawUtf8BomCrlfBytes.Length >= 3 &&
                      rawUtf8BomCrlfBytes[0] == 0xEF && rawUtf8BomCrlfBytes[1] == 0xBB && rawUtf8BomCrlfBytes[2] == 0xBF;
        string text = hasBom
            ? Encoding.UTF8.GetString(rawUtf8BomCrlfBytes, 3, rawUtf8BomCrlfBytes.Length - 3)
            : Encoding.UTF8.GetString(rawUtf8BomCrlfBytes);

        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        int CountAndReplace(ref string target, Regex re, string repl, string key)
        {
            int c = 0;
            target = re.Replace(target, _ => { c++; return repl; });
            counts[key] = c;
            return c;
        }

        static bool IsRedactionPlaceholderOrNa(string value) =>
            string.IsNullOrWhiteSpace(value) ||
            value.StartsWith("[未获取到", StringComparison.Ordinal) ||
            value.StartsWith("[NotAvailable", StringComparison.OrdinalIgnoreCase) ||
            value.StartsWith("<REDACTED_", StringComparison.Ordinal) ||
            value.Equals("N/A", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("-", StringComparison.Ordinal);

        if (policy.RedactHostname && !string.IsNullOrWhiteSpace(snapshot.ComputerName))
        {
            var hostRe = new Regex(Regex.Escape(snapshot.ComputerName), RegexOptions.IgnoreCase, RegexTimeout);
            CountAndReplace(ref text, hostRe, "<REDACTED_HOST>", "Hostname");
        }

        // Proxy URL credentials (user:pass@host) and proxy secret KV / Bearer tokens are always redacted when privacy redaction is active.
        if (policy.RedactUsernameAndPaths || policy.RedactHostname || policy.RedactIpv4Addresses)
        {
            int c = 0;
            text = ProxyCredRe.Replace(text, m => { c++; return $"{m.Groups[1].Value}<REDACTED_CRED>@"; });
            text = ProxySecretKvRe.Replace(text, m =>
            {
                var v = m.Groups[2].Value.Trim();
                if (IsRedactionPlaceholderOrNa(v))
                    return m.Value;
                c++;
                return $"{m.Groups[1].Value}<REDACTED_CRED>";
            });
            counts["ProxyCredential"] = c;
        }

        if (policy.RedactUsernameAndPaths)
        {
            if (!string.IsNullOrWhiteSpace(snapshot.PortableRoot))
            {
                var rootRe = new Regex(Regex.Escape(snapshot.PortableRoot.TrimEnd('\\', '/')), RegexOptions.IgnoreCase, RegexTimeout);
                CountAndReplace(ref text, rootRe, "<REDACTED_LOCAL_PATH>", "PortableRoot");
            }

            CountAndReplace(ref text, WinAbsPathRe, "<REDACTED_LOCAL_PATH>", "LocalPath");
            int uncCount = 0;
            text = UncPathRe.Replace(text, m =>
            {
                uncCount++;
                var val = m.Value;
                var trailLen = val.Length - val.TrimEnd().Length;
                return "<REDACTED_UNC_PATH>" + (trailLen > 0 ? val[^trailLen..] : string.Empty);
            });
            counts["UncPath"] = uncCount;

            int userKvCount = 0;
            text = UserKvRe.Replace(text, m =>
            {
                var v = m.Groups[2].Value.Trim();
                if (IsRedactionPlaceholderOrNa(v) || GenericSystemAccounts.Contains(v))
                    return m.Value;
                userKvCount++;
                return $"{m.Groups[1].Value}<REDACTED_USER>";
            });
            counts["UserField"] = userKvCount;

            var envUser = Environment.UserName;
            if (!string.IsNullOrWhiteSpace(envUser) &&
                envUser.Length >= 2 &&
                !GenericSystemAccounts.Contains(envUser) &&
                !CommonDiagnosticStopwords.Contains(envUser))
            {
                var userRe = new Regex($@"(?<![A-Za-z0-9_]){Regex.Escape(envUser)}(?![A-Za-z0-9_])", RegexOptions.IgnoreCase, RegexTimeout);
                CountAndReplace(ref text, userRe, "<REDACTED_USER>", "StandaloneUserName");
            }
        }

        if (policy.RedactPnpUniqueInstances)
        {
            int c = 0;
            text = PnpInstRe.Replace(text, m => { c++; return $"{m.Groups[1].Value}<REDACTED_INSTANCE>"; });
            text = PnpHashInstRe.Replace(text, m => { c++; return $"{m.Groups[1].Value}<REDACTED_INSTANCE>"; });
            counts["PnpInstance"] = c;
        }

        if (policy.RedactSerialNumbers)
        {
            int c = 0;
            text = SerialKvRe.Replace(text, m =>
            {
                var v = m.Groups[2].Value.Trim();
                if (IsRedactionPlaceholderOrNa(v) ||
                    v.Equals("Unknown", StringComparison.OrdinalIgnoreCase) ||
                    v.Equals("None", StringComparison.OrdinalIgnoreCase) ||
                    v.Equals("Default string", StringComparison.OrdinalIgnoreCase) ||
                    v.Equals("To be filled by O.E.M.", StringComparison.OrdinalIgnoreCase) ||
                    v.Equals("00000000", StringComparison.Ordinal))
                    return m.Value;
                c++;
                return $"{m.Groups[1].Value}<REDACTED_SERIAL>";
            });
            counts["SerialNumber"] = c;
        }

        if (policy.RedactMacAddresses)
            CountAndReplace(ref text, MacRe, "<REDACTED_MAC>", "MacAddress");

        if (policy.RedactMacAddresses || policy.RedactHostname)
        {
            int c = 0;
            text = SsidKvRe.Replace(text, m =>
            {
                var v = m.Groups[2].Value.Trim();
                if (IsRedactionPlaceholderOrNa(v))
                    return m.Value;
                c++;
                return $"{m.Groups[1].Value}<REDACTED_SSID>";
            });
            counts["Ssid"] = c;
        }

        if (policy.RedactIpv4Addresses)
        {
            int ipv4Count = 0;
            var snapshotText = text;
            text = Ipv4Re.Replace(snapshotText, m =>
            {
                var val = m.Value;
                if (val is "127.0.0.1" or "0.0.0.0")
                    return val;
                var prefixStart = Math.Max(0, m.Index - 40);
                var prefix = snapshotText[prefixStart..m.Index];
                if (Ipv4VersionContextRe.IsMatch(prefix))
                    return val;
                ipv4Count++;
                return "<REDACTED_IPV4>";
            });
            counts["Ipv4Address"] = ipv4Count;
        }

        // TASK-0003-AUDIT-R7 硬门禁：即使调用方传入 AllowIpv6AutoRedaction=true，在独立审查通过前仍强制关闭并警告
        const string ipv6GateStatus = "DISABLED (NOT VERIFIED - Pending TASK-0003-AUDIT-R7)";
        const string warningBanner =
            "================================================================================\r\n" +
            "[SHAREABLE COPY NOTICE | 脱敏分享副本声明]\r\n" +
            "Original raw report is preserved untouched separately.\r\n" +
            "IPv6 Auto-Redaction: DISABLED (NOT VERIFIED - Pending TASK-0003-AUDIT-R7).\r\n" +
            "WARNING / 警告: This copy may still contain unredacted IPv6 addresses. Please review manually before sharing.\r\n" +
            "================================================================================\r\n";

        var finalText = warningBanner + text;
        var bodyBytes = Encoding.UTF8.GetBytes(finalText);
        var bom = Utf8WithBom.GetPreamble();
        var outBytes = new byte[bom.Length + bodyBytes.Length];
        Buffer.BlockCopy(bom, 0, outBytes, 0, bom.Length);
        Buffer.BlockCopy(bodyBytes, 0, outBytes, bom.Length, bodyBytes.Length);

        return new ReportRedactionResult
        {
            RedactedUtf8BomCrlfBytes = outBytes,
            Ipv6AutoRedactionEnabled = false,
            Ipv6GateStatus = ipv6GateStatus,
            WarningBanner = warningBanner,
            RedactedCounts = counts.ToImmutableDictionary()
        };
    }
}
