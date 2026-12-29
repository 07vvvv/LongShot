using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;

namespace LongShot;

internal static class StitchTestRunner
{
        public static void RunStress()
        {
                ProbeRunner.UseUtf8Console();
                Console.WriteLine("=== 拼接算法压力矩阵（固定种子）===");
                string[] names =
                {
                        "密集伪随机",
                        "高熵随机",
                        "规则稀疏",
                        "不规则稀疏",
                        "低对比噪声",
                        "周期内容",
                        "固定栏+动态带",
                        "全动态画面",
                        "错误方向提示",
                        "周期+固定+动态"
                };
                int[] totals = new int[names.Length];
                int[] exacts = new int[names.Length];
                int[] safeMisses = new int[names.Length];
                int[] falsePositives = new int[names.Length];
                List<string> issues = new List<string>();
                int[] shiftChoices = { 8, 17, 37, 64, 120, 173, 240, 340, -8, -17, -37, -64, -120, -173, -240, -340 };
                int[] widths = { 320, 480, 800, 1366, 1920 };
                int[] heights = { 320, 600, 900, 1000 };
                const int seedsPerCategory = 24;
                string? focus = Environment.GetEnvironmentVariable("LONGSHOT_STRESS_FOCUS");
                for (int category = 0; category < names.Length; category++)
                {
                        for (int sample = 0; sample < seedsPerCategory; sample++)
                        {
                                string caseId = $"{category}.{sample}";
                                if (!string.IsNullOrEmpty(focus) && focus != caseId)
                                {
                                        continue;
                                }
                                if (!string.IsNullOrEmpty(focus))
                                {
                                        Console.WriteLine($"STRESS case={caseId}");
                                }
                                int seed = 20261200 + category * 1009 + sample * 37;
                                Random random = new Random(seed);
                                int width = widths[random.Next(widths.Length)];
                                int height = heights[random.Next(heights.Length)];
                                int maximumShift = height - Math.Max(24, height / 8) - 2;
                                List<int> validShifts = new List<int>();
                                foreach (int candidate in shiftChoices)
                                {
                                        if (Math.Abs(candidate) <= maximumShift)
                                        {
                                                validShifts.Add(candidate);
                                        }
                                }
                                int shift = validShifts[random.Next(validShifts.Count)];
                                int pageHeight = height * 3 + Math.Abs(shift) + 80;
                                ScreenFrame page;
                                int patternPeriod = 0;
                                switch (category)
                                {
                                        case 0:
                                                page = FakePage(width, pageHeight);
                                                break;
                                        case 1:
                                                page = RandomPage(width, pageHeight, seed + 1);
                                                break;
                                        case 2:
                                                patternPeriod = new[] { 24, 32, 40, 48, 64 }[random.Next(5)];
                                                page = SparseColumnPage(width, pageHeight, patternPeriod);
                                                break;
                                        case 3:
                                                page = SparseIrregularPage(width, pageHeight, seed + 2);
                                                break;
                                        case 4:
                                                page = LowContrastPage(width, pageHeight);
                                                break;
                                        case 5:
                                                int cardHeight = new[] { 32, 48, 64 }[random.Next(3)];
                                                patternPeriod = cardHeight;
                                                page = Tile(FakePage(width, cardHeight), pageHeight / cardHeight + 4);
                                                break;
                                        case 6:
                                                page = RandomPage(width, pageHeight, seed + 3);
                                                break;
                                        case 8:
                                                page = RandomPage(width, pageHeight, seed + 5);
                                                break;
                                        case 9:
                                                int periodicCardHeight = new[] { 32, 48, 64 }[random.Next(3)];
                                                patternPeriod = periodicCardHeight;
                                                page = Tile(FakePage(width, periodicCardHeight), pageHeight / periodicCardHeight + 4);
                                                break;
                                        default:
                                                page = RandomPage(width, pageHeight, seed + 4);
                                                break;
                                }
                                int minimumStart = Math.Abs(shift) + 10;
                                int maximumStart = Math.Max(minimumStart, page.Height - height - Math.Abs(shift) - 10);
                                int start = random.Next(minimumStart, maximumStart + 1);
                                ScreenFrame prev = Slice(page, start, height);
                                ScreenFrame next = Slice(page, start + shift, height);

                                int fixedTop = 0;
                                int fixedBottom = 0;
                                List<string> layout = new List<string>();
                                if (category == 6 || category == 9)
                                {
                                        fixedTop = random.Next(0, 3) * height / 10;
                                        fixedBottom = random.Next(0, 3) * height / 10;
                                        if (fixedTop + fixedBottom > height - 80)
                                        {
                                                fixedBottom = Math.Max(0, height - 80 - fixedTop);
                                        }
                                }
                                if (fixedTop > 0 || fixedBottom > 0)
                                {
                                        ScreenFrame topBar = FakePage(width, Math.Max(fixedTop, 1));
                                        ScreenFrame bottomBar = FakePage(width, Math.Max(fixedBottom, 1));
                                        prev = WithFixedBars(prev, topBar, bottomBar, fixedTop, fixedBottom);
                                        next = WithFixedBars(next, topBar, bottomBar, fixedTop, fixedBottom);
                                }
                                if (fixedTop > 0 || fixedBottom > 0)
                                {
                                        layout.Add($"fixed={fixedTop}/{fixedBottom}");
                                }

                                if (category == 4)
                                {
                                        int noiseSigma = random.Next(2, 6);
                                        prev = AddNoise(prev, noiseSigma, seed + 11);
                                        next = AddNoise(next, noiseSigma, seed + 29);
                                }
                                if (category == 4)
                                {
                                        int bandRows = Math.Min(height / 3, Math.Max(48, height * 32 / 100));
                                        prev = WithBottomOverlay(prev, NoiseBand(width, bandRows, seed + 41));
                                        next = WithBottomOverlay(next, NoiseBand(width, bandRows, seed + 73));
                                }
                                if (category == 6)
                                {
                                        int contentTop = fixedTop;
                                        int contentBottom = height - fixedBottom;
                                        int contentRows = contentBottom - contentTop;
                                        int bands = random.Next(1, 3);
                                        for (int bandIndex = 0; bandIndex < bands; bandIndex++)
                                        {
                                                int bandRows = Math.Max(36, contentRows * (random.Next(15, 31)) / 100);
                                                bandRows = Math.Min(bandRows, Math.Max(24, contentRows - 60));
                                                int maxBandTop = Math.Max(contentTop, contentBottom - bandRows);
                                                int bandTop = bandIndex == 0
                                                        ? contentTop
                                                        : (bandIndex == 1 ? maxBandTop : contentTop + (contentRows - bandRows) / 2);
                                                prev = WithOverlayAt(prev, NoiseBand(width, bandRows, seed + 101 + bandIndex * 17), bandTop);
                                                next = WithOverlayAt(next, NoiseBand(width, bandRows, seed + 201 + bandIndex * 17), bandTop);
                                                layout.Add($"band={bandTop}+{bandRows}");
                                        }
                                }
                                if (category == 9)
                                {
                                        int contentTop = fixedTop;
                                        int contentBottom = height - fixedBottom;
                                        int contentRows = contentBottom - contentTop;
                                        int bandRows = Math.Min(
                                                Math.Max(36, contentRows * (random.Next(16, 31)) / 100),
                                                Math.Max(24, contentRows - 60));
                                        int bandTop = Math.Max(contentTop, contentBottom - bandRows);
                                        prev = WithOverlayAt(prev, NoiseBand(width, bandRows, seed + 401), bandTop);
                                        next = WithOverlayAt(next, NoiseBand(width, bandRows, seed + 509), bandTop);
                                        layout.Add($"band={bandTop}+{bandRows}");
                                }
                                if (category == 7)
                                {
                                        prev = NoiseBand(width, height, seed + 301);
                                        next = NoiseBand(width, height, seed + 401);
                                }

                                int hint = (category == 8)
                                        ? -shift
                                        : ((random.Next(0, 3) == 0) ? 0 : shift);
                                bool trusted = FrameStitcher.TryEstimateOffset(prev, next, out int dh, out double score, hint);
                                bool exact = trusted && dh == shift;
                                bool falsePositive = category == 7
                                        ? trusted
                                        : trusted && dh != shift;
                                bool safeMiss = !trusted;
                                totals[category]++;
                                if (exact)
                                {
                                        exacts[category]++;
                                }
                                if (safeMiss)
                                {
                                        safeMisses[category]++;
                                }
                                if (falsePositive)
                                {
                                        falsePositives[category]++;
                                }
                                bool ambiguousCategory = category is 5 or 7 or 9;
                                if ((falsePositive || (!exact && !ambiguousCategory)) && issues.Count < 20)
                                {
                                        double zeroDifference = AverageFrameDifference(prev, next, 0);
                                        double trueDifference = AverageFrameDifference(prev, next, shift);
                                        double resultDifference = trusted ? AverageFrameDifference(prev, next, dh) : double.NaN;
                                        issues.Add(
                                                $"{names[category]} 样本{sample,2} {width}×{height} shift={shift,4}"
                                                + $" hint={hint,4} trusted={trusted} dh={dh,4} score={score,6:F2}"
                                                + $" period={patternPeriod,2} zeroDiff={zeroDifference,5:F2} trueDiff={trueDifference,5:F2} resultDiff={resultDifference,5:F2}"
                                                + (layout.Count == 0 ? string.Empty : " " + string.Join(",", layout)));
                                }
                        }
                }
                int totalCount = 0;
                int exactCount = 0;
                int safeMissCount = 0;
                int falsePositiveCount = 0;
                for (int category = 0; category < names.Length; category++)
                {
                        totalCount += totals[category];
                        exactCount += exacts[category];
                        safeMissCount += safeMisses[category];
                        falsePositiveCount += falsePositives[category];
                        Console.WriteLine(
                                $"  [{names[category]}] {exacts[category],2}/{totals[category],2} 精确通过"
                                + $"　安全失败 {safeMisses[category],2}"
                                + $"　错误结果 {falsePositives[category],2}");
                }
                Console.WriteLine($"  合计：{exactCount}/{totalCount} 精确通过　安全失败 {safeMissCount}　错误结果 {falsePositiveCount}");
                if (issues.Count > 0)
                {
                        Console.WriteLine("  关注样本：");
                        foreach (string issue in issues)
                        {
                                Console.WriteLine("    " + issue);
                        }
                }
                Environment.ExitCode = (falsePositiveCount == 0) ? 0 : 1;
        }

        private static double AverageFrameDifference(ScreenFrame left, ScreenFrame right, int shift)
        {
                int width = Math.Min(left.Width, right.Width);
                int height = Math.Min(left.Height, right.Height);
                int offset = Math.Abs(shift);
                int overlap = height - offset;
                if (overlap < 16)
                {
                        return double.MaxValue;
                }
                int leftStart = shift >= 0 ? offset : 0;
                int rightStart = shift < 0 ? offset : 0;
                long total = 0L;
                int samples = 0;
                for (int row = 0; row < overlap; row += 2)
                {
                        int leftOffset = (row + leftStart) * width;
                        int rightOffset = (row + rightStart) * width;
                        for (int column = 0; column < width; column += 4)
                        {
                                total += Math.Abs(left.Gray[leftOffset + column] - right.Gray[rightOffset + column]);
                                samples++;
                        }
                }
                return samples == 0 ? double.MaxValue : (double)total / samples;
        }

