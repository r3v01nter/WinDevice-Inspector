# `TASK-0003-AUDIT-R7` 技术设计方案 V6（纯设计修订版）

- **仓库**：`r3v01nter/WinDevice-Inspector`
- **基线分支**：`delivery/TASK-0003-StageE-Expanded`（代码/脚本基线 `3d68eac6b0e9527db2463fcf11ccdbfa5b37c01b`，本轮未修改任何代码或测试文件）
- **检测器目标版本**：`R7-ipaddress-positional-v6`
- **已通过不变项**：`R7-V5-06`（HMAC-SHA256 前 12 字节 / 24 位小写十六进制表达式及全渠道零泄露约束）已通过第六轮独立审核，本版原样保留。
- **阶段边界声明**：本文件为纯技术设计方案 V6。未修改任何源代码、测试文件或现有脚本，未启动本机执行或 Antigravity 实机验证，未触碰 `main` 分支，未进入 Stage F。等待 ChatGPT 独立审核明确批准后方可进入编码阶段。

## 一、`R7-V6-01` 与 `R7-V6-05`：解耦占位符全量检查、结构失配与 DP 来源归属

### 1.1 引入独立结构失配计数（严禁混入 `unprocessed_count`）

- 新增独立计数 **`unmatched_sanitized_content_count`**：专门统计预期脱敏行 $E$ 与实际脱敏行 $S$ 之间发生的非 IPv6 内容结构偏离（如行尾追加普通文本 `| EXTRA`、追加额外字段 `| ExtraKey=123`、行首插入前缀、或中间非 IPv6 文本被篡改）。
- **`unprocessed_count` 严格保持纯度**：仅统计“原始有效 IPv6 出现位置未被正确处理”，绝不将追加的普通文本或额外字段计入 `unprocessed_count`。

### 1.2 两层占位符核销与结构检查流程（DP 失败绝不降级 `FAIL`）

对每对已定位的原始行 `raw_line` 与实际脱敏行 `san_line`，验证按严格两层顺序执行：

#### 第一层：不依赖 DP 唯一对齐的独立数量与结构检查（必跑）

设：
- $n_{\text{pre\_raw}} = \text{count}(\text{"<REDACTED\_IPV6>"}, \text{raw\_line})$（原始报告原本就存在的占位符，绝不计为本轮新增）；
- $K_{\text{surv}}$ 为 `raw_line` 经阶段 A 后未被外层吞并的有效 IPv6 数量；
- $n_{\text{san}} = \text{count}(\text{"<REDACTED\_IPV6>"}, \text{san\_line})$ 为实际脱敏行全部占位符数量；
- $N_{\max} = n_{\text{pre\_raw}} + K_{\text{surv}}$ 为该行允许出现占位符的理论上限。

执行三项独立判定：
1. **鸽巢法确定无来源额外占位符**：若 $n_{\text{san}} > N_{\max}$，则无论后续 DP 返回 $M = 0$、$M = 1$ 还是 $M = 2$，至少存在 $\Delta_{\text{extra}} = n_{\text{san}} - N_{\max} \ge 1$ 个占位符**在数学上确定无任何原始来源**，立即计入 `extra_placeholder_count += \Delta_{\text{extra}}` → 确定触发 **`FAIL`**。
2. **鸽巢法确定缺失脱敏**：若 $n_{\text{san}} < N_{\max}$ 且该行脱敏后无有效 IPv6 残留，则缺少的新增占位符下界 $\Delta_{\text{miss}} = \max(0, K_{\text{surv}} - \max(0, n_{\text{san}} - n_{\text{pre\_raw}}))$ 计入 `unprocessed_count` → 确定触发 **`FAIL`**。
3. **预期行与实际行结构一致检查**：比较阶段 B 生成的完整预期行 $E$ 与实际脱敏行 $S$：
   - 若 $S \neq E$，且将占位符折叠后 $S$ 相对 $E$ 存在额外追加的前缀/后缀文本、额外字段或被篡改的非 IPv6 字符，立即计入 `unmatched_sanitized_content_count += 1` → 确定触发 **`FAIL`**。

#### 第二层：DP 唯一对齐后的逐位置精确归属

