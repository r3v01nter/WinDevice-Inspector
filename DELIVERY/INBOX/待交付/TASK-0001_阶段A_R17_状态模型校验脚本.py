"""Read-only Stage A formal status model, R17-01 oplus semantic truth-table,
R17-02 ChildFailureSummary cross-consistency, and R16 two-layer equivalence partition verifier
for TASK-0001 (R17).

Strictly Stage A documentation/model verification only:
- No files written, no .sln/.csproj/C#/PowerShell/test projects created.
- Zero hardcoded local paths; resolves repository root via Path(__file__).resolve().parents[3].
- Single canonical definitions of `oplus()` and `validate_summary_cross_consistency()` shared
  uniformly across algebraic tests, ChildFailureSummary rollup, negative tests, and ScanReport JSON validator.
"""

import itertools
import json
import pathlib
import re
import sys
from dataclasses import dataclass
from typing import Optional

REPO = pathlib.Path(__file__).resolve().parents[3]
SCHEME_PATH = REPO / "DELIVERY" / "INBOX" / "待交付" / "TASK-0001_阶段A_R17_项目结构方案.md"
MMD_PATH = REPO / "DELIVERY" / "INBOX" / "待交付" / "TASK-0001_阶段A_R17_项目依赖图.mmd"
TECH_ARCH_PATH = REPO / "docs" / "TECHNICAL_ARCHITECTURE.md"

CS_VALUES = [
    "Success",
    "Partial",
    "Unsupported",
    "Unavailable",
    "PermissionDenied",
    "Failed",
    "Skipped",
]
DF_VALUES = [
    "Normal",
    "Warning",
    "Abnormal",
    "CollectionFailed",
    "Unsupported",
    "Unavailable",
    "Unknown",
]
DV_VALUES = ["Valid", "Unverified", "Stale", "Suspect", "OutOfRange"]

CONCRETE_SOURCES = (
    "PnpDevice",
    "Driver",
    "HardwareInventory",
    "InterfaceAndBus",
    "Sensor",
    "StorageHealth",
    "EventLog",
)
CONCRETE_NON_EVENT_SOURCES = tuple(s for s in CONCRETE_SOURCES if s != "EventLog")
ALL_SOURCE_TYPES = CONCRETE_SOURCES + ("Aggregate",)

REASON_CODES = (
    "None",
    "DataMissing",
    "NoMatchingEventsInQueryWindow",
    "EventLogRetentionTruncated",
    "PartialCollectionIncomplete",
    "UnsupportedByTargetOrOs",
    "AccessDenied",
    "ExecutionErrorOrTimeout",
    "StageSkippedByPhaseGate",
    "AggregatedNonSuccess",
)

EXCEPTION_CATEGORIES = (
    "None",
    "Timeout",
    "ProcessCrash",
    "MalformedJson",
    "AccessDenied",
    "UnsupportedPlatform",
    "NotFound",
)

DF_BASE_RANK = {
    "Normal": 0,
    "Unknown": 1,
    "Unsupported": 2,
    "Unavailable": 3,
    "CollectionFailed": 4,
    "Warning": 5,
    "Abnormal": 6,
}
RANK_TO_DF = {v: k for k, v in DF_BASE_RANK.items()}

# Preserved strict 0..4 total order (confirmed for R11/R16 Rule 10 & WorstDataValidityStatus bijection)
DV_RANK = {
    "Valid": 0,
    "Unverified": 1,
    "Stale": 2,
    "Suspect": 3,
    "OutOfRange": 4,
}
RANK_TO_DV = {v: k for k, v in DV_RANK.items()}

SUCCESS_CS = {"Success", "Partial"}
NON_SUCCESS_CS = set(CS_VALUES) - SUCCESS_CS
LEAF_CS_TO_COUNT_FIELD = (
    ("Success", "successCount"),
    ("Failed", "failedCount"),
    ("PermissionDenied", "permissionDeniedCount"),
    ("Unavailable", "unavailableCount"),
    ("Unsupported", "unsupportedCount"),
    ("Skipped", "skippedCount"),
)

# 6-Leaf minimum semantic floor table: (MinDiagRank, MinValidityRank)
LEAF_MIN_RANK_TABLE = {
    "Failed": (4, 1),            # CollectionFailed(4), Unverified(1)
    "PermissionDenied": (3, 1),  # Unavailable(3), Unverified(1)
    "Unavailable": (3, 1),       # Unavailable(3), Unverified(1)
    "Unsupported": (2, 1),       # Unsupported(2), Unverified(1)
    "Skipped": (1, 1),           # Unknown(1), Unverified(1) - R17-02 fix
    "Success": (0, 0),           # Normal(0), Valid(0)
}

ALLOWED_49 = {
    ("Success", "Normal"),
    ("Success", "Warning"),
    ("Success", "Abnormal"),
    ("Success", "Unknown"),
    ("Partial", "Warning"),
    ("Partial", "Abnormal"),
    ("Partial", "CollectionFailed"),
    ("Partial", "Unsupported"),
    ("Partial", "Unavailable"),
    ("Partial", "Unknown"),
    ("Unsupported", "Unsupported"),
    ("Unavailable", "Unavailable"),
    ("PermissionDenied", "Unavailable"),
    ("Failed", "CollectionFailed"),
    ("Skipped", "Unknown"),
}

MUST_NORMALIZE_LIST = [
    ("Success", "Unavailable"),      # #1
    ("Partial", "Normal"),           # #2
    ("Unsupported", "Unavailable"),  # #3
    ("Unsupported", "Unknown"),      # #4
    ("Unavailable", "Unknown"),      # #5
    ("PermissionDenied", "Unknown"), # #6
    ("Failed", "Unavailable"),       # #7
    ("Failed", "Unknown"),           # #8
    ("Skipped", "Unavailable"),      # #9
]
MUST_NORMALIZE_49 = set(MUST_NORMALIZE_LIST)
FORBIDDEN_49 = set(itertools.product(CS_VALUES, DF_VALUES)) - ALLOWED_49 - MUST_NORMALIZE_49


def is_admissible_51(cs: str, df: str, dv: str) -> bool:
    if (cs, df) not in ALLOWED_49:
        return False
    if df == "Normal" and dv != "Valid":
        return False
    if cs in NON_SUCCESS_CS and dv != "Unverified":
        return False
    return True


# --- R17-01: Exact NonSuccessRank total order & independent 49-cell semantic truth table ---

NON_SUCCESS_RANK = {
    "Failed": 5,
    "PermissionDenied": 4,
    "Unavailable": 3,
    "Unsupported": 2,
    "Skipped": 1,
}

# Independently hardcoded 49-cell truth table from Section 2.3.2 (NEVER generated via oplus())
EXPECTED_OPLUS_49_TABLE = {
    # Row: Success
    ("Success", "Success"): "Success",
    ("Success", "Partial"): "Partial",
    ("Success", "Failed"): "Partial",
    ("Success", "PermissionDenied"): "Partial",
    ("Success", "Unavailable"): "Partial",
    ("Success", "Unsupported"): "Partial",
    ("Success", "Skipped"): "Partial",
    # Row: Partial
    ("Partial", "Success"): "Partial",
    ("Partial", "Partial"): "Partial",
    ("Partial", "Failed"): "Partial",
    ("Partial", "PermissionDenied"): "Partial",
    ("Partial", "Unavailable"): "Partial",
    ("Partial", "Unsupported"): "Partial",
    ("Partial", "Skipped"): "Partial",
    # Row: Failed
    ("Failed", "Success"): "Partial",
    ("Failed", "Partial"): "Partial",
    ("Failed", "Failed"): "Failed",
    ("Failed", "PermissionDenied"): "Failed",
    ("Failed", "Unavailable"): "Failed",
    ("Failed", "Unsupported"): "Failed",
    ("Failed", "Skipped"): "Failed",
    # Row: PermissionDenied
    ("PermissionDenied", "Success"): "Partial",
    ("PermissionDenied", "Partial"): "Partial",
    ("PermissionDenied", "Failed"): "Failed",
    ("PermissionDenied", "PermissionDenied"): "PermissionDenied",
    ("PermissionDenied", "Unavailable"): "PermissionDenied",
    ("PermissionDenied", "Unsupported"): "PermissionDenied",
    ("PermissionDenied", "Skipped"): "PermissionDenied",
    # Row: Unavailable
    ("Unavailable", "Success"): "Partial",
    ("Unavailable", "Partial"): "Partial",
    ("Unavailable", "Failed"): "Failed",
    ("Unavailable", "PermissionDenied"): "PermissionDenied",
    ("Unavailable", "Unavailable"): "Unavailable",
    ("Unavailable", "Unsupported"): "Unavailable",
    ("Unavailable", "Skipped"): "Unavailable",
    # Row: Unsupported
    ("Unsupported", "Success"): "Partial",
    ("Unsupported", "Partial"): "Partial",
    ("Unsupported", "Failed"): "Failed",
    ("Unsupported", "PermissionDenied"): "PermissionDenied",
    ("Unsupported", "Unavailable"): "Unavailable",
    ("Unsupported", "Unsupported"): "Unsupported",
    ("Unsupported", "Skipped"): "Unsupported",
    # Row: Skipped
    ("Skipped", "Success"): "Partial",
    ("Skipped", "Partial"): "Partial",
    ("Skipped", "Failed"): "Failed",
    ("Skipped", "PermissionDenied"): "PermissionDenied",
    ("Skipped", "Unavailable"): "Unavailable",
    ("Skipped", "Unsupported"): "Unsupported",
    ("Skipped", "Skipped"): "Skipped",
}


def oplus(a: str, b: str) -> str:
    if a not in CS_VALUES or b not in CS_VALUES:
        raise ValueError(f"Unknown CollectionStatus: {a}, {b}")
    if a == b:
        return a
    if a == "Partial" or b == "Partial":
        return "Partial"
    if a == "Success" or b == "Success":
        return "Partial"
    return a if NON_SUCCESS_RANK[a] >= NON_SUCCESS_RANK[b] else b


# --- R17-02: Single canonical ChildFailureSummary rank & four-way cross-consistency validators ---

REQUIRED_SUMMARY_FIELDS = (
    "successCount",
    "failedCount",
    "permissionDeniedCount",
    "unavailableCount",
    "unsupportedCount",
    "skippedCount",
    "totalLeafCount",
    "maxDiagnosticRank",
    "maxDataValidityRank",
    "hasMaskedFailureUnderHigherSeverity",
)


def is_strict_int(val) -> bool:
    return isinstance(val, int) and not isinstance(val, bool)


def validity_floor_diag_rank(val_rank: int) -> int:
    if val_rank >= 2:  # Stale(2), Suspect(3), OutOfRange(4) -> Warning(5)
        return 5
    if val_rank == 1:  # Unverified(1) -> Unknown(1)
        return 1
    return 0           # Valid(0) -> Normal(0)


def effective_rank(df: str, dv: str) -> int:
    if df not in DF_BASE_RANK or dv not in DV_RANK:
        raise ValueError(f"Invalid Finding/Validity: {df}, {dv}")
    return max(DF_BASE_RANK[df], validity_floor_diag_rank(DV_RANK[dv]))


def min_req_diag_rank(s: dict) -> int:
    if s["failedCount"] > 0:
        return 4
    if s["permissionDeniedCount"] > 0 or s["unavailableCount"] > 0:
        return 3
    if s["unsupportedCount"] > 0:
        return 2
    if s["skippedCount"] > 0:
        return 1  # R17-02 fix: Skipped requires at least Unknown(1)
    return 0


def min_req_validity_rank(s: dict) -> int:
    non_succ = (
        s["failedCount"]
        + s["permissionDeniedCount"]
        + s["unavailableCount"]
        + s["unsupportedCount"]
        + s["skippedCount"]
    )
    return 1 if non_succ > 0 else 0  # R17-02 fix: any non-success leaf requires >= Unverified(1)


