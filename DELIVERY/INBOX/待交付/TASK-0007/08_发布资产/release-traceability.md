# Release 资产与 Tag/Commit/Build 追溯表

## 1. 当前 RC3 发布信息（TASK-0007）

- **Pre-release Tag**：`v1.2.0-rc3`
- **Release 页面**：`https://github.com/r3v01nter/WinDevice-Inspector/releases/tag/v1.2.0-rc3`
- **Target Commit SHA**：`60e899e0bdb435a7dcd1db47f519389d806034af`
- **IsPrerelease**：`true`

| 资产文件名 | 大小 (Bytes) | 本地 / GitHub Digest SHA-256 |
|---|---|---|
| `WinDeviceInspector.exe` | `141,457,956` | `5832761cbe9d405fd746a728cdbf7f816b72d52664db33dd1ef8c8fa4aede2c1` |
| `WinDeviceInspector-v1.2.0-rc3-win-x64-portable.zip` | `59,476,562` | `c723c3ee5e73cb9102e78f56b0966a5a70dafbb27b4062e5f9c421cbf496c0c5` |
| `SHA256SUMS.txt` | `208` | `d0c0c41b2db308ddb830387d97ba96947279dd7e7cdbf9300441e9abbb28b836` |

## 2. WP-01 历史 Tag 追溯核查记录

- 经核查，历史预发布标签 `v1.2.0-rc2` 指向文档提交 `e2bc44ba767e071e96be37de3b52f07685dfec29`，而非代码实现提交 `cb33bd4`。
- 按不可改写历史与不强推原则，保留 `v1.2.0-rc2` 原状；本轮新建 `v1.2.0-rc3` 精确指向代码实现提交 `60e899e0bdb435a7dcd1db47f519389d806034af`。
