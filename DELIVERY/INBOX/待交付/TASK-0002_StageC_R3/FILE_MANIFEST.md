# TASK-0002 Stage C-R3｜完整文件清单与 SHA-256 校验表

- **交付包名**：`TASK-0002_StageC_R3_Technical_Fix_Pack.zip`
- **目标分支**：`delivery/TASK-0002-StageC-R3`（基于 R2 `3d404cad470c31368542edd6ba8724e44d8e91d9` 创建，存放于 `DELIVERY/INBOX/待交付/TASK-0002_StageC_R3/`，完整保留 R1 与 R2 原目录）
- **核心文件数**：20 份（另附本清单与 `SHA256SUMS.txt`）

| 包内相对路径 | 字节数 | SHA-256 | 说明 |
| :--- | :---: | :--- | :--- |
| `README.md` | 2325 | `ed8cd95a9b8154250ebb886c8e0366ac34685310aa03afad4b2d78075df14fba` | R3 总览与定点修正导航 |
| `docs/01_产品需求基线.md` | 2155 | `352a96c00b7f5eafa16084fef22a5cf2525cb0c5e4cf94b1c69749103fe81df5` | 更新后产品需求基线（落地 R2-02 默认管理员权限与拒绝 UAC 降级策略） |
| `docs/02_技术可行性矩阵.md` | 2664 | `d82be580bf8fd566b1a6e37f87d374cc021209b5ed86883572652e2c0d29029a` | 技术可行性矩阵（R3 同步：权限策略与生命周期衔接） |
| `docs/03_Windows_API与数据来源清单.md` | 1862 | `7888d5c88fc660d0520025dc2c42249d3dd4ad4c69751ec4ae06b3331dafd040` | Windows 原生 API 与数据来源清单（R3 同步 R2-02 权限流） |
| `docs/04_旧架构影响评估.md` | 1611 | `834cf7f96848d7995fa8984dbf37230a4c98901c3ca1494b091acde014a097f5` | [沿用R2] 旧架构（R17 与 Stage B R4）影响评估 |
| `docs/05_新架构设计文档.md` | 5715 | `39e4cc7143b49ac3939752284a6711acfa79864dfc969bf2653b44a5486da71b` | 新版软件架构设计文档（落地 R2-02 默认提权降级与 R2-04 六维生命周期矩阵） |
| `docs/06_模块依赖图.mmd` | 3370 | `c42ba0e94bb8de9de099c23642cad72b618869554321e401b09ae4c9e70b396f` | [沿用R2] 6 源码 + 3 测试项目严格 DAG 依赖图 |
| `docs/07_数据模型设计.md` | 6526 | `9e09944e3cf795a4128242dd3e359d0942ff894b101f11b18ed4f49127df077c` | 无损不可变原始数据模型（R2-05）与事件零匹配语义模型（R2-03） |
| `docs/08_采集状态与错误模型.md` | 4519 | `cd9a5066644368bddd7b6b4591ffd242d6952008055727ab6d972a98b68931c9` | 修正后的多源原生错误映射与事件 6 态语义（R2-01 & R2-03） |
| `docs/10_安全与隐私设计.md` | 1034 | `86557231ae81176a91417cce7e2e3e0133d4410af0eced2df41a84bb79da0a44` | 安全与隐私设计（R3 同步 R2-02 与 R2-06） |
| `docs/11_测试与验收计划.md` | 1004 | `a36d286aa9336ab0ef491b2cf50f30d0f42f2c6b891c9f8addcd12ab309816cb` | [沿用R2] 统一 3 测试项目测试与验收计划 |
| `docs/12_分阶段开发路线图.md` | 3316 | `02d904bf6e8372c94e5c0cfb3f2b23dad749718d2d833193bc95a6a728ba8f15` | [沿用R2] Stage C–I 便携优先路线图 |
| `docs/13_风险和未决事项清单.md` | 1729 | `56b51d4f83872cb55399b2c323c9b0639c0d0944a8a6843395bc5b8e5c743f34` | [沿用R2] 风险、冲突与未决事项清单 |
| `docs/14_本轮完成回执.md` | 2149 | `bfda7b78d62291b741440e8914ceb3478d3fc6225aa8c2fc4013f068905b7633` | R3 完成回执、R2-01..R2-06 自检与 Not run 声明 |
| `docs/15_便携版发布方案.md` | 2329 | `2ea2a51aa3f7dac8ea7b498fcac52d59c595285b2a830ba68d1dc8dd18e669e2` | [沿用R2] U 盘便携版发布方案 |
| `docs/16_便携运行与临时文件行为说明.md` | 4241 | `a9f1d2accc86c52e03ae4dac6caa39f7cc42ff680d990fc74ec905c62c96255c` | [沿用R2] 便携运行与临时文件行为说明 |
| `docs/17_StageD_便携基础程序验收标准.md` | 2059 | `5b0204fa89af75d1febd5e9be667c8c1f2350fff27eb87d6309c1c93a452c3a6` | Stage D 便携基础程序验收标准（R3 同步 R2-02 与 R2-06） |
| `docs/18_便携版运行测试矩阵.md` | 2350 | `68101a211503bd8022cc6b13882250fccbab7b90d9221f8964036219bb63f273` | 便携版运行测试矩阵（R3 同步 R2-02、R2-04 与 R2-06） |
| `docs/20_R2到R3_新旧差异清单.md` | 2798 | `7fc6ae5c80b25b52cbbaffdad59468f1fd0ef14bd244c37ced39fba9a9251a34` | R3 新增：R2 到 R3 定点技术差异清单 |
| `templates/09_TXT报告模板.txt` | 11345 | `fe1c7767e14c8d67098951def76aad5e69995175aebe26c1179b45b213cf660d` | 双语 TXT 模板（R2-03 零匹配修正为 Success + MatchedCount=0，保持 UTF-8 BOM + CRLF） |
