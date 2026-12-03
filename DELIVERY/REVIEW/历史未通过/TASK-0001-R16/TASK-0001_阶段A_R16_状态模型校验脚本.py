"""Read-only Stage A formal status model & equivalence partition verifier for TASK-0001 (R16).

Strictly Stage A documentation/model verification only:
- No files written, no .sln/.csproj/C#/PowerShell/test projects created.
- Evaluates Layer-1 Pure-Context predicates (23 classes, P1..P12 + 11 PureCtx(v)) and
  Layer-2 Joint 9-Item predicates (24 classes, P1..P24 with non-circular EC-C8 at P13).
"""

import itertools
import json
import pathlib
import re
import sys
from dataclasses import dataclass
from typing import Optional

REPO = pathlib.Path(__file__).resolve().parents[3]
SCHEME_PATH = REPO / "DELIVERY" / "INBOX" / "待交付" / "TASK-0001_阶段A_R16_项目结构方案.md"
MMD_PATH = REPO / "DELIVERY" / "INBOX" / "待交付" / "TASK-0001_阶段A_R16_项目依赖图.mmd"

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


def oplus(a: str, b: str) -> str:
    if a == b:
        return a
    if a in ("Success", "Partial") or b in ("Success", "Partial"):
        return "Partial"
    return "Failed"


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


# --- Atomic Raw Hard-Conflict Detectors D_C1..D_C5c (context-only, independent) ---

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

    # P2..P8: EC-C1..EC-C7 (EC-C1 merges C1_OutOfEnum and C2_ValidityMismatch under P2, with sub-order C1 > C2)
    def p_c1(c, d): return c is not None and (raw_c1_out_of_enum(c) or raw_c2_validity_mismatch(c, d))
    def p_c2(c, d): return c is not None and not p_c1(c, d) and raw_c3_negative_count(c)
    def p_c3(c, d): return c is not None and not p_c1(c, d) and not raw_c3_negative_count(c) and raw_c4a_empty_with_nonzero(c)
    def p_c4(c, d): return c is not None and not p_c1(c, d) and not raw_c3_negative_count(c) and not raw_c4a_empty_with_nonzero(c) and raw_c4b_nonempty_with_zero(c)
    def p_c5(c, d): return c is not None and not (p_c1(c, d) or raw_c3_negative_count(c) or raw_c4a_empty_with_nonzero(c) or raw_c4b_nonempty_with_zero(c)) and raw_c5a_empty_window_counter(c)
    def p_c6(c, d): return c is not None and not (p_c1(c, d) or raw_c3_negative_count(c) or raw_c4a_empty_with_nonzero(c) or raw_c4b_nonempty_with_zero(c) or raw_c5a_empty_window_counter(c)) and raw_c5b_cross_source(c)
    def p_c7(c, d): return c is not None and not (p_c1(c, d) or raw_c3_negative_count(c) or raw_c4a_empty_with_nonzero(c) or raw_c4b_nonempty_with_zero(c) or raw_c5a_empty_window_counter(c) or raw_c5b_cross_source(c)) and raw_c5c_reason_exception_or_skipped(c)

    def no_c_hard(c, d): return c is not None and not c_hard_any(c, d)

    # P9..P12: EC-M2..EC-M5
    def p_m2(c, d): return no_c_hard(c, d) and c.source_type is None
    def p_m3(c, d): return no_c_hard(c, d) and c.source_type is not None and c.reason_code in (None, "None") and c.exception_category in (None, "None")
    def p_m4(c, d): return no_c_hard(c, d) and c.source_type is not None and c.reason_code == "NoMatchingEventsInQueryWindow" and (c.is_query_empty is None or c.record_count is None)
    def p_m5(c, d): return no_c_hard(c, d) and c.source_type is not None and not (c.reason_code in (None, "None") and c.exception_category in (None, "None")) and c.reason_code != "NoMatchingEventsInQueryWindow" and ((c.is_query_empty is not None) != (c.record_count is not None))

    # PureCtx(v): strictly pure-context, ZERO Whitelist/pair!
    def pv_v1a(c, d): return pure_ctx_base(c, d) and c.source_type == "EventLog" and c.reason_code == "NoMatchingEventsInQueryWindow" and c.exception_category in (None, "None") and c.is_query_empty is True and c.record_count == 0
    def pv_v1b(c, d): return pure_ctx_base(c, d) and c.source_type == "EventLog" and c.reason_code == "EventLogRetentionTruncated" and c.exception_category in (None, "None")
    # R15-01 / R16-01: PureCtx(V1c) = DataMissing + None; PureCtx(V5) = NotFound (DataMissing+NotFound or None+NotFound)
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


