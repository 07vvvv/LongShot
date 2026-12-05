using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LongShot;

internal static class TearProbeRunner
{
	public static void Run()
	{
		ProbeRunner.UseUtf8Console();
		Console.WriteLine("=== 撕裂帧对齐探针 ===");
		const int width = 1148;
		const int height = 900;
		ScreenFrame page = TextPage(width, 4200, 20261206);
		int top = 1200;
		int shift = 140;
		ScreenFrame first = Slice(page, 300, height);
		ScreenFrame prev = Slice(page, top, height);
		ScreenFrame clean = Slice(page, top + shift, height);
		var cases = new List<(string Name, ScreenFrame Frame, bool Expected)>
		{
			("clean", clean, true),
			("clean-half-pixel", SubpixelSlice(page, top + shift, height, 0.5), true),
			("clean-quarter-pixel", SubpixelSlice(page, top + shift, height, 0.25), true),
			("topNew-bottomStale@700", Merge(Slice(page, top + shift, 700), Slice(page, top + 700, height - 700)), false),
			("topStale-bottomNew@200", Merge(Slice(page, top, 200), Slice(page, top + shift + 200, height - 200)), true),
			("midHalf@350", Merge(Slice(page, top + shift, 350), Slice(page, top + shift / 2 + 350, height - 350)), true),
			("topNew-bottomOffset-70@600", Merge(Slice(page, top + shift, 600), Slice(page, top + shift / 2 + 600, height - 600)), false),
			("topNew-bottomOffset+40@620", Merge(Slice(page, top + shift, 620), Slice(page, top + shift + 40 + 620, height - 620)), false),
			("appendStale@780", Merge(Slice(page, top + shift, 780), Slice(page, top + 780, height - 780)), false),
			("appendOffset-70@780", Merge(Slice(page, top + shift, 780), Slice(page, top + shift / 2 + 780, height - 780)), false),
			("appendStale@780+0.5", Merge(Slice(page, top + shift, 780), SubpixelSlice(page, top + 780 + 6, height - 780, 0.5)), false),
			("appendStale@780+1", Merge(Slice(page, top + shift, 780), Slice(page, top + 780 + 1, height - 780)), false),
			("appendStale@780+2", Merge(Slice(page, top + shift, 780), Slice(page, top + 780 + 2, height - 780)), false),
			("appendStale@780+3", Merge(Slice(page, top + shift, 780), Slice(page, top + 780 + 3, height - 780)), false),
			("appendStale@840", Merge(Slice(page, top + shift, 840), Slice(page, top + 840, height - 840)), false)
		};
		int passed = 0;
		foreach (var item in cases)
		{
			bool wheel = FrameStitcher.TryEstimateOffsetForWheel(
				prev,
				item.Frame,
				out int wheelDh,
				out double wheelScore,
				out int wheelTop,
				out int wheelBottom,
				shift,
				800);
			bool normal = FrameStitcher.TryEstimateOffset(
				prev,
				item.Frame,
				out int normalDh,
				out double normalScore,
				out int normalTop,
				out int normalBottom,
				shift);
			Console.WriteLine(
				$"{item.Name,-28} wheel={wheel}/{wheelDh}/{wheelScore:F2} fixed={wheelTop}/{wheelBottom} normal={normal}/{normalDh}/{normalScore:F2} fixed={normalTop}/{normalBottom}");
			Console.WriteLine("    bands@140  " + DescribeBands(prev, item.Frame, shift));
			Console.WriteLine("    bands@est  " + DescribeBands(prev, item.Frame, wheelDh));
			Console.WriteLine(
				$"    edges first={EdgeMatches(first, item.Frame, wheelTop, true)}/{EdgeMatches(first, item.Frame, wheelBottom, false)}");
			int validTop = wheelTop;
			int validBottom = wheelBottom;
			bool valid = FrameStitcher.ValidateScrollShift(
				prev,
				item.Frame,
				wheelDh,
				ref validTop,
				ref validBottom,
				first,
				out string reason);
			bool expected = item.Item3;
			bool pass = valid == expected;
			if (pass)
			{
				passed++;
			}
			Console.WriteLine(
				$"    validate={valid} expected={expected} fixed={validTop}/{validBottom} {(pass ? "PASS" : "FAIL")} {reason}");
			Console.WriteLine("    stats " + WindowStats(prev, item.Frame, wheelDh));
		}
		Console.WriteLine($"撕裂帧校验：{passed}/{cases.Count}");
		int benchmarkTop = 0;
		int benchmarkBottom = 0;
		var watch = System.Diagnostics.Stopwatch.StartNew();
		for (int index = 0; index < 40; index++)
		{
			FrameStitcher.ValidateScrollShift(
				prev,
				clean,
				shift,
				ref benchmarkTop,
				ref benchmarkBottom,
				first,
				out _);
		}
		watch.Stop();
		Console.WriteLine($"校验耗时：{watch.Elapsed.TotalMilliseconds / 40.0:F2} ms/帧");
		Environment.ExitCode = passed == cases.Count ? 0 : 1;
	}

