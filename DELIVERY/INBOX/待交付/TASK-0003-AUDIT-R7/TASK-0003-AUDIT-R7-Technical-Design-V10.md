# `TASK-0003-AUDIT-R7` 技术设计方案 V10（形式化闭环终版）

- **仓库**：`r3v01nter/WinDevice-Inspector`
- **基线分支**：`delivery/TASK-0003-StageE-Expanded`
- **代码/脚本基线**：`3d68eac6b0e9527db2463fcf11ccdbfa5b37c01b`
- **文档基线**：V9 commit `314c544d67c0d289e5931f40022eb04417f81cc0`（父提交 V8 `fde7595678dadb949cfb6ac21d01aaa275caa73f`；本版保留 V6、V7、V8、V9 原文件不覆盖）
- **检测器目标版本**：`R7-ipaddress-positional-v10`
- **已通过且原样保留的明确引用规范**：
  1. **HMAC-SHA256 与全渠道零泄露规范**：`address_group_id = hmac.new(run_salt, canonical_ipv6.encode("utf-8"), hashlib.sha256).digest()[:12].hex()`（前 12 字节 / 96 bit / 24 位小写十六进制字符，仅单次运行内部关联；原始 IPv6、`run_salt`、未脱敏上下文与内部哨兵 `<WDI_S_...>` 严禁泄露至 JSON、stdout、stderr、日志与异常）。规范出处：`DELIVERY/INBOX/待交付/TASK-0003-AUDIT-R7/TASK-0003-AUDIT-R7-Technical-Design-V6.md` 第六节（commit `c739de20de66f9a7e5082b5c7e5c43387c60add6`）。
  2. **独立候选扫描器主流程、收紧版命名空间白名单及全部 8 个辅助函数规范**：规范出处：`DELIVERY/INBOX/待交付/TASK-0003-AUDIT-R7/TASK-0003-AUDIT-R7-Technical-Design-V7.md` 第二节（commit `ea53a42ecbae128f8a455a1f806d3544cb661c0b`，主流程）与 `DELIVERY/INBOX/待交付/TASK-0003-AUDIT-R7/TASK-0003-AUDIT-R7-Technical-Design-V8.md` 第二节 `V8-02`（commit `fde7595678dadb949cfb6ac21d01aaa275caa73f`，Blob SHA `cacfa1ee0299cc008d29bb65cf68fcb92f04d27a`，收紧版白名单与 8 个辅助函数定义）。白名单拒绝后交由可疑片段分类机制处理，绝不直接断言为合法 IPv6。
  3. **完整 256-bit SHA-256 告警事件 ID（64 位小写十六进制）与显式碰撞检测**：规范出处：`DELIVERY/INBOX/待交付/TASK-0003-AUDIT-R7/TASK-0003-AUDIT-R7-Technical-Design-V9.md` 第 4.1 节（commit `314c544d67c0d289e5931f40022eb04417f81cc0`）。
- **阶段边界声明**：本文件为纯技术设计方案 V10。未修改任何 `src/`、`tests/` 或现有脚本，未运行 Python/PowerShell 验证，未启动 Antigravity 本机执行，未触碰 `main`，未进入 Stage F。等待 ChatGPT 独立审核明确批准后方可进入编码阶段。

## 一、`V10-01`：严格区分数量级缺口与位置级缺失（禁止任意分配给具体地址）

### 1.1 数量级缺口与位置级缺失分离原则

1. **废除 V9 第 81–85 行的“从左到右按 `deficit` 任意标记具体记录为 `provably_missing_ph=True`”逻辑**。
2. **数量级缺口（行/组级独立证据）**：当 DP 无法唯一对齐（`M != 1`）或跨行组发生歧义，但扣除已证实残留与原始已有占位符后仍存在缺口：
   $$\text{deficit} = \max(0,\; (K_{\text{surv}} - r_{\text{proven\_res}}) - \max(0,\; n_{\text{san}} - n_{\text{pre\_raw}}))$$
   该缺口记入独立证据字段 **`ipv6_detection.unattributed_missing_placeholder_deficit_count`**（直接触发 **`FAIL`**，确保绝不漏报缺失），但**严禁**据此随意把某个具体 `RawOccurrenceRecord` 标为 `UNPROCESSED`。
