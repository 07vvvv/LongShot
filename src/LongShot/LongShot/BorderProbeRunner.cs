using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LongShot;

internal static class BorderProbeRunner
{
	private const int GwlExstyle = -20;

	private const long WsExNoActivate = 0x08000000L;

	private const long WsExToolWindow = 0x00000080L;

	[DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
	private static extern nint GetWindowLongPtr64(nint hWnd, int nIndex);

	[DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
	private static extern nint SetWindowLongPtr64(nint hWnd, int nIndex, nint dwNewLong);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool PrintWindow(nint hWnd, nint hdcBlt, uint nFlags);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool GetWindowRect(nint hWnd, out Rect rect);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool GetClientRect(nint hWnd, out Rect rect);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern nint GetDC(nint hWnd);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern int ReleaseDC(nint hWnd, nint hDC);

	[DllImport("gdi32.dll", SetLastError = true)]
	private static extern bool BitBlt(nint hdcDest, int xDest, int yDest, int width, int height, nint hdcSrc, int xSrc, int ySrc, uint rop);

	[StructLayout(LayoutKind.Sequential)]
	private struct Rect
	{
		public int Left;
		public int Top;
		public int Right;
		public int Bottom;
	}

	public static void Run()
	{
		ProbeRunner.UseUtf8Console();
		Console.WriteLine("=== 按钮边框探针（后台离屏 PrintWindow）===");
		SettingsForm? form = null;
		try
		{
			form = new SettingsForm
			{
				SuppressTrayForTest = true,
				SuppressActivationForTest = true,
				SuppressHotkeyRegistrationForTest = true
			};
			form.CreateControl();
			form.BuildAllTabsForTest();
			form.PerformLayout();
			form.StartPosition = FormStartPosition.Manual;
			form.Location = new Point(-32000, -32000);
			form.ShowInTaskbar = false;
			form.TopMost = false;
			long style = ((nint)GetWindowLongPtr64(form.Handle, GwlExstyle)).ToInt64();
			SetWindowLongPtr64(form.Handle, GwlExstyle, new nint(style | WsExNoActivate | WsExToolWindow));
			form.Show();
			Application.DoEvents();
			form.PerformLayout();
			Application.DoEvents();

			string dir = AppContext.BaseDirectory;
			SavePrintWindow(form, Path.Combine(dir, "uiborder-print.png"));
			SaveDrawToBitmap(form, Path.Combine(dir, "uiborder-draw.png"));
			SaveWindowDc(form, Path.Combine(dir, "uiborder-bitblt.png"));
			for (int i = 0; i < 8; i++)
			{
				Application.DoEvents();
				System.Threading.Thread.Sleep(60);
			}
			SavePrintWindow(form, Path.Combine(dir, "uiborder-print-late.png"));

			Rectangle save = form.SaveButtonScreenBoundsForTest;
			Rectangle capture = form.CaptureButtonScreenBoundsForTest;
			Console.WriteLine($"  save={save} capture={capture}");
			Console.WriteLine($"  clientOrigin={form.RectangleToScreen(form.ClientRectangle).Location}");
			DescribeStyle(form.SaveButtonHandleForTest, "save");
			DescribeStyle(form.CaptureButtonHandleForTest, "capture");
			using (Bitmap print = CapturePrintWindow(form))
			{
				Analyze(print, form.Bounds, save, "save");
				Analyze(print, form.Bounds, capture, "capture");
			}
			VerifyCleanCorners(Path.Combine(dir, "uiborder-print-late.png"), form.Bounds, save, capture);
		}
		catch (Exception ex)
		{
			Environment.ExitCode = 1;
			Console.WriteLine("  FAIL：" + ex);
		}
		finally
		{
			if (form != null)
			{
				form.Hide();
				form.Close();
				form.Dispose();
			}
		}
	}

	private static void SaveWindowDc(Form form, string path)
	{
		Size size = form.ClientSize;
		using Bitmap bitmap = new Bitmap(size.Width, size.Height);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			nint dst = graphics.GetHdc();
			nint src = GetDC(form.Handle);
			try
			{
				if (!BitBlt(dst, 0, 0, size.Width, size.Height, src, 0, 0, 0x00CC0020))
				{
					Console.WriteLine($"  WARN：BitBlt 失败 {Marshal.GetLastWin32Error()}");
				}
			}
			finally
			{
				ReleaseDC(form.Handle, src);
				graphics.ReleaseHdc(dst);
			}
		}
		bitmap.Save(path, ImageFormat.Png);
		Console.WriteLine($"  PASS：{Path.GetFileName(path)}（{bitmap.Width}×{bitmap.Height}）");
	}

	private static void VerifyCleanCorners(string path, Rectangle window, params Rectangle[] buttons)
	{
		using Bitmap bitmap = new Bitmap(path);
		Color expected = AppleTheme.Canvas;
		foreach (Rectangle button in buttons)
		{
			int left = button.Left - window.Left;
			int top = button.Top - window.Top;
			int right = left + button.Width - 1;
			int bottom = top + button.Height - 1;
			(Point Point, string Name)[] corners = new (Point, string)[4]
			{
				(new Point(left, top), "左上"),
				(new Point(right, top), "右上"),
				(new Point(left, bottom), "左下"),
				(new Point(right, bottom), "右下")
			};
			foreach ((Point point, string name) in corners)
			{
				if (point.X < 0 || point.Y < 0 || point.X >= bitmap.Width || point.Y >= bitmap.Height)
				{
					continue;
				}
				Color actual = bitmap.GetPixel(point.X, point.Y);
				if (actual.R != expected.R || actual.G != expected.G || actual.B != expected.B)
				{
					Environment.ExitCode = 1;
					Console.WriteLine($"  FAIL：按钮角点残留边框 {name}({point.X},{point.Y})={actual.R:X2}{actual.G:X2}{actual.B:X2}");
				}
			}
		}
		if (Environment.ExitCode == 0)
		{
			Console.WriteLine("  PASS：首次显示后按钮四角无原生边框残留。");
		}
	}

	private static void DescribeStyle(nint hwnd, string name)
	{
		long style = ((nint)GetWindowLongPtr64(hwnd, -16)).ToInt64();
		long exstyle = ((nint)GetWindowLongPtr64(hwnd, GwlExstyle)).ToInt64();
		GetWindowRect(hwnd, out Rect window);
		GetClientRect(hwnd, out Rect client);
		Console.WriteLine($"  {name} style=0x{style:X8} ex=0x{exstyle:X8} window={window.Right - window.Left}x{window.Bottom - window.Top} client={client.Right - client.Left}x{client.Bottom - client.Top}");
	}

	private static Bitmap CapturePrintWindow(Form form)
	{
		Bitmap bitmap = new Bitmap(form.Width, form.Height);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			nint hdc = graphics.GetHdc();
			try
			{
				if (!PrintWindow(form.Handle, hdc, 2))
				{
					Console.WriteLine($"  WARN：PrintWindow 失败 {Marshal.GetLastWin32Error()}");
				}
			}
			finally
			{
				graphics.ReleaseHdc(hdc);
			}
		}
		return bitmap;
	}

