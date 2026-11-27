# AirPods Head Tracker for OpenTrack

Use AirPods as a real head tracker on **Windows** and feed **OpenTrack**.
Tested end-to-end on **AirPods Pro 3 (A3065, fw 91.34...)** at 45-50 Hz.

一个把 AirPods 变成 Windows 头瞄、喂给 OpenTrack 的小工具。中文说明在下方。

---

## Why this exists

Apple's head tracking runs over a private Bluetooth Classic L2CAP channel (PSM 0x1001)
that Windows does not expose to user-mode apps. Projects like
[aap-head-tracker](https://github.com/FIocker/aap-head-tracker) can decode the packets but
need the driver plumbing; [sony-head-tracker](https://github.com/NicholasSlattery/sony-head-tracker)
solved the same problem for Sony headsets over HID.

This project is the missing **glue + GUI**:

```
AirPods --AAP/L2CAP--> MagicAAP driver --> aap-head-tracker --UDP--> THIS APP --UDP 4242--> OpenTrack
```

It adds environment self-check, one-click driver install, the warm-up handshake that
AirPods Pro 3 needs, per-game response curves, a live yaw/pitch/roll indicator, and
one-click recentering.

## Tested devices

| Device | Model | Status |
|---|---|---|
| AirPods Pro 3 | A3065 / fw 91.34... | **works, 45-50 Hz** (verified by the author of this repo) |
| AirPods Max 2 | A3454 / fw 8E258 | works (verified by the aap-head-tracker author) |
| AirPods Pro 1/2, AirPods 3/4, Max 1 | - | untested, likely the same packet family |

Not a guarantee. If your model does not stream, open an issue with a `.hexlog` capture.

## Requirements

- Windows 10 1809+ / Windows 11, x64
- Bluetooth adapter with **Classic** support (BLE-only dongles will not work)
- OpenTrack: https://github.com/opentrack/opentrack/releases/latest
- **Installing a third-party UNSIGNED kernel driver and enabling Windows test mode is required.**
  This lowers system security. Your call.

## Quick start

1. Wear both AirPods, play some audio, turn iPhone Bluetooth off.
2. Run `AirPodsTracker.exe` (download from Releases).
3. `Check` -> all three rows must be `OK`.
4. `Install driver` -> accept UAC -> **Restart** (not shut down; Fast Startup skips test mode).
5. After reboot press `Start tracking`; OpenTrack: input `UDP over network`, port `4242`.
6. Face forward ~0.5 s to auto-center, or press `Center` any time.

## Curves

| Profile | Yaw | Pitch | Roll | Smoothing |
|---|---|---|---|---|
| ETS2 / ATS | +-85 deg (tanh, 1.35x near centre) | +-25 deg | off | 0.55 |
| X-Plane / MSFS / DCS | +-180 deg | +-85 deg | +-45 deg | 0.75 |
| raw | identity + auto-center only | | | 1.0 |

## Build

```powershell
cd src
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o ..\dist
```

The bundled bridge `payload/aap-headtracker.exe` is a self-contained publish of
[aap-head-tracker](https://github.com/FIocker/aap-head-tracker) (GPL-3.0).

## License

GPL-3.0. See `LICENSE` and `THIRD-PARTY-NOTICES.md`.

## 中文

### 这是什么

把 AirPods 的头姿转成 OpenTrack 能吃的 UDP 姿态数据（127.0.0.1:4242）。

- **自检**：Windows 测试模式 / MagicAAP 驱动 / AAP 接口，三项一眼看清
- **一键装驱动**：从 magicpods.app 官方地址下载 + SHA-256 校验 + 自动提权安装
- **预热握手**：Pro 3 必须先发旧版 AAP 起包打开头部跟踪，DEVMOTION6 才出数据
- **曲线**：欧卡/美卡、X-Plane/MSFS/DCS、原始
- **指示条**：yaw 蓝 / pitch 橙 / roll 紫，中间零点，实时跟随
- **归中**：一键重新标定，朝正前方 0.5 秒
- **反转**：默认左右已反（多数人是这个方向），取消勾选即恢复

### 用法

1. 戴上两只耳机、放点声音、**关掉 iPhone 蓝牙**
2. 跑 `AirPodsTracker.exe` -> 【一键检查】看三项是否全绿
3. 不绿点【安装驱动】，装完**重启**（不是关机再开机）
4. 选曲线 ->【开始跟踪】-> OpenTrack 里选 `UDP over network` + 端口 `4242`

### 注意

- 驱动是**第三方未签名内核驱动**，需要关闭 Secure Boot / 进入测试模式
- 耳机摘下就停流；反复点【开始跟踪】会把 AAP 会话搞哑（放回充电盒重连）
- 只管姿态，不管音频；音频照常走系统蓝牙

### 已测试

| 设备 | 型号 | 状态 |
|---|---|---|
| AirPods Pro 3 | A3065 / 91.34... | **可用 45~50Hz（本项目实测）** |
| AirPods Max 2 | A3454 / 8E258 | 可用（aap-head-tracker 作者验证） |
| Pro 1/2、AirPods 3/4、Max 1 | - | 未验证 |

---

## 常见问题 / Troubleshooting

### 转头一顿一顿 / Juddery tracking

**最常见原因是蓝牙带宽，不是软件。** A2DP 音频与 AAP 姿态数据共用同一条 Bluetooth
Classic 链路；用 AirPods 放音乐时姿态包被挤压成批到达，视角就会顿。

- ✅ 头瞄期间把 Windows 输出切到别的设备（扬声器/显示器）
- ✅ AirPods 保持「连着但不放音」即可
- ❌ 不要让任何程序用 AirPods 麦克风（切 HFP/SCO 更糟）
- ❌ 关掉 iPhone 蓝牙（多点连接抢占）

一句话总结：**耳机芯片同时承担音频解码和姿态上报，音频一开就把带宽和算力吃满，
姿态上报就慢了。**

### 声音突然变小变糊

Windows 切到了 HFP 通话模式。输出选「耳机 (AirPods Pro)」而非 `Hands-Free`；
输入改独立麦克风；控制面板→声音→通信→「不执行任何操作」。

### 接口可打开但 Hz = 0

AAP 会话被搞哑。恢复：耳机放回盒 → **合盖等 10 秒** → 取出戴上 → 确认出声 →
重新开始跟踪。**不要反复点开始/停止**，那正是搞哑它的原因。

### Code 39 / Code 52

都需要**真正的重启**（关机再开无效，快速启动会跳过测试模式）。

### 视角往下拉 / 自动低头

欧拉角在大角度下的串轴（yaw 渗进 pitch），上游 `ypr` 转换的固有缺陷。
临时：OpenTrack 里把 pitch 曲线拉平。彻底修复需改四元数（v1.5 计划）。