- 沿用 V5 修正后的三类空锚点边界约束：
  - **行首空锚点**（$t = 0,\; \ell_0 = 0$）：$\text{end\_dp}[0][0] = 1,\; \text{end\_dp}[0][e] = 0 \;(\forall e > 0)$；对首占位符 $B_1$ 强制要求起始于下标 $0$：$\text{end\_dp}[1][\ell_1] = \text{end\_dp}[0][0] \cdot \mathbb{I}[0 \in \text{Occ}(1)]$，$\text{end\_dp}[1][e] = 0 \;(\forall e \neq \ell_1)$。
  - **内部空锚点**（$t = 2i,\; 0 < i < K,\; \ell_t = 0$）：$\text{end\_dp}[t][e] = \text{end\_dp}[t-1][e]$，且对紧随其后的占位符 $B_{t+1}$ 施加零间隙紧邻转移 $\text{end\_dp}[t+1][p + \ell_{t+1}] = \text{end\_dp}[t][p]$（不读 `pref`）。
  - **行尾空锚点**（$t = 2K,\; \ell_{2K} = 0$）：$\text{end\_dp}[2K][L] = \text{end\_dp}[2K-1][L]$，$\text{end\_dp}[2K][e] = 0 \;(\forall e < L)$（绝不使用 `pref`）。
- **当 DP 返回 $M = 1$ 且通过弱锚点门禁**：逐位置回溯，将 `san_line` 中的每一个占位符精确归入 `redacted`、`pre_existing_placeholder` 或 `extra_placeholder`（捕获总量满足 $n_{\text{san}} \le N_{\max}$ 但位置错配形成的无来源占位符）。
- **当 DP 返回 $M = 0$（如行尾追加文本/额外占位符导致精确定界失败）**：
  - 第一层已经独立捕获 `extra_placeholder_count > 0` 或 `unmatched_sanitized_content_count > 0`（均已锁定 **`FAIL`**）；
  - 剩余无法在行内逐位置证明归属的原始 IPv6 计入 `unprovable_count`，剩余无法逐位置归属的占位符（扣除第一层已计入 `extra_placeholder_count` 的 $\Delta_{\text{extra}}$ 后）计入 `unattributed_placeholder_count`；
  - 最终综合判定按 `FAIL > MANUAL_REVIEW > NOT VERIFIED > PASS` 确定为 **`FAIL`**，彻底杜绝因 DP 失败而被降级为 `NOT VERIFIED`。
- **仅判 `NOT VERIFIED` 的边界**：当且仅当第一层零 `FAIL`（`extra_placeholder_count == 0`、`unmatched_sanitized_content_count == 0`、`unprocessed_count == 0`、`residual_count == 0`）且无 `MANUAL_REVIEW`，但 DP 返回 $M = 2$（重复锚点歧义）、弱锚点无法证明、DP 超限、跨行同签名歧义或无 `--raw-reference` 时，才判 `NOT VERIFIED`。

### 1.3 修订测试 `R7-20` 与 `R7-22`

- **`R7-20`（行尾/行首空锚点与结构失配闭环）**：4 组 E2E 用例（行尾追加普通文本 `| EXTRA`、追加额外占位符 `<REDACTED_IPV6>`、追加额外字段 `| ExtraKey=123`、行首空锚点前插 `PREFIX `），均强制断言最终 JSON `overall_verdict == "FAIL"`、`ipv6_detection.verdict == "FAIL"`、CLI 退出码 `== 2`；且追加普通文本/字段时断言 `unmatched_sanitized_content_count >= 1` 且 `unprocessed_count == 0`，追加占位符时断言 `extra_placeholder_count >= 1`。
- **`R7-22`（额外占位符四位置全覆盖）**：覆盖额外占位符位于行首、行中、行尾、两强锚点之间（含触发 DP $M = 0$ 与 $M = 1$ 两种情形），以及原始行已自带 `<REDACTED_IPV6>` 时的正常保留不误计，均验证完整 JSON 与 CLI 返回码。

## 二、`R7-V6-02`：候选扫描器关键辅助函数与精确 Zone 语法规范

以下补齐 V5 伪代码中全部 9 个辅助函数及正则规则（与 `R7-V5-08` 提取与排除顺序完全一致：先识别 IPv6 地址体与 `%zone`，再做标准库仲裁，最后做命名空间负例排除）：