def recompute_cs_from_counts(s: dict) -> str:
    present = [cs_name for cs_name, key in LEAF_CS_TO_COUNT_FIELD if s[key] > 0]
    if not present:
        raise ValueError("InvalidNestedFailureSummaryCounts: zero leaves")
    acc = present[0]
    for cs_name in present[1:]:
        acc = oplus(acc, cs_name)
    return acc


def validate_summary_cross_consistency(
    s: dict,
    outer_cs: str,
    outer_df: str,
    outer_dv: str,
    *,
    enforce_has_masked: bool = True,
) -> None:
    if not isinstance(s, dict):
        raise ValueError("InvalidNestedFailureSummaryType")
    for req_key in REQUIRED_SUMMARY_FIELDS:
        if req_key not in s:
            raise ValueError(f"MissingNestedFailureSummaryField: {req_key}")

    count_keys = [field for _, field in LEAF_CS_TO_COUNT_FIELD]
    for ck in count_keys + ["totalLeafCount"]:
        if not is_strict_int(s[ck]) or s[ck] < 0:
            raise ValueError(f"InvalidNestedFailureSummaryCounts: {ck}={s[ck]!r}")
    counts = [s[ck] for ck in count_keys]
    if s["totalLeafCount"] <= 0 or sum(counts) != s["totalLeafCount"]:
        raise ValueError(
            f"InvalidNestedFailureSummaryCounts: sum={sum(counts)} != totalLeafCount={s['totalLeafCount']}"
        )

    mdr = s["maxDiagnosticRank"]
    mvr = s["maxDataValidityRank"]
    if not is_strict_int(mdr) or not (0 <= mdr <= 6):
        raise ValueError(f"InvalidNestedFailureSummaryRanks: maxDiagnosticRank={mdr!r}")
    if not is_strict_int(mvr) or not (0 <= mvr <= 4):
        raise ValueError(f"InvalidNestedFailureSummaryRanks: maxDataValidityRank={mvr!r}")
    if not isinstance(s["hasMaskedFailureUnderHigherSeverity"], bool):
        raise ValueError("InvalidNestedFailureSummaryMaskFlagType")

    if not is_admissible_51(outer_cs, outer_df, outer_dv):
        raise ValueError(f"InvalidOrUnnormalizedOuterEntry: ({outer_cs}, {outer_df}, {outer_dv})")

    non_succ = sum(counts[1:])
    min_diag = min_req_diag_rank(s)
    min_val = min_req_validity_rank(s)
    val_floor = validity_floor_diag_rank(mvr)

    # Constraint A: counts -> MaxDiagnosticRank floor (SkippedCount > 0 => >= 1)
    if mdr < min_diag:
        raise ValueError(
            f"NestedFailureSummaryMaxDiagnosticRankBelowFailureFloor: maxDiagnosticRank={mdr} < min_req_diag_rank={min_diag}"
        )
    # Constraint B: non-success counts -> MaxDataValidityRank >= 1 (Unverified)
    if mvr < min_val:
        raise ValueError(
            f"NestedFailureSummaryMaxDataValidityRankBelowNonSuccessFloor: maxDataValidityRank={mvr} < min_req_validity_rank={min_val}"
        )
    # Constraint C: MaxDataValidityRank -> MaxDiagnosticRank floor
    if mdr < val_floor:
        raise ValueError(
            f"NestedFailureSummaryMaxDiagnosticRankBelowValidityFloor: maxDiagnosticRank={mdr} < validity_floor_diag_rank({mvr})={val_floor}"
        )
    # Constraint D: MaxDiagnosticRank == 0 requires zero non-success leaves and MaxDataValidityRank == 0
    if mdr == 0 and (non_succ > 0 or mvr != 0):
        raise ValueError(
            f"ZeroMaxDiagnosticRankContradiction: non_succ={non_succ}, maxDataValidityRank={mvr}"
        )

    # Constraint E: summary <-> outer status full consistency (using R17-01 oplus())
    expected_cs = recompute_cs_from_counts(s)
    if outer_cs != expected_cs:
        raise ValueError(f"NestedFailureSummaryCollectionStatusMismatch: outer={outer_cs} != expected={expected_cs}")
    if DF_BASE_RANK[outer_df] < mdr:
        raise ValueError(
            f"NestedFailureSummaryDiagnosticRankBelowSummaryMax: outer BaseRank({outer_df})={DF_BASE_RANK[outer_df]} < maxDiagnosticRank={mdr}"
        )
    if DV_RANK[outer_dv] < mvr:
        raise ValueError(
            f"NestedFailureSummaryDataValidityBelowSummaryWorst: outer DV_RANK({outer_dv})={DV_RANK[outer_dv]} < maxDataValidityRank={mvr}"
        )
    if enforce_has_masked:
        expected_masked = (min_diag > 0) and (DF_BASE_RANK[outer_df] > min_diag)
        if s["hasMaskedFailureUnderHigherSeverity"] != expected_masked:
            raise ValueError(
                f"NestedFailureSummaryMaskedFlagMismatch: got {s['hasMaskedFailureUnderHigherSeverity']}, expected {expected_masked}"
            )


def init_leaf_summary(cs: str, df: str, dv: str) -> dict:
    # Existing Rules 3, 4 (Rule A), 5 strictly preserved
    if cs == "Partial":
        raise ValueError("PartialChildRequiresNonNullNestedFailureSummary")
    if (cs, df) not in ALLOWED_49:
        raise ValueError(f"InvalidOrUnnormalizedChildEntry: ({cs}, {df})")
    if df == "Normal" and dv != "Valid":
        raise ValueError("NormalFindingRequiresValidDataValidity")
    if cs in NON_SUCCESS_CS and dv != "Unverified":
        raise ValueError("NonSuccessCollectionStatusRequiresUnverifiedValidity")

    eff_diag = effective_rank(df, dv)
    val_rank = DV_RANK[dv]
    min_leaf_diag, min_leaf_val = LEAF_MIN_RANK_TABLE[cs]
    assert eff_diag >= min_leaf_diag and val_rank >= min_leaf_val

    summary = {field: (1 if cs_name == cs else 0) for cs_name, field in LEAF_CS_TO_COUNT_FIELD}
    summary.update({
        "totalLeafCount": 1,
        "maxDiagnosticRank": eff_diag,
        "maxDataValidityRank": val_rank,
        "hasMaskedFailureUnderHigherSeverity": False,
    })
    # Leaf invariant: Constraints A-D + count fold + DV order hold on raw leaf;
    # Rule 9 (BaseRank(outer_df) >= MaxDiagnosticRank) is strictly enforced whenever a node carries Nested/ChildFailureSummary.
    assert eff_diag >= min_req_diag_rank(summary)
    assert val_rank >= min_req_validity_rank(summary)
    assert eff_diag >= validity_floor_diag_rank(val_rank)
    assert recompute_cs_from_counts(summary) == cs
    return summary


@dataclass(frozen=True)
class ChildEntry:
    cs: str
    df: str
    dv: str
    warnings: tuple = ()
    nested_summary: Optional[dict] = None


@dataclass(frozen=True)
class AggregationResult:
    cs: str
    df: str
    dv: str
    warnings: tuple
    summary: dict


def aggregate_children(children: list, *, is_explicitly_skipped: bool = False) -> AggregationResult:
    # Rules 1 & 2
    if is_explicitly_skipped and len(children) > 0:
        raise ValueError("ConflictingSkipFlagWithExecutedChildren")
    if not is_explicitly_skipped and len(children) == 0:
        raise ValueError("EmptyAggregationChildrenWithoutExplicitSkip")
    if is_explicitly_skipped and len(children) == 0:
        skipped_sum = init_leaf_summary("Skipped", "Unknown", "Unverified")
        return AggregationResult("Skipped", "Unknown", "Unverified", (), skipped_sum)

    child_summaries = []
    agg_warnings = []
    for c in children:
        # Rules 3, 4 (Rule A), 5 strictly checked before accepting child
        if (c.cs, c.df) not in ALLOWED_49:
            raise ValueError(f"InvalidOrUnnormalizedChildEntry: ({c.cs}, {c.df})")
        if c.df == "Normal" and c.dv != "Valid":
            raise ValueError("NormalFindingRequiresValidDataValidity")
        if c.cs in NON_SUCCESS_CS and c.dv != "Unverified":
            raise ValueError("NonSuccessCollectionStatusRequiresUnverifiedValidity")

        if c.nested_summary is not None:
            # Recursive Rule 6..10 + R17-02 Constraints A..E
            validate_summary_cross_consistency(c.nested_summary, c.cs, c.df, c.dv)
            child_summaries.append(c.nested_summary)
        else:
            if c.cs == "Partial":
                raise ValueError("PartialChildRequiresNonNullNestedFailureSummary")
            child_summaries.append(init_leaf_summary(c.cs, c.df, c.dv))

        for w in c.warnings:
            if w not in agg_warnings:
                agg_warnings.append(w)

    merged = {field: sum(s[field] for s in child_summaries) for _, field in LEAF_CS_TO_COUNT_FIELD}
    merged["totalLeafCount"] = sum(s["totalLeafCount"] for s in child_summaries)
    merged["maxDiagnosticRank"] = max(s["maxDiagnosticRank"] for s in child_summaries)
    merged["maxDataValidityRank"] = max(s["maxDataValidityRank"] for s in child_summaries)

    agg_cs = children[0].cs
    for c in children[1:]:
        agg_cs = oplus(agg_cs, c.cs)

    agg_eff_rank = max(effective_rank(c.df, c.dv) for c in children)
    agg_df = RANK_TO_DF[agg_eff_rank]
    agg_dv = RANK_TO_DV[max(DV_RANK[c.dv] for c in children)]

    min_diag = min_req_diag_rank(merged)
    merged["hasMaskedFailureUnderHigherSeverity"] = (min_diag > 0) and (DF_BASE_RANK[agg_df] > min_diag)

    # Post-condition: output inductively satisfies Rules 3..10 + Constraints A..E and returns to 51 domain
    validate_summary_cross_consistency(merged, agg_cs, agg_df, agg_dv)
    return AggregationResult(agg_cs, agg_df, agg_dv, tuple(agg_warnings), merged)


def validate_scan_report_json(report: dict) -> int:
    """Strict ScanReportValidator simulation for deserialized JSON (retains Rules 3-10 + Rule A + R17-02 A-E)."""
    if not isinstance(report, dict) or report.get("schemaVersion") != "1.0":
        raise ValueError("InvalidScanReportSchema")

    validated_nodes = 0

    def walk(obj):
        nonlocal validated_nodes
        if isinstance(obj, dict):
            has_df = "diagnosticFinding" in obj
            has_cs = "collectionStatus" in obj
            has_dv = "validityStatus" in obj
            has_summary = "childFailureSummary" in obj and obj["childFailureSummary"] is not None

            # Enforce Rule A across any node carrying finding + validity (including sensors validityCheck)
            if has_df and has_dv:
                if obj["diagnosticFinding"] == "Normal" and obj["validityStatus"] != "Valid":
                    raise ValueError("NormalFindingRequiresValidDataValidity")
            if has_df and isinstance(obj.get("validityCheck"), dict) and "status" in obj["validityCheck"]:
                if obj["diagnosticFinding"] == "Normal" and obj["validityCheck"]["status"] != "Valid":
                    raise ValueError("NormalFindingRequiresValidDataValidity")

            if has_summary and not (has_cs and has_df and has_dv):
                raise ValueError("ChildFailureSummaryNodeMissingStatusAxes")

            if has_cs and has_df and has_dv:
                cs, df, dv = obj["collectionStatus"], obj["diagnosticFinding"], obj["validityStatus"]
                if not is_admissible_51(cs, df, dv):
                    raise ValueError(f"InvalidOrUnnormalizedChildEntry: ({cs}, {df}, {dv})")
                if has_summary:
                    validate_summary_cross_consistency(obj["childFailureSummary"], cs, df, dv)
                elif cs == "Partial":
                    raise ValueError("PartialChildRequiresNonNullNestedFailureSummary")
                validated_nodes += 1

            for v in obj.values():
                walk(v)
        elif isinstance(obj, list):
            for item in obj:
                walk(item)

    walk(report)
    return validated_nodes


