#!/usr/bin/env python3
"""Unit self-tests for scripts/validate_docs.py PII patterns (positive, negative, and placeholder cases)."""
from __future__ import annotations

import pathlib
import sys
import tempfile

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

    # 8. Extended text extensions include logs, TRX, Mermaid, configs, and dotfiles
    for ext in (".log", ".trx", ".mmd", ".csv", ".env", ".toml", ".targets", ".config", ".editorconfig"):
        assert ext in vd.TEXT_EXTENSIONS, f"Expected {ext} in TEXT_EXTENSIONS"
    for fn in (".editorconfig", ".gitattributes", ".gitignore"):
        assert fn in vd.TEXT_FILENAMES, f"Expected {fn} in TEXT_FILENAMES"

    # 9. Ensure allowlists contain no broad directory skips, wildcards, or historical bypasses
    assert not hasattr(vd, "SYNTHETIC_TEST_PREFIXES"), "SYNTHETIC_TEST_PREFIXES must be removed"
    assert not hasattr(vd, "HISTORICAL_READONLY_PREFIXES"), "HISTORICAL_READONLY_PREFIXES must be removed"
    for mapping in (vd.EXPLICIT_SYNTHETIC_FILE_ALLOWLIST, vd.IMMUTABLE_HISTORICAL_TRX_EXCEPTIONS):
        for rel in mapping:
            assert "*" not in rel and "?" not in rel and not rel.endswith("/"), f"Wildcard or dir entry disallowed: {rel}"

    # 10. TASK-0010-S1: TRX scanning, exact path + blob SHA exceptions, strict decode errors
    with tempfile.TemporaryDirectory() as td:
        root = pathlib.Path(td)
        # (a) Normal TRX with hostname/runUser/deployment path -> HIT
        bad_trx = root / "other" / "full-tests.trx"
        bad_trx.parent.mkdir(parents=True, exist_ok=True)
        bad_bytes = (
            '<TestRun name="alice@TESTBOX" runUser="TESTBOX\\alice" '
            'xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">'
            '<TestSettings><Deployment runDeploymentRoot="C:\\Users\\Alice\\out" /></TestSettings>'
            '<ResultSummary><Output><StdOut>ok</StdOut></Output></ResultSummary>'
            '<Results><UnitTestResult computerName="HOST-99" /></Results></TestRun>'
        ).encode("utf-8")
        bad_trx.write_bytes(bad_bytes)
        bad_sha = vd.git_blob_sha1(bad_bytes)

        r_unexempt = vd.scan_repository_pii(root, trx_exceptions={})
        assert r_unexempt["pii_hits"] >= 3, f"Expected TRX PII hits, got {r_unexempt}"

        # (b) Exact path + exact Git blob SHA -> recorded as exception, NOT clean/scanned
        exc_map = {"other/full-tests.trx": bad_sha}
        r_exc = vd.scan_repository_pii(root, trx_exceptions=exc_map)
        assert r_exc["pii_hits"] == 0 and len(r_exc["exception_hits"]) == 1 and r_exc["scanned"] == 0

        # (c) Same path + 1-byte changed content -> exception invalidated, scanned & HIT
        bad_trx.write_bytes(bad_bytes + b"\n")
        r_changed = vd.scan_repository_pii(root, trx_exceptions=exc_map)
        assert r_changed["pii_hits"] >= 3 and len(r_changed["exception_hits"]) == 0

        # (d) Different path + same filename + exact same bytes -> NOT exempted, HIT
        bad_trx.unlink()
        other_trx = root / "another" / "full-tests.trx"
        other_trx.parent.mkdir(parents=True, exist_ok=True)
        other_trx.write_bytes(bad_bytes)
        r_diff_path = vd.scan_repository_pii(root, trx_exceptions=exc_map)
        assert r_diff_path["pii_hits"] >= 3 and len(r_diff_path["exception_hits"]) == 0
        other_trx.unlink()

        # (e) Clean TRX with redacted placeholders -> PASS
        clean_trx = root / "clean.trx"
        clean_trx.write_text(
            '\ufeff<TestRun name="ci" runUser="runneradmin">'
            '<Results><UnitTestResult computerName="<REDACTED_HOST>" /></Results></TestRun>\r\n',
            encoding="utf-8",
        )
        r_clean = vd.scan_repository_pii(root, trx_exceptions={})
        assert r_clean["pii_hits"] == 0 and r_clean["decode_errors"] == 0 and r_clean["scanned"] == 1
        clean_trx.unlink()

        # (f) UTF-16 BOM clean log decodes strictly without error
        u16 = root / "ok.log"
        u16.write_bytes("Build succeeded\r\n".encode("utf-16"))
        r_u16 = vd.scan_repository_pii(root, trx_exceptions={})
        assert r_u16["decode_errors"] == 0 and r_u16["pii_hits"] == 0
        u16.unlink()

        # (g) Invalid UTF-8 bytes -> hard DECODE_ERROR (never silently skipped or masked)
        corrupt = root / "bad.log"
        corrupt.write_bytes(b"\xff\xfe\x00") # broken UTF-16LE odd byte
        r_bad_dec = vd.scan_repository_pii(root, trx_exceptions={})
        assert r_bad_dec["decode_errors"] == 1 and any("DECODE_ERROR" in e for e in r_bad_dec["errors"])
        corrupt.unlink()

        bad_utf8 = root / "bad_utf8.txt"
        bad_utf8.write_bytes(b"ok\x80\x81bad")
        r_bad_u8 = vd.scan_repository_pii(root, trx_exceptions={})
        assert r_bad_u8["decode_errors"] == 1 and any("UnicodeDecodeError" in e for e in r_bad_u8["errors"])

    print("ALL validate_docs.py SELF-TESTS: PASS")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
