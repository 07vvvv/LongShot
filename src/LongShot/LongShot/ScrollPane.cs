using System;
using System.Collections.Generic;

namespace LongShot;

// A stationary panel may be wider than the moving document. Locate the document
// from both frames, then require the SAME pixel translation throughout its overlap.
internal sealed record ScrollPane(int Left, int Right, int Top, int Bottom, int Width,
	int DividerStart, int DividerWidth)
{
	// 首次滚动就跨过整屏时，重复列表的标题和背景可能对齐，但行内的编号、正文不同。
	// 只检查同一位置确实变化的像素，静止面板不参与判断。
	internal static bool HasConflictingText(ScreenFrame previous, ScreenFrame next, int shift)
	{
		int w = previous.Width, h = previous.Height, distance = Math.Abs(shift);
		if (distance == 0 || distance >= h || next.Width != w || next.Height != h) return false;
		var before = shift > 0 ? previous.Gray : next.Gray;
		var after = shift > 0 ? next.Gray : previous.Gray;
		int conflicts = 0, first = -1;
		for (int y = 0; y < h - distance; y++)
		{
			int offset = y * w, source = offset + distance * w;
			if (before.AsSpan(offset,w).SequenceEqual(after.AsSpan(offset,w))) continue;
			int agree = 0, differ = 0;
			for (int x = 0; x < w; x++)
			{
				int value = after[offset + x];
				if (Math.Abs(before[offset + x] - value) <= 36) continue;
				int delta = Math.Abs(before[source + x] - value);
				if (delta <= 1) agree++;
				if (delta > 40) differ++;
			}
			if (agree < 10 || differ < 3 || agree < differ) continue;
			if (first < 0) first = y;
			if (++conflicts >= 6 && y - first >= 24) return true;
		}
		return false;
	}

	// An animated status line between two static areas can suggest a tiny
	// initial scroll. A translated glyph has to reappear at its new location.
	internal static bool IsLocalRepaint(ScreenFrame a, ScreenFrame b, int shift, int top, int bottom)
	{
		int w = a.Width, h = a.Height;
		if (top <= 0 || bottom <= 0 || top + bottom < h/2 || Math.Abs(shift) > 16) return false;
		int active = 0, run = 0, support = 0;
		for (int y = top; y < h-bottom; y++)
		{
			int changed = 0, agree = 0;
			for (int x = 0; x < w; x++)
			{
				int i = y*w+x;
				if (Math.Abs(a.Gray[i]-b.Gray[i]) < 16) continue;
				changed++;
				if (y+shift >= top && y+shift < h-bottom && Math.Abs(a.Gray[i+shift*w]-b.Gray[i]) <= 2
					&& Math.Abs(b.Gray[i]-b.Gray[y*w]) >= 20) agree++;
			}
			if (changed < 4) { run = 0; continue; }
			if (++run >= 24 || ++active > 36 || (agree >= 5 && ++support >= 3)) return false;
		}
		return true;
	}

	internal static ScrollPane? Detect(ScreenFrame a, ScreenFrame b)
	{
		int w = a.Width, h = a.Height;
		if (w < 140 || h < 120 || w != b.Width || h != b.Height) return null;
		var moving = new bool[w];
		var activity = new int[h];
		int x0 = w, x1 = -1, y0 = h, y1 = -1;
		int anchorLeft = 0, anchorRight = 0, anchorY = 0, longest = 0;
		for (int y = 0; y < h; y++)
		{
			int i = y * w;
			if (a.Gray.AsSpan(i, w).SequenceEqual(b.Gray.AsSpan(i, w))) continue;
			int changes = 0, first = w, last = -1, run = -1;
			for (int x = 0; x < w; x++)
			{
				if (Math.Abs(a.Gray[i+x] - b.Gray[i+x]) < 5) continue;
				// A scrollbar thumb and a changing header counter can both move.
				// Track wider runs of changed text separately from those islands.
				if (run < 0 || x - last > 16) run = x;
				if (x - run > longest)
				{
					longest = x - run;
					anchorLeft = run;
					anchorRight = x;
					anchorY = y;
				}
				moving[x] = true;
				first = Math.Min(x, first);
				last = x;
				changes++;
			}
			// A blinking caret outside the document must not expand the moving region.
			if (changes < 3) continue;
			activity[y] = changes;
			x0 = Math.Min(first, x0);
			x1 = Math.Max(last, x1);
			y0 = Math.Min(y, y0);
			y1 = y;
		}
		if (x1-x0 < 3 || y1-y0 < 40) return null;
		// 等高列表恰好整行滚动时，可能只有几列编号改变。
		if (x1-x0 < 36)
		{
			int active = 0;
			foreach (int count in activity) if (count >= 3) active++;
			if (active < 12) return null;
		}

		// Search outwards from the moving pixels, not inwards from the desktop.
		// This avoids stopping at a separator inside a stack of fixed panels.
		int Edge(int from, int limit, int step, int lo, int hi, bool vertical, bool shadow = false)
		{
			for (int p = from; p != limit; p += step)
			{
				int hits = 0, faint = 0, samples = 0, soft = 0, longestSoft = 0;
				for (int k = lo; k <= hi; k += Math.Max(1, (hi-lo)/80))
				{
					int i = vertical ? k*w+p : p*w+k;
					int j = i + (vertical ? step : step*w);
					if (a.Gray[j] == b.Gray[j])
					{
						int contrast = Math.Min(Math.Abs(a.Gray[j]-a.Gray[i]), Math.Abs(b.Gray[j]-b.Gray[i]));
						if (contrast >= 6) hits++;
						if (contrast >= 1) faint++;
						if (shadow && contrast is >= 1 and <= 4 && a.Gray[i] == b.Gray[i])
							longestSoft = Math.Max(longestSoft,++soft);
						else soft = 0;
					}
					else soft = 0;
					samples++;
				}
				// Subtle input-box shadows require a nearly continuous boundary.
				if (hits*4 >= samples*3 || (!vertical && faint*10 >= samples*9)
					|| (shadow && longestSoft >= 24 && longestSoft*4 >= samples)) return Math.Abs(p-limit);
			}
			return 0;
		}

		ScrollPane? pane = Locate();
		if (pane != null || longest < 3) return pane;

		// A wheel event can also repaint text outside the scrolling viewport.
		// Search again from a wide line of moving content, then validate every
		// row in the resulting overlap before trusting any of these boundaries.
		int radius = Math.Min(48, h / 10);
		// 两个输入框之间可能露出几行滚动内容。用一段连续正文定位，
		// 避免只按单行宽度把这个窄缝误判为整个滚动窗口。
		int sum = 0, high = 0, center = anchorY;
		for (int y = 0; y < h; y++)
		{
			sum += Math.Min(10,activity[y]);
			if (y >= radius) sum -= Math.Min(10,activity[y-radius]);
			if (sum > high) { high = sum; center = y-radius/2; }
		}
		if (Math.Abs(center-anchorY) > radius && activity[anchorY] > 0)
		{
			int peak = 0;
			for (int y = Math.Max(0,center-radius/2); y <= Math.Min(h-1,center+radius/2); y++)
			{
				if (activity[y] <= peak) continue;
				peak = activity[y];
				anchorY = y;
			}
			// Even on the densest line, repainting can extend to an unrelated
			// sidebar. Keep the longest continuous run, not the bounding box.
			int i = anchorY*w;
			int start = -1, previous = -1, length = -1;
			for (int x = 0; x < w; x++)
			{
				if (Math.Abs(a.Gray[i+x]-b.Gray[i+x]) < 5) continue;
				if (start < 0 || x-previous > 16) start = x;
				previous = x;
				if (x-start <= length) continue;
				length = x-start;
				anchorLeft = start;
				anchorRight = x;
			}
		}
		x0 = anchorLeft;
		x1 = anchorRight;
		y0 = Math.Max(0,anchorY - radius);
		y1 = Math.Min(h-1,anchorY + radius);
		pane = Locate(true,fullHeight:true) ?? Locate(true);
		if (pane != null) return pane;

		// A tooltip can have more changed pixels than a narrow document. Use
		// translated glyphs to choose a second search area. Only TryShift can
		// approve the resulting pane and displacement.
		if (!TryMotionAnchor(a,b,out x0,out x1,out anchorY)) return null;
		return Locate(true,fullHeight:true);

		ScrollPane? Locate(bool anchored = false, bool fullHeight = false)
		{
			int inset = anchored ? Math.Min(14,(x1-x0)/4) : 0;
			// A code card may have the same vertical edge for a hundred rows.
			// Recheck against the entire viewport before trusting that edge.
			int fromY = fullHeight ? 0 : y0, toY = fullHeight ? h-1 : y1;
			int left = Edge(x0+inset,0,-1,fromY,toY,true), right = Edge(x1-inset,w-1,1,fromY,toY,true);
			int top = Edge(anchored ? anchorY : y0,0,-1,x0,x1,false);
			int bottom = fullHeight
				? Edge(anchorY,h-1,1,left,w-right-1,false,true)
				: Edge(anchored ? anchorY : y1,h-1,1,x0,x1,false);
			if (anchored && top == 0 && anchorY > 20)
			{
				// 没有分隔线的白色标题栏。要求正文之前确有一段静止文字，
				// 不将没有标题的页面开头的段落留白当成固定栏。
				int still = 0;
				for (int y = 0; y <= anchorY; y++)
				{
					int i = y*w, changed = 0, ink = 0;
					for (int x = left; x < w-right-Math.Min(70,(w-left-right)/6); x += 2)
					{
						if (Math.Abs(a.Gray[i+x]-b.Gray[i+x]) >= 5) changed++;
						else if (a.Gray[i+x] < 160) ink++;
					}
					if (changed >= 5)
					{
						if (still >= 6 && y >= 20) top = y;
						break;
					}
					if (changed > 0) break;
					if (ink >= 5) still++;
				}
			}
						if (anchored && (h - top - bottom < 64 || left + right + top + bottom == 0)) return null;
			int divider = 0, span = 0;
			// An internal panel must have two solid vertical rules and motion on both sides.
			for (int x = x0+1; x < x1; x++)
			{
				if (moving[x]) continue;
				int start = x;
				while (x < x1 && !moving[x]) x++;
				if (x-start < 24) continue;
				int l = -1, r = -1;
				for (int p = start; p < x; p++)
				{
					int color = a.Gray[top*w+p], n = 0;
					for (int y = top; y < h-bottom; y++)
					{
						int i = y*w+p;
						if (a.Gray[i]==color && b.Gray[i]==color && Math.Abs(color-a.Gray[i-1])>=12
							&& Math.Abs(color-a.Gray[i+1])>=12) n++;
					}
					if (n*10 < (h-top-bottom)*9) continue;
					if (l < 0) l = p;
					r = p;
				}
				if (l >= left && r < w-right && r-l >= 23) { divider = l-left; span = r-l+1; break; }
			}
			// A selection cropped to just the document also benefits from exact
			// relocation. It has no fixed bands to exclude.
			var pane = new ScrollPane(left,right,top,bottom,w-left-right,divider,span);
			bool found = pane.TryShift(a,b,out int shift, allowRepaint: anchored || (left+right > 0 && top+bottom > 0 && x1-x0 < 36));
			return found && shift != 0 ? pane : null;
		}
	}

	private static bool TryMotionAnchor(ScreenFrame a, ScreenFrame b, out int left, out int right, out int center)
	{
		int w = a.Width, h = a.Height;
		left = w;
		right = -1;
		center = 0;
		const int span = 32;
		int step = Math.Max(span/2, w/36);
		var rows = new Dictionary<int,int>(h);
		var votes = new (int Count, int Left, int Right, long SumY)[2*h];
		int best = h;
		for (int x = 0; x <= w-span; x+=step)
		{
			int Key(byte[] gray, int y)
			{
				int offset = y*w+x;
				int hash = 17;
				for (int k=0; k<span; k+=2) hash = unchecked(hash*31+gray[offset+k]);
				return hash;
			}
			rows.Clear();
			for (int y=0; y<h; y++)
			{
				int key = Key(a.Gray,y);
				if (!rows.TryAdd(key,y)) rows[key] = -1;
			}
			for (int y=0; y<h; y++)
			{
				if (!rows.TryGetValue(Key(b.Gray,y),out int src) || src < 0 || src == y
					|| !a.Gray.AsSpan(src*w+x,span).SequenceEqual(b.Gray.AsSpan(y*w+x,span))) continue;
				int key = h+src-y;
				ref var vote = ref votes[key];
				if (vote.Count++ == 0) vote.Left = x;
				vote.Right = x+span-1;
				vote.SumY += src+y;
				if (vote.Count > votes[best].Count) best = key;
			}
		}
		var match = votes[best];
		if (match.Count < 5) return false;
		left = match.Left;
		right = match.Right;
		center = (int)(match.SumY/(2*match.Count));
		return true;
	}

	internal bool TryShift(ScreenFrame a, ScreenFrame b, out int shift, bool allowRepaint = true)
	{
		shift = 0;
		int stride = a.Width, end = a.Height-Bottom;
		if (stride != b.Width || a.Height != b.Height || (stride != Width && stride != Width+Left+Right)) return false;
		int offset = stride == Width ? 0 : Left;
		int first = DividerWidth == 0 ? Width : DividerStart;
		int second = first+DividerWidth;
		bool Same(int src, int dst)
		{
			int i = src*stride+offset, j = dst*stride+offset;
			return a.Gray.AsSpan(i,first).SequenceEqual(b.Gray.AsSpan(j,first))
				&& (second == Width || a.Gray.AsSpan(i+second,Width-second).SequenceEqual(b.Gray.AsSpan(j+second,Width-second)));
		}
		int Key(byte[] pixels, int y)
		{
			int k = 17, row = y*stride+offset;
			for (int x = 0; x < first; x+=2) k = unchecked(k*31+pixels[row+x]);
			for (int x = second; x < Width; x+=2) k = unchecked(k*31+pixels[row+x]);
			return k;
		}
		int start = Top;
		while (start < end && Same(start,start)) start++;
		if (start == end) return true;
		var rows = new Dictionary<int,int>();
		for (int y = Top; y < end; y++)
		{
			int key = Key(a.Gray,y);
			if (!rows.TryAdd(key,y)) rows[key] = -1;
		}
		int[] counts = new int[2*a.Height];
		for (int y = Top; y < end; y++)
		{
			if (!rows.TryGetValue(Key(b.Gray,y),out int src) || src < 0 || src == y || !Same(src,y)) continue;
			counts[a.Height+src-y]++;
		}
		// Repeated cards can give a wrong offset more row votes than the true
		// one. Only accept a unique candidate matching the entire overlap.
		int limit = end - Top - 20;
		for (int d = -limit; d <= limit; d++)
		{
			int evidence = counts[a.Height+d];
			if (evidence < 2 || (evidence < 5 && end - Top - Math.Abs(d) < 64)) continue;
			bool matches = true;
			for (int y = Top+Math.Max(0,-d); y < end-Math.Max(0,d); y++)
				if (!Same(y+d,y)) { matches = false; break; }
			if (!matches) continue;
			if (shift != 0) return false;
			shift = d;
		}
		if (shift != 0) return true;
		return allowRepaint && DividerWidth == 0
			&& PaintedText.TryShift(a,b,offset,Width,Top,Bottom,counts,out shift);
	}
}