# --- StatusNormalizer Contracts & R16 Two-Layer Non-Circular Predicates (Preserved Intact) ---

@dataclass(frozen=True)
class RawStatusInput:
    cs: str
    df: str
    dv: str


@dataclass(frozen=True)
class StatusNormalizationContext:
    source_type: Optional[str] = None
    reason_code: Optional[str] = None
    exception_category: Optional[str] = None
    record_count: Optional[int] = None
    is_query_empty: Optional[bool] = None
    data_validity_status: Optional[str] = None


@dataclass(frozen=True)
class NormalizationWarning:
    warning_code: str
    source_field: str
    reason_code: str
    source_origin: str
    message: str

    @property
    def dedup_key(self):
        return (self.warning_code, self.source_field, self.reason_code)


# Global unique P1..P24 mapping (R16-02: zero duplicate priorities)
GLOBAL_PRIORITY_MAP = {
    "EC-M1": 1,
    "EC-C1": 2,
    "EC-C2": 3,
    "EC-C3": 4,
    "EC-C4": 5,
    "EC-C5": 6,
    "EC-C6": 7,
    "EC-C7": 8,
    "EC-M2": 9,
    "EC-M3": 10,
    "EC-M4": 11,
    "EC-M5": 12,
    "EC-C8": 13,
    "EC-V1a": 14,
    "EC-V1b": 15,
    "EC-V1c": 16,
    "EC-V2a": 17,
    "EC-V2b": 18,
    "EC-V3_4": 19,
    "EC-V5": 20,
    "EC-V6": 21,
    "EC-V7_8": 22,
    "EC-V9": 23,
    "EC-Vagg": 24,
}

VALID_PURE_NAMES = (
    "EC-V1a",
    "EC-V1b",
    "EC-V1c",
    "EC-V2a",
    "EC-V2b",
    "EC-V3_4",
    "EC-V5",
    "EC-V6",
    "EC-V7_8",
    "EC-V9",
    "EC-Vagg",
)

CONFLICT_CODE_TO_CLASS = {
    "C1_OutOfEnumRange": "EC-C1",
    "C2_DataValidityMismatch": "EC-C1",
    "C3_NegativeRecordCount": "EC-C2",
    "C4a_EmptyQueryWithNonZeroRecordCount": "EC-C3",
    "C4b_NonEmptyQueryWithZeroRecordCount": "EC-C4",
    "C5a_EmptyWindowCounterConflict": "EC-C5",
    "C5b_CrossSourceReasonConflict": "EC-C6",
    "C5c_ReasonExceptionOrCounterMismatch": "EC-C7",
    "C5d_UncoveredOrCrossItemContextCombination": "EC-C8",
}


@dataclass(frozen=True)
class ContextValidationResult:
    state: str  # "Valid" | "Missing" | "Conflict"
    primary_class: str
    global_priority: int
    primary_conflict_code: Optional[str]
    secondary_conflict_reasons: tuple
    all_triggered_conflict_codes: tuple


@dataclass(frozen=True)
class StatusNormalizationResult:
    cs: str
    df: str
    dv: str
    original_dv: str
    warnings: tuple


def raw_c1_out_of_enum(ctx: StatusNormalizationContext) -> bool:
    return (
        (ctx.source_type is not None and ctx.source_type not in ALL_SOURCE_TYPES)
        or (ctx.reason_code is not None and ctx.reason_code not in REASON_CODES)
        or (ctx.exception_category is not None and ctx.exception_category not in EXCEPTION_CATEGORIES)
        or (ctx.data_validity_status is not None and ctx.data_validity_status not in DV_VALUES)
    )


def raw_c2_validity_mismatch(ctx: StatusNormalizationContext, origin_dv: str) -> bool:
    return (
        ctx.data_validity_status is not None
        and ctx.data_validity_status in DV_VALUES
        and ctx.data_validity_status != origin_dv
    )


def raw_c3_negative_count(ctx: StatusNormalizationContext) -> bool:
    return ctx.record_count is not None and ctx.record_count < 0


def raw_c4a_empty_with_nonzero(ctx: StatusNormalizationContext) -> bool:
    return ctx.is_query_empty is True and ctx.record_count is not None and ctx.record_count != 0


def raw_c4b_nonempty_with_zero(ctx: StatusNormalizationContext) -> bool:
    return ctx.is_query_empty is False and ctx.record_count is not None and ctx.record_count == 0


def raw_c5a_empty_window_counter(ctx: StatusNormalizationContext) -> bool:
    return ctx.reason_code == "NoMatchingEventsInQueryWindow" and (
        ctx.is_query_empty is False or (ctx.record_count is not None and ctx.record_count != 0)
    )


def raw_c5b_cross_source(ctx: StatusNormalizationContext) -> bool:
    st, rc, ec = ctx.source_type, ctx.reason_code, ctx.exception_category
    if st is None or st not in ALL_SOURCE_TYPES:
        return False
    if rc in ("NoMatchingEventsInQueryWindow", "EventLogRetentionTruncated") and st != "EventLog":
        return True
    if st == "EventLog" and (rc == "DataMissing" or ec == "NotFound"):
        return True
    if rc in REASON_CODES and rc != "None":
        if st == "Aggregate" and rc not in ("AggregatedNonSuccess", "PartialCollectionIncomplete"):
            return True
        if rc == "AggregatedNonSuccess" and st != "Aggregate":
            return True
    elif st == "Aggregate" and ec in EXCEPTION_CATEGORIES and ec != "None":
        return True
    return False


def raw_c5c_reason_exception_or_skipped(ctx: StatusNormalizationContext) -> bool:
    rc, ec = ctx.reason_code, ctx.exception_category
    if ec is not None and ec not in EXCEPTION_CATEGORIES:
        return False
    if rc == "NoMatchingEventsInQueryWindow" and ec not in (None, "None"):
        return True
    if rc == "EventLogRetentionTruncated" and ec not in (None, "None"):
        return True
    if rc == "DataMissing" and ec not in (None, "None", "NotFound"):
        return True
    if rc == "PartialCollectionIncomplete" and ec not in (None, "None"):
        return True
    if rc == "UnsupportedByTargetOrOs" and ec not in (None, "None", "UnsupportedPlatform"):
        return True
    if rc == "AccessDenied" and ec not in (None, "None", "AccessDenied"):
        return True
    if rc == "ExecutionErrorOrTimeout" and ec not in (None, "None", "Timeout", "ProcessCrash", "MalformedJson"):
        return True
    if rc == "StageSkippedByPhaseGate" and (
        ec not in (None, "None")
        or ctx.is_query_empty is False
        or (ctx.record_count is not None and ctx.record_count > 0)
    ):
        return True
    return False


def c_hard_any(ctx: StatusNormalizationContext, d: str) -> bool:
    return (
        raw_c1_out_of_enum(ctx)
        or raw_c2_validity_mismatch(ctx, d)
        or raw_c3_negative_count(ctx)
        or raw_c4a_empty_with_nonzero(ctx)
        or raw_c4b_nonempty_with_zero(ctx)
        or raw_c5a_empty_window_counter(ctx)
        or raw_c5b_cross_source(ctx)
        or raw_c5c_reason_exception_or_skipped(ctx)
    )


def missing_field_any(ctx: StatusNormalizationContext) -> bool:
    if ctx.source_type is None:
        return True
    if ctx.reason_code in (None, "None") and ctx.exception_category in (None, "None"):
        return True
    if ctx.reason_code == "NoMatchingEventsInQueryWindow" and (ctx.is_query_empty is None or ctx.record_count is None):
        return True
    if ctx.reason_code != "NoMatchingEventsInQueryWindow" and (ctx.is_query_empty is not None) != (ctx.record_count is not None):
        return True
    return False


# --- LAYER 1: Pure-Context Predicates (ZERO reference to target pair or Whitelist!) ---

def pure_ctx_base(c: Optional[StatusNormalizationContext], d: str) -> bool:
    return c is not None and not c_hard_any(c, d) and not missing_field_any(c)


def build_layer1_pure_context():
    def p_m1(c, d): return c is None

    def p_c1(c, d): return c is not None and (raw_c1_out_of_enum(c) or raw_c2_validity_mismatch(c, d))
    def p_c2(c, d): return c is not None and not p_c1(c, d) and raw_c3_negative_count(c)
    def p_c3(c, d): return c is not None and not p_c1(c, d) and not raw_c3_negative_count(c) and raw_c4a_empty_with_nonzero(c)
    def p_c4(c, d): return c is not None and not p_c1(c, d) and not raw_c3_negative_count(c) and not raw_c4a_empty_with_nonzero(c) and raw_c4b_nonempty_with_zero(c)
    def p_c5(c, d): return c is not None and not (p_c1(c, d) or raw_c3_negative_count(c) or raw_c4a_empty_with_nonzero(c) or raw_c4b_nonempty_with_zero(c)) and raw_c5a_empty_window_counter(c)
    def p_c6(c, d): return c is not None and not (p_c1(c, d) or raw_c3_negative_count(c) or raw_c4a_empty_with_nonzero(c) or raw_c4b_nonempty_with_zero(c) or raw_c5a_empty_window_counter(c)) and raw_c5b_cross_source(c)
    def p_c7(c, d): return c is not None and not (p_c1(c, d) or raw_c3_negative_count(c) or raw_c4a_empty_with_nonzero(c) or raw_c4b_nonempty_with_zero(c) or raw_c5a_empty_window_counter(c) or raw_c5b_cross_source(c)) and raw_c5c_reason_exception_or_skipped(c)

    def no_c_hard(c, d): return c is not None and not c_hard_any(c, d)

    def p_m2(c, d): return no_c_hard(c, d) and c.source_type is None
    def p_m3(c, d): return no_c_hard(c, d) and c.source_type is not None and c.reason_code in (None, "None") and c.exception_category in (None, "None")
    def p_m4(c, d): return no_c_hard(c, d) and c.source_type is not None and c.reason_code == "NoMatchingEventsInQueryWindow" and (c.is_query_empty is None or c.record_count is None)
    def p_m5(c, d): return no_c_hard(c, d) and c.source_type is not None and not (c.reason_code in (None, "None") and c.exception_category in (None, "None")) and c.reason_code != "NoMatchingEventsInQueryWindow" and ((c.is_query_empty is not None) != (c.record_count is not None))

    def pv_v1a(c, d): return pure_ctx_base(c, d) and c.source_type == "EventLog" and c.reason_code == "NoMatchingEventsInQueryWindow" and c.exception_category in (None, "None") and c.is_query_empty is True and c.record_count == 0
    def pv_v1b(c, d): return pure_ctx_base(c, d) and c.source_type == "EventLog" and c.reason_code == "EventLogRetentionTruncated" and c.exception_category in (None, "None")
    def pv_v1c(c, d): return pure_ctx_base(c, d) and c.source_type in CONCRETE_NON_EVENT_SOURCES and c.reason_code == "DataMissing" and c.exception_category in (None, "None")
    def pv_v5(c, d): return pure_ctx_base(c, d) and c.source_type in CONCRETE_NON_EVENT_SOURCES and c.reason_code in (None, "None", "DataMissing") and c.exception_category == "NotFound"
    def pv_v2a(c, d): return pure_ctx_base(c, d) and c.source_type in ALL_SOURCE_TYPES and c.reason_code == "PartialCollectionIncomplete" and c.exception_category in (None, "None") and d in ("Valid", "Unverified")
    def pv_v2b(c, d): return pure_ctx_base(c, d) and c.source_type in ALL_SOURCE_TYPES and c.reason_code == "PartialCollectionIncomplete" and c.exception_category in (None, "None") and d in ("Suspect", "OutOfRange", "Stale")
    def pv_v3_4(c, d): return pure_ctx_base(c, d) and c.source_type in CONCRETE_SOURCES and ((c.reason_code == "UnsupportedByTargetOrOs" and c.exception_category in (None, "None", "UnsupportedPlatform")) or (c.reason_code in (None, "None") and c.exception_category == "UnsupportedPlatform"))
    def pv_v6(c, d): return pure_ctx_base(c, d) and c.source_type in CONCRETE_SOURCES and ((c.reason_code == "AccessDenied" and c.exception_category in (None, "None", "AccessDenied")) or (c.reason_code in (None, "None") and c.exception_category == "AccessDenied"))
    def pv_v7_8(c, d): return pure_ctx_base(c, d) and c.source_type in CONCRETE_SOURCES and ((c.reason_code == "ExecutionErrorOrTimeout" and c.exception_category in (None, "None", "Timeout", "ProcessCrash", "MalformedJson")) or (c.reason_code in (None, "None") and c.exception_category in ("Timeout", "ProcessCrash", "MalformedJson")))
    def pv_v9(c, d): return pure_ctx_base(c, d) and c.source_type in CONCRETE_SOURCES and c.reason_code == "StageSkippedByPhaseGate" and c.exception_category in (None, "None") and (c.is_query_empty is None or (c.is_query_empty is True and c.record_count == 0))
    def pv_vagg(c, d): return pure_ctx_base(c, d) and c.source_type == "Aggregate" and c.reason_code == "AggregatedNonSuccess"

    non_valid = {
        "EC-M1": p_m1,
        "EC-C1": p_c1, "EC-C2": p_c2, "EC-C3": p_c3, "EC-C4": p_c4,
        "EC-C5": p_c5, "EC-C6": p_c6, "EC-C7": p_c7,
        "EC-M2": p_m2, "EC-M3": p_m3, "EC-M4": p_m4, "EC-M5": p_m5,
    }
    pure_valid = {
        "EC-V1a": pv_v1a, "EC-V1b": pv_v1b, "EC-V1c": pv_v1c,
        "EC-V2a": pv_v2a, "EC-V2b": pv_v2b, "EC-V3_4": pv_v3_4,
        "EC-V5": pv_v5, "EC-V6": pv_v6, "EC-V7_8": pv_v7_8,
        "EC-V9": pv_v9, "EC-Vagg": pv_vagg,
    }
    all_23 = dict(non_valid)
    all_23.update(pure_valid)
    return non_valid, pure_valid, all_23