3. **位置级缺失（单记录 `UNPROCESSED` 唯一准入条件）**：仅当存在针对**该具体原始出现位置 `rec`** 的唯一位置证据时，才允许标记 `UNPROCESSED`：
   - 场景 2 整行缺失（`cross_line_status == "MISSING_LINE"`）；
   - 阶段 A 在该原始区间 `[s_j, e_j)` 命中删除（`phase_a_status == "DELETED"`）；
   - 阶段 A 在 `[s_j, e_j)` 发生部分改写且该位置唯一槽位窗口命中 M4 残片（`phase_a_status == "PARTIAL_OR_AMBIGUOUS"` 且 `unique_slot_fragment_matched == True`）；
   - 行内 DP 返回 `M == 1` 且通过弱锚点门禁，但预期槽位 `P_j` 未命中 `S_phs`（`dp_unique_line == True` 且 `dp_slot_matched == False`）。
4. **无唯一位置证据时的归属**：凡不具备上述唯一位置证据且无法证明 `REDACTED` 的原始记录，一律归入 **`UNPROVABLE`**。

### 1.2 修订后的 `resolve_raw_occurrence_bucket(rec)` 与 `CONSUMED_BY_OUTER` 强排除条件

```python
def resolve_raw_occurrence_bucket(rec: dict) -> str:
    # 优先级 1：存在唯一位置或唯一组内来源证据的残留有效 IPv6 -> FAIL
    if rec["residual_matched"]:
        return "RESIDUAL_FROM_RAW"

    # 优先级 2：存在针对该具体出现位置的唯一缺失/未处理证据 -> FAIL
    if (
        rec["cross_line_status"] == "MISSING_LINE"
        or rec["phase_a_status"] == "DELETED"
        or (rec["phase_a_status"] == "PARTIAL_OR_AMBIGUOUS" and rec["unique_slot_fragment_matched"])
        or (rec["dp_unique_line"] and not rec["dp_slot_matched"])
    ):
        return "UNPROCESSED"

    # 优先级 3：CONSUMED_BY_OUTER 必须同时满足完整独占外层证明，且显式排除残片、残留与跨行歧义 -> MANUAL_REVIEW
    if (
        rec["phase_a_status"] == "CONSUMED_CONTIGUOUS"
        and rec["phase_a_is_exclusive_owner"]
        and rec["cross_line_status"] == "UNIQUE_PAIRED"
        and not rec["residual_matched"]
        and not rec["unique_slot_fragment_matched"]
        and not rec["line_has_any_ipv6_residual_or_fragment"]
    ):
        return "CONSUMED_BY_OUTER"

    # 优先级 4：跨行歧义、阶段 A 非 CLEAN、DP 未唯一对齐或无法证明具体来源 -> NOT VERIFIED
    if (
        rec["cross_line_status"] != "UNIQUE_PAIRED"
        or rec["phase_a_status"] != "CLEAN"
        or not rec["dp_unique_line"]
        or not rec["dp_slot_matched"]
    ):
        return "UNPROVABLE"

    # 优先级 5：全链路唯一证明脱敏成功 -> PASS 候选
    return "REDACTED"
```

### 1.3 三组可手算反例（证明数量缺口绝不伪装为位置证据）

1. **反例 1（重复锚点 + 数量缺口，禁止从左到右任意定罪）**：
   - 原始行：`A=fe80::1 | A=2001:db8::1`（`K_surv=2, n_pre_raw=0`）；脱敏行：`A=<REDACTED_IPV6> | A=CORRUPTED`（`n_san=1`，锚点 `A=` 重复导致 DP `M=0` 且无唯一槽位窗口）。
   - 计算：`deficit = max(0, (2 - 0) - max(0, 1 - 0)) = 1` → `unattributed_missing_placeholder_deficit_count += 1`（触发 **`FAIL`**）；两条原始记录均无唯一位置证据，均归入 **`UNPROVABLE`**（不把 `fe80::1` 任意定罪为 `UNPROCESSED`）；脱敏侧 1 个占位符归 `unattributed_placeholder_count`。最终判定：**`FAIL`**。