```python
# 1. Zone Identifier 语法规范：首字符必须为字母或数字，后续允许字母/数字/点/下划线/连字符，总长 1~64
ZONE_ID_RE = re.compile(r"^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$")

# 2. MAC 与纯时间戳排除正则
MAC_RE = re.compile(r"^(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}$")
TIME_ONLY_RE = re.compile(r"^\d{1,2}:\d{2}:\d{2}(?:\.\d{1,9})?$")

# 3. 原子占位符与粗切分（不拆散 <REDACTED_...> 内部，也不按 ASCII ':' 切分）
ATOMIC_PLACEHOLDER_RE = re.compile(r"<REDACTED_[A-Z0-9_]+>")
SAFE_COARSE_SPLIT_RE = re.compile(r"[\s|;,\"'(){}=：。，；（）【】《》“”‘’]+")

def split_preserving_atomic_placeholders(line: str) -> list[str]:
    # 先将 <REDACTED_...> 区间标为不可切分掩码，仅在掩码外遇 SAFE_COARSE_SPLIT_RE 时断开
    protected = [(m.start(), m.end()) for m in ATOMIC_PLACEHOLDER_RE.finditer(line)]
    tokens, cur = [], []
    i, n, p_idx = 0, len(line), 0
    while i < n:
        if p_idx < len(protected) and i == protected[p_idx][0]:
            s, e = protected[p_idx]
            cur.append(line[s:e])
            i, p_idx = e, p_idx + 1
            continue
        m_sep = SAFE_COARSE_SPLIT_RE.match(line, i)
        if m_sep:
            if cur:
                tokens.append("".join(cur))
                cur = []
            i = m_sep.end()
        else:
            cur.append(line[i])
            i += 1
    if cur:
        tokens.append("".join(cur))
    return tokens

# 4. 尾部句读标点剥离（保留内部 IPv4 点号、末尾 '::' 与 ']'）
def strip_trailing_sentence_punct(tok: str) -> str:
    while tok and tok[-1] in ".,;!?":
        tok = tok[:-1]
    return tok

# 5. Zone 拆分（显式处理空 zone、多个 '%' 与非法字符）
def split_zone(tok: str) -> tuple[str, str | None, bool, bool]:
    pct_count = tok.count("%")
    if pct_count == 0:
        return tok, None, False, False
    base, rest = tok.split("%", 1)
    return base, rest, True, (pct_count >= 2)
    # 判定规则：
    # - multi_pct == True（如 fe80::1%eth0%2） -> MALFORMED_IPV6 (MULTI_PERCENT_ZONE)
    # - has_pct == True 且 (not zone or not ZONE_ID_RE.fullmatch(zone))
    #   （如 fe80::1%、fe80::1%eth$1、65字符超长zone） -> MALFORMED_IPV6 (INVALID_ZONE_ID)

# 6. M4-a：脱敏占位符侵入冒号结构（排除完整独立的 <REDACTED_IPV6>）
M4A_PLACEHOLDER_FRAGMENT_RE = re.compile(
    r"(?:(?:[0-9A-Fa-f]{1,4}:|::)<REDACTED_(?!IPV6>)[A-Z0-9_]+>(?::[0-9A-Fa-f]{0,4}|::|:)?|"
    r"<REDACTED_(?!IPV6>)[A-Z0-9_]+>(?:::[0-9A-Fa-f]{0,4}|(?::[0-9A-Fa-f]{1,4}){1,7}))"
)

def matches_m4_placeholder_fragment(tok: str) -> bool:
    if tok in ("<REDACTED_IPV6>", "[<REDACTED_IPV6>]"):
        return False
    return bool(M4A_PLACEHOLDER_FRAGMENT_RE.search(tok))

# 7. M1~M3 畸形 IPv6 判定
M3_IPV6_PREFIX_RE = re.compile(
    r"^(?:::ffff:|fe80::|fc[0-9a-f]{2}::|fd[0-9a-f]{2}::|(?:[0-9a-f]{1,4}:){2,7}:?)",
    re.IGNORECASE,
)

def matches_m1_m2_m3_malformed(base: str, zone: str | None, has_pct: bool, multi_pct: bool) -> bool:
    if multi_pct and ":" in base and re.fullmatch(r"[0-9A-Fa-f:.]+", base):
        return True
    # M1：三冒号或多重 '::'
    if (":::" in base or base.count("::") >= 2) and re.fullmatch(r"[0-9A-Fa-f:.]+", base):
        return True
    segs = base.split(":")
    non_empty = [s for s in segs if s != ""]
    # M2：全十六进制但段长 >= 5 或总段数 > 8
    if len(segs) >= 3 and non_empty and all(re.fullmatch(r"[0-9A-Fa-f]+", s) for s in non_empty):
        if any(len(s) >= 5 for s in non_empty) or len(segs) > 8:
            return True
    # M3：明确 IPv6 结构前缀 + 非法段或非法 IPv4 尾段
    if M3_IPV6_PREFIX_RE.match(base) and len(segs) >= 3:
        return True
    return False

# 8. 命名空间负例排除（仅在 IPv6Address 失败、M4 及 M1~M3 均未命中后调用）
def is_namespace_colon_text(base: str) -> bool:
    if "::" not in base or ":::" in base or base.count("::") != 1:
        return False
    segs = [s for s in base.split(":") if s]
    if not segs:
        return False
    # 必须存在含非十六进制标识符字符的段，且不包含纯数字/带数字十六进制段（防漏检 2001:CORRUPTED::1）
    has_non_hex_ident = any(re.search(r"[G-Zg-z_]", s) for s in segs)
    has_numeric_hex_seg = any(re.fullmatch(r"[0-9A-Fa-f]{1,4}", s) and re.search(r"\d", s) for s in segs)
    return has_non_hex_ident and not has_numeric_hex_seg
```

