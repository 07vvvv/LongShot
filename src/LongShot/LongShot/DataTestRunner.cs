using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LongShot;

internal static class DataTestRunner
{
	public static void Run()
	{
		ProbeRunner.UseUtf8Console();
		Console.WriteLine("=== 数据与导出自检 ===");
		int passed = 0;
		int total = 0;
		string folder = Path.Combine(Path.GetTempPath(), "LongShot-tests-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(folder);
		try
		{
			total++;
			string atomicPath = Path.Combine(folder, "atomic.txt");
			AtomicFile.WriteAllText(atomicPath, "version-1");
			AtomicFile.WriteAllText(atomicPath, "version-2");
			bool atomic = File.ReadAllText(atomicPath) == "version-2"
				&& File.Exists(atomicPath + ".bak")
				&& File.ReadAllText(atomicPath + ".bak") == "version-1";
			Report("原子写入与 .bak 备份", atomic);
			if (atomic)
			{
				passed++;
			}

			total++;
			using (Bitmap bitmap = CreateBitmap())
			{
				AppSettings pngSettings = new AppSettings
				{
					ImageFormat = ImageFileFormat.Png,
					FileNamePrefix = "png"
				};
				string pngPath = CaptureStorage.Save(bitmap, pngSettings, new DateTime(2026, 1, 2, 3, 4, 5), folder);
				bool png = pngPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
					&& new FileInfo(pngPath).Length > 64;
				Report("PNG 导出", png);
				if (png)
				{
					passed++;
				}
			}

			total++;
			using (Bitmap bitmap = CreateBitmap())
			{
				AppSettings jpegSettings = new AppSettings
				{
					ImageFormat = ImageFileFormat.Jpeg,
					JpegQuality = 85,
					FileNamePrefix = "jpeg"
				};
				string jpegPath = CaptureStorage.Save(bitmap, jpegSettings, new DateTime(2026, 1, 2, 3, 4, 5), folder);
				bool jpeg;
				using (Image image = Image.FromFile(jpegPath))
				{
					jpeg = jpegPath.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
						&& image.Width == bitmap.Width
						&& image.Height == bitmap.Height;
				}
				Report("JPEG 导出", jpeg);
				if (jpeg)
				{
					passed++;
				}
			}

			total++;
			bool invariantStamp = CheckInvariantTimestamp(folder);
			Report("文件名时间戳不受系统区域设置影响", invariantStamp);
			if (invariantStamp)
			{
				passed++;
			}

			total++;
			bool rejected = false;
			try
			{
				ScreenGrabber.ValidateSize(new Rectangle(0, 0, 2000, 2000), 1000000L);
			}
			catch (InvalidOperationException)
			{
				rejected = true;
			}
			Report("大数组分配前的像素上限校验", rejected);
			if (rejected)
			{
				passed++;
			}

			total++;
			bool geometryGuard = CheckScrollGeometryGuard();
			Report("截图尺寸变化时拒绝拼接", geometryGuard);
			if (geometryGuard)
			{
				passed++;
			}

			total++;
			bool hudClickRouting = CheckHudClickRouting();
			Report("浮层按钮点击不被完成截图钩子截走", hudClickRouting);
			if (hudClickRouting)
			{
				passed++;
			}

			total++;
			bool hudLayout = CheckHudLayout();
			Report("浮层完成按钮在高 DPI 下完整位于右侧", hudLayout);
			if (hudLayout)
			{
				passed++;
			}

                        total++;
                        bool guideRender = CheckGuideRender();
                        Report("截图范围提示线可离屏渲染", guideRender);
                        if (guideRender)
                        {
                                passed++;
                        }

			total++;
			bool hudCloseGuard = CaptureHud.ShouldBlockUserClose(CloseReason.UserClosing, allowClose: false)
				&& !CaptureHud.ShouldBlockUserClose(CloseReason.UserClosing, allowClose: true)
				&& !CaptureHud.ShouldBlockUserClose(CloseReason.ApplicationExitCall, allowClose: false);
			Report("用户不能意外关闭抓取浮层", hudCloseGuard);
			if (hudCloseGuard)
			{
				passed++;
			}

			total++;
			bool tempClean = Directory.GetFiles(folder, "*.tmp").Length == 0;
			Report("原子导出无临时文件残留", tempClean);
			if (tempClean)
			{
				passed++;
			}

			total++;
			bool semantics = !CaptureResult.Cancelled().IsSuccess
				&& !CaptureResult.Failed("x").IsSuccess
				&& new CaptureResult(CaptureResultStatus.Completed, null, false, false, false, false, null).IsSuccess;
			Report("成功 / 取消 / 失败结果语义", semantics);
			if (semantics)
			{
				passed++;
			}

			total++;
			HotkeySpec currentSpec = new HotkeySpec(HotkeyModifiers.Control | HotkeyModifiers.Shift, Keys.Z);
			HotkeySpec sameSpec = new HotkeySpec(HotkeyModifiers.Control | HotkeyModifiers.Shift | HotkeyModifiers.NoRepeat, Keys.Z);
			HotkeySpec changedSpec = new HotkeySpec(HotkeyModifiers.Control | HotkeyModifiers.Alt, Keys.Z);
			bool sameBinding = HotkeyManager.IsSameBinding(currentSpec, sameSpec)
				&& !HotkeyManager.IsSameBinding(currentSpec, changedSpec);
			Report("相同快捷键重复应用识别", sameBinding);
			if (sameBinding)
			{
				passed++;
			}

			total++;
			AppSettings classic = new AppSettings
			{
				ImageFormat = ImageFileFormat.Jpeg,
				TrimFixedBars = true,
				AdaptiveCapture = true,
				CloseToTray = true
			};
			classic.ApplyClassicMode();
			bool classicMode = classic.AutoOpen
				&& !classic.TrimFixedBars
				&& !classic.AdaptiveCapture
				&& !classic.CloseToTray
				&& classic.ImageFormat == ImageFileFormat.Png
				&& classic.CompatibilityIntervalMs == 200;
			Report("经典兼容模式设置", classicMode);
			if (classicMode)
			{
				passed++;
			}

			total++;
			AppSettings defaults = new AppSettings();
			bool systemOpenByDefault = defaults.AutoOpen;
			Report("默认保存后用系统看图程序打开", systemOpenByDefault);
			if (systemOpenByDefault)
			{
				passed++;
			}

			total++;
			AppSettings legacy = new AppSettings
			{
				SchemaVersion = 1,
				AutoOpen = false
			};
			legacy.Normalize();
			bool upgraded = legacy.SchemaVersion == AppSettings.CurrentSchemaVersion
				&& legacy.AutoOpen;
			Report("旧设置升级为系统看图打开", upgraded);
			if (upgraded)
			{
				passed++;
			}

			total++;
			AppSettings legacyPixels = new AppSettings
			{
				SchemaVersion = 2,
				MaxPixels = 30000000
			};
			legacyPixels.Normalize();
			bool pixelsMigrated = legacyPixels.MaxPixels == 60000000;
			Report("旧版 30MP 默认值迁移到 60MP", pixelsMigrated);
			if (pixelsMigrated)
			{
				passed++;
			}

			total++;
			AppSettings customPixels = new AppSettings
			{
				SchemaVersion = 2,
				MaxPixels = 45000000
			};
			customPixels.Normalize();
			bool customKept = customPixels.MaxPixels == 45000000;
			Report("用户自定义像素上限保持不变", customKept);
			if (customKept)
			{
				passed++;
			}

			total++;
			AppSettings newSchemaPixels = new AppSettings
			{
				SchemaVersion = AppSettings.CurrentSchemaVersion,
				MaxPixels = 30000000
			};
			newSchemaPixels.Normalize();
			bool deliberateKept = newSchemaPixels.MaxPixels == 30000000;
			Report("新版设置中主动选择的 30MP 不再迁移", deliberateKept);
			if (deliberateKept)
			{
				passed++;
			}

			total++;
			string? requestedPath = null;
			SystemFileOpener.TestOverride = path =>
			{
				requestedPath = path;
				return true;
			};
			try
			{
				bool opened = SystemFileOpener.TryOpen(Path.Combine(folder, "viewer.png"));
				bool opener = opened && requestedPath != null && requestedPath.EndsWith("viewer.png", StringComparison.OrdinalIgnoreCase);
				Report("调用系统默认看图程序", opener);
				if (opener)
				{
					passed++;
				}
			}
			finally
			{
				SystemFileOpener.TestOverride = null;
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("  FAIL：自检抛异常 " + ex);
		}
		finally
		{
			try
			{
				Directory.Delete(folder, recursive: true);
			}
			catch
			{
			}
		}
		Console.WriteLine();
		Console.WriteLine(passed == total ? $"全部通过：{passed}/{total}" : $"有失败：{passed}/{total} 通过");
		Environment.ExitCode = passed == total ? 0 : 1;
	}

	private static Bitmap CreateBitmap()
	{
		Bitmap bitmap = new Bitmap(64, 48, PixelFormat.Format32bppArgb);
		using Graphics graphics = Graphics.FromImage(bitmap);
		graphics.Clear(Color.FromArgb(25, 90, 160));
		using SolidBrush brush = new SolidBrush(Color.White);
		graphics.FillRectangle(brush, 8, 8, 48, 16);
		return bitmap;
	}

	private static bool CheckInvariantTimestamp(string folder)
	{
		CultureInfo previousCulture = CultureInfo.CurrentCulture;
		try
		{
			CultureInfo.CurrentCulture = new CultureInfo("ar-SA");
			using Bitmap bitmap = CreateBitmap();
			AppSettings settings = new AppSettings
			{
				ImageFormat = ImageFileFormat.Png,
				FileNamePrefix = "culture"
			};
			string path = CaptureStorage.Save(bitmap, settings, new DateTime(2026, 1, 2, 3, 4, 5, 0), folder);
			return Path.GetFileName(path).StartsWith("culture_20260102_030405_000.png", StringComparison.Ordinal);
		}
		finally
		{
			CultureInfo.CurrentCulture = previousCulture;
		}
	}

	private static bool CheckScrollGeometryGuard()
	{
		ScrollAccumulator accumulator = new ScrollAccumulator(trimFixedBars: false, maxPixels: 1000000L);
		accumulator.AddFirstFrame(CreateFrame(40, 30, 0));
		int originalRows = accumulator.Rows;
		bool normalFrameAccepted = accumulator.Push(CreateFrame(40, 30, 12), 12);
		int rowsAfterNormalFrame = accumulator.Rows;
		bool resizedFrameRejected = !accumulator.Push(CreateFrame(44, 30, 24), 12);
		return normalFrameAccepted
			&& rowsAfterNormalFrame == originalRows + 12
			&& resizedFrameRejected
			&& accumulator.GeometryChanged
			&& accumulator.GapDetected
			&& accumulator.Rows == rowsAfterNormalFrame;
	}

	private static ScreenFrame CreateFrame(int width, int height, int seed)
	{
		int[] pixels = new int[width * height];
		byte[] gray = new byte[width * height];
		for (int index = 0; index < pixels.Length; index++)
		{
			int value = (index + seed) & 0xFF;
			pixels[index] = Color.FromArgb(value, value, value).ToArgb();
			gray[index] = (byte)value;
		}
		return new ScreenFrame
		{
			Width = width,
			Height = height,
			Pixels = pixels,
			Gray = gray
		};
	}

	private static bool CheckHudClickRouting()
	{
		Rectangle bounds = new Rectangle(100, 100, 430, 72);
		nint data = Marshal.AllocHGlobal(32);
		try
		{
			Marshal.WriteInt32(data, 0, 140);
			Marshal.WriteInt32(data, 4, 120);
			bool insideRouted = RegionSelectorForm.ShouldRoutePointerToHud(true, bounds, data);
			Marshal.WriteInt32(data, 0, 40);
			Marshal.WriteInt32(data, 4, 40);
			bool outsideRouted = RegionSelectorForm.ShouldRoutePointerToHud(true, bounds, data);
			bool hiddenNotRouted = RegionSelectorForm.ShouldRoutePointerToHud(false, bounds, data);
			bool emptyNotRouted = RegionSelectorForm.ShouldRoutePointerToHud(true, Rectangle.Empty, data);
			bool nullDataNotRouted = RegionSelectorForm.ShouldRoutePointerToHud(true, bounds, IntPtr.Zero);
			return insideRouted
				&& !outsideRouted
				&& !hiddenNotRouted
				&& !emptyNotRouted
				&& !nullDataNotRouted;
		}
		finally
		{
			Marshal.FreeHGlobal(data);
		}
	}

	private static bool CheckHudLayout()
	{
		foreach (int dpi in new int[] { 96, 120, 144, 168, 192 })
		{
			CaptureHud.HudLayout layout = CaptureHud.CalculateLayout(dpi);
			Rectangle client = new Rectangle(Point.Empty, layout.Size);
			if (!client.Contains(layout.Title)
				|| !client.Contains(layout.Status)
				|| !client.Contains(layout.Cancel)
				|| !client.Contains(layout.Done)
				|| layout.Cancel.Right > layout.Done.Left
				|| layout.Done.Right > layout.Size.Width
				|| layout.Title.Right > layout.Cancel.Left)
			{
				return false;
			}
		}
		return true;
	}

        private static bool CheckGuideRender()
        {
                Rectangle selection = new Rectangle(100, 100, 400, 300);
                using CaptureGuide guide = new CaptureGuide(selection, 18, 13, 16, 8, 1f);
                return guide.FormCountForTest == 4 && guide.RenderForTest();
        }

	private static void Report(string name, bool passed)
	{
		Console.WriteLine("  " + (passed ? "PASS" : "FAIL") + "：" + name);
	}
}
