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
		ValidatePixelLimit(rect, maxPixels);
		int width = rect.Width;
		int height = rect.Height;
		lock (BufferGate)
		{
			Bitmap bitmap = EnsureBuffer(width, height);
			_bufferGraphics!.CopyFromScreen(rect.Left, rect.Top, 0, 0, rect.Size, CopyPixelOperation.SourceCopy);
			return DecodeBitmap(bitmap);
		}
	}

	internal static void GrabInto(Rectangle rect, long maxPixels, ScreenFrame target)
	{
		if (rect.Width <= 0 || rect.Height <= 0)
		{
			throw new ArgumentException("选区为空", nameof(rect));
		}
		ValidatePixelLimit(rect, maxPixels);
		int width = rect.Width;
		int height = rect.Height;
		int expected = width * height;
		if (target.Width != width
			|| target.Height != height
			|| target.Pixels.Length != expected
			|| target.Gray.Length != expected)
		{
			throw new ArgumentException("目标帧尺寸与选区不一致。", nameof(target));
		}
		lock (BufferGate)
		{
			Bitmap bitmap = EnsureBuffer(width, height);
			_bufferGraphics!.CopyFromScreen(rect.Left, rect.Top, 0, 0, rect.Size, CopyPixelOperation.SourceCopy);
			DecodeBitmapInto(bitmap, target);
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
		int length = width * height;
		ScreenFrame frame = new ScreenFrame
		{
			Width = width,
			Height = height,
			Pixels = GC.AllocateUninitializedArray<int>(length),
			Gray = GC.AllocateUninitializedArray<byte>(length)
		};
		DecodeBitmapInto(bitmap, frame);
		return frame;
	}

	internal static void DecodeBitmapInto(Bitmap bitmap, ScreenFrame frame)
	{
		int width = bitmap.Width;
		int height = bitmap.Height;
		int expected = width * height;
		if (frame.Width != width
			|| frame.Height != height
			|| frame.Pixels.Length != expected
			|| frame.Gray.Length != expected)
		{
			throw new ArgumentException("目标帧尺寸与位图不一致。", nameof(frame));
		}
		int[] pixels = frame.Pixels;
		byte[] gray = frame.Gray;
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
	}

	public static void ValidateSize(Rectangle rect, long maxPixels)
	{
		if (rect.Width <= 0 || rect.Height <= 0)
			throw new ArgumentException("选区为空", nameof(rect));
		ValidatePixelLimit(rect, maxPixels);
		long pixels = (long)rect.Width * (long)rect.Height;
		// 窄选区即使拼到最大行数，实际像素数也可能远小于用户设置的上限。
		long effectiveMaxPixels = Math.Min(Math.Max(1000000L, maxPixels), (long)rect.Width * ScrollAccumulator.MaxRowsHardLimit);
		long estimatedBytes = pixels * 24L + effectiveMaxPixels * 8L;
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

	private static void ValidatePixelLimit(Rectangle rect, long maxPixels)
	{
		long pixels = (long)rect.Width * (long)rect.Height;
		if (pixels > Math.Max(1000000L, maxPixels))
		{
			throw new InvalidOperationException($"选区为 {rect.Width}×{rect.Height}（{pixels:N0} 像素），超过当前上限 {maxPixels:N0} 像素。请缩小选区或在设置中提高上限。");
		}
	}

}
