# Firefox 本地长截图回归

本工具读取本地离屏 Firefox 渲染的页面，验证真实排版中的固定栏、稀疏文字、小幅变速滚动和向上补抓。它不会访问真实站点、读取用户屏幕或注入鼠标操作。

需要 Windows x64、.NET 10 SDK、Node.js 和配套的 Playwright Firefox。以下命令从仓库根目录执行。若已有 Playwright，可在 `PLAYWRIGHT_CORE` 环境变量中指定 `playwright-core` 包目录并跳过安装。

```powershell
New-Item -ItemType Directory -Force artifacts/BrowserFixture | Out-Null
Set-Location artifacts/BrowserFixture
npm install --prefix . --no-save playwright-core@1.65.1
node node_modules/playwright-core/cli.js install firefox
$env:PLAYWRIGHT_CORE = (Resolve-Path node_modules/playwright-core).Path
node ../../tools/BrowserFixture/render.cjs
dotnet run --project ../../tools/BrowserFixture/BrowserFixture.csproj -c Debug -- results
```

首次渲染后可以重复执行最后一行。在渲染命令后添加 --left 或 --right 可验证左对齐或右对齐的窄列文字。将最后一行的 results 改成 results-wheel --wheel 可使用滚轮路径的异步配准流程。使用 `-p:LongShotSource="其他项目的 src/LongShot 绝对路径"` 覆盖默认源目录，即可复用同一批输入进行版本对比。输出目录包含测试日志和每个用例的实际 PNG。

- 每种宽度取 29 帧，起始滚动位置为 480，实际相对位置覆盖 −115 至 +309。依靠 69 px 顶栏、240 px 底栏、140 px 左栏和 102 px 右栏构造两种选区，分别检查九种手动和自动设置。
- Firefox 调整视口后一次渲染整个已访问范围，作为独立参考图。验证器先逐行核对每一帧的正文与参考图，再检查应用每次配准的位置、输出尺寸及全部像素。侧栏按首帧的文档位置保留一次。
- 若任一用例失败，进程退出码为 1。通过时应有 18 个 PASS，`wrongPos`、`rejected`、`bodyPx`、`bodyRows` 和 `chromePx` 均为 0。
- `alignMs` 和 `allocatedMiB` 分别记录每组 28 次处理的总耗时和托管累计分配量。计时不含网页渲染、PNG 解码、首次抓取及导出。测试始终输入全宽图像，确认侧栏后仍需额外裁剪。实际原生抓帧会缩小抓取范围。此数值不代表实际进程峰值内存。
- 本测试覆盖采样帧传入同步或异步配准流程至生成位图的过程。真实桌面抓帧、原生滚轮事件和显示器缩放需单独验证。
