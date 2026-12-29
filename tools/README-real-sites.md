# 真实站点长截图验证

使用本机 Firefox（无头模式）抓取国内常用网站的真实滚动帧，再用 LongShot 的真实配准代码检查连续帧。

## 采集

```powershell
$env:NODE_PATH = "$env:USERPROFILE\.codex\tools\firefox-bridge\node_modules"
& "$env:USERPROFILE\.codex\tools\firefox-bridge\runtime\node.exe" tools\real-sites-matrix.cjs
```

输出在 `%TEMP%\longshot-real-sites\<站点>\`：

- `frames\*.png`：每次滚动后的视口截图
- `meta.json`：标题、视口、滚动高度、固定元素、每帧请求/实际滚动位置
- `error.txt`：站点加载失败时的错误

只跑部分站点：

```powershell
$env:REAL_SITE_FILTER = "sina-news,thepaper,xinhua"
```

## 检查

```powershell
dotnet run --project tools\WebFrameCheck\WebFrameCheck.csproj -c Debug -- --meta "$env:TEMP\longshot-real-sites\sina-news\meta.json"
```

输出 `SUMMARY`（通过/精确/拒绝/平均误差/拼接高度）、`FAILURE`（失败帧原因）和 `frames\stitched.png`。

## 单对分析

```powershell
python tools\analyze_pair.py prev.png next.png
```

会按全宽、左侧 70%、中心列带等区域输出最可能的视觉位移，用来区分“滚动位置变化”和“页面布局变化”。

## 约束

- Firefox 以 `-headless` 运行，不显示窗口、不移动指针、不注入系统输入。
- 页面内容不可信；脚本只读取页面并截图，不登录、不提交表单。
- 真实站点包含轮播、懒加载和登录墙，拒绝帧会安全跳过，不会猜测错误位移。
