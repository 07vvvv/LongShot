using System;
using System.Collections.Generic;

namespace LongShot;

// 浅色悬停背景和右侧小浮钮会改变整行的哈希。先用短段的字形找候选，
// 再核对候选的全部正文，不能只凭局部文字或滚轮方向接受位移。
internal static class PaintedText
{
	internal static bool TryShift(ScreenFrame a, ScreenFrame b, int left, int width, int top, int bottom, int[] exactRows, out int shift)
	{
		shift = 0;
		int h = a.Height, stride = a.Width, end = h - bottom;
		if (width < 64 || end-top < 48 || a.Pixels.Length != h*stride || b.Pixels.Length != h*stride)
			return false;
		int[] votes = new int[2*h];
		var rows = new Dictionary<ulong,int>(end-top);
		int step = Math.Max(48,width/12);
		// Dark ink first. If the overlap only contains pale text above
		// a composer, reuse the row index and try a lighter threshold.
		for (int threshold = 128; threshold <= (bottom > 0 ? 192 : 128); threshold += 64)
		{
			if (threshold != 128) Array.Clear(votes);
			for (int x = 0; x+32 <= width; x += step)
			{
				int length = Math.Min(width-x,64);
				ulong Key(ScreenFrame f, int y)
				{
					int i = y*stride+left+x;
					ulong key = 0;
					for (int k = 0; k < length; k++) key = (key<<1) | (f.Gray[i+k] >= threshold ? 1u : 0u);
					return key;
				}
				rows.Clear();
				for (int y = top; y < end; y++)
				{
					ulong key = Key(a,y);
					if (!rows.TryAdd(key,y)) rows[key] = -1;
				}
				for (int y = top; y < end; y++)
				{
					if (!rows.TryGetValue(Key(b,y),out int src) || src < 0 || src == y) continue;
					votes[h+src-y]++;
				}
			}
			int limit = end-top-20;
			for (int d = -limit; d <= limit; d++)
			{
				// Low-contrast status text can be entirely above the binary
				// threshold. The exact pass has already verified distinct rows.
				int overlap = end-top-Math.Abs(d);
				bool strong = votes[h+d] >= 5 || exactRows[h+d] >= 5;
				if (!strong && (bottom == 0 || overlap < 64 || exactRows[h+d] < 2)) continue;
				var check = new Check(width,overlap,top>0,bottom>0);
				for (int n = 0; n < overlap; n++)
				{
					int i = (top+Math.Max(0,d)+n)*stride+left;
					int j = (top+Math.Max(0,-d)+n)*stride+left;
					if (!check.Row(a.Pixels.AsSpan(i,width),b.Pixels.AsSpan(j,width),n)) break;
				}
				if ((!strong || !check.Confirmed) &&
					(bottom == 0 || overlap < 64 || !MatchesShadedRows(a,b,left,width,top,d,overlap))) continue;
				if (shift != 0) { shift = 0; return false; }
				shift = d;
			}
			if (shift != 0) return true;
		}

		// A repaint with no translation should not cause the next comparison
		// to use an increasingly stale reference. Never use this to extend
		// the image, or in place of a non-zero verified displacement.
		if (end-top < 112 || top+bottom == 0) return false;
		var still = new Check(width,end-top,top>0,bottom>0,stationary:true);
		for (int y=top; y<end; y++)
		{
			int i = y*stride+left;
			if (!still.Row(a.Pixels.AsSpan(i,width),b.Pixels.AsSpan(i,width),y-top)) return false;
		}
		return still.Confirmed && still.TextRows >= 28;
	}

	// In a narrow selection the only common text may lie entirely under a
	// light shadow. Compare the complete overlap including both edges here.
	// A candidate must still have distinct row votes and translated detail.
	private static bool MatchesShadedRows(ScreenFrame a, ScreenFrame b, int left, int width, int top, int shift, int overlap)
	{
		int i = (top+Math.Max(0,shift))*a.Width+left, j = (top+Math.Max(0,-shift))*a.Width+left;
		int rows = 0;
		for (int n=0; n<overlap; n++, i+=a.Width, j+=a.Width)
		{
			int translated = 0;
			for (int x=0; x<width; x++)
			{
				int v = b.Gray[j+x];
				if (Math.Abs(a.Gray[i+x]-v) > 4) return false;
				if (Math.Abs(a.Gray[j+x]-v) >= 24) translated++;
			}
			if (translated >= 6) rows++;
		}
		return rows >= 3;
	}

