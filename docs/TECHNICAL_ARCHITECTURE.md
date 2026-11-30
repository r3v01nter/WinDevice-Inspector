# Technical Architecture — WinDevice Inspector

- Status: Accepted starting architecture; implementation details are validated through tasks.
- Target baseline: C# / .NET 10 LTS / WPF / Windows 11 x64.

## 1. Architecture goals

- Keep the application maintainable as a Windows-first desktop utility.
- Separate presentation, scan orchestration, data contracts, collectors, persistence, diagnostics, and report generation.
- Make collection read-only, explicit, cancellable, observable, and independently testable.
- Preserve source evidence and uncertainty instead of inventing missing values.
- Enumerate all current PnP devices and capture available hardware/interface state, with explicit completeness accounting.
- Produce consistent JSON/XLSX/HTML/AI-instructions report packages.
- Keep scan data local unless the user deliberately exports it.

## 2. Proposed solution layout, phase boundaries, and pending structural decisions

The solution architecture follows a strict acyclic DAG (`10` planned projects across runtime and test layers, aligned with `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R17_项目结构方案.md` and `TASK-0001_阶段A_R17_项目依赖图.mmd`, refining the PR #1 R16 baseline without touching pending `C-02`/`.sln` approvals). Projects are introduced progressively by authorized phase rather than created prematurely in Phase 1:

### 2.1 Phase-scoped project layout and dependency rules

| Project | Phase | Target Framework | Responsibilities & Hard Boundaries |
|---|---|---|---|
| `src/WinDeviceInspector.App/` | Phase 1 | `net10.0-windows` (WPF) | Empty-state landing UI, explicit scan consent dialog, progress/cancellation controls, local history viewer, unified export privacy prompt/save dialog, composition root. Depends on `Core` (plus `Collectors`/`Persistence` via DI abstractions; later `Diagnostics`/`Reporting` in Phases 3–4). |
| `src/WinDeviceInspector.Core/` | Phase 1 | `net10.0` | Domain contracts (`DeviceRecord`, Schema v1), `DeviceCatalog` (8-bucket tree + 3-layer `DeviceOriginClassifier`), dual-axis status enums + `⊕` semilattice + `ChildFailureSummary`, `IStatusNormalizer` + two-layer `ValidateContext`, `CollectionCompleteness`, `ScanReportValidator`, consent/export gates. **Zero WPF UI or direct disk I/O dependencies.** |
| `src/WinDeviceInspector.Collectors/` | Phase 1+ | `net10.0-windows` | Controlled read-only PowerShell 7 (`pwsh.exe`) & Windows PowerShell 5.1 (`powershell.exe`) process runner plus 6 independently testable collection modules (PnP/drivers, hardware inventory, interfaces/buses, sensors/storage health, reliability events, runtime precheck). **Depends only on `Core`.** |
| `src/WinDeviceInspector.Persistence/` | Phase 1 (**C-02 Pending**) | `net10.0` | `LocalAppData` per-scan JSON history, atomic read/write, corrupt-entry isolation, raw JSON snapshot export writer. **Depends only on `Core`; does not own UI behavior.** |
| `src/WinDeviceInspector.Diagnostics/` | **Phase 3** (not created in Phase 1) | `net10.0` | Event timeline normalization, cross-source evidence correlation (e.g., WHEA/BugCheck/Kernel-Power 41), sensor anomaly thresholding, diagnostic synthesis. **Depends strictly on `Core` only; MUST NEVER depend on `Collectors`, `Persistence`, or `App`, and MUST NEVER initiate scans or modify system state.** |
| `src/WinDeviceInspector.Reporting/` | **Phase 4** (not created in Phase 1) | `net10.0` | Unified 4-artifact ZIP package generator (`ZipArchive` BCL): `完整诊断数据.json`, `设备状态清单.xlsx` (11 sheets, recommended `ClosedXML`), `诊断总览报告.html`, and `AI分析说明.md`, plus optional clearly separated user-redacted share copies. **Depends only on `Core` (and read-only `Diagnostics` contracts); MUST NEVER depend on `Collectors`, `Persistence`, or `App`.** (Phase 1 handles raw JSON export only.) |
| `tests/` (`Core.Tests`, `Collectors.Tests`, `Diagnostics.Tests`, `Reporting.Tests`) | Phase 1 / Phase 3 / Phase 4 | `net10.0` / `net10.0-windows` | Phase-aligned synthetic test suites (`Core.Tests` and `Collectors.Tests` in Phase 1; `Diagnostics.Tests` in Phase 3; `Reporting.Tests` in Phase 4). Zero real host identifiers in fixtures. |

Dependency direction redlines:
- Acyclic strict DAG: `Core` has zero upward dependencies (`App`/`Collectors`/`Persistence`/`Diagnostics`/`Reporting` all point toward `Core`, never back).
- `Diagnostics` and `Reporting` consume collected evidence only; neither can launch collectors, touch `Collectors`, or trigger scans.
- Presentation (`App`) enforces nothing alone: scan consent and export cancellation gates live in `Core` orchestration/service contracts and are independently testable without UI.

### 2.2 Open structural decisions (Pending Project Lead final approval — DO NOT self-approve)

Before Stage B (coding) starts, the Project Lead retains final approval over:
- **`C-02` (Persistence boundary) — `待项目负责人最终批准`**:
  - Option 1 (recommended in Stage A R16): standalone `WinDeviceInspector.Persistence` project (`C-02`).
  - Option 2 (alternative): fold persistence into `WinDeviceInspector.Core/Persistence/` to minimize Phase 1 project count.
- **`.sln` location — `待项目负责人最终批准`**:
  - Option A (recommended in Stage A R16): repository root `WinDeviceInspector.sln`.
  - Option B (alternative): `src/WinDeviceInspector.sln`.
- Neither `C-02` nor `.sln` placement is decided by architecture documentation alone; Stage B remains unauthorized until explicit Project Lead sign-off.

## 3. Mandatory scan-consent boundary

The scan lifecycle is a product-level safety boundary:

1. The application starts without querying hardware or system diagnostic sources.
2. The user deliberately activates a scan action.
3. The application presents the exact scan scope, purpose, potentially sensitive categories, and privilege requirements.
4. The user explicitly confirms or cancels.
5. Only after confirmation may the scan orchestrator create a collector process or invoke a collector.
6. The user can cancel an active scan.
7. Results are validated, displayed, and optionally saved locally.

No startup, background, scheduled, timer-driven, idle-time, resume-triggered, or automatic retry scan is permitted. Opening saved history is not a scan and must not invoke collectors.

Enforce this boundary in the orchestration/service layer, not only by hiding or disabling a UI button. Design the scan-start API so a confirmed user action is required and test that cancellation/startup paths never invoke a collector.

## 4. Collection pipeline and dual-axis diagnostic status model

### 4.1 Scan execution pipeline

After explicit user consent has been granted:

1. Create a scan session with a unique `scanId`, UTC timestamp (`collectedAtUtc`), `timeZoneId`, `computerName`, `applicationVersion`, `collectorVersion`, `runtimeEnvironment`, and `schemaVersion` (`1.0`).
2. Execute independent read-only collectors asynchronously with bounded concurrency.
3. Record each collector's timestamps, `durationMs`, `source`, orthogonal statuses, `warnings`, actual `queryParameters`, `queryResultMetadata`, and `rawEvidenceRefId`.
4. Normalize raw results into the 51-triple admissibility domain via `IStatusNormalizer` while retaining `OriginalDataValidityStatus` and relevant original evidence.
5. Aggregate child statuses losslessly via `⊕`, `ChildFailureSummary`, and 10 recursive pre-aggregation checks, then validate the complete report via `ScanReportValidator`.
6. Persist the scan locally according to the user's selected behavior without touching remote hosts.
7. Generate exports or AI briefs only after a separate explicit user action, sensitive-information notice confirmation, and content preview.

A failure in one category or device must not discard successful results from other items; unknown or unavailable values must remain explicit.

### 4.2 Orthogonal status axes, Rule A, and the 51-triple admissibility domain

Collection execution state and device/item health conclusion are **strictly separated** across three orthogonal enums in `Core/Contracts/Status/`:

- **Axis 1 — `CollectionStatus` (7 states)**: `Success` | `Partial` | `Unsupported` | `Unavailable` | `PermissionDenied` | `Failed` | `Skipped`
- **Axis 2 — `DiagnosticFinding` (7 states)**: `Normal` | `Warning` | `Abnormal` | `CollectionFailed` | `Unsupported` | `Unavailable` | `Unknown`
- **Auxiliary Axis — `DataValidityStatus` (5 states)**: `Valid` | `Suspect` | `OutOfRange` | `Stale` | `Unverified`

Over all $7 \times 7 \times 5 = 245$ raw triples:

- **7×7 `(CollectionStatus, DiagnosticFinding)` Matrix (`49` pairs = `15` Allowed + `25` Forbidden + `9` Must Normalize)**:
  - **15 `Allowed`**: `(Success, Normal/Warning/Abnormal/Unknown)` [4], `(Partial, Warning/Abnormal/CollectionFailed/Unsupported/Unavailable/Unknown)` [6], `(Unsupported, Unsupported)`, `(Unavailable, Unavailable)`, `(PermissionDenied, Unavailable)`, `(Failed, CollectionFailed)`, `(Skipped, Unknown)` [5].
  - **9 `Must Normalize`**: `(Success, Unavailable)`, `(Partial, Normal)`, `(Unsupported, Unavailable)`, `(Unsupported, Unknown)`, `(Unavailable, Unknown)`, `(PermissionDenied, Unknown)`, `(Failed, Unavailable)`, `(Failed, Unknown)`, `(Skipped, Unavailable)`.
  - **25 `Forbidden`**: all remaining unpermitted pairs (always normalized safely away before entering reports; never produce `Normal`).
- **Rule A (`Normal => Valid`) & Non-success Rule 5**: Across all 7 `CollectionStatus` values, **`DiagnosticFinding == Normal` strictly requires `DataValidityStatus == Valid`** (`Success + Normal + Valid` is the single permitted healthy triple). All 5 non-success collection states (`Unsupported`, `Unavailable`, `PermissionDenied`, `Failed`, `Skipped`) strictly require `DataValidityStatus == Unverified` on the main axis while preserving pre-normalization validity in `OriginalDataValidityStatus` and `Warnings`.
- **51 Admitted / 194 Rejected Triples**: `1` (`Success + Normal + Valid`) + `15` (`Success + {Warning, Abnormal, Unknown} × 5 validities`) + `30` (`Partial × 6 non-Normal findings × 5 validities`) + `5` (`{5 non-success Allowed pairs} × Unverified`) = **`51` admitted triples**. Any of the remaining `194` unnormalized triples (`Normal + non-Valid`, `Partial + Normal + *`, `Forbidden`, or non-success with `rawDv != Unverified`) is **immediately rejected** at aggregation entry, `InitLeafSummary()`, and `ScanReportValidator` deserialization (`NormalFindingRequiresValidDataValidity`, `InvalidOrUnnormalizedChildEntry`, `NonSuccessCollectionStatusRequiresUnverifiedValidity`) until normalized through `StatusNormalizer`.
- **Empty Event Query Rule**: An empty `ReliabilityEventCollector` query defaults to `(Success, Unknown, Valid)` with `ReasonCode = NoMatchingEventsInQueryWindow` (never `Normal`); retention shorter than query window marks `Suspect`/`Stale`; denied log channels map to `(PermissionDenied, Unavailable, Unverified)`.

### 4.3 `StatusNormalizer` total function (`245 → 51`), two-layer non-circular predicates, and unique `P1..P24` priority

- **Dual Entrypoints & Two-Level Idempotence**:
  - `Normalize(RawStatusInput raw, StatusNormalizationContext? ctx = null)` freezes `OriginalDataValidityStatus = raw.DataValidityStatus` and closes all `245` raw inputs cleanly into the `51`-triple domain.
  - `Normalize(StatusNormalizationResult existing, StatusNormalizationContext? ctx = null)` **mandatorily inherits `preservedOriginDv = existing.OriginalDataValidityStatus`** (never overwriting it with main-axis `Unverified`), preserves the 51-domain output triple, and deduplicates structured `NormalizationWarning` records by `WarningDedupKey(WarningCode, SourceField, ReasonCode)` while keeping first-seen `SourceOrigin`.
  - Both **(A) Bare 51-triple Tuple Idempotence** and **(B) Full 5-field `StatusNormalizationResult` Idempotence** (`r1 == r2 == r3` across all `245 × 24 = 5,880` vectors, including non-success 5 original validities) hold cleanly.
- **6-Field Context Contract (`StatusNormalizationContext`)**: `(sourceType, reasonCode, exceptionCategory, recordCount, isQueryEmpty, dataValidityStatus)`.
- **Two-Layer Non-Circular Context Classification & Unique 5-Tier `P1..P24` Global Priority**:
  - **Layer 1 (Pure Context, zero `pair`/`Whitelist` references — `23` predicates, `103,682` abstract points, `253` pairs, 100% `hit_count == 1`)**:
    1. **Tier 1 (`P1`)**: `EC-M1` (`ctx == null`, `ContextState.Missing`).
    2. **Tier 2 (`P2–P8`)**: Hard conflicts `C1–C5c` (`EC-C1..EC-C7`, `ContextState.Conflict`; `C1_OutOfEnumRange > C2_DataValidityMismatch` grouped into `EC-C1 [P2]` with preserved intra-class codes). Non-short-circuit detection preserves secondary triggers in `SecondaryConflictReasons[]`, including concurrent `C5d` when a recoverable pure semantic intent violates the target pair's whitelist.
    3. **Tier 3 (`P9–P12`)**: Field-level missing `EC-M2..EC-M5` (`ContextState.Missing` — strictly higher priority than `EC-C8`, ensuring missing fields never fall through into `EC-C8`).
    4. **Pure-Context Valid Branches (`PureCtx(V1a..Vagg)`, 11 mutually exclusive classes)**: e.g., `PureCtx(V1c)` strictly isolates `DataMissing + {null, None}` from `PureCtx(V5)` (`{null, None, DataMissing} + NotFound`) on `Concrete \ {EventLog}` sources.
  - **Layer 2 (Target-Pair Joint Space — `24` classes `P1..P24`, `466,578` points, `276` pairs, 100% `hit_count == 1`, zero overlaps/gaps/empty classes)**:
    5. **Tier 4 (`P13`)**: Non-circular fallback **`EC-C8` / `C5d`** (`ContextState.Conflict`, `EC-C8 := ∨_v (PureCtx(v) ∧ ¬Whitelist(pair, v, ctx))`; `5,708` verified points; provably disjoint from every `EC_V(v)` and strictly below `Missing P9–P12`, above `Valid P14–P24`).
    6. **Tier 5 (`P14–P24`)**: 11 admitted whitelist classes `EC_V(v) := PureCtx(v) ∧ Whitelist(pair, v, ctx)` (`ContextState.Valid`), dispatching deterministically across all 9 `Must Normalize` pairs (`1A/1B` and `2A/2B`–`9A`) and safety fallbacks (never outputting `Normal`).

### 4.4 Lossless aggregation (`⊕`) and recursive `ChildFailureSummary` consistency

- **`CollectionStatus` Semilattice (`⊕`)**: Commutative, associative, idempotent (`7^3 = 343` triples) join with top element `Partial`, governed by four closed deterministic rules aligned strictly to the 49-cell semantic truth table:
  1. `if (a == b) return a;` (idempotence across all 7 states);
  2. `if (a == Partial || b == Partial) return Partial;` (`Partial` absorbing top element);
  3. `if (a == Success || b == Success) return Partial;` (any distinct mix of `Success` and non-`Success` yields `Partial`);
  4. Mixed distinct non-success pairs (`Failed`, `PermissionDenied`, `Unavailable`, `Unsupported`, `Skipped`): **select the operand with higher `NonSuccessRank`** (`Failed(5) > PermissionDenied(4) > Unavailable(3) > Unsupported(2) > Skipped(1)` — never collapses all mixed pairs unconditionally to `Failed`; e.g., `Unavailable ⊕ Unsupported == Unavailable`, `PermissionDenied ⊕ Skipped == PermissionDenied`, `Unsupported ⊕ Skipped == Unsupported`).
  Empty aggregation throws unless `isExplicitlySkipped == true` (`-> Skipped`).
- **7-Level Diagnostic Rank, Strict 5-Level Validity Order & 6-Leaf Minimum Floor Contributions**:
  - `BaseRank`: `Abnormal(6) > Warning(5) > CollectionFailed(4) > Unavailable(3) > Unsupported(2) > Unknown(1) > Normal(0)`.
  - `ValidityRank` (`0..4` strict total order): `OutOfRange(4) > Suspect(3) > Stale(2) > Unverified(1) > Valid(0)` with `ValidityFloorRank`: `OutOfRange/Suspect/Stale (rank >= 2) => 5 (Warning)`, `Unverified (rank == 1) => 1 (Unknown)`, `Valid (rank == 0) => 0 (Normal)`.
  - **6-Leaf Minimum Floor Table (`MinDiagRank` / `MinValidityRank`)**: `Failed => (4 [CollectionFailed], 1 [Unverified])`, `PermissionDenied => (3 [Unavailable], 1 [Unverified])`, `Unavailable => (3 [Unavailable], 1 [Unverified])`, `Unsupported => (2 [Unsupported], 1 [Unverified])`, **`Skipped => (1 [Unknown], 1 [Unverified])`**, `Success => (0 [Normal], 0 [Valid])`.
  - **Deterministic Mixed-Leaf Formulas**: `min_req_diag_rank(s)` = `4` if `FailedCount > 0`, else `3` if `PermissionDeniedCount > 0 || UnavailableCount > 0`, else `2` if `UnsupportedCount > 0`, else **`1` if `SkippedCount > 0`**, else `0`; `min_req_validity_rank(s)` = **`1` (`Unverified`) if `nonSuccessCount > 0` else `0` (`Valid`)**, where `nonSuccessCount = FailedCount + PermissionDeniedCount + UnavailableCount + UnsupportedCount + SkippedCount`.
- **`ChildFailureSummary` (10 required fields)**: `SuccessCount`, `FailedCount`, `PermissionDeniedCount`, `UnavailableCount`, `UnsupportedCount`, `SkippedCount`, `TotalLeafCount`, `MaxDiagnosticRank` (`0..6`), `MaxDataValidityRank` (`0..4`), `HasMaskedFailureUnderHigherSeverity` (with `[JsonIgnore]` C# computed `WorstDataValidityStatus` bijective over `0..4`).
- **Deduplicated L1..L4+ Rollup, 10 Recursive Rules & Four-Way Cross-Consistency Constraints (`A–E`)**:
  - `InitLeafSummary(leaf)` enforces Rules 3–5 + Rule A (`Normal => Valid`), rejecting invalid leaves immediately before initializing counts and ranks (`Skipped` leaf initializes `MaxDiagnosticRank >= 1`, `MaxDataValidityRank = 1`).
  - Parent aggregation sums existing `NestedFailureSummary` leaf counts without double-counting composite children and merges `MaxDiagnosticRank` / `MaxDataValidityRank` via pure `max`; `HasMaskedFailureUnderHigherSeverity = (min_req_diag_rank(merged) > 0) && (BaseRank(aggDf) > min_req_diag_rank(merged))` is recomputed purely per layer.
  - All L1..L4+ aggregation entries, summary initialization, and `ScanReportValidator` JSON deserialization retain all **10 recursive rules** without relaxation AND strictly enforce **Constraints A–E** across `(leaf counts, MaxDiagnosticRank, MaxDataValidityRank, outer status)`:
    - **Constraint A**: `s.MaxDiagnosticRank >= min_req_diag_rank(s)` (forcing `SkippedCount > 0 => MaxDiagnosticRank >= 1`);
    - **Constraint B**: `s.MaxDataValidityRank >= min_req_validity_rank(s)` (forcing any `nonSuccessCount > 0 => MaxDataValidityRank >= 1 [Unverified]`);
    - **Constraint C**: `s.MaxDiagnosticRank >= ValidityFloorRank(s.MaxDataValidityRank)`;
    - **Constraint D**: `s.MaxDiagnosticRank == 0` strictly implies `nonSuccessCount == 0 && s.MaxDataValidityRank == 0`;
    - **Constraint E**: `outer.CollectionStatus == RecomputeCollectionStatusFromCounts(s)` (via exact `NonSuccessRank` `⊕`), `BaseRank(outer.DiagnosticFinding) >= s.MaxDiagnosticRank`, and `ValidityRank(outer.DataValidityStatus) >= s.MaxDataValidityRank`. Any violation throws immediately.

## 5. PowerShell integration boundary

PowerShell is a controlled collection backend, not the application UI and not an unrestricted command console.

- Launch a separate non-interactive child process using a fixed, application-shipped script path.
- The project must support both PowerShell 7 and Windows PowerShell 5.1. Prefer PowerShell 7 when available; retain a tested 5.1 path.
- Both versions require explicit integration-test evidence for process launch, non-interactive execution, UTF-8 JSON, required CIM/commands, stdout/stderr, exit codes, timeout, cancellation, and non-admin behavior. Record the actual runtime version; never claim support for an untested version.
- Use explicit arguments, a controlled working directory, and predictable UTF-8 output.
- Capture stdout, stderr, exit code, elapsed time, timeout, and cancellation.
- Emit machine-readable JSON on stdout; diagnostic messages belong on stderr.
- Never build command text from user-entered strings or collected device values.
- Never execute event messages, device names, registry values, or other collected content.
- Do not change machine-wide execution policy.
- Do not silently elevate. Ordinary collection should not require administrator rights; a later collector needing elevation must be separately explained and explicitly consented.
- Terminate the child process tree safely on cancellation or timeout.
- No network requests, telemetry, uploads, registry writes, driver changes, or system configuration changes.

## 6. Windows data sources, full PnP 8-bucket classification, and sensor metadata

### 6.1 Initial Windows data-source map

| Information | Candidate sources | Important limitations |
|---|---|---|
| OS, computer, BIOS, CPU, board | CIM/WMI and Windows APIs | Firmware fields may be missing or vendor-specific |
| Memory modules | Win32_PhysicalMemory and related CIM | Timings/channel topology may not be exposed |
| GPU/display | CIM, DisplayConfig APIs, EDID | WMI memory/mode fields can be inaccurate |
| Storage | Storage cmdlets, CIM, supported health interfaces | SMART/NVMe health depends on controller and driver |
| PnP devices | PnP cmdlets, CIM, SetupAPI | Preserve problem codes, presence/hidden flags, and hardware IDs |
| Drivers | Signed-driver CIM data, PnP/SetupAPI | Signature and date fields vary |
| Network | NetAdapter cmdlets and IP configuration APIs | IP/MAC values may identify the user/network |
| System/application errors | Event Log APIs / Get-WinEvent | Access and retention vary by channel |
| Unexpected shutdowns | Relevant System providers and event IDs | Evidence of an event, not proof of root cause |
| Reliability history | RAC data where present | Availability varies by Windows configuration |
| WER | Windows Error Reporting metadata | Paths/messages may contain personal information |

The collector must report unsupported, unavailable, or permission-denied sources explicitly rather than silently omit them.

### 6.2 Universal PnP deduplication, 3-layer origin classification, and 8-bucket accounting

Full PnP enumeration serves as the system-wide device baseline (never restricted to a small fixed subset of device classes):

- **Deterministic Deduplication**: Every enumerated node is deduplicated first by `NormalizedUpperInstancePath = InstancePath.Trim().ToUpperInvariant()`; conflicting attributes across sources merge into the most complete record and emit `DuplicateInstancePathMerged`.
- **3-Layer `DeviceOriginClassifier` (Strict separation of heuristic bus clues vs verified physical hardware)**:
  1. **Gate Check**: Missing `HardwareIds`/`CompatibleIds` OR unrecognized enumerator/bus yields `OriginUnknown` (`isVirtualOrSoftware = null`).
  2. **Contradiction Check**: Simultaneous strong-virtual evidence and independent physical anchor yields `OriginUnknown`.
  3. **Layer 1 — Strong Virtual/Software Evidence**: `ROOT\*`, `SWD\*`, `VMBUS\*`, `MS_*`, `*VIRTUAL*`, `LOOPBACK`, `QEMU*`, `VBOX*`, `VMWARE*`, virtual PCI vendors (`VEN_15AD`/`80EE`/`1414`/`1AF4`/`1B36`/`1234`/`5853`), known virtual services/classes/buses -> **`ConfirmedVirtualOrSoftware`** (`isVirtualOrSoftware = true`).
  4. **Layer 2 — Independent Physical Anchor**: `IsVirtualMachineGuest == false && HasVerifiedPhysicalSlotOrFirmwareAnchor == true` (never satisfied by user-mode read-only PnP/CIM heuristic fields alone) -> **`ConfirmedPhysical`** (`isVirtualOrSoftware = false`).
  5. **Layer 3 — Bus/Class Heuristics Only**: Physical bus/enumerator/service/class heuristics without Layer-2 anchor -> **`BusReportedHardware`** (`isVirtualOrSoftware = null`, **anti-misjudgment guarantee: NEVER promoted to `ConfirmedPhysical`**).
  6. **Zero Signal Fallback**: -> **`OriginUnknown`** (`isVirtualOrSoftware = null`).
- **Deterministic 8-Bucket `DevicePresenceBucket` Tree** (covering the 4 core present/virtual/historical/hidden distinctions plus explicit unknown/bus-reported/unclassified isolation):
  1. **`PresenceUnknown`** (`isPresent == null`): counted in `totalEnumeratedDevices` and standalone `presenceUnknownCount`; **strictly excluded from `presentDevicesTotal`** and non-present counts.
  2–5. **Present Buckets** (`isPresent == true`, summed cleanly into `presentDevicesTotal` with distinct sub-counts): **`PresentPhysical`**, **`PresentBusReportedHardware`** (never conflated with `ConfirmedPhysical`), **`PresentVirtualOrLogical`**, and **`PresentUnclassified`**.
  6. **`HistoricalDisconnected`** (`isPresent == false` with `problemCode == 45`, `lastRemovalDateUtc != null`, or `lastArrivalDateUtc != null` outside `ROOT\`/`SWD\`): evaluated before `HiddenOrNonPresent`; **`Code 45` disconnected state alone never triggers `Abnormal`**.
  7–8. **`HiddenOrNonPresent`** (`isPresent == false` with `isHidden == true` or `ROOT\`/`SWD\`) and **`UnclassifiedNonPresent`** (remaining `isPresent == false`), counted under `nonPresentDevicesTotal`.

### 6.3 Required sensor & hardware health metadata contract

Every hardware/telemetry metric in `sensors[]` MUST carry:
- **`value`**, **`unit`** (or explicit null/none unit if dimensionless), **`source`**, **`collectedAtUtc`**, and **`readMethod`** (actual CIM/API mechanism);
- **`validityCheck`**: 5-state `DataValidityStatus` (`Valid`, `Suspect`, `OutOfRange`, `Stale`, `Unverified`) plus explicit `reason`;
- **`referenceThresholdBasis`**: rule/threshold justification used for evaluation;
- Orthogonal **`collectionStatus`**, **`diagnosticFinding`**, and **`rawEvidenceRefId`**.

Unverified readings MUST NOT be treated as calibrated instrument facts; implausible or out-of-range readings (e.g., `-273°C`) without verified fault evidence map via normalization to `OutOfRange + Warning` (never `Normal`).

## 7. Result contract, completeness accounting, and schema versioning

### 7.1 Canonical Schema v1 structure (`ScanReport`)

The canonical scan result (`schemaVersion = "1.0"`) is a versioned JSON document containing:
- **Top-level session & runtime context**: `schemaVersion` (`"1.0"`), `scanId`, `collectedAtUtc`, `timeZoneId`, `computerName` (unknown must be explicit), `applicationVersion`, `collectorVersion`, and `runtimeEnvironment` (`powerShellEdition`, `powerShellVersion`, `isAdministrator`).
- **Structured evidence sections**: `categories[]`, `devices[]`, `drivers[]`, `interfacesAndBuses[]`, `sensors[]`, `storageHealth[]`, `systemEvents[]`, `collectionGaps[]`, `rawEvidenceRefs[]`, and **`completeness` (`CollectionCompleteness`)**.
- **Category & Item fields**: stable `id`/`name`, orthogonal `collectionStatus`, `diagnosticFinding`, `validityStatus` (plus `originalDataValidityStatus` when preserved), `source`, `collectedAtUtc`, `durationMs` (where measurable), structured payload, `warnings`, actual `queryParameters`, `queryResultMetadata`, `rawEvidenceRefId`, and optional `childFailureSummary` on composite nodes (`Partial` requires non-null `childFailureSummary`).

`TASK-0001` must implement and test this complete contract; omitting `timeZoneId`, `applicationVersion`, or required status/completeness fields is forbidden. `queryParameters` must reflect actual execution parameters and must never contain secrets or arbitrary command text.

### 7.2 `ChildFailureSummary` serialization & `CollectionCompleteness` invariants

- **`childFailureSummary` Schema v1 (10 required camelCase fields)**: `successCount`, `failedCount`, `permissionDeniedCount`, `unavailableCount`, `unsupportedCount`, `skippedCount`, `totalLeafCount`, **`maxDiagnosticRank` (`0..6`)**, **`maxDataValidityRank` (`0..4`)**, and `hasMaskedFailureUnderHigherSeverity`. (`WorstDataValidityStatus` is a `[JsonIgnore]` C# computed projection from `MaxDataValidityRank`, never duplicated in JSON.)
- **`CollectionCompleteness` Closed-Loop Accounting**:
  - Device coverage: `totalEnumeratedDevices == presentDevicesTotal + nonPresentDevicesTotal + presenceUnknownCount`, `presentDevicesTotal == presentPhysicalCount + presentBusReportedHardwareCount + presentVirtualCount + presentUnclassifiedCount`, and `nonPresentDevicesTotal == historicalDisconnectedCount + hiddenOrNonPresentCount + unclassifiedNonPresentCount`.
  - Per-granularity conservation: status/validity count maps (`deviceCollectionStatusCounts`, `deviceDiagnosticFindingCounts`, `categoryCollectionStatusCounts`, `categoryDiagnosticFindingCounts`, `sensorValidityCounts`, `sensorCollectionStatusCounts`, `sensorDiagnosticFindingCounts`) must sum strictly to `totalEnumeratedDevices`, `totalCategories`, and `totalSensorMetrics`, alongside `collectionGapsCount` and `countingMethod`. Top-level status or counts may never mask partial/per-device failures.

### 7.3 Schema v1 evolution and strict deserialization gate

- **Backward-compatible evolution (`1.0 → 1.1 → 1.2`)**: Minor revisions may only append optional fields or new enum members without mutating or removing existing semantics. Structural breaking changes increment major version to `2.0` with explicit `IScanSchemaReader` migration support in `Core`.
- **Tolerant unknown-field read vs strict contract validation**: Deserialization ignores unrecognized forward-extension fields cleanly, **but `ScanReportValidator` and `[JsonRequired]` strictly forbid silently defaulting missing `maxDiagnosticRank` or `maxDataValidityRank` to `0`**, forbid any `diagnosticFinding == "Normal"` paired with non-`"Valid"` validity (`NormalFindingRequiresValidDataValidity`), enforce all 10 recursive `ChildFailureSummary` consistency checks plus four-way Constraints A–E (`min_req_diag_rank` with `skippedCount > 0 => 1`, `min_req_validity_rank` with `nonSuccessCount > 0 => 1`, `ValidityFloorRank`, zero-rank consistency, and exact `NonSuccessRank` `⊕` count folding), validate UTC ISO-8601 timestamps and cross-object reference integrity (`deviceId`, `driverRefId`, `rawEvidenceRefId`), and require synthetic-only values in repository fixtures (zero real machine IDs or real user scans).

## 8. Local persistence, unified 4-artifact export bundle, and privacy gates

- **Local scan history**: Store per-scan JSON files under the current user's `LocalAppData` directory (initially one JSON file per scan; revisit SQLite only if indexing/comparison demands justify it; `C-02` standalone project vs `Core/Persistence/` remains pending Project Lead approval). Never store real user scan exports inside the repository.
- **Read-only history isolation**: Opening, inspecting, or deleting saved history must never invoke collectors or initiate a new scan; corrupted local JSON files are isolated safely without crashing the app.
- **Explicit export flows across phases**:
  - **Phase 1**: Raw canonical JSON export (`完整诊断数据.json` / snapshot JSON) only, without creating `WinDeviceInspector.Reporting`.
  - **Phase 4 (`WinDeviceInspector.Reporting`)**: Produces the unified ZIP report bundle via BCL `System.IO.Compression.ZipArchive`, packaging all **4 required artifacts**:
    1. `完整诊断数据.json`: canonical normalized JSON snapshot preserving raw evidence refs, orthogonal statuses, sources, and completeness (primary AI analysis input).
    2. `设备状态清单.xlsx`: human-oriented filtering/review workbook (recommended `ClosedXML`) containing **11 sheets**: `诊断总览`, `全部当前设备` (strictly one row per present device), `异常设备`, `警告设备`, `隐藏/断开/历史设备`, `驱动信息`, `接口与总线`, `硬件传感器`, `系统事件`, `采集失败与无法检测项目`, and `采集完整性`.
    3. `诊断总览报告.html`: safe human-readable diagnostic summary, anomaly list, event timeline, and detailed findings.
    4. `AI分析说明.md`: self-contained Markdown analysis prompt, Schema/status definitions, scope, and explicit collection limitations.
- **Unified pre-export privacy notice and hard cancel gate**:
  - Before any export save dialog opens (Phase 1 raw JSON export, Phase 4 full ZIP package, or optional redacted copy), the export gate MUST show likely sensitive data categories (computer name, username, serial numbers, device instance paths/IDs, file paths, IP/MAC addresses, event text) and ask the user to continue or cancel.
  - Canceling MUST immediately return `ExportResult.Canceled`, with zero save-dialog invocations, zero temp files, and zero bytes written.
- **Strict separation of original raw evidence and optional redacted share copy**:
  - Original local/exported JSON evidence remains **100% unmodified** (the warning never implies silent redaction).
  - Any optional user-filtered or redacted share copy (Phase 4) is generated as an explicitly labeled separate artifact alongside preview controls so raw evidence integrity is never compromised.

## 9. Privacy and sharing

- Explain collection scope and purpose before each scan.
- Warn that identifiers, serial numbers, usernames, machine names, paths, IP/MAC addresses, and event text may be sensitive.
- Raw JSON export must show a one-time warning before the save dialog, naming likely sensitive categories. If the user cancels, no save dialog or file write may occur.
- Keep raw local evidence separate from the shareable content the user selects.
- Before generating a shareable report or AI brief, show the actual content and let the user include/exclude fields and categories.
- Do not silently redact fields the user expects to inspect, and do not silently expose sensitive fields.
- No automatic upload, telemetry, cloud sync, or AI-provider connection.

## 10. Reliability evidence and interpretation

Preserve both normalized fields and relevant original event evidence: channel, provider, event ID, record ID, level, timestamp, machine context, message, and selected event data. Original XML may be retained where useful, bounded in size, and handled as potentially sensitive.

Build timelines by timestamps but do not equate correlation with causation. Kernel-Power 41 and EventLog 6008 indicate an unexpected shutdown was observed; neither alone identifies whether the cause was power loss, forced reset, crash, or another failure. BugCheck 1001 and dump metadata add evidence but still require interpretation.

## 11. Testing strategy

- Unit-test schema parsing, validation, status handling, serialization, and version compatibility.
- Test the consent gate: app startup and Cancel must not invoke a collector.
- Test process timeout, cancellation, stderr/stdout handling, non-zero exit, and malformed JSON.
- Test local history save/load/delete and corrupt-entry handling.
- Use synthetic fixture events for event normalization and correlation.
- Integration-test collectors on supported Windows versions and non-admin accounts.
- Test partial failure and unsupported data sources.
- Test report previews and user-selected field inclusion.
- Record Windows build and PowerShell version in integration-test evidence.


## 12. Complete device diagnostics architecture requirements

The confirmed product-level scope is defined in [完整设备诊断与报告导出需求](完整设备诊断与报告导出需求.md). The following constraints apply when architecture and collectors are expanded:

### 12.1 Enumeration and device identity
- Treat Windows PnP enumeration as the baseline for current device coverage; do not limit collection to a fixed list of major hardware classes.
- Preserve device class, friendly name, manufacturer, hardware/compatible IDs, instance path, parent/location path, bus/interface association, status, Problem Code, and driver metadata where available.
- Keep current devices distinct from hidden, disconnected/history, virtual, and logical devices. Hidden/history presence alone is not an abnormal result.
- Define and test device-counting rules to avoid double-counting device nodes, interfaces, controllers, and child devices.

### 12.2 Collector and evidence model
- Use independently testable collectors for PnP/device status, driver metadata, hardware inventory, supported sensors/health, interface/bus details, and system reliability events.
- Preserve normalized fields and useful original evidence. Every data item must identify source, timestamp, unit where applicable, actual query/window, collection outcome, and limitations.
- Add a first-class collection-completeness model. A top-level scan success flag must not conceal per-device or per-source failures.
- Preserve raw OS problem codes and event identifiers alongside normalized statuses.
- Separate evidence collection from diagnosis. Any summary/risk label must include the rule/threshold basis and confidence limitations.

### 12.3 Unified diagnostic outcomes

The product-level outcome vocabulary is Normal, Abnormal, Warning, CollectionFailed, Unsupported/Unavailable, and Unknown. Preserve the raw Windows state independently. A missing or unsupported value is never Normal; a failed read is not automatically proof of hardware failure; suspicious values without reliable thresholds are Warning/Unknown rather than fabricated Abnormal.

### 12.4 Reporting architecture

- JSON remains the canonical structured evidence format.
- XLSX is a human-oriented workbook with one row per device in the all-devices sheet and separate sheets for abnormal/warning devices, drivers, interfaces, sensors, events, historical/hidden devices, and collection gaps.
- HTML is the readable diagnostic overview.
- AI analysis instructions are a self-contained Markdown artifact.
- The export coordinator packages JSON + XLSX + HTML + AI instructions into a ZIP after user review and explicit export action.
- Export must preserve raw evidence. Any optional redacted/share copy must be clearly distinguished from the original evidence.

### 12.5 Architectural impact gate

The new product baseline may affect project boundaries, Core contracts/schema, Collectors, Diagnostics, Reporting, persistence, test fixtures, and export/privacy flows. Before TASK-0001 Phase B is authorized, the structure proposal must be reviewed against this broader target and the implementation task brief must be updated or superseded without overwriting its historical version. This section does not itself authorize implementation or bypass C-02.
