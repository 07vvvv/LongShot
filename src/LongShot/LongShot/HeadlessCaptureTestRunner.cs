using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace LongShot;

internal static class HeadlessCaptureTestRunner
{
	private const int Width = 96;

	private const int Height = 240;

	private const int PageHeight = 2000;

	private const int PassMark = 120;

        [StructLayout(LayoutKind.Sequential)]
        private struct MsllHookStructTest
        {
                public Point Pt;

                public int MouseData;

                public int Flags;

                public int Time;

                public nint ExtraInfo;
        }

	public static void Run()
	{
		ProbeRunner.UseUtf8Console();
		Console.WriteLine("=== 无界面长截图自检（不显示窗口 / 不移动光标 / 不读取屏幕）===");
		int passed = 0;
		int failed = 0;
		RunCase("抓帧解码", BitmapDecode, ref passed, ref failed);
		RunCase("快速滚动", FastBurst, ref passed, ref failed);
		RunCase("长距离快速滚动", FastBurstLong, ref passed, ref failed);
                RunCase("原生滚轮跟随", NativeWheelFollow, ref passed, ref failed);
                RunCase("原生滚轮固定栏", NativeWheelFixedBars, ref passed, ref failed);
                RunCase("原生滚轮直接放行", NativeWheelPassThrough, ref passed, ref failed);
                RunCase("原生滚轮持续动画超时", NativeUnstableFailsClosed, ref passed, ref failed);
                RunCase("原生滚轮持续动画静稳后完成", NativeAnimatedBandFinishes, ref passed, ref failed);
                RunCase("原生滚轮撕裂帧跳过", NativeTornFrameRecovers, ref passed, ref failed);
                RunCase("原生滚轮首帧后撕裂跳过", NativeTornFirstStepRecovers, ref passed, ref failed);
                RunCase("原生滚轮连续抓帧失败", NativeCaptureFailureFailsClosed, ref passed, ref failed);
                RunCase("原生抓帧缓冲区复用", NativeFramePoolReuse, ref passed, ref failed);
		RunCase("快速滚动反向", ReverseBurst, ref passed, ref failed);
		RunCase("快速滚动 + 延迟绘制", DeferredPaint, ref passed, ref failed);
		RunCase("快速滚动后立即完成", FastBurstThenFinish, ref passed, ref failed);
		RunCase("目标忽略滚轮", IgnoredWheel, ref passed, ref failed);
		RunCase("滚轮投递失败", DeliveryFailure, ref passed, ref failed);
		RunCase("滚轮回放异常失败闭合", PumpExceptionFailsClosed, ref passed, ref failed);
		RunCase("尺寸上限失败闭合", RowLimitFailsClosed, ref passed, ref failed);
		RunCase("截图区域变化失败闭合", GeometryChangeFailsClosed, ref passed, ref failed);
		RunCase("结束前确认最终画面", FinalSettleBeforeFinish, ref passed, ref failed);
		RunCase("结果回调异常不影响关闭", ResultHandlerFailureIsolated, ref passed, ref failed);
		Console.WriteLine($"\n结果：{passed} PASS，{failed} FAIL");
		Environment.ExitCode = failed == 0 ? 0 : 1;
	}

