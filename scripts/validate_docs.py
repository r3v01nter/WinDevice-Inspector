#!/usr/bin/env python3
"""Static validator for repository text files, Markdown links, code fences, SVG XML, and generic PII patterns.

No personal names (e.g., Alice/Bob/Jordan/Example) are whitelisted in PII_PATTERNS.
Only explicit Windows system profile directories, RFC documentation IP ranges, and unambiguous
placeholder syntax are excluded.
"""
from __future__ import annotations

import ipaddress
import pathlib
import re
import sys
import xml.etree.ElementTree as ET

REPO_ROOT = pathlib.Path(__file__).resolve().parent.parent

MD_LINK_FILES = [
    "README.md",
    "README.en.md",
    "CHANGELOG.md",
    "SECURITY.md",
    "docs/PROJECT_STATUS.md",
    "docs/ROADMAP.md",
    "docs/TECHNICAL_ARCHITECTURE.md",
    "DELIVERY/README.md",
    "DELIVERY/INBOX/README.md",
    "docs/任务中心/README.md",
    "legacy/WinDeviceInspector-XP/README.md",
]

SVG_FILES = [
    "docs/images/banner.svg",
]

TEXT_EXTENSIONS = {
    ".md", ".txt", ".json", ".yml", ".yaml", ".xml", ".svg", ".ini",
    ".bat", ".cmd", ".ps1", ".py", ".c", ".h", ".cs", ".xaml",
    ".csproj", ".sln", ".log", ".mmd", ".trx", ".csv", ".tsv",
    ".html", ".cfg", ".conf", ".env", ".toml", ".sh", ".props",
}

SKIP_DIR_NAMES = {
    ".git", "bin", "obj", "build", "node_modules", "__pycache__", ".vs",
}

# Explicit file-level allowlist ONLY for unit-test/specification fixtures and validator scripts that
# intentionally contain synthetic redaction samples or RFC design examples and ZERO real personal IDs.
# Every entry MUST state a concrete reason; broad directory skips (such as skipping all of tests/)
# and historical-directory bypasses are prohibited.
EXPLICIT_SYNTHETIC_FILE_ALLOWLIST: dict[str, str] = {
    "scripts/validate_docs.py": "Validator script itself containing regex definitions and explanatory comments (no real PII)",
    "scripts/test_validate_docs.py": "Self-tests for validate_docs.py PII detection rules (synthetic samples only)",
    "tests/WinDeviceInspector.ReportingAndPersistence.Tests/SecurityAndRedactionAuditTests.cs": "Unit tests for ReportRedactionService using synthetic fake paths, MACs, SSIDs, serials, and proxy creds",
    "tests/WinDeviceInspector.ReportingAndPersistence.Tests/TxtAndPortableStoreTests.cs": "Unit tests for TXT report generation and redaction using synthetic fake fixtures",
    "tests/WinDeviceInspector.ReportingAndPersistence.Tests/Task0004RedactionPolicyAndHistoryTests.cs": "Unit tests for redaction policy and history store using synthetic fake PII fixtures",
    "tests/WinDeviceInspector.ReportingAndPersistence.Tests/Task0004ReportPrivacyHistoryTests.cs": "Unit tests for report privacy and history using synthetic fake PII fixtures",
    "tests/WinDeviceInspector.ReportingAndPersistence.Tests/Task0006SecurityEnumerationTests.cs": "Unit tests for security enumeration using synthetic fake fixtures",
    "tests/WinDeviceInspector.Collectors.Tests/NetworkCollectorTests.cs": "Unit tests for network collector using synthetic fake IPv4/IPv6/MAC fixtures",
    "tests/WinDeviceInspector.Collectors.Tests/Task0004FullCollectorsTests.cs": "Unit tests for collectors using synthetic fake IP/MAC/SSID/serial fixtures",
    "tests/WinDeviceInspector.Core.Tests/Task0004CoreContractTests.cs": "Unit tests for Core contracts using synthetic fake identifiers and fixtures",
    "legacy/WinDeviceInspector-XP/tests/test_wdi_xp.c": "C11 unit tests for XP redaction and formatting using synthetic fake fixtures",
    "legacy/WinDeviceInspector-XP/tests/wdi_unit_tests.c": "C11 unit tests using synthetic fake IP/MAC/SSID/path fixtures",
    "docs/archive/stageE_delivery_docs/scripts/test_ipv6_and_ipv4_sanitizer.py": "Archived R6 sanitizer unit tests containing synthetic fake IP/MAC fixtures",
    "docs/archive/stageE_delivery_docs/scripts/sanitize_and_verify_stagee_report.py": "Archived R6 sanitizer script containing regex/example patterns only",
    "DELIVERY/TASK-0010/TASK-0010_深度评测与残余风险闭环任务书.md": "Task specification citing synthetic example path C:\\Users\\Alice\\Documents\\ for P1-02 requirement",
    "DELIVERY/INBOX/待交付/TASK-0003-AUDIT-R7/TASK-0003-AUDIT-R7-Technical-Design-V6.md": "Technical design specification citing synthetic RFC/IPv6 parser test examples",
    "DELIVERY/INBOX/待交付/TASK-0003-AUDIT-R7/TASK-0003-AUDIT-R7-Technical-Design-V7.md": "Technical design specification citing synthetic RFC/IPv6 parser test examples",
    "DELIVERY/INBOX/待交付/TASK-0003-AUDIT-R7/TASK-0003-AUDIT-R7-Technical-Design-V8.md": "Technical design specification citing synthetic RFC/IPv6 parser test examples",
    "DELIVERY/INBOX/待交付/TASK-0003-AUDIT-R7/TASK-0003-AUDIT-R7-Technical-Design-V9.md": "Technical design specification citing synthetic RFC/IPv6 parser test examples",
    "DELIVERY/INBOX/待交付/TASK-0003-AUDIT-R7/TASK-0003-AUDIT-R7-Technical-Design-V10.md": "Technical design specification citing synthetic parser test string C:\\Users\\alice\\fe80::1",
    "DELIVERY/INBOX/待交付/TASK-0003-AUDIT-R7/TASK-0003-AUDIT-R7-Technical-Design-V11.md": "Technical design specification citing synthetic RFC/IPv6 parser test examples",
}

