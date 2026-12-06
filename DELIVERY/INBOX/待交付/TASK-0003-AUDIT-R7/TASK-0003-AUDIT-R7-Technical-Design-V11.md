# `TASK-0003-AUDIT-R7` 技术设计方案 V11（完整独立终版）

- **仓库**：`r3v01nter/WinDevice-Inspector`
- **目标分支**：`delivery/TASK-0003-StageE-Expanded`
- **代码/脚本基线**：`3d68eac6b0e9527db2463fcf11ccdbfa5b37c01b`
- **基线版本与提交**：V10 @ `de0efc272b408dc9107af0d79cc188ea1cc451a7`（历史链：V6 `c739de20` → V7 `ea53a42e` → V8 `fde75956` → V9 `314c544d` → V10 `de0efc27`；本版保留 V6–V10 原文件不覆盖）
- **检测器目标版本**：`R7-ipaddress-positional-v11`
- **核心产品原则**：采集事实，保留证据，如实呈现，不替数据编故事。所有无法证明的情况必须保留为 `UNPROVABLE`、`NOT VERIFIED` 或 `MANUAL_REVIEW`，不得为了通过验收而人为分配来源。
- **阶段边界声明**：本文件为纯技术设计方案 V11。未修改任何 `src/`、`tests/` 或现有脚本，未运行 Python/PowerShell 验证，未启动 Antigravity 本机执行，未触碰 `main`，未进入 Stage F。等待 ChatGPT 独立审核明确批准后方可进入编码阶段。

## 一、明确保留的既有规范索引（带精确版本、路径、章节与 Commit）

1. **HMAC-SHA256 与全渠道零泄露规范**：
   - 出处：`DELIVERY/INBOX/待交付/TASK-0003-AUDIT-R7/TASK-0003-AUDIT-R7-Technical-Design-V6.md` 第六节（commit `c739de20de66f9a7e5082b5c7e5c43387c60add6`）。
   - 规范：`address_group_id = hmac.new(run_salt, canonical_ipv6.encode("utf-8"), hashlib.sha256).digest()[:12].hex()`（固定前 12 字节 / 96 bit / 24 位小写十六进制字符，单次运行 `run_salt = secrets.token_bytes(16)` 仅用于本次运行内部关联；原始 IPv6、`run_salt`、未脱敏上下文与内部哨兵 `<WDI_S_...>` 严禁泄露至 JSON、`stdout`、`stderr`、日志与异常）。
2. **独立候选扫描器主流程**：
   - 出处：`DELIVERY/INBOX/待交付/TASK-0003-AUDIT-R7/TASK-0003-AUDIT-R7-Technical-Design-V7.md` 第二节 `V7-02`（commit `ea53a42ecbae128f8a455a1f806d3544cb661c0b`）。
3. **收紧版命名空间白名单及全部 8 个辅助函数规范**：
   - 出处：`DELIVERY/INBOX/待交付/TASK-0003-AUDIT-R7/TASK-0003-AUDIT-R7-Technical-Design-V8.md` 第二节 `V8-02`（commit `fde7595678dadb949cfb6ac21d01aaa275caa73f`，Blob SHA `cacfa1ee0299cc008d29bb65cf68fcb92f04d27a`）。白名单拒绝后一律交由可疑片段分类机制处理，绝不直接断言为合法 IPv6。
4. **完整 256-bit SHA-256 告警事件 ID（64 位小写十六进制）与显式碰撞检测**：
   - 出处：`DELIVERY/INBOX/待交付/TASK-0003-AUDIT-R7/TASK-0003-AUDIT-R7-Technical-Design-V9.md` 第 4.1 节 `V9-04`（commit `314c544d67c0d289e5931f40022eb04417f81cc0`）。
5. **数量缺口与位置级缺失分离原则、重复 `canonical` IPv6 禁止任意绑定、双向引用框架、五桶注册表与 PASS 门禁基础**：
   - 出处：`DELIVERY/INBOX/待交付/TASK-0003-AUDIT-R7/TASK-0003-AUDIT-R7-Technical-Design-V10.md` 第一至四节 `V10-01` ~ `V10-04`（commit `de0efc272b408dc9107af0d79cc188ea1cc451a7`），并由本版 `V11-01` ~ `V11-03` 完成最终闭环增强。

## 二、`V11-01`：跨行占位符额外数量计算与两种残留证据分离

### 2.1 两种残留证据的严格定义与多重集合计算

对任意同签名组 `sig`（原始行集合 `G_raw[sig]`、脱敏行集合 `G_san[sig]`）：
- `R_occ`：原始组 `G_raw[sig]` 中全部权威有效 IPv6 出现位置总数。
- `R_pre`：原始组 `G_raw[sig]` 中原本就存在的 `<REDACTED_IPV6>` 占位符总数。
- `S_ph`：脱敏组 `G_san[sig]` 中全部 `<REDACTED_IPV6>` 占位符总数。

**严禁混淆两种残留证据**：
- **`r_position_proven_res`（位置级残留数）**：能够证明属于某个具体 `RawOccurrenceRecord` 的残留数量（即 `residual_from_raw_count` 在本组的贡献）。
- **`r_group_proven_res`（组级残留数）**：能够证明属于原始组 `G_raw[sig]` 多重集合的残留数量，即使因 `canonical` 重复无法确定具体原始行。
- **恒等约束**：
  $$0 \le r_{\text{position\_proven\_res}} \le r_{\text{group\_proven\_res}} \le R_{\text{occ}}$$