	private static void SavePrintWindow(Form form, string path)
	{
		using Bitmap bitmap = CapturePrintWindow(form);
		bitmap.Save(path, ImageFormat.Png);
		Console.WriteLine($"  PASS：{Path.GetFileName(path)}（{bitmap.Width}×{bitmap.Height}）");
	}

	private static void SaveDrawToBitmap(Form form, string path)
	{
		using Bitmap bitmap = new Bitmap(form.Width, form.Height);
		form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
		bitmap.Save(path, ImageFormat.Png);
		Console.WriteLine($"  PASS：{Path.GetFileName(path)}（{bitmap.Width}×{bitmap.Height}）");
	}

	private static void Analyze(Bitmap bitmap, Rectangle clientScreen, Rectangle buttonScreen, string name)
	{
		Rectangle client = clientScreen;
		int localX = buttonScreen.X - client.X;
		int localY = buttonScreen.Y - client.Y;
		Console.WriteLine($"  {name}: client=({localX},{localY}) {buttonScreen.Width}×{buttonScreen.Height}");
		foreach (int offset in new[] { -2, -1, 0, 1, 2 })
		{
			int y = localY + buttonScreen.Height / 2;
			int x = localX + offset;
			Color c = Sample(bitmap, x, y);
			Console.WriteLine($"    x{offset}: {c.R:X2}{c.G:X2}{c.B:X2}");
		}
		foreach (int offset in new[] { -2, -1, 0, 1, 2 })
		{
			int x = localX + buttonScreen.Width / 2;
			int y = localY + offset;
			Color c = Sample(bitmap, x, y);
			Console.WriteLine($"    y{offset}: {c.R:X2}{c.G:X2}{c.B:X2}");
		}
	}

	private static Color Sample(Bitmap bitmap, int x, int y)
	{
		if (x < 0 || y < 0 || x >= bitmap.Width || y >= bitmap.Height)
		{
			return Color.Magenta;
		}
		return bitmap.GetPixel(x, y);
	}
}
