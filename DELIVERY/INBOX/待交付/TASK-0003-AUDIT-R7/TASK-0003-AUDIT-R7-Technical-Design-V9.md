# `TASK-0003-AUDIT-R7` 技术设计方案 V9（最终算法闭环版）

- **仓库**：`r3v01nter/WinDevice-Inspector`
- **基线分支**：`delivery/TASK-0003-StageE-Expanded`
- **代码/脚本基线**：`3d68eac6b0e9527db2463fcf11ccdbfa5b37c01b`（文档历史：V6 `c739de20` → V7 `ea53a42e` → V8 `fde7595678dadb949cfb6ac21d01aaa275caa73f`，本版保留 V6、V7、V8 原文件不覆盖）
- **检测器目标版本**：`R7-ipaddress-positional-v9`
- **已通过不变项**：
  - `R7-V5-06`（HMAC-SHA256 前 12 字节 / 24 位小写十六进制表达式及全渠道零泄露约束）已通过，原样保留。
  - `V8-02`（独立候选扫描器主流程、收紧版命名空间白名单及全部 8 个辅助函数规范）已通过，原样保留（补充说明：命名空间白名单拒绝后一律交由可疑片段分类机制处理，绝不直接断言为合法 IPv6）。
- **阶段边界声明**：本文件为纯技术设计方案 V9。未修改任何源代码、测试文件或现有脚本，未启动本机执行或 Antigravity 实机验证，未触碰 `main` 分支，未进入 Stage F。等待 ChatGPT 独立审核明确批准后方可进入编码阶段。

## 一、`V9-01`：原始 IPv6 逐位置状态机（先逐位置归类，再聚合五桶）

### 1.1 彻底废除依赖 `has_residual_v6` 的行级缺失推算

取消 V8 中 `layer1_missing_v6 = ... if (not has_residual_v6 ...)` 的行级布尔短路逻辑。残留检查与原始地址逐位置核销严格解耦：**同一行内多个原始 IPv6 可以同时处于 `RESIDUAL_FROM_RAW`、`REDACTED`、`UNPROCESSED`、`CONSUMED_BY_OUTER`、`UNPROVABLE` 等不同状态**。

### 1.2 原始 IPv6 逐出现位置记录与唯一归属状态机

对原始报告中检出的每一个有效 IPv6 出现位置（主检测器与独立候选扫描器并集，按 `(raw_line_no, raw_span)` 升序去重），建立唯一 `RawOccurrenceRecord`：

```python
# 每条记录对应唯一一个原始有效 IPv6 出现位置
RawOccurrenceRecord = {
    "occ_id": int,                  # 0 .. raw_found_count - 1
    "raw_line_no": int,             # 1-based
    "raw_span": (int, int),         # 0-based Unicode code-point [start, end)
    "canonical": str,               # 仅内存使用，严禁输出到 JSON/日志
    "address_group_id": str,        # 24 位小写十六进制 HMAC-SHA256[:12]
    "phase_a_status": str,          # "CLEAN" | "CONSUMED_CONTIGUOUS" | "DELETED" | "PARTIAL_OR_AMBIGUOUS"
    "cross_line_status": str,       # "UNIQUE_PAIRED" | "MISSING_LINE" | "AMBIGUOUS_GROUP" | "NO_RAW_REF"
    "dp_slot_matched": bool,        # 仅当 DP M == 1 且预期槽位 P_j 精确命中 S_phs 时为 True
    "residual_matched": bool,       # 是否 1-to-1 绑定到脱敏行中的某条残留 VALID_IPV6
    "fragment_matched": bool,       # 是否在对应窗口/阶段 A 改写中命中 M4 残片或明确未脱敏
    "provably_missing_ph": bool,    # 扣除本行已绑定 RESIDUAL_FROM_RAW 后仍缺少对应新增占位符
    "final_bucket": str | None,     # 最终唯一归属桶
}
```

#### 逐位置残留 1-to-1 绑定规则（行内配对时执行）

