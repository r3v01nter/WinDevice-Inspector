# `TASK-0003-AUDIT-R7` 技术设计方案 V7（算法闭环修订版）

- **仓库**：`r3v01nter/WinDevice-Inspector`
- **基线分支**：`delivery/TASK-0003-StageE-Expanded`
- **代码/脚本基线**：`3d68eac6b0e9527db2463fcf11ccdbfa5b37c01b`（V6 文档提交：`c739de20de66f9a7e5082b5c7e5c43387c60add6`，本版继续保留 V6 原文件不覆盖）
- **检测器目标版本**：`R7-ipaddress-positional-v7`
- **已通过不变项**：`R7-V5-06`（HMAC-SHA256 前 12 字节 / 24 位小写十六进制表达式及全渠道零泄露约束）已通过审核，本版原样保留。
- **阶段边界声明**：本文件为纯技术设计方案 V7。未修改任何源代码、测试文件或现有脚本，未启动本机执行或 Antigravity 实机验证，未触碰 `main` 分支，未进入 Stage F。等待 ChatGPT 独立审核明确批准后方可进入编码阶段。

## 一、`V7-01`：`E/S` 确定性结构比较、占位符折叠与两层核销不重计闭环

### 1.1 `E` 与 `S` 的确定性分词与比较算法

对每对已关联的预期脱敏行 `E`（由阶段 B 构造，含已知块序列 `A_0, P_0, A_1, P_1, ..., P_{K-1}, A_K`）与实际脱敏行 `S`：

```python
IPV6_PH_TOKEN_RE = re.compile(r"\[<REDACTED_IPV6>\]|<REDACTED_IPV6>")

def tokenize_ipv6_placeholders(line: str) -> list[dict]:
    """将整行确定性拆分为交替的 TEXT 与 PH 记号，完整保留每个占位符的数量、顺序、形态与起止坐标。"""
    tokens = []
    pos = 0
    for m in IPV6_PH_TOKEN_RE.finditer(line):
        tokens.append({"kind": "TEXT", "start": pos, "end": m.start(), "text": line[pos:m.start()]})
        tokens.append({"kind": "PH", "start": m.start(), "end": m.end(), "text": m.group(0)})
        pos = m.end()
    tokens.append({"kind": "TEXT", "start": pos, "end": len(line), "text": line[pos:]})
    return tokens
```

- **区分原始已存在占位符与本轮新增占位符**：构造 `E` 时，所有来自锚点段 `A_i` 内部的 `<REDACTED_IPV6>` 标记 `origin = "PRE_EXISTING"`（数量记为 `n_pre_raw`）；所有由阶段 B 哨兵替换回来的 `P_j` 标记 `origin = "NEW_IPV6"`（数量记为 `K_surv`）。因此 `E` 中占位符总数固定为 `N_max = n_pre_raw + K_surv`。
- **确定性折叠与结构失配判定（按行计数：`unmatched_sanitized_content_count` 单位为“行”，单行最多计 1 次）**：

```python
def compare_expected_and_sanitized_line(E: str, S: str, n_pre_raw: int, K_surv: int, has_residual_v6: bool) -> dict:
    """第一层：不依赖 DP 是否成功的确定性数量与结构检查。"""
    if S == E:
        return {
            "exact_equal": True,
            "structural_mismatch": False,
            "layer1_extra_ph": 0,
            "layer1_missing_v6": 0,
            "mismatch_reasons": [],
        }

    e_toks = tokenize_ipv6_placeholders(E)
    s_toks = tokenize_ipv6_placeholders(S)
    e_phs = [t for t in e_toks if t["kind"] == "PH"]
    s_phs = [t for t in s_toks if t["kind"] == "PH"]
    e_texts = [t["text"] for t in e_toks if t["kind"] == "TEXT"]
    s_texts = [t["text"] for t in s_toks if t["kind"] == "TEXT"]

    N_max = n_pre_raw + K_surv
    n_san = len(s_phs)
    reasons = []

    # 1. 鸽巢法独立数量下界（不依赖 DP）
    layer1_extra_ph = max(0, n_san - N_max)
    layer1_missing_v6 = 0
    if not has_residual_v6 and n_san < N_max:
        layer1_missing_v6 = max(0, K_surv - max(0, n_san - n_pre_raw))

    # 2. 确定性非占位符结构比较
    #    - 若占位符数量相等，任何文本段不同或方括号形态不同（[<REDACTED_IPV6>] vs <REDACTED_IPV6>）均为结构失配
    #    - 若占位符数量不等，将所有占位符折叠为空串后比较纯非占位符文本拼接串，检测是否同时增/删/改普通文本或字段
    structural_mismatch = False
    if n_san == N_max:
        if s_texts != e_texts:
            structural_mismatch = True
            reasons.append("NON_IPV6_TEXT_DIFF_SAME_PH_COUNT")
        elif [t["text"] for t in s_phs] != [t["text"] for t in e_phs]:
            structural_mismatch = True
            reasons.append("PLACEHOLDER_BRACKET_FORM_DIFF")
    else:
        e_nonph_concat = "".join(e_texts)
        s_nonph_concat = "".join(s_texts)
        if s_nonph_concat != e_nonph_concat:
            structural_mismatch = True
            reasons.append("NON_IPV6_TEXT_DIFF_WITH_PH_DELTA")
        elif n_san < N_max and layer1_missing_v6 == 0:
            # 原始已存在占位符被删除但非占位符文本未变
            structural_mismatch = True
            reasons.append("PRE_EXISTING_PLACEHOLDER_DELETED")

    return {
        "exact_equal": False,
        "structural_mismatch": structural_mismatch,
        "layer1_extra_ph": layer1_extra_ph,
        "layer1_missing_v6": layer1_missing_v6,
        "mismatch_reasons": reasons,
    }
```