- **补充 `R7-18` Zone 正反测试**：合法 `fe80::1%Ethernet_1`、`fe80::1%12`、`fe80::1%eth0.10`（均识别为 `VALID_IPV6` 并脱敏 `PASS`）；非法 `fe80::1%`（空 zone）、`fe80::1%eth0%2`（双 `%`）、`fe80::1%eth$1`（非法字符）、`fe80::1%` + 65 字符超长 zone（均判 `MALFORMED_IPV6` → `MANUAL_REVIEW`）。

## 三、`R7-V6-03`：完整定义 `M4-b` 独立残片检测算法

将残片检测明确划分为三类可执行规则，互不混淆：

### 3.1 第一类：有 `--raw-reference` 可确认关联的残片（`M4-b-ref`）

1. **受检窗口 `W_j` 的确定性界定（不再使用模糊“附近”）**：
   - 优先槽位窗口：若原始第 $j$ 个 IPv6 $o_j$ 的左右预期锚点 $A_j$、$A_{j+1}$ 在 `san_line` 中各自唯一出现且满足 $\text{end}(A_j) \le \text{start}(A_{j+1})$，则精确受检窗口为 `W_j = san_line[end(A_j) : start(A_{j+1})]`；
   - 退化有界窗口：若锚点不唯一，则以阶段 A 投影坐标（若无则以 $o_j$ 原始偏移）为中心，取固定半径 **32 字符**的闭邻域 `W_j = san_line[max(0, c_start - 32) : min(L, c_end + 32)]`。
2. **段替换与截断判定**：
   - 提取 `o_j` 的非空十六进制特征段集合 $H(o_j)$（小写，如 `2001:db8::1` 得 `{"2001", "db8", "1"}`）。
   - 对 `W_j` 中每个经粗切分得到的含冒号 token `t`（排除完整 `<REDACTED_IPV6>`、`MAC_RE`、`TIME_ONLY_RE`）：
     - **段替换命中**：`t.count(":") >= 2`，按 `:` 拆分后同时满足（至少 1 个段 $\in H(o_j)$）且（至少 1 个段匹配非十六进制替换内容如 `CORRUPTED` 或 `<REDACTED_...>`）→ 精准捕获 `2001:CORRUPTED::1`、`fe80:<REDACTED_HOST>::1`；
     - **截断命中**：`len(t) >= 3`、以 `:` 开头或结尾，且 `t.lower()` 是 `o_j.value.lower()` 的真前缀或真后缀（如 `2001:db8:`）→ 精准捕获截断残片。
3. **多相似地址防错配**：当同行多个原始 IPv6 共享特征段时，严格按有序槽位 $j$ 分别在各自不重叠的精确槽位 `W_j` 内关联；若发生退化窗口重叠导致无法确定归属哪一个 $o_j$，标为行级 `AMBIGUOUS_FRAGMENT`（至少 `MANUAL_REVIEW`，若已有占位符缺失则 `FAIL`）。