**`r_group_proven_res` 确定性多重集合计算算法**：
```python
def compute_group_residual_and_placeholder_bounds(
    raw_records_in_group: list[dict],
    san_residual_hits_raw: list[dict],  # 每条含 (san_line_no, san_start, san_end, canonical)
    R_pre: int,
    S_ph: int,
) -> dict:
    # 1. 强制按 (san_line_no, san_start, san_end) 去重，防止同一残留位置被重复扫描重复扣减
    seen_res_pos: set[tuple[int, int, int]] = set()
    unique_san_res: list[dict] = []
    duplicate_res_scan_hits = 0
    for h in san_residual_hits_raw:
        pk = (h["line"], h["span"][0], h["span"][1])
        if pk in seen_res_pos:
            duplicate_res_scan_hits += 1
            continue
        seen_res_pos.add(pk)
        unique_san_res.append(h)

    # 2. 构建原始组与脱敏残留组的 canonical 多重集合
    raw_by_canon: dict[str, list[dict]] = {}
    for rec in raw_records_in_group:
        raw_by_canon.setdefault(rec["canonical"], []).append(rec)

    san_res_by_canon: dict[str, list[dict]] = {}
    for h in unique_san_res:
        san_res_by_canon.setdefault(h["canonical"], []).append(h)

    R_occ = len(raw_records_in_group)
    r_group_proven_res = 0
    r_position_proven_res = 0
    unattributed_group_proven_res = 0
    introduced_residual_count = 0

    # 3. 逐 canonical 核算组级残留、位置级残留与新引入残留
    for canon, san_hits in san_res_by_canon.items():
        raw_list = raw_by_canon.get(canon, [])
        if not raw_list:
            # 原始组不存在该 canonical -> 新引入残留，绝不从 R_occ 扣减
            introduced_residual_count += len(san_hits)
            continue

        # 组级可证残留上限 = min(原始出现次数, 脱敏去重残留次数)
        proven_for_c = min(len(raw_list), len(san_hits))
        r_group_proven_res += proven_for_c
        if len(san_hits) > len(raw_list):
            introduced_residual_count += (len(san_hits) - len(raw_list))

        # 仅当原始组内唯一且脱敏残留唯一时，才允许位置级绑定；重复 canonical 严禁任意绑定具体行
        if len(raw_list) == 1 and len(san_hits) == 1:
            raw_list[0]["residual_matched"] = True
            r_position_proven_res += 1
        else:
            unattributed_group_proven_res += proven_for_c

    assert 0 <= r_position_proven_res <= r_group_proven_res <= R_occ
    assert r_position_proven_res + unattributed_group_proven_res == r_group_proven_res
    assert r_group_proven_res + introduced_residual_count == len(unique_san_res)

    # 4. 修订后的组级占位符容量与额外/缺口/未归属计算
    expected_new_placeholder_capacity = R_occ - r_group_proven_res
    group_extra = max(0, S_ph - R_pre - expected_new_placeholder_capacity)
    group_missing_deficit = max(0, expected_new_placeholder_capacity - max(0, S_ph - R_pre))
    group_unattributed_placeholder = S_ph - group_extra

    assert expected_new_placeholder_capacity >= 0
    assert group_extra >= 0 and group_missing_deficit >= 0 and group_unattributed_placeholder >= 0
    assert group_extra + group_unattributed_placeholder == S_ph

    return {
        "R_occ": R_occ,
        "R_pre": R_pre,
        "S_ph": S_ph,
        "r_group_proven_res": r_group_proven_res,
        "r_position_proven_res": r_position_proven_res,
        "unattributed_group_proven_res": unattributed_group_proven_res,
        "introduced_residual_count": introduced_residual_count,
        "duplicate_res_scan_hits": duplicate_res_scan_hits,
        "expected_new_placeholder_capacity": expected_new_placeholder_capacity,
        "group_extra": group_extra,
        "group_missing_deficit": group_missing_deficit,
        "group_unattributed_placeholder": group_unattributed_placeholder,
    }
```

### 2.2 五组可手算案例（案例 A ~ E）

