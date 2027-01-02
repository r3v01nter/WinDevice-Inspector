using System.Collections.Immutable;
using System.Text;
using System.Text.RegularExpressions;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Core.Security;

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
    private static readonly Regex ProxyCredRe = new(@"(\b[a-z][a-z0-9+.-]*://)([^\s:/|]*:[^\s/|]+@|[A-Za-z0-9._%+-]+@(?=[^/\s|]+\.))", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex BareUserInfoRe = new(@"(?<![A-Za-z0-9._%+-:/])([A-Za-z0-9._%+-]{1,64}:[^@\s/|]{1,128}@)(?=[A-Za-z0-9.-]+(?::\d+)?(?:[/?#\s|]|$))", RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex CookieLineRe = new(@"([""']?\b(?:Set-)?Cookie[""']?\s*[:=：]\s*)([^\r\n|]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex DigestRespRe = new(@"(\bDigest\b[^\r\n|]*?\bresponse\s*=\s*)(""[^""]*""|[^\s|,;]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex ProxySecretKvRe = new(@"([""']?(?:(?:[A-Za-z0-9]+[-_ .]){1,3}|[A-Za-z0-9]*(?<=[a-z0-9])(?=[A-Z])|(?<![A-Za-z0-9]))(?:[Pp]assword|[Pp]asswd|[Pp]wd|[Pp]assphrase|[Pp]asscode|[Bb]earer|[Tt]oken|[Ss]ecret|[Cc]redential|[Cc]red|[Cc]ookie|[Ss]ession|[Pp]rivate|[Pp]in|[Oo]tp|[Tt]otp|[Jj]wt|[Aa]uth|[Aa]pi[-_ .]?[Kk]ey|[Aa]pikey|[Aa]ccess[-_ .]?[Kk]ey|[Ss]ecret[-_ .]?[Kk]ey|[Pp]rivate[-_ .]?[Kk]ey|[Aa]uth[-_ .]?[Kk]ey|[Cc]lient[-_ .]?[Ss]ecret|密码|口令|令牌|密钥|代理密码|访问令牌|会话密钥|授权码)s?(?:[-_ .][A-Za-z0-9]+|[A-Z][a-z0-9]*){0,3}[""']?\s*[:=：]\s*|[""']?\bAuthorization[""']?\s*[:=：]\s*(?:[""']?(?:Basic|Bearer|Digest|Token)\s+)?|\b(?:Bearer|Token)(?:\s+|=))(""(?:[^""\\]|\\.)*""|'(?:[^'\\]|\\.)*'|(?:(?!\s+[""']?[A-Za-z_][A-Za-z0-9_ -]*[""']?\s*[:=：])[^\r\n|])+)", RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex ProxySecretKvCiFullRe = new(@"([""']?(?:(?:[A-Za-z0-9]+[-_ .]){1,3}|(?<![A-Za-z0-9]))(?:password|passwd|pwd|passphrase|passcode|bearer|token|secret|credential|cred|cookie|session|private|pin|otp|totp|jwt|auth|api[-_ .]?key|apikey|access[-_ .]?key|secret[-_ .]?key|private[-_ .]?key|auth[-_ .]?key|client[-_ .]?secret)s?(?:[-_ .][A-Za-z0-9]+){0,3}[""']?\s*[:=：]\s*|[""']?\bAuthorization[""']?\s*[:=：]\s*(?:[""']?(?:Basic|Bearer|Digest|Token)\s+)?)(""(?:[^""\\]|\\.)*""|'(?:[^'\\]|\\.)*'|(?:(?!\s+[""']?[A-Za-z_][A-Za-z0-9_ -]*[""']?\s*[:=：])[^\r\n|])+)", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex PemPrivateKeyRe = new(@"-----BEGIN (?:[A-Z0-9 ]*PRIVATE KEY|PGP PRIVATE KEY BLOCK)-----(?:[\s\S]*?-----END (?:[A-Z0-9 ]*PRIVATE KEY|PGP PRIVATE KEY BLOCK)-----|(?:[ \t]*\r?\n(?!\[\d{2}\]\s|={20,})[^\r\n]*)*)", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex CliSecretFlagRe = new(@"((?:--password|--passwd|--passphrase|--passcode|--token|--api[-_]?key|--secret|--client[-_]?secret|--access[-_]?token|--refresh[-_ ]?token|--id[-_]?token|--auth[-_]?token|--csrf[-_]?token|-password|/password)(?:\s+|[:=：]))(""[^""]*""|'[^']*'|[^\s|]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex UrlQuerySecretRe = new(@"([#?&](?:token|access[-_]?token|refresh[-_]?token|id[-_]?token|client[-_]?secret|api[-_]?key|apikey|key|sig|signature|password|passwd|pwd|passphrase|passcode|credentials?|creds|session(?:[-_]?id)?|code|secret|auth|authorization)=)([^&#\s|""'<>]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex SsidKvRe = new(@"([""']?\b(?:WLAN\s+|Wi-?Fi\s+)?SSID[""']?\s*[:=：]\s*)(""(?:[^""\\]|\\.)*""|'(?:[^'\\]|\\.)*'|(?:(?!\s+[A-Za-z_][A-Za-z0-9_/-]*\s*[:=：])[^\r\n|])+)", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex PnpInstRe = new(@"\b((?:PCI|USB|HID|HDAUDIO|ACPI|MONITOR|SCSI|IDE|STORAGE|SWD|BTH|BTHENUM|BTHLE|BTHLEDEVICE|DISPLAY|USBSTOR|WPDBUSENUMROOT|UMB|VMBUS|MMDEVAPI|WPD|PRINTENUM|AVCTP|BTHHFENUM|ROOT)\\[^\\\r\n|\s]+\\)([^\r\n|\s;,]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex PnpHashInstRe = new(@"(\\\\\?\\(?:SWD|USB|HID|HDAUDIO|PCI|BTH|BTHENUM|BTHLE|DISPLAY|STORAGE|MONITOR|ROOT)#[^#\r\n|\s]+#)([^\r\n|\s;,]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex PnpFallbackKvRe = new(@"((?:InstanceId|DeviceInstanceId|Parent|PnP)\s*[:=：]\s*[A-Za-z0-9_.-]+\\[^\\\r\n|\s;,]+\\)([^\r\n|\s;,]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex PnpFallbackEnumRe = new(@"(?<![A-Za-z0-9_\\])((?:(?!(?:HKLM|HKCU|HKCR|HKU|HKCC|SOFTWARE|SYSTEM|Windows|Microsoft|Program|Users|DEVICE|GLOBAL|LOCAL|http|https)\\)[A-Z][A-Z0-9_]{1,19})\\[^\\\r\n|\s;,]+\\)([^\r\n|\s;,]+)", RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex SidRe = new(@"\bS-1-(?:\d+-){1,14}\d+\b", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex GuidRe = new(@"(?<![0-9A-Fa-f-])[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}(?![0-9A-Fa-f-])", RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex HyphenlessGuidRe = new(@"(?<![0-9A-Fa-f])(\{[0-9A-Fa-f]{32}\}|(?<=[""']?(?:guid|uuid|object[-_]?id|container[-_]?id|coid|volume[-_]?id|disk[-_]?id|machine[-_]?guid|device[-_]?guid)[""']?\s*[:=：]\s*[""']?)\{?[0-9A-Fa-f]{32}\}?)(?![0-9A-Fa-f])", RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex Ipv6CandidateRe = new(@"(?<![0-9A-Za-z_:])(?:(?:[0-9A-Fa-f]{1,4}:){7}[0-9A-Fa-f]{1,4}|(?:[0-9A-Fa-f]{1,4}:){1,7}:|(?:[0-9A-Fa-f]{1,4}:){1,6}:[0-9A-Fa-f]{1,4}|(?:[0-9A-Fa-f]{1,4}:){1,5}(?::[0-9A-Fa-f]{1,4}){1,2}|(?:[0-9A-Fa-f]{1,4}:){1,4}(?::[0-9A-Fa-f]{1,4}){1,3}|(?:[0-9A-Fa-f]{1,4}:){1,3}(?::[0-9A-Fa-f]{1,4}){1,4}|(?:[0-9A-Fa-f]{1,4}:){1,2}(?::[0-9A-Fa-f]{1,4}){1,5}|[0-9A-Fa-f]{1,4}:(?::[0-9A-Fa-f]{1,4}){1,6}|:(?::[0-9A-Fa-f]{1,4}){1,7}|fe80:(?::[0-9A-Fa-f]{0,4}){0,4}%[0-9a-zA-Z]+)(?![0-9A-Za-z_:])", RegexOptions.Compiled, RegexTimeout);

    private static readonly HashSet<string> WellKnownGptTypeGuids = new(StringComparer.OrdinalIgnoreCase)
    {
        "c12a7328-f81f-11d2-ba4b-00a0c93ec93b", // EFI System Partition
        "e3c9e316-0b5c-4db8-817d-f92df00215ae", // Microsoft Reserved (MSR)
        "de94bba4-06d1-4d40-a16a-bfd50179d6ac", // Windows Recovery Environment
        "ebd0a0a2-b9e5-4433-87c0-68b6b72699c7"  // Basic Data Partition
    };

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

    private static int CountUniqueOverlappingSpans(string input, IEnumerable<(Regex Re, int GroupIndex, Func<Match, bool> Predicate)> rules)
    {
        var spans = new List<(int Start, int End)>();
        foreach (var (re, groupIndex, predicate) in rules)
        {
            foreach (Match m in re.Matches(input))
            {
                if (!predicate(m)) continue;
                var grp = m.Groups[groupIndex];
                if (!grp.Success || grp.Length == 0) continue;
                spans.Add((grp.Index, grp.Index + grp.Length));
            }
        }
        if (spans.Count <= 1) return spans.Count;
        spans.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : a.End.CompareTo(b.End));
        int merged = 1;
        int curEnd = spans[0].End;
        for (int i = 1; i < spans.Count; i++)
        {
            if (spans[i].Start < curEnd)
                curEnd = Math.Max(curEnd, spans[i].End);
            else
            {
                merged++;
                curEnd = spans[i].End;
            }
        }
        return merged;
    }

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
        text = ReportEvidenceEnvelope.StripEnvelope(text, out var existingEnvelope);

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

        // Strip the raw report's single leading "do not share directly" line when generating an exported copy
        // so the copy carries exactly one unambiguous top notice banner.
        if (text.StartsWith("隐私提醒", StringComparison.Ordinal) || text.StartsWith("Privacy Warning", StringComparison.Ordinal))
        {
            int nl = text.IndexOf("\r\n", StringComparison.Ordinal);
            if (nl >= 0) text = text[(nl + 2)..];
        }

        // B7: Best-effort scrubbing of known credential/token/cookie/proxy/URL/PEM/SSID patterns
        // regardless of the 6 privacy toggles.
        {
            int c = 0;
            text = PemPrivateKeyRe.Replace(text, _ => { c++; return "<REDACTED_PRIVATE_KEY>"; });
            text = ProxyCredRe.Replace(text, m => { c++; return $"{m.Groups[1].Value}<REDACTED_CRED>@"; });
            text = BareUserInfoRe.Replace(text, m =>
            {
                if (m.Groups[1].Value.StartsWith("<REDACTED_", StringComparison.Ordinal)) return m.Value;
                c++;
                return "<REDACTED_CRED>@";
            });
            text = DigestRespRe.Replace(text, m =>
            {
                var v = m.Groups[2].Value.Trim('"', '\'');
                if (IsRedactionPlaceholderOrNa(v)) return m.Value;
                c++;
                return m.Groups[2].Value.StartsWith('"') ? $"{m.Groups[1].Value}\"<REDACTED_CRED>\"" : $"{m.Groups[1].Value}<REDACTED_CRED>";
            });
            text = CookieLineRe.Replace(text, m =>
            {
                var v = m.Groups[2].Value.Trim();
                if (IsRedactionPlaceholderOrNa(v)) return m.Value;
                c++;
                return $"{m.Groups[1].Value}<REDACTED_CRED>";
            });
            static bool IsSafeDiagnosticKeyOrBool(string keyRaw, string valUnquoted)
            {
                var k = keyRaw.Trim().TrimEnd(':', '=', '：', ' ', '"', '\'').TrimStart('"', '\'');
                var lastTok = k.Split([' ', '\t', '-', '_', '.'], StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? k;
                if (lastTok.Equals("FirewallPrivateEnabled", StringComparison.OrdinalIgnoreCase) ||
                    lastTok.Equals("SystemProxyBypass", StringComparison.OrdinalIgnoreCase) ||
                    lastTok.Equals("WinHttpProxyBypass", StringComparison.OrdinalIgnoreCase))
                    return true;
                if (lastTok.Equals("Private", StringComparison.OrdinalIgnoreCase) &&
                    (valUnquoted.Equals("True", StringComparison.OrdinalIgnoreCase) ||
                     valUnquoted.Equals("False", StringComparison.OrdinalIgnoreCase) ||
                     valUnquoted.Equals("Yes", StringComparison.OrdinalIgnoreCase) ||
                     valUnquoted.Equals("No", StringComparison.OrdinalIgnoreCase) ||
                     valUnquoted.Equals("On", StringComparison.OrdinalIgnoreCase) ||
                     valUnquoted.Equals("Off", StringComparison.OrdinalIgnoreCase) ||
                     valUnquoted.Equals("Enabled", StringComparison.OrdinalIgnoreCase) ||
                     valUnquoted.Equals("Disabled", StringComparison.OrdinalIgnoreCase) ||
                     valUnquoted.StartsWith("是", StringComparison.Ordinal) ||
                     valUnquoted.StartsWith("否", StringComparison.Ordinal) ||
                     valUnquoted.StartsWith("已启用", StringComparison.Ordinal) ||
                     valUnquoted.StartsWith("已禁用", StringComparison.Ordinal)))
                    return true;
                return false;
            }

            text = ProxySecretKvRe.Replace(text, m =>
            {
                var rawVal = m.Groups[2].Value;
                var trimmed = rawVal.Trim();
                var unquoted = trimmed.Length >= 2 &&
                               ((trimmed[0] == '"' && trimmed[^1] == '"') || (trimmed[0] == '\'' && trimmed[^1] == '\''))
                    ? trimmed[1..^1]
                    : trimmed;
                if (IsRedactionPlaceholderOrNa(unquoted) || IsSafeDiagnosticKeyOrBool(m.Groups[1].Value, unquoted))
                    return m.Value;
                c++;
                if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[^1] == '"')
                    return $"{m.Groups[1].Value}\"<REDACTED_CRED>\"";
                if (trimmed.Length >= 2 && trimmed[0] == '\'' && trimmed[^1] == '\'')
                    return $"{m.Groups[1].Value}'<REDACTED_CRED>'";
                var trailLen = rawVal.Length - rawVal.TrimEnd().Length;
                return $"{m.Groups[1].Value}<REDACTED_CRED>{(trailLen > 0 ? rawVal[^trailLen..] : string.Empty)}";
            });
            text = ProxySecretKvCiFullRe.Replace(text, m =>
            {
                var rawVal = m.Groups[2].Value;
                var trimmed = rawVal.Trim();
                var unquoted = trimmed.Length >= 2 &&
                               ((trimmed[0] == '"' && trimmed[^1] == '"') || (trimmed[0] == '\'' && trimmed[^1] == '\''))
                    ? trimmed[1..^1]
                    : trimmed;
                if (IsRedactionPlaceholderOrNa(unquoted) || IsSafeDiagnosticKeyOrBool(m.Groups[1].Value, unquoted))
                    return m.Value;
                c++;
                if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[^1] == '"')
                    return $"{m.Groups[1].Value}\"<REDACTED_CRED>\"";
                if (trimmed.Length >= 2 && trimmed[0] == '\'' && trimmed[^1] == '\'')
                    return $"{m.Groups[1].Value}'<REDACTED_CRED>'";
                var trailLen = rawVal.Length - rawVal.TrimEnd().Length;
                return $"{m.Groups[1].Value}<REDACTED_CRED>{(trailLen > 0 ? rawVal[^trailLen..] : string.Empty)}";
            });
            text = CliSecretFlagRe.Replace(text, m =>
            {
                var v = m.Groups[2].Value.Trim('"', '\'');
                if (IsRedactionPlaceholderOrNa(v))
                    return m.Value;
                c++;
                return $"{m.Groups[1].Value}<REDACTED_CRED>";
            });
            text = UrlQuerySecretRe.Replace(text, m =>
            {
                var v = m.Groups[2].Value.Trim();
                if (IsRedactionPlaceholderOrNa(v))
                    return m.Value;
                c++;
                return $"{m.Groups[1].Value}<REDACTED_CRED>";
            });
            counts["ProxyCredential"] = c;
        }

        {
            int ssidCount = 0;
            text = SsidKvRe.Replace(text, m =>
            {
                var rawVal = m.Groups[2].Value;
                if (IsRedactionPlaceholderOrNa(rawVal.Trim()))
                    return m.Value;
                ssidCount++;
                var trailLen = rawVal.Length - rawVal.TrimEnd().Length;
                return $"{m.Groups[1].Value}<REDACTED_SSID>{(trailLen > 0 ? rawVal[^trailLen..] : string.Empty)}";
            });
            counts["Ssid"] = ssidCount;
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
            text = PnpInstRe.Replace(text, m =>
            {
                if (m.Groups[2].Value.StartsWith("<REDACTED_", StringComparison.Ordinal)) return m.Value;
                c++;
                return $"{m.Groups[1].Value}<REDACTED_INSTANCE>";
            });
            text = PnpHashInstRe.Replace(text, m =>
            {
                if (m.Groups[2].Value.StartsWith("<REDACTED_", StringComparison.Ordinal)) return m.Value;
                c++;
                return $"{m.Groups[1].Value}<REDACTED_INSTANCE>";
            });
            text = PnpFallbackKvRe.Replace(text, m =>
            {
                if (m.Groups[2].Value.StartsWith("<REDACTED_", StringComparison.Ordinal)) return m.Value;
                c++;
                return $"{m.Groups[1].Value}<REDACTED_INSTANCE>";
            });
            text = PnpFallbackEnumRe.Replace(text, m =>
            {
                if (m.Groups[2].Value.StartsWith("<REDACTED_", StringComparison.Ordinal)) return m.Value;
                c++;
                return $"{m.Groups[1].Value}<REDACTED_INSTANCE>";
            });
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

        if (policy.RedactUsernameAndPaths || policy.RedactPnpUniqueInstances)
        {
            CountAndReplace(ref text, SidRe, "<REDACTED_SID>", "Sid");
        }

        if (policy.RedactPnpUniqueInstances || policy.RedactSerialNumbers)
        {
            int guidCount = 0;
            text = GuidRe.Replace(text, m =>
            {
                if (WellKnownGptTypeGuids.Contains(m.Value))
                    return m.Value;
                guidCount++;
                return "<REDACTED_GUID>";
            });
            text = HyphenlessGuidRe.Replace(text, m =>
            {
                var val = m.Groups[1].Value;
                guidCount++;
                return val.StartsWith('{') && val.EndsWith('}')
                    ? "{<REDACTED_GUID>}"
                    : "<REDACTED_GUID>";
            });
            counts["Guid"] = guidCount;
        }

        if (policy.RedactMacAddresses)
            CountAndReplace(ref text, MacRe, "<REDACTED_MAC>", "MacAddress");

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

        // B9: Honest, deduplicated residual scan across output body (excluding banner) using the SAME matchers as redaction.
        int residualIpv6 = CountUniqueOverlappingSpans(text,
        [
            (Ipv6CandidateRe, 0, static m => m.Value is not "::" and not "::1")
        ]);
        int residualGuid = CountUniqueOverlappingSpans(text,
        [
            (GuidRe, 0, static m => !WellKnownGptTypeGuids.Contains(m.Value)),
            (HyphenlessGuidRe, 1, static _ => true)
        ]);
        int residualSid = CountUniqueOverlappingSpans(text,
        [
            (SidRe, 0, static _ => true)
        ]);
        int residualPnp = CountUniqueOverlappingSpans(text,
        [
            (PnpInstRe, 2, static m => !m.Groups[2].Value.StartsWith("<REDACTED_", StringComparison.Ordinal)),
            (PnpHashInstRe, 2, static m => !m.Groups[2].Value.StartsWith("<REDACTED_", StringComparison.Ordinal)),
            (PnpFallbackKvRe, 2, static m => !m.Groups[2].Value.StartsWith("<REDACTED_", StringComparison.Ordinal)),
            (PnpFallbackEnumRe, 2, static m => !m.Groups[2].Value.StartsWith("<REDACTED_", StringComparison.Ordinal))
        ]);

        var disabledToggles = new List<string>();
        if (!policy.RedactHostname) disabledToggles.Add("Hostname");
        if (!policy.RedactUsernameAndPaths) disabledToggles.Add("UsernameAndPaths");
        if (!policy.RedactSerialNumbers) disabledToggles.Add("SerialNumbers");
        if (!policy.RedactMacAddresses) disabledToggles.Add("MacAddresses");
        if (!policy.RedactIpv4Addresses) disabledToggles.Add("Ipv4Addresses");
        if (!policy.RedactPnpUniqueInstances) disabledToggles.Add("PnpUniqueInstances");
        bool isUnredactedMode = disabledToggles.Count == 6;

        // TASK-0003-AUDIT-R7 硬门禁：即使调用方传入 AllowIpv6AutoRedaction=true，在独立审查通过前仍强制关闭并警告
        const string ipv6GateStatus = "DISABLED (NOT VERIFIED - Pending TASK-0003-AUDIT-R7)";
        var bannerTitle = isUnredactedMode
            ? "[UNREDACTED COPY NOTICE | 未脱敏副本声明]"
            : (disabledToggles.Count > 0
                ? $"[PARTIALLY REDACTED COPY NOTICE | 部分脱敏副本声明 ({disabledToggles.Count}/6 disabled)]"
                : "[SHAREABLE COPY NOTICE | 脱敏分享副本声明]");
        var disabledSummary = disabledToggles.Count == 0
            ? "Disabled Privacy Toggles: None (all 6 enabled; known credential/SSID patterns scrubbed best-effort)."
            : $"Disabled Privacy Toggles: {string.Join(", ", disabledToggles)} (known credential/SSID patterns still scrubbed best-effort).";
        bool wasModified = existingEnvelope.Status == EnvelopeVerificationStatus.Modified;
        var resealLine = existingEnvelope.Status switch
        {
            EnvelopeVerificationStatus.Modified => "Reseal Warning: Original raw report envelope failed integrity check (MODIFIED before redaction)!\r\n",
            EnvelopeVerificationStatus.NoEnvelope => "SourceEnvelope: MISSING (integrity cannot be verified; original report had no [EVIDENCE_ENVELOPE_v1] seal).\r\n",
            _ => string.Empty
        };
        var warningBanner =
            "================================================================================\r\n" +
            $"{bannerTitle}\r\n" +
            "Original raw report is preserved untouched separately.\r\n" +
            $"{disabledSummary}\r\n" +
            resealLine +
            "IPv6 Auto-Redaction: DISABLED (NOT VERIFIED - Pending TASK-0003-AUDIT-R7).\r\n" +
            $"Residual Scan Summary (known patterns only): IPv6={residualIpv6} | GUID={residualGuid} | SID={residualSid} | PnPInstance={residualPnp}\r\n" +
            "Scope Note: Unlabelled bare 32-hex IDs, custom enumerators, and unknown secret formats are NOT guaranteed covered.\r\n" +
            "WARNING / 警告: Review manually before sharing externally.\r\n" +
            "================================================================================\r\n";

        var finalText = warningBanner + text;
        if (existingEnvelope.Status != EnvelopeVerificationStatus.NoEnvelope)
        {
            var meta = new ReportEnvelopeMetadata(
                ExeSha256: existingEnvelope.ExeSha256 ?? "Unavailable",
                SoftwareVersion: existingEnvelope.SoftwareVersion ?? snapshot.SoftwareVersion,
                BuildCommit: existingEnvelope.BuildCommit ?? "Unknown",
                MachineFingerprint: existingEnvelope.MachineFingerprint ?? ReportEvidenceEnvelope.ComputeMachineFingerprint(snapshot),
                ClockCredibility: existingEnvelope.ClockCredibility ?? "LocalSystemClock_Unverified",
                ClockNotes: existingEnvelope.ClockNotes,
                ResealedFromModified: wasModified || existingEnvelope.ResealedFromModified);
            finalText = ReportEvidenceEnvelope.AppendEnvelope(finalText, meta);
        }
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

    private static readonly HashSet<string> JsonPreserveKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "schemaVersion", "scanId", "scanMode", "tierName", "softwareVersion", "buildCommit",
        "exeSha256", "machineFingerprint", "clockCredibility", "moduleId", "status",
        "notRunReason", "executionState", "dataSource", "privilege", "errorCode", "exceptionType",
        "firewallPrivateEnabled", "systemProxyBypass", "winHttpProxyBypass",
        "payloadSha256", "integrityNote", "evidenceEnvelope",
        "redactionNotice", "redactionTier", "isRedactedHeader", "ipv6AutoRedactionEnabled"
    };

    private static readonly HashSet<string> JsonSerialKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "serialNumber", "baseboardSerialNumber", "biosSerialNumber", "edidSerialNumber", "serial"
    };

    private static readonly HashSet<string> JsonSsidKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "wlanSsid", "ssid"
    };

    private static readonly HashSet<string> SensitiveJsonKeyTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "passwd", "pwd", "passphrase", "passcode",
        "authorization", "auth", "bearer",
        "token", "apikey", "secret",
        "credential", "cred", "creds",
        "cookie", "session", "private",
        "pin", "otp", "totp", "jwt"
    };

    private static readonly Regex SensitiveJsonCompoundRe = new(
        @"(?:api[-_ .]?key|access[-_ .]?key|secret[-_ .]?key|private[-_ .]?key|auth[-_ .]?key|client[-_ .]?secret|密码|口令|令牌|密钥|授权码)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, RegexTimeout);

    private static readonly Regex CamelBoundaryRe = new(@"([a-z0-9])([A-Z])", RegexOptions.Compiled, RegexTimeout);
    private static readonly Regex KeyTokenSplitRe = new(@"[-_ .]+", RegexOptions.Compiled, RegexTimeout);

    private static bool IsSensitiveJsonKey(string? keyName)
    {
        if (string.IsNullOrWhiteSpace(keyName) || JsonPreserveKeys.Contains(keyName))
            return false;
        if (SensitiveJsonCompoundRe.IsMatch(keyName))
            return true;
        var spaced = CamelBoundaryRe.Replace(keyName, "$1 $2");
        foreach (var rawTok in KeyTokenSplitRe.Split(spaced))
        {
            if (rawTok.Length == 0) continue;
            var t = rawTok.ToLowerInvariant();
            if (SensitiveJsonKeyTokens.Contains(t))
                return true;
            if (t.EndsWith('s') && t.Length > 3 && SensitiveJsonKeyTokens.Contains(t[..^1]))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Redacts sensitive string values, numeric/scalar values under sensitive keys, and sensitive key names
    /// inside a wdi-json-v1 document while keeping valid JSON and preserving metadata. IPv6 auto-redaction remains OFF.
    /// </summary>
    public byte[] CreateRedactedJsonCopy(byte[] rawUtf8JsonBytes, DiagnosticScanSnapshot snapshot, RedactionPolicy policy)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(rawUtf8JsonBytes) as System.Text.Json.Nodes.JsonObject
            ?? throw new InvalidDataException("Invalid JSON payload for redaction.");

        string RedactKeyName(string rawKey)
        {
            if (JsonPreserveKeys.Contains(rawKey)) return rawKey;
            var red = RedactSingleStringValue(rawKey, snapshot, policy);
            if (!string.Equals(red, rawKey, StringComparison.Ordinal))
                return red;
            // Also scrub path-like JSON property keys even when path redaction toggle is off? No, respect policy!
            return rawKey;
        }

        void Walk(System.Text.Json.Nodes.JsonNode? cur, string? keyName)
        {
            if (cur is System.Text.Json.Nodes.JsonObject obj)
            {
                var keys = obj.Select(static kv => kv.Key).ToList();
                var renames = new List<(string OldKey, string NewKey)>();
                foreach (var k in keys)
                {
                    if (IsSensitiveJsonKey(k))
                    {
                        obj[k] = "<REDACTED_CRED>";
                    }
                    else if (policy.RedactSerialNumbers && JsonSerialKeys.Contains(k) && obj[k] is not null)
                    {
                        obj[k] = "<REDACTED_SERIAL>";
                    }
                    else if (JsonSsidKeys.Contains(k) && obj[k] is not null)
                    {
                        obj[k] = "<REDACTED_SSID>";
                    }
                    else
                    {
                        Walk(obj[k], k);
                    }
                    var rk = RedactKeyName(k);
                    if (!string.Equals(rk, k, StringComparison.Ordinal))
                        renames.Add((k, rk));
                }
                foreach (var (oldKey, newKey) in renames)
                {
                    var val = obj[oldKey];
                    obj.Remove(oldKey);
                    var finalKey = newKey;
                    int suffix = 1;
                    while (obj.ContainsKey(finalKey))
                        finalKey = $"{newKey}_{suffix++}";
                    obj[finalKey] = val;
                }
            }
            else if (cur is System.Text.Json.Nodes.JsonArray arr)
            {
                for (int i = 0; i < arr.Count; i++)
                {
                    if (arr[i] is System.Text.Json.Nodes.JsonValue val)
                    {
                        if (IsSensitiveJsonKey(keyName))
                            arr[i] = "<REDACTED_CRED>";
                        else if (policy.RedactSerialNumbers && keyName is not null && JsonSerialKeys.Contains(keyName))
                            arr[i] = "<REDACTED_SERIAL>";
                        else if (keyName is not null && JsonSsidKeys.Contains(keyName))
                            arr[i] = "<REDACTED_SSID>";
                        else if (val.TryGetValue<string>(out var sv) && !string.IsNullOrEmpty(sv))
                            arr[i] = RedactSingleStringValue(sv, snapshot, policy);
                    }
                    else
                    {
                        Walk(arr[i], keyName);
                    }
                }
            }
            else if (cur is System.Text.Json.Nodes.JsonValue jv &&
                     cur.Parent is System.Text.Json.Nodes.JsonObject parentObj &&
                     keyName is not null &&
                     !JsonPreserveKeys.Contains(keyName))
            {
                if (IsSensitiveJsonKey(keyName))
                    parentObj[keyName] = "<REDACTED_CRED>";
                else if (policy.RedactSerialNumbers && JsonSerialKeys.Contains(keyName))
                    parentObj[keyName] = "<REDACTED_SERIAL>";
                else if (JsonSsidKeys.Contains(keyName))
                    parentObj[keyName] = "<REDACTED_SSID>";
                else if (jv.TryGetValue<string>(out var strVal) && !string.IsNullOrEmpty(strVal))
                    parentObj[keyName] = RedactSingleStringValue(strVal, snapshot, policy);
            }
        }

        Walk(node, null);
        int disabledCount = 0;
        if (!policy.RedactHostname) disabledCount++;
        if (!policy.RedactUsernameAndPaths) disabledCount++;
        if (!policy.RedactSerialNumbers) disabledCount++;
        if (!policy.RedactMacAddresses) disabledCount++;
        if (!policy.RedactIpv4Addresses) disabledCount++;
        if (!policy.RedactPnpUniqueInstances) disabledCount++;
        // Honest header flag: true ONLY when all 6 privacy redaction toggles are enabled.
        node["isRedactedHeader"] = disabledCount == 0;
        node["redactionTier"] = disabledCount == 6 ? "unredacted" : (disabledCount > 0 ? $"partiallyRedacted({disabledCount}/6_disabled)" : "shareable");
        node["ipv6AutoRedactionEnabled"] = false;
        node["redactionNotice"] = "Known PII/credential/PEM patterns scrubbed best-effort (shared rule set with TXT exporter); IPv6 auto-redaction remains DISABLED (TASK-0003-AUDIT-R7). Review manually before sharing.";
        WinDeviceInspector.Core.Serialization.JsonReportExporter.StampPayloadSha256(node);
        return Encoding.UTF8.GetBytes(node.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }) + "\n");
    }

    private static string RedactSingleStringValue(string text, DiagnosticScanSnapshot snapshot, RedactionPolicy policy)
    {
        var s = text;
        if (policy.RedactHostname && !string.IsNullOrWhiteSpace(snapshot.ComputerName))
            s = Regex.Replace(s, Regex.Escape(snapshot.ComputerName), "<REDACTED_HOST>", RegexOptions.IgnoreCase, RegexTimeout);
        if (policy.RedactUsernameAndPaths)
        {
            s = WinAbsPathRe.Replace(s, "<REDACTED_PATH>");
            s = UncPathRe.Replace(s, "<REDACTED_UNC>");
            s = SidRe.Replace(s, "<REDACTED_SID>");
            if (!string.IsNullOrWhiteSpace(snapshot.PortableRoot))
                s = Regex.Replace(s, Regex.Escape(snapshot.PortableRoot), "<REDACTED_PORTABLE_ROOT>", RegexOptions.IgnoreCase, RegexTimeout);
        }
        if (policy.RedactMacAddresses)
            s = MacRe.Replace(s, "<REDACTED_MAC>");
        if (policy.RedactIpv4Addresses)
            s = Ipv4Re.Replace(s, m => m.Value is "127.0.0.1" or "0.0.0.0" ? m.Value : "<REDACTED_IPV4>");
        if (policy.RedactPnpUniqueInstances)
        {
            s = PnpInstRe.Replace(s, "$1<REDACTED_INSTANCE>");
            s = PnpHashInstRe.Replace(s, "$1<REDACTED_INSTANCE>");
            s = GuidRe.Replace(s, m => WellKnownGptTypeGuids.Contains(m.Value) ? m.Value : "<REDACTED_GUID>");
            s = HyphenlessGuidRe.Replace(s, "<REDACTED_GUID>");
        }
        // Shared mandatory credential/secret/PEM/SSID scrub rules (identical regex suite to TXT exporter)
        s = PemPrivateKeyRe.Replace(s, "<REDACTED_PRIVATE_KEY>");
        s = ProxyCredRe.Replace(s, "$1<REDACTED_CRED>@");
        s = BareUserInfoRe.Replace(s, "<REDACTED_CRED>@");
        s = CookieLineRe.Replace(s, "$1<REDACTED_COOKIE>");
        s = DigestRespRe.Replace(s, "$1<REDACTED_SECRET>");
        s = ProxySecretKvRe.Replace(s, "$1<REDACTED_SECRET>");
        s = ProxySecretKvCiFullRe.Replace(s, "$1<REDACTED_SECRET>");
        s = CliSecretFlagRe.Replace(s, "$1<REDACTED_SECRET>");
        s = UrlQuerySecretRe.Replace(s, "$1<REDACTED_SECRET>");
        s = SsidKvRe.Replace(s, "$1<REDACTED_SSID>");
        return s;
    }
}
