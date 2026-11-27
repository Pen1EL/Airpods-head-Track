# Changelog

## v1.4 — 顺滑度大修 / Smoothness overhaul

### Fixed
- **一顿一顿**: 输出改为 100Hz 定频插值，与耳机 ~45Hz 采样率解耦；增加 80ms 抖动缓冲
- **回中卡一下**: 死区 1.2° 归零（死区边界跳变造成可见卡顿）
- **归中冻结**: 采集新零点期间不再丢帧，新基准约 8 帧平滑过渡
- **转头视角拉到底**: 所有轴加 ±180° 角度回绕（yaw 跨 0 时数值跑到 ±358 导致饱和）
- **歪头方向反了**: 飞行曲线 RollGain 取反
- **开游戏掉帧**: 界面刷新 20Hz → 5Hz

### Added
- 自检结果写入日志（三行）+ 一行汇总 `测试模式 ✓ MagicAAP 驱动 ✓ AAP 接口 ✓`
- 缺组件时日志打印下载链接
- 【归中】按钮

### Changed
- 默认左右反转
- 标题与日志去掉型号硬编码（不再写死 Pro 3）

### Known issues
- 轻微传感器噪声抖动，可用平滑参数调
- 仅验证 AirPods Pro 3（A3065 / fw 91.34…）

## v1.3 — 首个正式版
- 中文界面 / 一键切换 English
- 三条实时指示条（yaw/pitch/roll）
- 欧卡·美卡 / X-Plane·MSFS·DCS / 原始 三种曲线
- 自动检测 + 一键安装 MagicAAP 驱动（SHA-256 校验）
- 动态端口，修复 4243 冲突闪退

## v1.5 — 四元数姿态解算 / Quaternion pose path

### Added
- **四元数通路（4244 JSON）**：优先使用桥接输出的 `quaternion`，pitch 由 `asin` 直接解出，
  不再从 `yprDegrees` 取，修掉「转头时视角自动低头」（欧拉角串轴）
- 自动回落：`[euler]` / `[quaternion]` 显示在底部状态行，500ms 内没有 JSON 就自动退回欧拉角
- **歪头反转**勾选框（两条通路的 roll 符号相反，交由用户定）

### Changed
- pitch 单独低通（α=0.25），压掉 `asin` 放大的传感器噪声；yaw 保持原始响应

### Known issues
- 仍有轻微抖动
- 仅验证 AirPods Pro 3
