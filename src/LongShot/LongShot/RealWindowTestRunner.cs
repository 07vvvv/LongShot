#if DEBUG
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace LongShot;

// 真实窗口端到端自检（仅调试版）：抓取指定窗口的像素作为帧源，向窗口投递滚轮，
// 走与正式截图相同的无界面流程，输出长图，用于验证真实界面下的固定区域与拼接。
internal static class RealWindowTestRunner
{
	private const int WmMouseWheel = 0x020A;

	private const uint PwRenderFullContent = 0x00000002;

	private const int WheelDelta = -120;

	[StructLayout(LayoutKind.Sequential)]
	private struct Rect
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	[DllImport("user32.dll")]
	private static extern bool GetWindowRect(nint hWnd, out Rect rect);

	[DllImport("user32.dll")]
	private static extern bool PrintWindow(nint hWnd, nint hdcBlt, uint flags);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetWindowTextLength(nint hWnd);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetWindowText(nint hWnd, System.Text.StringBuilder text, int maxCount);

	[DllImport("user32.dll")]
	private static extern bool PostMessage(nint hWnd, int msg, nint wParam, nint lParam);

	private delegate bool EnumChildProc(nint hWnd, nint lParam);

	[DllImport("user32.dll")]
	private static extern bool EnumChildWindows(nint hWndParent, EnumChildProc callback, nint lParam);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetClassName(nint hWnd, System.Text.StringBuilder name, int maxCount);

	private const uint MouseEventWheel = 0x0800;

	[StructLayout(LayoutKind.Sequential)]
	private struct Point
	{
		public int X;

		public int Y;
	}

	[DllImport("user32.dll")]
	private static extern bool SetCursorPos(int x, int y);

	[DllImport("user32.dll")]
	private static extern bool GetCursorPos(out Point point);

	[DllImport("user32.dll")]
	private static extern void mouse_event(uint flags, int dx, int dy, int data, UIntPtr extraInfo);

	[DllImport("user32.dll")]
	private static extern bool SetForegroundWindow(nint hWnd);

	public static void Run(string? titlePart)
	{
		bool synthetic = Environment.GetCommandLineArgs().Contains("--synthetic");
		ProbeRunner.UseUtf8Console();
		Console.WriteLine("=== 真实窗口长截图自检（只读抓图 + 后台滚轮，不移动鼠标）===");
		nint hwnd = FindWindow(titlePart);
		if (hwnd == 0)
		{
			Console.WriteLine("FAIL：没有找到标题包含“" + titlePart + "”的窗口。");
			Environment.ExitCode = 1;
			return;
		}
		GetWindowRect(hwnd, out Rect rect);
		int width = rect.Right - rect.Left;
		int height = rect.Bottom - rect.Top;
		Console.WriteLine($"窗口 {width}×{height}，句柄 {hwnd}");
		GetCursorPos(out Point originalCursor);
		bool useRealInput = Environment.GetCommandLineArgs().Contains("--input");
		Console.WriteLine(useRealInput ? "滚轮方式：真实输入（会临时移动光标）" : "滚轮方式：后台消息");
		if (useRealInput)
		{
			SetForegroundWindow(hwnd);
			Thread.Sleep(400);
		}
		if (synthetic)
		{
			RunSynthetic(hwnd, width, height);
			return;
		}
		AppSettings settings = new AppSettings
		{
			AutoCopy = false,
			AutoOpen = false,
			TrimFixedBars = false,
			AdaptiveCapture = true,
			MaxPixels = 60000000,
			FixedLeft = 136,
			FixedTop = 69
		};
		settings.Normalize();
		using RegionSelectorForm form = new RegionSelectorForm(settings)
		{
			FrameProviderForTest = () => CaptureWindow(hwnd),
			WheelPostForTest = (_, _) =>
			{
				if (useRealInput)
				{
					SetCursorPos(rect.Left + width / 2, rect.Top + height / 2);
					mouse_event(MouseEventWheel, 0, 0, WheelDelta, UIntPtr.Zero);
				}
				else
				{
					nint wheelParam = unchecked((nint)(uint)(WheelDelta << 16));
					PostMessage(FindRenderWindow(hwnd), WmMouseWheel, wheelParam, MakeLParam(rect.Left + width / 2, rect.Top + height / 2));
				}
				return true;
			}
		};
		form.SuppressOutputForTest = true;
		form.StartHeadlessCaptureForTest(new Rectangle(0, 0, width, height));
		for (int index = 0; index < 6; index++)
		{
			form.QueueWheelForTest(120);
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
			Thread.Sleep(150);
		}
		form.EndHeadlessCaptureForTest();
		if (useRealInput)
		{
			// 尽量把页面滚回原处，并恢复光标位置。
			for (int index = 0; index < 8; index++)
			{
				SetCursorPos(rect.Left + width / 2, rect.Top + height / 2);
				mouse_event(MouseEventWheel, 0, 0, -WheelDelta, UIntPtr.Zero);
				Thread.Sleep(40);
			}
			SetCursorPos(originalCursor.X, originalCursor.Y);
		}
		Console.WriteLine($"段={form.SegmentsForTest} 行={form.RowsForTest} 不完整={form.IncompleteForTest} 漏抓={form.GapDetectedForTest} 列={form.FixedColumnsMessageForTest ?? "未识别"}");
		if (!form.HasContentForTest)
		{
			Console.WriteLine("FAIL：没有生成内容。");
			Environment.ExitCode = 1;
			return;
		}
		using Bitmap bitmap = form.BuildBitmapForTest();
		string output = Path.Combine(Path.GetTempPath(), "longshot-realwindow.png");
		bitmap.Save(output, ImageFormat.Png);
		Console.WriteLine($"已保存：{output}（{bitmap.Width}×{bitmap.Height}）");
		Environment.ExitCode = 0;
	}

