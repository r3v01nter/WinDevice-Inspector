# TASK-0002 Stage C-R2｜完整文件清单与 SHA-256 校验表

- **交付包名**：`TASK-0002_StageC_R2_Architecture_and_Portable_Pack.zip`
- **目标分支**：`delivery/TASK-0002-StageC-R2`（基于 R1 `19ecb8000e857698d909ff5666d103eaca806699` 创建，存放于 `DELIVERY/INBOX/待交付/TASK-0002_StageC_R2/`，不覆盖 R1 `TASK-0002_StageC/`）
- **核心交付文件总数**：20 份（另附本清单与 `SHA256SUMS.txt`）

| 包内相对路径 | 字节数 | SHA-256 | 说明 |
| :--- | :---: | :--- | :--- |
| `README.md` | 3754 | `2810392084c251989878707e057f6792d7a1369d514e3421495e107d10b21e66` | R2 总览与目录导航 |
| `docs/01_产品需求基线.md` | 2779 | `b615c49b008d9a363e42a81abebde1267af7bcca426d5a383704961dc7d798c3` | 更新后产品需求基线（便携首发 + VPN 最多5条/7天） |
| `docs/02_技术可行性矩阵.md` | 2784 | `8de885346a228fee7be08811c8352ba1c462210114b4156c310259353f14e6b8` | 更新后技术可行性矩阵（含便携单文件评估） |
| `docs/03_Windows_API与数据来源清单.md` | 1773 | `fd7427951f58031f5f0c71d66246d3a766adf75836111924c76abd2625c6c3a0` | Windows 原生 API 与数据来源清单（R2 同步） |
| `docs/04_旧架构影响评估.md` | 1611 | `834cf7f96848d7995fa8984dbf37230a4c98901c3ca1494b091acde014a097f5` | 旧架构影响评估（R2 同步） |
| `docs/05_新架构设计文档.md` | 4727 | `ce8c95ecd84bc77e7aeb4b407569e5f2e90a4b425d46585fcd72430ec4074151` | 新版软件架构设计文档（统一6源码+3测试、精确Windows支持分级） |
| `docs/06_模块依赖图.mmd` | 3370 | `c42ba0e94bb8de9de099c23642cad72b618869554321e401b09ae4c9e70b396f` | R2 更新版 Mermaid 依赖图（6 源码 + 3 测试项目） |
| `docs/07_数据模型设计.md` | 4591 | `927507393043152fa8ccbe720e36cd0fea6e5e72f6d77d45f7d666e7a0081685` | 无损原始数据模型（R1-05）与 VPN 5条/7天分离策略（R1-02） |
| `docs/08_采集状态与错误模型.md` | 3125 | `a6f1f8f22038f8bd826d209a5dae64aab9deda75e9188976c5eba8d3de8b59c0` | 多源原生权限错误映射模型（R1-06） |
| `docs/10_安全与隐私设计.md` | 908 | `88a0a5b25e09b8642b73f79fec2c269805f82823f5fc775d12e0dfc53aa3dd5e` | 安全与隐私设计（R2 同步） |
| `docs/11_测试与验收计划.md` | 1004 | `a36d286aa9336ab0ef491b2cf50f30d0f42f2c6b891c9f8addcd12ab309816cb` | 测试与验收计划（统一 3 测试项目） |
| `docs/12_分阶段开发路线图.md` | 3316 | `02d904bf6e8372c94e5c0cfb3f2b23dad749718d2d833193bc95a6a728ba8f15` | R2 更新版 Stage C–I 路线图（便携基础能力提前至 Stage D） |
| `docs/13_风险和未决事项清单.md` | 1729 | `56b51d4f83872cb55399b2c323c9b0639c0d0944a8a6843395bc5b8e5c743f34` | 风险与未决事项清单（R2 更新） |
| `docs/14_本轮完成回执.md` | 2695 | `63df8b6c033162c3bfb9454bcea7764479a7dd8c2a11ac880a5f0205afb1aebe` | R2 完成回执、R1-01..R1-08 自检与 Not run 声明 |
| `docs/15_便携版发布方案.md` | 2329 | `2ea2a51aa3f7dac8ea7b498fcac52d59c595285b2a830ba68d1dc8dd18e669e2` | R2 新增：U 盘便携版发布方案 |
| `docs/16_便携运行与临时文件行为说明.md` | 4241 | `a9f1d2accc86c52e03ae4dac6caa39f7cc42ff680d990fc74ec905c62c96255c` | R2 新增：便携运行与临时文件行为说明（深度回应 R1-08） |
| `docs/17_StageD_便携基础程序验收标准.md` | 2175 | `0333dee089aca1beb2bd756b2c62f1347e84dd434c533532a27b0a1e65fd7352` | R2 新增：Stage D 便携基础程序验收标准 |
| `docs/18_便携版运行测试矩阵.md` | 2320 | `51dc8b4e44fd6ddfcddb5eeee2483ff8d25c2fd606ac5ae03028d6d286107f16` | R2 新增：便携版运行测试矩阵 |
| `docs/19_R1到R2_新旧差异清单.md` | 3253 | `a07b566c518ba830efb5aa82221ce6616ceda032cf294144d445eb8792a424e6` | R2 新增：R1 到 R2 逐项新旧差异清单 |
| `templates/09_TXT报告模板.txt` | 11287 | `eafce3be8b2a7f127f3ac85962e1a95e9c5073bda4a377290af5ccc41afce9a5` | 正式双语 TXT 报告模板（R1-03 醒目虚构声明 + UTF-8 BOM + CRLF + 14 章） |