### 1.2 两层占位符分类顺序与零重计证明

对实际脱敏行中全部 `n_san = len(s_phs)` 个占位符，严格按以下互斥分支一次性分配四桶计数，确保**同一占位符绝不可能同时计入 `extra_placeholder_count` 与 `unattributed_placeholder_count`**：

1. **分支 A（无 `--raw-reference`）**：`pre_existing = 0`，`redacted = 0`，`extra = 0`，`unattributed = n_san`。
2. **分支 B（DP 返回 `M == 1` 且通过弱锚点门禁）**：
   - 依据唯一回溯坐标，精确标记 `redacted = K_surv` 个、`pre_existing = n_pre_raw` 个；
   - 其余所有未落入回溯位置的占位符标记为 `extra = n_san - (K_surv + n_pre_raw)`（若存在原位错配且总数 `<= N_max`，则仅将精确命中的归入 `redacted`/`pre_existing`，剩余归入 `extra`）；
   - `unattributed = 0`。
3. **分支 C（DP 返回 `M != 1`、弱锚点门禁未通过或 DP 超限）**：
   - `pre_existing = 0`，`redacted = 0`；
   - `extra = layer1_extra_ph = max(0, n_san - N_max)`（第一层鸽巢法证实的无来源下界，直接锁定 `FAIL`）；
   - `unattributed = n_san - extra`（严格等于 `min(n_san, N_max)`）。

**恒等式与无法放行 `PASS` 证明**：
- 三条分支均严格满足 `pre_existing + redacted + extra + unattributed == n_san`，零重叠、零漏计。
- 若 `S != E`，则 `n_san == N_max` 时必满足 `structural_mismatch == True`（`unmatched_sanitized_content_count >= 1` → `FAIL`）；`n_san > N_max` 时必满足 `layer1_extra_ph >= 1`（`extra_placeholder_count >= 1` → `FAIL`）；`n_san < N_max` 时必满足 `has_residual_v6`（`FAIL`）、`layer1_missing_v6 >= 1`（`unprocessed_count >= 1` → `FAIL`）或 `structural_mismatch == True`（`FAIL`）。因此**任意 `S != E` 差异在数学上均不可能放行 `PASS`**。

## 二、`V7-02`：独立候选扫描器完整提取主流程（含精确偏移映射）

将 V6 全部辅助规则整合为单一、完整、保留 0-based Unicode 码点 `(start, end)` 坐标的独立扫描主流程：