	private static void RunSynthetic(nint hwnd, int width, int height)
	{
		ScreenFrame source = CaptureWindow(hwnd);
		const int contentLeft = 136;
		const int contentTop = 69;
		int offset = 0;
		// 用用户实际配置（含托盘里填的固定区域），验证真实组合下的效果。
		AppSettings settings = AppSettings.Load();
		settings.AutoCopy = false;
		settings.AutoOpen = false;
		Console.WriteLine($"配置：左={settings.FixedLeft} 右={settings.FixedRight} 顶={settings.FixedTop} 底={settings.FixedBottom}");
		using RegionSelectorForm form = new RegionSelectorForm(settings)
		{
			FrameProviderForTest = () => ComposeScrolled(source, contentLeft, contentTop, offset),
			WheelPostForTest = (_, _) =>
			{
				offset += 64;
				return true;
			}
		};
		form.SuppressOutputForTest = true;
		form.StartHeadlessCaptureForTest(new Rectangle(0, 0, width, height));
		for (int index = 0; index < 5; index++)
		{
			form.QueueWheelForTest(120);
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
		}
		form.EndHeadlessCaptureForTest();
		Console.WriteLine($"合成滚动：段={form.SegmentsForTest} 行={form.RowsForTest} 不完整={form.IncompleteForTest} 漏抓={form.GapDetectedForTest} 列={form.FixedColumnsMessageForTest ?? "未识别"}");
		if (!form.HasContentForTest)
		{
			Console.WriteLine("FAIL：没有生成内容。");
			Environment.ExitCode = 1;
			return;
		}
		using Bitmap bitmap = form.BuildBitmapForTest();
		string output = Path.Combine(Path.GetTempPath(), "longshot-realwindow-synthetic.png");
		bitmap.Save(output, ImageFormat.Png);
		Console.WriteLine($"已保存：{output}（{bitmap.Width}×{bitmap.Height}）");
		Environment.ExitCode = 0;
	}

	private static ScreenFrame ComposeScrolled(ScreenFrame source, int contentLeft, int contentTop, int offset)
	{
		int width = source.Width;
		int height = source.Height;
		int contentHeight = height - contentTop;
		int[] pixels = new int[width * height];
		byte[] gray = new byte[width * height];
		int[] sourcePixels = source.Pixels ?? Array.Empty<int>();
		byte[] sourceGray = source.Gray ?? Array.Empty<byte>();
		for (int y = 0; y < height; y++)
		{
			int rowY = y < contentTop ? y : contentTop + (offset + y - contentTop) % contentHeight;
			for (int x = 0; x < width; x++)
			{
				int sourceY = (x < contentLeft && y >= contentTop) ? y : rowY;
				int index = y * width + x;
				pixels[index] = sourcePixels[sourceY * width + x];
				gray[index] = sourceGray[sourceY * width + x];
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

	private static nint FindWindow(string? titlePart)
	{
		if (string.IsNullOrWhiteSpace(titlePart))
		{
			return 0;
		}
		foreach (Process process in Process.GetProcesses())
		{
			try
			{
				nint handle = process.MainWindowHandle;
				if (handle == 0)
				{
					continue;
				}
				int length = GetWindowTextLength(handle);
				if (length <= 0)
				{
					continue;
				}
				System.Text.StringBuilder builder = new System.Text.StringBuilder(length + 1);
				GetWindowText(handle, builder, builder.Capacity);
				if (builder.ToString().Contains(titlePart, StringComparison.OrdinalIgnoreCase))
				{
					return handle;
				}
			}
			catch
			{
			}
			finally
			{
				process.Dispose();
			}
		}
		return 0;
	}

	private static nint MakeLParam(int x, int y)
	{
		return (nint)((y << 16) | (x & 0xFFFF));
	}

	// Chromium 的滚轮由渲染子窗口处理，直接发给顶层窗口通常没有反应。
	private static nint FindRenderWindow(nint parent)
	{
		nint found = parent;
		EnumChildWindows(parent, (nint hWnd, nint _) =>
		{
			System.Text.StringBuilder builder = new System.Text.StringBuilder(256);
			GetClassName(hWnd, builder, builder.Capacity);
			if (builder.ToString().Contains("Chrome_RenderWidgetHost", StringComparison.OrdinalIgnoreCase))
			{
				found = hWnd;
				return false;
			}
			return true;
		}, 0);
		return found;
	}

	private static ScreenFrame CaptureWindow(nint hwnd)
	{
		GetWindowRect(hwnd, out Rect rect);
		int width = Math.Max(1, rect.Right - rect.Left);
		int height = Math.Max(1, rect.Bottom - rect.Top);
		using Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			nint hdc = graphics.GetHdc();
			try
			{
				PrintWindow(hwnd, hdc, PwRenderFullContent);
			}
			finally
			{
				graphics.ReleaseHdc(hdc);
			}
		}
		return ScreenGrabber.DecodeBitmap(bitmap);
	}
}
#endif