| 案例 | 输入条件 | 逐步计算 | 关键输出计数 | 最终状态与理由 |
| :--- | :--- | :--- | :--- | :--- |
| **案例 A** | `R_occ=2`（`fe80::1`, `2001:db8::1`），`R_pre=0`，脱敏残留 `fe80::1`（1 个），`S_ph=3` | `r_group_proven_res=1`（`r_position_proven_res=1`）；`capacity = 2 - 1 = 1`；`group_extra = max(0, 3 - 0 - 1) = 2`；`group_missing_deficit = max(0, 1 - 3) = 0`；`group_unattributed = 3 - 2 = 1` | `group_extra=2`、`group_unattributed=1`、`residual_count=1` | **`FAIL`**（无低估，准确检出 2 个额外占位符 + 1 个残留） |
| **案例 B** | `R_occ=2`，`R_pre=2`，1 个原始 IPv6 残留，`S_ph=4` | `r_group_proven_res=1`；`capacity = 2 - 1 = 1`；扣除 `R_pre=2` 后余 `S_ph - R_pre = 2`；`group_extra = max(0, 4 - 2 - 1) = 1`；`group_missing_deficit = max(0, 1 - 2) = 0`；`group_unattributed = 4 - 1 = 3` | `group_extra=1`、`group_unattributed=3`、`residual_count=1` | **`FAIL`**（先扣除 2 个原始已有占位符，准确检出 1 个额外占位符 + 1 个残留） |
| **案例 C** | `R_occ=2`（两行均为 `fe80::1`），`R_pre=0`，脱敏残留 1 个 `fe80::1`，`S_ph=1` | `RawCount["fe80::1"]=2, SanResCount["fe80::1"]=1` → `r_group_proven_res=min(2,1)=1`，`r_position_proven_res=0`（两原始记录均不绑定，保留 `UNPROVABLE`）；`capacity = 2 - 1 = 1`；`group_extra=0`；`group_missing_deficit=0`；`group_unattributed=1` | `r_group_proven_res=1`、`r_position_proven_res=0`、`unattributed_group_proven_res=1`、`unprovable_count=2`、`group_unattributed=1` | **`FAIL`**（组级残留触发 `FAIL`，且绝不任意绑定具体原始行） |
| **案例 D** | `R_occ=2`（`fe80::1`, `2001:db8::1`），`R_pre=0`，脱敏出现原始组不存在的 `fd00::99`（1 个）+ `S_ph=2` | `fd00::99 not in RawCount` → `r_group_proven_res=0`，`introduced_residual_count=1`；`capacity = 2 - 0 = 2`；`group_extra = max(0, 2 - 0 - 2) = 0`；`group_unattributed=2` | `r_group_proven_res=0`、`introduced_residual_count=1`、`residual_count=1`、`group_extra=0` | **`FAIL`**（新引入残留绝不冒充原始残留扣减 `R_occ`） |
| **案例 E** | `R_occ=2`（`fe80::1`, `2001:db8::1`），`R_pre=0`，脱敏行 5 的 `(10,17)` 处 `fe80::1` 被重复扫描上报 2 次，`S_ph=2` | 按 `(5, 10, 17)` 去重得 `len(unique_san_res)=1`、`duplicate_res_scan_hits=1`；`r_group_proven_res=1`（绝非 2）；`capacity = 2 - 1 = 1`；`group_extra = max(0, 2 - 0 - 1) = 1` | `duplicate_res_scan_hits=1`、`r_group_proven_res=1`、`group_extra=1`、`residual_count=1` | **`FAIL`**（去重防止重复扣减 `R_occ`，并记录重复扫描告警） |

## 三、`V11-02`：阶段 A 删除事件全局一致性与 `CLEAN` 逐字符映射

### 3.1 全局原始字符所有权模型（最小单位：原始字符下标 `k`）

对原始行 `T_0` 的每一个字符下标 `k in range(len(T_0))`，同步维护 5 项全局状态：
- `expected_seg_refs[k]`：当前存活 `segs` 中引用字符 `k` 的全部 `seg_id` 列表。
- `expected_del_refs[k]`：全局 `deleted_events` 中引用字符 `k` 的全部 `del_id` 列表。
- `orig_status[k]`：`{"state": str, "seg_id": int | None, "del_indices": list[int]}`。
- `raw_char_owner[k]`：`("SEG", seg_id)` | `("DEL", del_id)` | `("SHARED_AMBIGUOUS", None)` | `("NONE", None)` | `("CONFLICT", None)`。
- `raw_char_mapping_state[k]`：明确区分 5 种状态：
  1. `UNIQUE_LIVE_SEG`（唯一存活 `CLEAN` 或 `MUTATED` 分段独占引用）；
  2. `UNIQUE_DELETED`（唯一删除事件独占引用，且存活分段引用为 0）；
  3. `SHARED_PARTIAL_AMBIGUOUS`（合法的部分改写/不确定来源引用，全部引用分段必为 `PARTIALLY_REWRITTEN` 且非独占）；
  4. `ORPHAN_NO_SOURCE`（不存在任何合法分段或删除引用 → 非法，阻断 `PASS`）；
  5. `CONFLICT_MULTI_EXCLUSIVE`（存在多个互相冲突的独占来源，含两个独立删除事件重复消费同一 `DELETED` 字符、存活独占段与删除事件冲突等 → 非法，阻断 `PASS`）。

### 3.2 删除事件全局约束与 `CLEAN` 逐字符双射映射

1. **删除事件全局约束（严格禁止重复消费）**：
   - 删除事件 ID 为严格连续稳定下标 `0, 1, ..., len(deleted_events) - 1`。
   - 单个 `DelEvent` 内多个 `orig_spans` 不允许重叠或越界。
   - **全局跨删除事件检查**：默认严禁两个独立删除事件重叠消费同一个原始字符 `k`。当 `orig_status[k]["state"] == "DELETED"` 时，**必须**满足 `len(expected_del_refs[k]) == 1` 且 `len(expected_seg_refs[k]) == 0`；一旦 `len(expected_del_refs[k]) >= 2`，直接判定 `CONFLICT_MULTI_EXCLUSIVE` 抛出 `E_PHASEA_DUP_DEL_GLOBAL` → `PHASE_A_MAPPING_UNPROVABLE`。
   - 仅当 `k` 早已因前序部分改写处于 `PARTIAL_OR_AMBIGUOUS` 状态（非 `DELETED`）时，才允许多个 `PARTIALLY_REWRITTEN` 残段后续分别被删除并登记在 `del_indices` 中，但此时状态仍保持 `PARTIAL_OR_AMBIGUOUS`（绝不判 `DELETED` 或 `CONSUMED_BY_OUTER`），且必须满足 `set(orig_status[k]["del_indices"]) == set(expected_del_refs[k])`。
