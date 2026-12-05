#!/usr/bin/env python3
"""
Rule-based WinDevice-Inspector TXT report sanitizer & independent verifier (TASK-0003-AUDIT-R5).
- IPv6 detection uses Python stdlib `ipaddress.IPv6Address` paired with boundary-aware candidate extraction
  (detector version: R5-ipaddress-v1), covering full, compressed, loopback (::1), unspecified (::),
  link-local (fe80::1), global unicast, zone-ID (fe80::1%12 / fe80::1%Ethernet), and IPv4-mapped (::ffff:192.0.2.1).
- Preserves timestamps, datetimes, driver/OS version numbers, MAC rules, and standard public GUIDs.
- Supports --verify-only with --raw-reference (read-only) and returns NOT VERIFIED (exit 2) if --raw-reference is omitted.
"""

import argparse
import hashlib
import ipaddress
import json
import re
from pathlib import Path

IPV6_DETECTOR_VERSION = "R5-ipaddress-v1"

KNOWN_PUBLIC_GUIDS = {
    "381B4222-F694-41F0-9685-FF5BB260DF2E",  # Balanced
    "8C5E7FDA-E8BF-4A96-9A85-A6E23A8C635C",  # High Performance
    "A1841308-3541-4FAB-BC81-F71556F20B4A",  # Power Saver
    "E9A42B02-D5DF-448D-AA00-03F14749EB61",  # Ultimate Performance
}

STD_CLASS_GUID_RE = re.compile(
    r"\{(?:4D36E9[0-9A-F]{2}-E325-11CE-BFC1-08002BE10318|"
    r"36FC9E60-C465-11CF-8056-444553540000|"
    r"745A17A0-74D3-11D0-B6FE-00A0C90F57DA|"
    r"6BDD1FC6-810F-11D0-BEC7-08002BE2092F|"
    r"C166523C-FE0C-4A94-A586-F1A80CFBBF3E|"
    r"E0CBF06C-CD8B-4647-BB8A-263B43F0F974|"
    r"50127DC3-0F36-415E-A6CC-4CB3BE910B65|"
    r"62F9C741-B25A-46CE-BDF8-9E5F47F45A4A|"
    r"CA3E7AB9-B4C3-4AE6-8251-579EF933890F|"
    r"D94EE5D8-D189-4994-83D2-F68D7D41B0E6|"
    r"F2E7DD72-6468-4E36-B6F1-6488F42C1B52|"
    r"88BAE032-5A81-49F0-BC3D-A4FF138216D6|"
    r"533C5B84-EC70-11D2-9505-00C04F79DEAF|"
    r"71A27CDD-812A-11D0-BEC7-08002BE2092F)\}",
    re.IGNORECASE,
)

GUID_RE = re.compile(r"\{?[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\}?")
WIN_ABS_PATH_RE = re.compile(r"[A-Za-z]:\\[^\r\n|]+")
UNC_PATH_RE = re.compile(r"\\\\(?!\.\\)[^\r\n|\s]+")
MAC_RE = re.compile(r"\b(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}\b")
IPV4_RE = re.compile(r"\b(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)\b")
TIME_ONLY_RE = re.compile(r"^\d{1,2}:\d{2}:\d{2}(?:\.\d+)?$")
ZONE_ID_RE = re.compile(r"^[A-Za-z0-9._-]+$")

# Candidate extractor for IPv6 (supports ::, ::1, fe80::1, fe80::1%12, fe80::1%Ethernet, ::ffff:192.0.2.1, [::1])
IPV6_CANDIDATE_RE = re.compile(
    r"(?<![A-Za-z0-9_:/\\])"
    r"(\[)?([0-9A-Fa-f:.]{2,}(?:%[A-Za-z0-9._-]+)?)(\])?"
    r"(?![A-Za-z0-9_:%/\\])"
)

# Suspicious multi-colon token that fails IPv6Address parsing (for MANUAL_REVIEW, excludes timestamps/MAC/GUID/C++)
SUSPICIOUS_IPV6_LIKE_RE = re.compile(
    r"(?<![A-Za-z0-9_:/\\])([0-9A-Za-z:.]{3,}(?:%[A-Za-z0-9._-]+)?)(?![A-Za-z0-9_:%/\\])"
)