	public static void Run()
	{
		ProbeRunner.UseUtf8Console();
		Console.WriteLine("=== 拼接算法自检（合成图，偏移已知）===");
		int num = 0;
		int num2 = 0;
		int[] array = new int[6] { 37, 137, 241, -37, -137, -241 };
		foreach (int num3 in array)
		{
			num2++;
			ScreenFrame page = FakePage(200, 1400);
			int num4 = ((num3 < 0) ? 300 : 0);
			ScreenFrame prev = Slice(page, num4, 300);
			ScreenFrame next = Slice(page, num4 + num3, 300);
			bool flag = FrameStitcher.TryEstimateOffset(prev, next, out var dh, out var score) && dh == num3;
			string value = ((num3 < 0) ? "向上滚" : "向下滚");
			Console.WriteLine($"  [{value}] 期望 dh={num3,4}\u3000实测 dh={dh,4}\u3000score={score,6:F2}\u3000{(flag ? "PASS" : "FAIL")}");
			if (flag)
			{
				num++;
			}
		}
		num2++;
		ScreenFrame page2 = FakePage(200, 1400);
		ScreenFrame prev2 = Slice(page2, 0, 300);
		ScreenFrame next2 = Slice(page2, 0, 300);
		bool flag2 = FrameStitcher.TryEstimateOffset(prev2, next2, out var dh2, out var score2) && dh2 == 0;
		Console.WriteLine($"  [未滚动  ] 期望 dh=   0\u3000实测 dh={dh2,4}\u3000score={score2,6:F2}\u3000{(flag2 ? "PASS" : "FAIL")}");
		if (flag2)
		{
			num++;
		}
		num2++;
		ScreenFrame prev3 = Blank(200, 300);
		ScreenFrame next3 = Blank(200, 300);
		bool flag3 = FrameStitcher.TryEstimateOffset(prev3, next3, out var dh3, out var score3);
		bool flag4 = flag3 && dh3 == 0;
		Console.WriteLine($"  [纯空白  ] 应当可信且 dh=0\u3000trusted={flag3}\u3000dh={dh3}\u3000score={score3:F2}\u3000{(flag4 ? "PASS" : "FAIL")}");
		if (flag4)
		{
			num++;
		}
		num2++;
		ScreenFrame page3 = FakePage(200, 1400);
		ScreenFrame prev4 = Slice(page3, 300, 300);
		ScreenFrame next4 = Slice(page3, 280, 300);
		bool flag5 = FrameStitcher.TryEstimateOffset(prev4, next4, out var dh4, out var score4) && dh4 == -20;
		Console.WriteLine($"  [步长突变] 上一步 200、这一步向上只滚 20\u3000实测 dh={dh4,4}\u3000score={score4,6:F2}\u3000{(flag5 ? "PASS" : "FAIL")}");
		if (flag5)
		{
			num++;
		}
		num2++;
		ScreenFrame page4 = FakePage(200, 1400);
		ScreenFrame prev5 = Slice(page4, 300, 300);
		ScreenFrame next5 = Slice(page4, 320, 300);
		bool flag6 = FrameStitcher.TryEstimateOffset(prev5, next5, out var dh5, out var score5) && dh5 == 20;
		Console.WriteLine($"  [步长突变] 上一步 200、这一步向下只滚 20\u3000实测 dh={dh5,4}\u3000score={score5,6:F2}\u3000{(flag6 ? "PASS" : "FAIL")}");
		if (flag6)
		{
			num++;
		}
		num2++;
		ScreenFrame stoppedHintPage = RandomPage(240, 1400, 20261128);
		ScreenFrame stoppedHintPrev = WithBottomOverlay(Slice(stoppedHintPage, 400, 320), NoiseBand(240, 60, 31));
		ScreenFrame stoppedHintNext = WithBottomOverlay(Slice(stoppedHintPage, 400, 320), NoiseBand(240, 60, 97));
		bool stoppedHintAccepted = FrameStitcher.TryEstimateOffset(
			stoppedHintPrev,
			stoppedHintNext,
			out int stoppedHintDh,
			out double stoppedHintScore,
			97)
			&& stoppedHintDh == 0;
		Console.WriteLine($"  [停稳提示残留] 页面已停、上一步提示 97、底部局部动态\u3000实测 dh={stoppedHintDh,4}\u3000score={stoppedHintScore,6:F2}\u3000{(stoppedHintAccepted ? "PASS" : "FAIL")}");
		if (stoppedHintAccepted)
		{
			num++;
		}
		num2++;
		ScreenFrame screenFrame = FakePage(200, 2000);
		ScrollAccumulator scrollAccumulator = new ScrollAccumulator();
		scrollAccumulator.AddFirstFrame(Slice(screenFrame, 500, 300));
		scrollAccumulator.Push(Slice(screenFrame, 600, 300), 100);
		scrollAccumulator.Push(Slice(screenFrame, 650, 300), 50);
		bool flag7 = scrollAccumulator.Push(Slice(screenFrame, 570, 300), -80);
		bool flag8 = scrollAccumulator.Push(Slice(screenFrame, 470, 300), -100);
		using (Bitmap bitmap = scrollAccumulator.BuildBitmap())
		{
			int height = bitmap.Height;
			int num5 = 480;
			bool flag9 = true;
			for (int j = 0; (j < height) & flag9; j += 37)
			{
				if (bitmap.GetPixel(0, j).ToArgb() != screenFrame.Pixels[(500 + scrollAccumulator.MinCursor + j) * 200])
				{
					flag9 = false;
				}
			}
			bool flag10 = (((height == num5 && !flag7) & flag8) && scrollAccumulator.MinCursor == -30 && scrollAccumulator.MaxCursor == 150) & flag9;
			Console.WriteLine($"  [累积模型] 行数 {height}（期望 {num5}）\u3000min/max={scrollAccumulator.MinCursor}/{scrollAccumulator.MaxCursor}（期望 -30/150）\u3000往回滚未重复={!flag7}\u3000向上前插={flag8}\u3000内容对齐={flag9}\u3000{(flag10 ? "PASS" : "FAIL")}");
			if (flag10)
			{
				num++;
			}
		}
		num2++;
		ScreenFrame sidebarPanel = RandomPage(120, 300, 20261222);
		ScreenFrame sidebarBody = FakePage(400, 1400);
		ScreenFrame sidebarPrev = WithLeftPanel(Slice(sidebarBody, 200, 300), sidebarPanel, 120);
		ScreenFrame sidebarNext = WithLeftPanel(Slice(sidebarBody, 280, 300), sidebarPanel, 120);
		bool sidebarDetected = FrameStitcher.TryDetectFixedColumns(
			sidebarPrev,
			sidebarNext,
			out int sidebarLeft,
			out int sidebarRight);
		bool sidebarCropOk = sidebarDetected
			&& Math.Abs(sidebarLeft - 120) <= 8
			&& sidebarRight == 0;
		Console.WriteLine($"  [固定侧栏] 左栏 120px、内容滚动 80\u3000检测={sidebarDetected}\u3000左={sidebarLeft}\u3000右={sidebarRight}\u3000{(sidebarCropOk ? "PASS" : "FAIL")}");
		if (sidebarCropOk)
		{
			num++;
		}
		num2++;
		bool noFixedDetected = !FrameStitcher.TryDetectFixedColumns(
			Slice(sidebarBody, 200, 300),
			Slice(sidebarBody, 280, 300),
			out _,
			out _);
		Console.WriteLine($"  [无固定区域] 全幅滚动不应误判\u3000{(noFixedDetected ? "PASS" : "FAIL")}");
		if (noFixedDetected)
		{
			num++;
		}
		num2++;
		ScrollAccumulator sidebarAccumulator = new ScrollAccumulator();
		sidebarAccumulator.SetColumnCrop(sidebarLeft, sidebarRight);
		sidebarAccumulator.AddFirstFrame(sidebarPrev);
		bool sidebarPushed = sidebarAccumulator.Push(sidebarNext, 80);
		bool sidebarContent = true;
		using (Bitmap sidebarBitmap = sidebarAccumulator.BuildBitmap())
		{
			sidebarContent = sidebarBitmap.Width == 400 - sidebarLeft
				&& sidebarBitmap.Height == 380;
			for (int y = 0; y < sidebarBitmap.Height && sidebarContent; y++)
			{
				for (int x = 0; x < sidebarBitmap.Width; x += 7)
				{
					if (sidebarBitmap.GetPixel(x, y).ToArgb() != sidebarBody.Pixels[(200 + y) * 400 + sidebarLeft + x])
					{
						sidebarContent = false;
						break;
					}
				}
			}
		}
		bool sidebarLitOk = sidebarCropOk && sidebarPushed && sidebarContent;
		Console.WriteLine($"  [固定侧栏拼接] 输出宽 {400 - sidebarLeft}px、高 380 行\u3000内容无侧栏={sidebarContent}\u3000{(sidebarLitOk ? "PASS" : "FAIL")}");
		if (sidebarLitOk)
		{
			num++;
		}
		num2++;
		ScreenFrame noisyPanel = RandomPage(120, 300, 20261223);
		ScreenFrame noisyPrev = WithLeftPanel(Slice(sidebarBody, 200, 300), noisyPanel, 120);
		ScreenFrame noisyNext = AddPanelNoise(
			WithLeftPanel(Slice(sidebarBody, 280, 300), noisyPanel, 120),
			120,
			2);
		bool noisyDetected = FrameStitcher.TryDetectFixedColumns(
			noisyPrev,
			noisyNext,
			out int noisyLeft,
			out int noisyRight);
		bool noisyPass = noisyDetected && Math.Abs(noisyLeft - 120) <= 8;
		Console.WriteLine($"  [固定侧栏细微变化] 侧栏整体 +2 噪声\u3000检测={noisyDetected}\u3000左={noisyLeft}\u3000右={noisyRight}\u3000{(noisyPass ? "PASS" : "FAIL")}");
		if (noisyPass)
		{
			num++;
		}
		num2++;
		bool tearRejected = true;
		string tearDetail = string.Empty;
		foreach (int lag in new[] { 18, 24, 30 })
		{
			ScreenFrame tearPage = FakePage(400, 2600);
			ScreenFrame tearPrev = Slice(tearPage, 200, 300);
			ScreenFrame tearTop = Slice(tearPage, 300, 150);
			ScreenFrame tearBottom = Slice(tearPage, 300 + 100 - lag, 150);
			ScreenFrame torn = MergeFrames(tearTop, tearBottom);
			int tearTopRows = 0;
			int tearBottomRows = 0;
			bool tearAccepted = FrameStitcher.ValidateScrollShift(
				tearPrev,
				torn,
				100,
				ref tearTopRows,
				ref tearBottomRows,
				null,
				out string tearReason,
				0);
			if (tearAccepted)
			{
				tearRejected = false;
				tearDetail += $" 滞后{lag}放行";
			}
		}
		ScreenFrame normalPage = FakePage(400, 2600);
		int normalTopRows = 0;
		int normalBottomRows = 0;
		bool normalAccepted = FrameStitcher.ValidateScrollShift(
			Slice(normalPage, 200, 300),
			Slice(normalPage, 300, 300),
			100,
			ref normalTopRows,
			ref normalBottomRows,
			null,
			out string normalReason,
			0);
		bool tearPass = tearRejected && normalAccepted;
		Console.WriteLine($"  [帧内撕裂] 下半部滞后 18/24/30px 均拒绝、正常偏移放行\u3000{tearDetail}{normalReason}\u3000{(tearPass ? "PASS" : "FAIL")}");
		if (tearPass)
		{
			num++;
		}
		num2++;
		ScreenFrame page5 = FakePage(200, 2000);
		ScrollAccumulator scrollAccumulator2 = new ScrollAccumulator();
		scrollAccumulator2.AddFirstFrame(Slice(page5, 500, 300));
		scrollAccumulator2.Push(Slice(page5, 600, 300), 100);
		scrollAccumulator2.ResetBaseline();
		bool flag11 = scrollAccumulator2.Push(Slice(page5, 700, 300), 100);
		bool flag12 = scrollAccumulator2.Push(Slice(page5, 400, 300), -300);
		using (Bitmap bitmap2 = scrollAccumulator2.BuildBitmap())
		{
			int height2 = bitmap2.Height;
			bool flag13 = ContentMatches(bitmap2, page5, 500 + scrollAccumulator2.MinCursor);
			bool flag14 = ((flag11 & flag12) && height2 == 600 && scrollAccumulator2.MinCursor == -100) & flag13;
			Console.WriteLine($"  [基准重设] 行数 {height2}（期望 600）\u3000接尾部={flag11}\u3000向上前插={flag12}\u3000内容对齐={flag13}\u3000{(flag14 ? "PASS" : "FAIL")}");
			if (flag14)
			{
				num++;
			}
		}
		num2++;
		ScreenFrame page6 = FakePage(800, 2400);
		ScreenFrame prev6 = Slice(page6, 0, 900);
		ScreenFrame next6 = Slice(page6, 173, 900);
                _ = FrameStitcher.TryEstimateOffset(prev6, next6, out _, out _);
		Stopwatch stopwatch = Stopwatch.StartNew();
		bool flag15 = FrameStitcher.TryEstimateOffset(prev6, next6, out var dh6, out var score6);
		stopwatch.Stop();
		bool flag16 = flag15 && dh6 == 173 && stopwatch.ElapsedMilliseconds < 150;
		Console.WriteLine($"  [性能    ] 800×900 双向配准 {stopwatch.ElapsedMilliseconds,4} ms（须 <150ms）\u3000dh={dh6}\u3000{(flag16 ? "PASS" : "FAIL")}");
		if (flag16)
		{
			num++;
		}
		num2++;
		ScreenFrame page7 = FakePage(1920, 2600);
		ScreenFrame prev7 = Slice(page7, 0, 1000);
		ScreenFrame next7 = Slice(page7, 173, 1000);
                _ = FrameStitcher.TryEstimateOffset(prev7, next7, out _, out _);
		Stopwatch stopwatch2 = Stopwatch.StartNew();
		bool flag17 = FrameStitcher.TryEstimateOffset(prev7, next7, out var dh7, out score6);
		stopwatch2.Stop();
		bool flag18 = flag17 && dh7 == 173 && stopwatch2.ElapsedMilliseconds < 150;
		Console.WriteLine($"  [性能 大屏] 1920×1000 双向配准 {stopwatch2.ElapsedMilliseconds,4} ms（须 <150ms）\u3000dh={dh7}\u3000{(flag18 ? "PASS" : "FAIL")}");
		if (flag18)
		{
			num++;
		}
		num2++;
		ScreenFrame wheelFollowPage = FakePage(1920, 4200);
		int wheelFollowTop = 200;
		int wheelFollowHint = 120;
		bool wheelFollowAligned = true;
		TimeSpan wheelFollowCpuStart = Process.GetCurrentProcess().TotalProcessorTime;
		Stopwatch wheelFollowWatch = Stopwatch.StartNew();
		for (int wheelFollowIndex = 0; wheelFollowIndex < 12; wheelFollowIndex++)
		{
			ScreenFrame wheelFollowPrev = Slice(wheelFollowPage, wheelFollowTop, 1000);
			ScreenFrame wheelFollowNext = Slice(wheelFollowPage, wheelFollowTop + 40, 1000);
			wheelFollowAligned &= FrameStitcher.TryEstimateOffsetForWheel(
				wheelFollowPrev,
				wheelFollowNext,
				out int wheelFollowDh,
				out double _,
				out int _,
				out int _,
				wheelFollowHint,
				480)
				&& wheelFollowDh == 40;
			wheelFollowTop += 40;
			wheelFollowHint = 40;
		}
		wheelFollowWatch.Stop();
		long wheelFollowCpuMilliseconds = (long)(
			Process.GetCurrentProcess().TotalProcessorTime - wheelFollowCpuStart).TotalMilliseconds;
		bool wheelFollowPass = wheelFollowAligned
			// 500ms 在忙碌机器上会偶发 510～520ms，属于环境波动；放宽到 800ms 仍能发现数量级退化。
			&& (wheelFollowWatch.ElapsedMilliseconds < 800 || wheelFollowCpuMilliseconds < 800);
		Console.WriteLine($"  [滚轮跟随] 1920×1000 连续 12 帧×40 行\u3000{wheelFollowWatch.ElapsedMilliseconds,4} ms / CPU {wheelFollowCpuMilliseconds,4} ms（须任一 <800ms）\u3000{(wheelFollowPass ? "PASS" : "FAIL")}");
		if (wheelFollowPass)
		{
			num++;
		}
		num2++;
		ScreenFrame wheelSafetyPage = FakePage(1920, 2600);
		ScreenFrame wheelSafetyTop = FakePage(1920, 60);
		ScreenFrame wheelSafetyBottom = FakePage(1920, 100);
		ScreenFrame wheelSafetySparse = SparsePage(1920, 2600, 40);
		ScreenFrame wheelSafetyDynamic = RandomPage(1920, 2600, 20261207);
		ScreenFrame wheelSafetyLow = LowContrastPage(1920, 2600);
		var wheelSafetyCases = new List<(string Name, ScreenFrame Prev, ScreenFrame Next, int Hint, int Expected)>
		{
			(
				"固定栏",
				WithFixedBars(Slice(wheelSafetyPage, 200, 1000), wheelSafetyTop, wheelSafetyBottom, 60, 100),
				WithFixedBars(Slice(wheelSafetyPage, 240, 1000), wheelSafetyTop, wheelSafetyBottom, 60, 100),
				120,
				40),
			(
				"稀疏",
				Slice(wheelSafetySparse, 200, 1000),
				Slice(wheelSafetySparse, 240, 1000),
				120,
				40),
			(
				"动态底栏",
				WithBottomOverlay(Slice(wheelSafetyDynamic, 200, 1000), NoiseBand(1920, 400, 71)),
				WithBottomOverlay(Slice(wheelSafetyDynamic, 240, 1000), NoiseBand(1920, 400, 72)),
				120,
				40),
			(
				"低对比",
				Slice(wheelSafetyLow, 200, 1000),
				Slice(wheelSafetyLow, 240, 1000),
				120,
				40),
			(
				"反向",
				Slice(wheelSafetyPage, 240, 1000),
				Slice(wheelSafetyPage, 200, 1000),
				-120,
				-40)
		};
		int wheelFastAccepted = 0;
		bool wheelFastSafe = true;
		string wheelFastDetail = string.Empty;
		foreach (var wheelCase in wheelSafetyCases)
		{
			bool wheelFastFound = FrameStitcher.TryEstimateOffsetForWheel(
				wheelCase.Prev,
				wheelCase.Next,
				out int wheelFastDh,
				out double _,
				out int _,
				out int _,
				wheelCase.Hint,
				480);
			if (wheelFastFound)
			{
				wheelFastAccepted++;
				wheelFastSafe &= wheelFastDh == wheelCase.Expected;
			}
			wheelFastDetail += $"{wheelCase.Name}:{(wheelFastFound ? wheelFastDh.ToString() : "回退")} ";
		}
		bool wheelFastPass = wheelFastSafe && wheelFastAccepted >= 3;
		Console.WriteLine($"  [滚轮跟随 安全] 快路径采纳 {wheelFastAccepted}/{wheelSafetyCases.Count}\u3000{wheelFastDetail.TrimEnd()}\u3000{(wheelFastPass ? "PASS" : "FAIL")}");
		if (wheelFastPass)
		{
			num++;
		}
		num2++;
		ScreenFrame page8 = FakePage(200, 1400);
		ScreenFrame fixedContent = FakePage(200, 80);
		ScreenFrame prev8 = WithFixedBottom(Slice(page8, 0, 300), fixedContent, 60);
		ScreenFrame next8 = WithFixedBottom(Slice(page8, 140, 300), fixedContent, 60);
		bool flag19 = FrameStitcher.TryEstimateOffset(prev8, next8, out var dh8, out var score7) && dh8 == 140;
		Console.WriteLine($"  [固定 UI ] 底部 20% 不随滚动移动\u3000期望 dh= 140\u3000实测 dh={dh8,4}\u3000score={score7,6:F2}\u3000{(flag19 ? "PASS" : "FAIL")}");
		if (flag19)
		{
			num++;
		}
		num2++;
		ScreenFrame pageFixed = FakePage(200, 2400);
		ScreenFrame fixedTopContent = FakePage(200, 80);
		ScreenFrame fixedBottomContent = FakePage(200, 120);
		int fixedTopRows = 26;
		int fixedBottomRows = 64;
		ScreenFrame prevFixed = WithFixedBars(Slice(pageFixed, 300, 300), fixedTopContent, fixedBottomContent, fixedTopRows, fixedBottomRows);
		ScreenFrame nextFixed = WithFixedBars(Slice(pageFixed, 440, 300), fixedTopContent, fixedBottomContent, fixedTopRows, fixedBottomRows);
		bool foundFixed = FrameStitcher.TryEstimateOffset(prevFixed, nextFixed, out int fixedDh, out double fixedScore, out int detectedTop, out int detectedBottom) && fixedDh == 140;
		ScrollAccumulator fixedAccumulator = new ScrollAccumulator(trimFixedBars: true, 30000000L);
		fixedAccumulator.AddFirstFrame(prevFixed);
		bool fixedPushed = fixedAccumulator.Push(nextFixed, fixedDh, detectedTop, detectedBottom);
		using (Bitmap fixedBitmap = fixedAccumulator.BuildBitmap())
		{
			int expectedHeight = 300 - detectedTop - detectedBottom + 140;
			bool contentOk = ContentMatches(fixedBitmap, pageFixed, 300 + detectedTop);
			bool fixedPass = foundFixed && fixedPushed && detectedTop == fixedTopRows && detectedBottom == fixedBottomRows && fixedBitmap.Height == expectedHeight && contentOk;
			Console.WriteLine($"  [固定栏像素] 顶={detectedTop}（期望 {fixedTopRows}）　底={detectedBottom}（期望 {fixedBottomRows}）　高度={fixedBitmap.Height}（期望 {expectedHeight}）　内容正确={contentOk}　{(fixedPass ? "PASS" : "FAIL")}");
			if (fixedPass)
			{
				num++;
			}
		}
		num2++;
		ScreenFrame prevFixedUp = WithFixedBars(Slice(pageFixed, 760, 300), fixedTopContent, fixedBottomContent, fixedTopRows, fixedBottomRows);
		ScreenFrame nextFixedUp = WithFixedBars(Slice(pageFixed, 620, 300), fixedTopContent, fixedBottomContent, fixedTopRows, fixedBottomRows);
		bool foundFixedUp = FrameStitcher.TryEstimateOffset(prevFixedUp, nextFixedUp, out int fixedUpDh, out double fixedUpScore, out int detectedTopUp, out int detectedBottomUp) && fixedUpDh == -140;
		ScrollAccumulator fixedUpAccumulator = new ScrollAccumulator(trimFixedBars: true, 30000000L);
		fixedUpAccumulator.AddFirstFrame(prevFixedUp);
		bool fixedUpPushed = fixedUpAccumulator.Push(nextFixedUp, fixedUpDh, detectedTopUp, detectedBottomUp);
		using (Bitmap fixedUpBitmap = fixedUpAccumulator.BuildBitmap())
		{
			int expectedHeight = 300 - detectedTopUp - detectedBottomUp + 140;
			bool contentOk = ContentMatches(fixedUpBitmap, pageFixed, 620 + detectedTopUp);
			bool fixedUpPass = foundFixedUp && fixedUpPushed && detectedTopUp == fixedTopRows && detectedBottomUp == fixedBottomRows && fixedUpBitmap.Height == expectedHeight && contentOk;
			Console.WriteLine($"  [固定栏上滚] 顶={detectedTopUp}　底={detectedBottomUp}　高度={fixedUpBitmap.Height}（期望 {expectedHeight}）　内容正确={contentOk}　{(fixedUpPass ? "PASS" : "FAIL")}");
			if (fixedUpPass)
			{
				num++;
			}
		}
		num2++;
		ScreenFrame gapPage = FakePage(200, 2000);
		ScrollAccumulator gapAccumulator = new ScrollAccumulator();
		gapAccumulator.AddFirstFrame(Slice(gapPage, 0, 300));
		bool gapPush = gapAccumulator.Push(Slice(gapPage, 700, 300), 700);
		bool gapDetected = !gapPush
			&& gapAccumulator.GapDetected
			&& gapAccumulator.MissingRows == 400
			&& gapAccumulator.Rows == 300
			&& gapAccumulator.Cursor == 0;
		Console.WriteLine($"  [大跳缺失] 期望拒绝 dh=700（可用高度 300，缺 400 行）\u3000Gap={gapAccumulator.GapDetected}\u3000漏抓={gapAccumulator.MissingRows}\u3000行数={gapAccumulator.Rows}\u3000{(gapDetected ? "PASS" : "FAIL")}");
		if (gapDetected)
		{
			num++;
		}
		num2++;
		ScreenFrame gapUpPage = FakePage(200, 2000);
		ScrollAccumulator gapUpAccumulator = new ScrollAccumulator();
		gapUpAccumulator.AddFirstFrame(Slice(gapUpPage, 1000, 300));
		bool gapUpPush = gapUpAccumulator.Push(Slice(gapUpPage, 0, 300), -1000);
		bool gapUpDetected = !gapUpPush
			&& gapUpAccumulator.GapDetected
			&& gapUpAccumulator.MissingRows == 700
			&& gapUpAccumulator.Rows == 300
			&& gapUpAccumulator.Cursor == 0;
		Console.WriteLine($"  [大跳缺失·上滚] 期望拒绝 dh=-1000（可用高度 300，缺 700 行）\u3000Gap={gapUpAccumulator.GapDetected}\u3000漏抓={gapUpAccumulator.MissingRows}\u3000行数={gapUpAccumulator.Rows}\u3000{(gapUpDetected ? "PASS" : "FAIL")}");
		if (gapUpDetected)
		{
			num++;
		}
		num2++;
		ScreenFrame fixedGapPage = FakePage(200, 2400);
		ScreenFrame fixedGapTop = FakePage(200, 80);
		ScreenFrame fixedGapBottom = FakePage(200, 120);
		ScreenFrame fixedGapFirst = WithFixedBars(Slice(fixedGapPage, 300, 300), fixedGapTop, fixedGapBottom, 26, 64);
		ScreenFrame fixedGapNext = WithFixedBars(Slice(fixedGapPage, 800, 300), fixedGapTop, fixedGapBottom, 26, 64);
		ScrollAccumulator fixedGapAccumulator = new ScrollAccumulator(trimFixedBars: true, 30000000L);
		fixedGapAccumulator.AddFirstFrame(fixedGapFirst);
		bool fixedGapPush = fixedGapAccumulator.Push(fixedGapNext, 500, 26, 64);
		bool fixedGapDetected = !fixedGapPush
			&& fixedGapAccumulator.GapDetected
			&& fixedGapAccumulator.MissingRows == 290
			&& fixedGapAccumulator.Rows == 210
			&& fixedGapAccumulator.Height == 210;
		Console.WriteLine($"  [固定栏大跳] 可用高度 210、dh=500，应拒绝而不压缩\u3000Gap={fixedGapAccumulator.GapDetected}\u3000漏抓={fixedGapAccumulator.MissingRows}\u3000行数={fixedGapAccumulator.Rows}\u3000{(fixedGapDetected ? "PASS" : "FAIL")}");
		if (fixedGapDetected)
		{
			num++;
		}
		num2++;
                WheelScrollQueue wheelQueue = new WheelScrollQueue();
                wheelQueue.Enqueue(240);
                wheelQueue.Enqueue(-360);
                List<int> wheelSteps = new List<int>();
                while (wheelQueue.TryDequeue(out int wheelStep))
                {
                        wheelSteps.Add(wheelStep);
                }
                bool wheelSplit = wheelSteps.Count == 5
                        && wheelSteps[0] == 120
                        && wheelSteps[1] == 120
                        && wheelSteps[2] == -120
                        && wheelSteps[3] == -120
                        && wheelSteps[4] == -120;
                Console.WriteLine($"  [滚轮排队] 240→120+120，-360→-120×3，方向顺序保持\u3000{(wheelSplit ? "PASS" : "FAIL")}");
                if (wheelSplit)
                {
                        num++;
                }
                num2++;
                WheelScrollQueue highResolutionQueue = new WheelScrollQueue();
                highResolutionQueue.Enqueue(15);
                highResolutionQueue.Enqueue(25);
                highResolutionQueue.Enqueue(35);
                bool highResolutionHeld = highResolutionQueue.Count == 1;
                bool highResolutionFlushed = highResolutionQueue.TryDequeue(out int highResolutionStep, flushPending: true)
                        && highResolutionStep == 75
                        && highResolutionQueue.Count == 0;
                bool highResolutionPass = highResolutionHeld && highResolutionFlushed;
                Console.WriteLine($"  [高精度滚轮] 15+25+35 合并为 75，不在半途拆散\u3000{(highResolutionPass ? "PASS" : "FAIL")}");
                if (highResolutionPass)
                {
                        num++;
                }
                num2++;
                WheelScrollQueue directionChangeQueue = new WheelScrollQueue();
                directionChangeQueue.Enqueue(50);
                directionChangeQueue.Enqueue(-30);
                bool directionChangePass = directionChangeQueue.Count == 2
                        && directionChangeQueue.TryDequeue(out int firstDirectionStep)
                        && firstDirectionStep == 50
                        && directionChangeQueue.TryDequeue(out int secondDirectionStep, flushPending: true)
                        && secondDirectionStep == -30;
                Console.WriteLine($"  [高精度反向] 方向切换先补完 50，再执行 -30\u3000{(directionChangePass ? "PASS" : "FAIL")}");
                if (directionChangePass)
                {
                        num++;
                }
                num2++;
                WheelScrollQueue periodicFlushQueue = new WheelScrollQueue();
                periodicFlushQueue.Enqueue(15);
                System.Threading.Thread.Sleep(15);
                periodicFlushQueue.Enqueue(15);
                System.Threading.Thread.Sleep(25);
                bool periodicFlushPass = periodicFlushQueue.TryDequeue(out int periodicFlushStep)
                        && periodicFlushStep == 30
                        && periodicFlushQueue.Count == 0;
                Console.WriteLine($"  [高精度持续输入] 两笔 15 在 40ms 内按周期合并为 30，不等待松手\u3000{(periodicFlushPass ? "PASS" : "FAIL")}");
                if (periodicFlushPass)
                {
                        num++;
                }
                num2++;
                ScreenFrame fastWheelPage = FakePage(200, 2000);
                List<int> fastWheelDeltas = new List<int>();
                for (int wheelIndex = 0; wheelIndex < 12; wheelIndex++)
                {
                        fastWheelDeltas.Add(120);
                }
                (int MinCursor, int Rows, bool GapDetected, bool Aligned, bool ContentOk) fastWheel = QueuedScroll(fastWheelPage, 100, 300, 50, fastWheelDeltas.ToArray());
                bool fastWheelPass = fastWheel.Aligned
                        && !fastWheel.GapDetected
                        && fastWheel.MinCursor == 0
                        && fastWheel.Rows == 900
                        && fastWheel.ContentOk;
                Console.WriteLine($"  [快速连续滚动] 一次排队 12 格、每格 50 行\u3000min={fastWheel.MinCursor}\u3000行数={fastWheel.Rows}（期\u671b900）\u3000漏抓={fastWheel.GapDetected}\u3000内容对齐={fastWheel.ContentOk}\u3000{(fastWheelPass ? "PASS" : "FAIL")}");
                if (fastWheelPass)
                {
                        num++;
                }
                num2++;
                ScreenFrame reverseWheelPage = FakePage(200, 2400);
                int[] reverseWheelDeltas = new int[7] { 120, 120, 120, 120, -120, -120, -120 };
                (int MinCursor, int Rows, bool GapDetected, bool Aligned, bool ContentOk) reverseWheel = QueuedScroll(reverseWheelPage, 900, 300, 50, reverseWheelDeltas);
                bool reverseWheelPass = reverseWheel.Aligned
                        && !reverseWheel.GapDetected
                        && reverseWheel.MinCursor == 0
                        && reverseWheel.Rows == 500
                        && reverseWheel.ContentOk;
                Console.WriteLine($"  [排队滚动反向] 向下 4 格后向上 3 格\u3000min={reverseWheel.MinCursor}\u3000行数={reverseWheel.Rows}（期\u671b500）\u3000漏抓={reverseWheel.GapDetected}\u3000内容对齐={reverseWheel.ContentOk}\u3000{(reverseWheelPass ? "PASS" : "FAIL")}");
                if (reverseWheelPass)
                {
                        num++;
                }
                num2++;
		using (RegionSelectorForm missSelector = new RegionSelectorForm())
		{
			bool stoppedEarly = false;
			for (int miss = 0; miss < 4; miss++)
			{
				stoppedEarly |= missSelector.SimulateAlignmentMissForTest();
			}
			bool stoppedAtLimit = missSelector.SimulateAlignmentMissForTest();
			CaptureResult? missResult = null;
			missSelector.CaptureFinished += (object? _, CaptureResult result) => missResult = result;
			missSelector.FinishCapture();
			bool missGuard = !stoppedEarly
				&& stoppedAtLimit
				&& missSelector.IncompleteForTest
				&& missResult?.Status == CaptureResultStatus.Failed;
			Console.WriteLine($"  [连续失配] 前 4 次继续观察、第 5 次停止并拒绝导出\u3000提前停止={stoppedEarly}\u3000第5次停止={stoppedAtLimit}\u3000结果={missResult?.Status}\u3000{(missGuard ? "PASS" : "FAIL")}");
			if (missGuard)
			{
				num++;
			}
		}
		num2++;
                using (RegionSelectorForm cancelMissSelector = new RegionSelectorForm())
                {
                        for (int cancelMiss = 0; cancelMiss < 5; cancelMiss++)
                        {
                                cancelMissSelector.SimulateAlignmentMissForTest();
                        }
                        CaptureResult? cancelMissResult = null;
                        cancelMissSelector.CaptureFinished += (object? _, CaptureResult result) => cancelMissResult = result;
                        cancelMissSelector.CancelCaptureForTest();
                        bool cancelMissGuard = cancelMissSelector.IncompleteForTest
                                && cancelMissResult?.Status == CaptureResultStatus.Failed;
                        Console.WriteLine($"  [失配后取消] 不完整结果不得被覆盖为取消\u3000结果={cancelMissResult?.Status}\u3000{(cancelMissGuard ? "PASS" : "FAIL")}");
                        if (cancelMissGuard)
                        {
                                num++;
                        }
                }
                num2++;
		ScreenFrame page9 = Tile(FakePage(200, 150), 8);
		ScreenFrame prev9 = Slice(page9, 0, 300);
		ScreenFrame next9 = Slice(page9, 100, 300);
		bool flag20 = FrameStitcher.TryEstimateOffset(prev9, next9, out var dh9, out score6, 100) && dh9 == 100;
		bool flag21 = FrameStitcher.TryEstimateOffset(prev9, next9, out var dh10, out score6, -50) && dh10 == -50;
		Console.WriteLine($"  [周期内容] hint=+100 得 {dh9,4}\u3000hint= -50 得 {dh10,4}\u3000{((flag20 & flag21) ? "PASS" : "FAIL")}");
		if (flag20 & flag21)
		{
			num++;
		}
		array = new int[2] { 12, 16 };
		foreach (int num6 in array)
		{
			num2++;
			ScreenFrame page10 = SparsePage(200, 2200, num6);
			ScreenFrame prev10 = Slice(page10, 400, 300);
			ScreenFrame next10 = Slice(page10, 500, 300);
			bool flag22 = FrameStitcher.TryEstimateOffset(prev10, next10, out var dh11, out var score8) && dh11 == 100;
			Console.WriteLine($"  [行结构  ] 每 {num6,2} 行 2 行文字带\u3000期望 dh= 100\u3000实测 dh={dh11,4}\u3000score={score8,6:F2}\u3000{(flag22 ? "PASS" : "FAIL")}");
			if (flag22)
			{
				num++;
			}
		}
		num2++;
		ScreenFrame page11 = Tile(FakePage(200, 150), 8);
		ScreenFrame prev11 = Slice(page11, 0, 300);
		ScreenFrame next11 = Slice(page11, 100, 300);
		bool flag23 = FrameStitcher.TryEstimateOffset(prev11, next11, out var dh12, out var score9);
		bool flag24 = !flag23 || score9 <= 1.0;
		Console.WriteLine("  [无先验  ] 周期 150、不给上一步位移\u3000" + (flag23 ? $"实测 dh={dh12,4}\u3000score={score9,6:F2}" : "判为未确定（不猜方向）") + "\u3000" + (flag24 ? "PASS" : "FAIL"));
		if (flag24)
		{
			num++;
		}
		(string, int, bool, string, bool)[] array2 = new (string, int, bool, string, bool)[8]
		{
			("tile48", -100, false, "反向·周期 48", true),
			("tile48", -100, true, "反向·周期 48 + 停顿", true),
			("sparse16", -100, true, "反向·行结构 16 + 停顿", false),
			("fake", -100, true, "反向·无周期 + 停顿", false),
			("tile48", -96, true, "反向·周期 48、步长 96", true),
			("fake", 100, true, "正向·无周期 + 停顿", false),
			("sparse16", 100, true, "正向·行结构 16 + 停顿", false),
			("tile48", 100, true, "正向·周期 48 + 停顿", true)
		};
		for (int i = 0; i < array2.Length; i++)
		{
			(string, int, bool, string, bool) tuple = array2[i];
			string item = tuple.Item1;
			int item2 = tuple.Item2;
			bool item3 = tuple.Item3;
			string item4 = tuple.Item4;
			bool item5 = tuple.Item5;
			num2++;
			ScreenFrame screenFrame2;
			if (item == "tile48")
			{
				screenFrame2 = Tile(FakePage(200, 48), 63);
			}
			else
			{
				screenFrame2 = ((!(item == "sparse16")) ? FakePage(200, 3000) : SparsePage(200, 3000, 16));
			}
			ScreenFrame page12 = screenFrame2;
			List<int> list = new List<int>();
			for (int k = 0; k < 10; k++)
			{
				list.Add(item2);
				if (item3)
				{
					list.Add(0);
				}
			}
			int num7 = ((item2 < 0) ? (item2 * 10) : 0);
			int num8 = 300 + ((item2 < 0) ? (-num7) : (item2 * 10));
			int startTop = ((item2 < 0) ? 1500 : 500);
			(int MinCursor, int Rows, bool ContentOk) tuple2 = ReverseScroll(page12, startTop, 300, list.ToArray());
			int item6 = tuple2.MinCursor;
			int item7 = tuple2.Rows;
			bool item8 = tuple2.ContentOk;
			bool flag25 = ((!item5) ? ((item6 == num7 && item7 == num8) & item8) : (item8 && item6 <= 0 && item6 >= num7));
			Console.WriteLine($"  [反向滚动] {item4,-18}\u3000min={item6,6}（期望 {num7}）\u3000行数={item7,5}（期望 {num8}）\u3000内容对齐={item8}\u3000{(flag25 ? "PASS" : "FAIL")}");
			if (flag25)
			{
				num++;
			}
		}
		array = new int[3] { 0, 2, 8 };
		foreach (int num9 in array)
		{
			num2++;
			ScreenFrame page13 = LowContrastPage(200, 1400);
			ScreenFrame prev12 = AddNoise(Slice(page13, 0, 300), num9, 11);
			ScreenFrame next12 = AddNoise(Slice(page13, 100, 300), num9, 22);
			bool flag26 = FrameStitcher.TryEstimateOffset(prev12, next12, out var dh13, out var score10) && dh13 == 100;
			Console.WriteLine($"  [低对比度] 帧间噪声 σ={num9}\u3000期望 dh= 100\u3000实测 dh={dh13,4}\u3000score={score10,6:F2}\u3000{(flag26 ? "PASS" : "FAIL")}");
			if (flag26)
			{
				num++;
			}
		}
		num2++;
		ScreenFrame page14 = FakePage(200, 4000);
		List<int> list2 = new List<int>();
		for (int l = 0; l < 5; l++)
		{
			list2.Add(100);
			list2.Add(0);
		}
		list2.Add(-600);
		list2.Add(0);
		for (int m = 0; m < 2; m++)
		{
			list2.Add(-100);
			list2.Add(0);
		}
		(int MinCursor, int Rows, bool ContentOk) tuple3 = ReverseScroll(page14, 1000, 300, list2.ToArray());
		int item9 = tuple3.MinCursor;
		int item10 = tuple3.Rows;
		bool item11 = tuple3.ContentOk;
		bool flag27 = (item9 == -300 && item10 == 1100) & item11;
		Console.WriteLine($"  [首帧回退] min={item9,6}（期望 -300）\u3000行数={item10,5}（期望 1100）\u3000内容对齐={item11}\u3000{(flag27 ? "PASS" : "FAIL")}");
		if (flag27)
		{
			num++;
		}
		num2++;
		ScreenFrame page15 = SparsePage(200, 4000, 24);
		List<int> list3 = new List<int>();
		for (int n = 0; n < 4; n++)
		{
			list3.Add(-400);
			list3.Add(0);
		}
		for (int num10 = 0; num10 < 6; num10++)
		{
			list3.Add(-150);
			list3.Add(0);
		}
		(int MinCursor, int Rows, bool ContentOk) tuple4 = ReverseScroll(page15, 2500, 300, list3.ToArray(), rebaseline: true, trace: true);
		int item12 = tuple4.MinCursor;
		int item13 = tuple4.Rows;
		bool item14 = tuple4.ContentOk;
		bool flag28 = item14;
		Console.WriteLine($"  [反向大跳] min={item12,6}\u3000行数={item13,5}\u3000内容对齐={item14}" + "（可少不可错）\u3000" + (flag28 ? "PASS" : "FAIL"));
		if (flag28)
		{
			num++;
		}
		int[] sparseGaps = new int[5] { 24, 32, 40, 48, 64 };
		foreach (int sparseGap in sparseGaps)
		{
			num2++;
			ScreenFrame sparsePage = SparseColumnPage(320, 1800, sparseGap);
			ScreenFrame sparsePrev = Slice(sparsePage, 200, 320);
			ScreenFrame sparseNext = Slice(sparsePage, 300, 320);
			bool sparseAligned = FrameStitcher.TryEstimateOffset(sparsePrev, sparseNext, out int sparseDh, out double sparseScore) && sparseDh == 100;
			Console.WriteLine($"  [稀疏页面] 每 {sparseGap,2} 行少量文字\u3000期望 dh= 100\u3000实测 dh={sparseDh,4}\u3000score={sparseScore,6:F2}\u3000{(sparseAligned ? "PASS" : "FAIL")}");
			if (sparseAligned)
			{
				num++;
			}
		}
		num2++;
		ScreenFrame sparseWidePage = SparseColumnPage(1920, 3200, 48);
		ScreenFrame sparseWidePrev = Slice(sparseWidePage, 300, 1000);
		ScreenFrame sparseWideNext = Slice(sparseWidePage, 400, 1000);
        _ = FrameStitcher.TryEstimateOffset(sparseWidePrev, sparseWideNext, out _, out _);
		Stopwatch sparseWatch = Stopwatch.StartNew();
		bool sparseWideAligned = FrameStitcher.TryEstimateOffset(sparseWidePrev, sparseWideNext, out int sparseWideDh, out double sparseWideScore) && sparseWideDh == 100;
		sparseWatch.Stop();
		bool sparseWidePass = sparseWideAligned && sparseWatch.ElapsedMilliseconds < 250;
		Console.WriteLine($"  [稀疏大屏] 1920×1000、少量文字\u3000实测 dh={sparseWideDh,4}\u3000score={sparseWideScore,6:F2}\u3000{sparseWatch.ElapsedMilliseconds,4} ms（须 <250ms）\u3000{(sparseWidePass ? "PASS" : "FAIL")}");
		if (sparseWidePass)
		{
			num++;
		}
		num2++;
		ScreenFrame dynamicPage = RandomPage(320, 1800, 20261118);
		ScreenFrame dynamicPrev = WithBottomOverlay(Slice(dynamicPage, 200, 1000), DynamicBand(320, 220, 31));
		ScreenFrame dynamicNext = WithBottomOverlay(Slice(dynamicPage, 300, 1000), DynamicBand(320, 220, 97));
		bool dynamicAligned = FrameStitcher.TryEstimateOffset(dynamicPrev, dynamicNext, out int dynamicDh, out double dynamicScore) && dynamicDh == 100;
		bool dynamicMovedStill = FrameStitcher.IsNearlyStatic(dynamicPrev, dynamicNext, out double dynamicStillScore);
		bool dynamicPass = dynamicAligned && !dynamicMovedStill;
		Console.WriteLine($"  [动态区域] 底部 22% 内容持续变化\u3000期望 dh= 100\u3000实测 dh={dynamicDh,4}\u3000score={dynamicScore,6:F2}\u3000移动误判静止={dynamicMovedStill}\u3000{(dynamicPass ? "PASS" : "FAIL")}");
		if (dynamicPass)
		{
			num++;
		}
		num2++;
		ScreenFrame stillDynamicTop = WithBottomOverlay(Slice(dynamicPage, 200, 1000), DynamicBand(320, 220, 31));
		ScreenFrame stillDynamicBottom = WithBottomOverlay(Slice(dynamicPage, 200, 1000), DynamicBand(320, 220, 97));
		bool stillDynamic = FrameStitcher.IsNearlyStatic(stillDynamicTop, stillDynamicBottom, out double stillDynamicScore);
		bool stillDynamicOffset = FrameStitcher.TryEstimateOffset(stillDynamicTop, stillDynamicBottom, out int stillDynamicDh, out double _) && stillDynamicDh == 0;
		bool stillDynamicPass = stillDynamic && stillDynamicOffset;
		Console.WriteLine($"  [动态底栏] 页面未滚动、底部 22% 持续变化\u3000判为静止={stillDynamic}\u3000实测 dh={stillDynamicDh}\u3000{(stillDynamicPass ? "PASS" : "FAIL")}");
		if (stillDynamicPass)
		{
			num++;
		}
		num2++;
		ScreenFrame sparseStillPage = SparseColumnPage(320, 1800, 40);
		ScreenFrame sparseStillTop = WithBottomOverlay(Slice(sparseStillPage, 200, 1000), DynamicBand(320, 220, 31));
		ScreenFrame sparseStillBottom = WithBottomOverlay(Slice(sparseStillPage, 200, 1000), DynamicBand(320, 220, 97));
		bool sparseStillDynamic = FrameStitcher.IsNearlyStatic(sparseStillTop, sparseStillBottom, out double _);
		bool sparseStillOffset = FrameStitcher.TryEstimateOffset(sparseStillTop, sparseStillBottom, out int sparseStillDh, out double _) && sparseStillDh == 0;
		bool sparseStillPass = sparseStillDynamic && sparseStillOffset;
		Console.WriteLine($"  [稀疏动态底栏] 页面未滚动、文字稀疏、底部变化\u3000实测 dh={sparseStillDh}\u3000{(sparseStillPass ? "PASS" : "FAIL")}");
		if (sparseStillPass)
		{
			num++;
		}
		num2++;
		ScreenFrame largeDynamicStillTop = WithBottomOverlay(Slice(dynamicPage, 200, 1000), NoiseBand(320, 600, 31));
		ScreenFrame largeDynamicStillBottom = WithBottomOverlay(Slice(dynamicPage, 200, 1000), NoiseBand(320, 600, 97));
		bool largeDynamicStill = FrameStitcher.IsNearlyStatic(largeDynamicStillTop, largeDynamicStillBottom, out double largeDynamicStillScore);
		bool largeDynamicSettled = FrameStitcher.IsSettled(largeDynamicStillTop, largeDynamicStillBottom, out double _);
		bool largeDynamicStillOffset = FrameStitcher.TryEstimateOffset(largeDynamicStillTop, largeDynamicStillBottom, out int largeDynamicStillDh, out double _) && largeDynamicStillDh == 0;
		bool largeDynamicStillPass = largeDynamicStill && largeDynamicSettled && largeDynamicStillOffset;
		Console.WriteLine($"  [大动态静止] 页面未滚动、底部 60% 持续变化\u3000判为静止={largeDynamicStill}\u3000停稳={largeDynamicSettled}\u3000score={largeDynamicStillScore:F2}\u3000实测 dh={largeDynamicStillDh}\u3000{(largeDynamicStillPass ? "PASS" : "FAIL")}");
		if (largeDynamicStillPass)
		{
			num++;
		}
		num2++;
		ScreenFrame largeDynamicMovedPrev = WithBottomOverlay(Slice(dynamicPage, 200, 1000), NoiseBand(320, 600, 31));
		ScreenFrame largeDynamicMovedNext = WithBottomOverlay(Slice(dynamicPage, 300, 1000), NoiseBand(320, 600, 97));
		bool largeDynamicMovedAligned = FrameStitcher.TryEstimateOffset(largeDynamicMovedPrev, largeDynamicMovedNext, out int largeDynamicMovedDh, out double largeDynamicMovedScore) && largeDynamicMovedDh == 100;
		bool largeDynamicMovedSettled = FrameStitcher.IsSettled(largeDynamicMovedPrev, largeDynamicMovedNext, out double _);
		bool largeDynamicMovedPass = largeDynamicMovedAligned && !largeDynamicMovedSettled;
		Console.WriteLine($"  [大动态滚动] 页面滚动 100 行、底部 60% 持续变化\u3000期望 dh= 100\u3000实测 dh={largeDynamicMovedDh,4}\u3000score={largeDynamicMovedScore,6:F2}\u3000误判停稳={largeDynamicMovedSettled}\u3000{(largeDynamicMovedPass ? "PASS" : "FAIL")}");
		if (largeDynamicMovedPass)
		{
			num++;
		}
		num2++;
		ScreenFrame largeDynamicFixedHeader = FakePage(320, 400);
		ScreenFrame largeDynamicFixedStillTop = WithFixedBars(WithBottomOverlay(Slice(dynamicPage, 200, 1000), NoiseBand(320, 600, 31)), largeDynamicFixedHeader, largeDynamicFixedHeader, 400, 0);
		ScreenFrame largeDynamicFixedStillBottom = WithFixedBars(WithBottomOverlay(Slice(dynamicPage, 200, 1000), NoiseBand(320, 600, 97)), largeDynamicFixedHeader, largeDynamicFixedHeader, 400, 0);
		bool largeDynamicFixedStill = FrameStitcher.IsNearlyStatic(largeDynamicFixedStillTop, largeDynamicFixedStillBottom, out double largeDynamicFixedStillScore);
		bool largeDynamicFixedSettled = FrameStitcher.IsSettled(largeDynamicFixedStillTop, largeDynamicFixedStillBottom, out double _);
		bool largeDynamicFixedStillOffset = FrameStitcher.TryEstimateOffset(largeDynamicFixedStillTop, largeDynamicFixedStillBottom, out int largeDynamicFixedStillDh, out double _) && largeDynamicFixedStillDh == 0;
		bool largeDynamicFixedStillPass = largeDynamicFixedStill && largeDynamicFixedSettled && largeDynamicFixedStillOffset;
		Console.WriteLine($"  [大动态固定头] 顶部 40% 固定、底部 60% 动态、页面未滚动\u3000判为静止={largeDynamicFixedStill}\u3000停稳={largeDynamicFixedSettled}\u3000score={largeDynamicFixedStillScore:F2}\u3000实测 dh={largeDynamicFixedStillDh}\u3000{(largeDynamicFixedStillPass ? "PASS" : "FAIL")}");
		if (largeDynamicFixedStillPass)
		{
			num++;
		}
		num2++;
		ScreenFrame largeDynamicSmallHeader = FakePage(320, 200);
		ScreenFrame largeDynamicFixedMovedTop = WithFixedBars(WithBottomOverlay(Slice(dynamicPage, 200, 1000), NoiseBand(320, 600, 31)), largeDynamicSmallHeader, largeDynamicSmallHeader, 200, 0);
		ScreenFrame largeDynamicFixedMovedBottom = WithFixedBars(WithBottomOverlay(Slice(dynamicPage, 300, 1000), NoiseBand(320, 600, 97)), largeDynamicSmallHeader, largeDynamicSmallHeader, 200, 0);
		bool largeDynamicFixedMovedAligned = FrameStitcher.TryEstimateOffset(largeDynamicFixedMovedTop, largeDynamicFixedMovedBottom, out int largeDynamicFixedMovedDh, out double largeDynamicFixedMovedScore) && largeDynamicFixedMovedDh == 100;
		bool largeDynamicFixedMovedSettled = FrameStitcher.IsSettled(largeDynamicFixedMovedTop, largeDynamicFixedMovedBottom, out double _);
		bool largeDynamicFixedMovedPass = largeDynamicFixedMovedAligned && !largeDynamicFixedMovedSettled;
		Console.WriteLine($"  [大动态固定头] 顶部 20% 固定、底部 60% 动态、页面滚动 100 行\u3000期望 dh= 100\u3000实测 dh={largeDynamicFixedMovedDh,4}\u3000score={largeDynamicFixedMovedScore,6:F2}\u3000误判停稳={largeDynamicFixedMovedSettled}\u3000{(largeDynamicFixedMovedPass ? "PASS" : "FAIL")}");
		if (largeDynamicFixedMovedPass)
		{
			num++;
		}
		num2++;
		ScreenFrame veryDynamicStillTop = WithBottomOverlay(Slice(dynamicPage, 200, 1000), NoiseBand(320, 800, 31));
		ScreenFrame veryDynamicStillBottom = WithBottomOverlay(Slice(dynamicPage, 200, 1000), NoiseBand(320, 800, 97));
		bool veryDynamicStill = FrameStitcher.IsNearlyStatic(veryDynamicStillTop, veryDynamicStillBottom, out double _);
		bool veryDynamicSettled = FrameStitcher.IsSettled(veryDynamicStillTop, veryDynamicStillBottom, out double _);
		bool veryDynamicStillOffset = FrameStitcher.TryEstimateOffset(veryDynamicStillTop, veryDynamicStillBottom, out int veryDynamicStillDh, out double veryDynamicStillScore) && veryDynamicStillDh == 0;
		bool veryDynamicStillPass = veryDynamicStill && veryDynamicSettled && veryDynamicStillOffset;
		Console.WriteLine($"  [极高动态静止] 底部 80% 持续变化\u3000判为静止={veryDynamicStill}\u3000停稳={veryDynamicSettled}\u3000score={veryDynamicStillScore:F2}\u3000实测 dh={veryDynamicStillDh}\u3000{(veryDynamicStillPass ? "PASS" : "FAIL")}");
		if (veryDynamicStillPass)
		{
			num++;
		}
		num2++;
		ScreenFrame veryDynamicMovedTop = WithBottomOverlay(Slice(dynamicPage, 200, 1000), NoiseBand(320, 800, 31));
		ScreenFrame veryDynamicMovedBottom = WithBottomOverlay(Slice(dynamicPage, 300, 1000), NoiseBand(320, 800, 97));
		bool veryDynamicMovedAligned = FrameStitcher.TryEstimateOffset(veryDynamicMovedTop, veryDynamicMovedBottom, out int veryDynamicMovedDh, out double veryDynamicMovedScore) && veryDynamicMovedDh == 100;
		bool veryDynamicMovedSettled = FrameStitcher.IsSettled(veryDynamicMovedTop, veryDynamicMovedBottom, out double _);
		bool veryDynamicMovedPass = veryDynamicMovedAligned && !veryDynamicMovedSettled;
		Console.WriteLine($"  [极高动态滚动] 底部 80% 持续变化、页面滚动 100 行\u3000期望 dh= 100\u3000实测 dh={veryDynamicMovedDh,4}\u3000score={veryDynamicMovedScore,6:F2}\u3000误判停稳={veryDynamicMovedSettled}\u3000{(veryDynamicMovedPass ? "PASS" : "FAIL")}");
		if (veryDynamicMovedPass)
		{
			num++;
		}
		num2++;
		ScreenFrame topDynamicPrev = WithTopOverlay(Slice(dynamicPage, 200, 1000), DynamicBand(320, 300, 31));
		ScreenFrame topDynamicNext = WithTopOverlay(Slice(dynamicPage, 300, 1000), DynamicBand(320, 300, 97));
		bool topDynamicAligned = FrameStitcher.TryEstimateOffset(topDynamicPrev, topDynamicNext, out int topDynamicDh, out double topDynamicScore) && topDynamicDh == 100;
		bool topDynamicSettled = FrameStitcher.IsSettled(topDynamicPrev, topDynamicNext, out double _);
		bool topDynamicPass = topDynamicAligned && !topDynamicSettled;
		Console.WriteLine($"  [顶部动态] 顶部 30% 持续变化、页面滚动 100 行\u3000期望 dh= 100\u3000实测 dh={topDynamicDh,4}\u3000score={topDynamicScore,6:F2}\u3000误判停稳={topDynamicSettled}\u3000{(topDynamicPass ? "PASS" : "FAIL")}");
		if (topDynamicPass)
		{
			num++;
		}
		num2++;
		ScreenFrame periodicDynamicPage = Tile(FakePage(200, 48), 63);
		ScreenFrame periodicDynamicPrev = WithBottomOverlay(Slice(periodicDynamicPage, 700, 1000), NoiseBand(200, 400, 31));
		ScreenFrame periodicDynamicNext = WithBottomOverlay(Slice(periodicDynamicPage, 800, 1000), NoiseBand(200, 400, 97));
		bool periodicDynamicAligned = FrameStitcher.TryEstimateOffset(periodicDynamicPrev, periodicDynamicNext, out int periodicDynamicDh, out double periodicDynamicScore) && periodicDynamicDh == 100;
		bool periodicDynamicUnhintedSafe = !periodicDynamicAligned || periodicDynamicDh == 100;
		bool periodicDynamicHinted = FrameStitcher.TryEstimateOffset(periodicDynamicPrev, periodicDynamicNext, out int periodicDynamicHintDh, out double periodicDynamicHintScore, 100) && periodicDynamicHintDh == 100;
		bool periodicDynamicPass = periodicDynamicUnhintedSafe && periodicDynamicHinted;
		Console.WriteLine($"  [周期+动态] 周期卡片 48 行、底部 40% 动态、页面滚动 100 行\u3000无提示={(periodicDynamicAligned ? $"dh={periodicDynamicDh}" : "拒绝多解")}\u3000提示 dh={periodicDynamicHintDh,4}\u3000score={periodicDynamicScore,6:F2}/{periodicDynamicHintScore,6:F2}\u3000{(periodicDynamicPass ? "PASS" : "FAIL")}");
		if (periodicDynamicPass)
		{
			num++;
		}
		num2++;
		ScreenFrame dynamicWidePage = RandomPage(1920, 3200, 20261119);
		ScreenFrame dynamicWidePrev = WithBottomOverlay(Slice(dynamicWidePage, 300, 1000), NoiseBand(1920, 600, 31));
		ScreenFrame dynamicWideNext = WithBottomOverlay(Slice(dynamicWidePage, 400, 1000), NoiseBand(1920, 600, 97));
		Stopwatch dynamicWideWatch = Stopwatch.StartNew();
		bool dynamicWideAligned = FrameStitcher.TryEstimateOffset(dynamicWidePrev, dynamicWideNext, out int dynamicWideDh, out double dynamicWideScore) && dynamicWideDh == 100;
		dynamicWideWatch.Stop();
		bool dynamicWidePass = dynamicWideAligned && dynamicWideWatch.ElapsedMilliseconds < 500;
		Console.WriteLine($"  [动态大屏] 1920×1000、底部 60% 动态\u3000期望 dh= 100\u3000实测 dh={dynamicWideDh,4}\u3000score={dynamicWideScore,6:F2}\u3000{dynamicWideWatch.ElapsedMilliseconds,4} ms（须 <500ms）\u3000{(dynamicWidePass ? "PASS" : "FAIL")}");
		if (dynamicWidePass)
		{
			num++;
		}
		num2++;
		ScreenFrame largeFixedHeader = FakePage(320, 400);
		ScreenFrame fixedHeaderMovedPrev = WithFixedBars(Slice(dynamicPage, 200, 1000), largeFixedHeader, largeFixedHeader, 400, 0);
		ScreenFrame fixedHeaderMovedNext = WithFixedBars(Slice(dynamicPage, 300, 1000), largeFixedHeader, largeFixedHeader, 400, 0);
		bool fixedHeaderMovedAligned = FrameStitcher.TryEstimateOffset(fixedHeaderMovedPrev, fixedHeaderMovedNext, out int fixedHeaderMovedDh, out double fixedHeaderMovedScore) && fixedHeaderMovedDh == 100;
		bool fixedHeaderMovedSettled = FrameStitcher.IsSettled(fixedHeaderMovedPrev, fixedHeaderMovedNext, out double _);
		bool fixedHeaderMovedPass = fixedHeaderMovedAligned && !fixedHeaderMovedSettled;
		Console.WriteLine($"  [大固定区] 顶部 40% 固定、页面滚动 100 行\u3000期望 dh= 100\u3000实测 dh={fixedHeaderMovedDh,4}\u3000score={fixedHeaderMovedScore,6:F2}\u3000误判停稳={fixedHeaderMovedSettled}\u3000{(fixedHeaderMovedPass ? "PASS" : "FAIL")}");
		if (fixedHeaderMovedPass)
		{
			num++;
		}
		num2++;
		int[] rapidSteps = new int[7] { -80, 180, 300, 260, -140, 120, 420 };
		ScreenFrame rapidPage = RandomPage(360, 3600, 20261122);
		(int MinCursor, int Rows, bool ContentOk) rapidResult = ReverseScroll(rapidPage, 700, 520, rapidSteps);
		int rapidCursor = 0;
		int rapidMin = 0;
		int rapidMax = 0;
		foreach (int rapidStep in rapidSteps)
		{
			rapidCursor += rapidStep;
			rapidMin = Math.Min(rapidMin, rapidCursor);
			rapidMax = Math.Max(rapidMax, rapidCursor);
		}
		int rapidExpectedRows = 520 + rapidMax - rapidMin;
		bool rapidPass = rapidResult.ContentOk
			&& rapidResult.MinCursor == rapidMin
			&& rapidResult.Rows == rapidExpectedRows;
		Console.WriteLine($"  [快速多步长] 正反交替 7 段、最大 420 行\u3000min={rapidResult.MinCursor}（期望 {rapidMin}）\u3000行数={rapidResult.Rows}（期望 {rapidExpectedRows}）\u3000内容对齐={rapidResult.ContentOk}\u3000{(rapidPass ? "PASS" : "FAIL")}");
		if (rapidPass)
		{
			num++;
		}
		num2++;
		ScreenFrame tinyPage = FakePage(220, 2200);
		int[] tinyShifts = new int[7] { 1, 2, 3, 4, 5, 6, 7 };
		bool tinySafe = true;
		int tinyExact = 0;
		foreach (int tinyShift in tinyShifts)
		{
			bool tinyTrusted = FrameStitcher.TryEstimateOffset(
				Slice(tinyPage, 400, 420),
				Slice(tinyPage, 400 + tinyShift, 420),
				out int tinyDh,
				out double _);
			if (tinyTrusted && tinyDh == tinyShift)
			{
				tinyExact++;
			}
			else if (tinyTrusted)
			{
				tinySafe = false;
			}
		}
		bool tinyPass = tinySafe;
		Console.WriteLine($"  [极小位移] 1–7 行平滑移动\u3000安全={tinySafe}\u3000可确认={tinyExact}/{tinyShifts.Length}\u3000{(tinyPass ? "PASS" : "FAIL")}");
		if (tinyPass)
		{
			num++;
		}
		num2++;
		ScreenFrame fixedMatrixPage = RandomPage(360, 4200, 20261123);
		ScreenFrame fixedMatrixTop = FakePage(360, 260);
		ScreenFrame fixedMatrixBottom = FakePage(360, 260);
		(int Top, int Bottom, int Shift)[] fixedMatrix =
		{
			(80, 80, 120),
			(160, 40, 120),
			(40, 160, 120),
			(120, 120, 90),
			(220, 60, 180)
		};
		bool fixedMatrixPass = true;
		string fixedMatrixDetail = string.Empty;
		foreach (var fixedCase in fixedMatrix)
		{
			ScreenFrame matrixPrev = WithFixedBars(Slice(fixedMatrixPage, 600, 800), fixedMatrixTop, fixedMatrixBottom, fixedCase.Top, fixedCase.Bottom);
			ScreenFrame matrixNext = WithFixedBars(Slice(fixedMatrixPage, 600 + fixedCase.Shift, 800), fixedMatrixTop, fixedMatrixBottom, fixedCase.Top, fixedCase.Bottom);
			bool matrixAligned = FrameStitcher.TryEstimateOffset(matrixPrev, matrixNext, out int matrixDh, out double _) && matrixDh == fixedCase.Shift;
			fixedMatrixPass &= matrixAligned;
			fixedMatrixDetail += $"{fixedCase.Top}/{fixedCase.Bottom}:{matrixDh} ";
		}
		Console.WriteLine($"  [固定栏矩阵] 顶/底占比 10%–27.5%\u3000结果 {fixedMatrixDetail.Trim()}\u3000{(fixedMatrixPass ? "PASS" : "FAIL")}");
		if (fixedMatrixPass)
		{
			num++;
		}
		num2++;
		ScreenFrame dynamicPositionPage = RandomPage(320, 4200, 20261124);
		(string Name, int Top, int Height, int Shift, int SeedA, int SeedB)[] dynamicPositions =
		{
			("顶部+", 0, 360, 100, 31, 97),
			("顶部-", 20, 300, -100, 41, 107),
			("中部+", 270, 360, 100, 51, 117),
			("中部-", 300, 300, -100, 61, 127),
			("底部+", 540, 360, 100, 71, 137),
			("底部-", 600, 300, -100, 81, 147)
		};
		bool dynamicPositionPass = true;
		string dynamicPositionDetail = string.Empty;
		foreach (var bandCase in dynamicPositions)
		{
			ScreenFrame bandPrev = Slice(dynamicPositionPage, 900, 900);
			ScreenFrame bandNext = Slice(dynamicPositionPage, 900 + bandCase.Shift, 900);
			bandPrev = WithOverlayAt(bandPrev, NoiseBand(320, bandCase.Height, bandCase.SeedA), bandCase.Top);
			bandNext = WithOverlayAt(bandNext, NoiseBand(320, bandCase.Height, bandCase.SeedB), bandCase.Top);
			bool bandAligned = FrameStitcher.TryEstimateOffset(bandPrev, bandNext, out int bandDh, out double _) && bandDh == bandCase.Shift;
			bool bandSettled = FrameStitcher.IsSettled(bandPrev, bandNext, out double _);
			dynamicPositionPass &= bandAligned && !bandSettled;
			dynamicPositionDetail += $"{bandCase.Name}:{bandDh} ";
		}
		Console.WriteLine($"  [动态方位] 顶/中/底 30%–40% 动态、正反滚动\u3000结果 {dynamicPositionDetail.Trim()}\u3000{(dynamicPositionPass ? "PASS" : "FAIL")}");
		if (dynamicPositionPass)
		{
			num++;
		}
		num2++;
		bool dynamicStillPositionPass = true;
		string dynamicStillPositionDetail = string.Empty;
		foreach (var bandCase in dynamicPositions)
		{
			ScreenFrame stillBase = Slice(dynamicPositionPage, 900, 900);
			ScreenFrame stillPrev = WithOverlayAt(stillBase, NoiseBand(320, bandCase.Height, bandCase.SeedA), bandCase.Top);
			ScreenFrame stillNext = WithOverlayAt(stillBase, NoiseBand(320, bandCase.Height, bandCase.SeedB), bandCase.Top);
			bool stillOffset = FrameStitcher.TryEstimateOffset(stillPrev, stillNext, out int stillDh, out double _) && stillDh == 0;
			bool stillSettled = FrameStitcher.IsSettled(stillPrev, stillNext, out double _);
			dynamicStillPositionPass &= stillOffset && stillSettled;
			dynamicStillPositionDetail += $"{bandCase.Name}:{stillDh} ";
		}
		Console.WriteLine($"  [动态静止方位] 顶/中/底持续动态、页面不动\u3000结果 {dynamicStillPositionDetail.Trim()}\u3000{(dynamicStillPositionPass ? "PASS" : "FAIL")}");
		if (dynamicStillPositionPass)
		{
			num++;
		}
		num2++;
		ScreenFrame sparseFixedPage = SparseColumnPage(400, 5200, 48);
		ScreenFrame sparseFixedTop = FakePage(400, 90);
		ScreenFrame sparseFixedPrev = WithFixedBars(
			WithBottomOverlay(Slice(sparseFixedPage, 600, 900), NoiseBand(400, 270, 31)),
			sparseFixedTop,
			sparseFixedTop,
			80,
			0);
		ScreenFrame sparseFixedNext = WithFixedBars(
			WithBottomOverlay(Slice(sparseFixedPage, 740, 900), NoiseBand(400, 270, 97)),
			sparseFixedTop,
			sparseFixedTop,
			80,
			0);
		bool sparseFixedAligned = FrameStitcher.TryEstimateOffset(sparseFixedPrev, sparseFixedNext, out int sparseFixedDh, out double _) && sparseFixedDh == 140;
		bool sparseFixedPass = sparseFixedAligned && !FrameStitcher.IsSettled(sparseFixedPrev, sparseFixedNext, out double _);
		Console.WriteLine($"  [稀疏固定动态] 稀疏列、顶部固定 80 行、底部动态 30%\u3000期望 dh= 140\u3000实测 dh={sparseFixedDh,4}\u3000{(sparseFixedPass ? "PASS" : "FAIL")}");
		if (sparseFixedPass)
		{
			num++;
		}
		num2++;
		ScreenFrame irregularSparsePage = SparseIrregularPage(400, 5200, 20261126);
		ScreenFrame irregularSparsePrev = WithFixedBars(
			WithBottomOverlay(Slice(irregularSparsePage, 600, 900), NoiseBand(400, 270, 131)),
			sparseFixedTop,
			sparseFixedTop,
			80,
			0);
		ScreenFrame irregularSparseNext = WithFixedBars(
			WithBottomOverlay(Slice(irregularSparsePage, 740, 900), NoiseBand(400, 270, 197)),
			sparseFixedTop,
			sparseFixedTop,
			80,
			0);
		bool irregularSparseAligned = FrameStitcher.TryEstimateOffset(irregularSparsePrev, irregularSparseNext, out int irregularSparseDh, out double _) && irregularSparseDh == 140;
		bool irregularSparsePass = irregularSparseAligned && !FrameStitcher.IsSettled(irregularSparsePrev, irregularSparseNext, out double _);
		Console.WriteLine($"  [非周期稀疏固定] 顶部固定 80 行、底部动态 30%\u3000期望 dh= 140\u3000实测 dh={irregularSparseDh,4}\u3000{(irregularSparsePass ? "PASS" : "FAIL")}");
		if (irregularSparsePass)
		{
			num++;
		}
		num2++;
		ScreenFrame interiorPage = RandomPage(320, 1600, 20261127);
		ScreenFrame interiorBase = Slice(interiorPage, 200, 900);
		ScreenFrame interiorPrev = WithOverlayAt(interiorBase, Slice(interiorPage, 600, 300), 300);
		ScreenFrame interiorNext = WithOverlayAt(interiorBase, Slice(interiorPage, 660, 300), 300);
		bool interiorTrusted = FrameStitcher.TryEstimateOffset(interiorPrev, interiorNext, out int interiorDh, out double _);
		bool interiorSettled = FrameStitcher.IsSettled(interiorPrev, interiorNext, out double _);
		bool interiorPass = interiorTrusted && interiorDh == 60 && !interiorSettled;
		Console.WriteLine($"  [内部滚动带] 中间 300 行独立滚动 60 行\u3000trusted={interiorTrusted}\u3000dh={interiorDh,4}\u3000停稳={interiorSettled}\u3000{(interiorPass ? "PASS" : "FAIL")}");
		if (interiorPass)
		{
			num++;
		}
		num2++;
		ScreenFrame staticOverlayPage = RandomPage(320, 1800, 20261213);
		ScreenFrame staticOverlayBaseTop = Slice(staticOverlayPage, 200, 900);
		ScreenFrame staticOverlayBaseBottom = Slice(staticOverlayPage, 260, 900);
		ScreenFrame staticOverlay = Slice(staticOverlayPage, 900, 300);
		ScreenFrame staticOverlayTop = WithOverlayAt(staticOverlayBaseTop, staticOverlay, 300);
		ScreenFrame staticOverlayBottom = WithOverlayAt(staticOverlayBaseBottom, staticOverlay, 300);
		var staticOverlayPrepared = FrameStitcher.PrepareAlignmentPair(
			staticOverlayTop,
			staticOverlayBottom,
			staticOverlayTop,
			60);
		bool staticOverlayTrusted = FrameStitcher.TryEstimateOffset(
			staticOverlayPrepared.Prev,
			staticOverlayPrepared.Next,
			out int staticOverlayDh,
			out double _,
			hint: 60);
		bool staticOverlayPass = staticOverlayTrusted && staticOverlayDh == 60;
		Console.WriteLine($"  [中央固定浮层] 中间 300 行固定覆盖、页面滚动 60 行\u3000trusted={staticOverlayTrusted}\u3000dh={staticOverlayDh,4}\u3000{(staticOverlayPass ? "PASS" : "FAIL")}");
		if (staticOverlayPass)
		{
			num++;
		}
		num2++;
		ScreenFrame dualDynamicPage = RandomPage(360, 3200, 20261128);
		ScreenFrame dualDynamicPrevBase = Slice(dualDynamicPage, 400, 900);
		ScreenFrame dualDynamicNextBase = Slice(dualDynamicPage, 520, 900);
		ScreenFrame dualDynamicPrev = WithOverlayAt(
			WithOverlayAt(dualDynamicPrevBase, NoiseBand(360, 180, 31), 0),
			NoiseBand(360, 180, 71),
			720);
		ScreenFrame dualDynamicNext = WithOverlayAt(
			WithOverlayAt(dualDynamicNextBase, NoiseBand(360, 180, 97), 0),
			NoiseBand(360, 180, 137),
			720);
		bool dualDynamicTrusted = FrameStitcher.TryEstimateOffset(dualDynamicPrev, dualDynamicNext, out int dualDynamicDh, out double _);
		bool dualDynamicSettled = FrameStitcher.IsSettled(dualDynamicPrev, dualDynamicNext, out double _);
		bool dualDynamicPass = dualDynamicTrusted && dualDynamicDh == 120 && !dualDynamicSettled;
		Console.WriteLine($"  [上下双动态] 顶部 20% + 底部 20% 动态、页面滚动 120 行\u3000trusted={dualDynamicTrusted}\u3000dh={dualDynamicDh,4}\u3000停稳={dualDynamicSettled}\u3000{(dualDynamicPass ? "PASS" : "FAIL")}");
		if (dualDynamicPass)
		{
			num++;
		}
		num2++;
		ScreenFrame lowContrastPage = LowContrastPage(360, 3200);
		ScreenFrame lowContrastPrev = WithBottomOverlay(
			AddNoise(Slice(lowContrastPage, 500, 800), 4, 11),
			NoiseBand(360, 260, 31));
		ScreenFrame lowContrastNext = WithBottomOverlay(
			AddNoise(Slice(lowContrastPage, 600, 800), 4, 22),
			NoiseBand(360, 260, 97));
		bool lowContrastAligned = FrameStitcher.TryEstimateOffset(lowContrastPrev, lowContrastNext, out int lowContrastDh, out double lowContrastScore) && lowContrastDh == 100;
		bool lowContrastPass = lowContrastAligned && !FrameStitcher.IsSettled(lowContrastPrev, lowContrastNext, out double _);
		Console.WriteLine($"  [低对比动态] 帧间噪声 σ=4、底部动态 32.5%\u3000期望 dh= 100\u3000实测 dh={lowContrastDh,4}\u3000score={lowContrastScore,6:F2}\u3000{(lowContrastPass ? "PASS" : "FAIL")}");
		if (lowContrastPass)
		{
			num++;
		}
		num2++;
		ScreenFrame fastLowContrastPage = LowContrastPage(360, 3800);
		ScreenFrame fastLowContrastPrev = WithBottomOverlay(
			AddNoise(Slice(fastLowContrastPage, 400, 800), 4, 41),
			NoiseBand(360, 260, 51));
		ScreenFrame fastLowContrastNext = WithBottomOverlay(
			AddNoise(Slice(fastLowContrastPage, 740, 800), 4, 42),
			NoiseBand(360, 260, 117));
		bool fastLowContrastTrusted = FrameStitcher.TryEstimateOffset(fastLowContrastPrev, fastLowContrastNext, out int fastLowContrastDh, out double fastLowContrastScore);
		bool fastLowContrastSettled = FrameStitcher.IsSettled(fastLowContrastPrev, fastLowContrastNext, out double _);
		bool fastLowContrastPass = fastLowContrastTrusted && fastLowContrastDh == 340 && !fastLowContrastSettled;
		Console.WriteLine($"  [低对比快速滚动] 单帧 340 行、σ=4、底部动态 32.5%\u3000trusted={fastLowContrastTrusted}\u3000dh={fastLowContrastDh,4}\u3000score={fastLowContrastScore,6:F2}\u3000{(fastLowContrastPass ? "PASS" : "FAIL")}");
		if (fastLowContrastPass)
		{
			num++;
		}
		num2++;
		(int Width, int Height, int Shift, int Seed)[] wideCases =
		{
			(1366, 768, 120, 101),
			(1920, 1080, 240, 102),
			(2560, 1440, 360, 103)
		};
		bool widePass = true;
		string wideDetail = string.Empty;
		foreach (var wideCase in wideCases)
		{
			ScreenFrame widePage = RandomPage(wideCase.Width, wideCase.Height + wideCase.Shift + 40, wideCase.Seed);
			ScreenFrame widePrev = Slice(widePage, 0, wideCase.Height);
			ScreenFrame wideNext = Slice(widePage, wideCase.Shift, wideCase.Height);
			Stopwatch wideStopwatch = Stopwatch.StartNew();
			bool wideAligned = FrameStitcher.TryEstimateOffset(widePrev, wideNext, out int wideDh, out double _) && wideDh == wideCase.Shift;
			wideStopwatch.Stop();
			bool casePass = wideAligned && wideStopwatch.ElapsedMilliseconds < 700;
			widePass &= casePass;
			wideDetail += $"{wideCase.Width}×{wideCase.Height}:{wideDh}/{wideStopwatch.ElapsedMilliseconds}ms ";
		}
		Console.WriteLine($"  [宽屏矩阵] 1366×768、1920×1080、2560×1440\u3000结果 {wideDetail.Trim()}\u3000{(widePass ? "PASS" : "FAIL")}");
		if (widePass)
		{
			num++;
		}
		num2++;
		ScreenFrame narrowContentPage = RandomPage(320, 2200, 20261125);
		ScreenFrame narrowContentHeader = FakePage(320, 220);
		ScreenFrame narrowContentPrev = WithFixedBars(
			WithBottomOverlay(Slice(narrowContentPage, 400, 1000), NoiseBand(320, 700, 31)),
			narrowContentHeader,
			narrowContentHeader,
			200,
			0);
		ScreenFrame narrowContentNext = WithFixedBars(
			WithBottomOverlay(Slice(narrowContentPage, 424, 1000), NoiseBand(320, 700, 97)),
			narrowContentHeader,
			narrowContentHeader,
			200,
			0);
		bool narrowTrusted = FrameStitcher.TryEstimateOffset(narrowContentPrev, narrowContentNext, out int narrowDh, out double _);
		bool narrowSafe = !narrowTrusted || narrowDh == 24;
		bool narrowPass = narrowSafe;
		Console.WriteLine($"  [极小可见内容] 仅中间 100 行可见、滚动 24 行\u3000trusted={narrowTrusted}\u3000dh={narrowDh,4}\u3000{(narrowPass ? "PASS" : "FAIL")}");
		if (narrowPass)
		{
			num++;
		}
		num2++;
		ScreenFrame fullDynamicPrev = NoiseBand(320, 900, 11);
		ScreenFrame fullDynamicNext = NoiseBand(320, 900, 12);
		bool fullDynamicTrusted = FrameStitcher.TryEstimateOffset(fullDynamicPrev, fullDynamicNext, out int fullDynamicDh, out double _);
		bool fullDynamicSettled = FrameStitcher.IsSettled(fullDynamicPrev, fullDynamicNext, out double _);
		bool fullDynamicPass = !fullDynamicTrusted && !fullDynamicSettled;
		Console.WriteLine($"  [全动态画面] 无稳定内容\u3000trusted={fullDynamicTrusted}\u3000dh={fullDynamicDh}\u3000停稳={fullDynamicSettled}\u3000{(fullDynamicPass ? "PASS" : "FAIL")}");
		if (fullDynamicPass)
		{
			num++;
		}
		num2++;
		ScreenFrame realignPage = FakePage(320, 1200);
		ScreenFrame realignFirst = Slice(realignPage, 150, 400);
		bool realignZeroAccepted = FrameStitcher.TryEstimateRelativeOffset(realignFirst, realignFirst, 0, out int realignZeroDh, out double _, out int _, out int _) && realignZeroDh == 0;
		bool realignPositiveAccepted = FrameStitcher.TryEstimateRelativeOffset(realignFirst, Slice(realignPage, 250, 400), 0, out int realignPositiveDh, out double _, out int _, out int _) && realignPositiveDh == 100;
		bool realignCursorAccepted = FrameStitcher.TryEstimateRelativeOffset(realignFirst, Slice(realignPage, 250, 400), 40, out int realignCursorDh, out double _, out int _, out int _) && realignCursorDh == 60;
		bool realignPass = realignZeroAccepted && realignPositiveAccepted && realignCursorAccepted;
		Console.WriteLine($"  [零位移重对齐] 零位移接受={realignZeroAccepted}\u3000正向={realignPositiveAccepted}\u3000游标校正={realignCursorAccepted}\u3000{(realignPass ? "PASS" : "FAIL")}");
		if (realignPass)
		{
			num++;
		}
		num2++;
		ScreenFrame stableFrame = SparseColumnPage(320, 1000, 40);
		ScreenFrame stableSlice = Slice(stableFrame, 200, 320);
		bool sameStill = FrameStitcher.IsNearlyStatic(stableSlice, stableSlice, out double stillScore);
		bool movedStill = false;
		double movedScore = 0.0;
		int[] stillShifts = new int[4] { 8, 16, 32, 64 };
		foreach (int stillShift in stillShifts)
		{
			bool shiftStill = FrameStitcher.IsNearlyStatic(stableSlice, Slice(stableFrame, 200 + stillShift, 320), out double shiftScore);
			movedStill |= shiftStill;
			movedScore = Math.Max(movedScore, shiftScore);
		}
		bool stillPass = sameStill && !movedStill && stillScore <= 1.0;
		Console.WriteLine($"  [停稳判定] 同帧 score={stillScore:F2}\u3000稀疏移动误判={movedStill}\u3000{(stillPass ? "PASS" : "FAIL")}");
		if (stillPass)
		{
			num++;
		}
		num2++;
		ScreenFrame periodicMovePage = Tile(FakePage(200, 48), 63);
		ScreenFrame periodicMovePrev = Slice(periodicMovePage, 700, 320);
		ScreenFrame periodicMoveNext = Slice(periodicMovePage, 720, 320);
		bool periodicMovedStill = FrameStitcher.IsNearlyStatic(periodicMovePrev, periodicMoveNext, out double periodicStillScore);
		Console.WriteLine($"  [周期内容] 页面移动 20 行\u3000判为静止={periodicMovedStill}\u3000score={periodicStillScore:F2}\u3000{(!periodicMovedStill ? "PASS" : "FAIL")}");
		if (!periodicMovedStill)
		{
			num++;
		}
		Console.WriteLine();
		Console.WriteLine((num == num2) ? $"全部通过：{num}/{num2}" : $"有失败：{num}/{num2} 通过");
                Environment.ExitCode = (num == num2) ? 0 : 1;
	}