2. **`CLEAN` 逐字符双向显式映射（不仅检查长度相等）**：
   对每个 `CLEAN` 分段 `s`（`cur=[c_0, c_1)`、`orig=[o_0, o_1)`）：
   - 正向映射：`cur_to_raw(c) = o_0 + (c - c_0)`（`c in [c_0, c_1)`）；
   - 反向映射：`raw_to_cur(k) = c_0 + (k - o_0)`（`k in [o_0, o_1)`）；
   - **逐字符校验**：对每个偏移 `d in range(c_1 - c_0)` 必须同时验证：
     1. `cur_to_raw(raw_to_cur(o_0 + d)) == o_0 + d` 且保序递增；
     2. **`T_r[c_0 + d] == T_0[o_0 + d]`**（逐字符内容一致，防止区间长度相等但映射错位或内容被篡改）；
     3. `orig_status[o_0 + d] == {"state": "CLEAN", "seg_id": s.seg_id, "del_indices": []}`。
3. **`MUTATED` / `PARTIALLY_REWRITTEN` / `DELETED` 精确条件**：
   - **`MUTATED`**：原始来源独占（`is_exclusive_owner=True`、`is_contiguous=True`、`len(orig_spans)==1`），允许当前字符数与原始字符数不同；其覆盖的每个原始字符 `k` 满足 `len(expected_seg_refs[k]) == 1` 且 `len(expected_del_refs[k]) == 0`（无其他分段、无删除事件参与）。
   - **`PARTIALLY_REWRITTEN`**：显式非独占（`is_exclusive_owner=False`），允许多个 `PARTIALLY_REWRITTEN` 段与 `DelEvent` 共同引用同一 `PARTIAL_OR_AMBIGUOUS` 字符，但绝不可作为唯一来源证明，绝不可产生 `CONSUMED_BY_OUTER`。
   - **`DELETED`**：`len(expected_del_refs[k]) == 1`、`len(expected_seg_refs[k]) == 0`、`orig_status[k]["seg_id"] is None`、`set(orig_status[k]["del_indices"]) == set(expected_del_refs[k])`。
   - **`INSERTED`**：强制 `orig_spans == ()`，严禁虚构任何原始来源。

### 3.3 `assert_phase_a_invariants()` 完整实现（含全局删除检查与 `CLEAN` 逐字符校验）