def is_pure_valid_context(c: Optional[StatusNormalizationContext], d: str) -> bool:
    return any(fn(c, d) for fn in PURE_CTX_VALID_11.values())


# --- LAYER 2: Non-Circular Target-Item Whitelist & Joint 24 Predicates (P1..P24) ---

def whitelist_match(pair: tuple, v_name: str, ctx: Optional[StatusNormalizationContext]) -> bool:
    """Explicit target-item whitelist Whitelist(pair, v, ctx). Completely independent of PureCtx definition."""
    if ctx is None:
        return False
    ec = ctx.exception_category
    if pair == ("Success", "Unavailable"):  # #1
        return v_name in ("EC-V1a", "EC-V1b", "EC-V1c", "EC-V5")
    if pair == ("Partial", "Normal"):  # #2
        return v_name in ("EC-V2a", "EC-V2b") or (v_name == "EC-Vagg" and ec in (None, "None"))
    if pair in (("Unsupported", "Unavailable"), ("Unsupported", "Unknown")):  # #3, #4
        return v_name == "EC-V3_4" or (v_name == "EC-Vagg" and ec in (None, "None", "UnsupportedPlatform"))
    if pair == ("Unavailable", "Unknown"):  # #5
        return v_name in ("EC-V1c", "EC-V5") or (v_name == "EC-Vagg" and ec in (None, "None", "NotFound"))
    if pair == ("PermissionDenied", "Unknown"):  # #6
        return v_name == "EC-V6" or (v_name == "EC-Vagg" and ec in (None, "None", "AccessDenied"))
    if pair in (("Failed", "Unavailable"), ("Failed", "Unknown")):  # #7, #8
        return v_name == "EC-V7_8" or (v_name == "EC-Vagg" and ec in (None, "None", "Timeout", "ProcessCrash", "MalformedJson"))
    if pair == ("Skipped", "Unavailable"):  # #9
        return v_name == "EC-V9" or (v_name == "EC-Vagg" and ec in (None, "None"))
    return False


def build_layer2_joint_24():
    joint = {}
    for name, fn in NON_VALID_12.items():
        joint[name] = (lambda f: (lambda pair, c, d: f(c, d)))(fn)

    # Non-circular EC-C8 (P13): V_{v} (PureCtx(v)(ctx, d) AND NOT Whitelist(pair, v, ctx))
    def p_c8(pair, c, d):
        return any(PURE_CTX_VALID_11[v](c, d) and not whitelist_match(pair, v, c) for v in VALID_PURE_NAMES)

    joint["EC-C8"] = p_c8

    # Complete target-pair valid classes EC_V(v) (P14..P24): PureCtx(v)(ctx, d) AND Whitelist(pair, v, ctx)
    for v in VALID_PURE_NAMES:
        joint[v] = (lambda vn, pf: (lambda pair, c, d: pf(c, d) and whitelist_match(pair, vn, c)))(v, PURE_CTX_VALID_11[v])

    # Sort strictly by unique global priority P1..P24
    return {k: joint[k] for k in sorted(joint.keys(), key=lambda x: GLOBAL_PRIORITY_MAP[x])}