	private static ScreenFrame FakePage(int w, int h)
	{
		int[] array = new int[w * h];
		byte[] array2 = new byte[w * h];
		Random random = new Random(20260101);
		for (int i = 0; i < h; i++)
		{
			for (int j = 0; j < w; j++)
			{
				byte b = (array2[i * w + j] = (byte)((j * 13 + i * 7 + random.Next(0, 6)) % 251));
				array[i * w + j] = -16777216 | (b << 16) | (b << 8) | b;
			}
		}
		return new ScreenFrame
		{
			Width = w,
			Height = h,
			Gray = array2,
			Pixels = array
		};
	}

	private static ScreenFrame RandomPage(int w, int h, int seed)
	{
		int[] array = new int[w * h];
		byte[] array2 = new byte[w * h];
		Random random = new Random(seed);
		for (int i = 0; i < array2.Length; i++)
		{
			byte value = (byte)random.Next(0, 256);
			array2[i] = value;
			array[i] = -16777216 | (value << 16) | (value << 8) | value;
		}
		return new ScreenFrame
		{
			Width = w,
			Height = h,
			Gray = array2,
			Pixels = array
		};
	}

	private static ScreenFrame Blank(int w, int h)
	{
		return new ScreenFrame
		{
			Width = w,
			Height = h,
			Gray = new byte[w * h],
			Pixels = new int[w * h]
		};
	}