```python
def assert_phase_a_invariants(
    T_0: str,
    T_r: str,
    segs: list,
    deleted_events: list,
    orig_status: list[dict],
) -> tuple[list[tuple], list[str]]:
    raw_len, cur_len = len(T_0), len(T_r)
    if len(orig_status) != raw_len:
        raise PhaseAInvariantError("E_PHASEA_ORIG_STATUS_LEN")

    # I1：segs 覆盖 [0, cur_len) 无间隙无重叠
    if cur_len == 0:
        if segs:
            raise PhaseAInvariantError("E_PHASEA_NONEMPTY_SEGS_ON_EMPTY_TEXT")
    else:
        if not segs or segs[0].cur_start != 0 or segs[-1].cur_end != cur_len:
            raise PhaseAInvariantError("E_PHASEA_CUR_BOUNDARY")
        for i, s in enumerate(segs):
            if s.cur_start >= s.cur_end:
                raise PhaseAInvariantError("E_PHASEA_NONPOS_SEG")
            if i > 0 and segs[i - 1].cur_end != s.cur_start:
                raise PhaseAInvariantError("E_PHASEA_CUR_GAP_OR_OVERLAP")

    seg_by_id: dict[int, object] = {}
    expected_seg_refs: list[list[int]] = [[] for _ in range(raw_len)]
    expected_del_refs: list[list[int]] = [[] for _ in range(raw_len)]

    # I2-I4：正向构建 expected_seg_refs + CLEAN 逐字符双射内容验证
    for s in segs:
        if s.seg_id in seg_by_id:
            raise PhaseAInvariantError("E_PHASEA_DUP_SEG_ID")
        seg_by_id[s.seg_id] = s

        if s.status == "INSERTED":
            if s.orig_spans != () or not s.is_exclusive_owner:
                raise PhaseAInvariantError("E_PHASEA_INSERTED_FABRICATED_ORIGIN")
            continue
        if not s.orig_spans:
            raise PhaseAInvariantError("E_PHASEA_EMPTY_ORIG_SPANS")

        seen_in_seg: set[int] = set()
        for o_s, o_e in s.orig_spans:
            if not (0 <= o_s < o_e <= raw_len):
                raise PhaseAInvariantError("E_PHASEA_SEG_SPAN_OOB")
            for k in range(o_s, o_e):
                if k in seen_in_seg:
                    raise PhaseAInvariantError("E_PHASEA_SEG_INTERNAL_OVERLAP")
                seen_in_seg.add(k)
                expected_seg_refs[k].append(s.seg_id)

        if s.status == "CLEAN":
            if len(s.orig_spans) != 1 or not s.is_contiguous or not s.is_exclusive_owner:
                raise PhaseAInvariantError("E_PHASEA_CLEAN_FLAGS")
            o_s, o_e = s.orig_spans[0]
            if (s.cur_end - s.cur_start) != (o_e - o_s):
                raise PhaseAInvariantError("E_PHASEA_CLEAN_LEN")
            # 显式逐字符双射与内容核验（cur_to_raw & raw_to_cur）
            for d in range(o_e - o_s):
                c_idx = s.cur_start + d
                r_idx = o_s + d
                if T_r[c_idx] != T_0[r_idx]:
                    raise PhaseAInvariantError("E_PHASEA_CLEAN_CHAR_MAP_MISMATCH")
        elif s.status == "MUTATED":
            if len(s.orig_spans) != 1 or not s.is_contiguous or not s.is_exclusive_owner:
                raise PhaseAInvariantError("E_PHASEA_MUTATED_FLAGS")
        elif s.status == "PARTIALLY_REWRITTEN":
            if s.is_exclusive_owner:
                raise PhaseAInvariantError("E_PHASEA_PARTIAL_MUST_NOT_BE_EXCLUSIVE")
        else:
            raise PhaseAInvariantError("E_PHASEA_UNKNOWN_SEG_STATUS")

    # I5：正向构建 expected_del_refs（校验删除事件 ID 连续、段内不重叠）
    num_dels = len(deleted_events)
    for d_idx, ev in enumerate(deleted_events):
        if getattr(ev, "del_id", d_idx) != d_idx:
            raise PhaseAInvariantError("E_PHASEA_DEL_ID_NONCONTIGUOUS")
        seen_in_del: set[int] = set()
        for o_s, o_e in ev.orig_spans:
            if not (0 <= o_s < o_e <= raw_len):
                raise PhaseAInvariantError("E_PHASEA_DEL_SPAN_OOB")
            for k in range(o_s, o_e):
                if k in seen_in_del:
                    raise PhaseAInvariantError("E_PHASEA_DEL_INTERNAL_OVERLAP")
                seen_in_del.add(k)
                expected_del_refs[k].append(d_idx)

    # I6：逐原始字符 k 双向一致性与全局所有权判定
    raw_char_owner: list[tuple] = []
    raw_char_mapping_state: list[str] = []
    for k in range(raw_len):
        st = orig_status[k]["state"]
        rec_sid = orig_status[k]["seg_id"]
        rec_dels = orig_status[k]["del_indices"]

        if len(set(rec_dels)) != len(rec_dels):
            raise PhaseAInvariantError("E_PHASEA_ORIG_DUP_DEL_IDX")
        for did in rec_dels:
            if not (0 <= did < num_dels):
                raise PhaseAInvariantError("E_PHASEA_ORIG_PHANTOM_DEL_ID")
        if set(rec_dels) != set(expected_del_refs[k]):
            raise PhaseAInvariantError("E_PHASEA_DEL_BIDIR_MISMATCH")
        if rec_sid is not None and rec_sid not in seg_by_id:
            raise PhaseAInvariantError("E_PHASEA_ORIG_PHANTOM_SEG_ID")

        if len(expected_seg_refs[k]) + len(expected_del_refs[k]) == 0:
            raise PhaseAInvariantError("E_PHASEA_ORPHAN_RAW_CHAR")

        if st == "CLEAN":
            if len(expected_seg_refs[k]) != 1 or len(expected_del_refs[k]) != 0:
                raise PhaseAInvariantError("E_PHASEA_CONFLICT_MULTI_EXCLUSIVE")
            sid = expected_seg_refs[k][0]
            if rec_sid != sid or seg_by_id[sid].status != "CLEAN":
                raise PhaseAInvariantError("E_PHASEA_CLEAN_OWNER_MISMATCH")
            raw_char_owner.append(("SEG", sid))
            raw_char_mapping_state.append("UNIQUE_LIVE_SEG")
        elif st == "MUTATED":
            if len(expected_seg_refs[k]) != 1 or len(expected_del_refs[k]) != 0:
                raise PhaseAInvariantError("E_PHASEA_CONFLICT_MULTI_EXCLUSIVE")
            sid = expected_seg_refs[k][0]
            if rec_sid != sid or seg_by_id[sid].status != "MUTATED":
                raise PhaseAInvariantError("E_PHASEA_MUTATED_OWNER_MISMATCH")
            raw_char_owner.append(("SEG", sid))
            raw_char_mapping_state.append("UNIQUE_LIVE_SEG")
        elif st == "DELETED":
            if len(expected_seg_refs[k]) != 0 or rec_sid is not None:
                raise PhaseAInvariantError("E_PHASEA_DELETED_CONFLICT_LIVE_SEG")
            if len(expected_del_refs[k]) != 1:
                raise PhaseAInvariantError("E_PHASEA_DUP_DEL_GLOBAL")
            raw_char_owner.append(("DEL", expected_del_refs[k][0]))
            raw_char_mapping_state.append("UNIQUE_DELETED")
        elif st == "PARTIAL_OR_AMBIGUOUS":
            if rec_sid is not None:
                raise PhaseAInvariantError("E_PHASEA_PARTIAL_NONNULL_SEG_ID")
            for sid in expected_seg_refs[k]:
                if seg_by_id[sid].status != "PARTIALLY_REWRITTEN" or seg_by_id[sid].is_exclusive_owner:
                    raise PhaseAInvariantError("E_PHASEA_PARTIAL_REF_EXCLUSIVE_SEG")
            raw_char_owner.append(("SHARED_AMBIGUOUS", None))
            raw_char_mapping_state.append("SHARED_PARTIAL_AMBIGUOUS")
        else:
            raise PhaseAInvariantError("E_PHASEA_UNKNOWN_ORIG_STATE")

    return raw_char_owner, raw_char_mapping_state
```

