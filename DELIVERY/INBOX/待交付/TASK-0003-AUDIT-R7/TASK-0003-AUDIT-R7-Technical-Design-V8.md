# `TASK-0003-AUDIT-R7` 技术设计方案 V8（可执行算法自洽版）

- **仓库**：`r3v01nter/WinDevice-Inspector`
- **基线分支**：`delivery/TASK-0003-StageE-Expanded`
- **代码/脚本基线**：`3d68eac6b0e9527db2463fcf11ccdbfa5b37c01b`（V6 提交：`c739de20de66f9a7e5082b5c7e5c43387c60add6`；V7 提交：`ea53a42ecbae128f8a455a1f806d3544cb661c0b`，本版保留 V6、V7 原文件不覆盖）
- **检测器目标版本**：`R7-ipaddress-positional-v8`
- **已通过不变项**：`R7-V5-06`（HMAC-SHA256 前 12 字节 / 24 位小写十六进制表达式及全渠道零泄露约束）已通过审核，本版原样保留。
- **阶段边界声明**：本文件为纯技术设计方案 V8。未修改任何源代码、测试文件或现有脚本，未启动本机执行或 Antigravity 实机验证，未触碰 `main` 分支，未进入 Stage F。等待 ChatGPT 独立审核明确批准后方可进入编码阶段。

## 一、`V8-01`：逐位置分类、DP 唯一分支真实命中数量与四桶严格守恒

### 1.1 第一层：`E/S` 确定性结构比较（定位非占位符差异与鸽巢下界）

对每对已关联的预期脱敏行 `E`（含块序列 `B_0=A_0, B_1=P_0, ..., B_{2K}=A_K`，其中 `A_i` 记录原始已有 `<REDACTED_IPV6>` 相对偏移列表 `pre_rel_spans[i]`）与实际脱敏行 `S`：

```python
IPV6_PH_TOKEN_RE = re.compile(r"\[<REDACTED_IPV6>\]|<REDACTED_IPV6>")

def tokenize_ipv6_placeholders(line: str) -> list[dict]:
    tokens, pos = [], 0
    for m in IPV6_PH_TOKEN_RE.finditer(line):
        tokens.append({"kind": "TEXT", "start": pos, "end": m.start(), "text": line[pos:m.start()]})
        tokens.append({"kind": "PH", "start": m.start(), "end": m.end(), "text": m.group(0)})
        pos = m.end()
    tokens.append({"kind": "TEXT", "start": pos, "end": len(line), "text": line[pos:]})
    return tokens

def compare_expected_and_sanitized_line(E: str, S: str, n_pre_raw: int, K_surv: int, has_residual_v6: bool) -> dict:
    if S == E:
        return {"exact_equal": True, "structural_mismatch": False, "layer1_extra_ph": 0, "layer1_missing_v6": 0, "reasons": []}

    e_toks = tokenize_ipv6_placeholders(E)
    s_toks = tokenize_ipv6_placeholders(S)
    e_phs = [t for t in e_toks if t["kind"] == "PH"]
    s_phs = [t for t in s_toks if t["kind"] == "PH"]
    e_texts = [t["text"] for t in e_toks if t["kind"] == "TEXT"]
    s_texts = [t["text"] for t in s_toks if t["kind"] == "TEXT"]

    N_max = n_pre_raw + K_surv
    n_san = len(s_phs)
    layer1_extra_ph = max(0, n_san - N_max)
    layer1_missing_v6 = max(0, K_surv - max(0, n_san - n_pre_raw)) if (not has_residual_v6 and n_san < N_max) else 0

    structural_mismatch, reasons = False, []
    if n_san == N_max:
        if s_texts != e_texts:
            structural_mismatch = True
            reasons.append("NON_IPV6_TEXT_DIFF_SAME_PH_COUNT")
        elif [t["text"] for t in s_phs] != [t["text"] for t in e_phs]:
            structural_mismatch = True
            reasons.append("PLACEHOLDER_BRACKET_FORM_DIFF")
    else:
        # 折叠比较仅用于检测普通文本/字段是否同步被增删改，绝不单独用于证明占位符位置正确
        if "".join(s_texts) != "".join(e_texts):
            structural_mismatch = True
            reasons.append("NON_IPV6_TEXT_DIFF_WITH_PH_DELTA")
        elif n_san < N_max and layer1_missing_v6 == 0:
            structural_mismatch = True
            reasons.append("PRE_EXISTING_PLACEHOLDER_DELETED")

    return {
        "exact_equal": False,
        "structural_mismatch": structural_mismatch,
        "layer1_extra_ph": layer1_extra_ph,
        "layer1_missing_v6": layer1_missing_v6,
        "reasons": reasons,
    }
```

### 1.2 第二层：DP 唯一分支逐位置核销算法（消除假设全命中冲突）

严禁预先假设 `redacted = K_surv` 或用理论总量相减计算 `extra`。所有计数严格由**逐位置核对结果**导出：