在配对的脱敏行 `san_line` 上，设独立扫描器检出的残留 `VALID_IPV6` 列表为 `san_residuals`：
1. 若 `o_k` 存在唯一锚点槽位窗口 `W_k` 且该窗口内存在未绑定的 `san_residual` → 优先按位置绑定 `o_k.residual_matched = True`（含被阶段 A 改写成其他有效 IPv6 的情形）；
2. 对剩余未绑定的 `san_residuals`，按 `canonical` 规范值在同行的未绑定 `RawOccurrenceRecord` 中执行 1-to-1 消耗绑定（例如同行两个 `fe80::1`，脱敏后 1 个变为 `<REDACTED_IPV6>`、1 个残留 `fe80::1`，则精确绑定 1 条 `residual_matched = True`，另一条不受影响继续按正常脱敏/缺失判定）；
3. 绑定完成后，脱敏行中仍剩余的 `san_residuals` 计入 `residual_introduced_in_sanitized_count`（仍属于 `residual_count` → `FAIL`）。

#### 逐位置唯一归属优先级函数（严格偏序，单条记录仅落入 1 个桶）

```python
def resolve_raw_occurrence_bucket(rec: dict) -> str:
    # 优先级 1：脱敏产物中仍存在对应的残留有效 IPv6 -> FAIL
    if rec["residual_matched"]:
        return "RESIDUAL_FROM_RAW"

    # 优先级 2：确定未正确处理（缺失行、阶段 A 删除未脱敏、部分改写形成残片、DP 唯一匹配下槽位未命中、
    #          或扣除本行 RESIDUAL_FROM_RAW 后仍证实缺少对应新增占位符）-> FAIL
    if (
        rec["cross_line_status"] == "MISSING_LINE"
        or rec["phase_a_status"] == "DELETED"
        or (rec["phase_a_status"] == "PARTIAL_OR_AMBIGUOUS" and rec["fragment_matched"])
        or rec["provably_missing_ph"]
    ):
        return "UNPROCESSED"

    # 优先级 3：阶段 A 连续单段独占外层规则完整吞并（且无残留/残片）-> MANUAL_REVIEW
    if rec["phase_a_status"] == "CONSUMED_CONTIGUOUS":
        return "CONSUMED_BY_OUTER"

    # 优先级 4：跨行歧义、阶段 A 不可投影、DP M==2 / M==0 且无法证实缺失 / 弱锚点 / 超限 -> NOT VERIFIED
    if (
        rec["cross_line_status"] != "UNIQUE_PAIRED"
        or rec["phase_a_status"] != "CLEAN"
        or not rec["dp_slot_matched"]
    ):
        return "UNPROVABLE"

    # 优先级 5：仅当阶段 A 100% CLEAN + 跨行唯一 + DP M==1 + 弱锚点通过 + 槽位精确命中 -> PASS 候选
    return "REDACTED"
```

- **行内 `provably_missing_ph` 计算（替代 V8 的 `layer1_missing_v6`）**：
  - 当 DP 返回 `M == 1`：凡 `occ_status[j] == "UNPROCESSED"`（预期槽位未命中 `S_phs`）的记录置 `provably_missing_ph = True`。
  - 当 DP 返回 `M != 1`（例如 `M == 0`）：设本行 `K_surv` 个阶段 A `CLEAN` 原始记录中已有 `r_res` 条标记为 `residual_matched = True`，剩余 `K_rem = K_surv - r_res` 条本应对应至少 `K_rem` 个新增占位符；而脱敏行最多能提供 `avail_new_ph = max(0, n_san - n_pre_raw)` 个新增占位符。因此本行**独立于 `has_residual_v6`** 的确定缺失下界为：
    $$\text{deficit} = \max(0,\; K_{\text{rem}} - \text{avail\_new\_ph})$$
    先将本行命中 `fragment_matched == True` 的非残留记录标记 `provably_missing_ph = True`；若不足 `deficit` 条，再按从左到右确定性顺序补足至 `deficit` 条标记 `provably_missing_ph = True`，其余剩余非残留记录保持 `provably_missing_ph = False`（落入 `UNPROVABLE`）。

## 二、`V9-02`：跨行八种场景完整闭环（严格分离行数量与 IPv6 出现位置数量）

沿用 V8 `build_context_signatures()`（章节头 + 保守分组头 H1/H2 + `prev_nonblank_2`/`next_nonblank_2` + `non_ipv6_skeleton`）。对每个签名 `sig`，先统计**地址出现位置级**汇总量（**严禁**用行数差 `n_raw - n_san` 推算地址缺失数量）：