### 3.4 十组阶段 A 强制反例表（全部阻断 `PASS` → `PHASE_A_MAPPING_UNPROVABLE`）

| 序号 | 反例场景与输入结构 | 触发不变量 | 检测位置 | 预期错误代码 | 阻断 `PASS` |
| :---: | :--- | :--- | :--- | :--- | :---: |
| 1 | 两个独立删除事件 `DelEvent[0]` 与 `DelEvent[1]` 均引用 `orig_spans=((1,2),)`，`orig_status[1].state="DELETED"` | 全局禁止重复删除消费 | `I6` (`DELETED` 分支) | `E_PHASEA_DUP_DEL_GLOBAL` | 是 |
| 2 | `DelEvent[0]` 覆盖 `(1,4)`、`DelEvent[1]` 覆盖 `(3,5)`，区间在 `k=3` 彼此重叠 | 全局删除区间不重叠 | `I6` (`len(expected_del_refs[3])==2`) | `E_PHASEA_DUP_DEL_GLOBAL` | 是 |
| 3 | `k=2` 同时被 `DelEvent[0]`（`(2,3)`）与 `Seg(CLEAN, orig=((0,5),))` 引用 | 独占存活段与删除冲突 | `I6` (`CLEAN` 分支 `len(del_refs)!=0`) | `E_PHASEA_CONFLICT_MULTI_EXCLUSIVE` | 是 |
| 4 | `T_0="abcd"`、`T_r="abXd"`，`Seg(CLEAN, cur=[0,4), orig=((0,4),))` 长度均为 4 但 `d=2` 处 `'X' != 'c'` | `CLEAN` 逐字符内容双射 | `I2` (`T_r[c_idx] != T_0[r_idx]`) | `E_PHASEA_CLEAN_CHAR_MAP_MISMATCH` | 是 |
| 5 | `Seg(PARTIALLY_REWRITTEN, orig=((1,4),))` 与 `DelEvent[0]((1,4))` 共存，但 `orig_status[2].del_indices=[]` | 部分改写与删除双向一致 | `I6` (`set(rec_dels) != set(expected_del_refs)`) | `E_PHASEA_DEL_BIDIR_MISMATCH` | 是 |
| 6 | `DelEvent[0]` 覆盖 `(1,3)`，但 `orig_status[1].del_indices=[]` | 删除事件反向缺失 | `I6` (`set(rec_dels) != set(expected_del_refs)`) | `E_PHASEA_DEL_BIDIR_MISMATCH` | 是 |
| 7 | `deleted_events=[]`，但 `orig_status[1].del_indices=[7]` | 原始状态引用幽灵删除 ID | `I6` (`not (0 <= did < num_dels)`) | `E_PHASEA_ORIG_PHANTOM_DEL_ID` | 是 |
| 8 | `k=4` 既未出现在任何 `segs.orig_spans`，也未出现在任何 `deleted_events.orig_spans` | 原始字符无遗漏 | `I6` (`len(seg_refs)+len(del_refs)==0`) | `E_PHASEA_ORPHAN_RAW_CHAR` | 是 |
| 9 | 两个 `MUTATED` 段 `Seg 1((0,4))` 与 `Seg 2((2,6))` 同时独占引用 `k=2` | 独占来源唯一性 | `I6` (`len(expected_seg_refs[2])==2`) | `E_PHASEA_CONFLICT_MULTI_EXCLUSIVE` | 是 |
| 10 | `Seg(INSERTED, cur=[1,3), orig_spans=((0,2),))` 虚构原始来源 | `INSERTED` 零原始来源 | `I2` (`s.orig_spans != ()`) | `E_PHASEA_INSERTED_FABRICATED_ORIGIN` | 是 |

## 四、`V11-03`：独立原始位置集合与最终记录注册表双向完整性验证

### 4.1 统一坐标规范（`position_key = (raw_line_no, raw_start, raw_end)`）

所有检测器与扫描器必须遵循同一坐标规范，但**严禁共用候选提取逻辑**：
1. **UTF-8 BOM 处理**：读取原始字节 `raw_bytes` 后，若以 `b"\xef\xbb\xbf"` 开头，先剥离 3 字节 BOM 再以 UTF-8 解码为字符串 `raw_text`（BOM 绝不计入第 1 行偏移）。
2. **换行符（CRLF / LF）**：若 `"\r\n"` 存在则按 `"\r\n"` 拆行，否则按 `"\n"` 拆行（单独由 `pure_crlf` 核验换行规范）；行文本不含 `\r` 或 `\n`；`raw_line_no` 为 **1-based** 整数。
3. **字符偏移与半开区间**：`raw_start`、`raw_end` 为 **0-based Unicode 码点（Python `str` 索引）半开区间 `[raw_start, raw_end)`**（非 UTF-8 字节偏移，确保中文与多字节字符不引发偏移漂移）。
4. **重复与相邻地址**：同行重复 IPv6 具有不同 `(raw_start, raw_end)`；相邻 IPv6（如 `[fe80::1][2001:db8::1]`）满足 `end_1 <= start_2`，严格不重叠。
5. **边界归属契约**：`[fe80::1]` 含平衡方括号；`[fe80::1]:8080` 仅覆盖 `[fe80::1]`（不含 `:8080`）；`2001:db8::1/64` 仅覆盖 `2001:db8::1`（不含 `/64`）；`fe80::1%Ethernet_1` 覆盖完整含合法 `%zone` 区间。