	private static ScreenFrame Slice(ScreenFrame page, int top, int height)
	{
		int width = page.Width;
		byte[] array = new byte[width * height];
		int[] array2 = new int[width * height];
		Array.Copy(page.Gray, top * width, array, 0, width * height);
		Array.Copy(page.Pixels, top * width, array2, 0, width * height);
		return new ScreenFrame
		{
			Width = width,
			Height = height,
			Gray = array,
			Pixels = array2
		};
	}

	// 上下拼接两帧，用于构造"下半部内容滞后"的撕裂帧。
	private static ScreenFrame MergeFrames(ScreenFrame top, ScreenFrame bottom)
	{
		int width = top.Width;
		int height = top.Height + bottom.Height;
		int[] pixels = new int[width * height];
		byte[] gray = new byte[width * height];
		Array.Copy(top.Pixels, 0, pixels, 0, top.Pixels.Length);
		Array.Copy(top.Gray, 0, gray, 0, top.Gray.Length);
		Array.Copy(bottom.Pixels, 0, pixels, top.Pixels.Length, bottom.Pixels.Length);
		Array.Copy(bottom.Gray, 0, gray, top.Gray.Length, bottom.Gray.Length);
		return new ScreenFrame
		{
			Width = width,
			Height = height,
			Pixels = pixels,
			Gray = gray
		};
	}

