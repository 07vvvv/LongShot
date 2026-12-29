# 聊天窗口离线回放

此调试工具单独编译，发布版 LongShot.exe 不包含采样器。运行环境为 Windows x64 和 .NET 10 SDK。默认回归不需要录屏，使用 scripts/background-regression.ps1 即可复现窄选区、灰色文字、长空白、提示框和换向用例。

## 采样

仅在自己有权保存的测试窗口上使用。先检查目标 PID，再按需采样。

```powershell
dotnet run --project tools/CodexFixture -- check 1234 artifacts/chat-sample
dotnet run --project tools/CodexFixture -- capture 1234 artifacts/chat-sample
```

将 1234 换成测试窗口的 PID。采样器等待受支持的前台窗口，选取客户端左下方最多 1152×490 像素的区域。请手动滚动。采样器不会激活窗口、发送滚轮、安装钩子或修改剪贴板。切换前台窗口或改变窗口位置会停止采样。遮挡检测是抽样检查，录制前应关闭通知并确认画面不含敏感信息。

本地 frames.bin 会保存选区原始画面，使用 Deflate 压缩，没有加密。输出目录还可能包含 PNG 和日志。请保存在已忽略的 artifacts 目录，勿提交或上传。每次录制用一个新目录。

## 验证

```powershell
dotnet run --project tools/CodexFixture -- replay artifacts/chat-sample forward
dotnet run --project tools/CodexFixture -- replay artifacts/chat-sample reverse 0 500 0 1152 8,6,3,0,3,8 artifacts/chat-sample/forward/positions.csv
```

先顺序回放，核对 positions.csv 中的 expected 列。默认参考值来自独立的短像素段匹配，可能受到重复行或固定栏影响。确认后再用它核对其他顺序。第二条命令举例使用了宽度 1152 且至少 9 帧的样本。按实际录制尺寸和帧数修改。

参数依次是样本目录、输出子目录名、回放起点、终点、顶部裁掉的行数、保留宽度、从零开始的原帧序号列表和可选参考 CSV。CSV 第六列是各原帧相对首帧的正文位置。应用只收到像素和滚动方向，测试程序单独对照位移。输出含首屏、长图和逐帧位置。时间戳来自原始记录，回放不模拟系统滚轮事件时序。无可辨认重叠的跳帧需要另外核对是否保留首屏及能否在回滚后恢复。