```python
ZONE_ID_RE = re.compile(r"^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$")
MAC_RE = re.compile(r"^(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}$")
TIME_ONLY_RE = re.compile(r"^\d{1,2}:\d{2}:\d{2}(?:\.\d{1,9})?$")
ATOMIC_PLACEHOLDER_RE = re.compile(r"<REDACTED_[A-Z0-9_]+>")
SAFE_COARSE_SPLIT_RE = re.compile(r"[\s|;,\"'(){}=：。，；（）【】《》“”‘’]+")
HEX_HEXTET_RE = re.compile(r"^[0-9A-Fa-f]{1,4}$")
NON_HEX_LABEL_PREFIX_RE = re.compile(r"^([A-Za-z_][A-Za-z0-9_-]*):(.*)$")
BRACKET_PORT_RE = re.compile(r"^\[([^\]]+)\](?::(\d{1,5}))?$")
CIDR_RE = re.compile(r"^([^/]+)/(\d{1,3})$")

def split_preserving_atomic_placeholders_with_spans(line: str) -> list[tuple[str, int, int]]:
    """按安全非冒号分隔符粗切分，保护 <REDACTED_...> 整体不拆散，并精确保留原行 (start, end)。"""
    protected = [(m.start(), m.end()) for m in ATOMIC_PLACEHOLDER_RE.finditer(line)]
    out, i, n, p_idx = [], 0, len(line), 0
    tok_start = None
    while i < n:
        if p_idx < len(protected) and i == protected[p_idx][0]:
            if tok_start is None:
                tok_start = i
            i, p_idx = protected[p_idx][1], p_idx + 1
            continue
        m_sep = SAFE_COARSE_SPLIT_RE.match(line, i)
        if m_sep:
            if tok_start is not None:
                out.append((line[tok_start:i], tok_start, i))
                tok_start = None
            i = m_sep.end()
        else:
            if tok_start is None:
                tok_start = i
            i += 1
    if tok_start is not None:
        out.append((line[tok_start:n], tok_start, n))
    return out

def independent_ipv6_candidate_scan(line: str) -> list[dict]:
    """
    独立候选扫描器完整主流程。
    返回列表元素结构：
    {
      "kind": "VALID_IPV6" | "MALFORMED_IPV6" | "SUSPICIOUS_COLON_FRAGMENT",
      "reason": str,
      "span": (int, int),       # 原行含可选方括号的 0-based 半开区间 [start, end)
      "core_span": (int, int),  # 剥离方括号与端口后的纯地址+zone 区间
      "canonical": str | None,  # VALID_IPV6 时为 str(ipaddress.IPv6Address(base))
      "zone": str | None,
      "subtype": str | None,
    }
    """
    # 步骤 1：安全粗切分（处理空白、=、中文标点等，保留 : / \ [ ] % 与 <REDACTED_...>）
    coarse = split_preserving_atomic_placeholders_with_spans(line)

    # 步骤 2：CIDR (/0../128) 与路径 (\ 或 /) 拆解并保留原行偏移
    candidates: list[tuple[str, int, int]] = []
    for tok, s, e in coarse:
        m_cidr = CIDR_RE.fullmatch(tok)
        if m_cidr and "\\" not in tok and 0 <= int(m_cidr.group(2)) <= 128:
            addr_part = m_cidr.group(1)
            if addr_part.count(":") >= 2:
                candidates.append((addr_part, s, s + len(addr_part)))
            continue
        if "\\" in tok or "/" in tok:
            for m_seg in re.finditer(r"[^\\/]+", tok):
                seg = m_seg.group(0)
                if seg.count(":") >= 2:
                    candidates.append((seg, s + m_seg.start(), s + m_seg.end()))
            continue
        if tok.count(":") >= 2:
            candidates.append((tok, s, e))

    hits = []
    for raw_tok, s, e in candidates:
        # 步骤 3：剥离尾部句读标点（保留内部点号、末尾 '::' 与 ']'）
        tok = strip_trailing_sentence_punct(raw_tok)
        e -= (len(raw_tok) - len(tok))
        if not tok:
            continue

        # 步骤 4：剥离无空格非十六进制键值标签前缀（如 IPv6:fe80::1、Host:[fe80::1]:443）
        m_lbl = NON_HEX_LABEL_PREFIX_RE.fullmatch(tok)
        if m_lbl and (m_lbl.group(2).startswith("[") or not HEX_HEXTET_RE.fullmatch(m_lbl.group(1))):
            shift = len(m_lbl.group(1)) + 1
            s += shift
            tok = m_lbl.group(2)

        # 步骤 5：包裹方括号 [addr] 与 [addr]:port 规范化并保留偏移
        m_bp = BRACKET_PORT_RE.fullmatch(tok)
        if m_bp:
            port_s = m_bp.group(2)
            if port_s is None or 0 <= int(port_s) <= 65535:
                inner = m_bp.group(1)
                core_span = (s + 1, s + 1 + len(inner))
                full_span = (s, s + 1 + len(inner) + 1)  # 仅覆盖 [addr]，不含 :port
            else:
                # 越界端口（如 [fe80::1]:99999）仍提取内部地址仲裁
                inner = m_bp.group(1)
                core_span = (s + 1, s + 1 + len(inner))
                full_span = (s, s + 1 + len(inner) + 1)
        else:
            inner = tok
            core_span = (s, e)
            full_span = (s, e)

        # 步骤 6：Zone 拆分
        base, zone, has_pct, multi_pct = split_zone(inner)

        # 步骤 7：纯 MAC 与纯时间戳排除（仅在无 '%' 且无 '::' 时）
        if not has_pct and (MAC_RE.fullmatch(base) or ("::" not in base and TIME_ONLY_RE.fullmatch(base))):
            continue

        # 步骤 8：标准库权威仲裁（优先于命名空间负例排除）
        try:
            addr = ipaddress.IPv6Address(base)
            if not has_pct or (not multi_pct and zone and ZONE_ID_RE.fullmatch(zone)):
                hits.append({
                    "kind": "VALID_IPV6",
                    "reason": "STDLIB_VALID_IPV6",
                    "span": full_span,
                    "core_span": core_span,
                    "canonical": str(addr),
                    "zone": zone,
                    "subtype": classify_ipv6_subtype(addr, zone),
                })
            else:
                hits.append({
                    "kind": "MALFORMED_IPV6",
                    "reason": "MULTI_PERCENT_ZONE" if multi_pct else "INVALID_ZONE_ID",
                    "span": full_span,
                    "core_span": core_span,
                    "canonical": None,
                    "zone": None,
                    "subtype": None,
                })
            continue
        except ValueError:
            pass

        # 步骤 9：解析失败后的残片与畸形分流（M4-a -> M1~M3 -> M4-b-standalone -> 命名空间白名单 -> 可疑兜底）
        if matches_m4_placeholder_fragment(inner):
            hits.append({"kind": "MALFORMED_IPV6", "reason": "M4A_PLACEHOLDER_FRAGMENT", "span": full_span, "core_span": core_span, "canonical": None, "zone": None, "subtype": None})
        elif matches_m1_m2_m3_malformed(base, zone, has_pct, multi_pct):
            hits.append({"kind": "MALFORMED_IPV6", "reason": "M1_M3_MALFORMED_IPV6", "span": full_span, "core_span": core_span, "canonical": None, "zone": None, "subtype": None})
        elif matches_m4b_standalone(inner):
            hits.append({"kind": "MALFORMED_IPV6", "reason": "M4B_STANDALONE_FRAGMENT", "span": full_span, "core_span": core_span, "canonical": None, "zone": None, "subtype": None})
        elif is_namespace_colon_text(base):
            continue
        else:
            hits.append({"kind": "SUSPICIOUS_COLON_FRAGMENT", "reason": "UNCLASSIFIED_MULTI_COLON", "span": full_span, "core_span": core_span, "canonical": None, "zone": None, "subtype": None})
    return hits
```