- `n_raw = len(G_raw[sig])`，`n_san = len(G_san[sig])`（行数量，仅用于完整性与结构判断）
- `R_occ(sig)` = `G_raw[sig]` 全部原始行中有效 IPv6 出现位置总数
- `R_pre(sig)` = `G_raw[sig]` 全部原始行中原有 `<REDACTED_IPV6>` 占位符总数
- `S_ph(sig)` = `G_san[sig]` 全部脱敏行中 `<REDACTED_IPV6>` 占位符总数
- `S_res(sig)` = `G_san[sig]` 全部脱敏行中残留有效 IPv6 出现位置总数
- `is_collapsed(sig)`：当 `n_raw >= 2` 且 `G_raw[sig]` 中存在至少两行在**阶段 A 脱敏前**具有不同原始上下文窗口（例如 `Host: PC-A` vs `Host: PC-B`），但在归一化后坍缩为相同 `CtxSig` 时为 `True`。

### 全部八种跨行场景完整输入/步骤/输出/计数闭环表

| 场景 | 输入条件 | 确定性判定步骤 | 输出状态（IPv6 / 全局） | 精确计数变化 |
| :--- | :--- | :--- | :--- | :--- |
| **场景 1：双向唯一匹配** | `n_raw == 1` 且 `n_san == 1` | 配对 `(r_i, s_i)`，将 `r_i` 上全部原始记录置 `cross_line_status = "UNIQUE_PAIRED"` 后执行行内两层检查与 DP；若 `r_i != s_i` 或 `not skeleton_order_equal`，额外标记 `line_structure_drifted = True` | 无漂移由行内决定；有漂移时 IPv6 至少 `NOT VERIFIED`，全局因完整性失败判 **`FAIL`** | 逐位置写入 5 桶与脱敏 4 桶；有漂移时 `line_and_chapter_integrity = FAIL` |
| **场景 2：原始有、脱敏无** | `n_raw > 0` 且 `n_san == 0` | 将 `G_raw[sig]` 内全部 `R_occ(sig)` 条原始记录置 `cross_line_status = "MISSING_LINE"` | IPv6 **`FAIL`** / 全局 **`FAIL`** | 全部 `R_occ(sig)` 条归入 `unprocessed_count` |
| **场景 3：原始无、脱敏有** | `n_raw == 0` 且 `n_san > 0` | 扫描 `G_san[sig]` 全部脱敏行：有效 IPv6 归残留、`<REDACTED_IPV6>` 归无来源额外占位符、非占位符文本归结构失配 | IPv6 **`FAIL`** / 全局 **`FAIL`** | `residual_count += S_res(sig)`、`extra_placeholder_count += S_ph(sig)`、`unmatched_sanitized_content_count += n_san` |
| **场景 4：原始行多于脱敏行** | `n_raw > n_san > 0` | 不按 `n_raw - n_san` 猜地址数；直接按**地址出现位置级**核算：先对 `G_san[sig]` 中 `S_res(sig)` 条残留有效 IPv6 与 `G_raw[sig]` 按 `canonical` 1-to-1 绑定 `residual_matched = True`（记 `r_res` 条）；计算地址级占位符缺口 `occ_deficit = max(0, (R_occ(sig) - r_res) - max(0, S_ph(sig) - R_pre(sig)))`；确定性标记 `occ_deficit` 条非残留记录为 `provably_missing_ph = True`，其余置 `cross_line_status = "AMBIGUOUS_GROUP"` | IPv6 判 **`FAIL`**（若有残留或 `occ_deficit > 0`）或 **`NOT VERIFIED`**；叠加行数不等完整性失败，全局 **`FAIL`** | `residual_from_raw += r_res`，`unprocessed += occ_deficit`，其余原始记录归 `unprovable`；全部 `S_ph(sig)` 归 `unattributed_placeholder_count` |
| **场景 5：原始行少于脱敏行** | `0 < n_raw < n_san` | 按**地址出现位置级**核算：先绑定 `S_res(sig)` 残留（`r_res` 条）；其余原始记录置 `cross_line_status = "AMBIGUOUS_GROUP"`；计算脱敏侧超额占位符 `occ_excess = max(0, S_ph(sig) - (R_occ(sig) + R_pre(sig)))` | 有残留或 `occ_excess > 0` 时 IPv6 **`FAIL`**，否则 **`NOT VERIFIED`**；叠加行数不等完整性失败，全局 **`FAIL`** | 残留归 `residual_from_raw`，其余原始记录归 `unprovable`；`extra_placeholder_count += occ_excess`，`unattributed_placeholder_count += (S_ph(sig) - occ_excess)` |
| **场景 6：多行同签名（非坍缩）** | `n_raw == n_san >= 2` 且 `not is_collapsed(sig)` | 仅当同时满足：(a) `skeleton_order_equal == True`；(b) `G_raw[sig] == G_san[sig]`；(c) 组内全部原始行的规范 IPv6 序列与偏移完全一致（互换等价）时，逐行置 `UNIQUE_PAIRED` 送行内检查；否则全部非残留原始记录置 `cross_line_status = "AMBIGUOUS_GROUP"` | 满足 (a)(b)(c) 由行内决定；否则 IPv6 **`NOT VERIFIED`** / 全局阻断 `PASS`（至少 **`NOT VERIFIED`**） | 歧义时：残留归 `residual_from_raw`，其余 `R_occ` 归 `unprovable`；`occ_excess` 归 `extra`，余量归 `unattributed` |
| **场景 7：相同 IPv6 序列但字段互换** | 同行 `canonical` IPv6 序列相同，但非 IPv6 字段（如 `Adapter=Ethernet0` vs `Adapter=Wi-Fi`）被互换或删一补一 | 因 `non_ipv6_skeleton(i)` 为 `CtxSig` 第 5 分量，互换直接触发 `skeleton_order_equal == False`（完整性 `FAIL`）；删一补一直接落入场景 2 与场景 3 | IPv6 **`FAIL`**（删一补一）或完整性 **`FAIL`**（互换），全局 **`FAIL`** | 互换：`line_and_chapter_integrity = FAIL`；删一补一：原行归 `unprocessed`，多出行归 `extra_placeholder_count` + `unmatched_sanitized_content_count` |
| **场景 8：上下文脱敏后坍缩** | `n_raw >= 2` 且 `is_collapsed(sig) == True`（原始上下文不同但脱敏归一化后坍缩为相同 `CtxSig`） | 1. 若 `n_raw != n_san` → 立即转入场景 4 或场景 5（全局 **`FAIL`**）；<br>2. 若 `n_raw == n_san`：即使总行数相等且 `skeleton_order_equal == True`，若组内各行原始规范 IPv6 序列或偏移不完全相同，从信息论上无法证明未发生类内互换 → 强制将非残留原始记录置 `cross_line_status = "AMBIGUOUS_GROUP"`，记录事件 `CROSS_LINE_CONTEXT_COLLAPSE_AMBIGUITY`；<br>3. 仅当 `n_raw == n_san`、`skeleton_order_equal == True`、`G_raw[sig] == G_san[sig]` 且组内全部行原始规范 IPv6 序列与偏移完全一致时，才送行内检查并记录审计字段 `context_collapse_identical_groups += 1` | 序列不同时 IPv6 **`NOT VERIFIED`** / 全局阻断 `PASS`；`n_raw != n_san` 时全局 **`FAIL`** | 歧义时：残留归 `residual_from_raw`，其余 `R_occ` 归 `unprovable`，`S_ph` 按 `occ_excess` / `unattributed` 互斥拆分 |