2. **反例 2（残留与数量缺口同行共存）**：
   - 原始行：`A=fe80::1 | A=2001:db8::1`（`K_surv=2`）；脱敏行：`A=fe80::1 | A=CORRUPTED`（`n_san=0`，残留 1 个 `fe80::1` 且 `A=` 重复导致 DP `M=0`）。
   - 计算：`fe80::1` 在本行原始记录中唯一出现（计数 = 1），唯一绑定为 `RESIDUAL_FROM_RAW`（`r_proven_res = 1`）；剩余缺口 `deficit = max(0, (2 - 1) - 0) = 1` → `unattributed_missing_placeholder_deficit_count += 1`（**`FAIL`**）；`2001:db8::1` 因无唯一位置窗口归入 **`UNPROVABLE`**（既未被 `has_residual_v6` 抹零，也未伪造位置证据）。最终判定：**`FAIL`**。
3. **反例 3（外层吞并与跨行歧义/残片冲突）**：
   - 原始行 `C:\Users\alice\fe80::1` 经阶段 A 连续单段吞并（`phase_a_status="CONSUMED_CONTIGUOUS", is_exclusive_owner=True`），但该行所在 `CtxSig` 发生跨行歧义（`cross_line_status="AMBIGUOUS_GROUP"`）。
   - 计算：优先级 3 因 `cross_line_status != "UNIQUE_PAIRED"` 显式拒绝 `CONSUMED_BY_OUTER`，落入优先级 4 **`UNPROVABLE`**（`NOT VERIFIED`，阻断 `PASS`）。

## 二、`V10-02`：修正跨行重复 `canonical` IPv6 绑定与占位符严格区分

### 2.1 跨行重复 `canonical` IPv6 禁止任意绑定规则

在任意多行同签名组 `sig`（`n_raw >= 2`）中，若脱敏组 `G_san[sig]` 存在残留有效 IPv6（共 `S_res(sig)` 个）：
1. 全部 `S_res(sig)` 个均计入 `residual_count`（确定触发 **`FAIL`**）。
2. **逐 `canonical` 唯一来源判定**：对每个残留地址的规范值 `c`：
   - 仅当 `c` 在 `G_raw[sig]` 全部原始记录中出现次数 **严格等于 1**，且在 `G_san[sig]` 残留中出现次数 **严格等于 1** 时，才具备组内唯一来源证据 → 允许绑定该唯一原始记录 `residual_matched = True`（归入 `RESIDUAL_FROM_RAW`）；
   - 若 `c` 在 `G_raw[sig]` 中出现 **$\ge 2$ 次**（重复 `canonical` IPv6 跨行无法区分来源），**严禁任意挑选某一行原始记录绑定**！该残留记入 **`ipv6_detection.unattributed_residual_count`**（属于 `residual_count` → **`FAIL`**），而 `G_raw[sig]` 中对应的全部重复原始记录均保持 **`UNPROVABLE`**。

### 2.2 占位符四类严格区分（不混用原始已有、新增、额外与未归属）

对每个跨行歧义组 `sig`（无逐行/逐位置对应时），设原始已有占位符基线为 `R_pre(sig)`、原始有效 IPv6 总数为 `R_occ(sig)`、已证唯一来源残留数为 `r_proven_res`、脱敏侧全部占位符数为 `S_ph(sig)`：
- **可证明的无来源额外占位符**：`group_extra = max(0, S_ph(sig) - (R_occ(sig) + R_pre(sig)))` → 计入 `extra_placeholder_count`（**`FAIL`**，已正确扣除 `R_pre(sig)`，绝不把原始已有占位符误判为额外占位符）；
- **可证明的新增占位符缺口**：`group_deficit = max(0, (R_occ(sig) - r_proven_res) - max(0, S_ph(sig) - R_pre(sig)))` → 计入 `unattributed_missing_placeholder_deficit_count`（**`FAIL`**，同样先扣除 `R_pre(sig)`）；
- **脱敏侧无法逐位置归属的占位符**：`group_unattributed = S_ph(sig) - group_extra` → 计入 `unattributed_placeholder_count`（**`NOT VERIFIED`**，因为无行级对应时无法把脱敏侧具体哪个占位符证明为 `pre_existing` 或 `redacted`）；
- 同步记录原始侧统计基线 `raw_pre_existing_placeholder_baseline += R_pre(sig)`，保持四桶恒等式 `group_pre_existing_proven(0) + group_redacted_proven(0) + group_extra + group_unattributed == S_ph(sig)` 严格成立。

### 2.3 八种跨行场景完整闭环表（明确可证明 / 仅统计 / 必须标未知）

