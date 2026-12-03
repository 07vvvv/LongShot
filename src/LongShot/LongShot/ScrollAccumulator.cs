using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LongShot;

public sealed class ScrollAccumulator
{
	private readonly List<int[]> _headBlocks = new List<int[]>();

	private readonly List<int[]> _tailBlocks = new List<int[]>();

	private int[] _first = Array.Empty<int>();

	private readonly bool _trimFixedBars;

	private readonly long _maxPixels;

	private int _fixedTop;

	private int _fixedBottom;

	private bool _trimApplied;

	private int _sourceWidth;

	private int _sourceHeight;

	private const int MaxRowsHardLimit = 60000;

	public int Width { get; private set; }

	public int Height { get; private set; }

	public int Cursor { get; private set; }

	public int MinCursor { get; private set; }

	public int MaxCursor { get; private set; }

	public int Segments { get; private set; }

	public int Rows { get; private set; }

	public bool HasContent => _first.Length != 0;

	public bool LimitReached { get; private set; }

	public bool OverlapLost { get; private set; }

	public bool GapDetected { get; private set; }

	public bool GeometryChanged { get; private set; }

	public int MissingRows { get; private set; }

	private long RowLimit => Math.Min(MaxRowsHardLimit, Math.Max(1000L, _maxPixels / (long)Math.Max(1, Width)));

	internal long RemainingRows => HasContent ? Math.Max(0L, RowLimit - Rows) : 0L;

	public ScrollAccumulator()
		: this(trimFixedBars: true, 30000000L)
	{
	}

	public ScrollAccumulator(bool trimFixedBars, long maxPixels)
	{
		_trimFixedBars = trimFixedBars;
		_maxPixels = Math.Max(1000000L, maxPixels);
	}

	public void AddFirstFrame(ScreenFrame frame)
	{
		if (frame.Width <= 0 || frame.Height <= 0)
		{
			throw new ArgumentException("首帧尺寸无效。", nameof(frame));
		}
		if (frame.Pixels.Length != (long)frame.Width * frame.Height)
		{
			throw new ArgumentException("首帧像素数据长度与尺寸不一致。", nameof(frame));
		}
		if ((long)frame.Width * (long)frame.Height > _maxPixels)
		{
			LimitReached = true;
			throw new InvalidOperationException("首帧超过像素上限。");
		}
		_headBlocks.Clear();
		_tailBlocks.Clear();
		_first = frame.Pixels;
		Width = frame.Width;
		Height = frame.Height;
		_sourceWidth = frame.Width;
		_sourceHeight = frame.Height;
		int num = (MaxCursor = 0);
		int cursor = (MinCursor = num);
		Cursor = cursor;
		Segments = 1;
		Rows = Height;
		_trimApplied = false;
		_fixedTop = 0;
		_fixedBottom = 0;
		GapDetected = false;
		GeometryChanged = false;
		LimitReached = false;
		MissingRows = 0;
		OverlapLost = false;
	}

	public bool Push(ScreenFrame frame, int dh)
	{
		return Push(frame, dh, 0, 0);
	}

	public bool Push(ScreenFrame frame, int dh, int fixedTopRows, int fixedBottomRows)
	{
		if (!HasContent)
		{
			AddFirstFrame(frame);
			return true;
		}
		if (GapDetected)
		{
			return false;
		}
		if (frame.Width != _sourceWidth || frame.Height != _sourceHeight)
		{
			GeometryChanged = true;
			MarkIncomplete();
			return false;
		}
		if (frame.Pixels.Length != (long)frame.Width * frame.Height)
		{
			GeometryChanged = true;
			MarkIncomplete();
			return false;
		}
		if (dh == 0)
		{
			return false;
		}
		int num = Cursor + dh;
		bool result = false;
		int width = frame.Width;
		if (_trimFixedBars && !_trimApplied)
		{
			ApplyFixedInsets(Math.Max(0, fixedTopRows), Math.Max(0, fixedBottomRows));
		}
		int contentTop = _trimApplied ? _fixedTop : 0;
		int contentBottom = frame.Height - (_trimApplied ? _fixedBottom : 0);
		int contentHeight = contentBottom - contentTop;
		if (contentHeight <= 0)
		{
			return false;
		}
		if (num > MaxCursor)
		{
			int num2 = num - MaxCursor;
			if (num2 > contentHeight)
			{
				MarkIncomplete(num2 - contentHeight);
				return false;
			}
			int startRow = contentBottom - num2;
			if (startRow < contentTop)
			{
				MarkIncomplete(num2 - contentHeight);
				return false;
			}
			if (Rows + num2 > RowLimit)
			{
				LimitReached = true;
				return false;
			}
			_tailBlocks.Add(frame.Pixels.AsSpan(startRow * width, num2 * width).ToArray());
			MaxCursor += num2;
			Rows += num2;
			Segments++;
			result = true;
		}
		else if (num < MinCursor)
		{
			int num3 = MinCursor - num;
			if (num3 > contentHeight)
			{
				MarkIncomplete(num3 - contentHeight);
				return false;
			}
			if (contentTop + num3 > contentBottom)
			{
				MarkIncomplete(num3 - contentHeight);
				return false;
			}
			if (Rows + num3 > RowLimit)
			{
				LimitReached = true;
				return false;
			}
			_headBlocks.Add(frame.Pixels.AsSpan(contentTop * width, num3 * width).ToArray());
			MinCursor -= num3;
			Rows += num3;
			Segments++;
			result = true;
		}
		Cursor = num;
		return result;
	}