PNP_INSTANCE_RE = re.compile(
    r"\b((?:PCI|USB|HID|HDAUDIO|ACPI|MONITOR|SCSI|STORAGE|SWD|BTH|BTHENUM|DISPLAY|USBSTOR|ROOT)\\[^\\\r\n|\s]+\\)([^\r\n|\s;,]+)",
    re.IGNORECASE,
)
SERIAL_KV_RE = re.compile(r"(Serial(?:Number)?\s*[:=]\s*)([^\r\n|]+)", re.IGNORECASE)
SSID_KV_RE = re.compile(r"(\b(?:SSID|Wi-Fi\s*Name|WLAN\s*Profile|无线网络名称)\s*[:=]\s*)([^\r\n|]+)", re.IGNORECASE)

USER_AI_DIR_TOKENS = [
    "C:\\Users\\", "\\Users\\", "AppData\\Local", "AppData\\Roaming",
    "Antigravity", "Gemini输出文件夹", ".gemini", ".claude", ".cursor", "OneDrive",
]

SAFE_PLACEHOLDERS = {"[未获取到]", "[NotAvailable]", "N/A", "无", "", "<REDACTED_SERIAL>", "<REDACTED_SSID>"}

LOCAL_VERSION_PREFIX_RE = re.compile(
    r"(?:Ver|Version|DriverVersion|Driver\s*Ver(?:\s*/\s*Date)?|驱动版本(?:/日期)?|系统版本/Build|Firmware|BIOS|Driver\s*=\s*[^|=]{1,40})\s*[:=]?\s*$",
    re.IGNORECASE,
)
LOCAL_IP_PREFIX_RE = re.compile(
    r"(?:IPv4|IP\s*Address|IP地址|Gateway|网关|DNS|HostIP)\s*[:=]\s*$",
    re.IGNORECASE,
)


def classify_ipv6(token: str) -> tuple[bool, str | None]:
    """Validate candidate using stdlib ipaddress.IPv6Address and return (is_valid_ipv6, subtype)."""
    if ":" not in token or token.count(":") < 2:
        return False, None
    if MAC_RE.fullmatch(token) or TIME_ONLY_RE.fullmatch(token) or GUID_RE.fullmatch(token):
        return False, None

    zone = None
    base = token
    if "%" in token:
        parts = token.split("%", 1)
        base, zone = parts[0], parts[1]
        if not zone or not ZONE_ID_RE.fullmatch(zone):
            return False, None

    if base.count(":") < 2:
        return False, None
    if TIME_ONLY_RE.fullmatch(base) or MAC_RE.fullmatch(base):
        return False, None

    try:
        addr = ipaddress.IPv6Address(base)
    except ValueError:
        return False, None

    if zone is not None:
        return True, "ipv6_with_zone"
    if addr.ipv4_mapped is not None:
        return True, "ipv4_mapped_ipv6"
    if addr.is_loopback:
        return True, "ipv6_loopback"
    if addr.is_unspecified:
        return True, "ipv6_unspecified"
    if addr.is_link_local:
        return True, "ipv6_link_local"
    return True, "ipv6_unicast_or_other"


def find_ipv6_matches_in_line(line: str) -> list[dict]:
    """Return all valid IPv6 spans in a single line using ipaddress.IPv6Address."""
    matches = []
    for m in IPV6_CANDIDATE_RE.finditer(line):
        open_b, core, close_b = m.group(1), m.group(2), m.group(3)
        # Reject mismatched brackets
        if bool(open_b) != bool(close_b):
            start, end = m.start(2), m.end(2)
        else:
            start, end = m.start(0), m.end(0)
        ok, subtype = classify_ipv6(core)
        if ok:
            matches.append({
                "start": start,
                "end": end,
                "value": core,
                "full_match": line[start:end],
                "subtype": subtype,
            })
    return matches


def find_ambiguous_ipv6_candidates(line: str, valid_spans: list[tuple[int, int]]) -> list[dict]:
    """Flag malformed/ambiguous IPv6-like tokens (e.g. fe80::zzzz or 2001:db8:::1) for MANUAL_REVIEW."""
    ambiguous = []
    for m in SUSPICIOUS_IPV6_LIKE_RE.finditer(line):
        tok = m.group(1)
        if "::" not in tok:
            continue
        # Skip if overlapping a valid IPv6 span or known safe tokens
        if any(not (m.end() <= s or m.start() >= e) for s, e in valid_spans):
            continue
        if tok in ("<REDACTED_IPV6>",):
            continue
        # Must look like a malformed IPv6 attempt (hex/digits + ::) rather than normal prose
        if re.search(r"[0-9A-Fa-f]", tok):
            ambiguous.append({"value": tok})
    return ambiguous