| 场景与输入条件 | 可证明的量（Proven） | 仅统计的量（Observed） | 必须标未知的量（Unknown/Unprovable） | 输出状态（IPv6 / 全局） |
| :--- | :--- | :--- | :--- | :--- |
| **1. `n_raw == 1, n_san == 1`（双向唯一）** | 行级唯一配对；行内 DP `M==1` 时逐位置证明 `redacted`、`pre_existing`、`extra`、`missing_expected_v6`；唯一绑定 `RESIDUAL_FROM_RAW` | 行号漂移标记 `line_structure_drifted`、`R_pre`、`S_ph` | 若 DP `M!=1`，无唯一位置证据的原始记录标 `UNPROVABLE`，余量占位符标 `unattributed` | 无漂移由行内决定；有漂移全局 **`FAIL`** |
| **2. `n_raw > 0, n_san == 0`（原始有、脱敏无）** | 整组全部 `R_occ(sig)` 条原始 IPv6 确定缺失 → `UNPROCESSED` | `n_raw`、`R_pre(sig)` | 无（全部原始记录已确定 `UNPROCESSED`） | **`FAIL`** / **`FAIL`** |
| **3. `n_raw == 0, n_san > 0`（原始无、脱敏有）** | 全部 `S_res(sig)` 为新引入残留、全部 `S_ph(sig)` 为 `extra_placeholder_count`、全部 `n_san` 行为 `unmatched_sanitized_content_count` | `n_san` | 无（脱敏侧全部已确定无来源） | **`FAIL`** / **`FAIL`** |
| **4. `n_raw > n_san > 0`（原始行多于脱敏行）** | `S_res(sig)` 残留总数；唯一 `canonical` 残留 `r_proven_res`；`group_extra`；`group_deficit`；行数不等完整性 `FAIL` | `n_raw`、`n_san`、`R_occ(sig)`、`R_pre(sig)`、`S_ph(sig)` | 具体哪几行被删未知；重复 `canonical` 残留来源未知（`unattributed_residual_count`）；全部非唯一绑定原始记录标 `UNPROVABLE`；`S_ph - group_extra` 标 `unattributed_placeholder_count` | 有残留/`group_extra`/`group_deficit` 判 **`FAIL`**，否则 **`NOT VERIFIED`**；全局 **`FAIL`** |
| **5. `0 < n_raw < n_san`（原始行少于脱敏行）** | `S_res(sig)` 残留总数；唯一 `canonical` 残留 `r_proven_res`；`group_extra`；`group_deficit`；行数不等完整性 `FAIL` | `n_raw`、`n_san`、`R_occ(sig)`、`R_pre(sig)`、`S_ph(sig)` | 多出哪几行未知；重复 `canonical` 残留来源未知；非唯一绑定原始记录标 `UNPROVABLE`；`S_ph - group_extra` 标 `unattributed_placeholder_count` | 有残留/`group_extra`/`group_deficit` 判 **`FAIL`**，否则 **`NOT VERIFIED`**；全局 **`FAIL`** |
| **6. `n_raw == n_san >= 2` 且非坍缩** | 若 `skeleton_order_equal` 且 `G_raw==G_san` 且组内所有行规范 IPv6 序列与偏移完全相同 → 可逐行配对证明；否则可证 `S_res`、`group_extra`、`group_deficit` | `n_raw`、`R_occ`、`R_pre`、`S_ph` | 序列不同或存在漂移时，类内是否互换未知 → 非唯一绑定原始记录标 `UNPROVABLE`，`S_ph - group_extra` 标 `unattributed_placeholder_count` | 同序零漂移由行内决定；否则至少 **`NOT VERIFIED`**（有 `FAIL` 项则 **`FAIL`**） |
| **7. 相同 IPv6 序列但其他字段互换/删补** | `skeleton_order_equal == False`（完整性 `FAIL`）；删一补一时落入场景 2+3 证明 `UNPROCESSED` 与 `extra_placeholder_count` | `CtxSig` 差异行数 | 互换若伴随多签名歧义，未唯一对应记录标 `UNPROVABLE` | 删补 **`FAIL`**；全局 **`FAIL`** |
| **8. `n_raw >= 2` 且 `is_collapsed(sig) == True`（上下文脱敏坍缩）** | 若 `n_raw != n_san` 转场景 4/5；若 `n_raw == n_san`，可证 `S_res`、`group_extra`、`group_deficit`；仅当零漂移且组内所有行规范 IPv6 序列与偏移完全一致时才允许逐行证明 | `context_collapse_groups`、`R_occ`、`R_pre`、`S_ph` | 序列不同时无法证明未互换 → 全部非唯一绑定原始记录标 `UNPROVABLE`（`CROSS_LINE_CONTEXT_COLLAPSE_AMBIGUITY`），重复 `canonical` 残留来源未知，`S_ph - group_extra` 标 `unattributed_placeholder_count` | 序列不同至少 **`NOT VERIFIED`**（有残留/`extra`/`deficit` 或 `n_raw!=n_san` 则 **`FAIL`**） |