	private static string WindowStats(ScreenFrame prev, ScreenFrame next, int dh)
	{
		int width = prev.Width;
		int height = prev.Height;
		int shift = Math.Abs(dh);
		int overlap = height - shift;
		int prevStart = dh >= 0 ? shift : 0;
		int nextStart = dh < 0 ? shift : 0;
		double[] zero = new double[height];
		for (int row = 0; row < height; row++)
		{
			long total = 0;
			int samples = 0;
			for (int column = 0; column < width; column += 4)
			{
				total += Math.Abs(prev.Gray[row * width + column] - next.Gray[row * width + column]);
				samples++;
			}
			zero[row] = total / (double)samples;
		}
		var values = new List<double>();
		var zeroValues = new List<double>();
		for (int start = 0; start + 24 <= overlap; start += 4)
		{
			double total = 0;
			double zeroTotal = 0;
			int evidenced = 0;
			for (int row = start; row < start + 24; row++)
			{
				int prevRow = prevStart + row;
				int nextRow = nextStart + row;
				int min = 255;
				int max = 0;
				for (int column = 0; column < width; column += 4)
				{
					int value = prev.Gray[prevRow * width + column];
					if (value < min) min = value;
					if (value > max) max = value;
				}
				if (max - min < 20)
				{
					continue;
				}
				long rowTotal = 0;
				int samples = 0;
				for (int column = 0; column < width; column += 4)
				{
					rowTotal += Math.Abs(prev.Gray[prevRow * width + column] - next.Gray[nextRow * width + column]);
					samples++;
				}
				total += rowTotal / (double)samples;
				zeroTotal += zero[prevRow];
				evidenced++;
			}
			if (evidenced >= 6)
			{
				values.Add(total / evidenced);
				zeroValues.Add(zeroTotal / evidenced);
			}
		}
		if (values.Count == 0)
		{
			return "none";
		}
		values.Sort();
		zeroValues.Sort();
		int Count(double threshold)
		{
			int total = 0;
			foreach (double value in values)
			{
				if (value >= threshold)
				{
					total++;
				}
			}
			return total;
		}
		return $"shift p50={values[values.Count / 2]:F1} p90={values[values.Count * 9 / 10]:F1} max={values[^1]:F1} ge8={Count(8)} ge12={Count(12)} ge16={Count(16)} zeroP50={zeroValues[zeroValues.Count / 2]:F1}";
	}

	private static bool EdgeMatches(ScreenFrame first, ScreenFrame current, int rows, bool top)
	{
		if (rows <= 0)
		{
			return true;
		}
		int width = first.Width;
		int height = first.Height;
		if (current.Width != width || current.Height != height)
		{
			return false;
		}
		int start = top ? 0 : height - rows;
		long total = 0;
		int samples = 0;
		for (int row = start; row < start + rows; row++)
		{
			for (int x = 0; x < width; x += 4)
			{
				total += Math.Abs(first.Gray[row * width + x] - current.Gray[row * width + x]);
				samples++;
			}
		}
		return samples > 0 && total / (double)samples <= 2.0;
	}