# Inline opt-out marker for individual synthetic test lines in non-allowlisted files.
INLINE_ALLOW_MARKER = "pii-allow:"

# High-severity secret patterns are ALWAYS scanned even in allowlisted files or lines containing pii-allow:.
SECRET_PATTERNS = [
    (re.compile(r"\b(?:ghp|gho|ghu|ghs|ghr)_[A-Za-z0-9]{20,}\b"), "Possible GitHub token"),
    (re.compile(r"-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----"), "Possible private key header"),
]

# Strictly generic patterns: ZERO real or personal names whitelisted!
PII_PATTERNS = [
    (re.compile(r"\bDESKTOP-[A-Z0-9]{7}\b"), "Possible default Windows desktop hostname"),
    (re.compile(r"\bLAPTOP-[A-Z0-9]{7}\b"), "Possible default Windows laptop hostname"),
    (
        re.compile(
            r"\b[A-Za-z]:\\Users\\(?!(?:Public|Default|Default User|All Users|WDAGUtilityAccount)(?:\\|/|\b)|<|\.\.\.|\[)[A-Za-z0-9._-]{2,}"
        ),
        "Possible Windows user profile path",
    ),
    (re.compile(r"\b[0-9A-Fa-f]{2}(?::[0-9A-Fa-f]{2}){5}\b"), "Possible literal MAC address"),
    (
        re.compile(r"\b(?:https?|socks4a?|socks5h?|ftp)://(?![<\[])[^\s:/|]+:(?![<\[])[^\s/@|]+@"),
        "Possible URL with embedded credentials",
    ),
    (
        re.compile(
            r"(?i)\b(?:ProxyPassword|ProxyPass|ProxySecret|ProxyAuth|ProxyCred(?:ential)?s?)\s*[:=]\s*([^\r\n|;,\]\)\"'`\s]+)"
        ),
        "Possible proxy credential",
    ),
]