	// 给左侧固定区域整体加一点亮度偏移，模拟真实页面里光标/悬停造成的细微变化。
	private static ScreenFrame AddPanelNoise(ScreenFrame frame, int panelWidth, int delta)
	{
		int[] pixels = (int[])frame.Pixels.Clone();
		byte[] gray = (byte[])frame.Gray.Clone();
		for (int y = 0; y < frame.Height; y++)
		{
			for (int x = 0; x < panelWidth && x < frame.Width; x++)
			{
				int index = y * frame.Width + x;
				int value = Math.Clamp(gray[index] + delta, 0, 255);
				gray[index] = (byte)value;
				pixels[index] = -16777216 | (value << 16) | (value << 8) | value;
			}
		}
		return new ScreenFrame
		{
			Width = frame.Width,
			Height = frame.Height,
			Pixels = pixels,
			Gray = gray
		};
	}

	// 在滚动内容左侧合成一块固定的侧栏区域，用于验证固定列检测与裁剪。
	private static ScreenFrame WithLeftPanel(ScreenFrame frame, ScreenFrame panel, int panelWidth)
	{
		panelWidth = Math.Min(panelWidth, Math.Min(frame.Width, panel.Width));
		int width = frame.Width;
		int height = frame.Height;
		int[] pixels = new int[width * height];
		byte[] gray = new byte[width * height];
		for (int y = 0; y < height; y++)
		{
			for (int x = 0; x < panelWidth; x++)
			{
				int panelIndex = y * panel.Width + x;
				int index = y * width + x;
				pixels[index] = panel.Pixels[panelIndex];
				gray[index] = panel.Gray[panelIndex];
			}
			for (int x = panelWidth; x < width; x++)
			{
				int sourceIndex = y * frame.Width + x;
				int index = y * width + x;
				pixels[index] = frame.Pixels[sourceIndex];
				gray[index] = frame.Gray[sourceIndex];
			}
		}
		return new ScreenFrame
		{
			Width = width,
			Height = height,
			Gray = gray,
			Pixels = pixels
		};
	}

