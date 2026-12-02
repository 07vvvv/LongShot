using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LongShot;

internal static class AlignTestRunner
{
	public static void Run()
	{
		ProbeRunner.UseUtf8Console();
		Console.WriteLine("=== 框选坐标对齐自检 ===");
		Rectangle screen = SystemInformation.VirtualScreen;
		Console.WriteLine($"  虚拟屏 = {screen}");
		Console.WriteLine($"  主屏   = {Screen.PrimaryScreen?.Bounds}");
		using (RegionSelectorForm regionSelectorForm = new RegionSelectorForm())
		{
			Console.WriteLine((regionSelectorForm.Bounds == screen) ? $"  [窗口覆盖] PASS：选区窗口 {regionSelectorForm.Bounds.Size} 与虚拟屏一致" : $"  [窗口覆盖] FAIL：选区窗口 {regionSelectorForm.Bounds.Size} ≠ 虚拟屏 {screen.Size}");
		}
		Rectangle marker = new Rectangle(screen.Left + screen.Width / 2 - 150, screen.Top + screen.Height / 2 - 150, 300, 300);
		Form flag = new Form
		{
			FormBorderStyle = FormBorderStyle.None,
			StartPosition = FormStartPosition.Manual,
			Bounds = marker,
			BackColor = Color.FromArgb(255, 0, 255),
			TopMost = true,
			ShowInTaskbar = false
		};
		try
		{
			flag.Shown += async (object? _, EventArgs _) =>
			{
				CaptureNative.ForceTopmost(flag.Handle);
				flag.Refresh();
				await Task.Delay(700);
				Console.WriteLine($"  标记窗口 可见={flag.Visible} 置顶={flag.TopMost} 期望 {marker} 实际 {flag.Bounds}");
				try
				{
					ScreenFrame screenFrame = ScreenGrabber.Grab(screen);
					int num = int.MaxValue;
					int num2 = int.MaxValue;
					int num3 = -1;
					int num4 = -1;
					int num5 = 0;
					for (int i = 0; i < screenFrame.Height; i++)
					{
						for (int j = 0; j < screenFrame.Width; j++)
						{
							int num6 = screenFrame.Pixels[i * screenFrame.Width + j];
							int num7 = (num6 >> 16) & 0xFF;
							int num8 = (num6 >> 8) & 0xFF;
							int num9 = num6 & 0xFF;
							if (num7 > 200 && num8 < 60 && num9 > 200)
							{
								num5++;
								if (j < num)
								{
									num = j;
								}
								if (j > num3)
								{
									num3 = j;
								}
								if (i < num2)
								{
									num2 = i;
								}
								if (i > num4)
								{
									num4 = i;
								}
							}
						}
					}
					Console.WriteLine((num5 > 0) ? $"  全屏品红像素 {num5} 个，包围盒 X[{num},{num3}] Y[{num2},{num4}]" : "  全屏找不到品红像素 —— 标记窗口没画到屏幕上（被遮挡或未渲染）");
					try
					{
						using Bitmap bitmap = BuildBitmap(screenFrame);
						string text = Path.Combine(AppContext.BaseDirectory, "align-fullscreen.png");
						bitmap.Save(text, ImageFormat.Png);
						Console.WriteLine("  全屏抓帧已存：" + text);
					}
					catch (Exception ex)
					{
						Console.WriteLine("  全屏抓帧保存失败：" + ex.Message);
					}
					ScreenFrame screenFrame2 = ScreenGrabber.Grab(marker);
					int num10 = 0;
					long num11 = 0L;
					long num12 = 0L;
					long num13 = 0L;
					int[] pixels = screenFrame2.Pixels;
					foreach (int num14 in pixels)
					{
						int num15 = (num14 >> 16) & 0xFF;
						int num16 = (num14 >> 8) & 0xFF;
						int num17 = num14 & 0xFF;
						num11 += num15;
						num12 += num16;
						num13 += num17;
						if (num15 > 200 && num16 < 60 && num17 > 200)
						{
							num10++;
						}
					}
					int num18 = screenFrame2.Pixels.Length;
					double num19 = (double)num10 / (double)num18;
					Console.WriteLine($"  抓到的平均颜色 R={(double)num11 / (double)num18:F0} G={(double)num12 / (double)num18:F0} B={(double)num13 / (double)num18:F0}");
					Console.WriteLine((num19 > 0.9) ? $"  [坐标对齐] PASS：按屏幕坐标 {marker} 抓到的就是标记窗口（品红 {num19:P0}）" : $"  [坐标对齐] FAIL：抓到的不是标记窗口（品红只有 {num19:P0}）—— 框选范围与实际截图不一致");
				}
				catch (Exception ex2)
				{
					Console.WriteLine("  [坐标对齐] FAIL：抓屏抛异常 " + ex2.Message);
				}
				flag.Close();
			};
			Application.Run(flag);
		}
		finally
		{
			if (flag != null)
			{
				((IDisposable)flag).Dispose();
			}
		}
	}

	private static Bitmap BuildBitmap(ScreenFrame frame)
	{
		Bitmap bitmap = new Bitmap(frame.Width, frame.Height, PixelFormat.Format32bppArgb);
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, frame.Width, frame.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
		try
		{
			int[] row = new int[frame.Width];
			for (int y = 0; y < frame.Height; y++)
			{
				Array.Copy(frame.Pixels, y * frame.Width, row, 0, frame.Width);
				Marshal.Copy(row, 0, data.Scan0 + y * data.Stride, frame.Width);
			}
		}
		finally
		{
			bitmap.UnlockBits(data);
		}
		return bitmap;
	}
}
