# 随心副屏 · Windows 11 开工指南

当前已有 Windows 探针与 Android USB 调试版，本机专用启动说明见下方。尚无正式安装包。先读本页，再读 [开发文档](docs/开发文档.md)。把整个文件夹解压到普通用户可写的目录，例如 D:\Projects\SuixinDisplay，用 Windows 版 Codex 打开该目录。不要在压缩包中运行。

## 登录自启与后台检测

在控制面板勾选「登录 Windows 后启动到托盘，自动检测已配对平板」，取消勾选即可关闭。仅为当前用户设置登录项。登录后不弹窗，双击托盘图标或再次打开快捷方式即可显示面板。首次点 × 可选择「最小化到托盘」或「断开并退出」。只有最小化会被记住，以后点 × 将保留投屏和后台检测。右键托盘图标选择「断开并退出」可退出程序。

平板需在前台打开应用，已配对时自动等待无线连接。电脑空闲时约每 10 秒检测一次，仅验证配对设备的局域网应答。发现后查看托盘通知或面板，点击通知可打开无线连接界面，仍需点击「连接平板」。通知可能受 Windows 勿扰模式影响。投屏期间暂停检测。

## Wi-Fi 扩展屏试用

1. 在可信局域网中打开平板的随心副屏，已配对时会在 Wi-Fi 地址的 TCP 38888 自动等待，可点「暂停无线连接」。
2. 打开电脑的「随心副屏」，勾选「使用 Wi-Fi 无线扩展」，默认自动发现已配对的平板，无需填写 IP。若局域网隔离广播，勾选「手动 IP」并输入平板显示的地址。首次配对或密钥丢失时接 USB 线并勾选「首次或重新配对」，电脑点击连接后平板会弹出配对请求，请在 30 秒内确认。取消或超时保留原配对，后续连接不再询问。
3. 点击「连接平板」，双向认证后确认虚拟屏管理员提示。以后可拔线使用，无需重新配对。自动模式每次连接都会查找最新地址。断开后等待原桌面恢复。

电脑主动连接，无需 Windows 入站规则。两端用 USB 交换配对密钥，电脑用当前用户 DPAPI 保护，平板存放在应用私有目录。每次以 TLS 证书和随机挑战进行双向 HMAC 验证。重新配对会覆盖旧密钥。仅在可信网络使用。等待期间，平板在 UDP 38887 响应已认证的局域网发现请求。断线需手动重连。允许调整屏幕位置，请保持扩展模式、原主屏和分辨率。

## V2.1 USB 触控试用

在「随心副屏」窗口中勾选「仅本次允许平板控制副屏鼠标」，再连接平板。仅当前会话启用，结束后自动取消勾选。控制使用电脑的系统鼠标，拖动时请避免同时操作实体鼠标。单击为左键，长按为右键，单指移动为拖动，双指上下滑动为滚动。轻点状态条断开。状态条隐藏时，触控模式双指轻点唤出，仅显示模式单指轻点唤出。旧脚本仍默认仅显示。无线触控待实测。

## 一期 USB 桌面客户端

双击根目录「随心副屏」快捷方式，连接并解锁平板，选择画质后点击「连接平板」。确认 Windows 管理员提示。连接成功后，下次打开自动选中最后一次成功连接的画质。窗口最小化后可双击托盘图标恢复。点击「断开连接」或右键托盘图标选择「断开并退出」，等待程序核对桌面布局。可用「显示设置」查看副屏位置。

该快捷方式用于当前电脑，目标是 windows/Desktop/bin/Release/net10.0-windows/随心副屏.exe。重新构建请运行 dotnet build windows/Desktop -c Release，并保留原有 DisplayProbe、工具脚本和驱动配置。无线投屏与触摸交互统一排入二期，以下原始设计中的对应步骤不属于一期验收。

## 本机 USB 画质选择

双击「选择投屏画质.cmd」，选择基础、流畅、高清或高清＋，再点击启动。原「启动USB副屏.cmd」保留 1920×1200 30 fps。平板顶部显示解码器回报的近期渲染速率。切换画质前请先断开。高清模式会在启用驱动前暂时修改专用 XML，退出后监护脚本恢复原文件，若检测到其他修改则不覆盖。

## V0.2 本机 USB 试用

保持当前双屏布局，连接并解锁已授权的小米平板。在根目录双击「启动USB副屏.cmd」，确认 Windows 管理员提示。平板自动打开后，按启动窗口显示的方向拖动窗口。当前虚拟屏在主屏左侧，可从主屏左边缘中部拖过去。连接期间更改排列会停止采集，重新启动即可使用新位置。点击平板顶部「点此断开」结束。请保留电脑端命令窗口，等待提示布局一致。若连接意外中断，独立监护在应答过期后尝试禁用本次专用虚拟设备。