### 2.4 重复 `canonical` IPv6 跨行坍缩完整示例

- **原始报告**：
  - 第 10 行（上文 `Host: PC-A`）：`IPv6: fe80::1`（`occ_id=0`）
  - 第 20 行（上文 `Host: PC-B`）：`IPv6: fe80::1`（`occ_id=1`）
  - 经阶段 A 归一化后，两行上文双双坍缩为 `Host: <REDACTED_HOST>`，导致 `CtxSig_raw(10) == CtxSig_raw(20)`，`n_raw = 2`，`R_occ = 2`，`R_pre = 0`，`is_collapsed = True`。
- **脱敏报告**（第 20 行漏脱敏）：
  - 第 10 行：`IPv6: <REDACTED_IPV6>`；第 20 行：`IPv6: fe80::1`（`n_san = 2`，`S_ph = 1`，`S_res = 1`）。
- **算法输出**：
  - `residual_count = 1`（确定 **`FAIL`**）；
  - 因 `fe80::1` 在 `G_raw[sig]` 中出现 2 次，**禁止**任意绑定给 `occ_id=0` 或 `occ_id=1` → `unattributed_residual_count = 1`，`residual_from_raw_count = 0`；
  - `occ_id=0` 与 `occ_id=1` 均归入 **`UNPROVABLE`**（`unprovable_count = 2`）；
  - 脱敏侧 1 个占位符：`group_extra = max(0, 1 - 2) = 0`，`unattributed_placeholder_count = 1`；
  - 最终判定：`residual_count == 1 > 0` → **`FAIL`**（Exit `2`），且零伪造行归属。

## 三、`V10-03`：阶段 A 真正的双向一致性验证与反向反例

### 3.1 `assert_phase_a_invariants()` 双向完整实现