## 三、`V9-03`：阶段 A 来源追踪一致性校验完整实现与手算状态转换案例

### 3.1 非 `CLEAN` 分段重复引用来源的独占所有权约束

为 `Seg` 增加显式布尔字段 **`is_exclusive_owner: bool`**：
- `CLEAN` 与 `INSERTED` 段恒为 `is_exclusive_owner = True`；
- `MUTATED` 段**仅当** `is_contiguous == True`、未从 `PARTIALLY_REWRITTEN` 吸收来源、且当前没有任何其他存活分段或 `DelEvent` 引用其 `orig_spans` 中的任意原始字符时，才允许 `is_exclusive_owner = True`；
- 一旦非 `CLEAN` 段被部分覆盖或被插入撕裂（或新段吸收了任意 `PARTIALLY_REWRITTEN` 段），新生成的残段与合并段**全部强制置 `status = "PARTIALLY_REWRITTEN"` 且 `is_exclusive_owner = False`**，其 `orig_spans` 内全部原始字符升级为 `PARTIAL_OR_AMBIGUOUS`（`seg_id = None`）。
- **硬性判定禁止**：任何 `is_exclusive_owner == False` 的分段，**严禁**作为 `CONSUMED_BY_OUTER_REDACTION` 或完整来源覆盖证据。

### 3.2 `assert_phase_a_invariants()` 完整确定性实现

