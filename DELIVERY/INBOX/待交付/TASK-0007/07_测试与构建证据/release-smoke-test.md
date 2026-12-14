# RC3 单文件便携版冒烟验证记录

- **测试产物**：`WinDeviceInspector.exe`（`141,457,956` bytes）
- **SHA-256**：`5832761cbe9d405fd746a728cdbf7f816b72d52664db33dd1ef8c8fa4aede2c1`
- **对应源码提交**：`60e899e0bdb435a7dcd1db47f519389d806034af`
- **启动命令**：`WinDeviceInspector.exe --no-auto-elevate --portable-root <temp>`
- **观测结果**：
  - `SMOKE_ALIVE=True`
  - `EXIT=RUNNING`（3 秒观测期内未崩溃退出）
  - `HWND=1901604`（成功创建 WPF 主窗口句柄）
- **说明**：冒烟验证仅证明单文件自包含 EXE 可正常解压启动并创建主窗口；完整交互扫描与 16 页 UI 视觉截图仍待桌面验收。