### 3.2 第二类：无 `--raw-reference` 时的独立残片特征检测（`M4-b-standalone`）

直接作用于最终 `san_line`，不依赖任何原始报告：
1. **M4-a**：命中 `M4A_PLACEHOLDER_FRAGMENT_RE`（如 `2001:<REDACTED_HOST>::1`）。
2. **独立非法段替换（`M4-b-hex-corrupt`）**：token 满足 `t.count(":") >= 2`、排除 `MAC_RE` / `TIME_ONLY_RE`，按 `:` 拆分后的非空段中，**首段或末段为带数字的 1–4 位十六进制段**（`re.fullmatch(r"[0-9A-Fa-f]{1,4}", s) and re.search(r"\d", s)`，如 `2001`、`fe80`、`1`）且存在非十六进制段（如 `CORRUPTED`）→ 精准捕获 `2001:CORRUPTED::1`，同时绝不误伤 `std::vector`、`System::IO::File`、`foo::bar`。
3. **悬空双冒号截断（`M4-b-dangling`）**：token 匹配 `^(?:[0-9A-Fa-f]{1,4}:){2,}$` 或 `^:(?::?[0-9A-Fa-f]{1,4}){1,7}:$`（如 `2001:db8:`，排除单个冒号键名 `IPv6:`）。

### 3.3 第三类：无法确定是否为 IPv6 的可疑多冒号内容

凡满足 `t.count(":") >= 2`、经 `IPv6Address` 解析失败、未命中 M1–M4，且**也未命中** `MAC_RE`、`TIME_ONLY_RE` 及严格 `is_namespace_colon_text` 白名单的剩余 token（例如 `fe80:unknown:1`、`a1b2::xyz`），一律归类为 **`SUSPICIOUS_COLON_FRAGMENT`** → 计入 `manual_review_count` 并判 **`MANUAL_REVIEW`**，**绝不静默忽略**，强制阻断 `PASS`。

## 四、`R7-V6-04`：完整跨行上下文处理表与未知分组头规则

### 4.1 未知分组标题识别规则（结构优先，不依赖闭集词表）

保留 V5 缩进深度定义 `indent(line) = len(line.expandtabs(4)) - len(line.expandtabs(4).lstrip(" "))` 与章节头规则 `^\[(\d{2})\]\s+`（无章节头记为 `"NO_CHAPTER#0"`）。

对任意非空、非章节头、非分隔线行 `h`，按以下**纯结构规则**判定是否为设备/对象分组头（无分组头时记为 `"NO_RECORD_HEADER#0"`）：
1. **结构条件 S1（缩进父级标题）**：`h` 不含 `=`，且下一非空行缩进严格更深（`indent(next_nonblank) > indent(h)`）→ 无论标题词是否在预定义词表中（如 `CustomSensorUnit #2:`、`Thunderbolt Dock:`），一律识别为新分组头；
2. **结构条件 S2（空行后独立标题行）**：`h` 紧接在至少 1 个空行之后，不含 `=`，且（以 `:` / `：` 结尾后无非空值，或整行不含冒号）→ 识别为新分组头；
3. **结构条件 S3（显式编号或方括号块头）**：匹配 `^(?:[A-Za-z\u4e00-\u9fff][A-Za-z0-9_\-\u4e00-\u9fff ]{0,32}\s*#\d+\b|\[[^\]]+\]\s*[:：]?$)` → 识别为新分组头。
4. **仍不满足 S1–S3 的未知普通行**：不覆盖当前 `record_header#occ`，作为普通上下文行进入 `prev_nonblank_2` / `next_nonblank_2`；若因此导致两个不同设备的同类行产出相同 `CtxSig`，直接落入下表场景 6 诚实判歧义（`NOT VERIFIED`），绝不静默放行。

### 4.2 完整跨行上下文处理表（记 `n_raw = size(G_raw(sig))`，`n_san = size(G_san(sig))`）