```python
def assert_phase_a_invariants(
    segs: list,
    deleted_events: list,
    orig_status: list[dict],
    T_r_len: int,
) -> None:
    """
    每条阶段 A 规则应用后强制校验全部 6 条双向一致性不变量；
    任何断言失败抛出 PhaseAInvariantError，外层捕获并判 PHASE_A_MAPPING_UNPROVABLE (NOT VERIFIED)。
    """
    # I1：可见分段严格无间隙、无重叠覆盖 [0, T_r_len)
    if T_r_len == 0:
        if segs:
            raise PhaseAInvariantError("I1: T_r_len == 0 but segs non-empty")
    else:
        if not segs or segs[0].cur_start != 0 or segs[-1].cur_end != T_r_len:
            raise PhaseAInvariantError("I1: segs boundary mismatch with T_r_len")
        for idx, s in enumerate(segs):
            if s.cur_start >= s.cur_end:
                raise PhaseAInvariantError(f"I1: non-positive seg length at {s.seg_id}")
            if idx > 0 and segs[idx - 1].cur_end != s.cur_start:
                raise PhaseAInvariantError("I1: gap or overlap between adjacent segs")

    # 统计每个原始字符在 segs 与 deleted_events 中的全部引用
    raw_len = len(orig_status)
    seg_refs: list[list[int]] = [[] for _ in range(raw_len)]
    del_refs: list[list[int]] = [[] for _ in range(raw_len)]

    # I2 / I3 / I4：逐段校验 CLEAN / MUTATED / PARTIALLY_REWRITTEN / INSERTED 与 orig_status 双向一致
    for s in segs:
        if s.status == "INSERTED":
            if s.orig_spans != () or not s.is_exclusive_owner:
                raise PhaseAInvariantError("I2: INSERTED must have empty orig_spans")
            continue

        if not s.orig_spans:
            raise PhaseAInvariantError(f"I2: non-INSERTED seg {s.seg_id} missing orig_spans")

        for o_s, o_e in s.orig_spans:
            if not (0 <= o_s < o_e <= raw_len):
                raise PhaseAInvariantError("I2: orig_span out of bounds")
            for k in range(o_s, o_e):
                seg_refs[k].append(s.seg_id)

        if s.status == "CLEAN":
            if len(s.orig_spans) != 1 or not s.is_contiguous or not s.is_exclusive_owner:
                raise PhaseAInvariantError("I2: CLEAN must be single contiguous exclusive span")
            o_s, o_e = s.orig_spans[0]
            if (s.cur_end - s.cur_start) != (o_e - o_s):
                raise PhaseAInvariantError("I2: CLEAN length mismatch")
            for k in range(o_s, o_e):
                if orig_status[k]["state"] != "CLEAN" or orig_status[k]["seg_id"] != s.seg_id:
                    raise PhaseAInvariantError(f"I2: CLEAN orig_status mismatch at {k}")

        elif s.status == "MUTATED":
            if len(s.orig_spans) != 1 or not s.is_contiguous or not s.is_exclusive_owner:
                raise PhaseAInvariantError("I3: MUTATED must be single contiguous exclusive span")
            o_s, o_e = s.orig_spans[0]
            for k in range(o_s, o_e):
                if orig_status[k]["state"] != "MUTATED" or orig_status[k]["seg_id"] != s.seg_id:
                    raise PhaseAInvariantError(f"I3: MUTATED orig_status mismatch at {k}")

        elif s.status == "PARTIALLY_REWRITTEN":
            if s.is_exclusive_owner:
                raise PhaseAInvariantError("I4: PARTIALLY_REWRITTEN cannot be exclusive owner")
            for o_s, o_e in s.orig_spans:
                for k in range(o_s, o_e):
                    if orig_status[k]["state"] != "PARTIAL_OR_AMBIGUOUS" or orig_status[k]["seg_id"] is not None:
                        raise PhaseAInvariantError(f"I4: PARTIALLY_REWRITTEN orig_status mismatch at {k}")
        else:
            raise PhaseAInvariantError(f"Unknown seg status: {s.status}")

    # I5：DeletedEvents 与 orig_status 双向一致
    for d_idx, ev in enumerate(deleted_events):
        for o_s, o_e in ev.orig_spans:
            if not (0 <= o_s < o_e <= raw_len):
                raise PhaseAInvariantError("I5: DelEvent orig_span out of bounds")
            for k in range(o_s, o_e):
                del_refs[k].append(d_idx)
                if d_idx not in orig_status[k]["del_indices"]:
                    raise PhaseAInvariantError(f"I5: del_idx {d_idx} missing in orig_status[{k}]")
                if orig_status[k]["state"] not in ("DELETED", "PARTIAL_OR_AMBIGUOUS"):
                    raise PhaseAInvariantError(f"I5: deleted char {k} has invalid state {orig_status[k]['state']}")

    # I6：全体原始字符无遗漏，且 CLEAN / MUTATED 严格唯一引用（零重复归属）
    for k in range(raw_len):
        st = orig_status[k]["state"]
        total_refs = len(seg_refs[k]) + len(del_refs[k])
        if total_refs == 0:
            raise PhaseAInvariantError(f"I6: raw char {k} lost from both segs and deleted_events")
        if st in ("CLEAN", "MUTATED"):
            if len(seg_refs[k]) != 1 or len(del_refs[k]) != 0:
                raise PhaseAInvariantError(f"I6: {st} char {k} must have exactly 1 seg ref and 0 del refs")
        elif st == "DELETED":
            if len(del_refs[k]) < 1 or len(seg_refs[k]) != 0:
                raise PhaseAInvariantError(f"I6: DELETED char {k} must have >=1 del ref and 0 live seg refs")
        elif st == "PARTIAL_OR_AMBIGUOUS":
            # 允许被多个 PARTIALLY_REWRITTEN 段和/或 DelEvent 共同引用，但严禁被 CLEAN/MUTATED 引用
            if orig_status[k]["seg_id"] is not None:
                raise PhaseAInvariantError(f"I6: PARTIAL_OR_AMBIGUOUS char {k} must have seg_id=None")
```