```python
def assert_phase_a_invariants(
    segs: list,
    deleted_events: list,
    orig_status: list[dict],
    T_r_len: int,
) -> None:
    """
    构建 expected_seg_refs 与 expected_del_refs，对 Segs、DeletedEvents 与 orig_status
    执行严格双向集合相等与状态合法性核验。任意失败抛 PhaseAInvariantError -> PHASE_A_MAPPING_UNPROVABLE (NOT VERIFIED)。
    """
    # I1：可见分段严格无间隙、无重叠覆盖 [0, T_r_len)
    if T_r_len == 0:
        if segs:
            raise PhaseAInvariantError("I1: T_r_len == 0 but segs non-empty")
    else:
        if not segs or segs[0].cur_start != 0 or segs[-1].cur_end != T_r_len:
            raise PhaseAInvariantError("I1: segs boundary mismatch")
        for idx, s in enumerate(segs):
            if s.cur_start >= s.cur_end:
                raise PhaseAInvariantError(f"I1: non-positive seg {s.seg_id}")
            if idx > 0 and segs[idx - 1].cur_end != s.cur_start:
                raise PhaseAInvariantError("I1: gap/overlap in segs")

    raw_len = len(orig_status)
    seg_by_id: dict[int, object] = {}
    expected_seg_refs: list[list[int]] = [[] for _ in range(raw_len)]
    expected_del_refs: list[list[int]] = [[] for _ in range(raw_len)]

    # 1. 从 Segs 正向构建 expected_seg_refs，并检查段内重复/越界与 INSERTED 禁止虚构来源
    for s in segs:
        if s.seg_id in seg_by_id:
            raise PhaseAInvariantError(f"I2: duplicate seg_id {s.seg_id}")
        seg_by_id[s.seg_id] = s

        if s.status == "INSERTED":
            if s.orig_spans != () or not s.is_exclusive_owner:
                raise PhaseAInvariantError("I2: INSERTED fabricated raw provenance")
            continue

        if not s.orig_spans:
            raise PhaseAInvariantError(f"I2: non-INSERTED seg {s.seg_id} has empty orig_spans")

        seen_in_seg: set[int] = set()
        for o_s, o_e in s.orig_spans:
            if not (0 <= o_s < o_e <= raw_len):
                raise PhaseAInvariantError(f"I2: out-of-bounds orig_span {(o_s, o_e)}")
            for k in range(o_s, o_e):
                if k in seen_in_seg:
                    raise PhaseAInvariantError(f"I2: duplicate raw char {k} inside seg {s.seg_id}")
                seen_in_seg.add(k)
                expected_seg_refs[k].append(s.seg_id)

        if s.status == "CLEAN":
            if len(s.orig_spans) != 1 or not s.is_contiguous or not s.is_exclusive_owner:
                raise PhaseAInvariantError("I2: invalid CLEAN flags")
            o_s, o_e = s.orig_spans[0]
            if (s.cur_end - s.cur_start) != (o_e - o_s):
                raise PhaseAInvariantError("I2: CLEAN length mismatch")
        elif s.status == "MUTATED":
            if len(s.orig_spans) != 1 or not s.is_contiguous or not s.is_exclusive_owner:
                raise PhaseAInvariantError("I3: invalid MUTATED flags")
        elif s.status == "PARTIALLY_REWRITTEN":
            if s.is_exclusive_owner:
                raise PhaseAInvariantError("I4: PARTIALLY_REWRITTEN must have is_exclusive_owner=False")
        else:
            raise PhaseAInvariantError(f"I2: illegal seg status {s.status}")

    # 2. 从 DeletedEvents 正向构建 expected_del_refs，检查单事件内重复/越界
    num_dels = len(deleted_events)
    for d_idx, ev in enumerate(deleted_events):
        seen_in_del: set[int] = set()
        for o_s, o_e in ev.orig_spans:
            if not (0 <= o_s < o_e <= raw_len):
                raise PhaseAInvariantError(f"I5: out-of-bounds DelEvent[{d_idx}] span")
            for k in range(o_s, o_e):
                if k in seen_in_del:
                    raise PhaseAInvariantError(f"I5: duplicate raw char {k} inside DelEvent[{d_idx}]")
                seen_in_del.add(k)
                expected_del_refs[k].append(d_idx)

    # 3. 逐原始字符 k 执行严格双向比对（同时捕获缺失引用、多余引用、越界引用、重复引用与非法状态组合）
    for k in range(raw_len):
        st = orig_status[k]["state"]
        rec_seg_id = orig_status[k]["seg_id"]
        rec_dels = orig_status[k]["del_indices"]

        # 3a. 反向检查 orig_status[k]["del_indices"] 无越界、无重复，且与 expected_del_refs[k] 严格集合相等
        if len(set(rec_dels)) != len(rec_dels):
            raise PhaseAInvariantError(f"I5-dup: duplicate del_indices at raw char {k}")
        for d_id in rec_dels:
            if not (0 <= d_id < num_dels):
                raise PhaseAInvariantError(f"I5-rev: non-existent del_idx {d_id} at raw char {k}")
        if set(rec_dels) != set(expected_del_refs[k]):
            raise PhaseAInvariantError(f"I5-bidir: del_indices mismatch at {k}: {rec_dels} vs {expected_del_refs[k]}")

        # 3b. 反向检查 orig_status[k]["seg_id"] 合法存在
        if rec_seg_id is not None and rec_seg_id not in seg_by_id:
            raise PhaseAInvariantError(f"I6-rev: non-existent seg_id {rec_seg_id} at raw char {k}")

        # 3c. 按 4 种合法状态逐一验证完整双向充要条件
        if st == "CLEAN":
            if len(expected_seg_refs[k]) != 1 or len(expected_del_refs[k]) != 0:
                raise PhaseAInvariantError(f"I6: CLEAN char {k} must have 1 seg ref and 0 del refs")
            sid = expected_seg_refs[k][0]
            if rec_seg_id != sid or seg_by_id[sid].status != "CLEAN":
                raise PhaseAInvariantError(f"I6: CLEAN char {k} seg mismatch")

        elif st == "MUTATED":
            if len(expected_seg_refs[k]) != 1 or len(expected_del_refs[k]) != 0:
                raise PhaseAInvariantError(f"I6: MUTATED char {k} must have 1 seg ref and 0 del refs")
            sid = expected_seg_refs[k][0]
            if rec_seg_id != sid or seg_by_id[sid].status != "MUTATED":
                raise PhaseAInvariantError(f"I6: MUTATED char {k} seg mismatch")

        elif st == "DELETED":
            if len(expected_seg_refs[k]) != 0 or len(expected_del_refs[k]) < 1 or rec_seg_id is not None:
                raise PhaseAInvariantError(f"I6: DELETED char {k} invalid refs")

        elif st == "PARTIAL_OR_AMBIGUOUS":
            if rec_seg_id is not None:
                raise PhaseAInvariantError(f"I6: PARTIAL_OR_AMBIGUOUS char {k} must have seg_id=None")
            if len(expected_seg_refs[k]) + len(expected_del_refs[k]) == 0:
                raise PhaseAInvariantError(f"I6: PARTIAL_OR_AMBIGUOUS char {k} orphaned")
            # 所有引用该字符的存活分段必须全为 PARTIALLY_REWRITTEN 且非独占，禁止 CLEAN/MUTATED 混入
            for sid in expected_seg_refs[k]:
                if seg_by_id[sid].status != "PARTIALLY_REWRITTEN" or seg_by_id[sid].is_exclusive_owner:
                    raise PhaseAInvariantError(f"I4-bidir: PARTIAL_OR_AMBIGUOUS char {k} referenced by non-partial seg {sid}")
        else:
            raise PhaseAInvariantError(f"I6: illegal orig_status state {st} at {k}")
```

