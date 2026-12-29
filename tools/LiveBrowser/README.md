# Firefox 实窗回归

在空闲且已解锁的 Windows 桌面运行。需要 .NET 10、Node、Playwright Core、配套 Firefox 和 100% 显示缩放。设置 PLAYWRIGHT_CORE 为本机模块路径，或使用 Node 可解析的 playwright-core。将 LONGSHOT_CONFIG_DIR、LONGSHOT_LOG_DIR、LONGSHOT_TEST_OUTPUT_DIR 分别指向测试专用的配置、日志和输出目录。

在仓库根目录运行 dotnet run --project tools/LiveBrowser -c Debug -- tools/LiveBrowser/window.cjs。设置 LONGSHOT_WIDE_TEST 为 1 可改用 960 像素宽窗口，默认宽 740 像素。窗口置顶，仅向独立测试页发送输入。测试时保持窗口无遮挡。遮挡检测失败会终止该轮测试。

测试通过 Playwright 在可见 Firefox 中打开离线页面。先按每段 400 像素采集参考正文，再从页面位置 1600 开始滚动。wheel 和 wheelBack 向 Firefox 发送浏览器滚轮事件，其余四组用页面的 scrollBy 控制距离。程序通过测试入口同步滚轮方向和到达时间，不安装全局钩子。选区直接交给 LongShot，从真实屏幕抓帧，沿用应用的原生采集循环、配准和导出流程。检查输出文件的高度、最终位置和每个像素。正文以浏览器实际滚动范围为准，动态面板以首屏为准。

未测试全局热键、系统级鼠标钩子、选区浮层、其他软件或不同 DPI 环境。浏览器丢帧或程序启动时负载过高都可能导致相邻帧没有足够重叠，失败记录应结合实际位移检查。

## 跳滚回归

设置 LONGSHOT_JUMPS 为 1 可检查 8 个跨屏用例。使用 LONGSHOT_BODY_ONLY=1 只框选中间 520×400 正文，使用 LONGSHOT_CHECK_RECOVERY=1 在本轮结尾追加一次带固定面板的补抓。默认测试窗口为 740×588。测试单独启动的 Firefox，输入仅发给本地页面。

- returnDown、returnUp 和 jumpAcross 验证已覆盖范围内的快速跳回及向首屏外扩展。
- gap、gapUp、firstSkip 和 firstSkipUp 故意跨过整屏，要求保留连续内容并返回 Partial。导出的像素和最终位置必须与上一处已确认位置相符。
- recover 跨过整屏后返回重叠区，再次向下滚动补齐。期望无缺口的完整 PNG。

## 小选区和重绘测试

单独设置 `LONGSHOT_COMPACT=1` 检查 607×350 选区。左侧 257 像素固定，下方有双层输入框，右上角可见正文为 350×155。八组用例包括滚轮上滚、变速与快速上滚、反复换向、快速返回、下滚、整屏跳过和回滚补齐。滚到新低点时单独抓取按钮圆角下的实际画面。输出图按浏览器滚动位置和参考帧逐像素比对。

单独设置 `LONGSHOT_UI_TEST=1` 检查无分隔线的标题栏、悬停按钮、浅色高亮和重绘。对应测试单独处理按钮与悬停背景，使用绿色通道检查字形位置，输出中的 subpixel 记录允许范围内的字体渲染差异。不对常规测试放宽像素检查。

设置 `LONGSHOT_WINDOW_LEFT=1` 将测试窗口放到左侧，设为 0 则放到右侧。默认按指针所在位置选择另一侧。设置 `LONGSHOT_WINDOW_BOTTOM=1` 可将测试窗口放到工作区下方。窗口被遮挡时本轮中止。对于非小选区的测试，可用 `LONGSHOT_CASE` 指定一条路径，例如 wheel。
