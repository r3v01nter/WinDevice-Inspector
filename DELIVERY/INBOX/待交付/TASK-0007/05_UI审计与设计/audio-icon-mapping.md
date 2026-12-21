# 经典 Windows 设备管理器音频图标映射说明（WP-09）

- **分类逻辑**：`src/WinDeviceInspector.Core/Classification/AudioPageOrganizer.cs` -> `ClassifyEndpointIconKind`
- **原生图标加载**：`src/WinDeviceInspector.App/Helpers/NativeSystemIconProvider.cs` -> `GetAudioIcon(AudioIconKind)`
- **System32 宿主实测可用图标来源**：`mmres.dll`（18 个图标组）、`ddores.dll`（151 个图标组）、`setupapi.dll`（62 个图标组）、`imageres.dll`（369 个图标组），均带安全回退。

| `AudioIconKind` | 匹配规则摘要 | 系统 DLL 来源 | 单元测试覆盖 |
|---|---|---|---|
| `BluetoothAudio` | Bluetooth / Hands-Free / A2DP / 蓝牙 / BTH | `ddores.dll` / `mmres.dll` | 已覆盖 |
| `Headphones` | Headphone / Headset / Earphone / Earbud / AirPods / 耳机 / 耳麦 / 头戴（优先于 DisplayAudio） | `mmres.dll` | 已覆盖（含 Sony WH-1000XM5 用例） |
| `DisplayAudio` | HDMI / DisplayPort / `(DP)` / `DP Audio` / NVIDIA/AMD High Definition / Display Audio | `mmres.dll` / `ddores.dll` | 已覆盖 |
| `LineIn` | Line In / Stereo Mix / Aux / 线路输入 | `mmres.dll` | 已覆盖 |
| `Microphone` | Microphone / Mic / 麦克风 / 话筒 / 阵列 | `mmres.dll` | 已覆盖 |
| `Speakers` | Speaker / Soundbar / 扬声器 / 音箱 / Realtek(R) Audio / HECATE | `mmres.dll` | 已覆盖 |
| `UsbAudio` | USB | `setupapi.dll` / `mmres.dll` | 已覆盖 |
| `GenericPlayback` / `GenericRecording` / `UnknownAudio` | 按 `Render` / `Capture` / 未知回退 | `mmres.dll` / `setupapi.dll` | 已覆盖 |