### 3.2 四组可手算反向一致性反例

1. **反例 A（`orig_status` 存在不存在的删除事件 ID）**：`deleted_events = []`（`num_dels = 0`），但 `orig_status[1] = {"state": "DELETED", "seg_id": None, "del_indices": [99]}` → 在步骤 3a 命中 `not (0 <= 99 < 0)`，立即抛出 `I5-rev` → 判 `PHASE_A_MAPPING_UNPROVABLE`（`NOT VERIFIED`）。
2. **反例 B（`DeletedEvents` 有记录但 `orig_status` 缺少对应 ID）**：`deleted_events = [DelEvent(rule=1, ver=1, a'=1, orig_spans=((1,3),), contig=True)]` 得 `expected_del_refs[2] = [0]`，但 `orig_status[2]["del_indices"] = []` → 在步骤 3a 命中 `set([]) != set([0])`，立即抛出 `I5-bidir` → 阻断 `PASS`。
3. **反例 C（同一原始字符被两个 `MUTATED` 段重复引用）**：`Seg(1, [0,2), ((0,4),), MUTATED, excl=True)` 与 `Seg(2, [2,4), ((2,6),), MUTATED, excl=True)`，则 `expected_seg_refs[2] = [1, 2]`（长度 2）→ 在步骤 3c 命中 `len(expected_seg_refs[2]) != 1`，立即抛出 `I6` → 阻断 `PASS`。
4. **反例 D（`PARTIALLY_REWRITTEN` 段引用来源与状态数组不一致）**：`Seg(4, [1,4), ((1,8),), PARTIALLY_REWRITTEN, excl=False)` 引用 `k=5`，但 `orig_status[5] = {"state": "MUTATED", "seg_id": 4, "del_indices": []}` → 在步骤 3c 的 `MUTATED` 分支命中 `seg_by_id[4].status != "MUTATED"`，立即抛出 `I6` → 阻断 `PASS`。

## 四、`V10-04`：最终记录注册完整性校验与 `PASS` 门禁

### 4.1 `validate_and_aggregate_raw_records()` 强制注册门禁

五桶统计**严禁**绕过记录表直接估算，必须由经过以下 6 项校验的 `raw_occurrence_records` 唯一生成：