```python
def classify_line_placeholders_and_occurrences(
    s_phs: list[dict],
    K_surv: int,
    n_pre_raw: int,
    pre_rel_spans: list[list[tuple[int, int]]],
    dp_result: dict,
    layer1: dict,
    has_raw_ref: bool,
) -> dict:
    n_san = len(s_phs)
    s_ph_spans = [(t["start"], t["end"]) for t in s_phs]
    s_ph_set = set(s_ph_spans)

    # 分支 A：无 --raw-reference
    if not has_raw_ref:
        return {
            "occ_status": [],
            "line_redacted": 0,
            "line_pre_existing": 0,
            "line_extra": 0,
            "line_unattributed": n_san,
            "missing_expected_v6": 0,
            "missing_pre_existing_ph": 0,
        }

    # 分支 B：DP 返回 M == 1 且通过弱锚点门禁 -> 严格逐位置回溯核销
    if dp_result["status"] == "UNIQUE_MATCH":
        block_spans = dp_result["block_spans"]  # 长度 2*K_surv + 1
        matched_redacted: set[tuple[int, int]] = set()
        matched_pre: set[tuple[int, int]] = set()
        occ_status: list[str] = []

        # B1. 逐个核对预期新增占位符 P_j (0 <= j < K_surv)
        for j in range(K_surv):
            sp = block_spans[2 * j + 1]
            if sp in s_ph_set and sp not in matched_redacted:
                matched_redacted.add(sp)
                occ_status.append("REDACTED")
            else:
                occ_status.append("UNPROCESSED")

        # B2. 逐个核对预期原有占位符 (位于锚点块 A_i 内)
        expected_pre_total = 0
        for i in range(K_surv + 1):
            a_start, _ = block_spans[2 * i]
            for rel_s, rel_e in pre_rel_spans[i]:
                expected_pre_total += 1
                exp_sp = (a_start + rel_s, a_start + rel_e)
                if exp_sp in s_ph_set and exp_sp not in matched_redacted and exp_sp not in matched_pre:
                    matched_pre.add(exp_sp)

        # B3. 逐个核对实际占位符 S_phs：未被 B1/B2 命中的全部归入 extra_spans
        extra_spans = [sp for sp in s_ph_spans if sp not in matched_redacted and sp not in matched_pre]

        line_redacted = len(matched_redacted)
        line_pre_existing = len(matched_pre)
        line_extra = len(extra_spans)
        line_unattributed = 0
        assert line_redacted + line_pre_existing + line_extra + line_unattributed == n_san

        return {
            "occ_status": occ_status,
            "line_redacted": line_redacted,
            "line_pre_existing": line_pre_existing,
            "line_extra": line_extra,
            "line_unattributed": line_unattributed,
            "missing_expected_v6": K_surv - line_redacted,
            "missing_pre_existing_ph": expected_pre_total - line_pre_existing,
        }

    # 分支 C：DP 返回 M != 1、弱锚点未过或 DP 超限 -> 第一层鸽巢下界锁定 extra，余量归 unattributed
    line_extra = layer1["layer1_extra_ph"]  # max(0, n_san - (n_pre_raw + K_surv))
    line_unattributed = n_san - line_extra
    assert line_extra + line_unattributed == n_san

    # 原始 IPv6 归属：先扣除第一层证实缺失的数量计入 UNPROCESSED，其余计入 UNPROVABLE
    miss_cnt = layer1["layer1_missing_v6"]
    occ_status = ["UNPROCESSED"] * miss_cnt + ["UNPROVABLE"] * (K_surv - miss_cnt)
    return {
        "occ_status": occ_status,
        "line_redacted": 0,
        "line_pre_existing": 0,
        "line_extra": line_extra,
        "line_unattributed": line_unattributed,
        "missing_expected_v6": miss_cnt,
        "missing_pre_existing_ph": 0,
    }
```

- **守恒保证**：三条分支均以断言强制满足 `line_redacted + line_pre_existing + line_extra + line_unattributed == n_san`，且每个预期位置均有独立命中/未命中判定（`missing_expected_v6 > 0` → `unprocessed_count` → `FAIL`；`missing_pre_existing_ph > 0` → `unmatched_sanitized_content_count` → `FAIL`）。

## 二、`V8-02`：收紧命名空间白名单、完整辅助函数注册表与 `M4-b-ref` 多重边界规则

### 2.1 独立候选扫描器辅助函数注册表（全部在本版给出唯一规范定义）

| 序号 | 函数/常量名 | 职责 | 状态 |
| :---: | :--- | :--- | :--- |
| 1 | `split_preserving_atomic_placeholders_with_spans(line)` | 保护 `<REDACTED_...>` 整体不拆散并按非冒号分隔符粗切分，保留 `(start, end)` | V8 规范定义（沿用 V7） |
| 2 | `strip_trailing_sentence_punct(tok)` | 仅剥离末尾 `.,;!?`，保留内部 IPv4 点号、末尾 `::` 与 `]` | V8 规范定义（见下） |
| 3 | `split_zone(tok)` 与 `ZONE_ID_RE` | 拆分 `%zone` 并标记空 zone、多 `%`、长度 `1..64` 与合法字符集 | V8 规范定义（见下） |
| 4 | `classify_ipv6_subtype(addr, zone)` | 基于 `ipaddress.IPv6Address` 返回 6 类标准子类型 | V8 规范定义（见下） |
| 5 | `matches_m4_placeholder_fragment(tok)` | 检测非 IPv6 脱敏占位符侵入冒号结构（M4-a） | V8 规范定义（见下） |
| 6 | `matches_m1_m2_m3_malformed(base, zone, has_pct, multi_pct)` | 检测三冒号/多 `::`（M1）、段长/段数越界（M2）、IPv6 前缀非法尾段（M3） | V8 规范定义（见下） |
| 7 | `matches_m4b_standalone(tok)` | 无原始参考时独立捕获非法段替换与悬空冒号截断残片（M4-b-standalone） | V8 规范定义（见下） |
| 8 | `is_namespace_colon_text(base)` | **V8 收紧版**多级 `::` 命名空间白名单（明确拒绝 `abcd::xyz` 等首/尾纯十六进制段） | V8 规范定义（见下） |

### 2.2 全部核心辅助函数唯一规范实现

