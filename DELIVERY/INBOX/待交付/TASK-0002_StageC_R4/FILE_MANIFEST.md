# TASK-0002 Stage C-R4｜完整文件清单与 SHA-256 校验表

- **交付包名**：`TASK-0002_StageC_R4_Final_Fix_Pack.zip`
- **目标分支**：`delivery/TASK-0002-StageC-R4`（基于 R3 `42013ec3a2aea693bbc3f383bb3b67f4b4b031e6` 创建，存放于 `DELIVERY/INBOX/待交付/TASK-0002_StageC_R4/`，完整保留 R1/R2/R3 原目录）
- **核心文件数**：20 份（另附本清单与 `SHA256SUMS.txt`）

| 包内相对路径 | 字节数 | SHA-256 | 说明 |
| :--- | :---: | :--- | :--- |
| `README.md` | 2231 | `14364972ee4ab80497a545af0ade71e0dd71ca158a1316339f07b7fc0f244116` | R4 总览与 5 项最终定点修正导航 |
| `docs/01_产品需求基线.md` | 2155 | `352a96c00b7f5eafa16084fef22a5cf2525cb0c5e4cf94b1c69749103fe81df5` | [沿用R3] 产品需求基线（便携首发 + 默认主动提权降级） |
| `docs/02_技术可行性矩阵.md` | 3063 | `75dc52cf800cbab434e962f5c1810afb13068e46b2e5e33d10ab610bb4f6bc05` | 技术可行性矩阵（R4 同步：26H2 .NET 10 标当前无法确认、ArgumentList 提权） |
| `docs/03_Windows_API与数据来源清单.md` | 2245 | `299ac1b4d2c4a413e4b5ecbbce77b9199fca9c5408e4b4e6a743f3f8ef856437` | Windows 原生 API 与数据来源清单（R4 同步 R3-01） |
| `docs/04_旧架构影响评估.md` | 1611 | `834cf7f96848d7995fa8984dbf37230a4c98901c3ca1494b091acde014a097f5` | [沿用R3] 旧架构（R17 与 Stage B R4）影响评估 |
| `docs/05_新架构设计文档.md` | 10518 | `2385c6026dee7074960593cb8de8137d4160e5b5e9cd719b24dfecdb202df841` | 新版软件架构设计文档（落地 R3-01 ArgumentList 提权与 R3-03/R3-05 生命周期矩阵） |
| `docs/06_模块依赖图.mmd` | 3370 | `c42ba0e94bb8de9de099c23642cad72b618869554321e401b09ae4c9e70b396f` | [沿用R3] 6 源码 + 3 测试项目严格 DAG 依赖图 |
| `docs/07_数据模型设计.md` | 7116 | `9e30ea1bef62ff032dc2d2e3e5fe223f2af9f9b7579596436559e97941552ac3` | 强化原始字段可用性模型（R3-04 机器可读不可用原因与四态边界区分） |
| `docs/08_采集状态与错误模型.md` | 4313 | `5216213b8f500045c784cc0cfe4bd22c28fb425376596e2e5f094d06846ab648` | 修正后的多源原生错误映射（R3-02 真实 EventLogException 体系与权威来源） |
| `docs/10_安全与隐私设计.md` | 1034 | `86557231ae81176a91417cce7e2e3e0133d4410af0eced2df41a84bb79da0a44` | [沿用R3] 安全与隐私设计 |
| `docs/11_测试与验收计划.md` | 1004 | `a36d286aa9336ab0ef491b2cf50f30d0f42f2c6b891c9f8addcd12ab309816cb` | [沿用R3] 统一 3 测试项目测试与验收计划 |
| `docs/12_分阶段开发路线图.md` | 3316 | `02d904bf6e8372c94e5c0cfb3f2b23dad749718d2d833193bc95a6a728ba8f15` | [沿用R3] Stage C–I 便携优先路线图 |
| `docs/13_风险和未决事项清单.md` | 1729 | `56b51d4f83872cb55399b2c323c9b0639c0d0944a8a6843395bc5b8e5c743f34` | [沿用R3] 风险、冲突与未决事项清单 |
| `docs/14_本轮完成回执.md` | 1897 | `54d6d2d34acc24bee3f9f12138e399bd7e26b15a13faf3684441add68f442b19` | R4 完成回执、R3-01..R3-05 自检与 Not run 声明 |
| `docs/15_便携版发布方案.md` | 2329 | `2ea2a51aa3f7dac8ea7b498fcac52d59c595285b2a830ba68d1dc8dd18e669e2` | [沿用R3] U 盘便携版发布方案 |
| `docs/16_便携运行与临时文件行为说明.md` | 4241 | `a9f1d2accc86c52e03ae4dac6caa39f7cc42ff680d990fc74ec905c62c96255c` | [沿用R3] 便携运行与临时文件行为说明 |
| `docs/17_StageD_便携基础程序验收标准.md` | 2059 | `5b0204fa89af75d1febd5e9be667c8c1f2350fff27eb87d6309c1c93a452c3a6` | [沿用R3] Stage D 便携基础程序验收标准 |
| `docs/18_便携版运行测试矩阵.md` | 2551 | `4641482e9045b9306f8fc2e6db42c38a0886c1f56ded4cd9d21f0cc8f4a725b3` | 便携版运行测试矩阵（R4 同步 R3-01/R3-03/R3-05） |
| `docs/21_R3到R4_新旧差异清单.md` | 2846 | `113be40fbf9dfa1f294ae860c2211d0a30c7297c7a295b4fedf8d26b0f7a82b2` | R4 新增：R3 到 R4 最终定点差异清单 |
| `templates/09_TXT报告模板.txt` | 11345 | `fe1c7767e14c8d67098951def76aad5e69995175aebe26c1179b45b213cf660d` | [沿用R3] 双语 14 章 TXT 模板（UTF-8 BOM + CRLF + 零匹配 Success） |