JOINT_24_PREDS = build_layer2_joint_24()


def semantic_pure_intent(ctx: StatusNormalizationContext, d: str) -> Optional[str]:
    """Identify pure semantic intent ignoring C2 (dvMismatch) & C3/C4a/C4b (count contradictions)
    so C1..C5c + EC-C8 secondary conflict retention can detect whitelist incompatibility accurately."""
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
    # Non-short-circuiting detector bank across all conflict codes P2..P8 + secondary P13 target mismatch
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
            "Conflict",
            primary_cls,
            GLOBAL_PRIORITY_MAP[primary_cls],
            primary_code,
            tuple(triggered[1:]),
            tuple(triggered),
        )

    # P9..P12: Field-level Missing (strictly ABOVE EC-C8 P13!)
    for m_cls in ("EC-M2", "EC-M3", "EC-M4", "EC-M5"):
        if PURE_CTX_23[m_cls](ctx, preserved_origin_dv):
            return ContextValidationResult("Missing", m_cls, GLOBAL_PRIORITY_MAP[m_cls], None, (), ())

    # Layer-1 pure valid match
    matched_v = None
    for v_cls in VALID_PURE_NAMES:
        if PURE_CTX_VALID_11[v_cls](ctx, preserved_origin_dv):
            matched_v = v_cls
            break
    assert matched_v is not None, f"Unclassified ctx: {ctx}"

    # P13: Non-circular EC-C8 vs P14..P24: EC_V(v)
    if check_target_whitelist and pair in MUST_NORMALIZE_49 and not whitelist_match(pair, matched_v, ctx):
        return ContextValidationResult(
            "Conflict",
            "EC-C8",
            GLOBAL_PRIORITY_MAP["EC-C8"],
            "C5d_UncoveredOrCrossItemContextCombination",
            (),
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


def run_mechanized_two_layer_checks():
    # Priority P1..P24 uniqueness invariant (R16-02)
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

    # Layer 1: Pure-Context Space across 23 Pure Predicates (C(23,2) = 253 pairs)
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
    print(f"[PASS] R16-01A Layer-1 Pure-Context Partition (23 predicates, C(23,2)={len(overlaps_23)} pairs): {total_pure} points checked, 100% hit_count==1, overlaps={max_ov_23}, gaps={gaps_23}, empty={empty_23}.")
    print(f"       PureCtx(V1c)={hits_23['EC-V1c']}, PureCtx(V5)={hits_23['EC-V5']} (DataMissing+None vs NotFound 0 overlap).")

    # Layer 2: Joint 9 Must-Normalize Items x AbstractContext Space across P1..P24 (C(24,2) = 276 pairs)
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
    print(f"[PASS] R16-01B Layer-2 Joint P1..P24 Partition (24 classes, C(24,2)={len(overlaps_24)} pairs): {total_joint} points checked, 100% hit_count==1, overlaps={max_ov_24}, gaps={gaps_24}, empty={empty_24}.")
    print("       P1..P24 Hit Counts:", ", ".join(f"P{GLOBAL_PRIORITY_MAP[k]}({k})={hits_24[k]}" for k in joint_names))
    print(f"[PASS] R16-01C Non-empty EC-C8(P13) verified: count={hits_24['EC-C8']}, sample witnesses (>=2):")
    for idx, (wp, wc, wo) in enumerate(ec_c8_witnesses, 1):
        assert JOINT_24_PREDS["EC-C8"](wp, wc, wo) and not any(JOINT_24_PREDS[v](wp, wc, wo) for v in VALID_PURE_NAMES)
        print(f"       Witness #{idx}: pair={wp}, ctx={wc}, origin={wo} -> EC-C8=True, all EC_V=False")


def run_priority_and_regression_tests():
    # 1. R15-01 DataMissing + NotFound vs DataMissing + None unique classification
    c_nf = StatusNormalizationContext("PnpDevice", "DataMissing", "NotFound", None, None, "Valid")
    assert validate_context("Unavailable", "Unknown", "Valid", c_nf, True).primary_class == "EC-V5"
    assert [k for k, fn in PURE_CTX_23.items() if fn(c_nf, "Valid")] == ["EC-V5"]

    c_none = StatusNormalizationContext("PnpDevice", "DataMissing", "None", None, None, "Valid")
    assert validate_context("Unavailable", "Unknown", "Valid", c_none, True).primary_class == "EC-V1c"
    assert [k for k, fn in PURE_CTX_23.items() if fn(c_none, "Valid")] == ["EC-V1c"]

    # 2. R16-02 Missing (P9..P12) + EC-C8 candidate simultaneously -> MUST return Missing, NEVER EC-C8(P13)!
    c_m2_c8 = StatusNormalizationContext(None, "DataMissing", "None", None, None, "Valid")  # M1 on #9 Skipped
    cv_m2 = validate_context("Skipped", "Unavailable", "Valid", c_m2_c8, True)
    assert cv_m2.state == "Missing" and cv_m2.primary_class == "EC-M2" and cv_m2.global_priority == 9

    c_m4_c8 = StatusNormalizationContext("EventLog", "NoMatchingEventsInQueryWindow", "None", None, None, "Valid")  # M3 on #9 Skipped
    cv_m4 = validate_context("Skipped", "Unavailable", "Valid", c_m4_c8, True)
    assert cv_m4.state == "Missing" and cv_m4.primary_class == "EC-M4" and cv_m4.global_priority == 11

    # 3. R16-02 Concurrent C1..C5c (P2..P8) + Missing (P9..P12) + EC-C8 candidate (P13) -> P2..P8 wins!
    c_hard_missing_c8 = StatusNormalizationContext(None, "DataMissing", "None", -1, None, "Valid")  # C3 + M1 + C8 candidate
    cv_hmc = validate_context("Skipped", "Unavailable", "Valid", c_hard_missing_c8, True)
    assert cv_hmc.state == "Conflict" and cv_hmc.primary_class == "EC-C2" and cv_hmc.global_priority == 3

    # 4. R16-02 Concurrent C1..C5c + EC-C8 primary/secondary retention test
    # #9 (Skipped, Unavailable) + Driver + DataMissing (violates #9 whitelist!) + recordCount=-1, isQueryEmpty=False (C3) + dvMismatch (C2)
    c_hard_plus_c8 = StatusNormalizationContext("Driver", "DataMissing", "None", -1, False, "Suspect")
    cv_hc8 = validate_context("Skipped", "Unavailable", "Valid", c_hard_plus_c8, True)
    assert cv_hc8.state == "Conflict"
    assert cv_hc8.primary_class == "EC-C1" and cv_hc8.global_priority == 2
    assert cv_hc8.primary_conflict_code == "C2_DataValidityMismatch"
    assert cv_hc8.secondary_conflict_reasons == ("C3_NegativeRecordCount", "C5d_UncoveredOrCrossItemContextCombination")
    r_hc8 = normalize_raw(RawStatusInput("Skipped", "Unavailable", "Valid"), c_hard_plus_c8)
    assert any(w.warning_code == "NormalizationContextSecondaryConflict" and w.reason_code == "C5d_UncoveredOrCrossItemContextCombination" for w in r_hc8.warnings)
    assert normalize_existing(normalize_existing(r_hc8, c_hard_plus_c8), c_hard_plus_c8) == r_hc8

    # 5. Intra-P2 sub-priority C1_OutOfEnumRange > C2_DataValidityMismatch & multi-conflict tests
    c_c1_c2 = StatusNormalizationContext("InvalidSource", "DataMissing", "None", -1, True, "Suspect")
    cv_c1c2 = validate_context("Success", "Unavailable", "Valid", c_c1_c2, True)
    assert cv_c1c2.primary_class == "EC-C1" and cv_c1c2.global_priority == 2
    assert cv_c1c2.primary_conflict_code == "C1_OutOfEnumRange"
    assert cv_c1c2.all_triggered_conflict_codes == (
        "C1_OutOfEnumRange", "C2_DataValidityMismatch", "C3_NegativeRecordCount", "C4a_EmptyQueryWithNonZeroRecordCount"
    )

    c_c3_c4a = StatusNormalizationContext("EventLog", "EventLogRetentionTruncated", "None", -1, True, "Valid")
    cv_c34 = validate_context("Success", "Unavailable", "Valid", c_c3_c4a, True)
    assert cv_c34.primary_class == "EC-C2" and cv_c34.secondary_conflict_reasons == ("C4a_EmptyQueryWithNonZeroRecordCount",)

    # 6. No conflict ever enters Valid whitelist or outputs Normal
    for c_cls in ("EC-C1", "EC-C2", "EC-C3", "EC-C4", "EC-C5", "EC-C6", "EC-C7", "EC-C8"):
        for raw_dv in DV_VALUES:
            ctx_c = make_24_canonical_contexts(raw_dv)[c_cls]
            tp = ("Skipped", "Unavailable") if c_cls == "EC-C8" else ("Success", "Unavailable")
            cv_res = validate_context(tp[0], tp[1], raw_dv, ctx_c, True)
            norm_res = normalize_raw(RawStatusInput(tp[0], tp[1], raw_dv), ctx_c)
            assert cv_res.state == "Conflict" and cv_res.primary_class == c_cls and norm_res.df != "Normal"
    print("[PASS] R16-02 Priority & Multi-Conflict Suite: P1..P24 unique, Missing>EC-C8(P9-12>P13), C1-C5c+EC-C8 secondary retention & all conflict regressions passed.")

    # 7. Retained R14-01 & R13: 51/194, oplus 343, 245x24=5880 vectors (1x==2x==3x) & non-success 5 rawDv
    all_245 = [RawStatusInput(cs, df, dv) for cs, df, dv in itertools.product(CS_VALUES, DF_VALUES, DV_VALUES)]
    admissible_51 = [t for t in all_245 if is_admissible_51(t.cs, t.df, t.dv)]
    assert len(all_245) == 245 and len(admissible_51) == 51
    for a, b, c in itertools.product(CS_VALUES, repeat=3):
        assert oplus(a, a) == a and oplus(a, b) == oplus(b, a) and oplus(oplus(a, b), c) == oplus(a, oplus(b, c))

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
    print(f"[PASS] Retained R14-01 & R13: 51/194 domain, 343 oplus triples, 245x24={vectors} vectors 1x==2x==3x five-field idempotence passed.")


def run_repo_consistency_checks():
    scheme_text = SCHEME_PATH.read_text(encoding="utf-8")
    assert not re.search(r"\b55\b", scheme_text), "Residual '55' in R16 scheme!"
    assert not re.search(r"\b190\b", scheme_text), "Residual '190' in R16 scheme!"
    json_match = re.search(r"```json\s*(\{.*?\})\s*```", scheme_text, re.DOTALL)
    assert json_match, "Missing JSON block in R16 scheme"
    report = json.loads(json_match.group(1))
    assert report["scanId"] == "00000000-0000-4000-8000-000000000016"

    def min_req_diag_rank(s: dict) -> int:
        if s["failedCount"] > 0:
            return 4
        if s["permissionDeniedCount"] > 0 or s["unavailableCount"] > 0:
            return 3
        if s["unsupportedCount"] > 0:
            return 2
        return 0

    def validity_floor_rank(dv: str) -> int:
        return 5 if dv in ("OutOfRange", "Suspect", "Stale") else (1 if dv == "Unverified" else 0)

    validated_nodes = 0
    def walk(obj):
        nonlocal validated_nodes
        if isinstance(obj, dict):
            if "collectionStatus" in obj and "diagnosticFinding" in obj and "validityStatus" in obj:
                cs, df, dv = obj["collectionStatus"], obj["diagnosticFinding"], obj["validityStatus"]
                assert is_admissible_51(cs, df, dv)
                s = obj.get("childFailureSummary")
                if s is not None:
                    assert sum(s[k] for k in ("successCount", "failedCount", "permissionDeniedCount", "unavailableCount", "unsupportedCount", "skippedCount")) == s["totalLeafCount"] > 0
                    assert 0 <= s["maxDiagnosticRank"] <= 6 and 0 <= s["maxDataValidityRank"] <= 4
                    assert DF_BASE_RANK[df] >= s["maxDiagnosticRank"] >= min_req_diag_rank(s)
                    assert DV_RANK[dv] >= s["maxDataValidityRank"]
                    assert s["maxDiagnosticRank"] >= validity_floor_rank(RANK_TO_DV[s["maxDataValidityRank"]])
                    parts = [k_cs for k, k_cs in [("successCount", "Success"), ("failedCount", "Failed"), ("permissionDeniedCount", "PermissionDenied"), ("unavailableCount", "Unavailable"), ("unsupportedCount", "Unsupported"), ("skippedCount", "Skipped")] if s[k] > 0]
                    exp_cs = parts[0]
                    for p in parts[1:]:
                        exp_cs = oplus(exp_cs, p)
                    assert cs == exp_cs
                else:
                    assert cs != "Partial"
                validated_nodes += 1
            for v in obj.values():
                walk(v)
        elif isinstance(obj, list):
            for item in obj:
                walk(item)

    walk(report)
    mmd_text = MMD_PATH.read_text(encoding="utf-8")
    for proj in [
        "WinDeviceInspector.App", "WinDeviceInspector.Core", "WinDeviceInspector.Collectors",
        "WinDeviceInspector.Persistence", "WinDeviceInspector.Diagnostics", "WinDeviceInspector.Reporting",
        "WinDeviceInspector.Core.Tests", "WinDeviceInspector.Collectors.Tests",
        "WinDeviceInspector.Diagnostics.Tests", "WinDeviceInspector.Reporting.Tests",
    ]:
        assert proj in mmd_text and proj in scheme_text, f"Missing project {proj}"

    for tag in [f"R{i}" for i in range(6, 16)]:
        assert (REPO / "docs" / "reviews" / f"TASK-0001_阶段A_{tag}_独立审查报告.md").is_file()
    for tag in [f"R{i}" for i in range(4, 17)]:
        assert (REPO / "docs" / "tasks" / f"TASK-0001_阶段A_{tag}_返修任务书.md").is_file()

    tc1 = (REPO / "docs" / "任务中心" / "当前任务.md").read_text(encoding="utf-8")
    tc2 = (REPO / "docs" / "任务中心" / "任务索引.md").read_text(encoding="utf-8")
    tc3 = (REPO / "docs" / "任务中心" / "审查索引.md").read_text(encoding="utf-8")
    r15_sha = "f3c9d536022c45dc9c4fb8ef67c7b03160c50381"
    for tc in (tc1, tc2, tc3):
        assert r15_sha in tc and "REV-TASK-0001-R15" in tc and "delivery/TASK-0001-R16" in tc

    print(f"[PASS] Repo Checks: R16 JSON scanId={report['scanId']} ({validated_nodes} nodes validated), 10+1 Mermaid projects, R6-R15 reviews, R4-R16 briefs, Task Center 3 files synced.")


def main():
    precheck = "--precheck" in sys.argv
    run_mechanized_two_layer_checks()
    run_priority_and_regression_tests()
    if precheck:
        print("R16 PRECHECK PASSED SUCCESSFULLY.")
        return
    run_repo_consistency_checks()
    print("ALL R16 FORMAL TWO-LAYER, P1..P24 PRIORITY, IDEMPOTENCE & TRACEABILITY CHECKS PASSED.")


if __name__ == "__main__":
    main()