NON_VALID_12, PURE_CTX_VALID_11, PURE_CTX_23 = build_layer1_pure_context()


def whitelist_match(pair: tuple, v_name: str, ctx: Optional[StatusNormalizationContext]) -> bool:
    if ctx is None:
        return False
    ec = ctx.exception_category
    if pair == ("Success", "Unavailable"):
        return v_name in ("EC-V1a", "EC-V1b", "EC-V1c", "EC-V5")
    if pair == ("Partial", "Normal"):
        return v_name in ("EC-V2a", "EC-V2b") or (v_name == "EC-Vagg" and ec in (None, "None"))
    if pair in (("Unsupported", "Unavailable"), ("Unsupported", "Unknown")):
        return v_name == "EC-V3_4" or (v_name == "EC-Vagg" and ec in (None, "None", "UnsupportedPlatform"))
    if pair == ("Unavailable", "Unknown"):
        return v_name in ("EC-V1c", "EC-V5") or (v_name == "EC-Vagg" and ec in (None, "None", "NotFound"))
    if pair == ("PermissionDenied", "Unknown"):
        return v_name == "EC-V6" or (v_name == "EC-Vagg" and ec in (None, "None", "AccessDenied"))
    if pair in (("Failed", "Unavailable"), ("Failed", "Unknown")):
        return v_name == "EC-V7_8" or (v_name == "EC-Vagg" and ec in (None, "None", "Timeout", "ProcessCrash", "MalformedJson"))
    if pair == ("Skipped", "Unavailable"):
        return v_name == "EC-V9" or (v_name == "EC-Vagg" and ec in (None, "None"))
    return False


def build_layer2_joint_24():
    joint = {}
    for name, fn in NON_VALID_12.items():
        joint[name] = (lambda f: (lambda pair, c, d: f(c, d)))(fn)

    def p_c8(pair, c, d):
        return any(PURE_CTX_VALID_11[v](c, d) and not whitelist_match(pair, v, c) for v in VALID_PURE_NAMES)

    joint["EC-C8"] = p_c8
    for v in VALID_PURE_NAMES:
        joint[v] = (lambda vn, pf: (lambda pair, c, d: pf(c, d) and whitelist_match(pair, vn, c)))(v, PURE_CTX_VALID_11[v])
    return {k: joint[k] for k in sorted(joint.keys(), key=lambda x: GLOBAL_PRIORITY_MAP[x])}


JOINT_24_PREDS = build_layer2_joint_24()


def semantic_pure_intent(ctx: StatusNormalizationContext, d: str) -> Optional[str]:
    if raw_c1_out_of_enum(ctx):
        return None
    if raw_c5a_empty_window_counter(ctx) or raw_c5b_cross_source(ctx) or raw_c5c_reason_exception_or_skipped(ctx):
        return None
    if missing_field_any(ctx):
        return None
    normalized_probe = StatusNormalizationContext(
        ctx.source_type, ctx.reason_code, ctx.exception_category,
        0 if ctx.reason_code in ("NoMatchingEventsInQueryWindow", "StageSkippedByPhaseGate") else None,
        True if ctx.reason_code in ("NoMatchingEventsInQueryWindow", "StageSkippedByPhaseGate") else None,
        d,
    )
    for v in VALID_PURE_NAMES:
        if PURE_CTX_VALID_11[v](normalized_probe, d):
            return v
    return None


def validate_context(
    raw_cs: str,
    raw_df: str,
    preserved_origin_dv: str,
    ctx: Optional[StatusNormalizationContext],
    check_target_whitelist: bool = True,
) -> ContextValidationResult:
    if ctx is None:
        return ContextValidationResult("Missing", "EC-M1", GLOBAL_PRIORITY_MAP["EC-M1"], None, (), ())

    pair = (raw_cs, raw_df)
    triggered = []
    if raw_c1_out_of_enum(ctx):
        triggered.append("C1_OutOfEnumRange")
    if raw_c2_validity_mismatch(ctx, preserved_origin_dv):
        triggered.append("C2_DataValidityMismatch")
    if raw_c3_negative_count(ctx):
        triggered.append("C3_NegativeRecordCount")
    if raw_c4a_empty_with_nonzero(ctx):
        triggered.append("C4a_EmptyQueryWithNonZeroRecordCount")
    if raw_c4b_nonempty_with_zero(ctx):
        triggered.append("C4b_NonEmptyQueryWithZeroRecordCount")
    if raw_c5a_empty_window_counter(ctx):
        triggered.append("C5a_EmptyWindowCounterConflict")
    if raw_c5b_cross_source(ctx):
        triggered.append("C5b_CrossSourceReasonConflict")
    if raw_c5c_reason_exception_or_skipped(ctx):
        triggered.append("C5c_ReasonExceptionOrCounterMismatch")

    if triggered:
        if check_target_whitelist and pair in MUST_NORMALIZE_49:
            intent = semantic_pure_intent(ctx, preserved_origin_dv)
            if intent is not None and not whitelist_match(pair, intent, ctx):
                triggered.append("C5d_UncoveredOrCrossItemContextCombination")
        primary_code = triggered[0]
        primary_cls = CONFLICT_CODE_TO_CLASS[primary_code]
        return ContextValidationResult(
            "Conflict", primary_cls, GLOBAL_PRIORITY_MAP[primary_cls], primary_code,
            tuple(triggered[1:]), tuple(triggered),
        )

    for m_cls in ("EC-M2", "EC-M3", "EC-M4", "EC-M5"):
        if PURE_CTX_23[m_cls](ctx, preserved_origin_dv):
            return ContextValidationResult("Missing", m_cls, GLOBAL_PRIORITY_MAP[m_cls], None, (), ())

    matched_v = None
    for v_cls in VALID_PURE_NAMES:
        if PURE_CTX_VALID_11[v_cls](ctx, preserved_origin_dv):
            matched_v = v_cls
            break
    assert matched_v is not None, f"Unclassified ctx: {ctx}"

    if check_target_whitelist and pair in MUST_NORMALIZE_49 and not whitelist_match(pair, matched_v, ctx):
        return ContextValidationResult(
            "Conflict", "EC-C8", GLOBAL_PRIORITY_MAP["EC-C8"],
            "C5d_UncoveredOrCrossItemContextCombination", (),
            ("C5d_UncoveredOrCrossItemContextCombination",),
        )

    return ContextValidationResult("Valid", matched_v, GLOBAL_PRIORITY_MAP[matched_v], None, (), ())


def merge_warnings(existing: tuple, incoming_specs: list, source_origin: str) -> tuple:
    seen = {}
    ordered = []
    for w in existing:
        if w.dedup_key not in seen:
            seen[w.dedup_key] = w
            ordered.append(w)
    for wc, sf, rc, msg in incoming_specs:
        key = (wc, sf, rc)
        if key not in seen:
            w = NormalizationWarning(wc, sf, rc, source_origin, msg)
            seen[key] = w
            ordered.append(w)
    return tuple(ordered)