	private static ScreenFrame WithFixedBottom(ScreenFrame frame, ScreenFrame fixedContent, int rows)
	{
		int width = frame.Width;
		byte[] array = (byte[])frame.Gray.Clone();
		int[] array2 = (int[])frame.Pixels.Clone();
		Array.Copy(fixedContent.Gray, 0, array, (frame.Height - rows) * width, rows * width);
		Array.Copy(fixedContent.Pixels, 0, array2, (frame.Height - rows) * width, rows * width);
		return new ScreenFrame
		{
			Width = width,
			Height = frame.Height,
			Gray = array,
			Pixels = array2
		};
	}

	private static ScreenFrame WithFixedBars(ScreenFrame frame, ScreenFrame topContent, ScreenFrame bottomContent, int topRows, int bottomRows)
	{
		int width = frame.Width;
		byte[] gray = (byte[])frame.Gray.Clone();
		int[] pixels = (int[])frame.Pixels.Clone();
		Array.Copy(topContent.Gray, 0, gray, 0, topRows * width);
		Array.Copy(topContent.Pixels, 0, pixels, 0, topRows * width);
		Array.Copy(bottomContent.Gray, 0, gray, (frame.Height - bottomRows) * width, bottomRows * width);
		Array.Copy(bottomContent.Pixels, 0, pixels, (frame.Height - bottomRows) * width, bottomRows * width);
		return new ScreenFrame
		{
			Width = width,
			Height = frame.Height,
			Gray = gray,
			Pixels = pixels
		};
	}