### 3.3 四组可逐步手算复核的完整状态转换案例

#### 案例 1：同一位置连续两次纯插入
- **初始**：`T_0 = "ab"`（len 2）；`Segs = [Seg(0, [0,2), ((0,2),), excl=True, CLEAN)]`；`DeletedEvents = []`；`orig_status = [CLEAN#0, CLEAN#0]`。
- **步 1（Rule 1：在 `a=1, b=1` 插入 `"XY"`，`w=2`）**：`T_1 = "aXYb"`（len 4）
  - `Segs = [Seg(1,[0,1),((0,1),),excl=True,CLEAN), Seg(2,[1,3),(),excl=True,INSERTED), Seg(3,[3,4),((1,2),),excl=True,CLEAN)]`
  - `orig_status = [CLEAN#1, CLEAN#3]`，`DeletedEvents = []`。
- **步 2（Rule 2：在同一坐标 `a=1, b=1` 插入 `"Z"`，`w=1`）**：`T_2 = "aZXYb"`（len 5）
  - `Segs = [Seg(1,[0,1),((0,1),),excl=True,CLEAN), Seg(4,[1,2),(),excl=True,INSERTED), Seg(2,[2,4),(),excl=True,INSERTED), Seg(3,[4,5),((1,2),),excl=True,CLEAN)]`
  - `orig_status = [CLEAN#1, CLEAN#3]`，`DeletedEvents = []`。I1–I6 全通过。

#### 案例 2：替换后在替换区间内部再次插入（撕裂 `MUTATED` 段）
- **初始**：`T_0 = "Xfe80::1Y"`（len 9，IPv6 位于 `[1, 8)`）；`Segs = [Seg(0, [0,9), ((0,9),), excl=True, CLEAN)]`。
- **步 1（Rule 1：替换 `[1, 8)` 为 `"<HOST>"`，`w=6`，`delta=-1`）**：`T_1 = "X<HOST>Y"`（len 8）
  - `Segs = [Seg(1,[0,1),((0,1),),excl=True,CLEAN), Seg(2,[1,7),((1,8),),excl=True,MUTATED), Seg(3,[7,8),((8,9),),excl=True,CLEAN)]`
  - `orig_status`：`[0]=CLEAN#1`，`[1..7]=MUTATED#2`，`[8]=CLEAN#3`。
