<p align="center"><img src="assets/icon.png" width="88" alt="随心副屏"></p>

# 随心副屏

把 Android 平板用作 Windows 11 的独立扩展屏。通过 USB 或同一局域网连接，把窗口拖到平板上，保留电脑原有的主屏和副屏。

**当前为特定设备上的开发版。** 已验证的组合为 Windows 11 x64、AMD Radeon RX 9070 和小米平板 5 Pro 12.4（22081281AC）。仓库提供源码和调试构建流程，尚无通用安装包。

[构建与验证](#构建与验证) · [连接平板](#连接平板) · [测试记录](docs/验证记录.md) · [开发指南](CONTRIBUTING.md) · [Apache-2.0](LICENSE)

## 主要功能

- **独立扩展屏**　支持 Windows 扩展模式。在显示设置中调整副屏位置时，采集会跟随新坐标。
- **无线连接**　首次用 USB 配对，之后自动查找已配对的平板。可暂停无线等待或手动填写 IP。
- **触控与托盘**　可按会话授权鼠标操作，支持登录自启、托盘提醒和断开后检查原桌面布局。
- **画面调度**　默认即时显示，可选均衡帧调度。按需开启性能诊断，查看采集、编码、传输和渲染统计。

| 档位 | 分辨率 | 目标帧率 | 目标码率 | 适用场景 |
| --- | --- | ---: | ---: | --- |
| 基础 | 1920 × 1200 | 30 FPS | 15 Mbps | 文档与聊天 |
| 流畅 | 1920 × 1200 | 60 FPS | 15 Mbps | 窗口拖动与滚动 |
| 高清 | 2560 × 1600 | 30 FPS | 30 Mbps | 小字号与高密度内容 |
| 高清＋ | 2560 × 1600 | 60 FPS | 30 Mbps | 优先分辨率的动态画面 |

目标帧率不保证持续达到。当前测试机高清＋无线短测约 37 FPS，主要受 GDI 复制耗时限制。重视流畅度时建议先试「流畅」。测试条件见[验证记录](docs/验证记录.md)。

## 构建与验证

使用 Windows PowerShell，在仓库根目录执行。准备 .NET 10 SDK x64、JDK 17、Android SDK Platform 36，配置 `JAVA_HOME` 和 `ANDROID_HOME`。仓库包含 Gradle Wrapper，首次构建可能需要联网下载依赖。

```powershell
.\tools\verify.ps1
```

该命令将 Windows 验证产物写入 `.driver-review/verify/`，运行帧统计、应答和触控模拟检查，并构建调试 APK。无需启用虚拟屏或连接平板。已还原依赖时可用 `-Offline`。

### 准备实际投屏

1. 在当前机器核对 [Windows 环境检查脚本](tools/check-win11.ps1)。发送端依赖具备 `h264_amf`、`vpp_amf` 的 FFmpeg。本机脚本按 WinGet 的 `Gyan.FFmpeg` 和 `Google.PlatformTools` 安装目录查找工具。
2. **核对虚拟显示驱动。** 当前脚本限定 MttVDD 26.12.3.103、设备实例 `ROOT\DISPLAY\0001` 和特定的高清配置文件哈希。驱动与配置未随仓库分发。其他电脑应先检查 [设备监护](tools/cycle-vdd.ps1) 和 [高清配置](tools/high-vdd.ps1)，不要直接套用本机设备编号或跳过身份校验。
3. 退出旧版程序后构建正常启动路径。平板启用 USB 调试，连接数据线并授权。下面的安装命令要求 `adb` 在 PATH 中，且只连接一台已授权的 USB 设备。

```powershell
dotnet build windows/DisplayProbe -c Release
dotnet build windows/Desktop -c Release
adb devices -l
adb -d install -r android/app/build/outputs/apk/debug/app-debug.apk
& ".\windows\Desktop\bin\Release\net10.0-windows\随心副屏.exe"
```

保留项目目录结构。桌面程序会从仓库根目录加载脚本和发送端。个人快捷方式不会随 Git 克隆。旧的两个 CMD 入口仅用于 USB。

## 连接平板

**USB**　连接并解锁平板，在电脑选择「USB 有线」和画质，点击「连接平板」。当前版本通过 ADB 和调试包的 `run-as` 建立会话，自动启动平板应用。

**首次无线配对**　两端接入可信局域网，保留 USB 线。在电脑选择「Wi-Fi 无线」，勾选「首次 / 重新配对」，点击连接，在平板上于 30 秒内确认。重新配对会替换原授权。

**后续无线连接**　打开平板应用并保持前台，在电脑点击连接即可。自动发现使用 UDP 38887，电脑主动连接平板 TCP 38888。若自动发现不可用，可手动输入平板显示的局域网 IP。不要将端口暴露到公网。

Windows 启用和停用虚拟显示器需要管理员权限。保持原主屏与扩展模式。切换画质前先断开，等待布局恢复。首次点击 × 可选择记住最小化到托盘，右键托盘图标可断开并退出。

### 触控手势

勾选「允许平板控制副屏鼠标（仅本次）」后，轻点为左键，长按为右键，单指移动为拖动，双指上下滑动为滚动。触控模式双指轻点唤出状态条，仅显示模式单指轻点唤出。平板与电脑共用系统鼠标。

## 实现与目录

当前实时链路使用 GDI 采集虚拟屏，AMD AMF 转换颜色并编码 H.264，经 TLS 传送到 Android MediaCodec 解码。GPU 直接采集仅保留在实验工具中。无线配对密钥由 Windows 当前用户 DPAPI 和 Android 应用私有目录分别保存。

| 路径 | 内容 |
| --- | --- |
| [windows/Desktop](windows/Desktop) | WPF 控制面板、托盘、自启和设备发现 |
| [windows/DisplayProbe](windows/DisplayProbe) | 布局校验、画面采集、编码、传输与触控 |
| [android/app](android/app) | Kotlin 客户端、配对、解码与帧调度 |
| [tools](tools) | 构建验证、投屏启动、驱动监护和对照测试 |
| [docs](docs) | [初始设计](docs/开发文档.md)、[性能方案](docs/投屏性能优化方案.md)及实测记录 |

## 常见问题

- **ADB 没有列出平板**　先检查数据线、USB 文件传输模式和调试授权。无线发现成功不能证明 USB 调试可用。
- **能看到平板但连不上**　检查平板是否在前台、是否暂停无线连接，以及局域网是否隔离设备。更换电脑或清除应用数据后需重新配对。
- **启动后提示布局变化**　核对扩展模式、主屏、驱动实例与分辨率。诊断时查看本地 `.driver-review/usb.log` 和 `cycle.log`，先脱敏再分享。
- **希望复测性能**　见[开发指南](CONTRIBUTING.md)。软件往返耗时包含回传开销，不能直接当作物理屏幕延迟。