```python
ZONE_ID_RE = re.compile(r"^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$")
MAC_RE = re.compile(r"^(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}$")
TIME_ONLY_RE = re.compile(r"^\d{1,2}:\d{2}:\d{2}(?:\.\d{1,9})?$")
HEX_HEXTET_RE = re.compile(r"^[0-9A-Fa-f]{1,4}$")
IDENT_SEG_RE = re.compile(r"^[A-Za-z_][A-Za-z0-9_]*$")
M4A_PLACEHOLDER_FRAGMENT_RE = re.compile(
    r"(?:(?:[0-9A-Fa-f]{1,4}:|::)<REDACTED_(?!IPV6>)[A-Z0-9_]+>(?::[0-9A-Fa-f]{0,4}|::|:)?|"
    r"<REDACTED_(?!IPV6>)[A-Z0-9_]+>(?:::[0-9A-Fa-f]{0,4}|(?::[0-9A-Fa-f]{1,4}){1,7}))"
)
M3_IPV6_PREFIX_RE = re.compile(
    r"^(?:::ffff:|fe80::|fc[0-9a-f]{2}::|fd[0-9a-f]{2}::|(?:[0-9a-f]{1,4}:){2,7}:?)",
    re.IGNORECASE,
)
M4B_DANGLING_COLON_RE = re.compile(r"^(?:[0-9A-Fa-f]{1,4}:){2,}$|^:(?::?[0-9A-Fa-f]{1,4}){1,7}:$")

def strip_trailing_sentence_punct(tok: str) -> str:
    while tok and tok[-1] in ".,;!?":
        tok = tok[:-1]
    return tok

def split_zone(tok: str) -> tuple[str, str | None, bool, bool]:
    pct_count = tok.count("%")
    if pct_count == 0:
        return tok, None, False, False
    base, rest = tok.split("%", 1)
    return base, rest, True, (pct_count >= 2)

def classify_ipv6_subtype(addr: ipaddress.IPv6Address, zone: str | None) -> str:
    if zone is not None:
        return "ipv6_with_zone"
    if addr.ipv4_mapped is not None:
        return "ipv4_mapped_ipv6"
    if addr.is_loopback:
        return "ipv6_loopback"
    if addr.is_unspecified:
        return "ipv6_unspecified"
    if addr.is_link_local:
        return "ipv6_link_local"
    return "ipv6_unicast_or_other"

def matches_m4_placeholder_fragment(tok: str) -> bool:
    if tok in ("<REDACTED_IPV6>", "[<REDACTED_IPV6>]"):
        return False
    return bool(M4A_PLACEHOLDER_FRAGMENT_RE.search(tok))

def matches_m1_m2_m3_malformed(base: str, zone: str | None, has_pct: bool, multi_pct: bool) -> bool:
    if multi_pct and ":" in base and re.fullmatch(r"[0-9A-Fa-f:.]+", base):
        return True
    if (":::" in base or base.count("::") >= 2) and re.fullmatch(r"[0-9A-Fa-f:.]+", base):
        return True
    segs = base.split(":")
    non_empty = [s for s in segs if s != ""]
    if len(segs) >= 3 and non_empty and all(re.fullmatch(r"[0-9A-Fa-f]+", s) for s in non_empty):
        if any(len(s) >= 5 for s in non_empty) or len(segs) > 8:
            return True
    if M3_IPV6_PREFIX_RE.match(base) and len(segs) >= 3:
        return True
    return False

def matches_m4b_standalone(tok: str) -> bool:
    if tok in ("<REDACTED_IPV6>", "[<REDACTED_IPV6>]") or MAC_RE.fullmatch(tok) or TIME_ONLY_RE.fullmatch(tok):
        return False
    if M4B_DANGLING_COLON_RE.fullmatch(tok):
        return True
    if tok.count(":") < 2:
        return False
    segs = [s for s in tok.split(":") if s != ""]
    if len(segs) < 2:
        return False
    has_numeric_hex_edge = any(HEX_HEXTET_RE.fullmatch(s) and re.search(r"\d", s) for s in (segs[0], segs[-1]))
    has_non_hex_seg = any(not HEX_HEXTET_RE.fullmatch(s) for s in segs)
    return has_numeric_hex_edge and has_non_hex_seg

def is_namespace_colon_text(base: str) -> bool:
    """
    V8 收紧版命名空间白名单：
    - 支持多级 '::'（std::vector, System::IO::File, std::chrono::steady_clock, ::std::string, HKEY_LOCAL_MACHINE::Software::Microsoft）
    - 严禁放行首段或末段为任意 1~4 位纯十六进制段的候选（明确拦截 abcd::xyz、cafe::xyz、fe80::unknown、a::std -> 交 MANUAL_REVIEW）
    """
    if "::" not in base or ":::" in base:
        return False
    if ":" in base.replace("::", ""):
        return False
    parts = [p for p in base.split("::") if p != ""]
    if len(parts) < 2:
        return False
    if not all(IDENT_SEG_RE.fullmatch(p) for p in parts):
        return False
    if not any(re.search(r"[G-Zg-z_]", p) for p in parts):
        return False
    # 关键收紧：首段或末段只要匹配任意 1~4 位纯十六进制（无论是否含数字），均不得静默豁免
    if HEX_HEXTET_RE.fullmatch(parts[0]) or HEX_HEXTET_RE.fullmatch(parts[-1]):
        return False
    return True
```

### 2.3 `M4-b-ref` 四类边界场景的确定性归属规则

