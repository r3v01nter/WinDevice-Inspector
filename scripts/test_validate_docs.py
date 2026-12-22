#!/usr/bin/env python3
"""Unit self-tests for scripts/validate_docs.py PII patterns (positive, negative, and placeholder cases)."""
from __future__ import annotations

import pathlib
import sys

SCRIPT_DIR = pathlib.Path(__file__).resolve().parent
sys.path.insert(0, str(SCRIPT_DIR))

import validate_docs as vd  # noqa: E402


def assert_hit(sample: str, label_substr: str) -> None:
    hits = vd.scan_text_for_pii(sample)
    assert any(label_substr in label for label, _ in hits), (
        f"Expected hit containing '{label_substr}' for {sample!r}, got {hits}"
    )


def assert_clean(sample: str) -> None:
    hits = vd.scan_text_for_pii(sample)
    assert not hits, f"Expected clean for {sample!r}, got {hits}"


def main() -> int:
    # Positive cases (MUST catch — including formerly whitelisted names like Alice/Bob/Jordan)
    assert_hit(r"C:\Users\Alice\Documents\secret.txt", "user profile")
    assert_hit(r"C:\Users\Bob\Desktop\report.txt", "user profile")
    assert_hit(r"C:\Users\Jordan\Downloads\x.ini", "user profile")
    assert_hit(r"C:\Users\Example\AppData\Local\cfg.json", "user profile")
    assert_hit("Host: DESKTOP-A1B2C3D", "desktop hostname")
    assert_hit("Host: LAPTOP-Z9Y8X7W", "laptop hostname")
    assert_hit("MAC=AA:BB:CC:DD:EE:FF", "MAC address")
    assert_hit("http://alice:s3cr3t@proxy.internal:8080", "credentials")
    assert_hit("socks5://tok:p@ss@10.0.0.1:1080", "credentials")
    assert_hit("ghp_" + "A" * 24, "GitHub token")
    assert_hit("-----BEGIN " + "OPENSSH PRIVATE KEY-----", "private key")

    # Negative / system / placeholder cases (MUST NOT false-positive)
    assert_clean(r"C:\Users\Public\Documents\ok.txt")
    assert_clean(r"C:\Users\Default\AppData\Local")
    assert_clean(r"C:\Users\All Users\something")
    assert_clean(r"C:\Users\<USER>\Documents\ok.txt")
    assert_clean(r"C:\Users\[USER]\Documents\ok.txt")
    assert_clean(r"C:\Users\...\Documents\ok.txt")
    assert_clean("https://github.com/r3v01nter/WinDevice-Inspector")
    assert_clean("http://<user>:<pass>@proxy.example:8080")
    assert_clean("Version v1.3.2 | WinDeviceInspector-XP.exe v1.2.0-legacy-rc8")

    print("ALL validate_docs.py SELF-TESTS: PASS")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