IPV4_RE = re.compile(
    r"(?<![\d.])((?:25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)(?:\.(?:25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)){3})(?![\d.])"
)
IPV4_VERSION_CONTEXT_RE = re.compile(
    r"(?i)(?:(?:[A-Za-z_]*(?:version|ver(?:\s*/\s*date)?|build|driver|sdk|runtime|release|assembly|bios|firmware|windows|win10|win11|dotnet|oid|schema)|驱动版本(?:\s*/\s*日期)?|版本)[\"'`>]?\s*[:=#>\"'`-]?\s*[\"'`]?\s*|Driver=[^|\r\n]+?\s+|\bv)$"
)
IPV4_DOC_NETWORKS = (
    ipaddress.IPv4Network("192.0.2.0/24"),
    ipaddress.IPv4Network("198.51.100.0/24"),
    ipaddress.IPv4Network("203.0.113.0/24"),
)
IPV4_EXACT_EXCLUDES = {
    "0.0.0.0",
    "127.0.0.1",
    "255.255.255.255",
    "255.255.255.0",
    "255.255.0.0",
    "255.0.0.0",
}

# Require non-identifier boundaries so C#/C++/PowerShell static member syntax (e.g. Type::Add,
# Enum::E, Foo::A) is never misclassified as compressed IPv6.
IPV6_CANDIDATE_RE = re.compile(
    r"(?<![0-9A-Za-z_:])((?:[0-9A-Fa-f]{1,4}:){2,7}[0-9A-Fa-f]{0,4}|(?:[0-9A-Fa-f]{1,4}:){1,6}:[0-9A-Fa-f]{1,4}(?::[0-9A-Fa-f]{1,4})*|::(?:[0-9A-Fa-f]{1,4}:){0,5}[0-9A-Fa-f]{1,4})(?:%[A-Za-z0-9._-]+)?(?![0-9A-Za-z_:])"
)
IPV6_DOC_NETWORK = ipaddress.IPv6Network("2001:db8::/32")
MAC_RE = re.compile(r"^[0-9A-Fa-f]{2}(?::[0-9A-Fa-f]{2}){5}$")

SSID_RE = re.compile(r"(?i)\b(?:Wi-?Fi\s+|WLAN\s+)?SSID\s*[:=]\s*([^\r\n|;,\]\)\"'`]+)")
SSID_CODE_EXPR_RE = re.compile(r"^[a-z][A-Za-z0-9_]*\s*(?:[><!=]=?|&&|\|\||[+\-*/]|\?)")
SERIAL_KV_RE = re.compile(
    r"(?i)\b(?:SerialNumber|S/N|ServiceTag|BoardSerial|DiskSerial)\s*[:=]\s*([^\r\n|;,\]\)\"'`]+)"
)

PLACEHOLDER_VALUES = {
    "", "-", "--", "n/a", "na", "none", "null", "unknown", "redacted", "...",
    "default string", "to be filled by o.e.m.", "not specified", "not available",
    "empty", "true", "false", "string", "value", "serial", "ssid",
}

LINK_RE = re.compile(r"\[[^\]]+\]\(([^)]+)\)")


def _is_placeholder_value(raw_val: str) -> bool:
    val = raw_val.strip().strip("\"'`")
    if not val:
        return True
    lower = val.lower()
    if lower in PLACEHOLDER_VALUES:
        return True
    if val.startswith(("<", "[", "{", "$", "%", "@")) or val.endswith((">", "]", "}")):
        return True
    if "redacted" in lower or "placeholder" in lower or "example" in lower:
        return True
    # Code expressions like object.Property, func(...), comparisons, or regex fragments
    if any(ch in val for ch in ("(", ")", "{", "}", "=>", "==", "!=", "\\", "*", "?")):
        return True
    if SSID_CODE_EXPR_RE.match(val):
        return True
    return False


def _scan_line_for_secrets(line: str) -> list[tuple[str, str]]:
    hits: list[tuple[str, str]] = []
    for rx, label in SECRET_PATTERNS:
        m = rx.search(line)
        if m:
            hits.append((label, m.group(0)))
    return hits