1. **锚点存在但顺序颠倒（`end(A_j) > start(A_{j+1})`）**：视为无效窗口，严禁切片；标记该原始 IPv6 为 `UNATTRIBUTABLE_FRAGMENT_LOCATION`（生成 `MANUAL_REVIEW` 事件），同时第一层 `E/S` 结构检查已将其锁定为 `unmatched_sanitized_content_count`（`FAIL`）。
2. **单个有效非重叠窗口 `W_j` 内出现多个候选残片（`len(frags) >= 2`）**：窗口内全部残片均归属到 `o_j`，按各自 `(line, frag.span, "M4B_REF_MULTI_FRAGMENT")` 独立记录告警事件；该 `o_j` 计入 `unprocessed_count`（`FAIL`）。
3. **两个原始地址的窗口发生重叠（`max(start(W_j1), start(W_j2)) < min(end(W_j1), end(W_j2))`）**：重叠区间内的任何残片严禁归属给单一 `o_j`，统一标记为行级 `OVERLAPPING_WINDOW_AMBIGUOUS_FRAGMENT`（生成 `MANUAL_REVIEW` 事件；叠加占位符缺失则 `FAIL`）。
4. **同一残片同时匹配多个原始地址的特征段集合 $H(o_{j_1}) \cap H(o_{j_2})$**：
   - 若该残片严格落入某个唯一非重叠槽位窗口 `W_k` 内 → 按精确位置归属 `o_k`（位置优先于特征段交集）；
   - 若不在唯一非重叠窗口内 → 严禁猜测归属，标记 `MULTI_CANDIDATE_AMBIGUOUS_FRAGMENT`（`MANUAL_REVIEW`；有缺失则 `FAIL`）。

## 三、`V8-03`：`CtxSig`、分组头、八种场景与双向匹配的完整确定性算法

将章节头、保守分组头 H1/H2、归一化骨架、窗口构造与八种场景合并为单一确定性执行流程：

```python
CHAPTER_HEAD_RE = re.compile(r"^\[(\d{2})\]\s+")
SEP_LINE_RE = re.compile(r"^[-=─═*#]{3,}$")
H1_HEADER_RE = re.compile(r"^(?:[A-Za-z\u4e00-\u9fff][A-Za-z0-9_\-\u4e00-\u9fff ]{0,32}\s*#\d+\s*[:：]?$|\[[^\[\]]{1,48}\]\s*[:：]?$)")

def line_indent(line: str) -> int:
    exp = line.expandtabs(4)
    return len(exp) - len(exp.lstrip(" "))

def build_context_signatures(lines: list[str], is_raw: bool) -> list[tuple]:
    """
    严格在归一化骨架上同时为 raw 与 sanitized 两侧生成 CtxSig，保证两侧对 H1/H2 与上下文脱敏坍缩行为完全一致。
    返回 0-based 索引对应的 CtxSig 列表。
    """
    n = len(lines)
    skels = [non_ipv6_skeleton(ln, is_raw) for ln in lines]

    # 步骤 1：划分章节边界与 chapter_id#occ（不跨章节取上下文窗口）
    chap_counts: dict[str, int] = {}
    chap_ids: list[str] = []
    chap_bounds: list[tuple[int, int]] = []  # 每行所属章节区间 [chap_start, chap_end)
    cur_chap = "NO_CHAPTER#0"
    chap_starts = [0]
    for idx, sk in enumerate(skels):
        m = CHAPTER_HEAD_RE.match(sk)
        if m:
            cid = m.group(1)
            chap_counts[cid] = chap_counts.get(cid, 0) + 1
            cur_chap = f"{cid}#{chap_counts[cid]}"
            if idx > 0:
                chap_starts.append(idx)
        chap_ids.append(cur_chap)
    chap_starts.append(n)
    bound_map = {}
    for b_idx in range(len(chap_starts) - 1):
        cs, ce = chap_starts[b_idx], chap_starts[b_idx + 1]
        for k in range(cs, ce):
            bound_map[k] = (cs, ce)

    # 步骤 2：保守分组头 H1/H2 识别与 record_header#occ（章节切换时重置计数）
    rec_headers: list[str] = []
    header_counts: dict[str, int] = {}
    cur_header = "NO_RECORD_HEADER#0"
    for idx, sk in enumerate(skels):
        cs, ce = bound_map[idx]
        if idx == cs and CHAPTER_HEAD_RE.match(sk):
            header_counts = {}
            cur_header = "NO_RECORD_HEADER#0"
            rec_headers.append(cur_header)
            continue
        stripped = sk.strip()
        is_header = False
        if stripped and not SEP_LINE_RE.fullmatch(stripped):
            if H1_HEADER_RE.fullmatch(stripped):
                is_header = True
            elif "=" not in stripped and len(stripped) <= 64 and (stripped.endswith(":") or stripped.endswith("：")):
                # H2：向本章节内找下一非空行，要求缩进严格更深
                nxt_ind = None
                for k in range(idx + 1, ce):
                    if skels[k].strip():
                        nxt_ind = line_indent(skels[k])
                        break
                if nxt_ind is not None and nxt_ind > line_indent(sk):
                    is_header = True
        if is_header:
            header_counts[stripped] = header_counts.get(stripped, 0) + 1
            cur_header = f"{stripped}#{header_counts[stripped]}"
        rec_headers.append(cur_header)

    # 步骤 3：在本章节内构造 prev_nonblank_2 / next_nonblank_2（跳过空行与章节头，保留重复非空行）
    sigs = []
    for idx, sk in enumerate(skels):
        cs, ce = bound_map[idx]
        prev2 = []
        for k in range(idx - 1, cs - 1, -1):
            if skels[k].strip() and not CHAPTER_HEAD_RE.match(skels[k]):
                prev2.append(skels[k])
                if len(prev2) == 2:
                    break
        prev2.reverse()
        while len(prev2) < 2:
            prev2.insert(0, "")

        next2 = []
        for k in range(idx + 1, ce):
            if skels[k].strip() and not CHAPTER_HEAD_RE.match(skels[k]):
                next2.append(skels[k])
                if len(next2) == 2:
                    break
        while len(next2) < 2:
            next2.append("")

        sigs.append((chap_ids[idx], rec_headers[idx], tuple(prev2), tuple(next2), sk))
    return sigs
```