	private static ScreenFrame SparsePage(int w, int h, int gap)
	{
		int[] array = new int[w * h];
		byte[] array2 = new byte[w * h];
		Random random = new Random(11);
		for (int i = 0; i < h; i++)
		{
			bool flag = i % gap < 2;
			for (int j = 0; j < w; j++)
			{
				byte b = (byte)(flag ? ((byte)((random.Next(2) == 0) ? 30u : 210u)) : 245);
				array2[i * w + j] = b;
				array[i * w + j] = -16777216 | (b << 16) | (b << 8) | b;
			}
		}
		return new ScreenFrame
		{
			Width = w,
			Height = h,
			Gray = array2,
			Pixels = array
		};
	}

	private static ScreenFrame SparseColumnPage(int w, int h, int gap)
	{
		int[] array = new int[w * h];
		byte[] array2 = new byte[w * h];
		Random random = new Random(20261118);
		int textLeft = Math.Max(8, w / 12);
		int textRight = Math.Min(w - 8, textLeft + Math.Max(40, w / 3));
		for (int row = 0; row < h; row++)
		{
			bool textRow = row % gap < 2;
			for (int column = 0; column < w; column++)
			{
				byte value = 248;
				if (textRow && column >= textLeft && column < textRight)
				{
					value = (byte)((column / 3 + row + random.Next(0, 3)) % 4 == 0 ? 45u : 235u);
				}
				array2[row * w + column] = value;
				array[row * w + column] = -16777216 | (value << 16) | (value << 8) | value;
			}
		}
		return new ScreenFrame
		{
			Width = w,
			Height = h,
			Gray = array2,
			Pixels = array
		};
	}