def _scan_line_for_pii(line: str) -> list[tuple[str, str]]:
    hits = _scan_line_for_secrets(line)
    if INLINE_ALLOW_MARKER in line:
        return hits

    for rx, label in PII_PATTERNS:
        m = rx.search(line)
        if m:
            if label == "Possible proxy credential" and _is_placeholder_value(m.group(1)):
                continue
            hits.append((label, m.group(0)))

    # IPv4 check (excluding 127.0.0.1, 0.0.0.0, RFC5737 doc ranges, masks, and version numbers)
    for m in IPV4_RE.finditer(line):
        ip_str = m.group(1)
        if ip_str in IPV4_EXACT_EXCLUDES:
            continue
        # Exclude archive filenames like w64devkit-x86-2.12.1.7z.exe
        if ip_str.endswith(".7") and line[m.end():m.end() + 1].lower() == "z":
            continue
        prefix = line[max(0, m.start() - 40):m.start()]
        if IPV4_VERSION_CONTEXT_RE.search(prefix):
            continue
        # Exclude 0.x.y.z version-like quads
        if ip_str.startswith("0."):
            continue
        try:
            addr = ipaddress.IPv4Address(ip_str)
        except ValueError:
            continue
        if any(addr in net for net in IPV4_DOC_NETWORKS):
            continue
        hits.append(("Possible literal IPv4 address", ip_str))
        break

    # IPv6 check (excluding ::1, ::, RFC3849 2001:db8::/32, MACs, and bare CIDR prefixes)
    for m in IPV6_CANDIDATE_RE.finditer(line):
        raw_v6 = m.group(1)
        if MAC_RE.match(raw_v6):
            continue
        # Skip bare prefix notation like fe80::/10 or 2001:db8::/32
        after = line[m.end():m.end() + 4]
        if raw_v6.endswith("::") and after.startswith("/"):
            continue
        # Must contain either '::' or at least 3 colons (avoid HH:MM:SS timestamps)
        if "::" not in raw_v6 and raw_v6.count(":") < 3:
            continue
        try:
            addr = ipaddress.IPv6Address(raw_v6)
        except ValueError:
            continue
        if addr.is_loopback or addr.is_unspecified or addr in IPV6_DOC_NETWORK:
            continue
        hits.append(("Possible literal IPv6 address", m.group(0)))
        break

    # Wi-Fi SSID= check
    for m in SSID_RE.finditer(line):
        val = m.group(1).strip()
        if _is_placeholder_value(val):
            continue
        hits.append(("Possible Wi-Fi SSID", m.group(0).strip()))
        break

    # Disk / motherboard serial number KV check
    for m in SERIAL_KV_RE.finditer(line):
        val = m.group(1).strip()
        if _is_placeholder_value(val):
            continue
        # Require at least 4 chars and at least one digit to avoid code identifier false positives
        if len(val) < 4 or not any(ch.isdigit() for ch in val):
            continue
        hits.append(("Possible hardware serial number", m.group(0).strip()))
        break

    return hits


def scan_text_for_pii(text: str) -> list[tuple[str, str]]:
    """Return list of (rule_label, matched_snippet) hits for a text string."""
    hits: list[tuple[str, str]] = []
    seen_labels: set[str] = set()
    for line in text.splitlines():
        for label, snippet in _scan_line_for_pii(line):
            if label not in seen_labels:
                seen_labels.add(label)
                hits.append((label, snippet))
    return hits


def check_markdown_links_and_fences(rel_path: str) -> list[str]:
    errs: list[str] = []
    full = REPO_ROOT / rel_path
    if not full.exists():
        return [f"MISSING_MD: {rel_path}"]
    text = full.read_text(encoding="utf-8", errors="replace")

    fences = re.findall(r"^```", text, flags=re.MULTILINE)
    if len(fences) % 2 != 0:
        errs.append(f"UNBALANCED_FENCE: {rel_path} ({len(fences)})")

    for raw_target in LINK_RE.findall(text):
        target = raw_target.strip().split("#", 1)[0]
        if not target or target.startswith(("http://", "https://", "mailto:", "file://")):
            continue
        resolved = (full.parent / target).resolve()
        if not resolved.exists():
            errs.append(f"BROKEN_LINK: {rel_path} -> {raw_target}")

    print(f"OK_MD: {rel_path} (fences={len(fences) // 2})")
    return errs