- **最终双向匹配调度算法（完整闭环 8 类场景）**：
  1. 计算 `raw_sigs = build_context_signatures(raw_lines, True)`、`san_sigs = build_context_signatures(san_lines, False)`、`line_aligned = (len(raw_lines) == len(san_lines))`、`skeleton_order_equal = line_aligned and all(raw_sigs[i][4] == san_sigs[i][4] for i in range(len(raw_lines)))`。
  2. 分别构建 `G_raw[sig]`（含有效 IPv6 或原有 `<REDACTED_IPV6>` 的原始行索引列表）与 `G_san[sig]`（含 `<REDACTED_IPV6>` 或残留有效 IPv6 的脱敏行索引列表）。
  3. 对 `sig in sorted_unique(G_raw.keys() | G_san.keys())`，令 `n_raw = len(G_raw[sig])`、`n_san = len(G_san[sig])`：
     - **场景 1（`n_raw == 1 and n_san == 1`）**：配对 `(r_i, s_i)` 执行行内两层检查与 DP；若 `r_i != s_i` 或 `not skeleton_order_equal`，标记 `line_structure_drifted = True`（`line_and_chapter_integrity = FAIL`）。
     - **场景 2（`n_raw > 0 and n_san == 0`）**：`G_raw[sig]` 全部原始 IPv6 计入 `unprocessed_count`（`FAIL`）。
     - **场景 3（`n_raw == 0 and n_san > 0`）**：`G_san[sig]` 残留有效 IPv6 计入 `residual_count`、占位符计入 `extra_placeholder_count`、纯文本差异计入 `unmatched_sanitized_content_count`（`FAIL`）。
     - **场景 4（`n_raw > n_san > 0`）**：确定缺失 `n_raw - n_san` 行的最小原始 IPv6 覆盖计入 `unprocessed_count`（`FAIL`），其余原始 IPv6 计入 `unprovable_count`，脱敏占位符计入 `unattributed_placeholder_count`。
     - **场景 5（`0 < n_raw < n_san`）**：原始 IPv6 计入 `unprovable_count`；若脱敏总占位符超出原始组 `N_max` 总和，超额计入 `extra_placeholder_count`（`FAIL`），余量计入 `unattributed_placeholder_count`；叠加行数不等判 `FAIL`。
     - **场景 6（`n_raw == n_san >= 2`，含场景 8 上下文脱敏坍缩）**：**即使总行数相等，绝不盲目按行号逐行配对！**仅当同时满足 `skeleton_order_equal == True`、`G_raw[sig] == G_san[sig]` 且组内全部行的原始规范 IPv6 序列与偏移完全一致（互换等价）时，才按原行号逐一送入行内验证；否则整组原始 IPv6 计入 `unprovable_count`、脱敏占位符计入 `unattributed_placeholder_count`，判 `CROSS_LINE_AMBIGUOUS_CORRESPONDENCE`（`NOT VERIFIED`，阻断 `PASS`）。
     - **场景 7（相同 IPv6 序列但其他字段不同被互换）**：因 `non_ipv6_skeleton(i)` 为 `CtxSig` 第 5 分量，互换直接导致 `skeleton_order_equal == False` 及签名/行号错位，立即阻断 `PASS`（`FAIL`）。

## 四、`V8-04`：阶段 A 三套来源追踪结构的完整同步更新算法与一致性校验

### 4.1 精确数据结构与状态偏序格

- **`Seg` 数据结构**：
  `Seg(seg_id: int, cur_start: int, cur_end: int, orig_spans: tuple[tuple[int, int], ...], is_contiguous: bool, status: str, rules: frozenset[int])`
  其中 `status ∈ {"CLEAN", "MUTATED", "PARTIALLY_REWRITTEN", "INSERTED"}`；显式提供属性 `orig_start` / `orig_end`：**仅当 `status == "CLEAN"`（此时恒有 `len(orig_spans) == 1`）时定义 `orig_start = orig_spans[0][0]`、`orig_end = orig_spans[0][1]`**。
- **`DelEvent` 数据结构**：
  `DelEvent(rule_id: int, dst_ver: int, a_prime: int, orig_spans: tuple[tuple[int, int], ...], is_contiguous: bool)`，其中 **`a_prime` 严格定义为该编辑事件在目标版本 `T_r` 中的起始偏移坐标**（即 `a + running_delta`，`running_delta` 为同一规则内先前所有非重叠编辑的累计长度差之和）。
- **`orig_status[0 .. len(raw_line) - 1]` 原始字符状态数组与单调优先级格**：
  每个原始字符 `k` 记录 `{"state": str, "seg_id": int | None, "del_indices": list[int]}`，状态严格遵循不可降级偏序：
  $$\text{PARTIAL\_OR\_AMBIGUOUS} \; (3) \;>\; \text{DELETED} \; (2) \;>\; \text{MUTATED} \; (1) \;>\; \text{CLEAN} \; (0)$$

### 4.2 完整可执行单步同步更新算法与不变量校验