```python
VALID_RAW_BUCKETS = frozenset({
    "REDACTED",
    "RESIDUAL_FROM_RAW",
    "UNPROCESSED",
    "CONSUMED_BY_OUTER",
    "UNPROVABLE",
})

def validate_and_aggregate_raw_records(raw_occurrence_records: list[dict]) -> dict:
    seen_occ_ids: set[int] = set()
    seen_positions: set[tuple[int, int, int]] = set()
    counts = {b: 0 for b in VALID_RAW_BUCKETS}

    for rec in raw_occurrence_records:
        # 1. occ_id 唯一且合法
        oid = rec.get("occ_id")
        if not isinstance(oid, int) or oid < 0 or oid in seen_occ_ids:
            raise RecordRegistryIntegrityError(f"Duplicate or invalid occ_id: {oid}")
        seen_occ_ids.add(oid)

        # 2. (raw_line_no, raw_span) 全局唯一
        pos_key = (rec["raw_line_no"], rec["raw_span"][0], rec["raw_span"][1])
        if pos_key in seen_positions:
            raise RecordRegistryIntegrityError(f"Duplicate raw occurrence position: {pos_key}")
        seen_positions.add(pos_key)

        # 3. 逐位置解析并校验桶合法性
        bucket = resolve_raw_occurrence_bucket(rec)
        if bucket not in VALID_RAW_BUCKETS:
            raise RecordRegistryIntegrityError(f"Illegal bucket: {bucket}")

        # 4. CONSUMED_BY_OUTER 必须满足完整且独占的来源证明
        if bucket == "CONSUMED_BY_OUTER":
            if not (
                rec["phase_a_status"] == "CONSUMED_CONTIGUOUS"
                and rec["phase_a_is_exclusive_owner"]
                and rec["cross_line_status"] == "UNIQUE_PAIRED"
                and not rec["residual_matched"]
                and not rec["unique_slot_fragment_matched"]
                and not rec["line_has_any_ipv6_residual_or_fragment"]
            ):
                raise RecordRegistryIntegrityError(f"Unproven CONSUMED_BY_OUTER on occ_id={oid}")

        rec["final_bucket"] = bucket
        counts[bucket] += 1

    # 5. occ_id 连续性校验 (0 .. N-1) 与五桶求和守恒
    n_total = len(raw_occurrence_records)
    if seen_occ_ids != set(range(n_total)):
        raise RecordRegistryIntegrityError("occ_id sequence not contiguous 0..N-1")
    assert sum(counts.values()) == n_total

    return {
        "raw_found_count": n_total,
        "redacted_count": counts["REDACTED"],
        "residual_from_raw_count": counts["RESIDUAL_FROM_RAW"],
        "unprocessed_count": counts["UNPROCESSED"],
        "consumed_by_outer_count": counts["CONSUMED_BY_OUTER"],
        "unprovable_count": counts["UNPROVABLE"],
    }
```

- **异常阻断**：触发 `RecordRegistryIntegrityError` 时置 `record_registry_integrity_failed = True`，立即落入 **`FAIL`**（Exit `2`），绝对阻断 `PASS`。

### 4.2 计数注册表与五桶映射及最终 `PASS` 合取门禁

在 `DELIVERY/INBOX/待交付/TASK-0003-AUDIT-R7/TASK-0003-AUDIT-R7-Technical-Design-V8.md` 第 5.2 节 14 项注册字段基础上，新增 2 项独立数量级证据字段，形成完整映射：

| 新增注册字段（JSON 路径） | 统计对象 | 与五桶的关系 | 触发条件 |
| :--- | :--- | :--- | :--- |
| `ipv6_detection.unattributed_missing_placeholder_deficit_count` | DP `M!=1` 或跨行歧义组中经扣除 `R_pre` 与已证残留后确定的新增占位符缺口下界 | 独立行/组级证据，不篡改具体 `RawOccurrenceRecord`（对应记录保持 `UNPROVABLE`） | `> 0` → **`FAIL`** |
| `ipv6_detection.unattributed_residual_count` | 跨行歧义组中因重复 `canonical` IPv6 无法唯一归属具体原始行的残留有效 IPv6 数 | `residual_count = residual_from_raw_count + unattributed_residual_count + residual_introduced_in_sanitized_count` | `> 0` → **`FAIL`** |

- **严格偏序**：`FAIL > MANUAL_REVIEW > NOT VERIFIED > PASS`。
- **最终 `PASS` 合取门禁（Exit `0`）**：必须同时满足 V7/V8/V9 全部 $C_1 \land \dots \land C_8$，并显式增加：
  - `record_registry_integrity_failed == False`
  - `phase_a_invariant_failed == False`
  - `alert_event_id_collision_detected == False`
  - `unattributed_missing_placeholder_deficit_count == 0`
  - `unattributed_residual_count == 0`
  - `raw_found_count == redacted_count` 且 `residual_from_raw_count == unprocessed_count == consumed_by_outer_count == unprovable_count == 0`
  - `sanitized_total_placeholder_count == pre_existing_placeholder_count + redacted_count` 且 `extra_placeholder_count == unattributed_placeholder_count == 0`
  - `ipv6_detection.manual_review_count == 0` 且顶层 `manual_review_total_count == 0`。
