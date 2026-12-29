using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.IO;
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

	private const int EdgeFrameWidth = 300;

	private const int EdgeFrameHeight = 600;

	private const int EdgeStartOffset = 600;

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
		RunCase("多次重建与回滚", ReplayOffsets, ref passed, ref failed);
		RunCase("重建出现缺口时保留原图", RejectInvalidRebuild, ref passed, ref failed);
		RunCase("重建与缓冲池复用", ReplayNativeFrames, ref passed, ref failed);
		RunCase("第 14 段后迟到侧栏", LateSidebar, ref passed, ref failed);
		RunCase("稀疏文字与大底栏", SparseText, ref passed, ref failed);
		RunCase("抓帧解码", BitmapDecode, ref passed, ref failed);
		RunCase("任意选区直接保存", TinySelectionSave, ref passed, ref failed);
		RunCase("左栏和双层输入框上方小范围上滚", CompactQuestionPane, ref passed, ref failed);
		RunCase("悬浮提示遮住侧栏边线后反向扩展", ObscuredSidebar, ref passed, ref failed);
		RunCase("窄正文跨越浅色阴影与大段留白", ShadedWhitespace, ref passed, ref failed);
		RunCase("跨屏回到已截位置并补齐缺口", RevisitCapturedRange, ref passed, ref failed);
		RunCase("拼接中断后保留保存与取消选项", InterruptedExport, ref passed, ref failed);
		RunCase("旧侧栏设置覆盖移动正文", StaleColumns, ref passed, ref failed);
		RunCase("小选区忽略不适用的固定值并滚动", SmallSelectionScroll, ref passed, ref failed);
		RunCase("快速滚动", FastBurst, ref passed, ref failed);
		RunCase("长距离快速滚动", FastBurstLong, ref passed, ref failed);
                RunCase("原生滚轮跟随", NativeWheelFollow, ref passed, ref failed);
                RunCase("原生滚轮变速跟随", NativeWheelVariableSpeed, ref passed, ref failed);
                RunCase("原生滚轮向上补抓", NativeWheelReverse, ref passed, ref failed);
                RunCase("原生滚轮周期内容", NativeWheelPeriodic, ref passed, ref failed);
                RunCase("原生滚轮周期内容+固定栏+动态带", NativeWheelPeriodicFixedDynamic, ref passed, ref failed);
                RunCase("定时器路径跟随", TimerGrabFollow, ref passed, ref failed);
                RunCase("定时器路径大步长", TimerGrabLargeStep, ref passed, ref failed);
                RunCase("597×900 长页面跟随", LargePageFollow, ref passed, ref failed);
                RunCase("原生滚轮固定栏", NativeWheelFixedBars, ref passed, ref failed);
                RunCase("经典模式固定栏去重", NativeWheelFixedBarsClassic, ref passed, ref failed);
                RunCase("原生滚轮直接放行", NativeWheelPassThrough, ref passed, ref failed);
                RunCase("原生滚轮持续动画超时", NativeUnstableFailsClosed, ref passed, ref failed);
                RunCase("原生滚轮持续动画静稳后完成", NativeAnimatedBandFinishes, ref passed, ref failed);
                RunCase("原生滚轮撕裂帧跳过", NativeTornFrameRecovers, ref passed, ref failed);
                RunCase("原生滚轮首帧后撕裂跳过", NativeTornFirstStepRecovers, ref passed, ref failed);
                RunCase("原生滚轮连续抓帧失败", NativeCaptureFailureFailsClosed, ref passed, ref failed);
                RunCase("原生抓帧缓冲区复用", NativeFramePoolReuse, ref passed, ref failed);
		RunCase("快速滚动反向", ReverseBurst, ref passed, ref failed);
		RunCase("快速滚动 + 延迟绘制", DeferredPaint, ref passed, ref failed);
		RunCase("快速滚动 + 慢速绘制", FastScrollSlowPaint, ref passed, ref failed);
		RunCase("跨度超限自动补抓", GapAutoRecovery, ref passed, ref failed);
		RunCase("滚动侧栏不误判固定", RollingSidebarNotFixed, ref passed, ref failed);
		RunCase("494×900 固定顶底栏快速滚动", DshLikePage, ref passed, ref failed);
		RunCase("上固定+左固定双向滚动", FixedTopAndLeftReversible, ref passed, ref failed);
		RunCase("固定部件×滚动方向矩阵", FixedEdgesMatrix, ref passed, ref failed);
		RunCase("复杂界面：四边固定+动态带+双向滚动", ComplexFixedChrome, ref passed, ref failed);
		RunCase("固定顶底栏含动画", AnimatedFixedBars, ref passed, ref failed);
		RunCase("固定列晚到识别（小幅起步滚动）", LateFixedColumns, ref passed, ref failed);
		RunCase("手动固定区域（左/顶/底）大底栏", LateFixedRows, ref passed, ref failed);
		RunCase("固定顶底栏 + 快速滚动", FixedChromeScroll, ref passed, ref failed);
		RunCase("快速滚动后立即完成", FastBurstThenFinish, ref passed, ref failed);
		RunCase("目标忽略滚轮", IgnoredWheel, ref passed, ref failed);
		RunCase("滚轮投递失败", DeliveryFailure, ref passed, ref failed);
		RunCase("滚轮回放异常失败闭合", PumpExceptionFailsClosed, ref passed, ref failed);
		RunCase("尺寸上限保存已确认内容", RowLimitSavesPartial, ref passed, ref failed);
		RunCase("原生滚动立即结束与延迟绘制", () => NativeFinishCase(false, false), ref passed, ref failed);
		RunCase("未确认末屏仅保存连续部分", () => NativeFinishCase(true, false), ref passed, ref failed);
		RunCase("原生滚动达上限自动导出", () => NativeFinishCase(false, true), ref passed, ref failed);
		RunCase("固定侧栏只拼接滚动内容", FixedSidebarScroll, ref passed, ref failed);
		RunCase("固定侧栏含动态小区域", FixedSidebarWithAnimation, ref passed, ref failed);
		RunCase("截图区域变化失败闭合", GeometryChangeFailsClosed, ref passed, ref failed);
                RunCase("结束前确认最终画面", FinalSettleBeforeFinish, ref passed, ref failed);
                RunCase("结束前未确认自动复核", FinishAfterUnresolvedMiss, ref passed, ref failed);
                RunCase("保存导出端到端", EndToEndSave, ref passed, ref failed);
                RunCase("结果回调异常不影响关闭", ResultHandlerFailureIsolated, ref passed, ref failed);
		Console.WriteLine($"\n结果：{passed} PASS，{failed} FAIL");
		Environment.ExitCode = failed == 0 ? 0 : 1;
	}

	private static (bool Pass, string Detail) ReplayOffsets()
	{
		foreach (int[] steps in new[] { new[] { 64, 64, 64 }, new[] { 64, 10, 6, -8, 64 }, new[] { 64, -90, 10, -50, 64 } })
		{
			SyntheticPage page = new SyntheticPage(Width, PageHeight, 123);
			int cursor = 0, min = 0, max = 0;
			using var form = CreateHeadlessForm(() => page.Slice(500, Height), (_, _) => true, trimFixedBars: true);
			foreach (int delta in steps)
			{
				cursor += delta;
				min = Math.Min(min, cursor);
				max = Math.Max(max, cursor);
				form.ApplyOffsetForTest(page.Slice(500 + cursor, Height), delta, 0, 0);
			}
			foreach (int top in new[] { 12, 13, 21, 51 })
			{
				form.ApplyOffsetForTest(page.Slice(500 + cursor, Height), 0, top, 12);
				int expected = Height - top - 12 + max - min;
				if (form.CursorForTest != cursor || !ContentMatches(form, page, expected, 500 + min + top))
					return (false, $"顶栏 {top}，位置 {form.CursorForTest}/{cursor}，行 {form.RowsForTest}/{expected}");
			}
		}
		return (true, "3 组正反向位移，4 次边界更新，逐像素一致");
	}

	private static (bool Pass, string Detail) RejectInvalidRebuild()
	{
		SyntheticPage page = new SyntheticPage(Width, PageHeight, 481);
		using var form = CreateHeadlessForm(() => page.Slice(0, Height), (_, _) => true, trimFixedBars: true);
		if (!form.ApplyOffsetForTest(page.Slice(180, Height), 180, 0, 0))
			return (false, "初始位移未提交");
		bool rejected = !form.ApplyOffsetForTest(page.Slice(181, Height), 1, 40, 40);
		return (rejected && form.IncompleteForTest && form.CursorForTest == 180
			&& ContentMatches(form, page, Height + 180, 0), $"位置 {form.CursorForTest}/180，行 {form.RowsForTest}/420");
	}

	private static (bool Pass, string Detail) ReplayNativeFrames()
	{
		SyntheticPage page = new SyntheticPage(Width, PageHeight, 456);
		using var form = CreateHeadlessForm(() => page.Slice(0, Height), (_, _) => true, trimFixedBars: true);
		ScreenFrame? previous = null;
		for (int i = 1; i <= 9; i++)
		{
			ScreenFrame buffer = form.RentNativeFrameForTest(previous, null);
			ScreenFrame source = page.Slice(i * 40, Height);
			source.Pixels.CopyTo(buffer.Pixels, 0);
			source.Gray.CopyTo(buffer.Gray, 0);
			form.ApplyOffsetForTest(buffer, 40, 0, 0);
			previous = buffer;
		}
		form.ApplyOffsetForTest(previous!, 0, 16, 20);
		return (ContentMatches(form, page, 564, 16), $"9 次复用，行 {form.RowsForTest}/564");
	}

	private static (bool Pass, string Detail) LateSidebar()
	{
		const int width = 300, left = 48;
		SyntheticPage page = new SyntheticPage(width, PageHeight, 781);
		int position = 0;
		ScreenFrame Compose()
		{
			var frame = page.Slice(position, Height);
			for (int y = 0; y < Height; y++)
			for (int x = 0; x < left; x++)
			{
				frame.Pixels[y * width + x] = page.Pixel(y, x);
				frame.Gray[y * width + x] = page.Gray(y, x);
			}
			return frame;
		}
		using var form = CreateHeadlessForm(Compose, (_, _) => true, width);
		for (int i = 0; i < 14; i++)
		{
			position += 8;
			form.ApplyOffsetForTest(Compose(), 8, 0, 0);
		}
		position += 8;
		form.ReadFrameForTest();
		using var bitmap = form.BuildBitmapForTest();
		int[] pixels = ReadBitmapPixels(bitmap);
		for (int y = 0; y < bitmap.Height; y++)
		for (int x = 0; x < width; x++)
			if (pixels[y * width + x] != (y >= Height && x < left ? -1 : page.Pixel(y, x)))
				return (false, $"错误像素 ({x},{y})");
		return (bitmap.Height == Height + position && form.CursorForTest == position, $"行 {bitmap.Height}/{Height + position}");
	}

	private static (bool Pass, string Detail) SparseText()
	{
		foreach ((int w, int h) in new[] { (1182, 562), (1383, 630) })
		{
			const int top = 69, bottom = 240, left = 144, right = 90;
			using Bitmap document = new Bitmap(w, 1100);
			using (Graphics g = Graphics.FromImage(document))
			{
				g.Clear(Color.White);
				using Font font = new Font("Segoe UI", 11);
				for (int i = 0; i < 36; i++)
					g.DrawString($"Line {i:D3}  #{i * 37}", font, Brushes.Black, w / 2 - 70, 31 * i);
			}
			int offset = 0;
			ScreenFrame Compose()
			{
				using Bitmap frame = new Bitmap(w, h);
				using (Graphics g = Graphics.FromImage(frame))
				{
					g.Clear(Color.SlateGray);
					g.FillRectangle(Brushes.LightBlue, 0, top, w, h - top - bottom);
					g.DrawImageUnscaled(document, 0, top - offset);
					g.FillRectangle(Brushes.SlateGray, 0, 0, w, top);
					g.FillRectangle(Brushes.SlateGray, 0, h - bottom, w, bottom);
					g.FillRectangle(Brushes.LightBlue, 0, top, left, h - top - bottom);
					g.FillRectangle(Brushes.LightBlue, w - right, top, right, h - top - bottom);
				}
				return ScreenGrabber.DecodeBitmap(frame);
			}
			using var form = CreateHeadlessForm(Compose, (_, _) => true, w, h, fixedTop: top, fixedBottom: bottom);
			foreach (int step in new[] { 7, 8, 9, 4, 10, 64, -8, 64 })
			{
				offset += step;
				form.ReadFrameForTest();
				if (form.CursorForTest != offset)
					return (false, $"{w}×{h} 位置 {form.CursorForTest}/{offset}");
			}
			using var bitmap = form.BuildBitmapForTest();
			if (bitmap.Height != h + offset)
				return (false, $"高度 {bitmap.Height}/{h + offset}");
			int[] pixels = ReadBitmapPixels(bitmap);
			int[] expected = ReadBitmapPixels(document);
			for (int y = 0; y < bitmap.Height; y++)
			for (int x = 0; x < w; x++)
			{
				int value = y < top || y >= bitmap.Height - bottom ? Color.SlateGray.ToArgb()
					: x < left || x >= w - right ? (y < h - bottom ? Color.LightBlue.ToArgb() : -1)
					: expected[(y - top) * w + x];
				if (pixels[y * w + x] != value) return (false, $"错误像素 ({x},{y})");
			}
		}
		return (true, "两种选区逐像素一致");
	}

	private static (bool Pass, string Detail) ObscuredSidebar()
	{
		const int w = 360, h = 300, left = 130, bottom = 100;
		var pixels = new int[w*h];
		for (int y = 0; y < h; y++)
		for (int x = 0; x < w; x++)
		{
			int color = x == left-1 ? 211 : x < left ? 231 : 255;
			if (y >= 235 && y < 275 && x >= 63 && x < 152) color = 30+y%9;
			pixels[y*w+x] = unchecked((int)0xff000000) | color*0x10101;
		}
		var acc = new ScrollAccumulator(false,1_000_000);
		acc.AddFirstFrame(new ScreenFrame { Width=w, Height=h, Pixels=pixels });
		acc.ExtendColumnFill(left,0);
		acc.SetScrollPane(new ScrollPane(left,0,0,bottom,w-left,0,0));
		acc.ApplyFixedInsets(0,bottom);
		var body = new int[(w-left)*h];
		Array.Fill(body,-1);
		var frame = new ScreenFrame { Width=w-left, Height=h, Pixels=body };
		acc.Push(frame,-45,0,bottom);
		acc.Push(frame,105,0,bottom);
		using var image = acc.BuildBitmap();
		var output = ReadBitmapPixels(image);
		for (int y = 0; y < image.Height; y++)
		for (int x = 0; x < left; x++)
		{
			int source = y-45;
			int expected = source < 0 || source >= h ? -1 : pixels[source*w+x];
			if (output[y*w+x] != expected) return (false,$"侧栏错位 {x},{y}");
		}
		return (image.Height == h+105, $"上移 45，再向下扩展 60，侧栏保留一次，高度 {image.Height}");
	}

	private static (bool Pass, string Detail) ShadedWhitespace()
	{
		// A narrow chat crop. A blank band almost fills the document pane,
		// leaving only faint glyphs under the shadow of the fixed input box.
		const int width = 467, height = 343, left = 244, visible = 235;
		int position = 0;
		int Body(int x, int y)
		{
			if (y >= -249 && y < -39) return 255;
			int hash = unchecked((x*3457 ^ y*1289)*17389);
			return x >= left+12 && x < width-8 && ((hash >> 8) & 7) < 3 ? 150+((hash>>14)&15) : 255;
		}
		ScreenFrame Sample()
		{
			var pixels = new int[width*height];
			var gray = new byte[pixels.Length];
			for (int y = 0; y < height; y++)
				for (int x = 0; x < width; x++)
				{
					int value = x < left ? (x == left-1 ? 200 : 245)
						: y >= visible ? (y == visible ? 200 : 248) : Body(x,y+position);
					if (x >= left+75 && y >= 182 && y < visible) value -= y < 210 ? 1 : 2;
					int i = y*width+x;
					pixels[i] = unchecked((int)0xff000000) | value*0x10101;
					gray[i] = (byte)value;
				}
			return new ScreenFrame { Width=width, Height=height, Pixels=pixels, Gray=gray };
		}
		var initial = Sample();
		using var form = CreateHeadlessForm(Sample,(_,_)=>true,width,height,fixedTop:69,fixedBottom:240);
		int steps = 0;
		foreach (int target in new[]{-330,-75,-420,-180,-390})
		{
			while (position != target)
			{
				position += Math.Clamp(target-position,-15,15);
				steps++;
				if (!form.ReadFrameForTest() || form.CursorForTest != position)
					return (false,$"第 {steps} 帧位置 {form.CursorForTest}/{position}");
			}
		}
		using var image = form.BuildBitmapForTest();
		var actual = ReadBitmapPixels(image);
		if (image.Width != width || image.Height != height+420 || !actual.AsSpan(420*width).SequenceEqual(initial.Pixels))
			return (false,"固定侧栏、输入框或首屏发生变化");
		for (int y = 0; y < 420; y++)
			for (int x = 0; x < width; x++)
			{
				int gray = x < left ? 255 : Body(x,y-420);
				if (actual[y*width+x] != (unchecked((int)0xff000000) | gray*0x10101))
					return (false,$"接缝像素不符 {x},{y}");
			}
		return (!form.IncompleteForTest,$"上滚与换向 {steps} 帧，首屏和新增行逐像素一致");
	}

	private static (bool Pass, string Detail) CompactQuestionPane()
	{
		const int w = 607, h = 350, left = 257, visible = 155, origin = 1000;
		int position = 0;
		var page = new SyntheticPage(w-left,PageHeight,815);
		int Pixel(int x, int y, int scroll)
		{
			if (x < left) return x == left-1 ? Color.LightGray.ToArgb() : Color.AliceBlue.ToArgb();
			if (y >= visible)
			{
				if (y >= 294 && y < 301) return page.Pixel(origin+y+scroll,x-left);
				if (y == 158 && x > left+24) return Color.Gainsboro.ToArgb();
				return Color.White.ToArgb();
			}
			if (y >= 116 && y < 153 && x >= 574) return Color.Lavender.ToArgb();
			return page.Pixel(origin+y+scroll,x-left);
		}
		ScreenFrame Frame()
		{
			var pixels = new int[w*h];
			var gray = new byte[w*h];
			for (int y=0; y<h; y++)
				for (int x=0; x<w; x++)
				{
					int i = y*w+x;
					pixels[i] = Pixel(x,y,position);
					gray[i] = (byte)(pixels[i]>>8);
				}
			return new ScreenFrame { Width=w, Height=h, Pixels=pixels, Gray=gray };
		}
		var first = Frame();
		using var form = CreateHeadlessForm(Frame,(_,_)=>true,w,h,fixedTop:69,fixedBottom:240);
		foreach (int y in new[]{-4,-32,-63,-110,-187,-249,-290,-176,-218,-321,-407,-490,-815,-540})
		{
			position = y;
			bool ok = form.ReadFrameForTest();
			if (y == -815)
			{
				if (ok || form.CursorForTest!=-490) return (false,"跨过整屏后误接");
			}
			else if (!ok || form.CursorForTest!=y) return (false,$"位置 {form.CursorForTest}/{y}");
		}
		using var image = form.BuildBitmapForTest();
		var output = ReadBitmapPixels(image);
		if (image.Width != w || image.Height != h+540 || !output.AsSpan(540*w).SequenceEqual(first.Pixels))
			return (false,"首屏或固定区域被拆分");
		for (int y=0; y<540; y++)
			for (int x=0; x<w; x++)
				if (output[y*w+x] != (x < left ? -1 : page.Pixel(origin-540+y,x-left)))
					return (false,$"正文错位 {x}/{y}");
		return (true,$"首屏及上方新增 540 行逐像素一致，输出 {image.Height} 行");
	}

	private static (bool Pass, string Detail) RevisitCapturedRange()
	{
		const int width = 300, start = 700;
		int position = start;
		var page = new SyntheticPage(width, PageHeight, 617);
		using var form = CreateHeadlessForm(() => page.Slice(position, Height), (_, _) => true, width, Height);
		foreach (int next in new[] { 780, 900, 1000, 1120, 760, 604, 524, 1000, 1200, 1610, 1300, 1500 })
		{
			position = next;
			bool accepted = form.ReadFrameForTest();
			if (next == 1610)
			{
				if (accepted || form.CursorForTest != 1200 - start || form.IncompleteForTest)
					return (false, "不应接入没有重叠的画面，也不应立即丢弃现场");
			}
			else if (!accepted || form.CursorForTest != next - start)
				return (false, $"光标 {form.CursorForTest}/{next-start}");
		}
		using var image = form.BuildBitmapForTest();
		bool correct = ReadBitmapPixels(image).AsSpan().SequenceEqual(page.Slice(524, 1500 - 524 + Height).Pixels);
		return (correct, $"补齐后 {image.Height} 行，逐像素一致={correct}");
	}

	private static (bool Pass, string Detail) InterruptedExport()
	{
		string folder = Directory.CreateTempSubdirectory("longshot-interrupt-").FullName;
		var previous = SynchronizationContext.Current;
		try
		{
			var page = new SyntheticPage(Width, Height + 24, 732);
			foreach (bool save in new[] { false, true })
			{
				using var form = CreateHeadlessForm(() => page.Slice(0, Height), (_, _) => true, outputFolder: folder);
				var finished = new TaskCompletionSource<CaptureResult>(TaskCreationOptions.RunContinuationsAsynchronously);
				form.CaptureFinished += (_, result) => finished.TrySetResult(result);
				form.ApplyOffsetForTest(page.Slice(24, Height), 24, 0, 0);
				for (int n = 0; n < 5; n++) form.SimulateAlignmentMissForTest();
				if (!form.IncompleteForTest || form.IsCapturing) return (false, "未进入中断状态");
				SynchronizationContext.SetSynchronizationContext(null);
				if (save) form.FinishCapture(); else form.CancelCaptureForTest();
				if (!finished.Task.Wait(TimeSpan.FromSeconds(5))) return (false, "操作未完成");
				CaptureResult result = finished.Task.Result;
				if (!save)
				{
					if (result.Status != CaptureResultStatus.Cancelled || Directory.GetFiles(folder).Length > 0)
						return (false, "取消后意外导出");
					continue;
				}
				if (result.Status != CaptureResultStatus.Partial || result.FilePath is not string path || !path.Contains("_部分"))
					return (false, $"状态 {result.Status}，路径 {result.FilePath}");
				using var image = new Bitmap(path);
				if (!ReadBitmapPixels(image).AsSpan().SequenceEqual(page.Slice(0, Height + 24).Pixels))
					return (false, "输出存在漏行或重复");
			}
			return (true, "取消无文件，选择保存则逐像素保留连续部分");
		}
		finally
		{
			SynchronizationContext.SetSynchronizationContext(previous);
			Directory.Delete(folder, true);
		}
	}

	private static (bool Pass, string Detail) StaleColumns()
	{
		var page = new SyntheticPage(480, 400, 101);
		int pos = 0;
		using var form = CreateHeadlessForm(() => page.Slice(pos, 360), (_, _) => true, 480, 360,
			fixedLeft: 120, fixedRight: 60);
		pos = 40;
		if (!form.ReadFrameForTest()) return (false, "未确认位移");
		using var image = form.BuildBitmapForTest();
		return (ReadBitmapPixels(image).AsSpan().SequenceEqual(page.Slice(0, 400).Pixels), $"实际高度 {image.Height}/400");
	}

	private static (bool Pass, string Detail) TinySelectionSave()
	{
		string folder = Directory.CreateTempSubdirectory("longshot-tiny-").FullName;
		var previous = SynchronizationContext.Current;
		try
		{
			var settings = new AppSettings
			{
				AutoCopy = false, AutoOpen = false, OutputFolder = folder, TrimFixedBars = true,
				FixedLeft = 80, FixedRight = 64, FixedTop = 69, FixedBottom = 240, MaxPixels = 1000000
			};
			foreach ((int width, int height) in new[] { (1, 1), (15, 31), (1100, 960) })
			{
				var frame = new SyntheticPage(width, height, 411).Slice(0, height);
				using var form = new RegionSelectorForm(settings) { FrameProviderForTest = () => frame };
				var finished = new TaskCompletionSource<CaptureResult>(TaskCreationOptions.RunContinuationsAsynchronously);
				form.CaptureFinished += (_, result) => finished.TrySetResult(result);
				form.DragForTest(Point.Empty, new Point(width, 0));
				if (form.IsCapturing) return (false, "零高度误启动");
				form.DragForTest(new Point(width, height), Point.Empty);
				if (!form.IsCapturing || !form.HasContentForTest)
					return (false, $"{width}×{height} 未抓取首帧");
				SynchronizationContext.SetSynchronizationContext(null);
				form.FinishCapture();
				if (form.IsCapturing) form.PumpWheelQueueForTestAsync().GetAwaiter().GetResult();
				if (!finished.Task.Wait(TimeSpan.FromSeconds(5)) || finished.Task.Result.FilePath is not string path)
					return (false, $"{width}×{height} 未导出");
				using Bitmap saved = new Bitmap(path);
				if (saved.Width != width || saved.Height != height || !ReadBitmapPixels(saved).AsSpan().SequenceEqual(frame.Pixels))
					return (false, $"{width}×{height} 输出与首帧不一致");
			}
			return (settings.FixedTop == 69 && settings.FixedBottom == 240 && settings.FixedLeft == 80 && settings.FixedRight == 64,
				"反向拖拽 1×1、15×31、超出原预算的 1100×960，保存 PNG 逐像素一致，原设置保留");
		}
		finally
		{
			SynchronizationContext.SetSynchronizationContext(previous);
			Directory.Delete(folder, true);
		}
	}

	private static (bool Pass, string Detail) SmallSelectionScroll()
	{
		const int width = 15, height = 180;
		var page = new SyntheticPage(width, height + 24, 713);
		int position = 0;
		using var form = CreateHeadlessForm(() => page.Slice(position, height), (_, _) => true, width, height,
			trimFixedBars: true, fixedTop: 69, fixedBottom: 240, fixedLeft: 24);
		for (position = 8; position <= 24; position += 8)
		{
			if (!form.ReadFrameForTest() || form.CursorForTest != position)
				return (false, $"15×180 位置 {form.CursorForTest}/{position}");
		}
		using var bitmap = form.BuildBitmapForTest();
		bool match = ReadBitmapPixels(bitmap).AsSpan().SequenceEqual(page.Slice(0, height + 24).Pixels);
		return (match, $"高度 {bitmap.Height}/{height + 24}，逐像素一致={match}");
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

        private static (bool Pass, string Detail) NativeWheelVariableSpeed()
        {
                int[] steps = { 24, 24, 144, 144, 144, 144, 24, 24 };
                SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 4304);
                int offset = 0;
                int reads = 0;
                using RegionSelectorForm form = CreateHeadlessForm(
                        () =>
                        {
                                if (reads < steps.Length)
                                {
                                        offset += steps[reads];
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
                int expectedRows = Height + offset - steps[0];
                bool contentOk = ContentMatches(form, page, expectedRows, pageTop: steps[0]);
                bool pass = offset == 672
                        && form.RowsForTest == expectedRows
                        && form.CursorForTest == offset - steps[0]
                        && !form.IncompleteForTest
                        && !form.GapDetectedForTest
                        && contentOk;
                return (pass, $"变速滚动 {offset} 行，{form.SegmentsForTest} 段，{form.RowsForTest}/{expectedRows} 行，内容一致={contentOk}");
        }

        private static (bool Pass, string Detail) NativeWheelReverse()
        {
                SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 4901);
                int offset = 192;
                int reads = 0;
                using RegionSelectorForm form = CreateHeadlessForm(
                        () =>
                        {
                                if (reads > 0 && reads <= 7)
                                {
                                        offset -= 24;
                                }
                                reads++;
                                return page.Slice(offset, Height);
                        },
                        (_, _) => true);
                nint wheelData = Marshal.AllocHGlobal(Marshal.SizeOf<MsllHookStructTest>());
                try
                {
                        // 向上滚动：wheel delta > 0，方向提示为 -1。
                        MsllHookStructTest data = new MsllHookStructTest
                        {
                                MouseData = PassMark << 16
                        };
                        Marshal.StructureToPtr(data, wheelData, false);
                        form.InvokeNativeWheelHookForTest(wheelData);
                }
                finally
                {
                        Marshal.FreeHGlobal(wheelData);
                }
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
                int scrolled = 192 - offset;
                int expectedRows = Height + scrolled;
                bool contentOk = ContentMatches(form, page, expectedRows, pageTop: offset);
                bool pass = offset == 24
                        && form.RowsForTest == expectedRows
                        && form.CursorForTest == -scrolled
                        && !form.IncompleteForTest
                        && !form.GapDetectedForTest
                        && contentOk;
                return (pass, $"向上补抓 {scrolled} 行，{form.SegmentsForTest} 段，{form.RowsForTest}/{expectedRows} 行，内容一致={contentOk}");
        }

        private static (bool Pass, string Detail) NativeWheelPeriodic()
        {
                const int period = 48;
                PeriodicPage page = new PeriodicPage(Width, PageHeight, period, seed: 4501);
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
                nint wheelData = Marshal.AllocHGlobal(Marshal.SizeOf<MsllHookStructTest>());
                try
                {
                        MsllHookStructTest data = new MsllHookStructTest
                        {
                                MouseData = -PassMark << 16
                        };
                        Marshal.StructureToPtr(data, wheelData, false);
                        form.InvokeNativeWheelHookForTest(wheelData);
                }
                finally
                {
                        Marshal.FreeHGlobal(wheelData);
                }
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
                bool contentOk = PeriodicContentMatches(form, page, expectedRows, pageTop: 24);
                bool pass = offset == 192
                        && form.RowsForTest == expectedRows
                        && form.CursorForTest == offset - 24
                        && !form.IncompleteForTest
                        && !form.GapDetectedForTest
                        && contentOk;
                return (pass, $"周期 {period} 行，方向={form.WheelDirectionForTest}，原生跟随 {offset} 行，{form.SegmentsForTest} 段，{form.RowsForTest}/{expectedRows} 行，内容一致={contentOk}");
        }

        private static (bool Pass, string Detail) NativeWheelPeriodicFixedDynamic()
        {
                const int period = 48;
                const int fixedTop = 24;
                const int fixedBottom = 28;
                const int dynamicTop = Height - fixedBottom - 40;
                PeriodicPage page = new PeriodicPage(Width, PageHeight, period, seed: 4701);
                int offset = 0;
                int reads = 0;
                using RegionSelectorForm form = CreateHeadlessForm(
                        () =>
                        {
                                if (reads > 0 && reads <= 8)
                                {
                                        offset += 24;
                                }
                                int seed = 90000 + reads * 131;
                                reads++;
                                return CreatePeriodicFixedDynamicFrame(page, offset, fixedTop, fixedBottom, dynamicTop, seed);
                        },
                        (_, _) => true);
                nint wheelData = Marshal.AllocHGlobal(Marshal.SizeOf<MsllHookStructTest>());
                try
                {
                        MsllHookStructTest data = new MsllHookStructTest
                        {
                                MouseData = -PassMark << 16
                        };
                        Marshal.StructureToPtr(data, wheelData, false);
                        form.InvokeNativeWheelHookForTest(wheelData);
                }
                finally
                {
                        Marshal.FreeHGlobal(wheelData);
                }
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
                // 顶栏与底栏各保留一次：顶栏在长图最上方，底栏在长图最下方。
                int expectedRows = Height + offset;
                bool contentOk = PeriodicPrefixMatches(form, page, dynamicTop);
                bool pass = offset == 192
                        && form.RowsForTest == expectedRows
                        && form.CursorForTest == offset
                        && !form.IncompleteForTest
                        && !form.GapDetectedForTest
                        && contentOk;
                return (pass, $"周期+固定栏+动态带，固定 {fixedTop}/{fixedBottom}，动态带 {dynamicTop}，{form.RowsForTest}/{expectedRows} 行，前缀一致={contentOk}");
        }

        private static bool PeriodicPrefixMatches(RegionSelectorForm form, PeriodicPage page, int rows)
        {
                if (!form.HasContentForTest || form.RowsForTest < rows)
                {
                        return false;
                }
                using Bitmap bitmap = form.BuildBitmapForTest();
                int checkRows = Math.Min(rows, bitmap.Height);
                for (int y = 0; y < checkRows; y++)
                {
                        for (int x = 0; x < bitmap.Width; x++)
                        {
                                if (bitmap.GetPixel(x, y).ToArgb() != page.Pixel(y, x))
                                {
                                        return false;
                                }
                        }
                }
                return true;
        }

        private static ScreenFrame CreatePeriodicFixedDynamicFrame(
                PeriodicPage page,
                int offset,
                int fixedTop,
                int fixedBottom,
                int dynamicTop,
                int seed)
        {
                int[] pixels = new int[Width * Height];
                byte[] gray = new byte[Width * Height];
                uint state = (uint)seed;
                for (int y = 0; y < Height; y++)
                {
                        if (y >= dynamicTop && y < Height - fixedBottom)
                        {
                                for (int x = 0; x < Width; x++)
                                {
                                        state = state * 1664525u + 1013904223u;
                                        int value = (int)(state >> 24);
                                        int index = y * Width + x;
                                        pixels[index] = -16777216 | (value << 16) | (value << 8) | value;
                                        gray[index] = (byte)value;
                                }
                                continue;
                        }
                        int sourceY = y < fixedTop
                                ? y
                                : (y >= Height - fixedBottom ? PageHeight - (Height - y) : offset + y);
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

        private static (bool Pass, string Detail) TimerGrabLargeStep()
        {
                const int step = 200;
                SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 4602);
                int offset = 0;
                int reads = 0;
                using RegionSelectorForm form = CreateHeadlessForm(
                        () =>
                        {
                                if (reads < 8)
                                {
                                        offset += step;
                                }
                                reads++;
                                return page.Slice(offset, Height);
                        },
                        (_, _) => true);
                SynchronizationContext? previous = SynchronizationContext.Current;
                SynchronizationContext.SetSynchronizationContext(null);
                try
                {
                        for (int index = 0; index < 7; index++)
                        {
                                form.GrabOnceForTestAsync().GetAwaiter().GetResult();
                        }
                }
                finally
                {
                        SynchronizationContext.SetSynchronizationContext(previous);
                }
                int expectedRows = Height + offset - step;
                bool contentOk = ContentMatches(form, page, expectedRows, pageTop: step);
                bool pass = offset == step * 8
                        && form.RowsForTest == expectedRows
                        && form.CursorForTest == offset - step
                        && !form.IncompleteForTest
                        && !form.GapDetectedForTest
                        && contentOk;
                return (pass, $"定时器路径大步长 {offset} 行，{form.RowsForTest}/{expectedRows} 行，内容一致={contentOk}");
        }

        private static (bool Pass, string Detail) LargePageFollow()
        {
                const int width = 597;
                const int height = 900;
                const int pageHeight = 12000;
                const int step = 100;
                const int frames = 50;
                SyntheticPage page = new SyntheticPage(width, pageHeight, seed: 5001);
                int offset = 0;
                int reads = 0;
                using RegionSelectorForm form = CreateHeadlessForm(
                        () =>
                        {
                                if (reads > 0 && reads <= frames)
                                {
                                        offset += step;
                                }
                                reads++;
                                return page.Slice(offset, height);
                        },
                        (_, _) => true,
                        width: width,
                        height: height);
                nint wheelData = Marshal.AllocHGlobal(Marshal.SizeOf<MsllHookStructTest>());
                try
                {
                        MsllHookStructTest data = new MsllHookStructTest
                        {
                                MouseData = -PassMark << 16
                        };
                        Marshal.StructureToPtr(data, wheelData, false);
                        form.InvokeNativeWheelHookForTest(wheelData);
                }
                finally
                {
                        Marshal.FreeHGlobal(wheelData);
                }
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
                int expectedRows = height + offset;
                bool contentOk = SampleContentMatches(form, page, expectedRows, pageTop: 0, width);
                // 该用例的滚动由 frameProvider 每次读取推进 100 行，抓帧次数会随时序
                // 有 1～2 帧的波动；只要覆盖到绝大部分页面且拼接内容自洽即可。
                bool pass = offset >= step * (frames - 2)
                        && form.RowsForTest == expectedRows
                        && form.CursorForTest == offset
                        && !form.IncompleteForTest
                        && !form.GapDetectedForTest
                        && contentOk;
                return (pass, $"597×900 长页面跟随 {offset} 行，{form.SegmentsForTest} 段，{form.RowsForTest}/{expectedRows} 行，抽样一致={contentOk}，不完整={form.IncompleteForTest}，消息={form.IncompleteMessageForTest}");
        }

        private static bool SampleContentMatches(RegionSelectorForm form, SyntheticPage page, int expectedRows, int pageTop, int width)
        {
                if (!form.HasContentForTest || form.RowsForTest != expectedRows)
                {
                        return false;
                }
                using Bitmap bitmap = form.BuildBitmapForTest();
                if (bitmap.Width != width || bitmap.Height != expectedRows)
                {
                        return false;
                }
                for (int y = 0; y < bitmap.Height; y += 37)
                {
                        for (int x = 0; x < bitmap.Width; x += 11)
                        {
                                if (bitmap.GetPixel(x, y).ToArgb() != page.Pixel(pageTop + y, x))
                                {
                                        return false;
                                }
                        }
                }
                return true;
        }

        private static (bool Pass, string Detail) TimerGrabFollow()
        {
                SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 4601);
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
                // 首帧由 BeginCapture 的 GrabOnce 抓取，之后手动驱动定时器路径 7 次。
                // 必须在无 WinForms 同步上下文下同步驱动，否则 await 会等待并不存在的消息循环。
                SynchronizationContext? previous = SynchronizationContext.Current;
                SynchronizationContext.SetSynchronizationContext(null);
                try
                {
                        for (int index = 0; index < 7; index++)
                        {
                                form.GrabOnceForTestAsync().GetAwaiter().GetResult();
                        }
                }
                finally
                {
                        SynchronizationContext.SetSynchronizationContext(previous);
                }
                int expectedRows = Height + offset - 24;
                bool contentOk = ContentMatches(form, page, expectedRows, pageTop: 24);
                bool pass = offset == 192
                        && form.RowsForTest == expectedRows
                        && form.CursorForTest == offset - 24
                        && !form.IncompleteForTest
                        && !form.GapDetectedForTest
                        && contentOk;
                return (pass, $"定时器路径跟随 {offset} 行，{form.SegmentsForTest} 段，{form.RowsForTest}/{expectedRows} 行，内容一致={contentOk}");
        }

        private static bool PeriodicContentMatches(RegionSelectorForm form, PeriodicPage page, int expectedRows, int pageTop)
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

        private static (bool Pass, string Detail) NativeWheelFixedBarsClassic()
        {
                const int fixedTop = 24;
                const int fixedBottom = 28;
                SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 4303);
                int offset = 0;
                int reads = 0;
                using RegionSelectorForm form = CreateHeadlessForm(
                        () =>
                        {
                                // 首帧从页面顶部开始，之后每次滚动 24 行；这样经典模式
                                // 保留的顶部固定栏与页面内容可以逐像素对齐。
                                if (reads > 0 && reads <= 8)
                                {
                                        offset += 24;
                                }
                                reads++;
                                return CreateFixedBandFrame(page, offset, fixedTop, fixedBottom);
                        },
                        (_, _) => true,
                        trimFixedBars: false);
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
                int expectedRows = Height + offset;
                bool contentOk = true;
                using (Bitmap bitmap = form.BuildBitmapForTest())
                {
                        if (bitmap.Width != Width || bitmap.Height != expectedRows)
                        {
                                contentOk = false;
                        }
                        else
                        {
                                int alignedRows = Height - fixedBottom + offset;
                                for (int y = 0; y < alignedRows && contentOk; y++)
                                {
                                        for (int x = 0; x < Width; x++)
                                        {
                                                if (bitmap.GetPixel(x, y).ToArgb() != page.Pixel(y, x))
                                                {
                                                        contentOk = false;
                                                        break;
                                                }
                                        }
                                }
                                for (int y = alignedRows; y < expectedRows && contentOk; y++)
                                {
                                        int pageY = PageHeight - fixedBottom + (y - alignedRows);
                                        for (int x = 0; x < Width; x++)
                                        {
                                                if (bitmap.GetPixel(x, y).ToArgb() != page.Pixel(pageY, x))
                                                {
                                                        contentOk = false;
                                                        break;
                                                }
                                        }
                                }
                        }
                }
                bool pass = offset == 192
                        && form.RowsForTest == expectedRows
                        && form.CursorForTest == offset
                        && !form.IncompleteForTest
                        && !form.GapDetectedForTest
                        && contentOk;
                return (pass, $"关闭去除固定栏时保留顶部固定栏（长图顶部一次）与底部固定栏（长图底部一次），固定栏 {fixedTop}/{fixedBottom}，{form.RowsForTest}/{expectedRows} 行，内容一致={contentOk}");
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

	private static (bool Pass, string Detail) FixedChromeScroll()
	{
		const int frameWidth = 300;
		const int frameHeight = 600;
		const int topBar = 40;
		const int bottomBar = 60;
		SyntheticPage page = new SyntheticPage(frameWidth, PageHeight, seed: 24101);
		SyntheticPage topChrome = new SyntheticPage(frameWidth, topBar, seed: 24102);
		SyntheticPage bottomChrome = new SyntheticPage(frameWidth, bottomBar, seed: 24103);
		int offset = 0;
		int posted = 0;
		ScreenFrame Compose()
		{
			int[] pixels = new int[frameWidth * frameHeight];
			byte[] gray = new byte[frameWidth * frameHeight];
			for (int y = 0; y < frameHeight; y++)
			{
				for (int x = 0; x < frameWidth; x++)
				{
					int index = y * frameWidth + x;
					if (y < topBar)
					{
						pixels[index] = topChrome.Pixel(y, x);
						gray[index] = topChrome.Gray(y, x);
					}
					else if (y >= frameHeight - bottomBar)
					{
						int chromeY = y - (frameHeight - bottomBar);
						pixels[index] = bottomChrome.Pixel(chromeY, x);
						gray[index] = bottomChrome.Gray(chromeY, x);
					}
					else
					{
						int sourceY = Math.Clamp(offset + y - topBar, 0, PageHeight - 1);
						pixels[index] = page.Pixel(sourceY, x);
						gray[index] = page.Gray(sourceY, x);
					}
				}
			}
			return new ScreenFrame
			{
				Width = frameWidth,
				Height = frameHeight,
				Pixels = pixels,
				Gray = gray
			};
		}
		using RegionSelectorForm form = CreateHeadlessForm(
			Compose,
			(_, _) =>
			{
				posted++;
				offset = Math.Clamp(offset + 120, 0, PageHeight - frameHeight);
				return true;
			},
			width: frameWidth,
			height: frameHeight);
		form.SuppressOutputForTest = true;
		for (int index = 0; index < 3; index++)
		{
			form.QueueWheelForTest(PassMark);
		}
		Pump(form);
		// 顶栏、底栏各保留一次，滚动内容 860 行，长图总高 960。
		int expectedRows = frameHeight + 3 * 120;
		bool rowsOk = form.RowsForTest == expectedRows;
		bool contentOk = true;
		using (Bitmap bitmap = form.BuildBitmapForTest())
		{
			if (bitmap.Width != frameWidth || bitmap.Height != expectedRows)
			{
				contentOk = false;
			}
			else
			{
				int contentRows = frameHeight - topBar - bottomBar + 3 * 120;
				for (int y = 0; y < topBar && contentOk; y++)
				{
					for (int x = 0; x < frameWidth; x++)
					{
						if (bitmap.GetPixel(x, y).ToArgb() != topChrome.Pixel(y, x))
						{
							contentOk = false;
							break;
						}
					}
				}
				for (int row = 0; row < contentRows && contentOk; row++)
				{
					int y = topBar + row;
					for (int x = 0; x < frameWidth; x++)
					{
						if (bitmap.GetPixel(x, y).ToArgb() != page.Pixel(row, x))
						{
							contentOk = false;
							break;
						}
					}
				}
				int bottomStart = bitmap.Height - bottomBar;
				for (int y = 0; y < bottomBar && contentOk; y++)
				{
					for (int x = 0; x < frameWidth; x++)
					{
						if (bitmap.GetPixel(x, bottomStart + y).ToArgb() != bottomChrome.Pixel(y, x))
						{
							contentOk = false;
							break;
						}
					}
				}
			}
		}
		bool pass = posted >= 3
			&& rowsOk
			&& form.SegmentsForTest >= 2
			&& !form.IncompleteForTest
			&& !form.GapDetectedForTest
			&& contentOk;
		return (pass, $"顶部 {topBar} 行 + 底部 {bottomBar} 行固定、每批 120 行：拼接 {form.RowsForTest}/{expectedRows} 行，{form.SegmentsForTest} 段，顶底各一次={contentOk}，不完整={form.IncompleteForTest}");
	}

	private static (bool Pass, string Detail) FixedTopAndLeftReversible()
	{
		const int width = 300;
		const int height = 600;
		const int topBar = 40;
		const int leftBar = 80;
		SyntheticPage page = new SyntheticPage(width, PageHeight, seed: 28101);
		SyntheticPage topChrome = new SyntheticPage(width, topBar, seed: 28102);
		SyntheticPage leftChrome = new SyntheticPage(leftBar, height, seed: 28103);
		ScreenFrame Compose(int offset)
		{
			int[] pixels = new int[width * height];
			byte[] gray = new byte[width * height];
			for (int y = 0; y < height; y++)
			{
				int sourceY = Math.Clamp(offset + y - topBar, 0, PageHeight - 1);
				for (int x = 0; x < width; x++)
				{
					int index = y * width + x;
					if (y < topBar)
					{
						pixels[index] = topChrome.Pixel(y, x);
						gray[index] = topChrome.Gray(y, x);
					}
					else if (x < leftBar)
					{
						pixels[index] = leftChrome.Pixel(y, x);
						gray[index] = leftChrome.Gray(y, x);
					}
					else
					{
						pixels[index] = page.Pixel(sourceY, x);
						gray[index] = page.Gray(sourceY, x);
					}
				}
			}
			return new ScreenFrame
			{
				Width = width,
				Height = height,
				Pixels = pixels,
				Gray = gray
			};
		}
		ScrollAccumulator accumulator = new ScrollAccumulator(trimFixedBars: false, 60000000L);
		accumulator.SetColumnFill(leftBar, 0);
		accumulator.AddFirstFrame(Compose(600));
		ScreenFrame Crop(ScreenFrame frame) => FrameStitcher.CropColumnsWithPixels(frame, leftBar, width);
		bool downOk = accumulator.Push(Crop(Compose(900)), 300, topBar, 0);
		bool upOk = accumulator.Push(Crop(Compose(100)), -500, topBar, 0);
		using Bitmap bitmap = accumulator.BuildBitmap();
		// 固定顶栏（HARNESS 那一行）只应在长图里出现一次；统计它的出现次数。
		int topRowMatches = 0;
		for (int y = 0; y + topBar <= bitmap.Height; y++)
		{
			bool matches = true;
			for (int x = leftBar; x < width && matches; x += 17)
			{
				if (bitmap.GetPixel(x, y).ToArgb() != topChrome.Pixel(0, x))
				{
					matches = false;
				}
			}
			if (matches)
			{
				topRowMatches++;
			}
		}
		bool topBandAtTop = bitmap.Height >= topBar;
		for (int y = 0; y < topBar && topBandAtTop; y++)
		{
			for (int x = leftBar; x < width; x += 17)
			{
				if (bitmap.GetPixel(x, y).ToArgb() != topChrome.Pixel(y, x))
				{
					topBandAtTop = false;
					break;
				}
			}
		}
		bool pass = downOk && upOk && bitmap.Height > height && !accumulator.GapDetected && topBandAtTop;
		return (pass, $"上固定 {topBar} + 左固定 {leftBar}、先下后上：{bitmap.Width}×{bitmap.Height}，下滚={downOk}，上滚={upOk}，顶栏在长图顶部={topBandAtTop}，顶栏行匹配={topRowMatches}");
	}

	private static (bool Pass, string Detail) DshLikePage()
	{
		const int frameWidth = 494;
		const int frameHeight = 900;
		const int topBar = 40;
		const int bottomBar = 80;
		SyntheticPage page = new SyntheticPage(frameWidth, PageHeight, seed: 27101);
		SyntheticPage topChrome = new SyntheticPage(frameWidth, topBar, seed: 27102);
		SyntheticPage bottomChrome = new SyntheticPage(frameWidth, bottomBar, seed: 27103);
		int offset = 0;
		ScreenFrame Compose()
		{
			int[] pixels = new int[frameWidth * frameHeight];
			byte[] gray = new byte[frameWidth * frameHeight];
			for (int y = 0; y < frameHeight; y++)
			{
				for (int x = 0; x < frameWidth; x++)
				{
					int index = y * frameWidth + x;
					if (y < topBar)
					{
						pixels[index] = topChrome.Pixel(y, x);
						gray[index] = topChrome.Gray(y, x);
					}
					else if (y >= frameHeight - bottomBar)
					{
						int chromeY = y - (frameHeight - bottomBar);
						pixels[index] = bottomChrome.Pixel(chromeY, x);
						gray[index] = bottomChrome.Gray(chromeY, x);
					}
					else
					{
						int sourceY = Math.Clamp(offset + y - topBar, 0, PageHeight - 1);
						pixels[index] = page.Pixel(sourceY, x);
						gray[index] = page.Gray(sourceY, x);
					}
				}
			}
			return new ScreenFrame
			{
				Width = frameWidth,
				Height = frameHeight,
				Pixels = pixels,
				Gray = gray
			};
		}
		using RegionSelectorForm form = CreateHeadlessForm(
			Compose,
			(_, _) =>
			{
				offset = Math.Clamp(offset + 300, 0, PageHeight - frameHeight);
				return true;
			},
			width: frameWidth,
			height: frameHeight);
		form.SuppressOutputForTest = true;
		for (int index = 0; index < 3; index++)
		{
			form.QueueWheelForTest(PassMark);
		}
		Pump(form);
		int expectedRows = frameHeight + 3 * 300;
		bool contentOk = true;
		using (Bitmap bitmap = form.BuildBitmapForTest())
		{
			if (bitmap.Width != frameWidth || bitmap.Height != expectedRows)
			{
				contentOk = false;
			}
			else
			{
				int contentRows = frameHeight - topBar - bottomBar + 3 * 300;
				for (int y = 0; y < topBar && contentOk; y++)
				{
					for (int x = 0; x < frameWidth; x++)
					{
						if (bitmap.GetPixel(x, y).ToArgb() != topChrome.Pixel(y, x))
						{
							contentOk = false;
							break;
						}
					}
				}
				for (int row = 0; row < contentRows && contentOk; row++)
				{
					int y = topBar + row;
					for (int x = 0; x < frameWidth; x++)
					{
						if (bitmap.GetPixel(x, y).ToArgb() != page.Pixel(row, x))
						{
							contentOk = false;
							break;
						}
					}
				}
				int bottomStart = bitmap.Height - bottomBar;
				for (int y = 0; y < bottomBar && contentOk; y++)
				{
					for (int x = 0; x < frameWidth; x++)
					{
						if (bitmap.GetPixel(x, bottomStart + y).ToArgb() != bottomChrome.Pixel(y, x))
						{
							contentOk = false;
							break;
						}
					}
				}
			}
		}
		bool pass = form.RowsForTest == expectedRows
			&& form.SegmentsForTest >= 2
			&& !form.IncompleteForTest
			&& !form.GapDetectedForTest
			&& contentOk;
		return (pass, $"494×900、顶部 40 + 底部 80 固定、每批滚 300：拼接 {form.RowsForTest}/{expectedRows} 行，{form.SegmentsForTest} 段，顶底各一次={contentOk}，不完整={form.IncompleteForTest}");
	}

	private static (bool Pass, string Detail) RollingSidebarNotFixed()
	{
		const int frameWidth = 400;
		const int sidebarWidth = 120;
		SyntheticPage sidebarPage = new SyntheticPage(sidebarWidth, PageHeight, seed: 26101);
		SyntheticPage bodyPage = new SyntheticPage(frameWidth - sidebarWidth, PageHeight, seed: 26102);
		ScreenFrame Compose(int offset)
		{
			int[] pixels = new int[frameWidth * Height];
			byte[] gray = new byte[frameWidth * Height];
			for (int y = 0; y < Height; y++)
			{
				int sourceY = Math.Clamp(offset + y, 0, PageHeight - 1);
				for (int x = 0; x < frameWidth; x++)
				{
					int index = y * frameWidth + x;
					if (x < sidebarWidth)
					{
						pixels[index] = sidebarPage.Pixel(sourceY, x);
						gray[index] = sidebarPage.Gray(sourceY, x);
					}
					else
					{
						pixels[index] = bodyPage.Pixel(sourceY, x - sidebarWidth);
						gray[index] = bodyPage.Gray(sourceY, x - sidebarWidth);
					}
				}
			}
			return new ScreenFrame
			{
				Width = frameWidth,
				Height = Height,
				Pixels = pixels,
				Gray = gray
			};
		}
		bool detected = FrameStitcher.TryDetectFixedColumns(Compose(200), Compose(280), out int left, out int right);
		bool pass = !detected;
		return (pass, $"侧栏随页面一起滚动：检测={detected}（应为 False）\u3000左={left}\u3000右={right}");
	}

	private static (bool Pass, string Detail) GapAutoRecovery()
	{
		SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 25101);
		ImmediateScrollTarget target = new ImmediateScrollTarget(page, rowsPerWheelStep: 120);
		using RegionSelectorForm form = CreateHeadlessForm(target.Read, target.Post);
		form.SuppressOutputForTest = true;
		for (int index = 0; index < 2; index++)
		{
			form.QueueWheelForTest(PassMark);
		}
		Pump(form);
		int expectedRows = Height + 240;
		bool contentOk = !form.IncompleteForTest && ContentMatches(form, page, expectedRows, pageTop: 0);
		bool pass = !form.IncompleteForTest
			&& !form.GapDetectedForTest
			&& contentOk;
		return (pass, $"两次 120 行滚动（单帧跨度 240 > 内容区）：拼接 {form.RowsForTest}/{expectedRows} 行，段 {form.SegmentsForTest}，不完整={form.IncompleteForTest}，内容一致={contentOk}");
	}

	private static (bool Pass, string Detail) FastScrollSlowPaint()
	{
		SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 23101);
		DeferredScrollTarget target = new DeferredScrollTarget(page, rowsPerWheelStep: 64, paintRowsPerRead: 8);
		using RegionSelectorForm form = CreateHeadlessForm(target.Read, target.Post);
		form.SuppressOutputForTest = true;
		for (int index = 0; index < 3; index++)
		{
			form.QueueWheelForTest(PassMark);
		}
		Pump(form);
		int expectedRows = Height + 3 * 64;
		bool contentOk = ContentMatches(form, page, expectedRows, pageTop: 0);
		bool pass = form.RowsForTest == expectedRows
			&& form.CursorForTest == 3 * 64
			&& !form.IncompleteForTest
			&& !form.GapDetectedForTest
			&& contentOk;
		return (pass, $"每批 64 行、每帧只绘制 8 行：拼接 {form.RowsForTest}/{expectedRows} 行，光标 {form.CursorForTest}，内容一致={contentOk}");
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

	private static (bool Pass, string Detail) NativeFinishCase(bool unaligned, bool limit)
	{
		int width = limit ? 1000 : Width;
		int height = limit ? 600 : Height;
		var page = new SyntheticPage(width, PageHeight, seed: 18301);
		int reads = 0;
		ScreenFrame Read()
		{
			int sample = reads++;
			// 先滑动 24 行，再停留几帧。用户已点完成，随后才绘制最后一屏。
			int offset = limit ? Math.Min(sample, 6) * 80
				: sample == 0 ? 0 : sample < 8 ? 24 : unaligned ? 800 : 61;
			return page.Slice(offset, height);
		}

		string folder = Directory.CreateTempSubdirectory("longshot-native-finish-").FullName;
		var previous = SynchronizationContext.Current;
		try
		{
			using var form = CreateHeadlessForm(Read, (_, _) => true, width, height, 1000000, outputFolder: folder);
			var finished = new TaskCompletionSource<CaptureResult>(TaskCreationOptions.RunContinuationsAsynchronously);
			form.CaptureFinished += (_, result) => finished.TrySetResult(result);
			SynchronizationContext.SetSynchronizationContext(null);
			Task pump = form.PumpNativeWheelCaptureForTestAsync();
			if (!limit) form.FinishCapture();
			pump.GetAwaiter().GetResult();
			if (!finished.Task.Wait(TimeSpan.FromSeconds(5)))
				return (false, $"导出超时，已抓 {reads} 帧，累计 {form.RowsForTest} 行");
			var result = finished.Task.Result;
			if (!result.Saved || result.FilePath == null)
				return (false, $"未保存，状态 {result.Status}，{result.Message}");
			using Bitmap saved = new Bitmap(result.FilePath);
			int rows = limit ? 1000 : height + (unaligned ? 24 : 61);
			bool partial = unaligned || limit;
			bool pixelsOk = saved.Width == width && saved.Height == rows
				&& ReadBitmapPixels(saved).AsSpan().SequenceEqual(page.Slice(0, rows).Pixels);
			bool pass = pixelsOk && result.LimitReached == limit
				&& result.Status == (partial ? CaptureResultStatus.Partial : CaptureResultStatus.Completed)
				&& result.FilePath.EndsWith("_部分.png", StringComparison.Ordinal) == partial
				&& (!unaligned || result.Message?.Contains("最后一屏", StringComparison.Ordinal) == true);
			return (pass, $"状态 {result.Status}，实际 {saved.Height}/{rows} 行，逐像素一致={pixelsOk}");
		}
		finally
		{
			SynchronizationContext.SetSynchronizationContext(previous);
			Directory.Delete(folder, true);
		}
	}

	private static (bool Pass, string Detail) RowLimitSavesPartial()
	{
		const int width = 1000;
		const int height = 600;
		const int maxPixels = 1000000;
		SyntheticPage page = new SyntheticPage(width, 1600, seed: 14101);
		ImmediateScrollTarget target = new ImmediateScrollTarget(page, rowsPerWheelStep: 40, frameHeight: height);
		string folder = Path.Combine(Path.GetTempPath(), "longshot-limit-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(folder);
		try
		{
			using RegionSelectorForm form = CreateHeadlessForm(
				target.Read,
				target.Post,
				width,
				height,
				maxPixels,
				outputFolder: folder);
			TaskCompletionSource<CaptureResult> finished = new TaskCompletionSource<CaptureResult>(TaskCreationOptions.RunContinuationsAsynchronously);
			form.CaptureFinished += (_, captureResult) => finished.TrySetResult(captureResult);
			for (int index = 0; index < 20; index++)
			{
				form.QueueWheelForTest(PassMark);
			}
			Pump(form, endHeadless: false);
			finished.Task.Wait(TimeSpan.FromSeconds(15));
			CaptureResult? result = finished.Task.IsCompletedSuccessfully ? finished.Task.Result : null;
			string[] files = Directory.GetFiles(folder, "*.png");
			bool sizeOk = false;
			if (files.Length == 1)
			{
				using Bitmap bitmap = new Bitmap(files[0]);
				sizeOk = bitmap.Width == width && bitmap.Height == 1000;
			}
			bool pass = target.Posted == 11
				&& form.LimitReachedForTest
				&& form.RowsForTest == 1000
				&& result != null
				&& result.Status == CaptureResultStatus.Partial
				&& !result.IsSuccess
				&& result.FilePath?.EndsWith("_部分.png", StringComparison.Ordinal) == true
				&& result.Saved
				&& result.LimitReached
				&& result.Message != null
				&& result.Message.Contains("尺寸上限", StringComparison.Ordinal)
				&& files.Length == 1
				&& sizeOk;
			return (pass, $"投递 {target.Posted} 格，{form.RowsForTest} 行，结果={result?.Status.ToString() ?? "null"}，已保存={result?.Saved}，文件={files.Length}，尺寸正确={sizeOk}");
		}
		finally
		{
			try
			{
				Directory.Delete(folder, true);
			}
			catch
			{
			}
		}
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
		form.EndHeadlessCaptureForTest();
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

	private static (bool Pass, string Detail) FinishAfterUnresolvedMiss()
	{
		SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 18201);
		int pageTop = 0;
		using RegionSelectorForm form = CreateHeadlessForm(
			() => page.Slice(pageTop, Height),
			(_, _) => true);
		form.SuppressOutputForTest = true;
		for (int index = 0; index < 4; index++)
		{
			form.SimulateAlignmentMissForTest();
		}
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
		form.EndHeadlessCaptureForTest();
		int expectedRows = Height + pageTop;
		bool pass = form.RowsForTest == expectedRows
			&& form.CursorForTest == pageTop
			&& !form.IncompleteForTest
			&& !form.GapDetectedForTest;
		return (pass, $"结束前 4 次未确认后自动复核，补抓 {form.CursorForTest} 行，累计 {form.RowsForTest}/{expectedRows} 行，不完整={form.IncompleteForTest}");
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

	private static (bool Pass, string Detail) EndToEndSave()
	{
		string folder = Path.Combine(Path.GetTempPath(), "longshot-e2e-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(folder);
		try
		{
			SyntheticPage page = new SyntheticPage(Width, PageHeight, seed: 4801);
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
				(_, _) => true,
				outputFolder: folder);
			TaskCompletionSource<CaptureResult> finished = new TaskCompletionSource<CaptureResult>(TaskCreationOptions.RunContinuationsAsynchronously);
			form.CaptureFinished += (_, result) => finished.TrySetResult(result);
			SynchronizationContext? previous = SynchronizationContext.Current;
			SynchronizationContext.SetSynchronizationContext(null);
			try
			{
				for (int index = 0; index < 7; index++)
				{
					form.GrabOnceForTestAsync().GetAwaiter().GetResult();
				}
				form.FinishCapture();
				form.PumpWheelQueueForTestAsync().GetAwaiter().GetResult();
				finished.Task.Wait(TimeSpan.FromSeconds(15));
			}
			finally
			{
				SynchronizationContext.SetSynchronizationContext(previous);
			}
			string[] files = Directory.GetFiles(folder, "*.png");
			bool sizeOk = false;
			if (files.Length == 1)
			{
				using Bitmap bitmap = new Bitmap(files[0]);
				sizeOk = bitmap.Width == Width && bitmap.Height == Height + 7 * 24;
			}
			bool pass = files.Length == 1 && sizeOk;
			return (pass, $"导出 {files.Length} 个文件，尺寸正确={sizeOk}");
		}
		finally
		{
			try
			{
				Directory.Delete(folder, true);
			}
			catch
			{
			}
		}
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

	private static (bool Pass, string Detail) FixedSidebarScroll()
	{
		const int frameWidth = 300;
		const int sidebar = 80;
		SyntheticPage page = new SyntheticPage(frameWidth, PageHeight, seed: 21101);
		SyntheticPage sidebarPage = new SyntheticPage(sidebar, Height, seed: 21102);
		int offset = 0;
		int posted = 0;
		using RegionSelectorForm form = CreateHeadlessForm(
			() => ComposeSidebarFrame(page, sidebarPage, offset, frameWidth, Height, sidebar),
			(_, delta) =>
			{
				posted++;
				offset = Math.Clamp(offset + 24, 0, PageHeight - Height);
				return true;
			},
			width: frameWidth,
			height: Height);
		form.SuppressOutputForTest = true;
		for (int index = 0; index < 6; index++)
		{
			form.QueueWheelForTest(PassMark);
		}
		Pump(form);
		int expectedRows = Height + 6 * 24;
		bool widthOk = form.OutputWidthForTest == frameWidth;
		bool rowsOk = form.RowsForTest == expectedRows;
		bool messageOk = form.FixedColumnsMessageForTest != null;
		bool contentOk = widthOk && rowsOk;
		if (contentOk)
		{
			using Bitmap bitmap = form.BuildBitmapForTest();
			contentOk = bitmap.Width == frameWidth && bitmap.Height == expectedRows;
			// 首帧保留完整一屏（含固定侧栏）。
			for (int y = 0; y < Height && contentOk; y++)
			{
				for (int x = 0; x < frameWidth; x += 7)
				{
					int expected = x < sidebar ? sidebarPage.Pixel(y, x) : page.Pixel(y, x);
					if (bitmap.GetPixel(x, y).ToArgb() != expected)
					{
						contentOk = false;
						break;
					}
				}
			}
			// 后续行：固定侧栏区域留白，滚动内容正常拼接。
			for (int y = Height; y < expectedRows && contentOk; y++)
			{
				for (int x = 0; x < sidebar; x += 7)
				{
					if (bitmap.GetPixel(x, y).ToArgb() != unchecked((int)0xFFFFFFFF))
					{
						contentOk = false;
						break;
					}
				}
				if (!contentOk)
				{
					break;
				}
				for (int x = sidebar; x < frameWidth; x += 7)
				{
					if (bitmap.GetPixel(x, y).ToArgb() != page.Pixel(y, x))
					{
						contentOk = false;
						break;
					}
				}
			}
		}
		bool pass = posted >= 6
			&& widthOk
			&& rowsOk
			&& messageOk
			&& contentOk
			&& !form.IncompleteForTest
			&& !form.GapDetectedForTest;
		return (pass, $"侧栏 {sidebar}px：输出宽 {form.OutputWidthForTest}（应 {frameWidth}），行数 {form.RowsForTest}/{expectedRows}，首帧含侧栏、后续留白={contentOk}");
	}

	// 固定部件 × 滚动方向矩阵：每个方向、每种固定边组合都必须得到同一份正确长图。
	private static (bool Pass, string Detail) FixedEdgesMatrix()
	{
		(string Name, int Top, int Bottom, int Left, int Right)[] layouts =
		{
			("固定上", 40, 0, 0, 0),
			("固定下", 0, 60, 0, 0),
			("固定左", 0, 0, 80, 0),
			("固定右", 0, 0, 0, 80),
			("固定上+左", 40, 0, 80, 0),
			("固定上+右", 40, 0, 0, 80),
			("固定下+左", 0, 60, 80, 0),
			("固定下+右", 0, 60, 0, 80),
			("固定上+下", 40, 60, 0, 0),
			("固定左+右", 0, 0, 80, 80),
			("固定四边", 40, 60, 80, 80)
		};
		(string Name, int[] Steps)[] paths =
		{
			("仅向下", new[] { 120, 120, 120 }),
			("仅向上", new[] { -120, -120, -120 }),
			("先下后上", new[] { 120, 120, -120, -120 }),
			("先上后下", new[] { -120, -120, 120, 120 })
		};
		List<string> failures = new List<string>();
		int total = 0;
		foreach ((string Name, int Top, int Bottom, int Left, int Right) layout in layouts)
		{
			foreach ((string Name, int[] Steps) path in paths)
			{
				total++;
				string? failure = RunFixedEdgesCase(layout, path.Steps);
				if (failure != null)
				{
					failures.Add($"{layout.Name}/{path.Name}：{failure}");
				}
			}
		}
		bool pass = failures.Count == 0;
		string detail = pass
			? $"{total} 个组合全部通过（固定件各出现一次、内容逐行连续、无漏抓）"
			: $"{total - failures.Count}/{total} 通过：{string.Join("；", failures)}";
		return (pass, detail);
	}

	private static string? RunFixedEdgesCase(
		(string Name, int Top, int Bottom, int Left, int Right) layout,
		int[] steps)
	{
		int top = layout.Top;
		int bottom = layout.Bottom;
		int left = layout.Left;
		int right = layout.Right;
		int contentHeight = EdgeFrameHeight - top - bottom;
		SyntheticPage page = new SyntheticPage(EdgeFrameWidth, PageHeight, seed: 41000 + top * 7 + bottom * 13 + left * 17 + right * 19);
		SyntheticPage topChrome = new SyntheticPage(EdgeFrameWidth, Math.Max(1, top), seed: 51000 + top);
		SyntheticPage bottomChrome = new SyntheticPage(EdgeFrameWidth, Math.Max(1, bottom), seed: 52000 + bottom);
		SyntheticPage leftChrome = new SyntheticPage(Math.Max(1, left), EdgeFrameHeight, seed: 53000 + left);
		SyntheticPage rightChrome = new SyntheticPage(Math.Max(1, right), EdgeFrameHeight, seed: 54000 + right);
		int offset = EdgeStartOffset;
		int stepIndex = 0;
		List<int> seen = new List<int>();
		using RegionSelectorForm form = CreateHeadlessForm(
			() =>
			{
				seen.Add(offset);
				return ComposeEdgeFrame(top, bottom, left, right, page, topChrome, bottomChrome, leftChrome, rightChrome, offset);
			},
			(_, _) =>
			{
				if (stepIndex < steps.Length)
				{
					offset = Math.Clamp(offset + steps[stepIndex], 0, PageHeight - EdgeFrameHeight);
					stepIndex++;
				}
				return true;
			},
			width: EdgeFrameWidth,
			height: EdgeFrameHeight,
			maxPixels: 60000000);
		form.SuppressOutputForTest = true;
		for (int index = 0; index < steps.Length; index++)
		{
			form.QueueWheelForTest(PassMark);
		}
		Pump(form);
		if (!form.HasContentForTest)
		{
			return "没有生成任何内容";
		}
		if (form.IncompleteForTest || form.GapDetectedForTest)
		{
			return $"拼接中断（不完整={form.IncompleteForTest}，漏抓={form.GapDetectedForTest}，已抓 {form.RowsForTest} 行）";
		}
		using Bitmap bitmap = form.BuildBitmapForTest();
		int minOffset = seen[0];
		int maxOffset = seen[0];
		foreach (int value in seen)
		{
			minOffset = Math.Min(minOffset, value);
			maxOffset = Math.Max(maxOffset, value);
		}
		int contentRows = maxOffset - minOffset + contentHeight;
		int expectedWidth = EdgeFrameWidth;
		int expectedHeight = top + contentRows + bottom;
		if (bitmap.Width != expectedWidth)
		{
			return $"宽 {bitmap.Width}，应 {expectedWidth}";
		}
		if (bitmap.Height != expectedHeight)
		{
			return $"高 {bitmap.Height}，应 {expectedHeight}（内容 {contentRows} 行 + 顶 {top} + 底 {bottom}）";
		}
		int[] pixels = ReadBitmapPixels(bitmap);
		int bitmapWidth = bitmap.Width;
		for (int y = 0; y < top; y++)
		{
			for (int x = 0; x < bitmapWidth; x++)
			{
				if (pixels[y * bitmapWidth + x] != topChrome.Pixel(y, x))
				{
					return $"顶栏第 {y} 行第 {x} 列不匹配：实际 {pixels[y * bitmapWidth + x]:X8} 期望 {topChrome.Pixel(y, x):X8}；列={form.FixedColumnsMessageForTest ?? "未识别"}；尺寸={bitmapWidth}×{bitmap.Height}";
				}
			}
		}
		int bottomStart = bitmap.Height - bottom;
		for (int y = 0; y < bottom; y++)
		{
			for (int x = 0; x < bitmapWidth; x++)
			{
				if (pixels[(bottomStart + y) * bitmapWidth + x] != bottomChrome.Pixel(y, x))
				{
					return $"底栏第 {y} 行第 {x} 列不匹配：实际 {pixels[(bottomStart + y) * bitmapWidth + x]:X8} 期望 {bottomChrome.Pixel(y, x):X8}";
				}
			}
		}
		if (top > 0)
		{
			int count = CountMatchingRows(pixels, bitmapWidth, bitmap.Height, topChrome, 0);
			if (count != 1)
			{
				return $"顶栏首行在长图中出现 {count} 次，应恰好 1 次";
			}
		}
		if (bottom > 0)
		{
			int count = CountMatchingRows(pixels, bitmapWidth, bitmap.Height, bottomChrome, 0);
			if (count != 1)
			{
				return $"底栏首行在长图中出现 {count} 次，应恰好 1 次";
			}
		}
		int firstOffset = seen[0];
		for (int row = 0; row < contentRows; row++)
		{
			int pageY = minOffset + row;
			int y = top + row;
			bool inFirstScreen = pageY >= firstOffset && pageY < firstOffset + contentHeight;
			int frameY = top + (pageY - firstOffset);
			for (int x = 0; x < bitmapWidth; x++)
			{
				int expected;
				if (left > 0 && x < left)
				{
					expected = inFirstScreen ? leftChrome.Pixel(frameY, x) : unchecked((int)0xFFFFFFFF);
				}
				else if (right > 0 && x >= bitmapWidth - right)
				{
					int column = x - (bitmapWidth - right);
					expected = inFirstScreen ? rightChrome.Pixel(frameY, column) : unchecked((int)0xFFFFFFFF);
				}
				else
				{
					expected = page.Pixel(pageY, x);
				}
				if (pixels[y * bitmapWidth + x] != expected)
				{
					return $"内容第 {row} 行（页面行 {pageY}）第 {x} 列不匹配：实际 {pixels[y * bitmapWidth + x]:X8} 期望 {expected:X8}；固定列={form.FixedColumnsMessageForTest ?? "未识别"}";
				}
			}
		}
		return null;
	}

	private static ScreenFrame ComposeEdgeFrame(
		int top,
		int bottom,
		int left,
		int right,
		SyntheticPage page,
		SyntheticPage topChrome,
		SyntheticPage bottomChrome,
		SyntheticPage leftChrome,
		SyntheticPage rightChrome,
		int offset)
	{
		int[] pixels = new int[EdgeFrameWidth * EdgeFrameHeight];
		byte[] gray = new byte[EdgeFrameWidth * EdgeFrameHeight];
		int contentBottom = EdgeFrameHeight - bottom;
		int contentRight = EdgeFrameWidth - right;
		for (int y = 0; y < EdgeFrameHeight; y++)
		{
			for (int x = 0; x < EdgeFrameWidth; x++)
			{
				int index = y * EdgeFrameWidth + x;
				int pixel;
				byte value;
				if (top > 0 && y < top)
				{
					pixel = topChrome.Pixel(y, x);
					value = topChrome.Gray(y, x);
				}
				else if (bottom > 0 && y >= contentBottom)
				{
					int chromeY = y - contentBottom;
					pixel = bottomChrome.Pixel(chromeY, x);
					value = bottomChrome.Gray(chromeY, x);
				}
				else if (left > 0 && x < left)
				{
					pixel = leftChrome.Pixel(y, x);
					value = leftChrome.Gray(y, x);
				}
				else if (right > 0 && x >= contentRight)
				{
					pixel = rightChrome.Pixel(y, x - contentRight);
					value = rightChrome.Gray(y, x - contentRight);
				}
				else
				{
					int sourceY = Math.Clamp(offset + y - top, 0, PageHeight - 1);
					pixel = page.Pixel(sourceY, x);
					value = page.Gray(sourceY, x);
				}
				pixels[index] = pixel;
				gray[index] = value;
			}
		}
		return new ScreenFrame
		{
			Width = EdgeFrameWidth,
			Height = EdgeFrameHeight,
			Pixels = pixels,
			Gray = gray
		};
	}

	private static int[] ReadBitmapPixels(Bitmap bitmap)
	{
		int[] result = new int[bitmap.Width * bitmap.Height];
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			for (int y = 0; y < bitmap.Height; y++)
			{
				Marshal.Copy(data.Scan0 + y * data.Stride, result, y * bitmap.Width, bitmap.Width);
			}
		}
		finally
		{
			bitmap.UnlockBits(data);
		}
		return result;
	}

	private static int CountMatchingRows(int[] pixels, int width, int height, SyntheticPage chrome, int chromeRow)
	{
		int count = 0;
		for (int y = 0; y < height; y++)
		{
			bool matches = true;
			for (int x = 0; x < width; x++)
			{
				if (pixels[y * width + x] != chrome.Pixel(chromeRow, x))
				{
					matches = false;
					break;
				}
			}
			if (matches)
			{
				count++;
			}
		}
		return count;
	}

	// 复杂界面：四边都有固定部件，左栏含少量动画，内容区底部有持续变化的动态带，
	// 滚动路径先下后上。这最接近真实网页/桌面应用的长截图场景。
	// 复现真实场景：窗口顶栏 + 左侧栏 + 底部输入框都有固定部件，
	// 用户刚开始滚动很小（画面几乎没动），固定列检测应该晚到也能认出来。
	// 复现用户真实窗口：顶栏 69、底部输入框 240、左侧栏 110。
	// 首帧顶栏有动画（状态文字变化），对齐给不出固定行；后续帧才给出，
	// 验证「固定行晚到」会用已拼帧重建，而不是把顶栏当内容重复拼接。
	private static (bool Pass, string Detail) LateFixedRows()
	{
		string? failure = RunLateFixedRowsCase();
		return (failure == null, failure ?? "首帧固定行 0/0、后续 69/240：重建后顶底各一次、侧栏只首帧一屏、内容连续");
	}

	private static string? RunLateFixedRowsCase()
	{
		const int frameWidth = 446;
		const int frameHeight = 578;
		const int topBar = 69;
		const int bottomBar = 240;
		const int leftBar = 110;
		const int contentHeight = frameHeight - topBar - bottomBar;
		SyntheticPage page = new SyntheticPage(frameWidth, PageHeight, seed: 36101);
		SyntheticPage topChrome = new SyntheticPage(frameWidth, topBar, seed: 36102);
		SyntheticPage bottomChrome = new SyntheticPage(frameWidth, bottomBar, seed: 36103);
		SyntheticPage leftChrome = new SyntheticPage(leftBar, frameHeight, seed: 36104);
		int[] steps = { 40, 40, 40 };
		int offset = 600;
		int stepIndex = 0;
		int frameIndex = 0;
		List<int> seen = new List<int>();
		ScreenFrame Compose()
		{
			seen.Add(offset);
			int[] pixels = new int[frameWidth * frameHeight];
			byte[] gray = new byte[frameWidth * frameHeight];
			int contentBottom = frameHeight - bottomBar;
			for (int y = 0; y < frameHeight; y++)
			{
				int sourceY = Math.Clamp(offset + y - topBar, 0, PageHeight - 1);
				for (int x = 0; x < frameWidth; x++)
				{
					int index = y * frameWidth + x;
					int pixel;
					byte value;
					if (y < topBar)
					{
						pixel = topChrome.Pixel(y, x);
						value = topChrome.Gray(y, x);
					}
					else if (y >= contentBottom)
					{
						int chromeY = y - contentBottom;
						pixel = bottomChrome.Pixel(chromeY, x);
						value = bottomChrome.Gray(chromeY, x);
					}
					else if (x < leftBar)
					{
						pixel = leftChrome.Pixel(y, x);
						value = leftChrome.Gray(y, x);
					}
					else
					{
						pixel = page.Pixel(sourceY, x);
						value = page.Gray(sourceY, x);
					}
					pixels[index] = pixel;
					gray[index] = value;
				}
			}
			frameIndex++;
			return new ScreenFrame
			{
				Width = frameWidth,
				Height = frameHeight,
				Pixels = pixels,
				Gray = gray
			};
		}
		using RegionSelectorForm form = CreateHeadlessForm(
			Compose,
			(_, _) =>
			{
				if (stepIndex < steps.Length)
				{
					offset = Math.Clamp(offset + steps[stepIndex], 0, PageHeight - frameHeight);
					stepIndex++;
				}
				return true;
			},
			width: frameWidth,
			height: frameHeight,
			maxPixels: 60000000,
			fixedLeft: leftBar,
			fixedTop: topBar,
			fixedBottom: bottomBar);
		form.SuppressOutputForTest = true;
		for (int index = 0; index < steps.Length; index++)
		{
			form.QueueWheelForTest(PassMark);
		}
		Pump(form);
		if (!form.HasContentForTest)
		{
			return "没有生成任何内容";
		}
		if (form.IncompleteForTest || form.GapDetectedForTest)
		{
			return $"拼接中断（不完整={form.IncompleteForTest}，漏抓={form.GapDetectedForTest}，已抓 {form.RowsForTest} 行）";
		}
		using Bitmap bitmap = form.BuildBitmapForTest();
		int[] pixels = ReadBitmapPixels(bitmap);
		int bitmapWidth = bitmap.Width;
		int contentRows = bitmap.Height - topBar - bottomBar;
		if (contentRows <= 0)
		{
			return $"内容行不足：{bitmap.Height}";
		}
		for (int y = 0; y < topBar; y++)
		{

			for (int x = 0; x < bitmapWidth; x++)
			{
				if (pixels[y * bitmapWidth + x] != topChrome.Pixel(y, x))
				{
					return $"顶栏第 {y} 行第 {x} 列不匹配：实际 {pixels[y * bitmapWidth + x]:X8} 期望 {topChrome.Pixel(y, x):X8}";
				}
			}
		}
		int bottomStart = bitmap.Height - bottomBar;
		for (int y = 0; y < bottomBar; y++)
		{
			for (int x = 0; x < bitmapWidth; x++)
			{
				if (pixels[(bottomStart + y) * bitmapWidth + x] != bottomChrome.Pixel(y, x))
				{
					return $"底栏第 {y} 行第 {x} 列不匹配";
				}
			}
		}
		int startPage = -1;
		for (int candidate = 0; candidate + contentRows <= PageHeight; candidate++)
		{
			bool match = true;
			for (int column = leftBar; column < bitmapWidth; column++)
			{
				if (pixels[topBar * bitmapWidth + column] != page.Pixel(candidate, column))
				{
					match = false;
					break;
				}
			}
			if (match)
			{
				startPage = candidate;
				break;
			}
		}
		if (startPage < 0)
		{
			return "长图首行内容在页面中找不到对应位置";
		}
		int firstOffset = seen[0];
		for (int row = 0; row < contentRows; row++)
		{
			int pageY = startPage + row;
			int y = topBar + row;
			bool inFirstScreen = pageY >= firstOffset && pageY < firstOffset + contentHeight;
			int frameY = topBar + (pageY - firstOffset);
			for (int x = 0; x < bitmapWidth; x++)
			{
				int expected;
				if (x < leftBar)
				{
					expected = inFirstScreen ? leftChrome.Pixel(frameY, x) : unchecked((int)0xFFFFFFFF);
				}
				else
				{
					expected = page.Pixel(pageY, x);
				}
				if (pixels[y * bitmapWidth + x] != expected)
				{
					return $"内容第 {row} 行（页面行 {pageY}）第 {x} 列不匹配：实际 {pixels[y * bitmapWidth + x]:X8} 期望 {expected:X8}";
				}
			}
		}
		return null;
	}

	private static (bool Pass, string Detail) LateFixedColumns()
	{
		string? failure = RunLateFixedColumnsCase();
		return (failure == null, failure ?? "小幅起步滚动后仍能识别左侧固定列：侧栏只在首帧一屏、顶底各一次、内容连续");
	}

	private static string? RunLateFixedColumnsCase()
	{
		const int frameWidth = 446;
		const int frameHeight = 578;
		const int topBar = 60;
		const int bottomBar = 220;
		const int leftBar = 110;
		const int contentHeight = frameHeight - topBar - bottomBar;
		SyntheticPage page = new SyntheticPage(frameWidth, PageHeight, seed: 35101);
		SyntheticPage topChrome = new SyntheticPage(frameWidth, topBar, seed: 35102);
		SyntheticPage bottomChrome = new SyntheticPage(frameWidth, bottomBar, seed: 35103);
		SyntheticPage leftChrome = new SyntheticPage(leftBar, frameHeight, seed: 35104);
		int[] steps = { 20, 80, 80 };
		int offset = 600;
		int stepIndex = 0;
		List<int> seen = new List<int>();
		ScreenFrame Compose()
		{
			seen.Add(offset);
			int[] pixels = new int[frameWidth * frameHeight];
			byte[] gray = new byte[frameWidth * frameHeight];
			int contentBottom = frameHeight - bottomBar;
			for (int y = 0; y < frameHeight; y++)
			{
				int sourceY = Math.Clamp(offset + y - topBar, 0, PageHeight - 1);
				for (int x = 0; x < frameWidth; x++)
				{
					int index = y * frameWidth + x;
					int pixel;
					byte value;
					if (y < topBar)
					{
						pixel = topChrome.Pixel(y, x);
						value = topChrome.Gray(y, x);
					}
					else if (y >= contentBottom)
					{
						int chromeY = y - contentBottom;
						pixel = bottomChrome.Pixel(chromeY, x);
						value = bottomChrome.Gray(chromeY, x);
					}
					else if (x < leftBar)
					{
						pixel = leftChrome.Pixel(y, x);
						value = leftChrome.Gray(y, x);
					}
					else
					{
						pixel = page.Pixel(sourceY, x);
						value = page.Gray(sourceY, x);
					}
					pixels[index] = pixel;
					gray[index] = value;
				}
			}
			return new ScreenFrame
			{
				Width = frameWidth,
				Height = frameHeight,
				Pixels = pixels,
				Gray = gray
			};
		}
		using RegionSelectorForm form = CreateHeadlessForm(
			Compose,
			(_, _) =>
			{
				if (stepIndex < steps.Length)
				{
					offset = Math.Clamp(offset + steps[stepIndex], 0, PageHeight - frameHeight);
					stepIndex++;
				}
				return true;
			},
			width: frameWidth,
			height: frameHeight,
			maxPixels: 60000000);
		form.SuppressOutputForTest = true;
		for (int index = 0; index < steps.Length; index++)
		{
			form.QueueWheelForTest(PassMark);
		}
		Pump(form);
		if (!form.HasContentForTest)
		{
			return "没有生成任何内容";
		}
		if (form.IncompleteForTest || form.GapDetectedForTest)
		{
			return $"拼接中断（不完整={form.IncompleteForTest}，漏抓={form.GapDetectedForTest}，已抓 {form.RowsForTest} 行）";
		}
		if (form.FixedColumnsMessageForTest == null)
		{
			return $"固定列未识别（输出宽 {form.OutputWidthForTest}，行数 {form.RowsForTest}）";
		}
		if (form.OutputWidthForTest != frameWidth)
		{
			return $"输出宽 {form.OutputWidthForTest}，应 {frameWidth}";
		}
		using Bitmap bitmap = form.BuildBitmapForTest();
		int[] pixels = ReadBitmapPixels(bitmap);
		int bitmapWidth = bitmap.Width;
		int contentRows = bitmap.Height - topBar - bottomBar;
		if (contentRows <= 0)
		{
			return $"内容行不足：{bitmap.Height}";
		}
		for (int y = 0; y < topBar; y++)
		{
			for (int x = 0; x < bitmapWidth; x++)
			{
				if (pixels[y * bitmapWidth + x] != topChrome.Pixel(y, x))
				{
					return $"顶栏第 {y} 行第 {x} 列不匹配";
				}
			}
		}
		int bottomStart = bitmap.Height - bottomBar;
		for (int y = 0; y < bottomBar; y++)
		{
			for (int x = 0; x < bitmapWidth; x++)
			{
				if (pixels[(bottomStart + y) * bitmapWidth + x] != bottomChrome.Pixel(y, x))
				{
					return $"底栏第 {y} 行第 {x} 列不匹配";
				}
			}
		}
		if (CountMatchingRows(pixels, bitmapWidth, bitmap.Height, topChrome, 0) != 1)
		{
			return "顶栏首行出现次数不为 1";
		}
		if (CountMatchingRows(pixels, bitmapWidth, bitmap.Height, bottomChrome, 0) != 1)
		{
			return "底栏首行出现次数不为 1";
		}
		int startPage = -1;
		for (int candidate = 0; candidate + contentRows <= PageHeight; candidate++)
		{
			bool match = true;
			for (int column = leftBar; column < bitmapWidth; column++)
			{
				if (pixels[topBar * bitmapWidth + column] != page.Pixel(candidate, column))
				{
					match = false;
					break;
				}
			}
			if (match)
			{
				startPage = candidate;
				break;
			}
		}
		if (startPage < 0)
		{
			return "长图首行内容在页面中找不到对应位置";
		}
		int firstOffset = seen[0];
		for (int row = 0; row < contentRows; row++)
		{
			int pageY = startPage + row;
			int y = topBar + row;
			bool inFirstScreen = pageY >= firstOffset && pageY < firstOffset + contentHeight;
			int frameY = topBar + (pageY - firstOffset);
			for (int x = 0; x < bitmapWidth; x++)
			{
				int expected;
				if (x < leftBar)
				{
					expected = inFirstScreen ? leftChrome.Pixel(frameY, x) : unchecked((int)0xFFFFFFFF);
				}
				else
				{
					expected = page.Pixel(pageY, x);
				}
				if (pixels[y * bitmapWidth + x] != expected)
				{
					return $"内容第 {row} 行（页面行 {pageY}）第 {x} 列不匹配：实际 {pixels[y * bitmapWidth + x]:X8} 期望 {expected:X8}";
				}
			}
		}
		return null;
	}

	private static (bool Pass, string Detail) ComplexFixedChrome()
	{
		string? failure = RunComplexFixedChromeCase();
		return (failure == null, failure ?? "四边固定、左栏动画、底部动态带、先下后上：顶底各一次、左右列仅首帧一次、内容连续");
	}

	private static string? RunComplexFixedChromeCase()
	{
		const int frameWidth = 400;
		const int frameHeight = 600;
		const int topBar = 40;
		const int bottomBar = 50;
		const int leftBar = 120;
		const int rightBar = 60;
		const int contentHeight = frameHeight - topBar - bottomBar;
		const int dynamicHeight = 30;
		SyntheticPage page = new SyntheticPage(frameWidth, PageHeight, seed: 33101);
		SyntheticPage topChrome = new SyntheticPage(frameWidth, topBar, seed: 33102);
		SyntheticPage bottomChrome = new SyntheticPage(frameWidth, bottomBar, seed: 33103);
		SyntheticPage leftChrome = new SyntheticPage(leftBar, frameHeight, seed: 33104);
		SyntheticPage rightChrome = new SyntheticPage(rightBar, frameHeight, seed: 33105);
		int[] steps = { 240, 240, -300, -300 };
		int offset = 600;
		int stepIndex = 0;
		int frameIndex = 0;
		List<int> seen = new List<int>();
		ScreenFrame Compose()
		{
			seen.Add(offset);
			int[] pixels = new int[frameWidth * frameHeight];
			byte[] gray = new byte[frameWidth * frameHeight];
			int contentBottom = frameHeight - bottomBar;
			int contentRight = frameWidth - rightBar;
			for (int y = 0; y < frameHeight; y++)
			{
				int sourceY = Math.Clamp(offset + y - topBar, 0, PageHeight - 1);
				for (int x = 0; x < frameWidth; x++)
				{
					int index = y * frameWidth + x;
					int pixel;
					byte value;
					if (y < topBar)
					{
						pixel = topChrome.Pixel(y, x);
						value = topChrome.Gray(y, x);
					}
					else if (y >= contentBottom)
					{
						int chromeY = y - contentBottom;
						pixel = bottomChrome.Pixel(chromeY, x);
						value = bottomChrome.Gray(chromeY, x);
					}
					else if (x < leftBar)
					{
						byte leftValue = leftChrome.Gray(y, x);
						pixel = leftChrome.Pixel(y, x);
						value = leftValue;
						// 左栏每帧只有约 3% 像素在动（光标/悬停），模拟真实侧栏。
						if (frameIndex > 0 && y >= 200 && y < 240 && x >= 20 && x < 100)
						{
							byte inverted = (byte)(255 - leftValue);
							pixel = -16777216 | (inverted << 16) | (inverted << 8) | inverted;
							value = inverted;
						}
					}
					else if (x >= contentRight)
					{
						int chromeX = x - contentRight;
						pixel = rightChrome.Pixel(y, chromeX);
						value = rightChrome.Gray(y, chromeX);
					}
					else
					{
						pixel = page.Pixel(sourceY, x);
						value = page.Gray(sourceY, x);
					}
					// 内容区底部动态带：每帧随机变化，模拟输入框光标、加载动画。
					if (y >= contentBottom - dynamicHeight && y < contentBottom && x >= leftBar && x < contentRight)
					{
						uint state = (uint)(frameIndex * 7919 + y * 131 + x);
						state = state * 1664525u + 1013904223u;
						byte noise = (byte)(state >> 24);
						pixel = -16777216 | (noise << 16) | (noise << 8) | noise;
						value = noise;
					}
					pixels[index] = pixel;
					gray[index] = value;
				}
			}
			frameIndex++;
			return new ScreenFrame
			{
				Width = frameWidth,
				Height = frameHeight,
				Pixels = pixels,
				Gray = gray
			};
		}
		using RegionSelectorForm form = CreateHeadlessForm(
			Compose,
			(_, _) =>
			{
				if (stepIndex < steps.Length)
				{
					offset = Math.Clamp(offset + steps[stepIndex], 0, PageHeight - frameHeight);
					stepIndex++;
				}
				return true;
			},
			width: frameWidth,
			height: frameHeight,
			maxPixels: 60000000);
		form.SuppressOutputForTest = true;
		for (int index = 0; index < steps.Length; index++)
		{
			form.QueueWheelForTest(PassMark);
		}
		Pump(form);
		if (!form.HasContentForTest)
		{
			return "没有生成任何内容";
		}
		if (form.IncompleteForTest || form.GapDetectedForTest)
		{
			return $"拼接中断（不完整={form.IncompleteForTest}，漏抓={form.GapDetectedForTest}，已抓 {form.RowsForTest} 行）";
		}
		using Bitmap bitmap = form.BuildBitmapForTest();
		if (bitmap.Width != frameWidth)
		{
			return $"宽 {bitmap.Width}，应 {frameWidth}";
		}
		if (bitmap.Height <= topBar + bottomBar + contentHeight / 2)
		{
			return $"高 {bitmap.Height} 过小，至少应包含一屏内容（{topBar + bottomBar + contentHeight}）";
		}
		int contentRows = bitmap.Height - topBar - bottomBar;
		int[] pixels = ReadBitmapPixels(bitmap);
		int bitmapWidth = bitmap.Width;
		for (int y = 0; y < topBar; y++)
		{
			for (int x = 0; x < bitmapWidth; x++)
			{
				if (pixels[y * bitmapWidth + x] != topChrome.Pixel(y, x))
				{
					return $"顶栏第 {y} 行第 {x} 列不匹配：实际 {pixels[y * bitmapWidth + x]:X8} 期望 {topChrome.Pixel(y, x):X8}；行0列0={pixels[0]:X8}；seen={string.Join(",", seen)}；行数={form.RowsForTest} 段={form.SegmentsForTest}；列={form.FixedColumnsMessageForTest ?? "未识别"}";
				}
			}
		}
		int bottomStart = bitmap.Height - bottomBar;
		for (int y = 0; y < bottomBar; y++)
		{
			for (int x = 0; x < bitmapWidth; x++)
			{
				if (pixels[(bottomStart + y) * bitmapWidth + x] != bottomChrome.Pixel(y, x))
				{
					return $"底栏第 {y} 行第 {x} 列不匹配";
				}
			}
		}
		if (CountMatchingRows(pixels, bitmapWidth, bitmap.Height, topChrome, 0) != 1)
		{
			return "顶栏首行出现次数不为 1";
		}
		if (CountMatchingRows(pixels, bitmapWidth, bitmap.Height, bottomChrome, 0) != 1)
		{
			return "底栏首行出现次数不为 1";
		}
		// 抓帧时序会让实际参与拼接的帧少于 seen 记录，因此从长图首行反推页面起始行，
		// 而不是假设覆盖了所有抓到的 offset。
		int startPage = -1;
		for (int candidate = 0; candidate + contentRows <= PageHeight; candidate++)
		{
			bool match = true;
			for (int column = leftBar; column < bitmapWidth - rightBar; column++)
			{
				if (pixels[topBar * bitmapWidth + column] != page.Pixel(candidate, column))
				{
					match = false;
					break;
				}
			}
			if (match)
			{
				startPage = candidate;
				break;
			}
		}
		if (startPage < 0)
		{
			return "长图首行内容在页面中找不到对应位置";
		}
		int firstOffset = seen[0];
		HashSet<int> dynamicRows = new HashSet<int>();
		foreach (int value in seen)
		{
			for (int row = value + contentHeight - dynamicHeight; row < value + contentHeight; row++)
			{
				dynamicRows.Add(row);
			}
		}
		for (int row = 0; row < contentRows; row++)
		{
			int pageY = startPage + row;
			if (dynamicRows.Contains(pageY))
			{
				continue;
			}
			int y = topBar + row;
			bool inFirstScreen = pageY >= firstOffset && pageY < firstOffset + contentHeight;
			int frameY = topBar + (pageY - firstOffset);
			for (int x = 0; x < bitmapWidth; x++)
			{
				int expected;
				if (x < leftBar)
				{
					expected = inFirstScreen ? leftChrome.Pixel(frameY, x) : unchecked((int)0xFFFFFFFF);
				}
				else if (x >= bitmapWidth - rightBar)
				{
					int column = x - (bitmapWidth - rightBar);
					expected = inFirstScreen ? rightChrome.Pixel(frameY, column) : unchecked((int)0xFFFFFFFF);
				}
				else
				{
					expected = page.Pixel(pageY, x);
				}
				if (pixels[y * bitmapWidth + x] != expected)
				{
					return $"内容第 {row} 行（页面行 {pageY}）第 {x} 列不匹配";
				}
			}
		}
		return null;
	}

	// 固定顶栏/底栏里有会变化的元素（时间、状态文字、通知点），仍应被识别为固定栏。
	private static (bool Pass, string Detail) AnimatedFixedBars()
	{
		string? failure = RunAnimatedFixedBarsCase();
		return (failure == null, failure ?? "顶底栏含动画行、四边固定、双向滚动：顶底各一次、左右列仅首帧一次、内容连续");
	}

	private static string? RunAnimatedFixedBarsCase()
	{
		const int frameWidth = 400;
		const int frameHeight = 600;
		const int topBar = 40;
		const int bottomBar = 40;
		const int leftBar = 100;
		const int rightBar = 60;
		const int contentHeight = frameHeight - topBar - bottomBar;
		SyntheticPage page = new SyntheticPage(frameWidth, PageHeight, seed: 34101);
		SyntheticPage topChrome = new SyntheticPage(frameWidth, topBar, seed: 34102);
		SyntheticPage bottomChrome = new SyntheticPage(frameWidth, bottomBar, seed: 34103);
		SyntheticPage leftChrome = new SyntheticPage(leftBar, frameHeight, seed: 34104);
		SyntheticPage rightChrome = new SyntheticPage(rightBar, frameHeight, seed: 34105);
		int[] steps = { 120, 120 };
		int offset = 600;
		int stepIndex = 0;
		int frameIndex = 0;
		List<int> seen = new List<int>();
		ScreenFrame Compose()
		{
			seen.Add(offset);
			int[] pixels = new int[frameWidth * frameHeight];
			byte[] gray = new byte[frameWidth * frameHeight];
			int contentBottom = frameHeight - bottomBar;
			int contentRight = frameWidth - rightBar;
			for (int y = 0; y < frameHeight; y++)
			{
				int sourceY = Math.Clamp(offset + y - topBar, 0, PageHeight - 1);
				for (int x = 0; x < frameWidth; x++)
				{
					int index = y * frameWidth + x;
					int pixel;
					byte value;
					if (y < topBar)
					{
						pixel = topChrome.Pixel(y, x);
						value = topChrome.Gray(y, x);
						// 顶栏中部 5 行 × 40 列的状态动画。
						if (frameIndex > 0 && y >= 15 && y < 20 && x >= 100 && x < 140)
						{
							byte inverted = (byte)(255 - value);
							pixel = -16777216 | (inverted << 16) | (inverted << 8) | inverted;
							value = inverted;
						}
					}
					else if (y >= contentBottom)
					{
						int chromeY = y - contentBottom;
						pixel = bottomChrome.Pixel(chromeY, x);
						value = bottomChrome.Gray(chromeY, x);
						if (frameIndex > 0 && chromeY >= 15 && chromeY < 20 && x >= 100 && x < 140)
						{
							byte inverted = (byte)(255 - value);
							pixel = -16777216 | (inverted << 16) | (inverted << 8) | inverted;
							value = inverted;
						}
					}
					else if (x < leftBar)
					{
						pixel = leftChrome.Pixel(y, x);
						value = leftChrome.Gray(y, x);
					}
					else if (x >= contentRight)
					{
						int chromeX = x - contentRight;
						pixel = rightChrome.Pixel(y, chromeX);
						value = rightChrome.Gray(y, chromeX);
					}
					else
					{
						pixel = page.Pixel(sourceY, x);
						value = page.Gray(sourceY, x);
					}
					pixels[index] = pixel;
					gray[index] = value;
				}
			}
			frameIndex++;
			return new ScreenFrame
			{
				Width = frameWidth,
				Height = frameHeight,
				Pixels = pixels,
				Gray = gray
			};
		}
		using RegionSelectorForm form = CreateHeadlessForm(
			Compose,
			(_, _) =>
			{
				if (stepIndex < steps.Length)
				{
					offset = Math.Clamp(offset + steps[stepIndex], 0, PageHeight - frameHeight);
					stepIndex++;
				}
				return true;
			},
			width: frameWidth,
			height: frameHeight,
			maxPixels: 60000000);
		form.SuppressOutputForTest = true;
		for (int index = 0; index < steps.Length; index++)
		{
			form.QueueWheelForTest(PassMark);
		}
		Pump(form);
		if (!form.HasContentForTest)
		{
			return "没有生成任何内容";
		}
		if (form.IncompleteForTest || form.GapDetectedForTest)
		{
			return $"拼接中断（不完整={form.IncompleteForTest}，漏抓={form.GapDetectedForTest}，已抓 {form.RowsForTest} 行）";
		}
		using Bitmap bitmap = form.BuildBitmapForTest();
		if (bitmap.Width != frameWidth)
		{
			return $"宽 {bitmap.Width}，应 {frameWidth}";
		}
		if (bitmap.Height <= topBar + bottomBar + contentHeight / 2)
		{
			return $"高 {bitmap.Height} 过小，至少应包含一屏内容（{topBar + bottomBar + contentHeight}）";
		}
		int contentRows = bitmap.Height - topBar - bottomBar;
		int[] pixels = ReadBitmapPixels(bitmap);
		int bitmapWidth = bitmap.Width;
		for (int y = 0; y < topBar; y++)
		{
			for (int x = 0; x < bitmapWidth; x++)
			{
				if (pixels[y * bitmapWidth + x] != topChrome.Pixel(y, x))
				{
					return $"顶栏第 {y} 行第 {x} 列不匹配：实际 {pixels[y * bitmapWidth + x]:X8} 期望 {topChrome.Pixel(y, x):X8}；行0列0={pixels[0]:X8}；seen={string.Join(",", seen)}；行数={form.RowsForTest} 段={form.SegmentsForTest}；列={form.FixedColumnsMessageForTest ?? "未识别"}";
				}
			}
		}
		int bottomStart = bitmap.Height - bottomBar;
		for (int y = 0; y < bottomBar; y++)
		{
			for (int x = 0; x < bitmapWidth; x++)
			{
				if (pixels[(bottomStart + y) * bitmapWidth + x] != bottomChrome.Pixel(y, x))
				{
					return $"底栏第 {y} 行第 {x} 列不匹配";
				}
			}
		}
		if (CountMatchingRows(pixels, bitmapWidth, bitmap.Height, topChrome, 0) != 1)
		{
			return "顶栏首行出现次数不为 1";
		}
		if (CountMatchingRows(pixels, bitmapWidth, bitmap.Height, bottomChrome, 0) != 1)
		{
			return "底栏首行出现次数不为 1";
		}
		int startPage = -1;
		for (int candidate = 0; candidate + contentRows <= PageHeight; candidate++)
		{
			bool match = true;
			for (int column = leftBar; column < bitmapWidth - rightBar; column++)
			{
				if (pixels[topBar * bitmapWidth + column] != page.Pixel(candidate, column))
				{
					match = false;
					break;
				}
			}
			if (match)
			{
				startPage = candidate;
				break;
			}
		}
		if (startPage < 0)
		{
			return "长图首行内容在页面中找不到对应位置";
		}
		int firstOffset = seen[0];
		for (int row = 0; row < contentRows; row++)
		{
			int pageY = startPage + row;
			int y = topBar + row;
			bool inFirstScreen = pageY >= firstOffset && pageY < firstOffset + contentHeight;
			int frameY = topBar + (pageY - firstOffset);
			for (int x = 0; x < bitmapWidth; x++)
			{
				int expected;
				if (x < leftBar)
				{
					expected = inFirstScreen ? leftChrome.Pixel(frameY, x) : unchecked((int)0xFFFFFFFF);
				}
				else if (x >= bitmapWidth - rightBar)
				{
					int column = x - (bitmapWidth - rightBar);
					expected = inFirstScreen ? rightChrome.Pixel(frameY, column) : unchecked((int)0xFFFFFFFF);
				}
				else
				{
					expected = page.Pixel(pageY, x);
				}
				if (pixels[y * bitmapWidth + x] != expected)
				{
					int actualPageRow = -1;
					for (int candidate = 0; candidate < PageHeight; candidate++)
					{
						if (candidate < 0 || candidate >= PageHeight)
						{
							continue;
						}
						bool sameRow = true;
						for (int column = leftBar; column < bitmapWidth - rightBar; column++)
						{
							if (pixels[y * bitmapWidth + column] != page.Pixel(candidate, column))
							{
								sameRow = false;
								break;
							}
						}
						if (sameRow)
						{
							actualPageRow = candidate;
							break;
						}
					}
					int mismatchColumns = 0;
					int firstMismatch = -1;
					for (int column = leftBar; column < bitmapWidth - rightBar; column++)
					{
						if (pixels[y * bitmapWidth + column] != page.Pixel(pageY, column))
						{
							mismatchColumns++;
							if (firstMismatch < 0)
							{
								firstMismatch = column;
							}
						}
					}
					return $"内容第 {row} 行（页面行 {pageY}）第 {x} 列不匹配：实际 {pixels[y * bitmapWidth + x]:X8} 期望 {expected:X8}；实际行={actualPageRow}；该行不匹配列={mismatchColumns} 首列={firstMismatch}；行首={pixels[y * bitmapWidth]:X8}；末={pixels[(y + 1) * bitmapWidth - 1]:X8}";
				}
			}
		}
		return null;
	}

	private static (bool Pass, string Detail) FixedSidebarWithAnimation()
	{
		const int frameWidth = 400;
		const int frameHeight = 600;
		const int sidebar = 160;
		SyntheticPage page = new SyntheticPage(frameWidth, PageHeight, seed: 32101);
		SyntheticPage sidebarPage = new SyntheticPage(sidebar, frameHeight, seed: 32102);
		int offset = 0;
		int frameIndex = 0;
		ScreenFrame Compose()
		{
			int[] pixels = new int[frameWidth * frameHeight];
			byte[] gray = new byte[frameWidth * frameHeight];
			for (int y = 0; y < frameHeight; y++)
			{
				int sourceY = Math.Clamp(offset + y, 0, PageHeight - 1);
				for (int x = 0; x < frameWidth; x++)
				{
					int index = y * frameWidth + x;
					if (x < sidebar)
					{
						byte value = sidebarPage.Gray(y, x);
						pixels[index] = sidebarPage.Pixel(y, x);
						gray[index] = value;
						// 每帧只有一小块区域变化（约 4% 像素），模拟光标、悬停高亮；
						// 侧栏其余部分完全不动，因此仍应判定为固定列。
						if (frameIndex > 0 && y >= 240 && y < 280 && x >= 20 && x < 120)
						{
							byte inverted = (byte)(255 - value);
							pixels[index] = -16777216 | (inverted << 16) | (inverted << 8) | inverted;
							gray[index] = inverted;
						}
					}
					else
					{
						pixels[index] = page.Pixel(sourceY, x);
						gray[index] = page.Gray(sourceY, x);
					}
				}
			}
			frameIndex++;
			return new ScreenFrame
			{
				Width = frameWidth,
				Height = frameHeight,
				Pixels = pixels,
				Gray = gray
			};
		}
		using RegionSelectorForm form = CreateHeadlessForm(
			Compose,
			(_, _) =>
			{
				offset = Math.Clamp(offset + 24, 0, PageHeight - frameHeight);
				return true;
			},
			width: frameWidth,
			height: frameHeight);
		form.SuppressOutputForTest = true;
		for (int index = 0; index < 6; index++)
		{
			form.QueueWheelForTest(PassMark);
		}
		Pump(form);
		int expectedRows = frameHeight + 6 * 24;
		bool detected = form.FixedColumnsMessageForTest != null;
		bool widthOk = form.OutputWidthForTest == frameWidth;
		bool contentOk = widthOk && form.RowsForTest == expectedRows;
		string mismatch = "无";
		if (contentOk)
		{
			using Bitmap bitmap = form.BuildBitmapForTest();
			contentOk = bitmap.Width == frameWidth && bitmap.Height == expectedRows;
			if (contentOk)
			{
				int[] pixels = ReadBitmapPixels(bitmap);
				for (int y = 0; y < frameHeight && contentOk; y++)
				{
					for (int x = 0; x < sidebar; x += 7)
					{
						if (pixels[y * frameWidth + x] != sidebarPage.Pixel(y, x))
						{
							mismatch = $"首帧侧栏 行 {y} 列 {x} 实际 {pixels[y * frameWidth + x]:X8} 期望 {sidebarPage.Pixel(y, x):X8}";
							contentOk = false;
							break;
						}
					}
				}
				for (int y = frameHeight; y < expectedRows && contentOk; y++)
				{
					for (int x = 0; x < sidebar; x += 7)
					{
						if (pixels[y * frameWidth + x] != unchecked((int)0xFFFFFFFF))
						{
							mismatch = $"留白区 行 {y} 列 {x} 实际 {pixels[y * frameWidth + x]:X8} 期望 FFFFFFFF";
							contentOk = false;
							break;
						}
					}
					if (!contentOk)
					{
						break;
					}
					for (int x = sidebar; x < frameWidth; x += 7)
					{
						if (pixels[y * frameWidth + x] != page.Pixel(y, x))
						{
							mismatch = $"内容区 行 {y} 列 {x} 实际 {pixels[y * frameWidth + x]:X8} 期望 {page.Pixel(y, x):X8}";
							contentOk = false;
							break;
						}
					}
				}
			}
		}
		bool pass = detected
			&& widthOk
			&& contentOk
			&& !form.IncompleteForTest
			&& !form.GapDetectedForTest;
		return (pass, $"侧栏 {sidebar}px 含约 4% 动态像素：识别={detected}，输出宽 {form.OutputWidthForTest}，行数 {form.RowsForTest}/{expectedRows}，首帧保留侧栏、后续留白={contentOk}（{mismatch}）");
	}

	private static ScreenFrame ComposeSidebarFrame(
		SyntheticPage page,
		SyntheticPage sidebar,
		int offset,
		int frameWidth,
		int frameHeight,
		int sidebarWidth)
	{
		int[] pixels = new int[frameWidth * frameHeight];
		byte[] gray = new byte[frameWidth * frameHeight];
		for (int y = 0; y < frameHeight; y++)
		{
			for (int x = 0; x < sidebarWidth; x++)
			{
				int index = y * frameWidth + x;
				pixels[index] = sidebar.Pixel(y, x);
				gray[index] = sidebar.Gray(y, x);
			}
			int sourceY = Math.Clamp(offset + y, 0, PageHeight - 1);
			for (int x = sidebarWidth; x < frameWidth; x++)
			{
				int index = y * frameWidth + x;
				pixels[index] = page.Pixel(sourceY, x);
				gray[index] = page.Gray(sourceY, x);
			}
		}
		return new ScreenFrame
		{
			Width = frameWidth,
			Height = frameHeight,
			Pixels = pixels,
			Gray = gray
		};
	}

	private static RegionSelectorForm CreateHeadlessForm(
		Func<ScreenFrame> frameProvider,
		Func<Point, int, bool> wheelPost,
		int width = Width,
		int height = Height,
		int maxPixels = 30000000,
		bool trimFixedBars = false,
		string? outputFolder = null,
		int fixedLeft = 0,
		int fixedRight = 0,
		int fixedTop = 0,
		int fixedBottom = 0)
	{
		AppSettings settings = new AppSettings
		{
			AutoCopy = false,
			AutoOpen = false,
			OutputFolder = outputFolder ?? string.Empty,
			TrimFixedBars = trimFixedBars,
			AdaptiveCapture = true,
			MaxPixels = maxPixels,
			FixedLeft = fixedLeft,
			FixedRight = fixedRight,
			FixedTop = fixedTop,
			FixedBottom = fixedBottom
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

	private sealed class PeriodicPage
	{
		private readonly int _width;

		private readonly int _height;

		private readonly int _period;

		private readonly int[] _cardPixels;

		private readonly byte[] _cardGray;

		public PeriodicPage(int width, int height, int period, int seed)
		{
			_width = width;
			_height = height;
			_period = period;
			SyntheticPage card = new SyntheticPage(width, period, seed);
			_cardPixels = new int[width * period];
			_cardGray = new byte[width * period];
			for (int y = 0; y < period; y++)
			{
				for (int x = 0; x < width; x++)
				{
					_cardPixels[y * width + x] = card.Pixel(y, x);
					_cardGray[y * width + x] = card.Gray(y, x);
				}
			}
		}

		private static int ShiftOf(int block)
		{
			return ((block % 3) - 1) * 8;
		}

		private static int ClampChannel(int value)
		{
			return Math.Clamp(value, 0, 255);
		}

		public int Pixel(int y, int x)
		{
			int value = (_cardPixels[(y % _period) * _width + x] >> 16) & 0xFF;
			int shifted = ClampChannel(value + ShiftOf(y / _period));
			return -16777216 | (shifted << 16) | (shifted << 8) | shifted;
		}

		public byte Gray(int y, int x)
		{
			return (byte)ClampChannel(_cardGray[(y % _period) * _width + x] + ShiftOf(y / _period));
		}

		public ScreenFrame Slice(int top, int height)
		{
			if (top < 0 || top + height > _height)
			{
				throw new ArgumentOutOfRangeException(nameof(top));
			}
			int[] pixels = new int[_width * height];
			byte[] gray = new byte[_width * height];
			for (int y = 0; y < height; y++)
			{
				int pageRow = top + y;
				int shift = ShiftOf(pageRow / _period);
				int sourceRow = (pageRow % _period) * _width;
				for (int x = 0; x < _width; x++)
				{
					int value = ClampChannel(((_cardPixels[sourceRow + x] >> 16) & 0xFF) + shift);
					pixels[y * _width + x] = -16777216 | (value << 16) | (value << 8) | value;
					gray[y * _width + x] = (byte)value;
				}
			}
			return new ScreenFrame
			{
				Width = _width,
				Height = height,
				Pixels = pixels,
				Gray = gray
			};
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