	internal static bool WithinTint(int a, int b, int limit) =>
		Math.Abs(((a>>8)&255)-((b>>8)&255)) <= limit
		&& Math.Abs(((a>>16)&255)-((b>>16)&255)) <= limit
		&& Math.Abs((a&255)-(b&255)) <= limit;

	// Firefox may switch between subpixel and grayscale text during a wheel
	// gesture. Opposing red/blue fringes can then differ substantially while
	// the green channel, at the centre of the stroke, barely changes.
	private static bool SimilarPaint(int a, int b)
	{
		int g = ((a>>8)&255)-((b>>8)&255);
		if (Math.Abs(g)>24) return false;
		int r = ((a>>16)&255)-((b>>16)&255), blue = (a&255)-(b&255);
		return (Math.Abs(r)<=14 && Math.Abs(blue)<=14)
			|| Math.Max(Math.Abs(r-g), Math.Abs(blue-g)) > 20;
	}

	internal struct Check(int width, int overlap, bool hasTop, bool hasBottom, bool stationary=false, bool revisit=false)
	{
		private int _checked, _text, _changes;
		private int _firstEdit = -1;
		private int _firstStable = -1, _lastStable, _stable, _wide, _partial;
		public readonly int TextRows => _text;
		// A short overlap may only contain two lines above a streaming reply.
		// Require matching glyphs at separated heights or across a wide
		// line. Ignore only a one-level paint rounding difference here.
		private readonly bool FooterEdit => hasBottom && width >= 112 && overlap >= 80
			&& _firstEdit >= overlap/2 && _stable >= 12;
		private readonly bool StableAboveFooter => FooterEdit && _firstEdit >= overlap*3/5
			&& (_lastStable-_firstStable >= 23 || _wide*2 >= _stable);
		public readonly bool Confirmed => _checked == overlap && _text >= 5 && _changes <= width*overlap/14
			&& (_firstEdit < 0 || StableAboveFooter
				|| (FooterEdit && _partial >= 8 && _changes <= width*overlap/160)
				|| (overlap >= 112 && (width >= 180 && _text >= 28 || width >= 112 && _text >= 40)));

		internal bool Row(ReadOnlySpan<int> oldRow, ReadOnlySpan<int> newRow, int n)
		{
			int guard = Math.Min(8,overlap/6);
			// A translucent shadow above a composer affects the last text line
			// even when the solid edge has been identified correctly.
			int lowerGuard = Math.Max(guard,Math.Min(20,overlap/3));
			if ((hasTop && n < guard) || (hasBottom && n >= overlap-lowerGuard)
				|| (revisit && overlap >= 160 && n < 16))
			{
				_checked++;
				return true;
			}
			int right = width-Math.Min(80,width/6);
			int lo = 255, hi = 0;
			bool edited = false, stable = _firstEdit < 0;
			int firstInk = -1, lastInk = -1, ink = 0;
			for (int x = 0; x < width; x++)
			{
				int oldPixel = oldRow[x], newPixel = newRow[x];
				if (stable && oldPixel != newPixel && !WithinTint(oldPixel,newPixel,1))
					stable = false;
				if (oldPixel != newPixel && !SimilarPaint(oldPixel,newPixel))
				{
					// A running command can turn into a completed one during
					// a scroll. Compare only unchanged strokes for support.
					if (x < right)
					{
						if (_firstEdit < 0) _firstEdit = n;
						int limit = StableAboveFooter || (stationary && hasBottom && _firstEdit >= overlap*3/4)
							? Math.Min(44,overlap/4) : FooterEdit ? 16 : Math.Min(22,overlap/8);
						if (n-_firstEdit >= limit) return false;
						edited = true;
					}
					_changes++;
				}
				if (x >= right) continue;
				int value = (newPixel>>8)&255;
				if ((stable || oldPixel == newPixel) && Math.Abs(value-((newRow[0]>>8)&255)) >= 64)
				{
					if (ink++ == 0) firstInk = x;
					lastInk = x;
				}
				lo = Math.Min(lo,value);
				hi = Math.Max(hi,value);
			}
			_checked++;
			bool wide = ink >= 12 && lastInk-firstInk >= 96;
			if (edited && wide) _partial++;
			if (!edited && hi-lo >= 64)
			{
				_text++;
				if (stable)
				{
					if (_stable++ == 0) _firstStable = n;
					_lastStable = n;
					if (wide) _wide++;
				}
			}
			return true;
		}
	}
}