| 场景条件 | 处理规则与最终归属 | IPv6 侧判定 | 总体判定 |
| :--- | :--- | :--- | :--- |
| **1. `n_raw == 1` 且 `n_san == 1`（双向唯一）** | 若行号一致且无行重排，按唯一对应送入行内两层检查与 DP；若存在空行增删或行号偏移，仍送行内检查排查残留，但标记 `line_structure_drifted = True` | 无漂移由行内决定；有漂移至少 `NOT VERIFIED` | 无漂移由行内决定；有漂移因完整性失败判 **`FAIL`** |
| **2. `n_raw > 0` 且 `n_san == 0`（脱敏侧签名缺失）** | 原始组内行被删除或非 IPv6 骨架被篡改，组内全部原始 IPv6 计入 `unprocessed_count` | **`FAIL`** | **`FAIL`** |
| **3. `n_raw == 0` 且 `n_san > 0`（脱敏侧多出未知签名行）** | 脱敏组内若含有效 IPv6 计入 `residual_count`；若含 `<REDACTED_IPV6>` 计入 `extra_placeholder_count`；若仅普通文本计入 `unmatched_sanitized_content_count` | **`FAIL`** | **`FAIL`** |
| **4. `n_raw > n_san > 0`（原始组行多于脱敏组行）** | 无法建立 1-to-1 双射：原始侧确定缺失 `n_raw - n_san` 行（按缺失行最小 IPv6 覆盖计入 `unprocessed_count`），其余无法唯一归属的原始 IPv6 计入 `unprovable_count`；脱敏组内占位符计入 `unattributed_placeholder_count` | **`FAIL`** | **`FAIL`** |
| **5. `0 < n_raw < n_san`（脱敏组行多于原始组行）** | 无法确认脱敏侧哪些行对应原始行：整组原始 IPv6 计入 `unprovable_count`；脱敏组若总占位符数超过原始组上限，差额计入 `extra_placeholder_count`（`FAIL`），其余计入 `unattributed_placeholder_count` | 有超额占位符判 **`FAIL`**，否则 **`NOT VERIFIED`** | 叠加行数不等完整性失败，总体 **`FAIL`** |
| **6. `n_raw == n_san >= 2`（多个上下文签名相同）** | 无论总行数或相邻两行是否相同：若存在行漂移/重排，或组内各行原始 IPv6 序列不完全相同（脱敏后信息论上无法区分组内是否互换），则整组原始 IPv6 计入 `unprovable_count`，脱敏占位符计入 `unattributed_placeholder_count`，判 `CROSS_LINE_AMBIGUOUS_CORRESPONDENCE`。仅当全文零行漂移（`line_aligned` 且非 IPv6 骨架 100% 逐行相等）且组内所有行原始 IPv6 序列与偏移完全相同时，才按原行号逐一送行内验证 | 歧义判 **`NOT VERIFIED`**；完全同序零漂移由行内决定 | 歧义阻断 `PASS`（**`NOT VERIFIED`**） |
| **7. 相同 IPv6 序列但其他字段关联不同** | 如 `Adapter=Ethernet0` 与 `Adapter=Wi-Fi` 同含 `fe80::1`，因 `non_ipv6_skeleton(i)` 纳入 `CtxSig`，互换或删一补一直接落入场景 2/3 或触发重排，绝不张冠李戴 | **`FAIL`** | **`FAIL`** |
| **8. 上下文自身被脱敏后坍缩** | 原始侧上下文经阶段 A+B 归一化后算 `CtxSig`；若原本不同的 `Host: PC-A` 与 `Host: PC-B` 均坍缩为 `Host: <REDACTED_HOST>` 导致 `n_raw >= 2`，立即落入场景 6 诚实判歧义，阻止错误匹配 | 原始 IPv6 序列不同时判 **`NOT VERIFIED`** | 阻断 `PASS`（**`NOT VERIFIED`**） |

- **修订 `R7-17` 测试**：覆盖未知分组标题（词表外 `CustomSensorUnit #2:`）、无分组头、重复字段、上下文增删、上下文脱敏坍缩与字段关联互换全部 6 类场景。

## 五、`R7-V6-06`：修复阶段 A 不连续来源区间合并问题

### 5.1 精确来源片段元组模型（禁止 `orig = [min_orig, max_orig)` 合并）

在版本化分段映射 `Segs[r]` 中，每个分段保存**有序、互不重叠的精确原始来源区间元组** `orig_spans: tuple[tuple[int, int], ...]`，并附带 `is_contiguous: bool`：