## 三、`V7-03`：修正 `M4-b-ref` 坐标映射与命名空间多 `::` 白名单

### 3.1 `M4-b-ref` 严格坐标映射约束（废除原始偏移直切脱敏行）

1. **唯一允许精确窗口关联的条件**：对原始行中未被完整脱敏且未被外层完整吞并的第 $j$ 个 IPv6 $o_j$，**仅当**其左右预期锚点 $A_j$ 与 $A_{j+1}$ 在 `san_line` 中各自唯一出现（出现次数均为 1）且满足 $\text{end}(A_j) \le \text{start}(A_{j+1})$ 时，才构造精确脱敏侧窗口 `W_j = san_line[end(A_j) : start(A_{j+1})]`，并在 `W_j` 内按 $H(o_j)$ 执行段替换与前缀/后缀截断匹配。
2. **禁止使用原始偏移切割脱敏行**：一旦锚点不唯一或不可用（无可靠脱敏侧坐标映射），**严禁**将 `raw_line` 偏移或阶段 A 中间偏移直接当作 `san_line` 坐标切片！此时：
   - 仅在整行 `san_line` 上运行不依赖原始偏移的 `M4-a`、`M4-b-standalone` 与 `SUSPICIOUS_COLON_FRAGMENT`；
   - 将该原始 IPv6 $o_j$ 的残片归属标记为 `UNATTRIBUTABLE_FRAGMENT_LOCATION`（触发 `MANUAL_REVIEW`；若该行已缺失占位符则由第一层鸽巢法计入 `unprocessed_count` 判 `FAIL`），绝不错误归属给共享特征段的其他地址。

### 3.2 修正 `is_namespace_colon_text()`（支持多级 `::` 命名空间且零误伤）

```python
IDENT_SEG_RE = re.compile(r"^[A-Za-z_][A-Za-z0-9_]*$")

def is_namespace_colon_text(base: str) -> bool:
    """支持 std::vector、System::IO::File、std::chrono::steady_clock、::std::string、HKEY_LOCAL_MACHINE::Software::Microsoft。"""
    if "::" not in base or ":::" in base:
        return False
    # 禁止出现单个孤立冒号（例如 2001:CORRUPTED::1、2001:db8::1::2 均含单 ':', 立即排除）
    if ":" in base.replace("::", ""):
        return False
    parts = [p for p in base.split("::") if p != ""]
    if len(parts) < 2:
        return False
    # 每段必须为合法编程语言标识符，且至少一段含非十六进制字符 [G-Zg-z_]
    if not all(IDENT_SEG_RE.fullmatch(p) for p in parts):
        return False
    if not any(re.search(r"[G-Zg-z_]", p) for p in parts):
        return False
    # 防御性保留：首段或末段若为带数字的 1~4 位十六进制（如 fe80::unknown），不豁免
    if any(re.fullmatch(r"[0-9A-Fa-f]{1,4}", p) and re.search(r"\d", p) for p in (parts[0], parts[-1])):
        return False
    return True
```

- **补充负例测试（`R7-18`）**：新增 C++（`std::vector`、`std::chrono::steady_clock`、`::std::string`）、C#（`System::IO::File`、`System::Runtime::InteropServices`）、注册表/标识符（`HKEY_LOCAL_MACHINE::Software::Microsoft`、`Win32::VideoController`、`foo::bar`），全部断言零误报 `PASS`；同时验证 `2001:CORRUPTED::1`、`fe80::unknown`、`2001:db8:` 均不被白名单豁免。

## 四、`V7-04`：完整定义 `CtxSig`、保守分组头识别与行匹配闭环

### 4.1 关键上下文变量的精确定义

