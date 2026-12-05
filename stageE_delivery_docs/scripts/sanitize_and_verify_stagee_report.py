#!/usr/bin/env python3
"""
Rule-based WinDevice-Inspector TXT report sanitizer & 9-point verifier (TASK-0003-AUDIT-R2).
- Never modifies raw input files (reads raw bytes, writes sanitized copy to output path).
- Preserves UTF-8 BOM (EF BB BF), pure CRLF (\r\n), 14 chapters, hardware models, driver versions, statuses & error codes.
- Redacts hostnames, user profile paths, local absolute paths, AI tool workdirs, session/container GUIDs,
  device unique instance tails, serial numbers, MACs, and IP addresses.
"""

import argparse
import hashlib
import json
import re
import sys
from pathlib import Path

# Standard Microsoft Windows Class GUIDs & Built-in Power Plan GUIDs that are NOT user/device-identifying PII
KNOWN_PUBLIC_GUIDS = {
    # Power plans
    "381B4222-F694-41F0-9685-FF5BB260DF2E",  # Balanced
    "8C5E7FDA-E8BF-4A96-9A85-A6E23A8C635C",  # High Performance
    "A1841308-3541-4FAB-BC81-F71556F20B4A",  # Power Saver
    "E9A42B02-D5DF-448D-AA00-03F14749EB61",  # Ultimate Performance
}

# Standard Windows Device Setup Class GUID prefix ({4d36e9xx-e325-11ce-bfc1-08002be10318} etc.)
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
PNP_INSTANCE_RE = re.compile(
    r"\b((?:PCI|USB|HID|HDAUDIO|ACPI|MONITOR|SCSI|STORAGE|SWD|BTH|BTHENUM|DISPLAY|USBSTOR|ROOT)\\[^\\\r\n|\s]+\\)([^\r\n|\s;,]+)",
    re.IGNORECASE,
)
SERIAL_KV_RE = re.compile(r"(Serial\s*=\s*)([^\r\n|]+)", re.IGNORECASE)


def redact_guid(match: re.Match) -> str:
    raw = match.group(0)
    bare = raw.strip("{}").upper()
    if bare in KNOWN_PUBLIC_GUIDS or STD_CLASS_GUID_RE.fullmatch("{" + bare + "}"):
        return raw
    return "{<REDACTED_GUID>}" if raw.startswith("{") else "<REDACTED_GUID>"


def sanitize_text(text: str, extra_hostnames: list[str]) -> str:
    # 1. Detect computer name from report metadata if present
    hosts = set(h for h in extra_hostnames if h)
    for m in re.finditer(r"^(?:计算机名称|Computer Name)\s*:\s*(\S+)", text, re.MULTILINE):
        hosts.add(m.group(1).strip())

    out = text
    for h in sorted(hosts, key=len, reverse=True):
        out = re.sub(re.escape(h), "<REDACTED_HOST>", out, flags=re.IGNORECASE)

    # 2. Redact Windows absolute local paths (Portable Root, C:\Users\..., D:\[12]DevTools\Antigravity\..., %TEMP%)
    out = WIN_ABS_PATH_RE.sub("<REDACTED_LOCAL_PATH>", out)
    out = UNC_PATH_RE.sub("<REDACTED_UNC_PATH>", out)

    # 3. Redact unique PnP instance tails while preserving Bus + Hardware VID/PID/VEN/DEV prefix
    out = PNP_INSTANCE_RE.sub(lambda m: f"{m.group(1)}<REDACTED_INSTANCE>", out)

    # 4. Redact Serial=... values (preserve [未获取到] / [NotAvailable])
    def redact_serial(m: re.Match) -> str:
        val = m.group(2).strip()
        if val in ("[未获取到]", "[NotAvailable]", "N/A", "无", ""):
            return m.group(0)
        return f"{m.group(1)}<REDACTED_SERIAL>"

    out = SERIAL_KV_RE.sub(redact_serial, out)

    # 5. Redact non-standard GUIDs (Scan ID, ContainerId, EndpointId, Session GUID) while preserving Class & PowerPlan GUIDs
    out = GUID_RE.sub(redact_guid, out)

    # 6. Redact MAC addresses
    out = MAC_RE.sub("<REDACTED_MAC>", out)

    # 7. Redact IPv4 only when not part of a version string like 10.0.26300 or 32.0.15.6636 (skip DriverVer/Build)
    # Note: Stage E has no network IP module yet; still scan for explicit IP labels
    out = re.sub(r"(\b(?:IPv4|IP Address|IP地址|Gateway|DNS)\s*[:=]\s*)" + IPV4_RE.pattern, r"\1<REDACTED_IP>", out, flags=re.IGNORECASE)

    # 8. Redact residual AI tool / user directory tokens if any appeared outside paths
    for token in ("Antigravity", "Gemini输出文件夹"):
        out = re.sub(re.escape(token), "<REDACTED_WORKDIR>", out, flags=re.IGNORECASE)

    return out