	private static string DescribeBands(ScreenFrame prev, ScreenFrame next, int dh)
	{
		int width = prev.Width;
		int height = prev.Height;
		int shift = Math.Abs(dh);
		int overlap = height - shift;
		if (overlap <= 0)
		{
			return "invalid";
		}
		int prevStart = dh >= 0 ? shift : 0;
		int nextStart = dh < 0 ? shift : 0;
		int bandHeight = overlap / 3;
		var parts = new List<string>();
		for (int band = 0; band < 3; band++)
		{
			int start = band * bandHeight;
			int end = band == 2 ? overlap : start + bandHeight;
			double sum = 0;
			int rows = 0;
			int structured = 0;
			double maxRow = 0;
			int badRows = 0;
			for (int row = start; row < end; row++)
			{
				int prevRow = prevStart + row;
				int nextRow = nextStart + row;
				int min = 255;
				int max = 0;
				long total = 0;
				int samples = 0;
				for (int x = 0; x < width; x += 4)
				{
					int value = prev.Gray[prevRow * width + x];
					if (value < min) min = value;
					if (value > max) max = value;
				}
				if (max - min < 24)
				{
					continue;
				}
				structured++;
				for (int x = 0; x < width; x += 4)
				{
					total += Math.Abs(prev.Gray[prevRow * width + x] - next.Gray[nextRow * width + x]);
					samples++;
				}
				double rowMean = total / (double)samples;
				sum += rowMean;
				rows++;
				if (rowMean > maxRow) maxRow = rowMean;
				if (rowMean > 10.0) badRows++;
			}
			parts.Add(rows == 0
				? $"{band}:none"
				: $"{band}:{sum / rows:F1}/{maxRow:F1}/{badRows}/{rows}");
		}
		return string.Join("  ", parts);
	}

	private static ScreenFrame Merge(ScreenFrame top, ScreenFrame bottom)
	{
		int width = top.Width;
		int height = top.Height + bottom.Height;
		byte[] gray = new byte[width * height];
		int[] pixels = new int[width * height];
		Array.Copy(top.Gray, 0, gray, 0, top.Gray.Length);
		Array.Copy(top.Pixels, 0, pixels, 0, top.Pixels.Length);
		Array.Copy(bottom.Gray, 0, gray, top.Gray.Length, bottom.Gray.Length);
		Array.Copy(bottom.Pixels, 0, pixels, top.Pixels.Length, bottom.Pixels.Length);
		return new ScreenFrame { Width = width, Height = height, Gray = gray, Pixels = pixels };
	}

	private static ScreenFrame SubpixelSlice(ScreenFrame page, int top, int height, double fraction)
	{
		int width = page.Width;
		byte[] gray = new byte[width * height];
		int[] pixels = new int[width * height];
		for (int row = 0; row < height; row++)
		{
			for (int column = 0; column < width; column++)
			{
				int upper = page.Gray[(top + row) * width + column];
				int lower = page.Gray[(top + row + 1) * width + column];
				byte value = (byte)Math.Clamp((int)Math.Round(upper * (1.0 - fraction) + lower * fraction), 0, 255);
				gray[row * width + column] = value;
				pixels[row * width + column] = -16777216 | (value << 16) | (value << 8) | value;
			}
		}
		return new ScreenFrame { Width = width, Height = height, Gray = gray, Pixels = pixels };
	}

	private static ScreenFrame Slice(ScreenFrame page, int top, int height)
	{
		int width = page.Width;
		byte[] gray = new byte[width * height];
		int[] pixels = new int[width * height];
		Array.Copy(page.Gray, top * width, gray, 0, width * height);
		Array.Copy(page.Pixels, top * width, pixels, 0, width * height);
		return new ScreenFrame { Width = width, Height = height, Gray = gray, Pixels = pixels };
	}