1. **`non_ipv6_skeleton(line, is_raw)`**：
   - 当 `is_raw == True`：先对 `line` 执行阶段 A（Rules 1–9）与阶段 B 非 IPv6 规则（Rules 11–12），再将所有 `find_ipv6_matches_in_line()` 命中的区间与原始已有 `<REDACTED_IPV6>` 统一替换为 `<IPV6_SLOT>`。
   - 当 `is_raw == False`：将 `line` 中所有 `\[<REDACTED_IPV6>\]|<REDACTED_IPV6>` 与残留 `find_ipv6_matches_in_line()` 命中的区间统一替换为 `<IPV6_SLOT>`。
   - 上下文行被阶段 A 脱敏后，两侧均以 `non_ipv6_skeleton()` 比较；若不同原始上下文（如 `Host: PC-A` 与 `Host: PC-B`）脱敏后坍缩为相同骨架 `Host: <REDACTED_HOST>`，则二者自然产生相同 `CtxSig` 并落入多签名歧义规则。
2. **`line_aligned` 与 `skeleton_order_equal`**：
   - `line_aligned = (raw_lines is not None) and (len(raw_lines) == len(san_lines))`
   - `skeleton_order_equal = line_aligned and all(non_ipv6_skeleton(raw_lines[i], True) == non_ipv6_skeleton(san_lines[i], False) for i in range(len(raw_lines)))`
3. **保守分组头识别与 `record_header#occ` 递增条件（收紧 V6 过宽规则）**：
   - **保守原则**：无法高置信证明为分组头时，**绝不强行划为分组头**，保留为普通上下文行进入 `prev_nonblank_2` / `next_nonblank_2`。
   - 仅当非空、非章节头、非分隔线行 `h` 满足以下 2 条高置信条件之一时，才认定为分组头：
     - **H1（显式索引或方括号对象头）**：`h.strip()` 匹配 `^(?:[A-Za-z\u4e00-\u9fff][A-Za-z0-9_\-\u4e00-\u9fff ]{0,32}\s*#\d+\s*[:：]?$|\[[^\[\]]{1,48}\]\s*[:：]?$)`（如 `Adapter #1:`、`CustomSensorUnit #2:`、`[GPU 0]`）。
     - **H2（带冒号结尾的缩进父键头）**：`h` 不含 `=`、长度 `<= 64`、以 `:` 或 `：` 结尾且其后无非空值，**且**下一非空行缩进严格更深（`indent(next_nonblank) > indent(h)`）。
   - **`record_header#occ` 递增条件**：进入新章节（匹配 `^\[(\d{2})\]\s+`）时重置 `header_counter = {}`；每次命中 H1/H2 时，以 `norm_h = non_ipv6_skeleton(h, is_raw).strip()` 为键递增 `header_counter[norm_h] += 1`，更新当前分组为 `f"{norm_h}#{header_counter[norm_h]}"`。未遇到分组头时固定为 `"NO_RECORD_HEADER#0"`；无章节头时固定为 `"NO_CHAPTER#0"`。
4. **`CtxSig(i)` 与 `G_raw(sig)` / `G_san(sig)` 生成**：
   - `CtxSig(i) = (chapter_id_occ(i), record_header_occ(i), prev_nonblank_2(i), next_nonblank_2(i), non_ipv6_skeleton(i))`（其中 `prev_nonblank_2` 与 `next_nonblank_2` 仅在当前章节内取最近 2 条非空骨架行，不跨章节边界）。
   - `G_raw[sig]`：收集所有含有效 IPv6 或原始 `<REDACTED_IPV6>` 的原始行号列表；`G_san[sig]`：收集所有含 `<REDACTED_IPV6>` 或残留有效 IPv6 的脱敏行号列表。
   - 若未知标题未命中 H1/H2 且导致不同设备的同类行形成相同 `CtxSig`，直接触发 `n_raw == n_san >= 2` 歧义分支判 `CROSS_LINE_AMBIGUOUS_CORRESPONDENCE`（`NOT VERIFIED`），绝不强行猜测归属。
   - V6 第 4.2 节完整的 8 类场景判定表保持不变并直接承接上述定义。

## 五、`V7-05`：阶段 A 部分覆盖、长度变化、零宽删除与来源投影完整算法

为彻底解决长度变化后的部分覆盖投影与零宽删除查询问题，阶段 A 采用**三元组状态机**：

1. **可见文本分段表 `Segs[r]`**：仅保存版本 `T_r` 中的非空可见分段，保证覆盖 `[0, len(T_r))` 无重叠：
   - `Seg(cur_start, cur_end, orig_spans: tuple[tuple[int, int], ...], is_contiguous: bool, status, rules)`，其中 `status` 取值于 `{CLEAN, MUTATED, PARTIALLY_REWRITTEN, INSERTED}`。
2. **独立删除事件列表 `DeletedEvents`**：不依赖零宽 `cur=[a', a')` 区间相交！每次删除（`w == 0`）均独立追加一条 `DelEvent(rule_id, dst_ver, at_cur_pos, orig_spans, is_contiguous)`；即使同一位置发生多次连续删除，每条记录均独立留存。
3. **原始字符级因果追踪数组 `orig_status[0 .. len(raw_line) - 1]`**：初始全为 `("CLEAN", seg_id=0)`，每条规则更新时同步维护每个原始字符的精确因果状态。

### 5.1 单步更新算法（规则 `r` 将 `T_{r-1}` 的 `[a, b)` 替换为长度 `w` 的新串）