本机依赖现有 Release 输出、Gyan.FFmpeg、Google.PlatformTools、MttVDD 26.12.3.103 和已安装的调试 APK。限定当前虚拟设备实例和两种已测分辨率，不用于换机。使用 adb run-as 写入一次性认证信息，仅限调试包。Windows 使用动态回环端口，平板从 38888 起选择空闲端口，临时 TLS 证书固定及随机凭据只在本次会话有效。USB 原型采用简化的长度前缀协议，无线连接方式见页首。

重新编译时使用 .NET 10 Release 和 Android 36 SDK，Android 工程位于 android，设置 JAVA_HOME 为 JDK 17、ANDROID_HOME 为项目下 .android-tools 后在 android 运行 gradlew.bat assembleDebug。以下为初始设计指南，已完成的环境安装请勿重复。

## 直接交给 Windows 上的 Codex

> 阅读 README.md 和 docs/开发文档.md。按本页执行 V0.0，先检查环境，记录缺失工具，再创建并构建 Windows 探针。全程中文，保留已有文件。V0.1 先验证虚拟屏及采集，记录每步实际输出、错误码和恢复结果。安装驱动前说明来源、签名、控制接口及卸载步骤，取得确认。不关闭安全功能，不改已有实体主屏。没有平板或驱动时继续做本地采集与编码自测，未测试项明确标记。不要把镜像通过记作扩展通过。

## V0.0　不接平板也能完成

1. 使用本机交互式桌面，先不使用远程桌面。用普通权限 PowerShell 在项目根目录运行下列命令。脚本仅查询，不安装驱动、不更改显示设置。系统策略阻止脚本时直接查看源码，逐项运行其中的查询，保留原执行策略。

```powershell
.\tools\check-win11.ps1
```