1. **连续性判定与合并规则**：当规则 $r$ 替换 $T_{r-1}$ 的区间 $[a_{r-1}, b_{r-1})$ 为长度 $w$ 的替换串（$T_r$ 中占 $[a'_r, a'_r + w)$）时，收集所有被覆盖子段的原始来源区间并按起点排序：
   - **仅当**相邻两个来源区间严格首尾相连（`prev_end == next_start`）时，才合并为一个连续区间 `(prev_start, next_end)`；
   - 若存在任意间隙（`prev_end < next_start`），**严禁**合并为 `[min_orig, max_orig)`，必须完整保留为多个分离来源片段 `((a_1, b_1), (a_2, b_2), ...)` 且置 `is_contiguous = False`。
2. **零长度替换（删除）与纯插入处理**：
   - **删除（`w == 0`）**：在 $T_r$ 的坐标 $a'_r$ 保留零宽记录段 `(cur=[a'_r, a'_r), orig_spans=..., is_contiguous=..., status=DELETED, rules=...)`，防止被删原始 IPv6 凭空消失；
   - **纯插入（`a_{r-1} == b_{r-1}` 且 `w > 0`）**：创建 `orig_spans = ()`、`status = INSERTED` 的分段，不占用任何原始坐标，避免污染相邻原始区间的连续性。
3. **对原始 IPv6 $o_j = [s_j, e_j)$ 的最终查询（基于 `Segs[9]`）**：
   - **完好保留**：存在唯一 `CLEAN` 分段满足 `orig_spans == ((o_0, o_1),)` 且 `o_0 <= s_j` 且 `e_j <= o_1` → 精确投影 `pre_span`。
   - **允许判 `CONSUMED_BY_OUTER_REDACTION`（`MANUAL_REVIEW`）的严格充要条件**：存在唯一 `MUTATED` 分段，**同时满足** `is_contiguous == True`（即 `len(orig_spans) == 1`）、`o_0 <= s_j` 且 `e_j <= o_1`、且替换产物为合法外层占位符且不含 IPv6 残片。
   - **不连续覆盖 / 跨多段 / 命中 `DELETED`**：若 $o_j$ 落入 `is_contiguous == False` 的多片段分段，或横跨 $\ge 2$ 个分段，或命中 `DELETED` 分段 → **禁止认定为完整吞并**！若最终产物残留有效 IPv6 或未脱敏残片（或被异常删除未脱敏）→ **`FAIL`**；若无法唯一确定阶段 A 来源边界 → `PHASE_A_MAPPING_UNPROVABLE`（**`NOT VERIFIED`**，阻断 `PASS`）。
4. **修订 `R7-23` 测试**：覆盖不连续来源区间、多规则连续嵌套替换、零长度删除替换与纯插入四类边界。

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

## 七、`R7-V6-07`：统一计数桶、状态优先级与最终 `PASS` 合取门禁

### 7.1 统一计数桶口径（零混用、零重复归类）

- **维度 A — 原始 IPv6 出现位置（5 个严格互斥桶，总和 = `raw_found_count`）**：
  $$\text{raw\_found\_count} = \text{redacted\_count} + \text{residual\_from\_raw\_count} + \text{unprocessed\_count} + \text{consumed\_by\_outer\_count} + \text{unprovable\_count}$$
- **维度 B — 脱敏侧 `<REDACTED_IPV6>` 占位符（4 个严格互斥桶，总和 = `sanitized_total_placeholder_count`）**：
  $$\text{sanitized\_total\_placeholder\_count} = \text{pre\_existing\_placeholder\_count} + \text{redacted\_count} + \text{extra\_placeholder\_count} + \text{unattributed\_placeholder\_count}$$
- **维度 C — 独立结构 / 残留 / 复核计数（不参与维度 A 求和）**：
  - `unmatched_sanitized_content_count`：非 IPv6 结构偏离行数/事件数（触发 `FAIL`）；
  - `residual_count`：脱敏产物全部有效 IPv6 数（含 `residual_from_raw_count` 与新引入有效 IPv6，触发 `FAIL`）；
  - `manual_review_count`：独立人工复核告警事件数（畸形 M1–M4、可疑多冒号残片、外层吞并、哨兵丢失无残留等，触发 `MANUAL_REVIEW`）。