```python
def apply_phase_a_edit(segs, deleted_events, orig_status, rule_id, a, b, w):
    """
    处理：
    1. 纯插入 (a == b, w > 0)：
       - 若插入点 a 落在 CLEAN 段内部：按线性偏移切分 orig_spans，不污染两侧；
       - 若插入点 a 落在 MUTATED/PARTIALLY_REWRITTEN 段内部：该段被撕裂，左右残段均强制降级为
         PARTIALLY_REWRITTEN，且其 orig_spans 中全部原始字符标记为 PARTIAL_OR_AMBIGUOUS；
       - 插入的新段 status = INSERTED, orig_spans = ()。
    2. 替换 (a < b, w > 0) 或 删除 (a < b, w == 0)：
       - 遍历与 [a, b) 相交的上一版本分段 S：
         * 若 S.status == CLEAN：按精确线性偏移切分出左/右未覆盖残段与被覆盖子区间 (o_sub_s, o_sub_e)；
         * 若 S.status in (MUTATED, PARTIALLY_REWRITTEN)：
           - 若 [a, b) 完整包含 S（a <= S.cur_start and S.cur_end <= b）：直接继承 S.orig_spans；
           - 若 [a, b) 仅部分覆盖 S：严禁按比例插值拆分 S.orig_spans！
             S 的未覆盖残段与本次被覆盖部分均强制标记 status = PARTIALLY_REWRITTEN，
             并将 S.orig_spans 内所有原始字符在 orig_status 中标记为 PARTIAL_OR_AMBIGUOUS。
       - 收集全部被覆盖来源区间并按起点排序，仅当 prev_end == next_start 时合并；
         若合并后 len(merged_spans) > 1，置 is_contiguous = False。
       - 若 w == 0（删除）：
         * 追加 DelEvent(rule_id, at_cur_pos=a', orig_spans=merged_spans, is_contiguous=is_contig) 到 deleted_events；
         * 将 merged_spans 内所有原始字符在 orig_status 中标记为 DELETED（若原为 PARTIAL_OR_AMBIGUOUS 则保留之）。
       - 若 w > 0（替换）：
         * 生成新段 status = PARTIALLY_REWRITTEN（若存在部分覆盖或 is_contiguous == False）否则 MUTATED；
         * 更新 merged_spans 内原始字符的 orig_status 指向该新段。
    """
```

### 5.2 原始 IPv6 `o_j = [s_j, e_j)` 的最终查询与覆盖率判定

遍历 `k in range(s_j, e_j)` 查询 `orig_status[k]`、`Segs[9]` 与 `DeletedEvents`（**完全基于原始坐标 `[s_j, e_j)` 查询，绝不依赖零宽区间相交**）：

1. **100% 完好保留**：所有 `k in [s_j, e_j)` 均指向**同一个** `CLEAN` 分段且无 `DeletedEvents` 命中 → 精确投影 `pre_span = [seg.cur_start + (s_j - seg.orig_start), seg.cur_start + (e_j - seg.orig_start))`，校验字符与解析结果一致。
2. **允许判 `CONSUMED_BY_OUTER_REDACTION`（`MANUAL_REVIEW`）的严格充要条件**：所有 `k in [s_j, e_j)`（覆盖率 = 100%）均指向**同一个**分段 `S_m`，且同时满足：`S_m.status == "MUTATED"`（非 `PARTIALLY_REWRITTEN`）、`S_m.is_contiguous == True`（`len(S_m.orig_spans) == 1`）、无 `DeletedEvents` 命中、且 `S_m` 对应文本为合法外层占位符且不含 IPv6 残片。
3. **命中删除（`DELETED`）**：只要 `[s_j, e_j)` 中任一字符的 `orig_status` 为 `DELETED`（或被 `DeletedEvents` 中任一记录的 `orig_spans` 覆盖）→ 判定 `PHASE_A_DELETED`，绝不自动认定为已正确处理；若脱敏产物未将其合法脱敏则计入 `unprocessed_count` 判 **`FAIL`**。
4. **部分覆盖 / 跨多段 / 不连续 / `PARTIALLY_REWRITTEN`**：只要 `[s_j, e_j)` 跨 `>= 2` 个分段（例如部分 `CLEAN` + 部分 `MUTATED`，计算来源覆盖率 `< 100%`），或命中 `PARTIALLY_REWRITTEN` / `PARTIAL_OR_AMBIGUOUS` → 判定 `PHASE_A_PARTIAL_OR_AMBIGUOUS_MUTATION`：若脱敏产物存在有效 IPv6 残留、M4 残片或缺失对应占位符 → **`FAIL`**；否则 → `PHASE_A_MAPPING_UNPROVABLE`（**`NOT VERIFIED`**，阻断 `PASS`）。

## 六、`R7-V5-06`（已通过不变项）：HMAC 规范

