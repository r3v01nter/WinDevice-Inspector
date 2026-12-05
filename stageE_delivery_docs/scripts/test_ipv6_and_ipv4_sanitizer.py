#!/usr/bin/env python3
"""
Repeatable positive & negative unit tests for IPv6 & IPv4 privacy detection and redaction (TASK-0003-AUDIT-R5).
"""

import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

SCRIPT_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(SCRIPT_DIR))
import sanitize_and_verify_stagee_report as sv  # noqa: E402


class TestIpv6AndIpv4Sanitizer(unittest.TestCase):
    # --- Positive IPv6 tests (all 8 required forms) ---
    def test_positive_ipv6_forms(self):
        cases = [
            ("fe80::1", "ipv6_link_local"),
            ("::1", "ipv6_loopback"),
            ("::", "ipv6_unspecified"),
            ("2001:db8::1234", "ipv6_unicast_or_other"),
            ("2001:0db8:85a3:0000:0000:8a2e:0370:7334", "ipv6_unicast_or_other"),
            ("fe80::1%12", "ipv6_with_zone"),
            ("fe80::1%Ethernet", "ipv6_with_zone"),
            ("::ffff:192.0.2.1", "ipv4_mapped_ipv6"),
        ]
        for addr, expected_subtype in cases:
            with self.subTest(addr=addr):
                line = f"IPv6 Address : {addr}"
                matches = sv.find_ipv6_matches_in_line(line)
                self.assertEqual(len(matches), 1, f"Failed to detect {addr} in '{line}'")
                self.assertEqual(matches[0]["value"], addr)
                self.assertEqual(matches[0]["subtype"], expected_subtype)

                redacted, count = sv.redact_ipv6_in_line(line)
                self.assertEqual(count, 1)
                self.assertIn("<REDACTED_IPV6>", redacted)
                self.assertNotIn(addr, redacted)
                # Ensure embedded IPv4 in ::ffff:192.0.2.1 is completely gone
                if "192.0.2.1" in addr:
                    self.assertNotIn("192.0.2.1", redacted)

    # --- Negative non-IPv6 tests (all 5 required forms) ---
    def test_negative_non_ipv6_forms(self):
        non_ipv6_lines = [
            "Time : 12:30:45",
            "Start (Local) : 2026-12-05 12:30:45 +08:00",
            "Start (UTC)   : 2026-12-05T12:30:45Z",
            "Driver Version: 32.0.15.6636 | OS Build 10.0.26300",
            "MAC Address   : AA:BB:CC:DD:EE:FF",
            "Class GUID    : {4D36E968-E325-11CE-BFC1-08002BE10318}",
            "Power Plan    : 8C5E7FDA-E8BF-4A96-9A85-A6E23A8C635C",
        ]
        for line in non_ipv6_lines:
            with self.subTest(line=line):
                matches = sv.find_ipv6_matches_in_line(line)
                self.assertEqual(matches, [], f"False positive IPv6 match in '{line}': {matches}")

    # --- Extra required scenarios ---
    def test_already_redacted_ipv6_not_flagged_as_residual(self):
        line = "IPv6 : <REDACTED_IPV6> | Alt=[<REDACTED_IPV6>]"
        self.assertEqual(sv.find_ipv6_matches_in_line(line), [])
        self.assertEqual(sv.find_ambiguous_ipv6_candidates(line, []), [])

    def test_unredacted_ipv6_caught_as_fail_in_verify_only(self):
        raw = (
            "WinDevice-Inspector 诊断证据报告\r\n"
            "[01] 计算机基本信息\r\n"
            "采集状态 : 成功\r\n"
            "Adapter IPv6 : fe80::1%Ethernet\r\n"
            "报告结束\r\n"
        )
        raw_bytes = b"\xef\xbb\xbf" + raw.encode("utf-8")
        res = sv.verify_independently(raw_bytes, raw_bytes, [], [])
        self.assertEqual(res["overall_verdict"], "FAIL")
        self.assertEqual(res["ipv6_detection"]["verdict"], "FAIL")
        self.assertEqual(res["ipv6_detection"]["residual_count"], 1)

    def test_multiple_mixed_ipv6_and_time_and_version_on_same_line(self):
        line = "2026-12-05 12:30:45 | Ver=32.0.15.6636 | Link=fe80::1%Ethernet | Global=2001:db8::1234 | Mapped=::ffff:192.0.2.1 | Loop=::1"
        matches = sv.find_ipv6_matches_in_line(line)
        self.assertEqual(len(matches), 4)
        redacted, count = sv.redact_ipv6_in_line(line)
        self.assertEqual(count, 4)
        self.assertIn("12:30:45", redacted)
        self.assertIn("Ver=32.0.15.6636", redacted)
        self.assertNotIn("fe80::1", redacted)
        self.assertNotIn("Ethernet", redacted)
        self.assertNotIn("2001:db8::1234", redacted)
        self.assertNotIn("192.0.2.1", redacted)
        self.assertNotIn("::1", redacted)
        self.assertEqual(redacted.count("<REDACTED_IPV6>"), 4)

    def test_ipv4_regression_version_vs_stray_ip_on_same_line(self):
        raw = (
            "WinDevice-Inspector 诊断证据报告\r\n"
            "[01] 计算机基本信息\r\n"
            "采集状态 : 成功\r\n"
            "驱动版本 : 32.0.15.6636 | StrayIP 192.168.1.55\r\n"
            "报告结束\r\n"
        )
        raw_bytes = b"\xef\xbb\xbf" + raw.encode("utf-8")
        res = sv.verify_independently(raw_bytes, raw_bytes, [], [])
        self.assertEqual(res["ipv4_detection"]["verdict"], "MANUAL_REVIEW")
        self.assertEqual(res["ipv4_detection"]["manual_review_count"], 1)
        self.assertEqual(res["checks"]["residual_ipv4_addresses"]["sample_hits"][0]["value"], "192.168.1.55")

    def test_verify_only_without_raw_reference_returns_exit_2_not_verified(self):
        clean = (
            "WinDevice-Inspector 诊断证据报告\r\n"
            "[01] 计算机基本信息\r\n"
            "采集状态 : 成功\r\n"
            "报告结束\r\n"
        )
        with tempfile.TemporaryDirectory() as td:
            p = Path(td) / "clean.txt"
            p.write_bytes(b"\xef\xbb\xbf" + clean.encode("utf-8"))
            proc = subprocess.run(
                [sys.executable, str(SCRIPT_DIR / "sanitize_and_verify_stagee_report.py"), "--verify-only", "--output", str(p)],
                capture_output=True, text=True
            )
            self.assertEqual(proc.returncode, 2)
            data = json.loads(proc.stdout)
            self.assertEqual(data["overall_verdict"], "NOT VERIFIED")
            self.assertEqual(data["checks"]["line_and_chapter_integrity"]["verdict"], "NOT VERIFIED")


if __name__ == "__main__":
    unittest.main(verbosity=2)