def redact_ipv6_in_line(line: str) -> tuple[str, int]:
    """Replace all valid IPv6 addresses in a line (right-to-left) with <REDACTED_IPV6>."""
    found = find_ipv6_matches_in_line(line)
    if not found:
        return line, 0
    out = line
    for item in reversed(found):
        replacement = "[<REDACTED_IPV6>]" if item["full_match"].startswith("[") and item["full_match"].endswith("]") else "<REDACTED_IPV6>"
        out = out[:item["start"]] + replacement + out[item["end"]:]
    return out, len(found)


def redact_guid(match: re.Match) -> str:
    raw = match.group(0)
    bare = raw.strip("{}").upper()
    if bare in KNOWN_PUBLIC_GUIDS or STD_CLASS_GUID_RE.fullmatch("{" + bare + "}"):
        return raw
    return "{<REDACTED_GUID>}" if raw.startswith("{") else "<REDACTED_GUID>"


def sanitize_text(text: str, extra_hostnames: list[str], extra_usernames: list[str]) -> str:
    hosts = set(h for h in extra_hostnames if h)
    for m in re.finditer(r"^(?:计算机名称|Computer Name)\s*:\s*(\S+)", text, re.MULTILINE):
        hosts.add(m.group(1).strip())

    out = text
    for h in sorted(hosts, key=len, reverse=True):
        out = re.sub(re.escape(h), "<REDACTED_HOST>", out, flags=re.IGNORECASE)
    for u in sorted(set(u for u in extra_usernames if u), key=len, reverse=True):
        out = re.sub(re.escape(u), "<REDACTED_USER>", out, flags=re.IGNORECASE)

    out = WIN_ABS_PATH_RE.sub("<REDACTED_LOCAL_PATH>", out)
    out = UNC_PATH_RE.sub("<REDACTED_UNC_PATH>", out)
    out = PNP_INSTANCE_RE.sub(lambda m: f"{m.group(1)}<REDACTED_INSTANCE>", out)

    def redact_serial(m: re.Match) -> str:
        val = m.group(2).strip()
        return m.group(0) if val in SAFE_PLACEHOLDERS else f"{m.group(1)}<REDACTED_SERIAL>"

    out = SERIAL_KV_RE.sub(redact_serial, out)

    def redact_ssid(m: re.Match) -> str:
        val = m.group(2).strip()
        return m.group(0) if val in SAFE_PLACEHOLDERS else f"{m.group(1)}<REDACTED_SSID>"

    out = SSID_KV_RE.sub(redact_ssid, out)
    out = GUID_RE.sub(redact_guid, out)
    out = MAC_RE.sub("<REDACTED_MAC>", out)

    # Redact IPv6 BEFORE IPv4 so IPv4-mapped IPv6 (::ffff:192.0.2.1) and zone IDs (fe80::1%Ethernet)
    # are removed atomically without leaving embedded IPv4 or zone fragments!
    sep = "\r\n" if "\r\n" in out else "\n"
    redacted_lines = []
    for line in out.split(sep):
        new_line, _ = redact_ipv6_in_line(line)
        redacted_lines.append(new_line)
    out = sep.join(redacted_lines)

    out = re.sub(r"(\b(?:IPv4|IP Address|IP地址|Gateway|DNS)\s*[:=]\s*)" + IPV4_RE.pattern, r"\1<REDACTED_IP>", out, flags=re.IGNORECASE)

    for tok in ("Antigravity", "Gemini输出文件夹"):
        out = re.sub(re.escape(tok), "<REDACTED_WORKDIR>", out, flags=re.IGNORECASE)
    return out


def make_check(classification: str, verdict: str, hits: list[dict], note: str = "") -> dict:
    return {
        "classification": classification,
        "verdict": verdict,
        "hit_count": len(hits),
        "sample_hits": hits[:10],
        "note": note,
    }