	private static ScreenFrame SparseIrregularPage(int w, int h, int seed)
	{
		int[] pixels = new int[w * h];
		byte[] gray = new byte[w * h];
		Random random = new Random(seed);
		bool[] textRows = new bool[h];
		int row = 7;
		while (row < h)
		{
			int rows = 1 + random.Next(0, 2);
			for (int offset = 0; offset < rows && row + offset < h; offset++)
			{
				textRows[row + offset] = true;
			}
			row += 11 + random.Next(0, 32);
		}
		int textLeft = Math.Max(8, w / 12);
		int textRight = Math.Min(w - 8, textLeft + Math.Max(40, w / 3));
		for (int y = 0; y < h; y++)
		{
			for (int x = 0; x < w; x++)
			{
				byte value = 248;
				if (textRows[y] && x >= textLeft && x < textRight)
				{
					value = (byte)((x / 3 + y + random.Next(0, 3)) % 4 == 0 ? 45u : 235u);
				}
				gray[y * w + x] = value;
				pixels[y * w + x] = -16777216 | (value << 16) | (value << 8) | value;
			}
		}
		return new ScreenFrame
		{
			Width = w,
			Height = h,
			Gray = gray,
			Pixels = pixels
		};
	}

	private static ScreenFrame DynamicBand(int w, int h, int seed)
	{
		int[] array = new int[w * h];
		byte[] array2 = new byte[w * h];
		for (int row = 0; row < h; row++)
		{
			for (int column = 0; column < w; column++)
			{
				byte value = (byte)(((column * 37 + row * 61 + seed * 13) & 255) > 127 ? 245u : 18u);
				array2[row * w + column] = value;
				array[row * w + column] = -16777216 | (value << 16) | (value << 8) | value;
			}
		}
		return new ScreenFrame
		{
			Width = w,
			Height = h,
			Gray = array2,
			Pixels = array
		};
	}

	private static ScreenFrame NoiseBand(int w, int h, int seed)
	{
		int[] array = new int[w * h];
		byte[] array2 = new byte[w * h];
		Random random = new Random(seed);
		for (int i = 0; i < array2.Length; i++)
		{
			byte value = (byte)random.Next(0, 256);
			array2[i] = value;
			array[i] = -16777216 | (value << 16) | (value << 8) | value;
		}
		return new ScreenFrame
		{
			Width = w,
			Height = h,
			Gray = array2,
			Pixels = array
		};
	}

	private static ScreenFrame WithBottomOverlay(ScreenFrame frame, ScreenFrame overlay)
	{
		int width = frame.Width;
		int rows = Math.Min(overlay.Height, frame.Height);
		byte[] gray = (byte[])frame.Gray.Clone();
		int[] pixels = (int[])frame.Pixels.Clone();
		Array.Copy(overlay.Gray, (overlay.Height - rows) * width, gray, (frame.Height - rows) * width, rows * width);
		Array.Copy(overlay.Pixels, (overlay.Height - rows) * width, pixels, (frame.Height - rows) * width, rows * width);
		return new ScreenFrame
		{
			Width = width,
			Height = frame.Height,
			Gray = gray,
			Pixels = pixels
		};
	}

	private static ScreenFrame WithTopOverlay(ScreenFrame frame, ScreenFrame overlay)
	{
		int width = frame.Width;
		int rows = Math.Min(overlay.Height, frame.Height);
		byte[] gray = (byte[])frame.Gray.Clone();
		int[] pixels = (int[])frame.Pixels.Clone();
		Array.Copy(overlay.Gray, 0, gray, 0, rows * width);
		Array.Copy(overlay.Pixels, 0, pixels, 0, rows * width);
		return new ScreenFrame
		{
			Width = width,
			Height = frame.Height,
			Gray = gray,
			Pixels = pixels
		};
	}

	private static ScreenFrame WithOverlayAt(ScreenFrame frame, ScreenFrame overlay, int top)
	{
		int width = frame.Width;
		top = Math.Clamp(top, 0, frame.Height);
		int rows = Math.Min(overlay.Height, frame.Height - top);
		byte[] gray = (byte[])frame.Gray.Clone();
		int[] pixels = (int[])frame.Pixels.Clone();
		Array.Copy(overlay.Gray, 0, gray, top * width, rows * width);
		Array.Copy(overlay.Pixels, 0, pixels, top * width, rows * width);
		return new ScreenFrame
		{
			Width = width,
			Height = frame.Height,
			Gray = gray,
			Pixels = pixels
		};
	}

	private static ScreenFrame Tile(ScreenFrame card, int count)
	{
		int width = card.Width;
		int num = card.Height * width;
		byte[] array = new byte[num * count];
		int[] array2 = new int[num * count];
		for (int i = 0; i < count; i++)
		{
			Array.Copy(card.Gray, 0, array, i * num, num);
			Array.Copy(card.Pixels, 0, array2, i * num, num);
		}
		return new ScreenFrame
		{
			Width = width,
			Height = card.Height * count,
			Gray = array,
			Pixels = array2
		};
	}

	private static (int MinCursor, int Rows, bool ContentOk) ReverseScroll(ScreenFrame page, int startTop, int frameHeight, int[] steps, bool rebaseline = false, bool trace = false)
	{
		ScrollAccumulator scrollAccumulator = new ScrollAccumulator();
		int num = startTop;
		ScreenFrame screenFrame = Slice(page, num, frameHeight);
		scrollAccumulator.AddFirstFrame(screenFrame);
		ScreenFrame prev = screenFrame;
		int num2 = 0;
		int num3 = 0;
		if (trace)
		{
			Console.WriteLine($"    top={num,5}\u3000首帧");
		}
		foreach (int num4 in steps)
		{
			num += num4;
			ScreenFrame screenFrame2 = Slice(page, num, frameHeight);
			if (!FrameStitcher.TryEstimateOffset(prev, screenFrame2, out var dh, out var score, num2) && !TryRealign(screenFrame, screenFrame2, scrollAccumulator, out dh, out score))
			{
				num3++;
				if (trace)
				{
					Console.WriteLine($"    top={num,5}\u3000step={num4,5}\u3000hint={num2,5}\u3000配准失败\u3000miss={num3}");
				}
				if (rebaseline && num3 >= 5)
				{
					prev = screenFrame2;
					scrollAccumulator.ResetBaseline();
					num3 = 0;
					num2 = 0;
					if (trace)
					{
						Console.WriteLine("    ── 基准重设 ──");
					}
				}
				continue;
			}
			num3 = 0;
			bool value = scrollAccumulator.Push(screenFrame2, dh);
			if (dh != 0)
			{
				num2 = dh;
			}
			if (trace)
			{
				Console.WriteLine($"    top={num,5}\u3000step={num4,5}\u3000hint={num2,5}\u3000dh={dh,5}\u3000score={score,6:F2}\u3000push={value}\u3000cursor={scrollAccumulator.Cursor}\u3000min/max={scrollAccumulator.MinCursor}/{scrollAccumulator.MaxCursor}\u3000rows={scrollAccumulator.Rows}");
			}
			prev = screenFrame2;
		}
		using Bitmap bmp = scrollAccumulator.BuildBitmap();
		return (MinCursor: scrollAccumulator.MinCursor, Rows: scrollAccumulator.Rows, ContentOk: ContentMatches(bmp, page, startTop + scrollAccumulator.MinCursor));
	}

        private static (int MinCursor, int Rows, bool GapDetected, bool Aligned, bool ContentOk) QueuedScroll(ScreenFrame page, int startTop, int frameHeight, int rowsPerWheelStep, int[] wheelDeltas)
        {
                WheelScrollQueue queue = new WheelScrollQueue();
                foreach (int wheelDelta in wheelDeltas)
                {
                        queue.Enqueue(wheelDelta);
                }
                ScrollAccumulator scrollAccumulator = new ScrollAccumulator();
                int top = startTop;
                ScreenFrame prev = Slice(page, top, frameHeight);
                scrollAccumulator.AddFirstFrame(prev);
                int hint = 0;
                bool aligned = true;
                while (queue.TryDequeue(out int step))
                {
                        top += step * rowsPerWheelStep / WheelScrollQueue.StandardWheelDelta;
                        ScreenFrame next = Slice(page, top, frameHeight);
                        if (!FrameStitcher.TryEstimateOffset(prev, next, out int dh, out double _, hint))
                        {
                                aligned = false;
                                break;
                        }
                        scrollAccumulator.Push(next, dh);
                        if (scrollAccumulator.GapDetected)
                        {
                                break;
                        }
                        hint = dh;
                        prev = next;
                }
                using Bitmap bmp = scrollAccumulator.BuildBitmap();
                return (
                        MinCursor: scrollAccumulator.MinCursor,
                        Rows: scrollAccumulator.Rows,
                        GapDetected: scrollAccumulator.GapDetected,
                        Aligned: aligned,
                        ContentOk: ContentMatches(bmp, page, startTop + scrollAccumulator.MinCursor));
        }

	private static bool TryRealign(ScreenFrame first, ScreenFrame frame, ScrollAccumulator acc, out int dh, out double score)
	{
		dh = 0;
		score = 0.0;
		if (!FrameStitcher.TryEstimateOffset(first, frame, out var dh2, out score))
		{
			return false;
		}
		dh = dh2 - acc.Cursor;
		return dh != 0;
	}

	private static ScreenFrame LowContrastPage(int w, int h)
	{
		int[] array = new int[w * h];
		byte[] array2 = new byte[w * h];
		Random random = new Random(3);
		for (int i = 0; i < h; i++)
		{
			int num = 150 + random.Next(-3, 4);
			for (int j = 0; j < w; j++)
			{
				byte b = (array2[i * w + j] = (byte)Math.Clamp(num + random.Next(0, 2), 0, 255));
				array[i * w + j] = -16777216 | (b << 16) | (b << 8) | b;
			}
		}
		return new ScreenFrame
		{
			Width = w,
			Height = h,
			Gray = array2,
			Pixels = array
		};
	}

	private static ScreenFrame AddNoise(ScreenFrame frame, int sigma, int seed)
	{
		if (sigma <= 0)
		{
			return frame;
		}
		int num = frame.Gray.Length;
		byte[] array = new byte[num];
		int[] array2 = new int[num];
		Random random = new Random(seed);
		for (int i = 0; i < num; i++)
		{
			int num2 = (random.Next(-sigma, sigma + 1) + random.Next(-sigma, sigma + 1)) / 2;
			byte b = (array[i] = (byte)Math.Clamp(frame.Gray[i] + num2, 0, 255));
			array2[i] = -16777216 | (b << 16) | (b << 8) | b;
		}
		return new ScreenFrame
		{
			Width = frame.Width,
			Height = frame.Height,
			Gray = array,
			Pixels = array2
		};
	}

	private static bool ContentMatches(Bitmap bmp, ScreenFrame page, int pageTop)
	{
		int width = page.Width;
		if (pageTop < 0 || pageTop + bmp.Height > page.Height)
		{
			return false;
		}
		for (int i = 0; i < bmp.Height; i++)
		{
			for (int j = 0; j < width; j += 7)
			{
				if (bmp.GetPixel(j, i).ToArgb() != page.Pixels[(pageTop + i) * width + j])
				{
					return false;
				}
			}
		}
		return true;
	}
}
