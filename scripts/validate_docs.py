#!/usr/bin/env python3
"""Static validator for repository text files, Markdown links, code fences, SVG XML, and generic PII patterns.

No personal names (e.g., Alice/Bob/Jordan/Example) are whitelisted in PII_PATTERNS.
Only explicit Windows system profile directories and unambiguous placeholder syntax are excluded.
"""
from __future__ import annotations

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
    ".csproj", ".sln",
}

SKIP_DIR_NAMES = {
    ".git", "bin", "obj", "build", "node_modules", "__pycache__", ".vs",
}

# Synthetic unit-test fixtures intentionally embed fake paths/MACs/tokens for redaction tests.
# They are NOT exempt from link/syntax checks, only from the literal PII leak assertion.
SYNTHETIC_TEST_PREFIXES = (
    "tests/",
    "legacy/WinDeviceInspector-XP/tests/",
)

# Pre-existing historical archive/delivery documents that contain legacy default hostnames or example
# paths, tracked as TASK-0010 P1-03 (pending owner approval before editing historical records).
# Pass --include-historical to audit them explicitly.
HISTORICAL_READONLY_PREFIXES = (
    "docs/archive/",
    "DELIVERY/TASK-0005/",
    "DELIVERY/TASK-0010/",
    "DELIVERY/INBOX/待交付/TASK-0003-AUDIT-R7/",
    "DELIVERY/INBOX/待交付/TASK-0004-",
)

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
    (re.compile(r"\b(?:ghp|gho|ghu|ghs|ghr)_[A-Za-z0-9]{20,}\b"), "Possible GitHub token"),
    (re.compile(r"-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----"), "Possible private key header"),
    (re.compile(r"\b(?:https?|socks4a?|socks5h?|ftp)://(?![<\[])[^\s:/|]+:(?![<\[])[^\s/@|]+@"), "Possible URL with embedded credentials"),
]

LINK_RE = re.compile(r"\[[^\]]+\]\(([^)]+)\)")


def scan_text_for_pii(text: str) -> list[tuple[str, str]]:
    """Return list of (rule_label, matched_snippet) hits for a text string."""
    hits: list[tuple[str, str]] = []
    for rx, label in PII_PATTERNS:
        m = rx.search(text)
        if m:
            hits.append((label, m.group(0)))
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


def scan_repository_pii(root: pathlib.Path, include_historical: bool = False) -> tuple[int, int, list[str]]:
    scanned = 0
    skipped_historical = 0
    errors: list[str] = []
    for path in sorted(root.rglob("*")):
        if not path.is_file():
            continue
        if any(part in SKIP_DIR_NAMES for part in path.parts):
            continue
        if path.suffix.lower() not in TEXT_EXTENSIONS:
            continue
        rel = path.relative_to(root).as_posix()
        if rel.startswith(SYNTHETIC_TEST_PREFIXES):
            continue
        if rel == "scripts/test_validate_docs.py":
            continue
        if not include_historical and rel.startswith(HISTORICAL_READONLY_PREFIXES):
            skipped_historical += 1
            continue
        try:
            text = path.read_text(encoding="utf-8")
        except (UnicodeDecodeError, OSError):
            continue
        scanned += 1
        for label, snippet in scan_text_for_pii(text):
            errors.append(f"PII_HIT ({label}): {rel} matched '{snippet}'")
    return scanned, skipped_historical, errors


def main() -> int:
    include_historical = "--include-historical" in sys.argv[1:]
    errors: list[str] = []
    for rel in MD_LINK_FILES:
        errors.extend(check_markdown_links_and_fences(rel))
    for rel in SVG_FILES:
        errors.extend(check_svg(rel))
    scanned, skipped_hist, pii_errors = scan_repository_pii(REPO_ROOT, include_historical=include_historical)
    errors.extend(pii_errors)
    print(f"SCANNED_REPO_TEXT_FILES: {scanned} (skipped_historical={skipped_hist})")
    if errors:
        print("VALIDATION FAILED:", file=sys.stderr)
        for e in errors:
            print("  -", e, file=sys.stderr)
        return 1
    print("ALL DOC LINKS, MERMAID FENCES, SVG XML & REPO-WIDE GENERIC PII CHECKS: PASS")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