### 4.2 四大集合定义与双向完整性核验算法

- **`P_primary`**：主检测器 `find_ipv6_matches_in_line()` 直接扫描 `raw_lines` 确认的合法 IPv6 位置集合及映射 `canon_primary[pk]`。
- **`P_independent`**：独立候选扫描器 `independent_ipv6_candidate_scan()` **直接独立读取 `raw_lines`**（严禁复用主检测器任何提取结果、正则或候选列表；可疑片段单列 `P_suspicious` 不混入）确认的 `VALID_IPV6` 位置集合及映射 `canon_independent[pk]`。
- **`P_authoritative`**：当且仅当 `P_primary == P_independent`、两者均无重复上报、行内无重叠区间、且所有 `pk` 满足 `canon_primary[pk] == canon_independent[pk]` 时，构建权威集合 `P_authoritative = P_primary`（否则置 `authoritative_set_conflict = True`，取并集做审计报告并阻断 `PASS`）。
- **`P_registry`**：最终 `raw_occurrence_records` 中的 `{(r["raw_line_no"], r["raw_span"][0], r["raw_span"][1])}` 集合。

```python
def verify_raw_position_sets_and_registry(
    primary_hits: list[dict],
    independent_valid_hits: list[dict],
    raw_occurrence_records: list[dict],
) -> dict:
    # 1. 检测单侧扫描器重复上报与行内区间重叠
    def index_and_check(hits: list[dict], label: str):
        pos_set, canon_map, dup_list, overlap_list = set(), {}, [], []
        by_line: dict[int, list[tuple[int, int]]] = {}
        for h in hits:
            pk = (h["line"], h["span"][0], h["span"][1])
            if pk in pos_set:
                dup_list.append(pk)
                continue
            pos_set.add(pk)
            canon_map[pk] = h["canonical"]
            by_line.setdefault(h["line"], []).append((h["span"][0], h["span"][1]))
        for ln, spans in by_line.items():
            spans.sort()
            for i in range(1, len(spans)):
                if spans[i - 1][1] > spans[i][0]:
                    overlap_list.append((ln, spans[i - 1], spans[i]))
        return pos_set, canon_map, dup_list, overlap_list

    P_primary, canon_p, dup_p, ov_p = index_and_check(primary_hits, "primary")
    P_independent, canon_i, dup_i, ov_i = index_and_check(independent_valid_hits, "independent")

    missing_from_primary = P_independent - P_primary
    missing_from_independent = P_primary - P_independent
    canonical_mismatches = [
        pk for pk in (P_primary & P_independent) if canon_p[pk] != canon_i[pk]
    ]

    # 2. 权威集合：若两侧一致则等于 P_primary，否则以并集记录缺口并标记阻断
    P_authoritative = P_primary | P_independent

    # 3. 注册表位置集合与重复检查
    P_registry, reg_dups = set(), []
    for rec in raw_occurrence_records:
        pk = (rec["raw_line_no"], rec["raw_span"][0], rec["raw_span"][1])
        if pk in P_registry:
            reg_dups.append(pk)
        P_registry.add(pk)

    missing_from_registry = P_authoritative - P_registry
    unexpected_in_registry = P_registry - P_authoritative

    sets_consistent = (
        P_primary == P_independent
        and P_registry == P_authoritative
        and not dup_p and not dup_i and not reg_dups
        and not ov_p and not ov_i
        and not canonical_mismatches
        and not missing_from_registry
        and not unexpected_in_registry
    )
    return {
        "sets_consistent": sets_consistent,
        "missing_from_primary": sorted(missing_from_primary),
        "missing_from_independent": sorted(missing_from_independent),
        "missing_from_registry": sorted(missing_from_registry),
        "unexpected_in_registry": sorted(unexpected_in_registry),
        "canonical_mismatches": sorted(canonical_mismatches),
        "duplicate_emissions": {"primary": dup_p, "independent": dup_i, "registry": reg_dups},
        "overlapping_spans": {"primary": ov_p, "independent": ov_i},
    }
```

### 4.3 十组位置集合与注册表手算案例（案例 1 ~ 10）

记位置简写：`p1=(1,4,11)`、`p2=(1,15,26)`、`p3=(1,4,15)`、`p4=(1,10,20)`、`p5=(1,5,12)`。