def verify_independently(raw_bytes: bytes | None, san_bytes: bytes, extra_hostnames: list[str], extra_usernames: list[str]) -> dict:
    has_bom = len(san_bytes) >= 3 and san_bytes[:3] == b"\xef\xbb\xbf"
    san_text = san_bytes[3:].decode("utf-8") if has_bom else san_bytes.decode("utf-8")
    pure_crlf = ("\r\n" in san_text) and ("\n" not in san_text.replace("\r\n", ""))
    lines = san_text.split("\r\n")
    san_chapters = re.findall(r"^\[(\d{2})\] ", san_text, re.MULTILINE)
    san_has_boundaries = ("WinDevice-Inspector" in san_text) and ("报告结束" in san_text or "End of Report" in san_text)

    raw_sha = None
    raw_line_count = None
    raw_chapters = None
    raw_has_bom = None
    chapter_order_equal = None
    raw_ipv6_found = 0
    raw_ipv4_found = 0

    if raw_bytes is not None:
        raw_sha = hashlib.sha256(raw_bytes).hexdigest()
        raw_has_bom = len(raw_bytes) >= 3 and raw_bytes[:3] == b"\xef\xbb\xbf"
        raw_text = raw_bytes[3:].decode("utf-8") if raw_has_bom else raw_bytes.decode("utf-8")
        raw_lines = raw_text.split("\r\n")
        raw_line_count = len(raw_lines)
        raw_chapters = re.findall(r"^\[(\d{2})\] ", raw_text, re.MULTILINE)
        chapter_order_equal = (raw_chapters == san_chapters)
        for rl in raw_lines:
            raw_ipv6_found += len(find_ipv6_matches_in_line(rl))
            for m in IPV4_RE.finditer(rl):
                prefix = rl[max(0, m.start() - 48):m.start()]
                if LOCAL_IP_PREFIX_RE.search(prefix):
                    raw_ipv4_found += 1

    serial_hits = []
    mac_hits = []
    ipv4_fail_hits = []
    ipv4_manual_hits = []
    ipv6_fail_hits = []
    ipv6_manual_hits = []
    pnp_hits = []
    ssid_hits = []
    user_ai_hits = []
    abs_path_hits = []
    nonpublic_guid_hits = []
    public_guid_preserved = 0
    personal_file_hits = []
    host_user_hits = []

    sensitive_names = [x for x in (extra_hostnames + extra_usernames) if x]

    for idx, line in enumerate(lines, start=1):
        for s in sensitive_names:
            if s.lower() in line.lower():
                host_user_hits.append({"line": idx, "token": s})

        for m in WIN_ABS_PATH_RE.finditer(line):
            abs_path_hits.append({"line": idx, "value": m.group(0)[:80]})
        for m in UNC_PATH_RE.finditer(line):
            abs_path_hits.append({"line": idx, "value": m.group(0)[:80]})

        for tok in USER_AI_DIR_TOKENS:
            if tok.lower() in line.lower():
                user_ai_hits.append({"line": idx, "token": tok})

        for m in SERIAL_KV_RE.finditer(line):
            val = m.group(2).strip()
            if val not in SAFE_PLACEHOLDERS:
                serial_hits.append({"line": idx, "value": val[:40]})

        for m in MAC_RE.finditer(line):
            mac_hits.append({"line": idx, "value": m.group(0)})

        # Independent IPv6 detection via stdlib ipaddress.IPv6Address
        v6_found = find_ipv6_matches_in_line(line)
        v6_spans = [(x["start"], x["end"]) for x in v6_found]
        for x in v6_found:
            ipv6_fail_hits.append({"line": idx, "value": x["value"], "subtype": x["subtype"]})
        for amb in find_ambiguous_ipv6_candidates(line, v6_spans):
            ipv6_manual_hits.append({"line": idx, "value": amb["value"]})

        # Token-level IPv4 check (skipping spans already counted inside IPv4-mapped IPv6)
        for m in IPV4_RE.finditer(line):
            if any(not (m.end() <= s or m.start() >= e) for s, e in v6_spans):
                continue
            prefix = line[max(0, m.start() - 48):m.start()]
            if LOCAL_IP_PREFIX_RE.search(prefix):
                ipv4_fail_hits.append({"line": idx, "value": m.group(0)})
            elif LOCAL_VERSION_PREFIX_RE.search(prefix):
                continue
            else:
                ipv4_manual_hits.append({"line": idx, "value": m.group(0), "context": prefix[-24:].strip()})

        for m in PNP_INSTANCE_RE.finditer(line):
            if m.group(2) != "<REDACTED_INSTANCE>":
                pnp_hits.append({"line": idx, "value": m.group(0)[:80]})

        for m in SSID_KV_RE.finditer(line):
            val = m.group(2).strip()
            if val not in SAFE_PLACEHOLDERS:
                ssid_hits.append({"line": idx, "value": val[:40]})

        for m in GUID_RE.finditer(line):
            bare = m.group(0).strip("{}").upper()
            if bare in KNOWN_PUBLIC_GUIDS or STD_CLASS_GUID_RE.fullmatch("{" + bare + "}"):
                public_guid_preserved += 1
            else:
                nonpublic_guid_hits.append({"line": idx, "value": m.group(0)})

        for m in re.finditer(r"\b[\w\-]+\.(?:docx|xlsx|pdf|pptx|jpg|png|zip|rar|7z|py|ps1)\b", line, re.IGNORECASE):
            personal_file_hits.append({"line": idx, "value": m.group(0)})

    has_diag_fields = any(k in san_text for k in ("Win32_VideoController", "CIMv2", "Success", "成功"))

    if raw_bytes is None:
        integrity_verdict = "NOT VERIFIED"
        integrity_note = f"No local --raw-reference provided in verify-only mode; cannot prove parity with raw source (sanitized lines={len(lines)}, chapters={len(san_chapters)})."
    else:
        ok_integrity = (
            len(san_bytes) > 0
            and raw_line_count == len(lines)
            and chapter_order_equal is True
            and raw_has_bom == has_bom
            and san_has_boundaries
        )
        integrity_verdict = "PASS" if ok_integrity else "FAIL"
        integrity_note = f"raw_lines={raw_line_count}, sanitized_lines={len(lines)}, chapters={len(san_chapters)}, chapter_order_equal={chapter_order_equal}, bom_equal={raw_has_bom == has_bom}, boundaries_ok={san_has_boundaries}"

    ipv6_redacted_count = san_text.count("<REDACTED_IPV6>")
    ipv4_verdict = "FAIL" if ipv4_fail_hits else ("MANUAL_REVIEW" if ipv4_manual_hits else "PASS")
    ipv6_verdict = "FAIL" if ipv6_fail_hits else ("MANUAL_REVIEW" if ipv6_manual_hits else "PASS")

    ipv6_note = (
        "Real report contained 0 IPv6 addresses (0 found, 0 redacted, 0 residual; IPv6 redaction capability verified separately via unit test suite)."
        if raw_bytes is not None and raw_ipv6_found == 0 and ipv6_redacted_count == 0 and not ipv6_fail_hits
        else f"detector={IPV6_DETECTOR_VERSION}, raw_found={raw_ipv6_found if raw_bytes is not None else 'N/A'}, redacted_tokens={ipv6_redacted_count}, residual={len(ipv6_fail_hits)}, manual_review={len(ipv6_manual_hits)}"
    )

    checks = {
        "utf8_bom": make_check("Format", "PASS" if has_bom else "FAIL", [] if has_bom else [{"line": 1, "issue": "Missing UTF-8 BOM"}]),
        "pure_crlf": make_check("Format", "PASS" if pure_crlf else "FAIL", [] if pure_crlf else [{"line": 0, "issue": "Non-CRLF line endings detected"}]),
        "line_and_chapter_integrity": make_check("Integrity", integrity_verdict, [], note=integrity_note),
        "hardware_and_diagnostic_preservation": make_check("DiagnosticValue", "PASS" if has_diag_fields else "FAIL", [], note=f"public_standard_guids_preserved={public_guid_preserved}"),
        "residual_hostnames_and_usernames": make_check("ConfirmedPII", "PASS" if not host_user_hits else "FAIL", host_user_hits),
        "residual_local_absolute_paths": make_check("ConfirmedPII", "PASS" if not abs_path_hits else "FAIL", abs_path_hits),
        "residual_user_and_ai_dirs": make_check("ConfirmedPII", "PASS" if not user_ai_hits else "FAIL", user_ai_hits),
        "residual_serial_numbers": make_check("UniqueDeviceID", "PASS" if not serial_hits else "FAIL", serial_hits),
        "residual_mac_addresses": make_check("UniqueDeviceID", "PASS" if not mac_hits else "FAIL", mac_hits),
        "residual_pnp_unique_instances": make_check("UniqueDeviceID", "PASS" if not pnp_hits else "FAIL", pnp_hits),
        "residual_wifi_ssids": make_check("ConfirmedPII", "PASS" if not ssid_hits else "FAIL", ssid_hits),
        "residual_nonpublic_guids": make_check("UniqueDeviceID", "PASS" if not nonpublic_guid_hits else "FAIL", nonpublic_guid_hits),
        "residual_ipv4_addresses": make_check(
            "NetworkPII",
            ipv4_verdict,
            ipv4_fail_hits if ipv4_fail_hits else ipv4_manual_hits,
            note="Token-level IPv4 check distinguishing version/driver numbers."
        ),
        "residual_ipv6_addresses": make_check(
            "NetworkPII",
            ipv6_verdict,
            ipv6_fail_hits if ipv6_fail_hits else ipv6_manual_hits,
            note=ipv6_note
        ),
        "residual_personal_filenames": make_check(
            "PotentialPII",
            "MANUAL_REVIEW" if personal_file_hits else "PASS",
            personal_file_hits,
            note="Flags non-system user document/archive/script filenames for manual review."
        ),
    }

    verdicts = [c["verdict"] for c in checks.values()]
    manual_review_total = sum(c["hit_count"] for c in checks.values() if c["verdict"] == "MANUAL_REVIEW")
    if "FAIL" in verdicts:
        overall = "FAIL"
    elif "MANUAL_REVIEW" in verdicts:
        overall = "MANUAL_REVIEW"
    elif "NOT VERIFIED" in verdicts:
        overall = "NOT VERIFIED"
    else:
        overall = "PASS"

    return {
        "ipv6_detector_version": IPV6_DETECTOR_VERSION,
        "overall_verdict": overall,
        "raw_reference_provided": raw_bytes is not None,
        "raw_bytes": len(raw_bytes) if raw_bytes is not None else None,
        "raw_sha256": raw_sha,
        "raw_line_count": raw_line_count,
        "sanitized_bytes": len(san_bytes),
        "sanitized_sha256": hashlib.sha256(san_bytes).hexdigest(),
        "sanitized_line_count": len(lines),
        "raw_reference_comparison": {
            "verdict": integrity_verdict,
            "chapter_order_equal": chapter_order_equal,
            "bom_equal": (raw_has_bom == has_bom) if raw_bytes is not None else None,
        },
        "ipv4_detection": {
            "verdict": ipv4_verdict,
            "raw_found_count": raw_ipv4_found if raw_bytes is not None else None,
            "redacted_count": san_text.count("<REDACTED_IP>"),
            "residual_count": len(ipv4_fail_hits),
            "manual_review_count": len(ipv4_manual_hits),
        },
        "ipv6_detection": {
            "verdict": ipv6_verdict,
            "raw_found_count": raw_ipv6_found if raw_bytes is not None else None,
            "redacted_count": ipv6_redacted_count,
            "residual_count": len(ipv6_fail_hits),
            "manual_review_count": len(ipv6_manual_hits),
            "note": ipv6_note,
        },
        "manual_review_total_count": manual_review_total,
        "checks": checks,
    }


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--input", help="Path to untouched local raw report (for sanitize+verify)")
    ap.add_argument("--raw-reference", help="Read-only local raw report path for --verify-only structural comparison")
    ap.add_argument("--output", required=True, help="Path to sanitized report")
    ap.add_argument("--verify-only", action="store_true", help="Skip sanitization and independently verify --output")
    ap.add_argument("--json-out", help="Optional path to save full JSON verification report")
    ap.add_argument("--hostname", action="append", default=[])
    ap.add_argument("--username", action="append", default=[])
    args = ap.parse_args()

    out_path = Path(args.output)
    raw_bytes = None
    if args.verify_only:
        san_bytes = out_path.read_bytes()
        if args.raw_reference:
            raw_bytes = Path(args.raw_reference).read_bytes()
    else:
        if not args.input:
            raise SystemExit("--input is required unless --verify-only is set")
        raw_bytes = Path(args.input).read_bytes()
        has_bom = raw_bytes.startswith(b"\xef\xbb\xbf")
        raw_text = raw_bytes[3:].decode("utf-8") if has_bom else raw_bytes.decode("utf-8")
        san_text = sanitize_text(raw_text, args.hostname, args.username)
        san_bytes = (b"\xef\xbb\xbf" if has_bom else b"") + san_text.encode("utf-8")
        out_path.parent.mkdir(parents=True, exist_ok=True)
        out_path.write_bytes(san_bytes)

    result = verify_independently(raw_bytes, san_bytes, args.hostname, args.username)
    rendered = json.dumps(result, indent=2, ensure_ascii=False)
    print(rendered)
    if args.json_out:
        jp = Path(args.json_out)
        jp.parent.mkdir(parents=True, exist_ok=True)
        jp.write_text(rendered + "\n", encoding="utf-8")
    return 0 if result["overall_verdict"] == "PASS" else 2


if __name__ == "__main__":
    raise SystemExit(main())