def verify_sanitized(raw_bytes: bytes, san_bytes: bytes, extra_hostnames: list[str]) -> dict:
    has_bom = len(san_bytes) >= 3 and san_bytes[:3] == b"\xef\xbb\xbf"
    raw_text = raw_bytes[3:].decode("utf-8") if raw_bytes.startswith(b"\xef\xbb\xbf") else raw_bytes.decode("utf-8")
    san_text = san_bytes[3:].decode("utf-8") if has_bom else san_bytes.decode("utf-8")

    pure_crlf = ("\r\n" in san_text) and ("\n" not in san_text.replace("\r\n", ""))
    raw_lines = raw_text.split("\r\n")
    san_lines = san_text.split("\r\n")

    raw_chapters = re.findall(r"^\[(\d{2})\] ", raw_text, re.MULTILINE)
    san_chapters = re.findall(r"^\[(\d{2})\] ", san_text, re.MULTILINE)

    # Scan for residual leaks
    residual_abs_paths = WIN_ABS_PATH_RE.findall(san_text)
    residual_hosts = [h for h in extra_hostnames if h and h.lower() in san_text.lower()]
    residual_sensitive_tokens = [
        tok for tok in ("C:\\Users\\", "Antigravity", "AppData\\Local\\Temp", "DESKTOP-")
        if tok.lower() in san_text.lower()
    ]
    residual_nonpublic_guids = []
    for m in GUID_RE.finditer(san_text):
        bare = m.group(0).strip("{}").upper()
        if bare not in KNOWN_PUBLIC_GUIDS and not STD_CLASS_GUID_RE.fullmatch("{" + bare + "}"):
            residual_nonpublic_guids.append(m.group(0))

    passed = (
        has_bom
        and pure_crlf
        and len(san_bytes) > 0
        and len(raw_lines) == len(san_lines)
        and raw_chapters == san_chapters
        and len(residual_abs_paths) == 0
        and len(residual_hosts) == 0
        and len(residual_sensitive_tokens) == 0
        and len(residual_nonpublic_guids) == 0
    )

    return {
        "passed": passed,
        "raw_bytes": len(raw_bytes),
        "raw_sha256": hashlib.sha256(raw_bytes).hexdigest(),
        "sanitized_bytes": len(san_bytes),
        "sanitized_sha256": hashlib.sha256(san_bytes).hexdigest(),
        "has_utf8_bom": has_bom,
        "pure_crlf": pure_crlf,
        "raw_line_count": len(raw_lines),
        "sanitized_line_count": len(san_lines),
        "chapter_headers_preserved": raw_chapters == san_chapters,
        "chapter_header_count": len(san_chapters),
        "residual_abs_paths_count": len(residual_abs_paths),
        "residual_hosts": residual_hosts,
        "residual_sensitive_tokens": residual_sensitive_tokens,
        "residual_nonpublic_guids_count": len(residual_nonpublic_guids),
    }


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--input", required=True, help="Path to untouched local raw report")
    ap.add_argument("--output", required=True, help="Path to write sanitized public report")
    ap.add_argument("--hostname", action="append", default=[], help="Extra hostname(s) to redact")
    args = ap.parse_args()

    in_path = Path(args.input)
    out_path = Path(args.output)
    raw_bytes = in_path.read_bytes()
    has_bom = raw_bytes.startswith(b"\xef\xbb\xbf")
    raw_text = raw_bytes[3:].decode("utf-8") if has_bom else raw_bytes.decode("utf-8")

    san_text = sanitize_text(raw_text, args.hostname)
    san_bytes = (b"\xef\xbb\xbf" if has_bom else b"") + san_text.encode("utf-8")

    out_path.parent.mkdir(parents=True, exist_ok=True)
    out_path.write_bytes(san_bytes)

    report = verify_sanitized(raw_bytes, san_bytes, args.hostname)
    print(json.dumps(report, indent=2, ensure_ascii=False))
    return 0 if report["passed"] else 2


if __name__ == "__main__":
    raise SystemExit(main())