- **步 2（Rule 2：在 `a=4, b=4` 插入 `"!"`，`w=1`，落入 Seg 2 内部）**：`T_2 = "X<HO!ST>Y"`（len 9）
  - `Segs = [Seg(1,[0,1),((0,1),),excl=True,CLEAN), Seg(4,[1,4),((1,8),),excl=False,PARTIALLY_REWRITTEN), Seg(5,[4,5),(),excl=True,INSERTED), Seg(6,[5,8),((1,8),),excl=False,PARTIALLY_REWRITTEN), Seg(3,[8,9),((8,9),),excl=True,CLEAN)]`
  - `orig_status`：`[0]=CLEAN#1`，`[1..7]=PARTIAL_OR_AMBIGUOUS(seg_id=None)`，`[8]=CLEAN#3`。
  - **结论**：Seg 4 与 Seg 6 共享 `((1,8),)` 且均置 `is_exclusive_owner=False`，原 IPv6 `[1,8)` 严禁判 `CONSUMED_BY_OUTER_REDACTION`。I1–I6 全通过。

#### 案例 3：多次删除后在同一目标坐标插入
- **初始**：`T_0 = "A1234B"`（len 6）；`Segs = [Seg(0, [0,6), ((0,6),), excl=True, CLEAN)]`。
- **步 1（Rule 1：删除 `[1, 3)` 即 `"12"`，`w=0`，`a'=1, delta=-2`）**：`T_1 = "A34B"`（len 4）
  - `Segs = [Seg(1,[0,1),((0,1),),excl=True,CLEAN), Seg(2,[1,4),((3,6),),excl=True,CLEAN)]`
  - `DeletedEvents = [DelEvent(rule=1, ver=1, a'=1, orig=((1,3),), contig=True)]`
  - `orig_status`：`[0]=CLEAN#1`，`[1..2]=DELETED(del=[0])`，`[3..5]=CLEAN#2`。
- **步 2（Rule 2：删除 `[1, 3)` 即 `"34"`，`w=0`，`a'=1, delta=-2`）**：`T_2 = "AB"`（len 2）
  - `Segs = [Seg(1,[0,1),((0,1),),excl=True,CLEAN), Seg(3,[1,2),((5,6),),excl=True,CLEAN)]`
  - `DeletedEvents = [DelEvent(1,1,1,((1,3),),True), DelEvent(2,2,1,((3,5),),True)]`
  - `orig_status`：`[0]=CLEAN#1`，`[1..2]=DELETED(del=[0])`，`[3..4]=DELETED(del=[1])`，`[5]=CLEAN#3`。
- **步 3（Rule 3：在同一目标坐标 `a=1, b=1` 插入 `"*"`，`w=1`）**：`T_3 = "A*B"`（len 3）
  - `Segs = [Seg(1,[0,1),((0,1),),excl=True,CLEAN), Seg(4,[1,2),(),excl=True,INSERTED), Seg(3,[2,3),((5,6),),excl=True,CLEAN)]`
  - `DeletedEvents` 完整保留两条独立删除事件，`orig_status[1..4]` 仍为 `DELETED`（`seg_refs=0, del_refs=1`）。I1–I6 全通过。

#### 案例 4：部分改写后的分段再次跨段替换（与相邻 `CLEAN` 段合并）
- **起点**：承接案例 2 终态 `T_2 = "X<HO!ST>Y"`（len 9）。
- **步 3（Rule 3：替换 `[5, 9)` 即 `"ST>Y"` 为 `"ZZ"`，`w=2`，`delta=-2`，覆盖 Seg 6 `PARTIALLY_REWRITTEN` 与 Seg 3 `CLEAN`）**：`T_3 = "X<HO!ZZ"`（len 7）
  - 收集来源 `[(1,8), (8,9)]` → 合并得 `((1,9),)`（`is_contiguous=True`），但因覆盖了 `PARTIALLY_REWRITTEN` 的 Seg 6（且 Seg 4 仍引用 `(1,8)`），强制触发 `had_partial_mutated = True`！
  - `Segs = [Seg(1,[0,1),((0,1),),excl=True,CLEAN), Seg(4,[1,4),((1,8),),excl=False,PARTIALLY_REWRITTEN), Seg(5,[4,5),(),excl=True,INSERTED), Seg(7,[5,7),((1,9),),excl=False,PARTIALLY_REWRITTEN)]`
  - `orig_status`：`[0]=CLEAN#1`，`[1..8]=PARTIAL_OR_AMBIGUOUS(seg_id=None)`（字符 `8` 同步升级为 `PARTIAL_OR_AMBIGUOUS`）。
  - **结论**：即使 `((1,9),)` 看似连续，因 `is_exclusive_owner=False` 且 `status=PARTIALLY_REWRITTEN`，绝不误判为完整外层吞并。I1–I6 全通过。