	internal void MarkIncomplete(int missingRows = 0)
	{
		GapDetected = true;
		OverlapLost = true;
		if (missingRows > 0)
		{
			MissingRows = Math.Max(MissingRows, missingRows);
		}
	}

	private void ApplyFixedInsets(int top, int bottom)
	{
		_trimApplied = true;
		if (top <= 0 && bottom <= 0)
		{
			return;
		}
		if (top + bottom >= Height - 1)
		{
			top = 0;
			bottom = 0;
			return;
		}
		int newHeight = Height - top - bottom;
		int[] trimmed = new int[Width * newHeight];
		for (int row = 0; row < newHeight; row++)
		{
			Array.Copy(_first, (top + row) * Width, trimmed, row * Width, Width);
		}
		_first = trimmed;
		Height = newHeight;
		Rows = newHeight;
		_fixedTop = top;
		_fixedBottom = bottom;
	}

	public void ResetBaseline()
	{
		Cursor = MaxCursor;
	}

	internal void Reset()
	{
		_headBlocks.Clear();
		_tailBlocks.Clear();
		_first = Array.Empty<int>();
		Width = 0;
		Height = 0;
		_sourceWidth = 0;
		_sourceHeight = 0;
		Cursor = 0;
		MinCursor = 0;
		MaxCursor = 0;
		Segments = 0;
		Rows = 0;
		LimitReached = false;
		OverlapLost = false;
		GapDetected = false;
		GeometryChanged = false;
		MissingRows = 0;
		_trimApplied = false;
		_fixedTop = 0;
		_fixedBottom = 0;
	}

	public Bitmap BuildBitmap()
	{
		if (!HasContent || Rows <= 0)
		{
			throw new InvalidOperationException("还没有任何内容");
		}
		if (Width <= 0 || Height <= 0 || _first.Length != (long)Width * Height)
		{
			throw new InvalidOperationException("拼接数据尺寸不一致，本次未导出。");
		}
		long storedRows = Height;
		foreach (int[] block in _headBlocks)
		{
			ValidateBlock(block);
		}
		foreach (int[] block in _tailBlocks)
		{
			ValidateBlock(block);
		}
		if (storedRows != Rows)
		{
			throw new InvalidOperationException("拼接数据行数不一致，本次未导出。");
		}
		Bitmap bitmap = new Bitmap(Width, Rows, PixelFormat.Format32bppArgb);
		BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, Width, Rows), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
		try
		{
			int y = 0;
			for (int num = _headBlocks.Count - 1; num >= 0; num--)
			{
				WriteBlock(bitmapData, _headBlocks[num], ref y);
			}
			WriteBlock(bitmapData, _first, ref y);
			foreach (int[] tailBlock in _tailBlocks)
			{
				WriteBlock(bitmapData, tailBlock, ref y);
			}
		}
		finally
		{
			bitmap.UnlockBits(bitmapData);
		}
		return bitmap;

		void ValidateBlock(int[] block)
		{
			if (block.Length == 0 || block.Length % Width != 0)
			{
				throw new InvalidOperationException("拼接数据块尺寸不一致，本次未导出。");
			}
			storedRows += block.Length / Width;
		}
	}

	private void WriteBlock(BitmapData data, int[] block, ref int y)
	{
		int[] array = new int[Width];
		int num = block.Length / Width;
		int num2 = 0;
		while (num2 < num && y < Rows)
		{
			Array.Copy(block, num2 * Width, array, 0, Width);
			Marshal.Copy(array, 0, data.Scan0 + y * data.Stride, Width);
			num2++;
			y++;
		}
	}
}