def normalize_impl(
    raw_cs: str,
    raw_df: str,
    raw_dv: str,
    preserved_origin_dv: str,
    ctx: Optional[StatusNormalizationContext],
    existing_warnings: tuple,
    source_origin: str,
) -> StatusNormalizationResult:
    cv = validate_context(raw_cs, raw_df, preserved_origin_dv, ctx, check_target_whitelist=(raw_cs, raw_df) in MUST_NORMALIZE_49)
    w_specs = []
    if cv.state == "Missing":
        w_specs.append(("NormalizationContextMissing", "Context", cv.primary_class, f"Context missing ({cv.primary_class}, P{cv.global_priority})"))
    elif cv.state == "Conflict":
        w_specs.append(("NormalizationContextConflict", "Context", cv.primary_conflict_code, f"Primary conflict {cv.primary_conflict_code} ({cv.primary_class}, P{cv.global_priority})"))
        for sec in cv.secondary_conflict_reasons:
            w_specs.append(("NormalizationContextSecondaryConflict", "Context", sec, f"Secondary conflict {sec} preserved"))

    if is_admissible_51(raw_cs, raw_df, raw_dv):
        cs_out, df_out, dv_out = raw_cs, raw_df, raw_dv
    elif raw_cs == "Success" and raw_df == "Normal" and raw_dv != "Valid":
        if raw_dv in ("Suspect", "OutOfRange", "Stale"):
            cs_out, df_out, dv_out = "Success", "Warning", raw_dv
            w_specs.append(("ValidityAnomalyNormalizedToWarning", "DiagnosticFinding", raw_dv, "Suspect/OutOfRange/Stale Normal -> Warning"))
        else:
            cs_out, df_out, dv_out = "Success", "Unknown", "Unverified"
            w_specs.append(("UnverifiedDataNormalizedToUnknown", "DiagnosticFinding", "Unverified", "Unverified Normal -> Unknown"))
    elif (raw_cs, raw_df) in MUST_NORMALIZE_49:
        pair = (raw_cs, raw_df)
        ec_val = ctx.exception_category if (ctx is not None and cv.primary_conflict_code != "C1_OutOfEnumRange") else None
        if pair == ("Success", "Unavailable"):
            if cv.state == "Valid" and ctx.source_type == "EventLog":
                cs_out, df_out, dv_out = "Success", "Unknown", raw_dv
                w_specs.append(("Branch1A_EmptyOrTruncatedEventLog", "CollectionStatus", ctx.reason_code or "None", "EventLog empty/truncated -> Unknown"))
            elif cv.state == "Valid":
                cs_out, df_out, dv_out = "Unavailable", "Unavailable", "Unverified"
                w_specs.append(("Branch1B_MissingNonEventSource", "CollectionStatus", ctx.reason_code or (ctx.exception_category or "None"), "Non-EventLog data missing -> Unavailable"))
            elif cv.state == "Conflict" and ec_val == "AccessDenied":
                cs_out, df_out, dv_out = "PermissionDenied", "Unavailable", "Unverified"
            elif cv.state == "Conflict" and ec_val in ("Timeout", "ProcessCrash", "MalformedJson"):
                cs_out, df_out, dv_out = "Failed", "CollectionFailed", "Unverified"
            else:
                cs_out, df_out, dv_out = "Success", "Unknown", raw_dv
        elif pair == ("Partial", "Normal"):
            if raw_dv in ("Suspect", "OutOfRange", "Stale"):
                cs_out, df_out, dv_out = "Partial", "Warning", raw_dv
                w_specs.append(("PartialNormalWithValidityAnomalyToWarning", "DiagnosticFinding", raw_dv, "Partial+Normal with anomaly -> Warning"))
            else:
                cs_out, df_out, dv_out = "Partial", "Unknown", raw_dv
                w_specs.append(("NormalizedPartialNormalToUnknown", "DiagnosticFinding", raw_dv, "Partial+Normal -> Unknown"))
        elif pair in (("Unsupported", "Unavailable"), ("Unsupported", "Unknown")):
            cs_out, df_out, dv_out = ("Failed", "CollectionFailed", "Unverified") if cv.state == "Conflict" else ("Unsupported", "Unsupported", "Unverified")
        elif pair == ("Unavailable", "Unknown"):
            cs_out, df_out, dv_out = ("Failed", "CollectionFailed", "Unverified") if cv.state == "Conflict" else ("Unavailable", "Unavailable", "Unverified")
        elif pair == ("PermissionDenied", "Unknown"):
            cs_out, df_out, dv_out = ("Failed", "CollectionFailed", "Unverified") if cv.state == "Conflict" else ("PermissionDenied", "Unavailable", "Unverified")
        elif pair in (("Failed", "Unavailable"), ("Failed", "Unknown")):
            cs_out, df_out, dv_out = "Failed", "CollectionFailed", "Unverified"
        elif pair == ("Skipped", "Unavailable"):
            cs_out, df_out, dv_out = ("Failed", "CollectionFailed", "Unverified") if cv.state == "Conflict" else ("Skipped", "Unknown", "Unverified")
    elif (raw_cs, raw_df) in FORBIDDEN_49:
        if raw_cs == "Success":
            cs_out, df_out, dv_out = ("Failed", "CollectionFailed", "Unverified") if raw_df == "CollectionFailed" else ("Unsupported", "Unsupported", "Unverified")
            w_specs.append(("ContractViolation_ForbiddenSuccessCombination", "DiagnosticFinding", raw_df, "Forbidden Success combination"))
        elif raw_cs == "Unsupported":
            cs_out, df_out, dv_out = "Unsupported", "Unsupported", "Unverified"
            w_specs.append(("ContractViolation_ForbiddenUnsupportedCombination", "DiagnosticFinding", raw_df, "Forbidden Unsupported combination"))
        elif raw_cs == "Unavailable":
            cs_out, df_out, dv_out = "Unavailable", "Unavailable", "Unverified"
            w_specs.append(("ContractViolation_ForbiddenUnavailableCombination", "DiagnosticFinding", raw_df, "Forbidden Unavailable combination"))
        elif raw_cs == "PermissionDenied":
            cs_out, df_out, dv_out = "PermissionDenied", "Unavailable", "Unverified"
            w_specs.append(("ContractViolation_ForbiddenPermissionDeniedCombination", "DiagnosticFinding", raw_df, "Forbidden PermissionDenied combination"))
        elif raw_cs == "Failed":
            cs_out, df_out, dv_out = "Failed", "CollectionFailed", "Unverified"
            w_specs.append(("ContractViolation_ForbiddenFailedCombination", "DiagnosticFinding", raw_df, "Forbidden Failed combination"))
        else:
            cs_out, df_out, dv_out = "Skipped", "Unknown", "Unverified"
            w_specs.append(("ContractViolation_ForbiddenSkippedCombination", "DiagnosticFinding", raw_df, "Forbidden Skipped combination"))
    else:
        cs_out, df_out, dv_out = raw_cs, raw_df, "Unverified"
        w_specs.append(("NonSuccessRawValidityNormalizedToUnverified", "DataValidityStatus", raw_dv, f"Non-success validity {raw_dv} normalized to Unverified"))

    if cs_out in NON_SUCCESS_CS and source_origin == "InitialNormalization":
        w_specs.append(("NonSuccessRawValidityPreserved", "DataValidityStatus", preserved_origin_dv, f"Preserved {preserved_origin_dv}"))
        if preserved_origin_dv in ("Suspect", "OutOfRange", "Stale"):
            w_specs.append(("RawValidityAnomalyObservedInNonSuccessInput", "DataValidityStatus", preserved_origin_dv, f"Anomaly {preserved_origin_dv} preserved"))

    assert is_admissible_51(cs_out, df_out, dv_out)
    assert not (df_out == "Normal" and dv_out != "Valid")
    merged = merge_warnings(existing_warnings, w_specs, source_origin)
    return StatusNormalizationResult(cs_out, df_out, dv_out, preserved_origin_dv, merged)


def normalize_raw(raw: RawStatusInput, ctx: Optional[StatusNormalizationContext] = None) -> StatusNormalizationResult:
    return normalize_impl(raw.cs, raw.df, raw.dv, raw.dv, ctx, (), "InitialNormalization")


def normalize_existing(existing: StatusNormalizationResult, ctx: Optional[StatusNormalizationContext] = None) -> StatusNormalizationResult:
    return normalize_impl(existing.cs, existing.df, existing.dv, existing.original_dv, ctx, existing.warnings, "ReNormalization")


def make_24_canonical_contexts(raw_dv: str):
    mismatch_dv = "Valid" if raw_dv != "Valid" else "Suspect"
    return {
        "EC-M1": None,
        "EC-C1": StatusNormalizationContext("Driver", "UnsupportedByTargetOrOs", "None", None, None, mismatch_dv),
        "EC-C2": StatusNormalizationContext("Driver", "DataMissing", "None", -1, None, raw_dv),
        "EC-C3": StatusNormalizationContext("EventLog", "EventLogRetentionTruncated", "None", 4, True, raw_dv),
        "EC-C4": StatusNormalizationContext("EventLog", "EventLogRetentionTruncated", "None", 0, False, raw_dv),
        "EC-C5": StatusNormalizationContext("EventLog", "NoMatchingEventsInQueryWindow", "None", 15, False, raw_dv),
        "EC-C6": StatusNormalizationContext("PnpDevice", "NoMatchingEventsInQueryWindow", "None", 0, True, raw_dv),
        "EC-C7": StatusNormalizationContext("EventLog", "NoMatchingEventsInQueryWindow", "ProcessCrash", 0, True, raw_dv),
        "EC-M2": StatusNormalizationContext(None, "DataMissing", "None", None, None, raw_dv),
        "EC-M3": StatusNormalizationContext("PnpDevice", "None", "None", None, None, raw_dv),
        "EC-M4": StatusNormalizationContext("EventLog", "NoMatchingEventsInQueryWindow", "None", None, True, raw_dv),
        "EC-M5": StatusNormalizationContext("Driver", "DataMissing", "None", 5, None, raw_dv),
        "EC-C8": StatusNormalizationContext("PnpDevice", "DataMissing", "None", None, None, raw_dv),
        "EC-V1a": StatusNormalizationContext("EventLog", "NoMatchingEventsInQueryWindow", "None", 0, True, raw_dv),
        "EC-V1b": StatusNormalizationContext("EventLog", "EventLogRetentionTruncated", "None", 12, False, raw_dv),
        "EC-V1c": StatusNormalizationContext("PnpDevice", "DataMissing", "None", None, None, raw_dv),
        "EC-V2a": StatusNormalizationContext("Sensor", "PartialCollectionIncomplete", "None", None, None, raw_dv),
        "EC-V2b": StatusNormalizationContext("StorageHealth", "PartialCollectionIncomplete", "None", 3, False, raw_dv),
        "EC-V3_4": StatusNormalizationContext("Driver", "UnsupportedByTargetOrOs", "UnsupportedPlatform", None, None, raw_dv),
        "EC-V5": StatusNormalizationContext("HardwareInventory", "DataMissing", "NotFound", None, None, raw_dv),
        "EC-V6": StatusNormalizationContext("InterfaceAndBus", "AccessDenied", "AccessDenied", None, None, raw_dv),
        "EC-V7_8": StatusNormalizationContext("Sensor", "ExecutionErrorOrTimeout", "Timeout", None, None, raw_dv),
        "EC-V9": StatusNormalizationContext("Driver", "StageSkippedByPhaseGate", "None", 0, True, raw_dv),
        "EC-Vagg": StatusNormalizationContext("Aggregate", "AggregatedNonSuccess", "None", None, None, raw_dv),
    }


# --- Verification Suites ---