def check_svg(rel_path: str) -> list[str]:
    full = REPO_ROOT / rel_path
    if not full.exists():
        return [f"MISSING_SVG: {rel_path}"]
    try:
        ET.parse(full)
        print(f"OK_SVG: {rel_path}")
        return []
    except ET.ParseError as exc:
        return [f"INVALID_SVG: {rel_path}: {exc}"]


def _read_text_auto(path: pathlib.Path) -> tuple[str | None, str | None]:
    """Decode UTF-8, UTF-16 BOM, or GB18030 text files so non-UTF-8 Windows logs are never silently skipped."""
    try:
        raw = path.read_bytes()
    except OSError as exc:
        return None, f"OS error reading file: {exc}"
    if raw.startswith((b"\xff\xfe", b"\xfe\xff")):
        return raw.decode("utf-16", errors="replace"), None
    try:
        return raw.decode("utf-8"), None
    except UnicodeDecodeError:
        try:
            return raw.decode("gb18030"), None
        except UnicodeDecodeError as exc:
            return None, f"Unreadable text encoding: {exc}"


def scan_text_for_secrets(text: str) -> list[tuple[str, str]]:
    hits: list[tuple[str, str]] = []
    seen_labels: set[str] = set()
    for line in text.splitlines():
        for label, snippet in _scan_line_for_secrets(line):
            if label not in seen_labels:
                seen_labels.add(label)
                hits.append((label, snippet))
    return hits


def scan_repository_pii(root: pathlib.Path) -> tuple[int, int, list[str]]:
    scanned = 0
    allowlisted = 0
    errors: list[str] = []
    for path in sorted(root.rglob("*")):
        if not path.is_file():
            continue
        if any(part in SKIP_DIR_NAMES for part in path.parts):
            continue
        if path.suffix.lower() not in TEXT_EXTENSIONS:
            continue
        rel = path.relative_to(root).as_posix()
        text, decode_err = _read_text_auto(path)
        if text is None:
            errors.append(f"DECODE_ERROR: {rel} ({decode_err})")
            continue
        if rel in EXPLICIT_SYNTHETIC_FILE_ALLOWLIST:
            allowlisted += 1
            # Even allowlisted fixture files MUST still be scanned for high-severity secrets!
            # Skip validate_docs.py / test_validate_docs.py themselves only for their regex definitions.
            if rel not in ("scripts/validate_docs.py", "scripts/test_validate_docs.py"):
                for label, snippet in scan_text_for_secrets(text):
                    errors.append(f"SECRET_HIT ({label}): {rel} matched '{snippet}'")
            continue
        scanned += 1
        for label, snippet in scan_text_for_pii(text):
            errors.append(f"PII_HIT ({label}): {rel} matched '{snippet}'")
    return scanned, allowlisted, errors


def main() -> int:
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    if hasattr(sys.stderr, "reconfigure"):
        sys.stderr.reconfigure(encoding="utf-8", errors="replace")
    errors: list[str] = []
    for rel in MD_LINK_FILES:
        errors.extend(check_markdown_links_and_fences(rel))
    for rel in SVG_FILES:
        errors.extend(check_svg(rel))
    scanned, allowlisted, pii_errors = scan_repository_pii(REPO_ROOT)
    errors.extend(pii_errors)
    print(f"SCANNED_REPO_TEXT_FILES: {scanned} (explicit_synthetic_allowlisted={allowlisted})")
    if errors:
        print("VALIDATION FAILED:", file=sys.stderr)
        for e in errors:
            print("  -", e, file=sys.stderr)
        return 1
    print("ALL DOC LINKS, MERMAID FENCES, SVG XML & REPO-WIDE GENERIC PII CHECKS: PASS")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
