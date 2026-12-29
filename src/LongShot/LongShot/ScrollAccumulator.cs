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

	private int _cropLeft;

	private int _cropRight;

	private bool _fillColumns;

	private int _fillArgb = unchecked((int)0xFFFFFFFF);

	private int[] _fixedTopBand = Array.Empty<int>();

	private int[] _fixedBottomBand = Array.Empty<int>();

	internal const int MaxRowsHardLimit = 60000;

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

	private long RowLimit => Math.Min(MaxRowsHardLimit, _maxPixels / Math.Max(1, Width));

	internal long RemainingRows => HasContent ? Math.Max(0L, RowLimit - Rows) : 0L;

	internal long RowLimitForMessage => RowLimit;

	internal int ColumnCropLeft => _cropLeft;

	internal int ColumnCropRight => _cropRight;

	internal bool TrimApplied => _trimApplied;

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
		if (_cropLeft + _cropRight >= frame.Width)
		{
			throw new InvalidOperationException("列裁剪范围超过首帧宽度。");
		}
		_headBlocks.Clear();
		_tailBlocks.Clear();
		_fixedTopBand = Array.Empty<int>();
		_fixedBottomBand = Array.Empty<int>();
		if (_fillColumns)
		{
			// 保留首帧完整宽度（含固定侧栏，只出现一次），后续行在侧栏区域留白。
			Width = frame.Width;
			_sourceWidth = frame.Width - _cropLeft - _cropRight;
			_first = (int[])frame.Pixels.Clone();
		}
		else
		{
			Width = frame.Width - _cropLeft - _cropRight;
			_sourceWidth = frame.Width;
			_first = CopyCroppedRows(frame.Pixels, frame.Width, 0, frame.Height);
		}
		Height = frame.Height;
		_sourceHeight = frame.Height;
		int num = (MaxCursor = 0);
		int cursor = (MinCursor = num);
		Cursor = cursor;
		Segments = 1;
		Rows = Height;
		_fullLeft = _fullRight = false;
		_trimApplied = false;
		_fixedTop = 0;
		_fixedBottom = 0;
		GapDetected = false;
		GeometryChanged = false;
		LimitReached = false;
		MissingRows = 0;
		OverlapLost = false;
	}

	// 选区两侧可能存在不随页面滚动的固定区域（侧栏、滚动条等）。
	// 这类区域每帧都相同，逐帧拼接会在长图里重复出现，因此只拼接中间滚动内容。
	internal void SetColumnCrop(int left, int right)
	{
		if (HasContent)
		{
			throw new InvalidOperationException("必须在添加首帧之前设置列裁剪。");
		}
		_cropLeft = Math.Max(0, left);
		_cropRight = Math.Max(0, right);
	}

	// 与 SetColumnCrop 不同：首帧保留完整宽度（固定侧栏在长图顶部显示一次），
	// 后续新增行在左右固定区域填充背景色，既不重复侧栏，也不会把它整条裁掉。
	internal void SetColumnFill(int left, int right)
	{
		if (HasContent)
		{
			throw new InvalidOperationException("必须在添加首帧之前设置列填充。");
		}
		_cropLeft = Math.Max(0, left);
		_cropRight = Math.Max(0, right);
		_fillColumns = true;
	}

	// 已经写入的块始终保持全宽。侧栏晚到时只清空新增行的边缘，
	// 不改变首屏、固定行、文档坐标或参考帧。
	internal void ExtendColumnFill(int left, int right)
	{
		if (!HasContent || left < _cropLeft || right < _cropRight || left + right >= Width)
			throw new ArgumentOutOfRangeException(nameof(left));
		foreach (int[] block in _headBlocks) ClearEdges(block);
		foreach (int[] block in _tailBlocks) ClearEdges(block);
		_cropLeft = left;
		_cropRight = right;
		_fillColumns = true;
		_sourceWidth = Width - left - right;

		void ClearEdges(int[] block)
		{
			for (int i = 0; i < block.Length; i += Width)
			{
				block.AsSpan(i, left).Fill(_fillArgb);
				block.AsSpan(i + Width - right, right).Fill(_fillArgb);
			}
		}
	}

	internal bool RestoreCursor(int position)
	{
		if (position < MinCursor || position > MaxCursor || GapDetected || LimitReached)
			return false;
		Cursor = position;
		return true;
	}

	private int[] CopyCroppedRows(int[] source, int sourceWidth, int startRow, int rowCount)
	{
		if (_cropLeft == 0 && _cropRight == 0 && Width == sourceWidth)
		{
			return source.AsSpan(startRow * sourceWidth, rowCount * sourceWidth).ToArray();
		}
		int[] block = new int[Width * rowCount];
		for (int row = 0; row < rowCount; row++)
		{
			Array.Copy(source, (startRow + row) * sourceWidth + _cropLeft, block, row * Width, Width);
		}
		return block;
	}

	private int _dividerStart;
	private int _dividerWidth;
	private bool _verifiedPane;
	private bool _fullLeft, _fullRight;

	internal void SetScrollPane(ScrollPane pane)
	{
		_verifiedPane = true;
		_dividerStart = pane.Left + pane.DividerStart;
		_dividerWidth = pane.DividerWidth;
	}

	private int[] BuildRows(int[] source, int sourceWidth, int startRow, int rowCount)
	{
		if (!_fillColumns)
		{
			return CopyCroppedRows(source, sourceWidth, startRow, rowCount);
		}
		int[] block = new int[Width * rowCount];
		for (int row = 0; row < rowCount; row++)
		{
			int destination = row * Width;
			for (int column = 0; column < _cropLeft; column++)
			{
				block[destination + column] = _fillArgb;
			}
			Array.Copy(source, (startRow + row) * sourceWidth, block, destination + _cropLeft, sourceWidth);
			if (_dividerWidth > 0) block.AsSpan(destination + _dividerStart, _dividerWidth).Fill(_fillArgb);
			for (int column = _cropLeft + sourceWidth; column < Width; column++)
			{
				block[destination + column] = _fillArgb;
			}
		}
		return block;
	}

	// 快速反向后，新帧可能已越过上一屏，却仍与长图中的其他位置重叠。
	// 直接在已确认的正文块上定位，避免把重复卡片误配成一次短距离滚动。
	internal bool TryRelocate(ScreenFrame frame, int? predicted, out int shift)
	{
		shift = 0;
		if (!HasContent || Segments <= 1 || GapDetected || LimitReached
			|| frame.Width != _sourceWidth || frame.Height != _sourceHeight
			|| frame.Pixels.Length != frame.Width * frame.Height || Height < 32) return false;

		int w = frame.Width;
		int split = _dividerWidth > 0 ? _dividerStart - _cropLeft : w;
		int resume = split + _dividerWidth;
		IEnumerable<int[]> Blocks()
		{
			for (int i = _headBlocks.Count - 1; i >= 0; i--) yield return _headBlocks[i];
			yield return _first;
			foreach (int[] block in _tailBlocks) yield return block;
		}
		bool Matches(int position, bool allowRepaint = false)
		{
			int start = Math.Max(MinCursor, position);
			int end = Math.Min(MaxCursor, position) + Height;
			if (end - start < Math.Max(32, Height / 8)) return false;
			// Only a verified relative translation to an existing position
			// may ignore a freshly repainted heading. No new rows are added.
			bool revisit = predicted == position && position >= MinCursor && position <= MaxCursor;
			var check = new PaintedText.Check(w,end-start,_fixedTop>0,_fixedBottom>0,revisit:revisit);
			bool shade = revisit && _fixedBottom > 0;
			int blockStart = MinCursor;
			foreach (int[] block in Blocks())
			{
				int blockEnd = blockStart + block.Length / Width;
				for (int y = Math.Max(blockStart, start); y < Math.Min(blockEnd, end); y++)
				{
					int p = (y - blockStart) * Width + _cropLeft;
					int q = (y - position + _fixedTop) * w;
					if (allowRepaint)
					{
						// A verified move across mostly white space can leave all
						// matching glyphs beneath the translucent lower edge.
						if (shade)
						{
							for (int x=0; x<w; x++)
							{
								int old = block[p+x], now = frame.Pixels[q+x];
								if (old == now) continue;
								if (!PaintedText.WithinTint(old,now,4)) { shade = false; break; }
							}
						}
						if (!check.Row(block.AsSpan(p,w),frame.Pixels.AsSpan(q,w),y-start)) return false;
						continue;
					}
					if (!block.AsSpan(p, split).SequenceEqual(frame.Pixels.AsSpan(q, split))) return false;
					if (resume < w && !block.AsSpan(p+resume, w-resume)
						.SequenceEqual(frame.Pixels.AsSpan(q+resume, w-resume))) return false;
				}
				if (blockEnd >= end) break;
				blockStart = blockEnd;
			}
			return !allowRepaint || shade || check.Confirmed;
		}

		bool Confirm(int position) => Matches(position) || (_verifiedPane && _dividerWidth == 0 && Matches(position,true));

		// 相邻帧已有候选时先校验所有重叠行。正常回滚无需搜索整张长图。
		if (predicted.HasValue && Confirm(predicted.Value))
		{
			shift = predicted.Value - Cursor;
			return true;
		}

		int step = Math.Max(1, w / 128);
		bool shapes = false;
		int Key(int[] pixels, int row)
		{
			int key = 17;
			if (shapes)
			{
				for (int x = 0; x < w-Math.Min(80,w/6); x += step)
					key = unchecked(key*31+((pixels[row+x]>>15)&1));
				return key;
			}
			for (int x = 0; x < split; x += step) key = unchecked(key * 31 + pixels[row+x]);
			for (int x = resume; x < w; x += step) key = unchecked(key * 31 + pixels[row+x]);
			return key;
		}

		if (Find(out shift)) return true;
		if (!_verifiedPane || _dividerWidth != 0) return false;
		shapes = true;
		return Find(out shift);

		bool Find(out int shift)
		{
			shift = 0;
			// 只索引当前帧的唯一行。空行和大量重复的背景不能单独证明位置。
			var rows = new Dictionary<int, int>(Height);
			for (int y = 0; y < Height; y++)
			{
				int key = Key(frame.Pixels, (y + _fixedTop) * w);
				if (!rows.TryAdd(key, y)) rows[key] = -1;
			}
			var votes = new Dictionary<int, int>();
			int docY = MinCursor;
			foreach (int[] block in Blocks())
			{
				for (int offset = 0; offset < block.Length; offset += Width, docY++)
				{
					if (!rows.TryGetValue(Key(block, offset + _cropLeft), out int row) || row < 0) continue;
					int candidate = docY - row;
					votes[candidate] = votes.GetValueOrDefault(candidate) + 1;
				}
			}

			int? confirmed = null;
			bool ambiguous = false;
			int bestOverlap = 0;
			foreach (var (candidate, count) in votes)
			{
				int overlap = Math.Min(MaxCursor, candidate) + Height - Math.Max(MinCursor, candidate);
				if (count < 2 || (count < 5 && overlap < 64) || overlap < bestOverlap || !Confirm(candidate)) continue;
				// 完整匹配优先于图像边缘的重复短片段，等长多解不推测位置。
				ambiguous = overlap == bestOverlap;
				bestOverlap = overlap;
				confirmed = candidate;
			}
			if (!confirmed.HasValue || ambiguous) return false;
			shift = confirmed.Value - Cursor;
			return true;
		}
	}

	// 在已经核对过的重叠区域内接缝。用新帧中更靠里的正文替代旧帧
	// 紧贴输入框的几行，避免把阴影、留白和遮挡的半行字带进每个接缝。
	private void RefreshEdge(ScreenFrame frame, int added, bool prepend)
	{
		if (!_verifiedPane || _dividerWidth > 0 || (prepend ? _fixedTop : _fixedBottom) == 0) return;
		int overlap = Height-added;
		// Only split the overlap when there is an obstruction on both edges.
		// A short chat viewport can have a floating control taller than half
		// of the overlap while the opposite edge is fully visible.
		int length = Math.Min(64, (prepend ? _fixedBottom : _fixedTop)>0 ? overlap/2 : overlap);
		int left = length;
		var blocks = prepend ? _headBlocks : _tailBlocks;
		for (int b = blocks.Count-1; b >= -1 && left > 0; b--)
		{
			int[] block = b < 0 ? _first : blocks[b];
			int rows = block.Length/Width;
			int count = Math.Min(rows,left);
			for (int r = 0; r < count; r++)
			{
				int distance = length-left+r;
				int src = _fixedTop + (prepend ? added+distance : Height-added-1-distance);
				int dst = prepend ? r : rows-1-r;
				Array.Copy(frame.Pixels,src*frame.Width,block,dst*Width+_cropLeft,frame.Width);
			}
			left -= count;
		}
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
		return PushCore(frame, dh, fixedTopRows, fixedBottomRows);
	}

	private bool PushCore(ScreenFrame frame, int dh, int fixedTopRows, int fixedBottomRows)
	{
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
		if (!_trimApplied)
		{
			ApplyFixedInsets(Math.Max(0, fixedTopRows), Math.Max(0, fixedBottomRows));
		}
		int contentTop = _fixedTop;
		int contentBottom = frame.Height - _fixedBottom;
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
				int allowed = (int)Math.Max(0L, RowLimit - Rows);
				if (allowed > 0)
				{
					// 保留新增内容中靠近已确认部分的前若干行，再停止抓取。
					_tailBlocks.Add(BuildRows(frame.Pixels, width, startRow, allowed));
					MaxCursor += allowed;
					Rows += allowed;
					Segments++;
					result = true;
				}
				LimitReached = true;
				return false;
			}
			RefreshEdge(frame,num2,prepend:false);
			_tailBlocks.Add(BuildRows(frame.Pixels, width, startRow, num2));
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
				int allowed = (int)Math.Max(0L, RowLimit - Rows);
				if (allowed > 0)
				{
					// 向上补抓时保留靠近已确认内容的后若干行，保证长图顶部仍连续。
					int keepStart = contentTop + (num3 - allowed);
					_headBlocks.Add(BuildRows(frame.Pixels, width, keepStart, allowed));
					MinCursor -= allowed;
					Rows += allowed;
					Segments++;
					result = true;
				}
				LimitReached = true;
				return false;
			}
			RefreshEdge(frame,num3,prepend:true);
			_headBlocks.Add(BuildRows(frame.Pixels, width, contentTop, num3));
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

	// 自动回滚补齐成功时清除漏抓标记，让后续帧可以继续拼接。
	internal void ClearGap()
	{
		GapDetected = false;
		OverlapLost = false;
		MissingRows = 0;
	}


	internal void ApplyFixedInsets(int top, int bottom)
	{
		if (_trimApplied || (top <= 0 && bottom <= 0))
		{
			// 首帧之后的第一帧可能还看不清固定栏（画面刚滚动）。
			// 这里不置位，等后续帧识别到固定行再裁剪，否则固定栏会被永久忽略。
			return;
		}
		if (top + bottom >= Height - 1)
		{
			return;
		}
		// 一条贯穿整个选区的侧栏不属于上、下边栏。将它作为整体保留，
		// 不要把同一列文字拆成顶栏、正文、输入框三个相距很远的片段。
		if (!_trimFixedBars && _fillColumns)
		{
			_fullLeft = _cropLeft > 0 && ContinuousEdge(_cropLeft-1,1);
			_fullRight = _cropRight > 0 && ContinuousEdge(Width-_cropRight,-1);
		}
		bool ContinuousEdge(int x, int direction)
		{
			// The scrollbar can interrupt the divider. Require a visible boundary
			// across the body and each fixed band separately.
			if (!Distinct(top,Height-bottom)) return false;
			return FixedBand(0,top) && FixedBand(Height-bottom,Height);

			bool FixedBand(int start, int end)
			{
				if (Distinct(start,end)) return true;
				// A tooltip may obscure part of an otherwise continuous side
				// rail. Require the same rail as the body on BOTH sides of the
				// obstruction. A toolbar spanning the whole width fails this.
				if (!_verifiedPane || end-start < 40) return false;
				int rail = (_first[((top+Height-bottom)/2)*Width+x]>>8)&255;
				bool Visible(int y)
				{
					int i = y*Width+x;
					int value = (_first[i]>>8)&255;
					return Math.Abs(value-rail) <= 4 && Math.Abs(value-((_first[i+direction]>>8)&255)) >= 4;
				}
				int first = start, last = end-1;
				while (first < end && Visible(first)) first++;
				while (last >= first && Visible(last)) last--;
				return first-start >= 8 && end-1-last >= 8 && (last-first+1)*2 <= end-start;
			}

			bool Distinct(int start, int end)
			{
				int contrast = 0, transitions = 0;
				for (int row = start; row < end; row++)
				{
					int i = row*Width+x;
					int value = (_first[i]>>8)&255;
					// High contrast in textured toolbars is not a continuous divider.
					if (row>start && Math.Abs(value-((_first[i-Width]>>8)&255)) > 4 && ++transitions>2)
						return false;
					if (Math.Abs(value-((_first[i+direction]>>8)&255)) >= 4) contrast++;
				}
				return contrast*4 >= (end-start)*3;
			}
		}
		_trimApplied = true;
		_fixedTop = top;
		_fixedBottom = bottom;
		// 固定顶栏无论向上还是向下滚动都单独保存、在长图最上方只写一次；
		// 这样向上补抓时它不会被推到长图中间，也不会随每段重复。
		if (top > 0 && !_trimFixedBars)
		{
			_fixedTopBand = new int[Width * top];
			Array.Copy(_first, 0, _fixedTopBand, 0, Width * top);
		}
		// 固定底栏同理单独保存：混入后续行会每段重复一条底栏，
		// 但直接裁掉会丢掉这一条界面元素，因此长图最底部只写一次。
		if (bottom > 0 && !_trimFixedBars)
		{
			_fixedBottomBand = new int[Width * bottom];
			Array.Copy(_first, (Height - bottom) * Width, _fixedBottomBand, 0, Width * bottom);
		}
		int trimTop = top;
		int newHeight = Height - trimTop - bottom;
		int[] trimmed = new int[Width * newHeight];
		for (int row = 0; row < newHeight; row++)
		{
			Array.Copy(_first, (trimTop + row) * Width, trimmed, row * Width, Width);
		}
		int removedRows = Height - newHeight;
		int bandRows = (_fixedTopBand.Length + _fixedBottomBand.Length) / Math.Max(1, Width);
		_first = trimmed;
		Height = newHeight;
		// 迟到裁剪时 Rows 里可能已经包含向上/向下补抓的行，只扣掉首帧被裁掉的行数。
		Rows = Math.Max(0, Rows - removedRows) + bandRows;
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
		_fullLeft = _fullRight = false;
		_trimApplied = false;
		_fixedTop = 0;
		_fixedBottom = 0;
		_cropLeft = 0;
		_cropRight = 0;
		_verifiedPane = false;
		_dividerStart = _dividerWidth = 0;
		_fillColumns = false;
		_fixedTopBand = Array.Empty<int>();
		_fixedBottomBand = Array.Empty<int>();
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
		long storedRows = Height + (_fixedTopBand.Length + _fixedBottomBand.Length) / Math.Max(1, Width);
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
			if (_fixedTopBand.Length > 0)
			{
				WriteBlock(bitmapData, _fixedTopBand, ref y);
			}
			for (int num = _headBlocks.Count - 1; num >= 0; num--)
			{
				WriteBlock(bitmapData, _headBlocks[num], ref y);
			}
			WriteBlock(bitmapData, _first, ref y);
			foreach (int[] tailBlock in _tailBlocks)
			{
				WriteBlock(bitmapData, tailBlock, ref y);
			}
			if (_fixedBottomBand.Length > 0)
			{
				WriteBlock(bitmapData, _fixedBottomBand, ref y);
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
			if (_fullLeft || _fullRight)
			{
				int row = y+MinCursor;
				int[] original = row < _fixedTop ? _fixedTopBand : row < _fixedTop+Height ? _first : _fixedBottomBand;
				int src = row < _fixedTop ? row : row < _fixedTop+Height ? row-_fixedTop : row-_fixedTop-Height;
				if (_fullLeft) CopySide(0,_cropLeft);
				if (_fullRight) CopySide(Width-_cropRight,_cropRight);
				void CopySide(int x, int length)
				{
					if (row < 0 || row >= _sourceHeight) array.AsSpan(x,length).Fill(_fillArgb);
					else Array.Copy(original,src*Width+x,array,x,length);
				}
			}
			Marshal.Copy(array, 0, data.Scan0 + y * data.Stride, Width);
			num2++;
			y++;
		}
	}
}