```python
address_group_id = hmac.new(
    run_salt,
    canonical_ipv6.encode("utf-8"),
    hashlib.sha256,
).digest()[:12].hex()
```
- 固定输出前 12 字节（96 bit = 24 位小写十六进制字符），仅用于单次运行内部关联。
- `run_salt`、原始 IPv6 地址、未脱敏上下文行及内部哨兵 `<WDI_S_...>` 严禁写入异常消息、日志、`stdout`、`stderr` 或 JSON。

## 七、`V7-06`：统一计数注册表与最终 `PASS` 合取门禁

### 7.1 统一计数注册表（消除 `manual_review_count` 与 `manual_review_total_count` 变量歧义）

| 规范字段名与 JSON 路径 | 统计对象 | 计数单位 | 去重方式 | 互斥/包含关系 | 状态触发条件 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `ipv6_detection.raw_found_count` | 原始报告全部有效 IPv6 | 出现位置 | 按 `(line, span)` 去重 | 等于下方 5 个原始互斥桶之和 | 基准分母 |
| `ipv6_detection.redacted_count` | 已证 1-to-1 脱敏的原始 IPv6 | 出现位置 | 同上 | 原始 5 桶之一；且与脱敏占位符 4 桶中的 `redacted_count` 严格等值 | 正常 |
| `ipv6_detection.residual_from_raw_count` | 原始 IPv6 在脱敏产物中仍以有效 IPv6 残留 | 出现位置 | 同上 | 原始 5 桶之一；是 `residual_count` 的子集 | `> 0` → **`FAIL`** |
| `ipv6_detection.unprocessed_count` | 原始 IPv6 未脱敏且非有效残留（含篡改/截断/删除/缺失行） | 出现位置 | 同上 | 原始 5 桶之一（严禁混入普通文本追加） | `> 0` → **`FAIL`** |
| `ipv6_detection.consumed_by_outer_count` | 原始 IPv6 在阶段 A 被连续单段外层规则完整吞并 | 出现位置 | 同上 | 原始 5 桶之一；同步生成 1 条 `ipv6_manual_review` 事件 | `> 0` → **`MANUAL_REVIEW`** |
| `ipv6_detection.unprovable_count` | 原始 IPv6 因歧义/跨行冲突/DP 超限/阶段 A 不可投影无法证明 | 出现位置 | 同上 | 原始 5 桶之一 | `> 0` → **`NOT VERIFIED`** |
| `ipv6_detection.pre_existing_placeholder_count` | 脱敏产物中属于原始报告原有的 `<REDACTED_IPV6>` | 占位符位置 | 按 `(line, span)` | 脱敏占位符 4 桶之一（4 桶之和 = 脱敏总占位符数） | 正常 |
| `ipv6_detection.extra_placeholder_count` | 脱敏产物中已证无原始来源的多余 `<REDACTED_IPV6>` | 占位符位置 | 按第一/二层互斥分支 | 脱敏占位符 4 桶之一，与 `unattributed_placeholder_count` 严格互斥 | `> 0` → **`FAIL`** |
| `ipv6_detection.unattributed_placeholder_count` | 脱敏产物中因歧义/超限/无参考无法证明归属的 `<REDACTED_IPV6>` | 占位符位置 | 按第一/二层互斥分支 | 脱敏占位符 4 桶之一，与 `extra_placeholder_count` 严格互斥 | `> 0` → **`NOT VERIFIED`** |
| `ipv6_detection.unmatched_sanitized_content_count` | `S` 与 `E` 发生非 IPv6 结构偏离的行（追加文本/字段/改写） | 行（每行最多 1） | 按 `line_no` 去重 | 独立结构维度，不计入原始 5 桶 | `> 0` → **`FAIL`** |
| `ipv6_detection.residual_count` | 脱敏产物全部有效 IPv6（含原始残留 + 新引入 + 主正则漏检） | 出现位置 | 按 `(line, span)` 去重 | 独立残留维度（R6 兼容） | `> 0` → **`FAIL`** |
| `ipv6_detection.manual_review_count` | IPv6 单项产生的人工复核事件（畸形 M1–M4、可疑多冒号、外层吞并、无法定位残片、哨兵丢失无残留） | 告警事件 | 按 `(line, span, reason_code)` 去重（同一位置被多个子检测器报同一原因只计 1 次） | IPv6 单项复核计数；当 `ipv6_detection.verdict == "MANUAL_REVIEW"` 时计入顶层 `manual_review_total_count` | `> 0` → IPv6 项至少 **`MANUAL_REVIEW`** |
| 顶层 `manual_review_total_count` | 全局所有 `checks[*]` 中判定为 `MANUAL_REVIEW` 的告警事件总数（IPv6 + IPv4 疑似 + 个人文件名等） | 告警事件 | `sum(c.hit_count for c in checks.values() if c.verdict == "MANUAL_REVIEW")` | 全局汇总计数（R6 兼容）；若某项已升级为 `FAIL`，其事件不降低全局 `FAIL` 优先级 | `> 0`（且无 `FAIL`）→ 全局 **`MANUAL_REVIEW`** |

