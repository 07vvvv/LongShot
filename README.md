<h1 align="center">LongShot</h1>

<p align="center"><strong>把滚动页面，变成一张完整长图。</strong></p>

<p align="center">框选区域，正常滚动，单击结束。LongShot 负责对齐、拼接和保存。</p>

<p align="center">
  <a href="README.md">简体中文</a> · <a href="README.en.md">English</a>
</p>

<p align="center">
  <code>Windows 10 / 11</code>　<code>x64</code>　<code>免安装</code>　<code>自包含 .NET</code>
</p>

---

## 下载

前往本仓库的 **Releases** 页面，下载最新的：

- `LongShot-v1.4.3-win-x64.zip`
- `LongShot-v1.4.3-win-x64.zip.sha256`

解压后双击 `LongShot.exe`，不需要安装 .NET。首次运行默认启用 `Ctrl+Alt+L`。

> EXE 尚未代码签名，Windows SmartScreen 可能提示“未知发布者”。确认来源可信后再运行。

## 使用

```text
1. 按热键（默认 Ctrl+Alt+L）
2. 拖拽框选要截取的区域
3. 滚动目标页面，单击左键结束
```

完成后会：

- 保存完整长图；
- 按设置复制到剪贴板；
- 使用 Windows 默认看图程序打开，不使用应用内置预览器。

向上、向下滚动都支持；滚回已截取区域不会重复追加。完成或取消后可在托盘菜单再次截图。
即使热键尚未设置或已被其他程序占用，也可以从设置页或托盘菜单直接开始截图。

## 主要特性

| 特性 | 说明 |
| --- | --- |
| **完整或失败** | 初始化失败、鼠标钩子不可用、投递失败、目标无响应、配准失败、画面未停稳、抓取尺寸变化、回放异常或达到尺寸上限时明确失败，不静默保存残缺或部分长图。 |
| **快速滚动** | 滚轮事件先排队；首格校准后，在安全重叠范围内批量回放同方向小步，每批确认真实位移后立即抓帧。抓帧复用缓冲并单遍解码，延迟绘制时继续等待和重新配准。 |
| **Steam / CEF** | 滚轮优先投递到鼠标下方实际的 `Chrome_RenderWidgetHostHWND`，避免落入仅负责画面合成的 D3D 窗口；必要时回退到 CEF 浏览器父窗口。 |
| **结束前确认** | 所有完成路径都会先确认最终画面停稳与位移；最后一次采样后页面继续移动时会补抓，无法确认则失败。 |
| **浮层可操作** | 进度浮层的“完成 / 取消”均可正常鼠标点击；“取消”不会误触发导出。 |
| **浮层自适应** | 按显示器 DPI 计算窗口和按钮边界；“取消”在左、“完成”在右，100%–200% 缩放下均完整可见。 |
| **浮层生命周期** | 浮层不会被用户单独关闭，避免后台抓取访问已释放控件；重叠判断和屏幕内约束使用实际 DPI 边界。 |
| **不移动指针** | 向选区内的目标窗口直接投递 `WM_MOUSEWHEEL`，生产路径不使用 `SetCursorPos`、`SendInput` 或 `mouse_event`；Release 应用程序集也不包含这些 API。 |
| **原子导出** | 先在目标目录写临时文件，完整编码后再原子改名；失败不会留下半个最终图片。 |
| **简洁设置** | “通用 / 高级”两页、按需构建，接近 Apple 的克制风格；最小窗口尺寸下两页均不裁切、不出滚动条。 |
| **可靠快捷键** | 重复应用当前组合不会误报占用；清除热键会同时删除主配置和 `.bak` 备份。 |
| **后台自检** | 默认回归不显示窗口、不读取屏幕、不移动指针、不注入系统输入；配置、日志与测试输出写入独立临时目录，每个用例都有超时上限。 |

## 长图保存在哪里

按顺序选择第一个确实可写的目录：

1. 自定义保存目录（若已设置）
2. `图片\LongShot\`
3. `LongShot.exe` 同级的 `captures\`
4. 系统临时目录

文件名精确到毫秒；同一时刻的并发导出会自动追加序号，不会互相覆盖。

## 配置与日志

- 设置：`%APPDATA%\LongShot\settings.json`
- 热键：`%APPDATA%\LongShot\hotkey.json`
- 日志：`%LOCALAPPDATA%\LongShot\LongShot-startup.log`

设置与热键使用原子写入和 `.bak` 备份。清除热键时会同时删除备份，重启后不会恢复旧组合。

## 从源码构建

需要 **.NET 10 SDK（Windows）**。项目目标为 `net10.0-windows10.0.19041.0`。

```powershell
dotnet build src\LongShot\LongShot.csproj -c Debug
dotnet run --project src\LongShot\LongShot.csproj -c Debug
```

发布自包含单文件：

```powershell
scripts\publish.cmd
```

输出位于 `dist\LongShot-<版本>\`。发布包采用 ReadyToRun、单文件且不压缩，以优先保证启动速度。

## 测试

日常回归只运行后台路径：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\background-regression.ps1
```

覆盖拼接、压力矩阵、数据与导出、无界面长截图、UI 冒烟、启动耗时和离屏 UI 截图。`--headlesscapturetest` 不创建窗口、不读取屏幕、不移动指针，成功用例逐像素比对，并覆盖抓帧解码、长距离快速滚动、快速反向滚动和“快速滚动后立即完成”；当前为无界面捕获 `13/13`、数据与导出 `16/16`。离屏 UI 回归还会实际触发浮层“完成”按钮并检查高 DPI 下的按钮边界。后台回归前后，用户真实设置、热键配置、日志和图片目录保持不变。

发布前运行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\release-audit.ps1
```

它会重新构建并跑完整回归，同时核对版本字段、上一版回退文件、桌面/发布 EXE、ZIP 内 EXE、SHA-256、Release 程序集指针 API 隔离和残留进程。

会显示窗口、读取屏幕或注入系统输入的测试默认直接 `SKIP`。仅在明确需要人工观察时设置：

```powershell
$env:LONGSHOT_ALLOW_VISUAL_TESTS = "1"
LongShot.exe --overlaytest
```

## 发布到 GitHub

仓库自带发布脚本：

```text
upload-to-github.cmd 07vvvv/LongShot v1.4.3
```

脚本会构建 → 生成仅含 EXE 的 ZIP 与 SHA-256 → 提交源码 → 推送 → 创建或更新 Release。`bin`、`obj`、`dist`、ZIP 和日志均由 `.gitignore` 排除。

## 已知边界

- 整屏严格周期、全动态或稳定内容不足时，滚动量在数学上不可辨认；程序会明确失败而不是猜测。
- 区域内存在视频、广告或持续动画时，配准可能无法确认；程序不会用仍在运动的画面导出错位长图。
- 达到用户设置的像素上限时立即失败，不会保存部分长图。可提高上限、缩小选区或分段截图。

发布记录见 **Releases**；代码签名状态见 `SIGNING.md`。
