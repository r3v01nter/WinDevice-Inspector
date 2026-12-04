# TASK-0003｜Stage E 扩展版未完成项目与已知问题清单

## 一、待 Antigravity 与真机执行的验证缺口（严格保留 `Not run`）
1. **Stage E 实机构建与单测**：`E-T01` ~ `E-T05`（Windows 11 Release Build、28 项单元测试、单文件发布与实机 E01–E06 运行验证）。
2. **继承自 Stage D-R1 的 4 项物理/交互验收缺口（严禁伪装为已完成）**：
   - UAC 用户拒绝降级实机验收（`ERROR_CANCELLED 1223`）
   - 英文模式（`en-US`）物理 U 盘实机导出
   - 物理只读介质另存为弹窗实测
   - Process Monitor 零注册表/零系统盘写入捕获

## 二、受 Windows 平台/API 限制无法可靠读取的字段（如实留空/标 NotAvailable）
1. **E01 GPU**：不包含实时温度、功耗、电压、风扇转速传感器数据。
2. **E03 Display**：Per-Monitor DPI 缩放比例与 HDR 实时状态在未引入额外 DisplayConfig/DXGI 复杂链路前保守标记为 `NotAvailable`，绝不臆测。
3. **E06 Power**：台式机独立电源供应器（PSU）的品牌、额定功率、供电纹波与电压质量无法通过标准 Windows API 读取，报告明确注明不作推断。

## 三、后续阶段规划模块（当前明确标为 `NotExecuted`）
- **Stage F**：Ch07 存储与磁盘管理（`storage_disks`）、Ch09 网络配置（`network_diag`）。
- **Stage G**：Ch10 Windows 系统设置（`windows_settings`）、Ch12 Windows 安全（`windows_security`）、Ch13 系统错误与事件记录（`system_events`）。