### 7.2 最终 `PASS` 合取条件（$C_1 \land C_2 \land C_3 \land C_4 \land C_5 \land C_6 \land C_7 \land C_8$）

仅当以下 8 项同时满足时输出 `PASS`（CLI Exit `0`）：
- **$C_1$**：提供 `--raw-reference`，原始字节与落盘读回脱敏字节通过 SHA-256、BOM、纯 CRLF、行数及章节顺序核验（`line_and_chapter_integrity == PASS`），且 `unmatched_sanitized_content_count == 0`。
- **$C_2$**：原始报告所有有效 IPv6 均被主检测器与独立候选扫描器共同识别（`parser_missed_raw_count == 0`）。
- **$C_3$**：阶段 A 版本化坐标映射全部连续唯一，无 `PHASE_A_PARTIAL_MUTATION`、无不连续覆盖异常、无 `PHASE_A_MAPPING_UNPROVABLE`、且 `consumed_by_outer_count == 0`。
- **$C_4$**：独立候选扫描器在脱敏产物中检出 `residual_count == 0`、M1–M4 畸形残片为 `0`、`SUSPICIOUS_COLON_FRAGMENT == 0`。
- **$C_5$**：原始 5 桶满足 `raw_found_count == redacted_count` 且其余 4 桶全为 `0`。
- **$C_6$**：脱敏占位符 4 桶满足 `extra_placeholder_count == 0` 且 `unattributed_placeholder_count == 0`。
- **$C_7$**：跨行上下文签名无歧义、无缺失、无多出、无重排、无字段错位。
- **$C_8$**：无 DP 超限、无哨兵异常、无全渠道隐私泄露，且所有非 IPv6 检查项均为 `PASS`、`manual_review_total_count == 0`。

### 7.3 统一判定优先级表（严格偏序：`FAIL > MANUAL_REVIEW > NOT VERIFIED > PASS`）

| 优先级 | 状态 | 退出码 | 触发条件（满足任一条即生效） |
| :---: | :--- | :---: | :--- |
| **1** | **`FAIL`** | `2` | 1. `residual_count > 0`（含独立扫描器捕获的主正则漏检）<br>2. `unprocessed_count > 0`（含原始 IPv6 缺失、截断、篡改、阶段 A 部分改写未脱敏、删除）<br>3. `extra_placeholder_count > 0`（第一层鸽巢或第二层精确定位证实的无来源占位符）<br>4. `unmatched_sanitized_content_count > 0`（行首/行尾/行中追加普通文本、额外字段或非 IPv6 内容篡改）<br>5. 哨兵被重复复制（单哨兵计数 $> 1$）<br>6. `line_and_chapter_integrity == FAIL`（行数不等、章节变化、空行增删、整行重排）<br>7. 任一其他格式或非 IPv6 隐私检查项为 `FAIL` |
| **2** | **`MANUAL_REVIEW`** | `2` | （无 `FAIL` 时生效）<br>1. 独立扫描器检出 `MALFORMED_IPV6`（含 M1–M4 残片与非法/多 `%` zone）或 `SUSPICIOUS_COLON_FRAGMENT`<br>2. `consumed_by_outer_count > 0`（阶段 A 连续单段完整外层吞并）<br>3. 阶段 A 合成新 IPv6 或阶段 B 哨兵丢失/部分修改，且最终无有效 IPv6 残留<br>4. 其余检查项存在人工复核告警（`manual_review_total_count > 0`） |
| **3** | **`NOT VERIFIED`** | `2` | （无 `FAIL` 且无 `MANUAL_REVIEW` 时生效）<br>1. `--verify-only` 模式未提供 `--raw-reference`<br>2. `unprovable_count > 0`（DP 歧义 $M = 2$、弱/空锚点无法证明、DP 超限）<br>3. `unattributed_placeholder_count > 0`（无确定超额但无法证明归属的占位符）<br>4. 跨行上下文签名歧义（`CROSS_LINE_AMBIGUOUS_CORRESPONDENCE`）<br>5. 阶段 A 不连续来源区间导致无法定界（`PHASE_A_MAPPING_UNPROVABLE`） |
| **4** | **`PASS`** | `0` | 同时满足第 7.2 节全部 8 项合取条件（$C_1 \land C_2 \land C_3 \land C_4 \land C_5 \land C_6 \land C_7 \land C_8$） |