- **不一致仲裁规则**：全局 `overall_verdict` 严格由各 `checks[*].verdict` 按偏序 `FAIL > MANUAL_REVIEW > NOT VERIFIED > PASS` 聚合决定；且 `PASS` 门禁同时强制要求 `ipv6_detection.manual_review_count == 0` 与顶层 `manual_review_total_count == 0`。

### 7.2 最终 `PASS` 合取条件（$C_1 \land C_2 \land C_3 \land C_4 \land C_5 \land C_6 \land C_7 \land C_8$）

仅当以下 8 项同时满足时输出 `overall_verdict = "PASS"`（CLI Exit `0`）：
- **$C_1$（参考完整性与落盘核验）**：提供 `--raw-reference`；记录 `raw_sha256` 锚定原始文件指纹（不与 `sanitized_sha256` 比较相等）；在脱敏+验证模式下校验**内存生成脱敏字节**与**落盘读回脱敏字节**的 `sanitized_sha256` 严格一致；通过 BOM、纯 CRLF、行数及章节顺序核验（`line_and_chapter_integrity == PASS`），且 `unmatched_sanitized_content_count == 0`。
- **$C_2$（全量识别）**：原始报告所有有效 IPv6 均被主检测器与独立候选扫描器共同识别（`parser_missed_raw_count == 0`）。
- **$C_3$（阶段 A 连续唯一）**：所有原始 IPv6 的阶段 A 来源映射均 100% 落入单个 `CLEAN` 段，无部分覆盖、无 `PARTIALLY_REWRITTEN`、无 `DELETED`、无不连续覆盖、且 `consumed_by_outer_count == 0`。
- **$C_4$（独立扫描零残留零畸形）**：脱敏产物经独立候选扫描器检出 `residual_count == 0`、M1–M4 畸形残片为 `0`、`SUSPICIOUS_COLON_FRAGMENT == 0`。
- **$C_5$（原始 5 桶闭环）**：`raw_found_count == redacted_count`，且 `residual_from_raw_count == unprocessed_count == consumed_by_outer_count == unprovable_count == 0`。
- **$C_6$（脱敏占位符 4 桶闭环）**：`extra_placeholder_count == 0` 且 `unattributed_placeholder_count == 0`，且满足四桶之和等于脱敏总占位符数。
- **$C_7$（跨行上下文零歧义）**：无跨行签名歧义、无行缺失/多出、无行重排或字段错位。
- **$C_8$（运行时与全局复核清零）**：无 DP 超限、无哨兵异常、无全渠道隐私泄露，`ipv6_detection.manual_review_count == 0`、`manual_review_total_count == 0` 且所有 `checks[*].verdict == "PASS"`。

### 7.3 统一判定优先级表（严格偏序：`FAIL > MANUAL_REVIEW > NOT VERIFIED > PASS`）

| 优先级 | 状态 | 退出码 | 触发条件（满足任一条即生效） |
| :---: | :--- | :---: | :--- |
| **1** | **`FAIL`** | `2` | 1. `residual_count > 0`（含独立扫描器捕获的主正则漏检）<br>2. `unprocessed_count > 0`（含原始 IPv6 缺失、截断、篡改、阶段 A 部分改写未脱敏、被删除未脱敏）<br>3. `extra_placeholder_count > 0`（第一层鸽巢或第二层回溯证实的无来源占位符）<br>4. `unmatched_sanitized_content_count > 0`（行首/行尾/行中非 IPv6 结构偏离）<br>5. 哨兵被重复复制（单哨兵计数 $> 1$）<br>6. `line_and_chapter_integrity == FAIL`（行数不等、章节变化、空行增删、整行重排）<br>7. 任一其他格式或非 IPv6 隐私检查项为 `FAIL` |
| **2** | **`MANUAL_REVIEW`** | `2` | （无 `FAIL` 时生效）<br>1. `ipv6_detection.manual_review_count > 0`（含畸形 M1–M4、非法/多 `%` zone、`SUSPICIOUS_COLON_FRAGMENT`、`UNATTRIBUTABLE_FRAGMENT_LOCATION`、`consumed_by_outer_count > 0`、阶段 A 合成新 IPv6 或阶段 B 哨兵丢失无残留）<br>2. 顶层 `manual_review_total_count > 0`（含其余非 IPv6 人工复核告警） |
| **3** | **`NOT VERIFIED`** | `2` | （无 `FAIL` 且无 `MANUAL_REVIEW` 时生效）<br>1. `--verify-only` 模式未提供 `--raw-reference`<br>2. `unprovable_count > 0`（DP 歧义 $M = 2$、弱/空锚点无法证明、DP 超限）<br>3. `unattributed_placeholder_count > 0`（无确定超额但无法证明归属的占位符）<br>4. 跨行上下文签名歧义（`CROSS_LINE_AMBIGUOUS_CORRESPONDENCE`）<br>5. 阶段 A 部分覆盖/不连续来源区间导致无法定界（`PHASE_A_MAPPING_UNPROVABLE`） |
| **4** | **`PASS`** | `0` | 同时满足第 7.2 节全部 8 项合取条件（$C_1 \land C_2 \land C_3 \land C_4 \land C_5 \land C_6 \land C_7 \land C_8$） |
