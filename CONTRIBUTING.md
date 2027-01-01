# 开发与验证

先阅读 [README](README.md) 中的设备限制。在仓库根目录使用 PowerShell，优先运行不修改显示布局的检查。

## 提交前检查

```powershell
.\tools\verify.ps1
git status --short
git diff --check
git diff --cached --check
```

验证脚本会构建两个 Windows 项目，运行 `--stats-test` 和 `--ack-test`，再构建 Android Debug APK。它不会安装 APK、启用驱动或发送桌面画面。依赖已缓存且项目已还原时，可使用 `.\tools\verify.ps1 -Offline`。

提交时说明变更原因、复测方式和已知限制。界面变更建议附脱敏截图，性能改动应记录同一负载下的对照数据。不要提交 Android SDK、签名密钥、配对数据、个人快捷方式、屏幕录像或设备日志。Windows PowerShell 5.1 使用的中文脚本请保存为 UTF-8 BOM。

## 真机验证

以下命令使用正常 Release 路径。先按 README 构建两端，退出正在进行的投屏，确认目标设备与配置匹配。驱动测试会弹出管理员提示、临时启用虚拟屏并可能改变窗口位置。

| 命令 | 用途 |
| --- | --- |
| `.\tools\compare-pacing.ps1` | USB 色块测试，对比即时和均衡调度 |
| `.\tools\compare-pacing.ps1 -Gdi -Profile hd60` | 高清＋采集与格式转换对照 |
| `.\tools\compare-pacing.ps1 -Capture` | 静态、动态与桌面场景的分段采集测试 |

每轮结束核对实体屏布局和驱动停用结果。高清测试还要确认配置文件恢复。异常时先检查 `.driver-review/cycle.log`，避免在监护脚本运行期间手动修改设备。

## 性能记录口径

- Windows 诊断输出在 `.driver-review/frame-stats.log`。Android 可用 `adb -d logcat -d -s SuixinPerf:I` 查看汇总。
- 每个统计窗口分别记录样本数、中位数、P95 和 P99。不要把多个窗口的百分位数直接平均当作全程百分位数。
- 比较时注明档位、连接方式、负载、采样时长、发送帧数、渲染帧数和是否包含启停阶段。色块测试的往返、发送应答、收包至渲染三项有重叠，不能相加。
- 按日期追加到[验证记录](docs/验证记录.md)，保留失败结果和回退决策。公开前去除用户名、局域网地址、设备序列号和凭据。