def run_r17_01_oplus_verification():
    assert len(EXPECTED_OPLUS_49_TABLE) == 49
    for (a, b), expected in EXPECTED_OPLUS_49_TABLE.items():
        actual = oplus(a, b)
        assert actual == expected, f"49-table mismatch: oplus({a}, {b})={actual}, expected={expected}"

    # All 5 non-success statuses -> 20 ordered pairs (10 unordered pairs)
    non_succ_order = ["Failed", "PermissionDenied", "Unavailable", "Unsupported", "Skipped"]
    checked_pairs = []
    for a in non_succ_order:
        for b in non_succ_order:
            if a != b:
                expected = a if NON_SUCCESS_RANK[a] > NON_SUCCESS_RANK[b] else b
                actual = oplus(a, b)
                assert actual == expected, f"Non-success mix mismatch: oplus({a}, {b})={actual}, expected={expected}"
                checked_pairs.append(f"{a}+{b}={actual}")
    assert len(checked_pairs) == 20

    # Explicit representative assertions from REV-TASK-0001-R16 & brief
    assert oplus("Unavailable", "Unsupported") == "Unavailable" and oplus("Unsupported", "Unavailable") == "Unavailable"
    assert oplus("PermissionDenied", "Skipped") == "PermissionDenied" and oplus("Skipped", "PermissionDenied") == "PermissionDenied"
    assert oplus("Unsupported", "Skipped") == "Unsupported" and oplus("Skipped", "Unsupported") == "Unsupported"
    assert oplus("PermissionDenied", "Unavailable") == "PermissionDenied"
    assert oplus("PermissionDenied", "Unsupported") == "PermissionDenied"
    assert oplus("Unavailable", "Skipped") == "Unavailable"
    for low in ("PermissionDenied", "Unavailable", "Unsupported", "Skipped"):
        assert oplus("Failed", low) == "Failed" and oplus(low, "Failed") == "Failed"

    # Full 343 (7^3) semilattice checks with fixed oplus
    triples = 0
    for a in CS_VALUES:
        assert oplus(a, a) == a
        for b in CS_VALUES:
            assert oplus(a, b) == oplus(b, a)
            assert oplus(a, b) in CS_VALUES
            for c in CS_VALUES:
                assert oplus(oplus(a, b), c) == oplus(a, oplus(b, c))
                triples += 1
    assert triples == 343

    # ChildFailureSummary count-folding verification (must NEVER mis-fold mixed non-success into Failed!)
    def mk_counts(succ=0, fail=0, pd=0, unavail=0, unsupp=0, skip=0):
        return {
            "successCount": succ, "failedCount": fail, "permissionDeniedCount": pd,
            "unavailableCount": unavail, "unsupportedCount": unsupp, "skippedCount": skip,
        }

    assert recompute_cs_from_counts(mk_counts(unavail=1, unsupp=1)) == "Unavailable"
    assert recompute_cs_from_counts(mk_counts(pd=1, skip=1)) == "PermissionDenied"
    assert recompute_cs_from_counts(mk_counts(unsupp=2, skip=3)) == "Unsupported"
    assert recompute_cs_from_counts(mk_counts(pd=1, unavail=1, unsupp=1, skip=1)) == "PermissionDenied"
    assert recompute_cs_from_counts(mk_counts(succ=1, unsupp=1, skip=1)) == "Partial"
    assert recompute_cs_from_counts(mk_counts(fail=1, pd=1, unavail=1, unsupp=1, skip=1)) == "Failed"

    print("[PASS] R17-01A Expected 49-Cell Truth Table Verification: 49/49 cells match EXPECTED_OPLUS_49_TABLE identically.")
    print("[PASS] R17-01B Non-Success 20 Ordered Pairs Verification: all 20 mixed pairs (10 unordered) passed "
          "(Unavailable⊕Unsupported=Unavailable, PermissionDenied⊕Skipped=PermissionDenied, Unsupported⊕Skipped=Unsupported).")
    print(f"[PASS] R17-01C 343 Semilattice Triples & Summary Folding: {triples}/343 triples (idempotent/commutative/associative/closed) & 6 mixed count-fold checks passed.")


def assert_rejected(fn, label: str, rejected_log: list):
    try:
        fn()
    except ValueError as ex:
        rejected_log.append(f"{label} -> REJECTED ({ex})")
        return
    raise AssertionError(f"Negative test {label} FAILED to reject forged input!")


def make_synthetic_report_shell(cat_cs, cat_df, cat_dv, cat_summary: dict) -> dict:
    return {
        "schemaVersion": "1.0",
        "scanId": "00000000-0000-4000-8000-000000000017",
        "categories": [
            {
                "id": "synthetic-neg-check",
                "name": "Synthetic Negative Verification Category",
                "collectionStatus": cat_cs,
                "diagnosticFinding": cat_df,
                "validityStatus": cat_dv,
                "childFailureSummary": cat_summary,
            }
        ],
    }


def run_r17_02_summary_and_recursion_suite():
    # 1. Verify all 6-leaf InitLeafSummary dual-rank contributions & 0..4 ValidityRank preservation
    leaf_samples = [
        ("Success", "Normal", "Valid", 0, 0),
        ("Success", "Unknown", "Valid", 1, 0),
        ("Success", "Unknown", "Stale", 5, 2),
        ("Success", "Warning", "Suspect", 5, 3),
        ("Success", "Abnormal", "OutOfRange", 6, 4),
        ("Skipped", "Unknown", "Unverified", 1, 1),
        ("Unsupported", "Unsupported", "Unverified", 2, 1),
        ("Unavailable", "Unavailable", "Unverified", 3, 1),
        ("PermissionDenied", "Unavailable", "Unverified", 3, 1),
        ("Failed", "CollectionFailed", "Unverified", 4, 1),
    ]
    for cs, df, dv, exp_mdr, exp_mvr in leaf_samples:
        ls = init_leaf_summary(cs, df, dv)
        assert ls["maxDiagnosticRank"] == exp_mdr and ls["maxDataValidityRank"] == exp_mvr
        single_agg = aggregate_children([ChildEntry(cs, df, dv)])
        assert single_agg.summary["maxDiagnosticRank"] == exp_mdr and single_agg.summary["maxDataValidityRank"] == exp_mvr
        if (cs, df, dv) == ("Success", "Unknown", "Stale"):
            assert single_agg.df == "Warning"  # EffectiveRank promotes Stale(2) -> Warning(5) so outer satisfies Constraint E!
    print(f"[PASS] R17-02A Six-Leaf Dual-Rank Floor & 0..4 ValidityRank Total Order: {len(leaf_samples)} canonical leaf entries & single-leaf rollups validated across Constraints A..E.")

    # 2. All 6 Forged Summary Negative Tests (object layer + JSON deserialization)
    rejected_log = []

    def s_dict(succ=0, fail=0, pd=0, unavail=0, unsupp=0, skip=0, total=1, mdr=0, mvr=0, masked=False):
        return {
            "successCount": succ, "failedCount": fail, "permissionDeniedCount": pd,
            "unavailableCount": unavail, "unsupportedCount": unsupp, "skippedCount": skip,
            "totalLeafCount": total, "maxDiagnosticRank": mdr, "maxDataValidityRank": mvr,
            "hasMaskedFailureUnderHigherSeverity": masked,
        }

    # Neg #1: Exact REV-TASK-0001-R16 Skipped counterexample
    neg1 = s_dict(skip=1, total=1, mdr=0, mvr=0)
    assert_rejected(lambda: validate_summary_cross_consistency(neg1, "Skipped", "Unknown", "Unverified"),
                    "Neg#1(R16-AUDIT-02 Exact Skipped mdr=0,mvr=0)", rejected_log)

    # Neg #2: Skipped forged mdr=0 only (mvr=1)
    neg2 = s_dict(skip=1, total=1, mdr=0, mvr=1)
    assert_rejected(lambda: validate_summary_cross_consistency(neg2, "Skipped", "Unknown", "Unverified"),
                    "Neg#2(Skipped mdr=0,mvr=1)", rejected_log)

    # Neg #3: Skipped forged mvr=0 only (mdr=1)
    neg3 = s_dict(skip=1, total=1, mdr=1, mvr=0)
    assert_rejected(lambda: validate_summary_cross_consistency(neg3, "Skipped", "Unknown", "Unverified"),
                    "Neg#3(Skipped mdr=1,mvr=0)", rejected_log)

    # Neg #4: Mixed Success + Unsupported forged mvr=0
    neg4 = s_dict(succ=1, unsupp=1, total=2, mdr=2, mvr=0)
    assert_rejected(lambda: validate_summary_cross_consistency(neg4, "Partial", "Unsupported", "Unverified"),
                    "Neg#4(Success+Unsupported mvr=0)", rejected_log)

    # Neg #5: Mixed Success + PermissionDenied forged mdr=2 < 3
    neg5 = s_dict(succ=1, pd=1, total=2, mdr=2, mvr=1)
    assert_rejected(lambda: validate_summary_cross_consistency(neg5, "Partial", "Unavailable", "Unverified"),
                    "Neg#5(Success+PermissionDenied mdr=2<3)", rejected_log)

    # Neg #6: JSON Deserialization (ScanReportValidator) across forged summaries, Rule A, missing field, bool-as-int, and R17-01 mis-folded Failed
    json_neg_cases = [
        ("Neg#6a(JSON Exact R16 Skipped Counterexample)",
         json.dumps(make_synthetic_report_shell("Skipped", "Unknown", "Unverified", neg1))),
        ("Neg#6b(JSON Mixed Success+Unsupported mvr=0)",
         json.dumps(make_synthetic_report_shell("Partial", "Unsupported", "Unverified", neg4))),
        ("Neg#6c(JSON Mixed Unavailable+Unsupported mis-folded outer=Failed)",
         json.dumps(make_synthetic_report_shell("Failed", "CollectionFailed", "Unverified", s_dict(unavail=1, unsupp=1, total=2, mdr=3, mvr=1)))),
        ("Neg#6d(JSON Missing maxDataValidityRank)",
         json.dumps(make_synthetic_report_shell("Partial", "Unavailable", "Unverified", {k: v for k, v in s_dict(succ=1, pd=1, total=2, mdr=3, mvr=1).items() if k != "maxDataValidityRank"}))),
        ("Neg#6e(JSON Bool Pretending To Be Int maxDiagnosticRank=True)",
         json.dumps(make_synthetic_report_shell("Skipped", "Unknown", "Unverified", s_dict(skip=1, total=1, mdr=True, mvr=1)))),
        ("Neg#6f(JSON Rule A Normal+Suspect Violation)",
         json.dumps({"schemaVersion": "1.0", "scanId": "00000000-0000-4000-8000-000000000017", "categories": [{"id": "c1", "collectionStatus": "Success", "diagnosticFinding": "Normal", "validityStatus": "Suspect"}]})),
    ]
    for lbl, raw_json in json_neg_cases:
        parsed = json.loads(raw_json)
        assert_rejected(lambda p=parsed: validate_scan_report_json(p), lbl, rejected_log)

    # Neg #7: Constraint C violation (Suspect mvr=3 requires mdr>=5, forged mdr=2)
    neg7 = s_dict(succ=1, total=1, mdr=2, mvr=3)
    assert_rejected(lambda: validate_summary_cross_consistency(neg7, "Success", "Warning", "Suspect"),
                    "Neg#7(Constraint C: Suspect mvr=3 with mdr=2<5)", rejected_log)

    # Neg #8: Constraint D / C violation (Success all-zero mdr=0 with non-zero mvr=1)
    neg8 = s_dict(succ=1, total=1, mdr=0, mvr=1)
    assert_rejected(lambda: validate_summary_cross_consistency(neg8, "Success", "Warning", "Unverified"),
                    "Neg#8(Constraint C/D: mdr=0 with mvr=1)", rejected_log)

    # Neg #9: Constraint E outer BaseRank(Unknown)=1 < mdr=5 on node carrying summary (Success+Unknown+Stale)
    neg9 = s_dict(succ=1, total=1, mdr=5, mvr=2)
    assert_rejected(lambda: validate_summary_cross_consistency(neg9, "Success", "Unknown", "Stale"),
                    "Neg#9(Constraint E: outer Unknown(1) < mdr=5)", rejected_log)

    # Empty / conflicting skip / Partial without summary / Rule A object entry checks retained intact
    assert_rejected(lambda: aggregate_children([], is_explicitly_skipped=False), "Rule1(EmptyWithoutExplicitSkip)", rejected_log)
    assert_rejected(lambda: aggregate_children([ChildEntry("Success", "Normal", "Valid")], is_explicitly_skipped=True), "Rule2(ExplicitSkipWithChildren)", rejected_log)
    assert_rejected(lambda: aggregate_children([ChildEntry("Partial", "Unknown", "Unverified", nested_summary=None)]), "Rule6(PartialWithoutSummary)", rejected_log)
    assert_rejected(lambda: init_leaf_summary("Success", "Normal", "Suspect"), "Rule4(RuleA DirectLeaf Normal+Suspect)", rejected_log)
    assert_rejected(lambda: aggregate_children([ChildEntry("Unavailable", "Unavailable", "Valid")]), "Rule5(NonSuccessWithoutUnverified)", rejected_log)

    print(f"[PASS] R17-02B Negative Forged Summary & Deserialization Suite ({len(rejected_log)} malicious/invalid vectors ALL rejected):")
    for msg in rejected_log:
        print(f"       - {msg}")

    # 3. L2-L4 Multi-Layer Recursive Mixed Aggregation & Flat Equivalence (all 6 leaf CS + 0..4 Validities)
    all_leaves = [
        ChildEntry("Success", "Normal", "Valid", ("w_ok",)),
        ChildEntry("Success", "Warning", "Stale", ("w_stale",)),
        ChildEntry("Success", "Warning", "Suspect", ("w_suspect",)),
        ChildEntry("Success", "Unknown", "Valid", ("w_unknown",)),
        ChildEntry("Skipped", "Unknown", "Unverified", ("w_skip",)),
        ChildEntry("Unsupported", "Unsupported", "Unverified", ("w_unsupp",)),
        ChildEntry("Unavailable", "Unavailable", "Unverified", ("w_unavail",)),
        ChildEntry("PermissionDenied", "Unavailable", "Unverified", ("w_pd",)),
        ChildEntry("Failed", "CollectionFailed", "Unverified", ("w_fail",)),
    ]

    # Build mixed non-success & partial L2 nodes first to stress both R17-01 oplus & R17-02 Constraints A-E
    l2_unavail_unsupp = aggregate_children([all_leaves[6], all_leaves[5]])  # Unavailable + Unsupported -> Unavailable!
    assert l2_unavail_unsupp.cs == "Unavailable" and l2_unavail_unsupp.df == "Unavailable" and l2_unavail_unsupp.dv == "Unverified"
    assert l2_unavail_unsupp.summary["maxDiagnosticRank"] == 3 and l2_unavail_unsupp.summary["maxDataValidityRank"] == 1

    l2_pd_skip = aggregate_children([all_leaves[7], all_leaves[4]])  # PermissionDenied + Skipped -> PermissionDenied!
    assert l2_pd_skip.cs == "PermissionDenied" and l2_pd_skip.df == "Unavailable" and l2_pd_skip.dv == "Unverified"
    assert l2_pd_skip.summary["maxDiagnosticRank"] == 3 and l2_pd_skip.summary["maxDataValidityRank"] == 1

    l2_succ_stale_unsupp = aggregate_children([all_leaves[1], all_leaves[5]])  # Success(Warning,Stale) + Unsupported -> Partial, Warning, Suspect? No: max(Stale=2, Unverified=1)=Stale=2!
    assert l2_succ_stale_unsupp.cs == "Partial" and l2_succ_stale_unsupp.df == "Warning" and l2_succ_stale_unsupp.dv == "Stale"
    assert l2_succ_stale_unsupp.summary["maxDiagnosticRank"] == 5 and l2_succ_stale_unsupp.summary["maxDataValidityRank"] == 2
    assert l2_succ_stale_unsupp.summary["hasMaskedFailureUnderHigherSeverity"] is True

    l2_succ_suspect_fail = aggregate_children([all_leaves[2], all_leaves[8]])  # Success(Warning,Suspect) + Failed -> Partial, Warning, Suspect (3)
    assert l2_succ_suspect_fail.cs == "Partial" and l2_succ_suspect_fail.df == "Warning" and l2_succ_suspect_fail.dv == "Suspect"
    assert l2_succ_suspect_fail.summary["maxDiagnosticRank"] == 5 and l2_succ_suspect_fail.summary["maxDataValidityRank"] == 3

    l2_succ_group = aggregate_children([all_leaves[0], all_leaves[3]])  # Success(Normal,Valid) + Success(Unknown,Valid) -> Success, Unknown, Valid (mdr=1,mvr=0)
    assert l2_succ_group.cs == "Success" and l2_succ_group.df == "Unknown" and l2_succ_group.dv == "Valid"
    assert l2_succ_group.summary["maxDiagnosticRank"] == 1 and l2_succ_group.summary["maxDataValidityRank"] == 0

    def to_entry(res: AggregationResult) -> ChildEntry:
        return ChildEntry(res.cs, res.df, res.dv, res.warnings, res.summary)

    # L3 nodes
    l3_branch_a = aggregate_children([to_entry(l2_unavail_unsupp), to_entry(l2_succ_stale_unsupp)])
    l3_branch_b = aggregate_children([to_entry(l2_pd_skip), to_entry(l2_succ_group)])
    # L4 top node combining L3 + L2
    l4_root = aggregate_children([to_entry(l3_branch_a), to_entry(l3_branch_b), to_entry(l2_succ_suspect_fail)])
    # Flat baseline over exact 10 underlying leaves (note all_leaves[5] appeared in both l2_unavail_unsupp & l2_succ_stale_unsupp -> exact leaf multiset!)
    flat_leaves = [
        all_leaves[6], all_leaves[5],  # l2_unavail_unsupp
        all_leaves[1], all_leaves[5],  # l2_succ_stale_unsupp
        all_leaves[7], all_leaves[4],  # l2_pd_skip
        all_leaves[0], all_leaves[3],  # l2_succ_group
        all_leaves[2], all_leaves[8],  # l2_succ_suspect_fail
    ]
    flat_root = aggregate_children(flat_leaves)
    assert l4_root.cs == flat_root.cs == "Partial"
    assert l4_root.df == flat_root.df == "Warning"
    assert l4_root.dv == flat_root.dv == "Suspect"
    assert l4_root.summary == flat_root.summary
    assert l4_root.summary["totalLeafCount"] == 10
    assert l4_root.summary["maxDiagnosticRank"] == 5 and l4_root.summary["maxDataValidityRank"] == 3
    assert l4_root.summary["hasMaskedFailureUnderHigherSeverity"] is True

    # Explicit Skipped-only mixed with Stale Success L2->L3 permutation test
    l2_skip_only = aggregate_children([all_leaves[4]])  # 1 Skipped leaf -> Skipped, Unknown, Unverified, mdr=1, mvr=1
    assert l2_skip_only.summary["maxDiagnosticRank"] == 1 and l2_skip_only.summary["maxDataValidityRank"] == 1
    l3_perms = [
        aggregate_children(list(perm))
        for perm in itertools.permutations([to_entry(l2_skip_only), all_leaves[1], all_leaves[7], all_leaves[8]])
    ]
    assert len(l3_perms) == 24
    for r in l3_perms[1:]:
        assert (r.cs, r.df, r.dv, r.summary) == (l3_perms[0].cs, l3_perms[0].df, l3_perms[0].dv, l3_perms[0].summary)

    print("[PASS] R17-02C L2-L4 Multi-Layer Mixed Recursion & 24-Permutation Identity: 100% identical outer statuses & 10-field ChildFailureSummary with flat aggregation.")