```python
STATE_RANK = {"CLEAN": 0, "MUTATED": 1, "DELETED": 2, "PARTIAL_OR_AMBIGUOUS": 3}

def escalate_orig_state(orig_status: list[dict], spans: tuple[tuple[int, int], ...], new_state: str, seg_id: int | None = None, del_idx: int | None = None) -> None:
    for o_s, o_e in spans:
        for k in range(o_s, o_e):
            if STATE_RANK[new_state] >= STATE_RANK[orig_status[k]["state"]]:
                orig_status[k]["state"] = new_state
            if seg_id is not None and orig_status[k]["state"] in ("CLEAN", "MUTATED"):
                orig_status[k]["seg_id"] = seg_id
            elif new_state in ("DELETED", "PARTIAL_OR_AMBIGUOUS"):
                orig_status[k]["seg_id"] = None
            if del_idx is not None:
                orig_status[k]["del_indices"].append(del_idx)

def merge_adjacent_spans(spans: list[tuple[int, int]]) -> tuple[tuple[tuple[int, int], ...], bool]:
    if not spans:
        return (), True
    ordered = sorted(spans)
    merged = [ordered[0]]
    for s, e in ordered[1:]:
        ps, pe = merged[-1]
        if s == pe:
            merged[-1] = (ps, e)
        else:
            merged.append((s, e))
    return tuple(merged), (len(merged) == 1)

def apply_phase_a_rule_edits(segs, deleted_events, orig_status, next_seg_id, rule_id, dst_ver, edits, T_r_len):
    """
    edits: 规则 rule_id 在 T_{r-1} 上产生的有序互不重叠编辑列表 [(a, b, w), ...]，满足 a_0 <= b_0 <= a_1 <= ...
    逐条应用并同步更新全部后续分段的 cur_start / cur_end，维持三套结构严格一致。
    """
    running_delta = 0
    for a_prev, b_prev, w in edits:
        a = a_prev + running_delta  # 映射到当前工作坐标（即目标版本起点 a_prime）
        b = b_prev + running_delta
        a_prime = a
        delta = w - (b - a)

        new_segs = []
        covered_orig_spans: list[tuple[int, int]] = []
        covered_rules: set[int] = {rule_id}
        had_partial_mutated = False

        for seg in segs:
            # 1. 完全位于编辑区间左侧：坐标不变
            if seg.cur_end < a or (seg.cur_end == a and a < b):
                new_segs.append(seg)
                continue
            # 2. 完全位于编辑区间右侧：同步平移 cur_start / cur_end (+ delta)
            if seg.cur_start > b or (seg.cur_start == b and a < b):
                seg.cur_start += delta
                seg.cur_end += delta
                new_segs.append(seg)
                continue

            # 3. 纯插入 (a == b, w > 0) 命中 seg 内部或边界
            if a == b:
                if seg.cur_start < a < seg.cur_end:
                    if seg.status == "CLEAN":
                        cut_orig = seg.orig_start + (a - seg.cur_start)
                        left = Seg(next_seg_id, seg.cur_start, a, ((seg.orig_start, cut_orig),), True, "CLEAN", seg.rules); next_seg_id += 1
                        right = Seg(next_seg_id, a + w, seg.cur_end + w, ((cut_orig, seg.orig_end),), True, "CLEAN", seg.rules); next_seg_id += 1
                        escalate_orig_state(orig_status, left.orig_spans, "CLEAN", seg_id=left.seg_id)
                        escalate_orig_state(orig_status, right.orig_spans, "CLEAN", seg_id=right.seg_id)
                    else:
                        # 插入撕裂 MUTATED/PARTIALLY_REWRITTEN 段 -> 两侧降级并标记原始字符 PARTIAL_OR_AMBIGUOUS
                        left = Seg(next_seg_id, seg.cur_start, a, seg.orig_spans, False, "PARTIALLY_REWRITTEN", seg.rules | {rule_id}); next_seg_id += 1
                        right = Seg(next_seg_id, a + w, seg.cur_end + w, seg.orig_spans, False, "PARTIALLY_REWRITTEN", seg.rules | {rule_id}); next_seg_id += 1
                        escalate_orig_state(orig_status, seg.orig_spans, "PARTIAL_OR_AMBIGUOUS")
                    ins = Seg(next_seg_id, a_prime, a_prime + w, (), True, "INSERTED", frozenset({rule_id})); next_seg_id += 1
                    new_segs.extend([left, ins, right])
                elif seg.cur_start == a:
                    ins = Seg(next_seg_id, a_prime, a_prime + w, (), True, "INSERTED", frozenset({rule_id})); next_seg_id += 1
                    seg.cur_start += w; seg.cur_end += w
                    new_segs.extend([ins, seg])
                else:  # seg.cur_end == a
                    new_segs.append(seg)
                continue

            # 4. 替换/删除 (a < b) 与 seg 相交
            covered_rules |= set(seg.rules)
            if seg.status == "CLEAN":
                if seg.cur_start < a:
                    o_cut = seg.orig_start + (a - seg.cur_start)
                    left = Seg(next_seg_id, seg.cur_start, a, ((seg.orig_start, o_cut),), True, "CLEAN", seg.rules); next_seg_id += 1
                    escalate_orig_state(orig_status, left.orig_spans, "CLEAN", seg_id=left.seg_id)
                    new_segs.append(left)
                ov_s = seg.orig_start + (max(seg.cur_start, a) - seg.cur_start)
                ov_e = seg.orig_start + (min(seg.cur_end, b) - seg.cur_start)
                covered_orig_spans.append((ov_s, ov_e))
                if b < seg.cur_end:
                    o_cut = seg.orig_start + (b - seg.cur_start)
                    right = Seg(next_seg_id, b + delta, seg.cur_end + delta, ((o_cut, seg.orig_end),), True, "CLEAN", seg.rules); next_seg_id += 1
                    escalate_orig_state(orig_status, right.orig_spans, "CLEAN", seg_id=right.seg_id)
                    new_segs.append(right)
            else:
                fully_covered = (a <= seg.cur_start and seg.cur_end <= b)
                covered_orig_spans.extend(seg.orig_spans)
                if not fully_covered:
                    # 部分覆盖已有非 CLEAN 段 -> 严禁按比例拆分 orig_spans，残段与原始字符全部降级
                    had_partial_mutated = True
                    escalate_orig_state(orig_status, seg.orig_spans, "PARTIAL_OR_AMBIGUOUS")
                    if seg.cur_start < a:
                        new_segs.append(Seg(next_seg_id, seg.cur_start, a, seg.orig_spans, False, "PARTIALLY_REWRITTEN", seg.rules | {rule_id})); next_seg_id += 1
                    if b < seg.cur_end:
                        new_segs.append(Seg(next_seg_id, b + delta, seg.cur_end + delta, seg.orig_spans, False, "PARTIALLY_REWRITTEN", seg.rules | {rule_id})); next_seg_id += 1

        # 5. 在 [a_prime, a_prime + w) 写入新段或追加独立删除事件
        if a < b:
            merged_spans, is_contig = merge_adjacent_spans(covered_orig_spans)
            if w == 0:
                del_idx = len(deleted_events)
                deleted_events.append(DelEvent(rule_id, dst_ver, a_prime, merged_spans, is_contig))
                target_state = "PARTIAL_OR_AMBIGUOUS" if (had_partial_mutated or not is_contig) else "DELETED"
                escalate_orig_state(orig_status, merged_spans, target_state, del_idx=del_idx)
            else:
                seg_status = "PARTIALLY_REWRITTEN" if (had_partial_mutated or not is_contig) else "MUTATED"
                rep_seg = Seg(next_seg_id, a_prime, a_prime + w, merged_spans, is_contig, seg_status, frozenset(covered_rules)); next_seg_id += 1
                target_state = "PARTIAL_OR_AMBIGUOUS" if seg_status == "PARTIALLY_REWRITTEN" else "MUTATED"
                escalate_orig_state(orig_status, merged_spans, target_state, seg_id=rep_seg.seg_id)
                new_segs.append(rep_seg)
                new_segs.sort(key=lambda x: x.cur_start)
        elif a == b and w > 0 and (not segs or a == segs[-1].cur_end):
            new_segs.append(Seg(next_seg_id, a_prime, a_prime + w, (), True, "INSERTED", frozenset({rule_id}))); next_seg_id += 1

        segs = new_segs
        running_delta += delta

    # 6. 每条规则结束强制校验三套结构一致性不变量
    assert_phase_a_invariants(segs, deleted_events, orig_status, T_r_len)
    return segs, next_seg_id
```

