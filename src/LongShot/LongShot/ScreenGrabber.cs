using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LongShot;

public static class ScreenGrabber
{
	public static ScreenFrame Grab(Rectangle rect)
	{
		return Grab(rect, 30000000L);
	}

	public static ScreenFrame Grab(Rectangle rect, long maxPixels)
	{
		if (rect.Width <= 0 || rect.Height <= 0)
		{
			throw new ArgumentException("选区为空", "rect");
		}
		ValidateSize(rect, maxPixels);
		int width = rect.Width;
		int height = rect.Height;
		int[] array = new int[width * height];
		byte[] array2 = new byte[width * height];
		using Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			graphics.CopyFromScreen(rect.Left, rect.Top, 0, 0, rect.Size, CopyPixelOperation.SourceCopy);
		}
		BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			int[] array3 = new int[width];
			for (int i = 0; i < height; i++)
			{
				Marshal.Copy(bitmapData.Scan0 + i * bitmapData.Stride, array3, 0, width);
				int num = i * width;
				for (int j = 0; j < width; j++)
				{
					int num2 = (array[num + j] = array3[j]);
					int num3 = num2 & 0xFF;
					int num4 = (num2 >> 8) & 0xFF;
					int num5 = (num2 >> 16) & 0xFF;
					array2[num + j] = (byte)((num5 * 299 + num4 * 587 + num3 * 114) / 1000);
				}
			}
		}
		finally
		{
			bitmap.UnlockBits(bitmapData);
		}
		return new ScreenFrame
		{
			Width = width,
			Height = height,
			Gray = array2,
			Pixels = array
		};
	}

	public static void ValidateSize(Rectangle rect, long maxPixels)
	{
		long pixels = (long)rect.Width * (long)rect.Height;
		if (pixels > Math.Max(1000000L, maxPixels))
		{
			throw new InvalidOperationException($"选区为 {rect.Width}×{rect.Height}（{pixels:N0} 像素），超过当前上限 {maxPixels:N0} 像素。请缩小选区或在设置中提高上限。");
		}
		long estimatedBytes = pixels * 10L;
		long availableBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
		if (availableBytes > 0)
		{
			long headroom = availableBytes - GC.GetTotalMemory(forceFullCollection: false);
			if (headroom > 0 && estimatedBytes > Math.Max(67108864L, headroom / 2))
			{
				throw new InvalidOperationException($"选区为 {rect.Width}×{rect.Height}，预计至少需要 {estimatedBytes / 1048576L} MB 临时内存，当前可用余量不足。请缩小选区或关闭其他占用内存的程序。");
			}
		}
	}

}