def run_mechanized_two_layer_checks():
    priorities = list(GLOBAL_PRIORITY_MAP.values())
    assert len(GLOBAL_PRIORITY_MAP) == 24 and sorted(priorities) == list(range(1, 25))
    assert GLOBAL_PRIORITY_MAP["EC-C8"] == 13
    assert all(9 <= GLOBAL_PRIORITY_MAP[f"EC-M{i}"] <= 12 for i in range(2, 6))
    assert all(14 <= GLOBAL_PRIORITY_MAP[v] <= 24 for v in VALID_PURE_NAMES)

    st_space = (None,) + ALL_SOURCE_TYPES + ("__INVALID__",)
    rc_space = (None,) + REASON_CODES + ("__INVALID__",)
    ec_space = (None,) + EXCEPTION_CATEGORIES + ("__INVALID__",)
    cnt_space = (None, -1, 0, 12)
    qe_space = (None, True, False)
    dv_ctx_rel = ("Match", "Mismatch", "None", "__INVALID__")
    dv_origin_buckets = ("Valid", "Suspect")

    def build_point(st, rc, ec, cnt, qe, drel, origin):
        dv_val = origin if drel == "Match" else ("Valid" if (drel == "Mismatch" and origin != "Valid") else ("Suspect" if drel == "Mismatch" else (None if drel == "None" else "__INVALID__")))
        return StatusNormalizationContext(st, rc, ec, cnt, qe, dv_val)

    pure_names = list(PURE_CTX_23.keys())
    pure_fns = [PURE_CTX_23[k] for k in pure_names]
    hits_23 = {k: 0 for k in pure_names}
    overlaps_23 = {(a, b): 0 for a, b in itertools.combinations(pure_names, 2)}
    gaps_23 = 0
    total_pure = 0

    def eval_pure(c, origin):
        nonlocal gaps_23
        active = [pure_names[i] for i, fn in enumerate(pure_fns) if fn(c, origin)]
        if len(active) == 0:
            gaps_23 += 1
        elif len(active) > 1:
            for a, b in itertools.combinations(active, 2):
                overlaps_23[(a, b)] += 1
        else:
            hits_23[active[0]] += 1

    for origin in dv_origin_buckets:
        total_pure += 1
        eval_pure(None, origin)
    for st, rc, ec, cnt, qe, drel, origin in itertools.product(st_space, rc_space, ec_space, cnt_space, qe_space, dv_ctx_rel, dv_origin_buckets):
        total_pure += 1
        eval_pure(build_point(st, rc, ec, cnt, qe, drel, origin), origin)

    empty_23 = sum(1 for v in hits_23.values() if v == 0)
    max_ov_23 = max(overlaps_23.values())
    assert gaps_23 == 0 and max_ov_23 == 0 and empty_23 == 0 and sum(hits_23.values()) == total_pure
    print(f"[PASS] R16-01A Retained Layer-1 Pure-Context Partition (23 predicates, C(23,2)={len(overlaps_23)} pairs): {total_pure} points checked, 100% hit_count==1, overlaps={max_ov_23}, gaps={gaps_23}, empty={empty_23}.")
    print(f"       PureCtx(V1c)={hits_23['EC-V1c']}, PureCtx(V5)={hits_23['EC-V5']} (DataMissing+None vs NotFound 0 overlap).")

    st_abs = (None, "EventLog", "Aggregate", "PnpDevice", "__INVALID__")
    joint_names = list(JOINT_24_PREDS.keys())
    joint_fns = [JOINT_24_PREDS[k] for k in joint_names]
    hits_24 = {k: 0 for k in joint_names}
    overlaps_24 = {(a, b): 0 for a, b in itertools.combinations(joint_names, 2)}
    gaps_24 = 0
    total_joint = 0
    ec_c8_witnesses = []
    seen_witness_pairs = set()
    seen_witness_ctxs = set()

    def eval_joint(pair, c, origin):
        nonlocal gaps_24
        active = [joint_names[i] for i, fn in enumerate(joint_fns) if fn(pair, c, origin)]
        if len(active) == 0:
            gaps_24 += 1
        elif len(active) > 1:
            for a, b in itertools.combinations(active, 2):
                overlaps_24[(a, b)] += 1
        else:
            cls = active[0]
            hits_24[cls] += 1
            if cls == "EC-C8" and len(ec_c8_witnesses) < 3 and c is not None:
                c_sig = (c.source_type, c.reason_code, c.exception_category)
                if pair not in seen_witness_pairs and c_sig not in seen_witness_ctxs:
                    seen_witness_pairs.add(pair)
                    seen_witness_ctxs.add(c_sig)
                    ec_c8_witnesses.append((pair, c, origin))

    for pair in MUST_NORMALIZE_LIST:
        for origin in dv_origin_buckets:
            total_joint += 1
            eval_joint(pair, None, origin)
        for st, rc, ec, cnt, qe, drel, origin in itertools.product(st_abs, rc_space, ec_space, cnt_space, qe_space, dv_ctx_rel, dv_origin_buckets):
            total_joint += 1
            eval_joint(pair, build_point(st, rc, ec, cnt, qe, drel, origin), origin)

    empty_24 = sum(1 for v in hits_24.values() if v == 0)
    max_ov_24 = max(overlaps_24.values())
    assert gaps_24 == 0 and max_ov_24 == 0 and empty_24 == 0 and sum(hits_24.values()) == total_joint
    print(f"[PASS] R16-01B Retained Layer-2 Joint P1..P24 Partition (24 classes, C(24,2)={len(overlaps_24)} pairs): {total_joint} points checked, 100% hit_count==1, overlaps={max_ov_24}, gaps={gaps_24}, empty={empty_24}.")
    print("       P1..P24 Hit Counts:", ", ".join(f"P{GLOBAL_PRIORITY_MAP[k]}({k})={hits_24[k]}" for k in joint_names))
    print(f"[PASS] R16-01C Retained Non-empty EC-C8(P13) verified: count={hits_24['EC-C8']}, sample witnesses (>=2):")
    for idx, (wp, wc, wo) in enumerate(ec_c8_witnesses, 1):
        assert JOINT_24_PREDS["EC-C8"](wp, wc, wo) and not any(JOINT_24_PREDS[v](wp, wc, wo) for v in VALID_PURE_NAMES)
        print(f"       Witness #{idx}: pair={wp}, ctx={wc}, origin={wo} -> EC-C8=True, all EC_V=False")


