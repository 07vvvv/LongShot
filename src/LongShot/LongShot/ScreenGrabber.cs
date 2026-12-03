using System;
using System.Drawing;
using System.Drawing.Imaging;

namespace LongShot;

public static class ScreenGrabber
{
	private static readonly object BufferGate = new object();

	private static Bitmap? _bufferBitmap;

	private static Graphics? _bufferGraphics;

	private static int _bufferWidth;

	private static int _bufferHeight;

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
		lock (BufferGate)
		{
			Bitmap bitmap = EnsureBuffer(width, height);
			_bufferGraphics!.CopyFromScreen(rect.Left, rect.Top, 0, 0, rect.Size, CopyPixelOperation.SourceCopy);
			return DecodeBitmap(bitmap);
		}
	}

	private static Bitmap EnsureBuffer(int width, int height)
	{
		if (_bufferBitmap != null && _bufferWidth == width && _bufferHeight == height)
		{
			return _bufferBitmap;
		}
		_bufferGraphics?.Dispose();
		_bufferBitmap?.Dispose();
		_bufferBitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
		_bufferGraphics = Graphics.FromImage(_bufferBitmap);
		_bufferWidth = width;
		_bufferHeight = height;
		return _bufferBitmap;
	}

	internal static ScreenFrame DecodeBitmap(Bitmap bitmap)
	{
		int width = bitmap.Width;
		int height = bitmap.Height;
		int[] pixels = new int[width * height];
		byte[] gray = new byte[width * height];
		BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			unsafe
			{
				fixed (int* destination = pixels)
				fixed (byte* luminance = gray)
				{
					for (int row = 0; row < height; row++)
					{
						int* source = (int*)((byte*)bitmapData.Scan0 + row * bitmapData.Stride);
						int offset = row * width;
						for (int column = 0; column < width; column++)
						{
							int color = source[column];
							destination[offset + column] = color;
							int blue = color & 0xFF;
							int green = (color >> 8) & 0xFF;
							int red = (color >> 16) & 0xFF;
							luminance[offset + column] = (byte)((red * 299 + green * 587 + blue * 114) / 1000);
						}
					}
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
			Gray = gray,
			Pixels = pixels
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
