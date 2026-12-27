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
    # 1. Existing 6+ rule families — positive cases (ZERO personal-name whitelist)
    assert_hit(r"C:\Users\Alice\Documents\secret.txt", "user profile")
    assert_hit(r"C:\Users\Bob\Desktop\report.txt", "user profile")
    assert_hit(r"C:\Users\Jordan\Downloads\x.ini", "user profile")
    assert_hit(r"C:\Users\Example\AppData\Local\cfg.json", "user profile")
    assert_hit("Host: DESKTOP-A1B2C3D", "desktop hostname")
    assert_hit("Host: LAPTOP-Z9Y8X7W", "laptop hostname")
    assert_hit("MAC=AA:BB:CC:DD:EE:FF", "MAC address")
    assert_hit("http://alice:s3cr3t@proxy.internal:8080", "credentials")
    assert_hit("socks5://tok:p@ss@10.0.0.1:1080", "credentials")
    assert_hit("ProxyPassword=mySecretProxy99", "proxy credential")
    assert_hit("ghp_" + "A" * 24, "GitHub token")
    assert_hit("-----BEGIN " + "OPENSSH PRIVATE KEY-----", "private key")

    # 2. IPv4 — positive, negative, RFC5737, loopback, and version/filename false-positive guards
    assert_hit("IPv4: 192.168.1.42", "IPv4")
    assert_hit("Gateway=10.20.30.40", "IPv4")
    assert_hit("PublicIP=8.8.8.8", "IPv4")
    assert_clean("Loopback=127.0.0.1 | Bind=0.0.0.0 | Mask=255.255.255.0")
    assert_clean("RFC5737 docs: 192.0.2.15, 198.51.100.77, 203.0.113.9")
    assert_clean("Version v1.3.2 | DriverVersion: 15.6.5.199 | Build 10.0.26300 | FileVersion=1.2.3.4")
    assert_clean("<AssemblyVersion>1.3.2.0</AssemblyVersion>")
    assert_clean("<FileVersion>1.3.2.0</FileVersion>")
    assert_clean('DriverVersion = "2.1.4.0"')
    assert_clean('Driver Ver / Date : 15.6.5.199 / 20260228000000.000000-000')
    assert_clean('"version": "10.0.0.1",')
    assert_clean("w64devkit-x86-2.12.1.7z.exe")

    # 3. IPv6 — positive, loopback/unspecified, RFC3849, and code ::/timestamp/MAC non-match guards
    assert_hit("IPv6=fe80::1a2b:3c4d:5e6f:7890", "IPv6")
    assert_hit("Addr: 240e:3b7:1234::88", "IPv6")
    assert_hit("DNS=2001:4860:4860::8888", "IPv6")
    assert_clean("Loopback=::1 | Unspecified=:: | Doc=2001:db8::cafe | Prefix=fe80::/10")
    assert_clean("Timestamp 12:34:56 | C++ std::vector<int>")
    assert_clean("Type::E | Type::Ad | Foo::F | Bar::D | Baz::A")

    # 4. Wi-Fi SSID= — positive, negative, code expression, and placeholder cases
    assert_hit("WLAN SSID=CorpOffice-5G", "Wi-Fi SSID")
    assert_hit("Wi-Fi SSID: HomeRouter_24G", "Wi-Fi SSID")
    assert_clean("SSID=- | SSID=N/A | SSID=<REDACTED_SSID> | SSID=[REDACTED] | SSID=Unknown")
    assert_clean("string? ssid = ssidLen > 0")

    # 5. Disk / motherboard serial KV — positive, negative, and placeholder cases
    assert_hit("SerialNumber=S4EVNF0M123456", "serial number")
    assert_hit("S/N: SN-EXTRA-5566", "serial number")
    assert_hit("ServiceTag=TAG778899", "serial number")
    assert_clean("SerialNumber=N/A | S/N: Unknown | ServiceTag=<REDACTED_SERIAL> | SerialNumber=-")
    assert_clean("SerialNumber=To be filled by O.E.M. | SerialNumber=Default string")

    # 6. Proxy credential placeholders & system profile paths
    assert_clean("ProxyPassword=<REDACTED_CRED> | ProxyPass=N/A")
    assert_clean(r"C:\Users\Public\Documents\ok.txt")
    assert_clean(r"C:\Users\Default\AppData\Local")
    assert_clean(r"C:\Users\All Users\something")
    assert_clean(r"C:\Users\<USER>\Documents\ok.txt")
    assert_clean(r"C:\Users\[USER]\Documents\ok.txt")
    assert_clean(r"C:\Users\...\Documents\ok.txt")
    assert_clean("https://github.com/r3v01nter/WinDevice-Inspector")
    assert_clean("http://<user>:<pass>@proxy.example:8080")

    # 7. Inline synthetic line opt-out marker MUST NOT bypass high-severity secrets
    assert_clean("IPv4=192.168.1.99 // pii-allow: synthetic unit test sample")
    assert_hit("ghp_" + "B" * 24 + " // pii-allow: attempt bypass", "GitHub token")
    assert_hit("-----BEGIN " + "RSA PRIVATE KEY----- // pii-allow: attempt bypass", "private key")

    # 8. Extended text extensions include logs, TRX, Mermaid, and env/config files
    for ext in (".log", ".trx", ".mmd", ".csv", ".env", ".toml"):
        assert ext in vd.TEXT_EXTENSIONS, f"Expected {ext} in TEXT_EXTENSIONS"

    # 9. Ensure allowlist contains no broad directory skips or historical bypasses
    assert not hasattr(vd, "SYNTHETIC_TEST_PREFIXES"), "SYNTHETIC_TEST_PREFIXES must be removed"
    assert not hasattr(vd, "HISTORICAL_READONLY_PREFIXES"), "HISTORICAL_READONLY_PREFIXES must be removed"

    print("ALL validate_docs.py SELF-TESTS: PASS")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