- **不变量校验 `assert_phase_a_invariants(segs, deleted_events, orig_status, T_r_len)`**：
  1. `segs` 严格覆盖 `[0, T_r_len)` 且无间隙、无重叠；
  2. 每个 `CLEAN` 段满足 `len(orig_spans) == 1`、`cur_end - cur_start == orig_end - orig_start`，且其全部原始字符 `orig_status[k]` 均指向 `("CLEAN", seg.seg_id)`；
  3. 每个 `orig_status[k]` 为 `DELETED` 时 `len(del_indices) >= 1`；
  4. 任一不变量失败立即降级为 `PHASE_A_MAPPING_UNPROVABLE`（`NOT VERIFIED`，阻断 `PASS`）。

## 五、`V8-05`：完整计数注册表、告警事件唯一 ID、去重与全局汇总算法

### 5.1 统一告警事件模型、唯一 ID 与子检测器去重合并

所有检查项统一输出结构化 `AlertEvent`（严禁包含原始 IPv6、盐值、未脱敏上下文或内部哨兵）：

```python
def make_alert_event(check_name: str, severity: str, line_no: int, span: tuple[int, int], reason_code: str, detector: str) -> dict:
    # 唯一去重键：同一检查项、同一级别、同一位置、同一原因只计 1 次
    dedup_key = (check_name, severity, line_no, span[0], span[1], reason_code)
    event_id = hashlib.sha256(
        f"{check_name}|{severity}|{line_no}|{span[0]}|{span[1]}|{reason_code}".encode("utf-8")
    ).hexdigest()[:16]  # 确定性 16 位小写十六进制告警唯一 ID
    return {
        "event_id": event_id,
        "dedup_key": dedup_key,
        "check_name": check_name,
        "severity": severity,  # "FAIL" | "MANUAL_REVIEW" | "NOT_VERIFIED"
        "line": line_no,
        "span": [span[0], span[1]],
        "reason_code": reason_code,
        "detectors": [detector],
    }
```

- **子检测器重复命中合并规则**：以 `dedup_key` 为键维护字典 `events_by_key`；若同一位置被多个子检测器（如主检测器 + 独立扫描器）报同一 `reason_code`，合并为 **1 条**事件并将新 `detector` 并入 `detectors`（按字典序排序）；若报不同 `reason_code`，各自保留独立 `event_id`。
- **`FAIL` 项伴随人工复核事件的统计规则**：每个检查项独立维护 `fail_events` 与 `manual_events` 两张去重表：
  - 若 `len(fail_events) > 0`：`verdict = "FAIL"`，`hit_count = len(fail_events)`，同时保留 `manual_review_event_count = len(manual_events)`（不丢弃复核证据，且不降低 `FAIL` 优先级）；
  - 否则若 `len(manual_events) > 0`：`verdict = "MANUAL_REVIEW"`，`hit_count = len(manual_events)`；
  - 否则若存在未验证原因：`verdict = "NOT VERIFIED"`，`hit_count = 0`；
  - 否则：`verdict = "PASS"`，`hit_count = 0`。
- **顶层统计与 IPv6 子项的精确汇总关系**：
  - `ipv6_detection.manual_review_count = len(checks["residual_ipv6_addresses"].manual_events)`
  - 顶层 `manual_review_total_count = sum(len(c.manual_events) for c in checks.values())`（覆盖全部检查项的去重人工复核事件，无论该项是否同时包含 `FAIL`；无 `FAIL` 时与 R6 兼容口径完全一致）。

