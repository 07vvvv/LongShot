using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LongShot;

internal static class LiveScrollTestRunner
{
	private const uint MouseEventWheel = 2048u;

	private const int WheelSteps = 12;

	private const int WheelDelta = 120;

	[DllImport("user32.dll", SetLastError = true)]
	private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, nint extraInfo);

	[DllImport("user32.dll")]
	private static extern bool SetForegroundWindow(nint hwnd);

	public static void Run()
	{
		Run(smoothScrolling: false, ignoreWheel: false);
	}

	public static void RunSmooth()
	{
		Run(smoothScrolling: true, ignoreWheel: false);
	}

	public static void RunIgnored()
	{
		Run(smoothScrolling: false, ignoreWheel: true);
	}

	private static void Run(bool smoothScrolling, bool ignoreWheel)
	{
		ProbeRunner.UseUtf8Console();
		Console.WriteLine(ignoreWheel
			? "=== 目标忽略滚轮端到端自检 ==="
			: (smoothScrolling ? "=== 真实画面平滑滚动端到端自检 ===" : "=== 真实画面快速滚动端到端自检 ==="));
		Rectangle screen = SystemInformation.VirtualScreen;
		const int width = 800;
		const int height = 620;
		Rectangle targetBounds = new Rectangle(screen.Left + 100, screen.Top + 100, width, height);
		Rectangle selection = new Rectangle(targetBounds.Left - screen.Left, targetBounds.Top - screen.Top, width, height);
		string outputFolder = Path.Combine(Path.GetTempPath(), "LongShot-live-e2e");
		Directory.CreateDirectory(outputFolder);
		AppSettings settings = new AppSettings
		{
			AutoCopy = false,
			AutoOpen = false,
			OutputFolder = outputFolder,
			FileNamePrefix = "livecheck",
			ImageFormat = ImageFileFormat.Png,
			TrimFixedBars = true,
			AdaptiveCapture = true,
			ExcludeHudFromCapture = true,
			MaxPixels = 30000000
		};
		settings.Normalize();

		using ScrollTargetForm target = new ScrollTargetForm(targetBounds, smoothScrolling, ignoreWheel);
		RegionSelectorForm? selector = null;
		CaptureResult? result = null;
		Exception? testError = null;
		int queueAtFinish = 0;
		Point cursorBeforeReplay = Point.Empty;
		Point cursorAfterReplay = Point.Empty;
		using Timer guard = new Timer
		{
			Interval = 20000
		};
		target.Shown += async (object? _, EventArgs _) =>
		{
			try
			{
				await Task.Delay(250);
				target.Activate();
				CaptureNative.ForceTopmost(target.Handle);
				await Task.Delay(120);
				Console.WriteLine($"  [目标窗口] visible={target.Visible} bounds={target.Bounds} topmost={target.TopMost} opacity={target.Opacity}");
				SaveScreen(targetBounds, Path.Combine(outputFolder, "before-selector.png"));
				Point targetCenter = new Point(targetBounds.Left + width / 2, targetBounds.Top + height / 2);
				CaptureNative.SetCursorPos(targetCenter.X, targetCenter.Y);
				selector = new RegionSelectorForm(settings);
				selector.CaptureFinished += (object? _, CaptureResult captureResult) =>
				{
					result = captureResult;
				};
				selector.Show();
				await Task.Delay(350);
				selector.SimulateSelection(selection);
				await Task.Delay(120);
				CaptureNative.ForceTopmost(target.Handle);
				target.Activate();
				SetForegroundWindow(target.Handle);
				CaptureNative.SetCursorPos(targetCenter.X, targetCenter.Y);
				await Task.Delay(80);
				CaptureNative.GetCursorPos(out cursorBeforeReplay);
				for (int step = 0; step < WheelSteps; step++)
				{
					mouse_event(MouseEventWheel, 0u, 0u, unchecked((uint)-WheelDelta), IntPtr.Zero);
					await Task.Delay(2);
				}
				await Task.Delay(25);
				queueAtFinish = selector.WheelQueueCountForTest;
				selector.FinishCapture();
				DateTime deadline = DateTime.UtcNow.AddSeconds(20);
				bool finishRetriedAfterAbort = false;
				while (result == null && DateTime.UtcNow < deadline)
				{
					await Task.Delay(25);
					if (ignoreWheel
						&& !finishRetriedAfterAbort
						&& selector.IncompleteForTest
						&& !selector.IsCapturing)
					{
						finishRetriedAfterAbort = true;
						selector.FinishCapture();
					}
				}
				CaptureNative.GetCursorPos(out cursorAfterReplay);
			}
			catch (Exception ex)
			{
				testError = ex;
			}
			finally
			{
				guard.Stop();
				try
				{
					target.BeginInvoke(new Action(target.Close));
				}
				catch (InvalidOperationException)
				{
				}
			}
		};
		guard.Tick += (object? _, EventArgs _) =>
		{
			guard.Stop();
			testError ??= new TimeoutException("端到端自检等待超时。");
			target.Close();
		};
		guard.Start();
		Application.Run(target);
		guard.Stop();
		if (selector != null && !selector.IsDisposed)
		{
			selector.Close();
			selector.Dispose();
		}
		if (testError != null)
		{
			Console.WriteLine("  FAIL：自检异常 " + testError);
			Environment.ExitCode = 1;
			return;
		}
		if (result == null)
		{
			Console.WriteLine("  FAIL：没有收到截图结果。");
			Environment.ExitCode = 1;
			return;
		}
		bool targetScrolled = target.ScrollOffset == (ignoreWheel ? 0 : WheelSteps * WheelDelta);
		bool finishRace = queueAtFinish > 0;
		bool cursorStable = cursorBeforeReplay == cursorAfterReplay;
		Console.WriteLine($"  [滚动输入] 目标位移={target.ScrollOffset}（期望 {(ignoreWheel ? 0 : WheelSteps * WheelDelta)}）　结束前排队={queueAtFinish}　{(targetScrolled && finishRace ? (ignoreWheel ? "PASS：目标确实忽略滚轮" : "PASS：完成时仍在补齐队列") : "FAIL")}");
		Console.WriteLine($"  [鼠标指针] 回放前={cursorBeforeReplay}　回放后={cursorAfterReplay}　{(cursorStable ? "PASS：滚轮回放没有移动指针" : "FAIL：滚轮回放移动了指针")}");
		if (ignoreWheel)
		{
			bool failedAsExpected = result.Status == CaptureResultStatus.Failed
				&& !result.Saved
				&& string.IsNullOrWhiteSpace(result.FilePath)
				&& result.Message?.Contains("没有响应滚轮", StringComparison.Ordinal) == true;
			Console.WriteLine((failedAsExpected ? "  [无响应中止] PASS：目标忽略滚轮时明确失败，未保存残缺长图" : "  [无响应中止] FAIL：目标忽略滚轮时仍静默保存或没有明确说明")
				+ $"（状态={result.Status}，已保存={result.Saved}，消息={result.Message}）");
			Environment.ExitCode = targetScrolled && finishRace && cursorStable && failedAsExpected ? 0 : 1;
			return;
		}
		if (result.Status != CaptureResultStatus.Completed || !result.Saved || string.IsNullOrWhiteSpace(result.FilePath))
		{
			Console.WriteLine($"  FAIL：截图未成功（状态={result.Status}，已保存={result.Saved}，消息={result.Message}）。");
			Environment.ExitCode = 1;
			return;
		}
		string path = result.FilePath;
		bool imageOk = VerifyImage(path, target.ScrollOffset);
		Console.WriteLine($"  [导出结果] {path}");
		Console.WriteLine($"  [导出结果] 文件存在={File.Exists(path)}　自动打开={result.AutoOpened}　{(imageOk ? "PASS" : "FAIL")}");
		Environment.ExitCode = targetScrolled && finishRace && cursorStable && imageOk ? 0 : 1;
	}

	private static bool VerifyImage(string path, int scrollOffset)
	{
		if (!File.Exists(path))
		{
			Console.WriteLine("  FAIL：长图文件不存在。");
			return false;
		}
		try
		{
			using Bitmap bitmap = new Bitmap(path);
			int expectedHeight = ScrollTargetForm.ViewportHeight + scrollOffset;
			bool sizeOk = bitmap.Width == ScrollTargetForm.ViewportWidth
				&& bitmap.Height >= expectedHeight - 4
				&& bitmap.Height <= expectedHeight + 4;
			Console.WriteLine($"  [长图尺寸] {bitmap.Width}×{bitmap.Height}（期望 {ScrollTargetForm.ViewportWidth}×{expectedHeight}）　{(sizeOk ? "PASS" : "FAIL")}");
			if (!sizeOk)
			{
				return false;
			}
			int bands = bitmap.Height / ScrollTargetForm.BandHeight;
			int checkedBands = 0;
			for (int band = 0; band < bands; band++)
			{
				int y = band * ScrollTargetForm.BandHeight + ScrollTargetForm.BandHeight / 2;
				if (y >= bitmap.Height)
				{
					break;
				}
				int actualCode = 0;
				for (int bit = 0; bit < 5; bit++)
				{
					Color sample = bitmap.GetPixel(12 + bit * 12, y + 32);
					int luminance = (sample.R * 299 + sample.G * 587 + sample.B * 114) / 1000;
					if (luminance >= 128)
					{
						actualCode |= 1 << bit;
					}
				}
				checkedBands++;
				if (actualCode != ScrollTargetForm.BandCode(band))
				{
					Console.WriteLine($"  [内容连续性] 第 {band + 1} 段编码异常：期望 {ScrollTargetForm.BandCode(band)}，实际 {actualCode}。");
					return false;
				}
			}
			bool continuity = checkedBands >= WheelSteps + 4;
			Console.WriteLine($"  [内容连续性] 连续检查 {checkedBands} 段　{(continuity ? "PASS：没有缺失或重复区段" : "FAIL：检查区段不足")}");
			return continuity;
		}
		catch (Exception ex)
		{
			Console.WriteLine("  FAIL：长图校验异常 " + ex);
			return false;
		}
	}

	private static void SaveScreen(Rectangle bounds, string path)
	{
		using Bitmap bitmap = new Bitmap(bounds.Width, bounds.Height);
		using Graphics graphics = Graphics.FromImage(bitmap);
		graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size);
		bitmap.Save(path, ImageFormat.Png);
	}

	private sealed class ScrollTargetForm : Form
	{
		internal const int ViewportWidth = 800;

		internal const int ViewportHeight = 620;

		internal const int BandHeight = 120;

		private const int ContentHeight = 3200;

		private const int WheelResponseDelayMilliseconds = 140;

		private readonly Bitmap _surface;

		private readonly bool _smoothScrolling;

		private readonly bool _ignoreWheel;

		private readonly Timer _animationTimer;

		private int _scrollOffset;

		private int _targetScrollOffset;

		private long _animationNotBeforeTicks;

		internal int ScrollOffset => _scrollOffset;

		internal ScrollTargetForm(Rectangle bounds, bool smoothScrolling, bool ignoreWheel)
		{
			_smoothScrolling = smoothScrolling;
			_ignoreWheel = ignoreWheel;
			FormBorderStyle = FormBorderStyle.None;
			StartPosition = FormStartPosition.Manual;
			Bounds = bounds;
			TopMost = true;
			ShowInTaskbar = false;
			BackColor = Color.White;
			DoubleBuffered = true;
			SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
			_surface = BuildSurface();
			_animationTimer = new Timer
			{
				Interval = 16
			};
			_animationTimer.Tick += (_, _) => AnimateScroll();
		}

		protected override void OnMouseWheel(MouseEventArgs e)
		{
			if (_ignoreWheel)
			{
				base.OnMouseWheel(e);
				return;
			}
			_targetScrollOffset = Math.Clamp(_targetScrollOffset - e.Delta, 0, ContentHeight - ClientSize.Height);
			if (_smoothScrolling)
			{
				_animationNotBeforeTicks = Environment.TickCount64 + WheelResponseDelayMilliseconds;
				if (!_animationTimer.Enabled)
				{
					_animationTimer.Start();
				}
				base.OnMouseWheel(e);
				return;
			}
			_scrollOffset = _targetScrollOffset;
			Invalidate();
			Update();
			base.OnMouseWheel(e);
		}

		private void AnimateScroll()
		{
			if (Environment.TickCount64 < _animationNotBeforeTicks)
			{
				return;
			}
			int remaining = _targetScrollOffset - _scrollOffset;
			if (remaining == 0)
			{
				_animationTimer.Stop();
				return;
			}
			int step = Math.Sign(remaining) * Math.Max(1, (Math.Abs(remaining) + 3) / 4);
			_scrollOffset = Math.Clamp(_scrollOffset + step, 0, ContentHeight - ClientSize.Height);
			Invalidate();
			Update();
			if (_scrollOffset == _targetScrollOffset)
			{
				_animationTimer.Stop();
			}
		}

		protected override void OnPaint(PaintEventArgs e)
		{
			e.Graphics.Clear(Color.White);
			e.Graphics.DrawImageUnscaled(_surface, 0, -_scrollOffset);
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				_animationTimer.Stop();
				_animationTimer.Dispose();
				_surface.Dispose();
			}
			base.Dispose(disposing);
		}

		internal static Color BandColor(int band)
		{
			return Color.FromArgb(
				40 + (band * 73) % 180,
				55 + (band * 41) % 150,
				70 + (band * 97) % 150);
		}

		internal static int BandCode(int band)
		{
			return band & 31;
		}

		private static Bitmap BuildSurface()
		{
			Bitmap surface = new Bitmap(ViewportWidth, ContentHeight, PixelFormat.Format32bppArgb);
			using Graphics graphics = Graphics.FromImage(surface);
			using Font labelFont = new Font("Segoe UI", 26f, FontStyle.Bold);
			graphics.Clear(Color.White);
			int bands = (ContentHeight + BandHeight - 1) / BandHeight;
			for (int band = 0; band < bands; band++)
			{
				int top = band * BandHeight;
				using SolidBrush brush = new SolidBrush(BandColor(band));
				graphics.FillRectangle(brush, 0, top, ViewportWidth, BandHeight);
				graphics.DrawString(
					"BAND " + (band + 1).ToString("00"),
					labelFont,
					Brushes.White,
					48f,
					top + 34f);
				graphics.DrawLine(Pens.White, 0f, top + 1f, ViewportWidth, top + 1f);
				for (int bit = 0; bit < 5; bit++)
				{
					Brush codeBrush = ((BandCode(band) & (1 << bit)) != 0) ? Brushes.White : Brushes.Black;
					graphics.FillRectangle(codeBrush, 8 + bit * 12, top + 88, 8, 8);
				}
			}
			return surface;
		}
	}
}