	private static ScreenFrame TextPage(int width, int height, int seed)
	{
		using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
		using (var graphics = Graphics.FromImage(bitmap))
		{
			graphics.Clear(Color.White);
			graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
			graphics.SmoothingMode = SmoothingMode.None;
			using var body = new Font("Microsoft YaHei UI", 14, FontStyle.Regular, GraphicsUnit.Pixel);
			using var code = new Font("Consolas", 13, FontStyle.Regular, GraphicsUnit.Pixel);
			using var heading = new Font("Microsoft YaHei UI", 18, FontStyle.Bold, GraphicsUnit.Pixel);
			using var bodyBrush = new SolidBrush(Color.FromArgb(38, 38, 38));
			using var codeBrush = new SolidBrush(Color.FromArgb(30, 30, 30));
			using var dimBrush = new SolidBrush(Color.FromArgb(120, 120, 120));
			using var panelBrush = new SolidBrush(Color.FromArgb(249, 249, 249));
			using var panelPen = new Pen(Color.FromArgb(232, 232, 232));
			Random random = new Random(seed);
			int y = 12;
			while (y < height - 80)
			{
				if (random.Next(5) == 0)
				{
					int panelHeight = Math.Min(height - y - 20, 120 + random.Next(220));
					graphics.FillRectangle(panelBrush, 120, y, width - 240, panelHeight);
					graphics.DrawRectangle(panelPen, 120, y, width - 240, panelHeight);
					int lineY = y + 10;
					while (lineY < y + panelHeight - 24)
					{
						string command = random.Next(3) == 0
							? "$ node tools/$s.mjs 2>&1 | Select-String -Pattern 'FAIL|通过' | Select-Object -Last 3"
							: "v74 修复专项: 13/13 通过   =====  deepcheck-round6  =====";
						graphics.DrawString(command, code, codeBrush, 140, lineY);
						lineY += 26;
					}
					y += panelHeight + 18;
					continue;
				}
				if (random.Next(4) == 0)
				{
					graphics.DrawString("启动卡顿的三个根因都修好了，现在出 v84：", heading, bodyBrush, 118, y);
					y += 38;
					continue;
				}
				string text = random.Next(3) switch
				{
					0 => "关于诊断钩子：window.__amBootTiming 和 window.__amGlassTiming 是有用的（可以给套件用）。保留，加进 changelog。",
					1 => "运行命令 · 校验 v84 APK 版本、签名与资源完整性",
					_ => "思考 · 全部通过。"
				};
				graphics.DrawString(text, body, bodyBrush, 118, y);
				if (random.Next(3) == 0)
				{
					graphics.DrawString("查看原文", body, dimBrush, 140, y + 24);
					y += 24;
				}
				y += 34;
			}
		}

		BitmapData data = bitmap.LockBits(
			new Rectangle(0, 0, width, height),
			ImageLockMode.ReadOnly,
			PixelFormat.Format32bppArgb);
		int[] pixels = new int[width * height];
		byte[] gray = new byte[width * height];
		try
		{
			for (int row = 0; row < height; row++)
			{
				Marshal.Copy(
					data.Scan0 + row * data.Stride,
					pixels,
					row * width,
					width);
			}
		}
		finally
		{
			bitmap.UnlockBits(data);
		}
		for (int index = 0; index < pixels.Length; index++)
		{
			int color = pixels[index];
			int b = color & 0xFF;
			int g = (color >> 8) & 0xFF;
			int r = (color >> 16) & 0xFF;
			gray[index] = (byte)((r * 77 + g * 150 + b * 29) >> 8);
		}
		return new ScreenFrame { Width = width, Height = height, Gray = gray, Pixels = pixels };
	}
}
