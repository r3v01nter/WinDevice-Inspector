#!/usr/bin/env python3
"""
Repeatable unit, boundary & end-to-end tests for IPv6 & IPv4 privacy closure (TASK-0003-AUDIT-R6).
Covers full pipeline: raw report -> sanitize_text -> sanitized report -> verify_independently -> final JSON verdict.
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


def make_report_bytes(body_lines: list[str]) -> bytes:
    lines = [
        "================================================================================",
        "WinDevice-Inspector 诊断证据报告",
        "[01] 计算机基本信息与当前硬件环境",
        "采集状态 : 成功",
        *body_lines,
        "报告结束",
    ]
    return b"\xef\xbb\xbf" + ("\r\n".join(lines) + "\r\n").encode("utf-8")


def run_e2e(body_lines: list[str]) -> tuple[bytes, bytes, dict]:
    raw_b = make_report_bytes(body_lines)
    raw_t = raw_b[3:].decode("utf-8")
    san_t = sv.sanitize_text(raw_t, [], [])
    san_b = b"\xef\xbb\xbf" + san_t.encode("utf-8")
    res = sv.verify_independently(raw_b, san_b, [], [])
    return raw_b, san_b, res


class TestIpv6AndIpv4AuditR6(unittest.TestCase):
    # --- R5 Regression: all 8 IPv6 forms ---
    def test_r5_positive_all_8_ipv6_forms(self):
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
                matches = sv.find_ipv6_matches_in_line(f"IPv6 Address: {addr}")
                self.assertEqual(len(matches), 1)
                self.assertEqual(matches[0]["value"], addr)
                self.assertEqual(matches[0]["subtype"], expected_subtype)

    # --- R6 Boundary Tests (period, comma, parens, brackets, IPv4-mapped + period) ---
    def test_r6_punctuation_boundaries(self):
        cases = [
            ("IPv6 Address: fe80::1.", "IPv6 Address: <REDACTED_IPV6>."),
            ("IPv6 Address: fe80::1,", "IPv6 Address: <REDACTED_IPV6>,"),
            ("IPv6 Address: (fe80::1)", "IPv6 Address: (<REDACTED_IPV6>)"),
            ("IPv6 Address: [fe80::1]", "IPv6 Address: [<REDACTED_IPV6>]"),
            ("IPv6 Address: ::ffff:192.0.2.1.", "IPv6 Address: <REDACTED_IPV6>."),
            ("IPv6 Address: fe80::1%Ethernet.", "IPv6 Address: <REDACTED_IPV6>."),
        ]
        for raw_line, expected_san in cases:
            with self.subTest(raw_line=raw_line):
                _, san_b, res = run_e2e([raw_line])
                san_text = san_b[3:].decode("utf-8")
                self.assertIn(expected_san, san_text)
                self.assertNotIn("192.0.2.1", san_text)
                self.assertEqual(res["overall_verdict"], "PASS")
                self.assertEqual(res["ipv6_detection"]["raw_found_count"], 1)
                self.assertEqual(res["ipv6_detection"]["redacted_count"], 1)
                self.assertEqual(res["ipv6_detection"]["residual_count"], 0)
                self.assertEqual(res["ipv6_detection"]["unprocessed_count"], 0)

    # --- E2E Test 1: Single IPv6 complete redaction -> PASS ---
    def test_e2e_01_single_ipv6_passes(self):
        _, _, res = run_e2e(["IPv6: 2001:db8::1234"])
        self.assertEqual(res["overall_verdict"], "PASS")
        self.assertEqual(res["ipv6_detection"]["raw_found_count"], 1)
        self.assertEqual(res["ipv6_detection"]["redacted_count"], 1)
        self.assertEqual(res["ipv6_detection"]["unprocessed_count"], 0)

    # --- E2E Test 2: Multiple distinct IPv6s -> PASS ---
    def test_e2e_02_multiple_distinct_ipv6_all_redacted(self):
        _, _, res = run_e2e([
            "Primary: fe80::1%12",
            "Global: 2001:db8::1234 | Mapped: ::ffff:192.0.2.1",
            "Loop: ::1 | Unspec: ::",
        ])
        self.assertEqual(res["overall_verdict"], "PASS")
        self.assertEqual(res["ipv6_detection"]["raw_found_count"], 5)
        self.assertEqual(res["ipv6_detection"]["raw_unique_count"], 5)
        self.assertEqual(res["ipv6_detection"]["redacted_count"], 5)
        self.assertEqual(res["ipv6_detection"]["residual_count"], 0)
        self.assertEqual(res["ipv6_detection"]["unprocessed_count"], 0)

    # --- E2E Test 3: Repeated identical IPv6 across lines & same line ---
    def test_e2e_03_duplicate_ipv6_occurrences_all_tracked_and_redacted(self):
        _, _, res = run_e2e([
            "Addr1: fe80::1 | Addr2: fe80::1",
            "Addr3: fe80::1",
        ])
        self.assertEqual(res["overall_verdict"], "PASS")
        self.assertEqual(res["ipv6_detection"]["raw_found_count"], 3)
        self.assertEqual(res["ipv6_detection"]["raw_unique_count"], 1)
        self.assertEqual(res["ipv6_detection"]["redacted_count"], 3)
        self.assertEqual(res["ipv6_detection"]["unprocessed_count"], 0)

    # --- E2E Test 4 (CRITICAL NEGATIVE): Deliberate missed redaction MUST block PASS with FAIL ---
    def test_e2e_04_deliberate_missed_redaction_blocks_pass_with_fail(self):
        raw_b = make_report_bytes([
            "LineA: fe80::1 | 2001:db8::1234 | ::1",
        ])
        # Simulate buggy sanitizer that only replaced 2 of 3 IPv6s and corrupted the 3rd into non-IPv6 text
        # so residual detector alone would NOT see it — unprocessed_count MUST catch it and return FAIL!
        buggy_san_b = make_report_bytes([
            "LineA: <REDACTED_IPV6> | <REDACTED_IPV6> | CORRUPTED_LEAK_TOKEN",
        ])
        res = sv.verify_independently(raw_b, buggy_san_b, [], [])
        self.assertEqual(res["overall_verdict"], "FAIL")
        self.assertEqual(res["ipv6_detection"]["verdict"], "FAIL")
        self.assertEqual(res["ipv6_detection"]["raw_found_count"], 3)
        self.assertEqual(res["ipv6_detection"]["redacted_count"], 2)
        self.assertEqual(res["ipv6_detection"]["unprocessed_count"], 1)

    # --- E2E Test 5: Residual IPv6 left in sanitized report -> FAIL ---
    def test_e2e_05_residual_ipv6_blocks_pass_with_fail(self):
        raw_b = make_report_bytes(["Adapter IPv6: fe80::1%Ethernet"])
        res = sv.verify_independently(raw_b, raw_b, [], [])
        self.assertEqual(res["overall_verdict"], "FAIL")
        self.assertEqual(res["ipv6_detection"]["verdict"], "FAIL")
        self.assertEqual(res["ipv6_detection"]["residual_count"], 1)

    # --- E2E Test 6: Ambiguous malformed IPv6 candidate -> MANUAL_REVIEW ---
    def test_e2e_06_malformed_ipv6_candidate_triggers_manual_review(self):
        _, _, res = run_e2e(["SuspiciousIPv6: fe80::zzzz"])
        self.assertEqual(res["overall_verdict"], "MANUAL_REVIEW")
        self.assertEqual(res["ipv6_detection"]["verdict"], "MANUAL_REVIEW")
        self.assertEqual(res["ipv6_detection"]["manual_review_count"], 1)

    # --- E2E Test 9: Mixed line with datetime, driver version, and IPv6s ---
    def test_e2e_09_mixed_datetime_version_and_ipv6_preserves_non_pii(self):
        _, san_b, res = run_e2e([
            "2026-12-05 12:30:45 | Ver=32.0.15.6636 | Link=fe80::1%Ethernet. | Mapped=::ffff:192.0.2.1."
        ])
        san_t = san_b[3:].decode("utf-8")
        self.assertEqual(res["overall_verdict"], "PASS")
        self.assertIn("2026-12-05 12:30:45", san_t)
        self.assertIn("Ver=32.0.15.6636", san_t)
        self.assertNotIn("fe80::1", san_t)
        self.assertNotIn("192.0.2.1", san_t)
        self.assertEqual(res["ipv6_detection"]["raw_found_count"], 2)
        self.assertEqual(res["ipv6_detection"]["redacted_count"], 2)

    # --- E2E Test 10: Negative non-IPv6 forms (MAC, GUID, datetime, version) ---
    def test_e2e_10_negative_non_ipv6_forms_no_false_positive(self):
        _, _, res = run_e2e([
            "Time : 12:30:45",
            "Start (Local) : 2026-12-05 12:30:45 +08:00",
            "Start (UTC)   : 2026-12-05T12:30:45Z",
            "驱动版本 : 32.0.15.6636",
            "Class : {4D36E968-E325-11CE-BFC1-08002BE10318}",
            "Power : 8C5E7FDA-E8BF-4A96-9A85-A6E23A8C635C",
            "MAC : AA:BB:CC:DD:EE:FF",
        ])
        self.assertEqual(res["overall_verdict"], "PASS")
        self.assertEqual(res["ipv6_detection"]["raw_found_count"], 0)
        self.assertEqual(res["ipv6_detection"]["redacted_count"], 0)

    # --- E2E Test 11: verify-only without --raw-reference -> Exit 2 / NOT VERIFIED ---
    def test_e2e_11_verify_only_without_raw_ref_returns_exit_2_not_verified(self):
        clean_b = make_report_bytes(["操作系统 : Windows 11"])
        with tempfile.TemporaryDirectory() as td:
            p = Path(td) / "clean.txt"
            p.write_bytes(clean_b)
            proc = subprocess.run(
                [sys.executable, str(SCRIPT_DIR / "sanitize_and_verify_stagee_report.py"), "--verify-only", "--output", str(p)],
                capture_output=True, text=True
            )
            self.assertEqual(proc.returncode, 2)
            data = json.loads(proc.stdout)
            self.assertEqual(data["overall_verdict"], "NOT VERIFIED")
            self.assertEqual(data["ipv6_detection"]["verdict"], "NOT VERIFIED")
            self.assertEqual(data["checks"]["line_and_chapter_integrity"]["verdict"], "NOT VERIFIED")

    # --- E2E Test 12: Zero IPv6 in raw report records 0 honestly ---
    def test_e2e_12_zero_ipv6_in_raw_records_zero_honestly(self):
        _, _, res = run_e2e(["操作系统 : Microsoft Windows 11 Pro"])
        self.assertEqual(res["overall_verdict"], "PASS")
        self.assertEqual(res["ipv6_detection"]["raw_found_count"], 0)
        self.assertEqual(res["ipv6_detection"]["redacted_count"], 0)
        self.assertEqual(res["ipv6_detection"]["residual_count"], 0)
        self.assertEqual(res["ipv6_detection"]["unprocessed_count"], 0)
        self.assertIn("0 IPv6 addresses", res["ipv6_detection"]["note"])

    # --- IPv4 regression check ---
    def test_ipv4_regression_version_vs_stray_ip_on_same_line(self):
        raw_b = make_report_bytes(["驱动版本 : 32.0.15.6636 | StrayIP 192.168.1.55"])
        res = sv.verify_independently(raw_b, raw_b, [], [])
        self.assertEqual(res["ipv4_detection"]["verdict"], "MANUAL_REVIEW")
        self.assertEqual(res["ipv4_detection"]["manual_review_count"], 1)


if __name__ == "__main__":
    unittest.main(verbosity=2)