def run_priority_and_regression_tests():
    c_nf = StatusNormalizationContext("PnpDevice", "DataMissing", "NotFound", None, None, "Valid")
    assert validate_context("Unavailable", "Unknown", "Valid", c_nf, True).primary_class == "EC-V5"
    assert [k for k, fn in PURE_CTX_23.items() if fn(c_nf, "Valid")] == ["EC-V5"]

    c_none = StatusNormalizationContext("PnpDevice", "DataMissing", "None", None, None, "Valid")
    assert validate_context("Unavailable", "Unknown", "Valid", c_none, True).primary_class == "EC-V1c"
    assert [k for k, fn in PURE_CTX_23.items() if fn(c_none, "Valid")] == ["EC-V1c"]

    c_m2_c8 = StatusNormalizationContext(None, "DataMissing", "None", None, None, "Valid")
    cv_m2 = validate_context("Skipped", "Unavailable", "Valid", c_m2_c8, True)
    assert cv_m2.state == "Missing" and cv_m2.primary_class == "EC-M2" and cv_m2.global_priority == 9

    c_m4_c8 = StatusNormalizationContext("EventLog", "NoMatchingEventsInQueryWindow", "None", None, None, "Valid")
    cv_m4 = validate_context("Skipped", "Unavailable", "Valid", c_m4_c8, True)
    assert cv_m4.state == "Missing" and cv_m4.primary_class == "EC-M4" and cv_m4.global_priority == 11

    c_hard_missing_c8 = StatusNormalizationContext(None, "DataMissing", "None", -1, None, "Valid")
    cv_hmc = validate_context("Skipped", "Unavailable", "Valid", c_hard_missing_c8, True)
    assert cv_hmc.state == "Conflict" and cv_hmc.primary_class == "EC-C2" and cv_hmc.global_priority == 3

    c_hard_plus_c8 = StatusNormalizationContext("Driver", "DataMissing", "None", -1, False, "Suspect")
    cv_hc8 = validate_context("Skipped", "Unavailable", "Valid", c_hard_plus_c8, True)
    assert cv_hc8.state == "Conflict" and cv_hc8.primary_class == "EC-C1" and cv_hc8.global_priority == 2
    assert cv_hc8.primary_conflict_code == "C2_DataValidityMismatch"
    assert cv_hc8.secondary_conflict_reasons == ("C3_NegativeRecordCount", "C5d_UncoveredOrCrossItemContextCombination")
    r_hc8 = normalize_raw(RawStatusInput("Skipped", "Unavailable", "Valid"), c_hard_plus_c8)
    assert any(w.warning_code == "NormalizationContextSecondaryConflict" and w.reason_code == "C5d_UncoveredOrCrossItemContextCombination" for w in r_hc8.warnings)
    assert normalize_existing(normalize_existing(r_hc8, c_hard_plus_c8), c_hard_plus_c8) == r_hc8

    c_c1_c2 = StatusNormalizationContext("InvalidSource", "DataMissing", "None", -1, True, "Suspect")
    cv_c1c2 = validate_context("Success", "Unavailable", "Valid", c_c1_c2, True)
    assert cv_c1c2.primary_class == "EC-C1" and cv_c1c2.global_priority == 2 and cv_c1c2.primary_conflict_code == "C1_OutOfEnumRange"
    assert cv_c1c2.all_triggered_conflict_codes == (
        "C1_OutOfEnumRange", "C2_DataValidityMismatch", "C3_NegativeRecordCount", "C4a_EmptyQueryWithNonZeroRecordCount"
    )

    c_c3_c4a = StatusNormalizationContext("EventLog", "EventLogRetentionTruncated", "None", -1, True, "Valid")
    cv_c34 = validate_context("Success", "Unavailable", "Valid", c_c3_c4a, True)
    assert cv_c34.primary_class == "EC-C2" and cv_c34.secondary_conflict_reasons == ("C4a_EmptyQueryWithNonZeroRecordCount",)

    for c_cls in ("EC-C1", "EC-C2", "EC-C3", "EC-C4", "EC-C5", "EC-C6", "EC-C7", "EC-C8"):
        for raw_dv in DV_VALUES:
            ctx_c = make_24_canonical_contexts(raw_dv)[c_cls]
            tp = ("Skipped", "Unavailable") if c_cls == "EC-C8" else ("Success", "Unavailable")
            cv_res = validate_context(tp[0], tp[1], raw_dv, ctx_c, True)
            norm_res = normalize_raw(RawStatusInput(tp[0], tp[1], raw_dv), ctx_c)
            assert cv_res.state == "Conflict" and cv_res.primary_class == c_cls and norm_res.df != "Normal"
    print("[PASS] R16-02 Retained Priority & Multi-Conflict Suite: P1..P24 unique, Missing>EC-C8(P9-12>P13), C1-C5c+EC-C8 secondary retention & all conflict regressions passed.")

    all_245 = [RawStatusInput(cs, df, dv) for cs, df, dv in itertools.product(CS_VALUES, DF_VALUES, DV_VALUES)]
    admissible_51 = [t for t in all_245 if is_admissible_51(t.cs, t.df, t.dv)]
    assert len(all_245) == 245 and len(admissible_51) == 51

    vectors = 0
    for raw in all_245:
        canon = make_24_canonical_contexts(raw.dv)
        for cname, ctx in canon.items():
            r1 = normalize_raw(raw, ctx)
            r2 = normalize_existing(r1, ctx)
            r3 = normalize_existing(r2, ctx)
            assert is_admissible_51(r1.cs, r1.df, r1.dv) and r1.original_dv == raw.dv and r1 == r2 == r3
            vectors += 1
    assert vectors == 245 * 24 == 5880
    print(f"[PASS] Retained R14-01 & R13: 51/194 domain, 245x24={vectors} vectors 1x==2x==3x five-field idempotence & non-success OriginalDataValidityStatus retention passed.")


def run_repo_consistency_checks():
    scheme_text = SCHEME_PATH.read_text(encoding="utf-8")
    assert not re.search(r"\b55\b", scheme_text), "Residual '55' in R17 scheme!"
    assert not re.search(r"\b190\b", scheme_text), "Residual '190' in R17 scheme!"
    assert "NonSuccessRank" in scheme_text and "EXPECTED_OPLUS_49_TABLE" in scheme_text
    assert "min_req_diag_rank" in scheme_text and "min_req_validity_rank" in scheme_text
    assert "OutOfRange(4) > Suspect(3) > Stale(2) > Unverified(1) > Valid(0)" in scheme_text

    json_match = re.search(r"```json\s*(\{.*?\})\s*```", scheme_text, re.DOTALL)
    assert json_match, "Missing JSON block in R17 scheme"
    report = json.loads(json_match.group(1))
    assert report["scanId"] == "00000000-0000-4000-8000-000000000017"
    validated_nodes = validate_scan_report_json(report)
    assert validated_nodes == 11

    tech_text = TECH_ARCH_PATH.read_text(encoding="utf-8")
    assert "Failed(5) > PermissionDenied(4) > Unavailable(3) > Unsupported(2) > Skipped(1)" in tech_text
    assert "OutOfRange(4) > Suspect(3) > Stale(2) > Unverified(1) > Valid(0)" in tech_text
    assert "min_req_diag_rank(s)" in tech_text and "min_req_validity_rank(s)" in tech_text
    assert "Constraint A" in tech_text and "Constraint E" in tech_text
    assert "C-02" in tech_text and "待项目负责人最终批准" in tech_text

    mmd_text = MMD_PATH.read_text(encoding="utf-8")
    for proj in [
        "WinDeviceInspector.App", "WinDeviceInspector.Core", "WinDeviceInspector.Collectors",
        "WinDeviceInspector.Persistence", "WinDeviceInspector.Diagnostics", "WinDeviceInspector.Reporting",
        "WinDeviceInspector.Core.Tests", "WinDeviceInspector.Collectors.Tests",
        "WinDeviceInspector.Diagnostics.Tests", "WinDeviceInspector.Reporting.Tests",
    ]:
        assert proj in mmd_text and proj in scheme_text, f"Missing project {proj}"

    # Verify R16 original deliverables remain intact & unoverwritten
    for r16_file in (
        "TASK-0001_阶段A_R16_项目结构方案.md",
        "TASK-0001_阶段A_R16_项目依赖图.mmd",
        "TASK-0001_阶段A_R16_状态模型校验脚本.py",
        "TASK-0001_阶段A_R16_完成回执.md",
    ):
        assert (REPO / "DELIVERY" / "INBOX" / "待交付" / r16_file).is_file(), f"Missing preserved R16 file: {r16_file}"

    for tag in [f"R{i}" for i in range(6, 17)]:
        assert (REPO / "docs" / "reviews" / f"TASK-0001_阶段A_{tag}_独立审查报告.md").is_file()
    chatgpt_r16 = (REPO / "docs" / "reviews" / "TASK-0001_阶段A_R16_ChatGPT独立审计报告.md").read_text(encoding="utf-8")
    assert "R16-AUDIT-01" in chatgpt_r16 and "R16-AUDIT-02" in chatgpt_r16

    for tag in [f"R{i}" for i in range(4, 18)]:
        assert (REPO / "docs" / "tasks" / f"TASK-0001_阶段A_{tag}_返修任务书.md").is_file()

    tc1 = (REPO / "docs" / "任务中心" / "当前任务.md").read_text(encoding="utf-8")
    tc2 = (REPO / "docs" / "任务中心" / "任务索引.md").read_text(encoding="utf-8")
    tc3 = (REPO / "docs" / "任务中心" / "审查索引.md").read_text(encoding="utf-8")
    main_sha = "987930053c1d70eba797eba9057289c6c3c052c6"
    for tc in (tc1, tc2, tc3):
        assert main_sha in tc and "REV-TASK-0001-R16" in tc and "delivery/TASK-0001-R17" in tc

    print(f"[PASS] Three-Way Alignment & Repo Checks: R17 JSON scanId={report['scanId']} ({validated_nodes} nodes validated with A-E), "
          "R17 Scheme + TECHNICAL_ARCHITECTURE.md + Validator aligned, 10+1 Mermaid projects, R16 originals preserved, "
          "R6-R16+ChatGPT reviews, R4-R17 briefs, Task Center 3 files synced.")


def main():
    precheck = "--precheck" in sys.argv
    run_r17_01_oplus_verification()
    run_r17_02_summary_and_recursion_suite()
    run_mechanized_two_layer_checks()
    run_priority_and_regression_tests()
    if precheck:
        print("R17 PRECHECK PASSED SUCCESSFULLY.")
        return
    run_repo_consistency_checks()
    print("ALL R17 SEMANTIC OPLUS (49-TABLE/20-PAIR/343-TRIPLE), 6-LEAF FOUR-WAY SUMMARY CONSISTENCY, "
          "NEGATIVE/JSON/L2-L4 TESTS, R16 TWO-LAYER, R14-01 & TRACEABILITY CHECKS PASSED.")


if __name__ == "__main__":
    main()