	private static (bool Pass, string Detail) BitmapDecode()
	{
		const int width = 37;
		const int height = 13;
		using Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
		for (int y = 0; y < height; y++)
		{
			for (int x = 0; x < width; x++)
			{
				bitmap.SetPixel(x, y, Color.FromArgb(255, (x * 7 + y) & 0xFF, (x + y * 11) & 0xFF, (x * 13 + y * 3) & 0xFF));
			}
		}
		ScreenFrame frame = ScreenGrabber.DecodeBitmap(bitmap);
		bool pixelsOk = frame.Width == width
			&& frame.Height == height
			&& frame.Pixels.Length == width * height
			&& frame.Gray.Length == width * height;
		bool colorsOk = pixelsOk;
		if (colorsOk)
		{
			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					int index = y * width + x;
					Color expectedColor = Color.FromArgb(255, (x * 7 + y) & 0xFF, (x + y * 11) & 0xFF, (x * 13 + y * 3) & 0xFF);
					int expectedGray = (expectedColor.R * 299 + expectedColor.G * 587 + expectedColor.B * 114) / 1000;
					if (frame.Pixels[index] != expectedColor.ToArgb() || frame.Gray[index] != expectedGray)
					{
						colorsOk = false;
						break;
					}
				}
				if (!colorsOk)
				{
					break;
				}
			}
		}
		return (pixelsOk && colorsOk, $"{frame.Width}×{frame.Height}，像素/灰度一致={colorsOk}");
	}

	private static void RunCase(string name, Func<(bool Pass, string Detail)> test, ref int passed, ref int failed)
	{
		try
		{
			var result = test();
			if (result.Pass)
			{
				passed++;
				Console.WriteLine($"  PASS：{name}（{result.Detail}）");
			}
			else
			{
				failed++;
				Console.WriteLine($"  FAIL：{name}（{result.Detail}）");
			}
		}
		catch (Exception ex)
		{
			failed++;
			Console.WriteLine($"  FAIL：{name}（{ex.GetType().Name}：{ex.Message}）");
		}
	}

	private static (bool Pass, string Detail) FastBurst()
	{
		SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 3601);
		ImmediateScrollTarget target = new ImmediateScrollTarget(page, rowsPerWheelStep: 24);
		using RegionSelectorForm form = CreateHeadlessForm(target.Read, target.Post);
		for (int index = 0; index < 3; index++)
		{
			form.QueueWheelForTest(240);
		}
		Pump(form);
		int expectedRows = Height + 6 * 24;
		bool contentOk = ContentMatches(form, page, expectedRows, pageTop: 0);
		bool backgroundOnly = !form.IsHandleCreated && !form.Visible && !form.HudVisible && !form.HookInstalled;
		bool pass = target.Posted == 6
			&& form.SegmentsForTest >= 3
			&& form.SegmentsForTest <= 4
			&& form.RowsForTest == expectedRows
			&& form.CursorForTest == 144
			&& !form.IncompleteForTest
			&& !form.GapDetectedForTest
			&& contentOk
			&& backgroundOnly;
		return (pass, $"投递 {target.Posted} 格，{form.SegmentsForTest} 段，{form.RowsForTest} 行，内容一致={contentOk}，后台隔离={backgroundOnly}");
	}

	private static (bool Pass, string Detail) FastBurstLong()
	{
		SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 4201);
		ImmediateScrollTarget target = new ImmediateScrollTarget(page, rowsPerWheelStep: 19);
		using RegionSelectorForm form = CreateHeadlessForm(target.Read, target.Post);
		form.QueueWheelForTest(1440);
		Pump(form);
		int expectedRows = Height + 12 * 19;
		bool contentOk = ContentMatches(form, page, expectedRows, pageTop: 0);
		bool pass = target.Posted == 12
			&& form.SegmentsForTest >= 5
			&& form.SegmentsForTest <= 6
			&& form.RowsForTest == expectedRows
			&& form.CursorForTest == 228
			&& !form.IncompleteForTest
			&& !form.GapDetectedForTest
			&& contentOk;
		return (pass, $"排队 12 格，{form.SegmentsForTest} 段，{form.RowsForTest} 行，内容一致={contentOk}");
	}

        private static (bool Pass, string Detail) NativeWheelFollow()
        {
                SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 4301);
                int offset = 0;
                int reads = 0;
                using RegionSelectorForm form = CreateHeadlessForm(
                        () =>
                        {
                                if (reads < 8)
                                {
                                        offset += 24;
                                }
                                reads++;
                                return page.Slice(offset, Height);
                        },
                        (_, _) => true);
                SynchronizationContext? previous = SynchronizationContext.Current;
                SynchronizationContext.SetSynchronizationContext(null);
                try
                {
                        form.PumpNativeWheelCaptureForTestAsync().GetAwaiter().GetResult();
                }
                finally
                {
                        SynchronizationContext.SetSynchronizationContext(previous);
                        form.EndHeadlessCaptureForTest();
                }
                int expectedRows = Height + offset - 24;
                bool contentOk = ContentMatches(form, page, expectedRows, pageTop: 24);
                bool pass = offset == 192
                        && form.RowsForTest == expectedRows
                        && form.CursorForTest == offset - 24
                        && !form.IncompleteForTest
                        && !form.GapDetectedForTest
                        && contentOk;
                return (pass, $"原生跟随 {offset} 行，{form.SegmentsForTest} 段，{form.RowsForTest} 行，内容一致={contentOk}");
        }

        private static (bool Pass, string Detail) NativeWheelFixedBars()
        {
                const int fixedTop = 24;
                const int fixedBottom = 28;
                SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 4302);
                int offset = 0;
                int reads = 0;
                using RegionSelectorForm form = CreateHeadlessForm(
                        () =>
                        {
                                if (reads < 8)
                                {
                                        offset += 24;
                                }
                                reads++;
                                return CreateFixedBandFrame(page, offset, fixedTop, fixedBottom);
                        },
                        (_, _) => true,
                        trimFixedBars: true);
                SynchronizationContext? previous = SynchronizationContext.Current;
                SynchronizationContext.SetSynchronizationContext(null);
                try
                {
                        form.PumpNativeWheelCaptureForTestAsync().GetAwaiter().GetResult();
                }
                finally
                {
                        SynchronizationContext.SetSynchronizationContext(previous);
                        form.EndHeadlessCaptureForTest();
                }
                int expectedRows = Height - fixedTop - fixedBottom + offset - 24;
                bool contentOk = ContentMatches(form, page, expectedRows, pageTop: 24 + fixedTop);
                bool pass = offset == 192
                        && form.RowsForTest == expectedRows
                        && form.CursorForTest == offset - 24
                        && !form.IncompleteForTest
                        && !form.GapDetectedForTest
                        && contentOk;
                return (pass, $"固定栏 {fixedTop}/{fixedBottom}，原生跟随 {offset} 行，{form.SegmentsForTest} 段，{form.RowsForTest} 行，内容一致={contentOk}");
        }

        private static (bool Pass, string Detail) NativeWheelPassThrough()
        {
                using RegionSelectorForm form = CreateHeadlessForm(
                        () => CreateBlankFrame(Width, Height),
                        (_, _) => true);
                nint wheelData = Marshal.AllocHGlobal(Marshal.SizeOf<MsllHookStructTest>());
                try
                {
                        MsllHookStructTest data = new MsllHookStructTest
                        {
                                MouseData = PassMark << 16
                        };
                        Marshal.StructureToPtr(data, wheelData, false);
                        bool swallowed = form.InvokeNativeWheelHookForTest(wheelData);
                        bool pass = !swallowed && form.LastWheelInputTicksForTest > 0;
                        return (pass, $"直接放行={!swallowed}，已记录滚轮时间={form.LastWheelInputTicksForTest > 0}");
                }
                finally
                {
                        Marshal.FreeHGlobal(wheelData);
                }
        }

        private static (bool Pass, string Detail) NativeUnstableFailsClosed()
        {
                int seed = 0;
                using RegionSelectorForm form = CreateHeadlessForm(
                        () => CreateNoiseFrame(Width, Height, seed++),
                        (_, _) => true);
                Stopwatch watch = Stopwatch.StartNew();
                SynchronizationContext? previous = SynchronizationContext.Current;
                SynchronizationContext.SetSynchronizationContext(null);
                try
                {
                        form.PumpNativeWheelCaptureForTestAsync().GetAwaiter().GetResult();
                }
                finally
                {
                        SynchronizationContext.SetSynchronizationContext(previous);
                        form.EndHeadlessCaptureForTest();
                }
                watch.Stop();
                string message = form.IncompleteMessageForTest ?? string.Empty;
                bool pass = !form.IsCapturing
                        && form.IncompleteForTest
                        && message.Contains("无法配准", StringComparison.Ordinal)
                        && watch.ElapsedMilliseconds < 6000;
                return (pass, $"{watch.ElapsedMilliseconds} ms 内停止，抓取中={form.IsCapturing}，提示=“{message}”");
        }

        private static (bool Pass, string Detail) NativeCaptureFailureFailsClosed()
        {
                using RegionSelectorForm form = CreateHeadlessForm(
                        () => throw new InvalidOperationException("模拟连续抓帧失败"),
                        (_, _) => true);
                Stopwatch watch = Stopwatch.StartNew();
                SynchronizationContext? previous = SynchronizationContext.Current;
                SynchronizationContext.SetSynchronizationContext(null);
                try
                {
                        form.PumpNativeWheelCaptureForTestAsync().GetAwaiter().GetResult();
                }
                finally
                {
                        SynchronizationContext.SetSynchronizationContext(previous);
                        form.EndHeadlessCaptureForTest();
                }
                watch.Stop();
                string message = form.IncompleteMessageForTest ?? string.Empty;
                bool pass = !form.IsCapturing
                        && form.IncompleteForTest
                        && message.Contains("连续抓帧失败", StringComparison.Ordinal)
                        && watch.ElapsedMilliseconds < 5000;
                return (pass, $"{watch.ElapsedMilliseconds} ms 内停止，抓取中={form.IsCapturing}，提示=“{message}”");
        }

        private static (bool Pass, string Detail) NativeAnimatedBandFinishes()
        {
                SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 20201);
                int frameIndex = 0;
                ScreenFrame AnimatedFrame()
                {
                        ScreenFrame frame = page.Slice(0, Height);
                        int bandTop = Height - Math.Max(32, Height / 4);
                        uint state = (uint)(20201 + frameIndex++ * 7919);
                        for (int row = bandTop; row < Height; row++)
                        {
                                for (int column = 0; column < Width; column++)
                                {
                                        state = state * 1664525u + 1013904223u;
                                        byte value = (byte)(state >> 24);
                                        int index = row * Width + column;
                                        frame.Gray[index] = value;
                                        frame.Pixels[index] = -16777216 | (value << 16) | (value << 8) | value;
                                }
                        }
                        return frame;
                }
                using RegionSelectorForm form = CreateHeadlessForm(AnimatedFrame, (_, _) => true);
                Stopwatch watch = Stopwatch.StartNew();
                SynchronizationContext? previous = SynchronizationContext.Current;
                SynchronizationContext.SetSynchronizationContext(null);
                try
                {
                        form.PumpNativeWheelCaptureForTestAsync().GetAwaiter().GetResult();
                }
                finally
                {
                        SynchronizationContext.SetSynchronizationContext(previous);
                        form.EndHeadlessCaptureForTest();
                }
                watch.Stop();
                bool pass = !form.IsCapturing
                        && !form.IncompleteForTest
                        && form.HasContentForTest
                        && watch.ElapsedMilliseconds < 5000;
                return (pass, $"{watch.ElapsedMilliseconds} ms 内完成，抓取中={form.IsCapturing}，不完整={form.IncompleteForTest}");
        }

        private static (bool Pass, string Detail) NativeTornFrameRecovers()
        {
                SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 4302);
                int offset = 0;
                int reads = 0;
                using RegionSelectorForm form = CreateHeadlessForm(
                        () =>
                        {
                                int previousOffset = offset;
                                if (reads < 8)
                                {
                                        offset += 24;
                                }
                                reads++;
                                return reads == 5
                                        ? TornFrame(page, offset, previousOffset, Height - 120)
                                        : page.Slice(offset, Height);
                        },
                        (_, _) => true);
                SynchronizationContext? previous = SynchronizationContext.Current;
                SynchronizationContext.SetSynchronizationContext(null);
                try
                {
                        form.PumpNativeWheelCaptureForTestAsync().GetAwaiter().GetResult();
                }
                finally
                {
                        SynchronizationContext.SetSynchronizationContext(previous);
                        form.EndHeadlessCaptureForTest();
                }
                int expectedRows = Height + offset - 24;
                bool contentOk = ContentMatches(form, page, expectedRows, pageTop: 24);
                bool pass = offset == 192
                        && form.RowsForTest == expectedRows
                        && form.CursorForTest == offset - 24
                        && !form.IncompleteForTest
                        && !form.GapDetectedForTest
                        && contentOk;
                return (pass, $"撕裂帧已跳过，{form.SegmentsForTest} 段，{form.RowsForTest} 行，内容一致={contentOk}");
        }

        private static (bool Pass, string Detail) NativeTornFirstStepRecovers()
        {
                SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 4303);
                int offset = 0;
                int reads = 0;
                using RegionSelectorForm form = CreateHeadlessForm(
                        () =>
                        {
                                int previousOffset = offset;
                                if (reads < 8)
                                {
                                        offset += 24;
                                }
                                reads++;
                                return reads == 3
                                        ? TornFrame(page, offset, previousOffset, Height - 200)
                                        : page.Slice(offset, Height);
                        },
                        (_, _) => true);
                SynchronizationContext? previous = SynchronizationContext.Current;
                SynchronizationContext.SetSynchronizationContext(null);
                try
                {
                        form.PumpNativeWheelCaptureForTestAsync().GetAwaiter().GetResult();
                }
                finally
                {
                        SynchronizationContext.SetSynchronizationContext(previous);
                        form.EndHeadlessCaptureForTest();
                }
                int expectedRows = Height + offset - 24;
                bool contentOk = ContentMatches(form, page, expectedRows, pageTop: 24);
                bool pass = offset == 192
                        && form.RowsForTest == expectedRows
                        && form.CursorForTest == offset - 24
                        && !form.IncompleteForTest
                        && !form.GapDetectedForTest
                        && contentOk;
                return (pass, $"首帧后撕裂已跳过，{form.SegmentsForTest} 段，{form.RowsForTest} 行，内容一致={contentOk}");
        }

        private static ScreenFrame TornFrame(SyntheticPage page, int currentOffset, int staleOffset, int split)
        {
                split = Math.Clamp(split, 1, Height - 1);
                ScreenFrame top = page.Slice(currentOffset, split);
                ScreenFrame bottom = page.Slice(staleOffset + split, Height - split);
                byte[] gray = new byte[Width * Height];
                int[] pixels = new int[Width * Height];
                Array.Copy(top.Gray, 0, gray, 0, top.Gray.Length);
                Array.Copy(top.Pixels, 0, pixels, 0, top.Pixels.Length);
                Array.Copy(bottom.Gray, 0, gray, top.Gray.Length, bottom.Gray.Length);
                Array.Copy(bottom.Pixels, 0, pixels, top.Pixels.Length, bottom.Pixels.Length);
                return new ScreenFrame
                {
                        Width = Width,
                        Height = Height,
                        Gray = gray,
                        Pixels = pixels
                };
        }

        private static ScreenFrame CreateNoiseFrame(int width, int height, int seed)
        {
                int[] pixels = new int[width * height];
                byte[] gray = new byte[width * height];
                uint state = (uint)(seed * 747796405 + 2891336453);
                for (int index = 0; index < pixels.Length; index++)
                {
                        state = state * 1664525u + 1013904223u;
                        byte value = (byte)(state >> 24);
                        gray[index] = value;
                        pixels[index] = -16777216 | (value << 16) | (value << 8) | value;
                }
                return new ScreenFrame
                {
                        Width = width,
                        Height = height,
                        Pixels = pixels,
                        Gray = gray
                };
        }

        private static (bool Pass, string Detail) NativeFramePoolReuse()
        {
                using RegionSelectorForm form = CreateHeadlessForm(
                        () => CreateBlankFrame(Width, Height),
                        (_, _) => true);
                ScreenFrame a = form.RentNativeFrameForTest(null, null);
                ScreenFrame b = form.RentNativeFrameForTest(a, null);
                ScreenFrame c = form.RentNativeFrameForTest(a, b);
                ScreenFrame d = form.RentNativeFrameForTest(a, c);
                bool distinct = a != b && b != c && a != c;
                bool excludedRespected = d != a && d != c;
                bool reused = d == b;
                bool sized = a.Width == Width
                        && a.Height == Height
                        && a.Pixels.Length == Width * Height
                        && a.Gray.Length == Width * Height;
                bool pass = distinct && excludedRespected && reused && sized;
                return (pass, $"三帧独立={distinct}，排除生效={excludedRespected}，复用={reused}，尺寸一致={sized}");
        }

	private static (bool Pass, string Detail) ReverseBurst()
	{
		SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 4401);
		ImmediateScrollTarget target = new ImmediateScrollTarget(page, rowsPerWheelStep: 24);
		using RegionSelectorForm form = CreateHeadlessForm(target.Read, target.Post);
		form.QueueWheelForTest(480);
		form.QueueWheelForTest(-360);
		Pump(form);
		int expectedRows = Height + 4 * 24;
		bool contentOk = ContentMatches(form, page, expectedRows, pageTop: 0);
		bool pass = target.Posted == 7
			&& form.SegmentsForTest >= 2
			&& form.SegmentsForTest <= 3
			&& form.RowsForTest == expectedRows
			&& form.CursorForTest == 24
			&& !form.IncompleteForTest
			&& !form.GapDetectedForTest
			&& contentOk;
		return (pass, $"下滚 4 格再上滚 3 格，光标 {form.CursorForTest}，累计 {form.RowsForTest} 行，内容一致={contentOk}");
	}

	private static (bool Pass, string Detail) DeferredPaint()
	{
		SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 6301);
		DeferredScrollTarget target = new DeferredScrollTarget(page, rowsPerWheelStep: 22, paintRowsPerRead: 11);
		using RegionSelectorForm form = CreateHeadlessForm(target.Read, target.Post);
		for (int index = 0; index < 8; index++)
		{
			form.QueueWheelForTest(PassMark);
		}
		Pump(form);
		int expectedRows = Height + target.TargetOffset;
		bool contentOk = ContentMatches(form, page, expectedRows, pageTop: 0);
		bool pass = target.Posted == 8
			&& target.TargetOffset == 176
			&& form.RowsForTest == expectedRows
			&& form.CursorForTest == 176
			&& !form.IncompleteForTest
			&& !form.GapDetectedForTest
			&& contentOk;
		return (pass, $"延迟绘制后补齐 {form.RowsForTest}/{expectedRows} 行，光标 {form.CursorForTest}，内容一致={contentOk}");
	}

	private static (bool Pass, string Detail) FastBurstThenFinish()
	{
		SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 4701);
		ImmediateScrollTarget target = new ImmediateScrollTarget(page, rowsPerWheelStep: 24);
		using RegionSelectorForm form = CreateHeadlessForm(target.Read, target.Post);
		form.SuppressOutputForTest = true;
		bool contentOk = false;
		form.CaptureFinished += (_, result) =>
		{
			if (result.Status == CaptureResultStatus.Cancelled)
			{
				contentOk = ContentMatches(form, page, Height + 6 * 24, pageTop: 0);
			}
		};
		for (int index = 0; index < 3; index++)
		{
			form.QueueWheelForTest(240);
		}
		form.FinishCapture();
		Pump(form);
		int expectedRows = Height + 6 * 24;
		bool pass = target.Posted == 6
			&& form.SegmentsForTest >= 3
			&& form.SegmentsForTest <= 4
			&& form.RowsForTest == expectedRows
			&& form.CursorForTest == 144
			&& !form.IncompleteForTest
			&& !form.GapDetectedForTest
			&& contentOk;
		return (pass, $"立即完成后仍补齐 {form.RowsForTest}/{expectedRows} 行，内容一致={contentOk}");
	}

	private static (bool Pass, string Detail) IgnoredWheel()
	{
		SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 9101);
		int posted = 0;
		using RegionSelectorForm form = CreateHeadlessForm(
			() => page.Slice(0, Height),
			(_, _) =>
			{
				posted++;
				return true;
			});
		for (int index = 0; index < 3; index++)
		{
			form.QueueWheelForTest(PassMark);
		}
		Pump(form);
		string message = form.IncompleteMessageForTest ?? string.Empty;
		bool pass = posted == 3
			&& !form.IsCapturing
			&& form.RowsForTest == Height
			&& form.IncompleteForTest
			&& message.Contains("没有响应滚轮", StringComparison.Ordinal);
		return (pass, $"投递 {posted} 格，未保存，提示=“{message}”");
	}

	private static (bool Pass, string Detail) DeliveryFailure()
	{
		SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 11701);
		int attempted = 0;
		using RegionSelectorForm form = CreateHeadlessForm(
			() => page.Slice(0, Height),
			(_, _) =>
			{
				attempted++;
				return false;
			});
		form.QueueWheelForTest(PassMark);
		Pump(form);
		string message = form.IncompleteMessageForTest ?? string.Empty;
		bool pass = attempted == 1
			&& !form.IsCapturing
			&& form.RowsForTest == Height
			&& form.IncompleteForTest
			&& message.Contains("无法向目标窗口发送滚动", StringComparison.Ordinal);
		return (pass, $"尝试 {attempted} 次，未继续抓帧，提示=“{message}”");
	}

	private static (bool Pass, string Detail) PumpExceptionFailsClosed()
	{
		SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 12101);
		using RegionSelectorForm form = CreateHeadlessForm(
			() => page.Slice(0, Height),
			(_, _) => true);
		form.SuppressOutputForTest = true;
		form.WheelInjectorForTest = _ => throw new InvalidOperationException("模拟回放异常");
		form.QueueWheelForTest(PassMark);
		Pump(form);
		string message = form.IncompleteMessageForTest ?? string.Empty;
		bool pass = !form.IsCapturing
			&& form.RowsForTest == Height
			&& form.IncompleteForTest
			&& message.Contains("无法确认页面内容是否完整", StringComparison.Ordinal);
		return (pass, $"回放抛出异常后未导出，累计 {form.RowsForTest} 行，提示=“{message}”");
	}

	private static (bool Pass, string Detail) RowLimitFailsClosed()
	{
		const int width = 1000;
		const int height = 600;
		const int maxPixels = 1000000;
		SyntheticPage page = new SyntheticPage(width, 1600, seed: 14101);
		ImmediateScrollTarget target = new ImmediateScrollTarget(page, rowsPerWheelStep: 40, frameHeight: height);
		using RegionSelectorForm form = CreateHeadlessForm(target.Read, target.Post, width, height, maxPixels);
		form.SuppressOutputForTest = true;
		CaptureResult? result = null;
		form.CaptureFinished += (_, captureResult) => result = captureResult;
		for (int index = 0; index < 20; index++)
		{
			form.QueueWheelForTest(PassMark);
		}
		Pump(form, endHeadless: false);
		string message = form.IncompleteMessageForTest ?? string.Empty;
		form.FinishCapture();
		bool pass = target.Posted == 11
			&& form.LimitReachedForTest
			&& form.RowsForTest == 1000
			&& form.IncompleteForTest
			&& message.Contains("尺寸上限", StringComparison.Ordinal)
			&& result != null
			&& result.Status == CaptureResultStatus.Failed
			&& !result.Saved
			&& result.LimitReached;
		return (pass, $"投递 {target.Posted} 格，{form.RowsForTest} 行，结果={result?.Status.ToString() ?? "null"}，已保存={result?.Saved}");
	}

	private static (bool Pass, string Detail) FinalSettleBeforeFinish()
	{
		SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 18101);
		int pageTop = 0;
		using RegionSelectorForm form = CreateHeadlessForm(
			() => page.Slice(pageTop, Height),
			(_, _) => true);
		form.SuppressOutputForTest = true;
		pageTop = 37;
		form.FinishCapture();
		SynchronizationContext? previous = SynchronizationContext.Current;
		SynchronizationContext.SetSynchronizationContext(null);
		try
		{
			form.PumpWheelQueueForTestAsync().GetAwaiter().GetResult();
		}
		finally
		{
			SynchronizationContext.SetSynchronizationContext(previous);
		}
		int expectedRows = Height + pageTop;
		bool pass = form.RowsForTest == expectedRows
			&& form.CursorForTest == pageTop
			&& !form.IncompleteForTest
			&& !form.GapDetectedForTest;
		return (pass, $"完成时自动补抓最终位移 {form.CursorForTest} 行，累计 {form.RowsForTest}/{expectedRows} 行");
	}

	private static (bool Pass, string Detail) GeometryChangeFailsClosed()
	{
		SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 16101);
		int reads = 0;
		using RegionSelectorForm form = CreateHeadlessForm(
			() =>
			{
				reads++;
				return reads == 1
					? page.Slice(0, Height)
					: CreateBlankFrame(Width + 4, Height);
			},
			(_, _) => true);
		form.SuppressOutputForTest = true;
		form.QueueWheelForTest(PassMark);
		Pump(form);
		string message = form.IncompleteMessageForTest ?? string.Empty;
		bool pass = reads >= 2
			&& form.RowsForTest == Height
			&& form.IncompleteForTest
			&& message.Contains("尺寸", StringComparison.Ordinal);
		return (pass, $"抓取 {reads} 帧，累计 {form.RowsForTest} 行，未保存，提示=“{message}”");
	}

	private static ScreenFrame CreateBlankFrame(int width, int height)
	{
		return new ScreenFrame
		{
			Width = width,
			Height = height,
			Pixels = new int[width * height],
			Gray = new byte[width * height]
		};
	}

	private static (bool Pass, string Detail) ResultHandlerFailureIsolated()
	{
		SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 19101);
		using RegionSelectorForm form = CreateHeadlessForm(
			() => page.Slice(0, Height),
			(_, _) => true);
		form.SuppressOutputForTest = true;
		form.CaptureFinished += (_, _) => throw new InvalidOperationException("模拟结果回调异常");
		form.CancelCaptureForTest();
		bool pass = !form.IsCapturing && form.WheelQueueCountForTest == 0;
		return (pass, $"结果回调抛出异常后仍完成取消，抓取中={form.IsCapturing}，队列={form.WheelQueueCountForTest}");
	}

	private static RegionSelectorForm CreateHeadlessForm(
		Func<ScreenFrame> frameProvider,
		Func<Point, int, bool> wheelPost,
		int width = Width,
		int height = Height,
		int maxPixels = 30000000,
		bool trimFixedBars = false)
	{
		AppSettings settings = new AppSettings
		{
			AutoCopy = false,
			AutoOpen = false,
			TrimFixedBars = trimFixedBars,
			AdaptiveCapture = true,
			MaxPixels = maxPixels
		};
		settings.Normalize();
		RegionSelectorForm form = new RegionSelectorForm(settings)
		{
			FrameProviderForTest = frameProvider,
			WheelPostForTest = wheelPost
		};
		form.StartHeadlessCaptureForTest(new Rectangle(0, 0, width, height));
		return form;
	}

	private static void Pump(RegionSelectorForm form, bool endHeadless = true)
	{
		SynchronizationContext? previous = SynchronizationContext.Current;
		SynchronizationContext.SetSynchronizationContext(null);
		try
		{
			form.PumpWheelQueueForTestAsync().GetAwaiter().GetResult();
		}
		finally
		{
			SynchronizationContext.SetSynchronizationContext(previous);
			if (endHeadless)
			{
				form.EndHeadlessCaptureForTest();
			}
		}
	}

	private static bool ContentMatches(RegionSelectorForm form, SyntheticPage page, int expectedRows, int pageTop)
	{
		if (!form.HasContentForTest || form.RowsForTest != expectedRows)
		{
			return false;
		}
		using Bitmap bitmap = form.BuildBitmapForTest();
		if (bitmap.Width != Width || bitmap.Height != expectedRows)
		{
			return false;
		}
		for (int y = 0; y < bitmap.Height; y++)
		{
			for (int x = 0; x < bitmap.Width; x++)
			{
				if (bitmap.GetPixel(x, y).ToArgb() != page.Pixel(pageTop + y, x))
				{
					return false;
				}
			}
		}
		return true;
	}

	private static ScreenFrame CreateFixedBandFrame(
		SyntheticPage page,
		int offset,
		int fixedTop,
		int fixedBottom)
	{
		int[] pixels = new int[Width * Height];
		byte[] gray = new byte[Width * Height];
		for (int y = 0; y < Height; y++)
		{
			int sourceY;
			if (y < fixedTop)
			{
				sourceY = y;
			}
			else if (y >= Height - fixedBottom)
			{
				sourceY = PageHeight - (Height - y);
			}
			else
			{
				sourceY = offset + y;
			}
			for (int x = 0; x < Width; x++)
			{
				int index = y * Width + x;
				pixels[index] = page.Pixel(sourceY, x);
				gray[index] = page.Gray(sourceY, x);
			}
		}
		return new ScreenFrame
		{
			Width = Width,
			Height = Height,
			Pixels = pixels,
			Gray = gray
		};
	}

	private sealed class ImmediateScrollTarget
	{
		private readonly SyntheticPage _page;

		private readonly int _rowsPerWheelStep;

		private readonly int _frameHeight;

		private int _offset;

		public ImmediateScrollTarget(SyntheticPage page, int rowsPerWheelStep, int frameHeight = Height)
		{
			_page = page;
			_rowsPerWheelStep = rowsPerWheelStep;
			_frameHeight = frameHeight;
		}

		public int Posted { get; private set; }

		public ScreenFrame Read()
		{
			return _page.Slice(_offset, _frameHeight);
		}

		public bool Post(Point _, int delta)
		{
			Posted++;
			_offset += Math.Sign(delta) * _rowsPerWheelStep;
			return true;
		}
	}

	private sealed class DeferredScrollTarget
	{
		private readonly SyntheticPage _page;

		private readonly int _rowsPerWheelStep;

		private readonly int _paintRowsPerRead;

		private int _paintedOffset;

		public DeferredScrollTarget(SyntheticPage page, int rowsPerWheelStep, int paintRowsPerRead)
		{
			_page = page;
			_rowsPerWheelStep = rowsPerWheelStep;
			_paintRowsPerRead = paintRowsPerRead;
		}

		public int Posted { get; private set; }

		public int TargetOffset { get; private set; }

		public ScreenFrame Read()
		{
			if (_paintedOffset < TargetOffset)
			{
				_paintedOffset = Math.Min(TargetOffset, _paintedOffset + _paintRowsPerRead);
			}
			return _page.Slice(_paintedOffset, Height);
		}

		public bool Post(Point _, int delta)
		{
			Posted++;
			TargetOffset += Math.Sign(delta) * _rowsPerWheelStep;
			return true;
		}
	}

	private sealed class SyntheticPage
	{
		private readonly int _width;

		private readonly int _height;

		private readonly int[] _pixels;

		private readonly byte[] _gray;

		public SyntheticPage(int width, int height, int seed)
		{
			_width = width;
			_height = height;
			_pixels = new int[width * height];
			_gray = new byte[width * height];
			uint state = (uint)seed;
			for (int index = 0; index < _pixels.Length; index++)
			{
				state = state * 1664525u + 1013904223u;
				byte value = (byte)(state >> 24);
				_gray[index] = value;
				_pixels[index] = -16777216 | (value << 16) | (value << 8) | value;
			}
		}

		public int Pixel(int y, int x)
		{
			return _pixels[y * _width + x];
		}

		public byte Gray(int y, int x)
		{
			return _gray[y * _width + x];
		}

		public ScreenFrame Slice(int top, int height)
		{
			if (top < 0 || top + height > _height)
			{
				throw new ArgumentOutOfRangeException(nameof(top));
			}
			int[] pixels = new int[_width * height];
			byte[] gray = new byte[_width * height];
			Array.Copy(_pixels, top * _width, pixels, 0, pixels.Length);
			Array.Copy(_gray, top * _width, gray, 0, gray.Length);
			return new ScreenFrame
			{
				Width = _width,
				Height = height,
				Gray = gray,
				Pixels = pixels
			};
		}
	}
}