| 案例 | 场景描述 | `P_primary` / `P_independent` / `P_authoritative` / `P_registry` | 集合差异与冲突 | 最终状态与 `PASS` 门禁 |
| :---: | :--- | :--- | :--- | :--- |
| **1** | 两个真实 IPv6（`p1`, `p2`），上游只注册 1 个（`p1`） | `{p1,p2}` / `{p1,p2}` / `{p1,p2}` / `{p1}` | `missing_from_registry={p2}` | **`FAIL`**（阻断 `PASS`） |
| **2** | 两个相同 canonical `fe80::1`（`p1`, `p2`），只注册 `p1` | `{p1,p2}` / `{p1,p2}` / `{p1,p2}` / `{p1}` | `missing_from_registry={p2}`（按位置而非 canonical 判定） | **`FAIL`**（阻断 `PASS`） |
| **3** | 两个不同位置 `p1`, `p2` 被上游错误合并为单条 `p3=(1,4,26)` | `{p1,p2}` / `{p1,p2}` / `{p1,p2}` / `{p3}` | `missing_from_registry={p1,p2}`, `unexpected_in_registry={p3}` | **`FAIL`**（阻断 `PASS`） |
| **4** | 相同位置 `p1` 被重复注册 2 次 | `{p1}` / `{p1}` / `{p1}` / `{p1}`（`reg_dups=[p1]`） | `reg_dups=[p1]` + `validate_and_aggregate_raw_records` 抛异常 | **`FAIL`**（阻断 `PASS`） |
| **5** | 主检测器发现 `p1, p2`，独立扫描器漏检 `p2` | `{p1,p2}` / `{p1}` / `{p1,p2}` / `{p1,p2}` | `missing_from_independent={p2}` | **`FAIL`**（阻断 `PASS`） |
| **6** | 独立扫描器发现 `p1, p2`，主检测器漏检 `p2` | `{p1}` / `{p1,p2}` / `{p1,p2}` / `{p1}` | `missing_from_primary={p2}`, `missing_from_registry={p2}` | **`FAIL`**（阻断 `PASS`） |
| **7** | 数量均为 1，但位置不同（`P_primary={p1}`, `P_independent={p5}`） | `{p1}` / `{p5}` / `{p1,p5}` / `{p1}` | `missing_from_primary={p5}`, `missing_from_independent={p1}`, `missing_from_registry={p5}` | **`FAIL`**（数量相等不替代集合相等，阻断 `PASS`） |
| **8** | 位置均一致 `{p1}`，但 `canon_p[p1]="fe80::1"` vs `canon_i[p1]="fe80::2"` | `{p1}` / `{p1}` / `{p1}` / `{p1}` | `canonical_mismatches=[p1]` | **`FAIL`**（阻断 `PASS`） |
| **9** | 相邻候选区间重叠 `p1=(1,4,11)` 与 `p4=(1,10,20)`（`11 > 10`） | `{p1,p4}` / `{p1,p4}` / `{p1,p4}` / `{p1,p4}` | `overlapping_spans=[(1,(4,11),(10,20))]` | **`FAIL`**（阻断 `PASS`） |
| **10** | BOM 未剥离或字节偏移导致一侧偏 +1/+3（`p1=(1,4,11)` vs `p5=(1,5,12)`） | `{p1}` / `{p5}` / `{p1,p5}` / `{p1}` | `missing_from_primary={p5}`, `missing_from_independent={p1}` | **`FAIL`**（坐标错位立即暴露并阻断 `PASS`） |

## 五、最终 `PASS` 合取门禁与严格优先级

**严格偏序**：`FAIL > MANUAL_REVIEW > NOT VERIFIED > PASS`（任何不变量失败均不得通过数量守恒或其他统计项抵消）。

仅当以下全部 13 项机械可验证条件**同时成立**时，才允许输出 `overall_verdict = "PASS"`（CLI Exit `0`）：
1. `group_extra` 按修订公式 `max(0, S_ph - R_pre - R_occ + r_group_proven_res)` 计算且全报告 `extra_placeholder_count == 0`、`unattributed_missing_placeholder_deficit_count == 0`。
2. 组级残留与位置级残留严格分离且 `residual_count == 0`（含 `r_group_proven_res == r_position_proven_res == introduced_residual_count == unattributed_residual_count == 0`、`duplicate_res_scan_hits == 0`）。
3. 阶段 A 通过全部双向不变量 `assert_phase_a_invariants()`（无重复删除、无幽灵 ID、无孤儿字符、无多独占冲突，`phase_a_invariant_failed == False`）。
4. 全部 `CLEAN` 段通过逐字符双射与内容核验（`T_r[c_idx] == T_0[r_idx]`）。
5. 全部原始字符均具备合法来源状态，且所有原始 IPv6 100% 落入单个 `CLEAN` 段（`consumed_by_outer_count == 0`）。
6. `P_primary == P_independent`（无漏检、无重叠、无重复上报、同位 `canonical` 一致）。
7. `P_registry == P_authoritative`。
8. `missing_from_registry` 为空集合。
9. `unexpected_in_registry` 为空集合。
10. 所有 `RawOccurrenceRecord` 的 `(raw_line_no, raw_span)` 全局唯一。
11. 所有 `occ_id` 合法、唯一且严格等于 `0 .. raw_found_count - 1`（`record_registry_integrity_failed == False`）。
12. 五桶统计完全由 `validate_and_aggregate_raw_records()` 生成，满足 `raw_found_count == redacted_count` 且其余四桶全为 `0`，脱敏占位符满足 `sanitized_total_placeholder_count == pre_existing_placeholder_count + redacted_count` 且 `unattributed_placeholder_count == 0`。
13. 无任何 `UNPROVABLE`、`MANUAL_REVIEW`、`NOT VERIFIED` 或 `FAIL` 事件（含 `unmatched_sanitized_content_count == 0`、`line_and_chapter_integrity == PASS`、`alert_event_id_collision_detected == False`、`ipv6_detection.manual_review_count == 0`、`manual_review_total_count == 0`、无 DP 超限、无哨兵异常、无全渠道隐私泄露，且落盘读回 `sanitized_sha256` 一致）。