2. 对照结果记录 Windows 11 x64 版本、显卡与驱动、已连接显示器。.NET SDK 列表应有 10.0.x。Unavailable 表示查询失败或工具未找到，先核实安装位置。端口项为空通常表示空闲，出现进程号时不要结束其他程序。对外分享日志前去掉个人路径。
3. 装缺少的 [Git](https://git-scm.com/download/win) 和 [.NET 10 SDK x64](https://dotnet.microsoft.com/download/dotnet/10)，重开终端。使用命令行即可创建 WPF 项目。需要 IDE 时选择支持 .NET 10 的 [Visual Studio](https://visualstudio.microsoft.com/downloads/) 和“.NET 桌面开发”。需要原生 C++ 桥接时再加 C++ 桌面开发和 Windows SDK。首版不编写驱动，无需 WDK。
4. 仅首次在空目录执行创建命令。已有项目直接构建。首次还原依赖通常需要联网，离线要求适用于最终安装包。

```powershell
dotnet --version
dotnet new wpf -n DisplayProbe -o windows/DisplayProbe -f net10.0
dotnet build windows/DisplayProbe/DisplayProbe.csproj -c Debug -p:PlatformTarget=x64
dotnet run --project windows/DisplayProbe/DisplayProbe.csproj --no-build
```

5. 空白窗口只证明工具链可用。随后实现中文“刷新设备、预览指定输出、停止、导出报告”。用 QueryDisplayConfig 列活动路径，关联 GDI 显示名、适配器 LUID、目标 ID 和桌面坐标。枚举 DXGI 输出，先用实体屏验证实时预览。枚举 H.264 硬件编码器，用合成移动图案做 30 秒试编码，记录实际编码器、输入格式、帧率、失败 HRESULT。仅枚举成功不能判为可用。

## V0.1　能否真正扩展桌面

- 候选来自 [Virtual Display Driver 发布页](https://github.com/VirtualDrivers/Virtual-Display-Driver/releases)。尚未选定版本。记录来源、版本、发布包散列、驱动目录文件签名、发布者、许可证、增删单个输出的公开接口及卸载入口。管理程序签名不能替代驱动签名。无自动化接口时只做手动原型，单独标记自动管理和再分发未通过。微软样例仅用于理解接口。
- 安装前保存原布局及显示设置截图，保持实体屏为主屏，准备厂商卸载步骤。先实现 30 秒未确认自动撤销新增输出。若界面不可见，用 Win+P 选择“仅电脑屏幕”尝试恢复可见桌面，再按原记录还原布局，禁止批量禁用显示适配器。
- 先以 1920×1200、60 Hz 建立扩展屏，主屏显示 A、副屏显示移动的 B。预览必须只有 B。按 [DXGI 创建规则](https://learn.microsoft.com/en-us/windows/win32/api/dxgi1_2/nf-dxgi1_2-idxgioutput1-duplicateoutput) 在目标输出所属适配器创建设备。无法枚举或复制时用 Windows Graphics Capture 选择副屏复测。
- 比较采集与编码适配器。跨适配器先用小分辨率读回、转换 NV12 再上传，验证正确性并记录复制成本，再优化共享纹理。同一适配器优先尝试 GPU 内传递。核实编码数据可解码且显示 B，再试 2560×1600。停止与恢复循环 10 次，另测异常退出。无残留才算通过。
- 若没有可用驱动，保留镜像验证和合成帧传输，记录阻塞原因。不承诺扩展或一键安装已完成。

## V0.2　接入小米平板

安装 [Android Studio](https://developer.android.com/studio)，通过 SDK 管理器安装当前稳定 SDK、Build Tools 和 Platform-Tools。使用自带 JDK 及匹配的 Gradle Wrapper。新建 Kotlin Compose 项目到 android，最低 API 26，记录实际构建版本。声明 INTERNET 权限。先验证本地视频解码和 Surface 重建，再接网络。

```powershell
# SDK 自定义路径时替换下一行
$adb = "$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe"
& $adb devices -l
# 将下一行替换为列表中状态为 device 的 USB 设备标识
$serial = '替换为实际标识'
& $adb -s $serial reverse --list
```

无设备先查数据线和 Windows 设备管理器，unauthorized 时解锁平板确认调试授权。以下仅在电脑探针已监听回环 TCP 38888、应用未自动建立映射时运行。不要覆盖已有映射。

```powershell
& $adb -s $serial reverse --no-rebind tcp:38888 tcp:38888
```

平板连接 127.0.0.1:38888，先测双向应答，再测认证后传输合成帧和副屏。关闭无线重复验证。仅当本次手动创建成功且映射仍归本次测试时，用下列命令清理。

```powershell
& $adb -s $serial reverse --remove tcp:38888
```

拔线后用局域网地址独立复测无线。只在可信专用网络启用服务。先手输地址再测试自动发现。每阶段在 docs/验证记录.md 追加日期、硬件和软件版本、操作、预期、实测、错误码、恢复状态、结论。不要记录设备序列号或密钥。

## 本机探针使用说明

已实现 windows/DisplayProbe。需要 .NET 10 x64 桌面运行时和带 ddagrab、h264_amf 的 FFmpeg（本机使用 winget 的 Gyan.FFmpeg 9.1）。编译与自动自测命令如下。

```powershell
dotnet build windows/DisplayProbe -c Release
dotnet windows/DisplayProbe/bin/Release/net10.0-windows/DisplayProbe.dll --self-test
```

自测会覆盖程序目录的 self-test.txt，含帧统计 pipeToPacket 配对自检（可单独用 --stats-test 运行）。去掉 --self-test 打开中文界面。选择一个输出，点击“预览屏幕”，再点“停止”切换输出。预览窗口放在另一块屏幕可避免画面嵌套。预览为 800×480 画布、目标 15 fps，仅写入内存。显示配置改变后请停止并刷新。“导出报告”保存文本日志。

“编码测试”只测试 AMD AMF。测试图案按 60 fps 生成 1800 帧，临时 H.264 文件在解码后删除。编码帧率含输入限速，不代表最高吞吐量。此版本不支持接入平板，不更改桌面布局。





## USB 低延迟测试

优先选择「流畅」1920×1200，目标 60 fps。基础和流畅使用 AMF 超低延迟模式及带长度的 AVC 数据单元，高清系列保留原 Annex B 分帧。所有档位均使用独立的平板解码输出线程。

本机开发复测时先断开正常会话，在根目录 PowerShell 使用下列命令。需与 .driver-review/before.json 的基线一致。仅测试窗口读取客户端视频表面颜色，不写截图。

~~~powershell
$env:SUIXIN_MEASURE='1'
$env:SUIXIN_PROFILE='fast'
$env:PROBE_ADB=(Get-ChildItem "$env:LOCALAPPDATA\Microsoft\WinGet\Packages\Google.PlatformTools*" -Recurse -Filter adb.exe | Select-Object -First 1).FullName
try { .\tools\run-cycles.ps1 -Usb } finally {
    Remove-Item Env:SUIXIN_MEASURE,Env:SUIXIN_PROFILE,Env:PROBE_ADB -ErrorAction SilentlyContinue
}
~~~

WPF-to-PixelCopy-ack 从设置色块到平板应用采样回报，包含返回链路。Android receive-to-render 从平板完整收帧到 MediaCodec 渲染时间戳。USB send-to-ack 从发送压缩帧到接收该帧读完的应答。三者有重叠，不能直接相加或当成实际屏幕延迟。








