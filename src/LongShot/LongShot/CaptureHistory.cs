using System;
using System.Collections.Generic;

namespace LongShot;

// 只保存用于更正固定行的像素。两个方向的坐标都相对首帧，
// 已覆盖范围内的往返只需恢复当前 Cursor，无需额外保存整帧。
internal sealed class CaptureHistory
{
	private sealed record Snapshot(int Position, int Left, ScreenFrame Frame);

	private const long Budget = 128L * 1024 * 1024;
	private readonly List<Snapshot> _above = new();
	private readonly List<Snapshot> _below = new();
	private long _bytes;
	private bool _exhausted;

	internal int Count => _above.Count + _below.Count;

	internal void Clear()
	{
		_above.Clear();
		_below.Clear();
		_bytes = 0;
		_exhausted = false;
	}

	internal void Record(ScreenFrame frame, int position, int left)
	{
		if (_exhausted) return;
		var side = position < 0 ? _above : _below;
		int anchor = side.Count > 1 ? side[^2].Position : 0;
		// 保留足以覆盖最小可滚动高度的关键帧。小步滚动复用自己拥有的数组。
		bool replace = side.Count > 0 && Math.Abs(position - anchor) <= 120;
		int[] pixels;
		if (replace && side[^1].Frame.Width == frame.Width)
		{
			pixels = side[^1].Frame.Pixels;
		}
		else
		{
			if (replace) _bytes -= side[^1].Frame.Pixels.LongLength * sizeof(int);
			_bytes += frame.Pixels.LongLength * sizeof(int);
			if (_bytes > Budget)
			{
				Clear();
				_exhausted = true;
				return;
			}
			pixels = GC.AllocateUninitializedArray<int>(frame.Pixels.Length);
		}
		frame.Pixels.CopyTo(pixels, 0);
		var saved = new Snapshot(position, left, new ScreenFrame
		{
			Width = frame.Width, Height = frame.Height, Pixels = pixels
		});
		if (replace) side[^1] = saved;
		else side.Add(saved);
	}

	internal bool TryReplay(ScrollAccumulator target, ScrollAccumulator original, int left, int right)
	{
		if (_exhausted || original.GapDetected || original.LimitReached) return false;
		foreach (var side in new[] { _above, _below })
		{
			foreach (var item in side)
			{
				ScreenFrame frame = item.Frame;
				int width = original.Width - left - right;
				int start = left - item.Left;
				if (start < 0 || start + width > frame.Width) return false;
				if (width != frame.Width)
				{
					int[] pixels = GC.AllocateUninitializedArray<int>(width * frame.Height);
					for (int y = 0; y < frame.Height; y++)
						Array.Copy(frame.Pixels, y * frame.Width + start, pixels, y * width, width);
					frame = new ScreenFrame { Width = width, Height = frame.Height, Pixels = pixels };
				}
				if (!target.Push(frame, item.Position - target.Cursor)) return false;
			}
		}
		return target.MinCursor == original.MinCursor && target.MaxCursor == original.MaxCursor
			&& target.RestoreCursor(original.Cursor);
	}
}
