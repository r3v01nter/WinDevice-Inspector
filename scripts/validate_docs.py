#!/usr/bin/env python3
"""Generic static validator for repository Markdown docs, links, code fences, SVG XML, and common PII patterns."""
from __future__ import annotations

import pathlib
import re
import sys
import xml.etree.ElementTree as ET

REPO_ROOT = pathlib.Path(__file__).resolve().parent.parent

MD_FILES = [
    "README.md",
    "README.en.md",
    "CHANGELOG.md",
    "SECURITY.md",
    "docs/PROJECT_STATUS.md",
    "docs/ROADMAP.md",
    "docs/TECHNICAL_ARCHITECTURE.md",
    "legacy/WinDeviceInspector-XP/README.md",
]

SVG_FILES = [
    "docs/images/banner.svg",
]

# Strictly generic patterns (no personal identifiers stored in repository)
PII_PATTERNS = [
    (re.compile(r"\bDESKTOP-[A-Z0-9]{7}\b"), "Possible default Windows desktop hostname"),
    (re.compile(r"\bLAPTOP-[A-Z0-9]{7}\b"), "Possible default Windows laptop hostname"),
    (re.compile(r"\b[A-Za-z]:\\Users\\(?!(?:Public|Default|All Users|User|Alice|Bob|Jordan|Example|<|\.\.\.|\[))[A-Za-z0-9._-]{2,}"), "Possible personal Windows user profile path"),
    (re.compile(r"\b[0-9A-Fa-f]{2}(?::[0-9A-Fa-f]{2}){5}\b"), "Possible literal MAC address"),
]

LINK_RE = re.compile(r"\[[^\]]+\]\(([^)]+)\)")


def check_markdown(rel_path: str) -> list[str]:
    errs: list[str] = []
    full = REPO_ROOT / rel_path
    if not full.exists():
        return [f"MISSING_MD: {rel_path}"]
    text = full.read_text(encoding="utf-8")

    # Strip inline code examples? Check whole file so real leaks in code blocks are caught too.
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

    for rx, label in PII_PATTERNS:
        m = rx.search(text)
        if m:
            errs.append(f"PII_HIT ({label}): {rel_path} matched '{m.group(0)}'")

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


def main() -> int:
    errors: list[str] = []
    for rel in MD_FILES:
        errors.extend(check_markdown(rel))
    for rel in SVG_FILES:
        errors.extend(check_svg(rel))
    if errors:
        print("VALIDATION FAILED:", file=sys.stderr)
        for e in errors:
            print("  -", e, file=sys.stderr)
        return 1
    print("ALL DOC LINKS, MERMAID FENCES, SVG XML & GENERIC PII CHECKS: PASS")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