### 5.2 完整计数注册表（补齐 `sanitized_total_placeholder_count`）

| 规范字段名（JSON 路径） | 统计对象 | 单位 | 采集位置与去重方式 | 互斥/恒等关系 | 触发条件 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `ipv6_detection.raw_found_count` | 原始报告全部有效 IPv6 | 出现位置 | `raw_bytes` 主检+独立扫描并集，按 `(line, span)` 去重 | `= redacted + residual_from_raw + unprocessed + consumed_by_outer + unprovable` | 原始分母 |
| `ipv6_detection.redacted_count` | 已逐位置证明 1-to-1 脱敏的原始 IPv6 | 出现位置 | DP `M == 1` 逐位置核销 | 原始 5 桶之一，与脱敏 4 桶中 `redacted_count` 严格等值 | 正常 |
| `ipv6_detection.residual_from_raw_count` | 原始 IPv6 在脱敏产物中仍以有效 IPv6 残留 | 出现位置 | 独立扫描与原始位关联 | 原始 5 桶之一，是 `residual_count` 子集 | `> 0` → **`FAIL`** |
| `ipv6_detection.unprocessed_count` | 原始 IPv6 未脱敏且非有效残留（含缺失/截断/篡改/删除/预期位未命中） | 出现位置 | 第一层鸽巢 + 第二层逐位未命中 + 阶段 A 删除 | 原始 5 桶之一（严禁混入普通文本追加） | `> 0` → **`FAIL`** |
| `ipv6_detection.consumed_by_outer_count` | 原始 IPv6 在阶段 A 被连续单段外层规则完整吞并 | 出现位置 | 阶段 A `Segs[9]` 100% 单段 `MUTATED` 覆盖 | 原始 5 桶之一；同步记 1 条 IPv6 `manual_events` | `> 0` → **`MANUAL_REVIEW`** |
| `ipv6_detection.unprovable_count` | 原始 IPv6 因歧义/跨行冲突/DP 超限/阶段 A 不可投影无法证明 | 出现位置 | DP / 跨行 / 阶段 A | 原始 5 桶之一 | `> 0` → **`NOT VERIFIED`** |
| `ipv6_detection.sanitized_total_placeholder_count` | 脱敏产物中全部 `\[<REDACTED_IPV6>\]` 或 `<REDACTED_IPV6>` 出现位置 | 占位符位置 | 直接对 `san_bytes` 逐行 `tokenize_ipv6_placeholders()` 统计 | `= pre_existing + redacted + extra + unattributed` | 脱敏占位符总分母 |
| `ipv6_detection.pre_existing_placeholder_count` | 脱敏产物中逐位置匹配原始已有 `<REDACTED_IPV6>` 的占位符 | 占位符位置 | DP `M == 1` 逐位置核销 | 脱敏占位符 4 桶之一 | 正常 |
| `ipv6_detection.extra_placeholder_count` | 脱敏产物中已证实无原始来源的多余占位符 | 占位符位置 | 分支 B 逐位未归属 / 分支 C 第一层鸽巢下界 | 脱敏占位符 4 桶之一，与 `unattributed` 严格互斥 | `> 0` → **`FAIL`** |
| `ipv6_detection.unattributed_placeholder_count` | 脱敏产物中无法证明归属的占位符 | 占位符位置 | 分支 A / 分支 C 余量 `n_san - extra` | 脱敏占位符 4 桶之一，与 `extra` 严格互斥 | `> 0` → **`NOT VERIFIED`** |
| `ipv6_detection.unmatched_sanitized_content_count` | `S` 与 `E` 发生非 IPv6 结构偏离的行（含原有占位符缺失） | 行（每行最多 1） | 第一层 `compare_expected_and_sanitized_line()`，按 `line_no` 去重 | 独立结构维度，不计入原始 5 桶 | `> 0` → **`FAIL`** |
| `ipv6_detection.residual_count` | 脱敏产物全部有效 IPv6（含原始残留 + 新引入 + 主正则漏检） | 出现位置 | `san_bytes` 独立扫描，按 `(line, span)` 去重 | 独立残留维度（R6 兼容） | `> 0` → **`FAIL`** |
| `ipv6_detection.manual_review_count` | IPv6 单项去重人工复核事件数 | 告警事件 | `len(checks["residual_ipv6_addresses"].manual_events)` | 计入顶层 `manual_review_total_count` | `> 0` → IPv6 至少 **`MANUAL_REVIEW`** |
| 顶层 `manual_review_total_count` | 全局所有检查项去重人工复核事件总数 | 告警事件 | `sum(len(c.manual_events) for c in checks.values())` | 全局复核汇总，不覆盖更高优先级 `FAIL` | `> 0`（无 `FAIL`）→ **`MANUAL_REVIEW`** |

### 5.3 已通过不变项（`R7-V5-06` HMAC）与最终 `PASS` 合取门禁

- **HMAC 规范不变**：`address_group_id = hmac.new(run_salt, canonical_ipv6.encode("utf-8"), hashlib.sha256).digest()[:12].hex()`（固定 24 位小写十六进制 / 96 bit，仅单次运行内部关联，全渠道零泄露）。
- **最终 `PASS` 合取门禁与优先级表**：沿用 V7 第 7.2 / 7.3 节全部 8 项合取条件（$C_1 \land \dots \land C_8$）与严格偏序 `FAIL > MANUAL_REVIEW > NOT VERIFIED > PASS`，且 $C_6$ 显式验证 `sanitized_total_placeholder_count == pre_existing_placeholder_count + redacted_count + extra_placeholder_count + unattributed_placeholder_count`，$C_8$ 显式验证 `ipv6_detection.manual_review_count == 0` 且 `manual_review_total_count == 0`。