## 四、`V9-04`：完整 SHA-256 告警 ID（含碰撞检测）与从记录聚合的五桶汇总

### 4.1 256-bit 完整 SHA-256 告警事件 ID 与显式碰撞检测

```python
class AlertEventRegistry:
    def __init__(self) -> None:
        self.events_by_key: dict[tuple, dict] = {}
        self.key_by_event_id: dict[str, tuple] = {}
        self.id_collision_detected: bool = False

    def record(self, check_name: str, severity: str, line_no: int, span: tuple[int, int], reason_code: str, detector: str) -> dict:
        dedup_key = (check_name, severity, line_no, span[0], span[1], reason_code)
        if dedup_key in self.events_by_key:
            ev = self.events_by_key[dedup_key]
            if detector not in ev["detectors"]:
                ev["detectors"] = sorted(ev["detectors"] + [detector])
            return ev

        # 完整 256-bit SHA-256（64 位小写十六进制字符），不含任何原始 PII / 盐值 / 哨兵
        payload = f"{check_name}|{severity}|{line_no}|{span[0]}|{span[1]}|{reason_code}".encode("utf-8")
        event_id = hashlib.sha256(payload).hexdigest()

        # 显式 ID 碰撞检测：不同 dedup_key 若产生相同 event_id，立即触发全局 FAIL 阻断
        if event_id in self.key_by_event_id and self.key_by_event_id[event_id] != dedup_key:
            self.id_collision_detected = True
            raise AlertEventIdCollisionError(f"SHA-256 event_id collision detected: {event_id}")

        ev = {
            "event_id": event_id,
            "check_name": check_name,
            "severity": severity,
            "line": line_no,
            "span": [span[0], span[1]],
            "reason_code": reason_code,
            "detectors": [detector],
        }
        self.events_by_key[dedup_key] = ev
        self.key_by_event_id[event_id] = dedup_key
        return ev
```

### 4.2 逐地址五桶严格由分类记录聚合（绝非事后拼接公式）

```python
def aggregate_raw_five_buckets(raw_occurrence_records: list[dict]) -> dict:
    for rec in raw_occurrence_records:
        rec["final_bucket"] = resolve_raw_occurrence_bucket(rec)

    counts = {
        "REDACTED": 0,
        "RESIDUAL_FROM_RAW": 0,
        "UNPROCESSED": 0,
        "CONSUMED_BY_OUTER": 0,
        "UNPROVABLE": 0,
    }
    for rec in raw_occurrence_records:
        counts[rec["final_bucket"]] += 1

    raw_found_count = len(raw_occurrence_records)
    assert sum(counts.values()) == raw_found_count
    return {
        "raw_found_count": raw_found_count,
        "redacted_count": counts["REDACTED"],
        "residual_from_raw_count": counts["RESIDUAL_FROM_RAW"],
        "unprocessed_count": counts["UNPROCESSED"],
        "consumed_by_outer_count": counts["CONSUMED_BY_OUTER"],
        "unprovable_count": counts["UNPROVABLE"],
    }
```

### 4.3 保留项与最终 `PASS` 合取门禁闭环

- **HMAC 规范不变（`R7-V5-06`）**：`address_group_id = hmac.new(run_salt, canonical_ipv6.encode("utf-8"), hashlib.sha256).digest()[:12].hex()`（固定 24 位小写十六进制 / 96 bit，仅单次运行内部关联，全渠道零泄露）。
- **计数注册表与全局汇总**：沿用 V8 第 5.2 节全部 14 个注册字段（含 `ipv6_detection.sanitized_total_placeholder_count`、`ipv6_detection.manual_review_count` 与顶层 `manual_review_total_count`），且原始 5 桶严格由 `aggregate_raw_five_buckets()` 产生，告警事件严格由 `AlertEventRegistry` 去重产生（`id_collision_detected == True` 立即触发 **`FAIL`**）。
- **最终 `PASS` 合取门禁（$C_1 \land \dots \land C_8$）与优先级表**：沿用 V7/V8 严格偏序 `FAIL > MANUAL_REVIEW > NOT VERIFIED > PASS`，且仅当 8 项合取条件全部满足、无 `PhaseAInvariantError`、无 `AlertEventIdCollisionError` 时输出 `PASS`（Exit `0`）。
