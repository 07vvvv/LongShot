using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;

namespace LongShot;

public static class FrameStitcher
{
	public const double TrustThreshold = 10.0;

#if DEBUG
        private static bool TraceEnabled => Environment.GetEnvironmentVariable("LONGSHOT_TRACE") == "1";
#else
        private static bool TraceEnabled => false;
#endif

	private const int CoarseTopK = 5;

	private const double MovingThreshold = 2.0;

	private const double MaxDynamicRowsRatio = 0.4;

	private const double StableContentInlierCeiling = 5.0;

	private const double MinimumStableContentCoverage = 0.1;

	private const double StableSearchAmbiguityMargin = 0.35;

	private const int StableSearchTopK = 12;

	private const double RowProfileAmbiguityMargin = 0.35;

	private const double RowProfileMaxScore = 2.5;

	private const double StrongRowProfileScore = 0.75;

	private const double NoMotionMedianCeiling = 1.5;

	private const double StableRowDifferenceCeiling = 1.5;

	private const double StructuredRowEdgeMean = 3.0;

	private const int StructuredRowStrongEdges = 2;

	private const int StructuredStableRowsMinimum = 3;

	private const double FixedEdgeRatio = 0.25;

	private const double StableFixedEdgeRatio = 0.25;

	// 真实页面里固定侧栏可能因光标、悬停、时间标签有 1～3 像素的细微变化，
	// 阈值过严会导致识别失败，侧栏被逐帧重复拼接。
	private const double FixedColumnDifferenceCeiling = 4.0;

	private const double FixedColumnMotionFloor = 8.0;

	// 固定列内常有光标、悬停高亮、时间标签等小幅动画：平均差会被少量大幅变化拉高，
	// 因此同时统计「变化像素比例」。只要绝大多数像素保持不变，仍视为固定列。
	private const double FixedColumnChangePixel = 12.0;

	private const double FixedColumnStaticRatio = 0.08;

	private const double FixedColumnSingleColumnRatio = 0.05;

	private const double FixedColumnMotionRatio = 0.20;

	// 两侧固定列合计上限。实际页面常见「侧栏 + 目录」同时固定，合计常超过选区一半；
	// 只要中间仍留有可滚动的连续内容（至少 40% 宽度），就应识别并压缩到只拼接内容区。
	private const double FixedColumnMaximumRatio = 0.60;

	private const int CoarseRefineMax = 96;

	private const double HintNoMotionScoreCeiling = 1.0;

	private const double HintTieScoreMargin = 0.05;

	private const double SearchAmbiguityMargin = 0.75;

	private const double PeriodicSearchExactCeiling = 0.25;

	private const double ProfilePixelConfirmCeiling = 2.0;

	private const double ProfilePixelConfirmMargin = 4.0;

	private const double ProfileCandidateConfirmCeiling = 0.05;

	private static int MinOverlapFor(int h)
	{
		return Math.Max(24, h / 8);
	}

	internal static (ScreenFrame Prev, ScreenFrame Next, ScreenFrame? First, int Left, int Right) PrepareAlignmentPair(
		ScreenFrame prev,
		ScreenFrame next,
		ScreenFrame? first,
		int hint)
	{
		int width = Math.Min(prev.Width, next.Width);
		int height = Math.Min(prev.Height, next.Height);
		if (width < 320 || height < 160
			|| prev.Gray.Length < width * height
			|| next.Gray.Length < width * height)
		{
			return (prev, next, first, 0, width);
		}
		List<Rectangle> staticOverlays = DetectStaticOverlayRegions(prev, next, width, height);
		if (staticOverlays.Count > 0)
		{
			if (TraceEnabled)
			{
				Console.WriteLine($"TRACE static overlay rects {string.Join(",", staticOverlays.Select(item => $"{item.X},{item.Y},{item.Width},{item.Height}"))}");
			}
			prev = NeutralizeRegions(prev, staticOverlays);
			next = NeutralizeRegions(next, staticOverlays);
			if (first != null)
			{
				first = NeutralizeRegions(
					first,
					staticOverlays,
					Math.Min(first.Width, width),
					Math.Min(first.Height, height));
			}
		}
		int direction = hint;
		if (Math.Abs(direction) < 12 || Math.Abs(direction) > height - MinOverlapFor(height) - 1)
		{
			direction = EstimateColumnShift(prev.Gray, next.Gray, width, height);
		}
		int shift = Math.Abs(direction);
		if (shift < 12)
		{
			return (prev, next, first, 0, width);
		}
		int overlap = height - shift;
		int prevStart = direction >= 0 ? shift : 0;
		int nextStart = direction >= 0 ? 0 : shift;
		double[] columnDiff = new double[width];
		int rowStep = Math.Max(2, overlap / 240);
		for (int row = 0; row < overlap; row += rowStep)
		{
			int prevRow = (prevStart + row) * width;
			int nextRow = (nextStart + row) * width;
			for (int column = 0; column < width; column++)
			{
				columnDiff[column] += Math.Abs(prev.Gray[prevRow + column] - next.Gray[nextRow + column]);
			}
		}
		int samples = Math.Max(1, (overlap + rowStep - 1) / rowStep);
		double[] smoothed = new double[width];
		const int SmoothRadius = 8;
		for (int column = 0; column < width; column++)
		{
			int from = Math.Max(0, column - SmoothRadius);
			int to = Math.Min(width - 1, column + SmoothRadius);
			double sum = 0.0;
			for (int inner = from; inner <= to; inner++)
			{
				sum += columnDiff[inner];
			}
			smoothed[column] = sum / (to - from + 1) / samples;
		}
		const double StaticThreshold = 5.0;
		const int GapTolerance = 56;
		int bestLeft = 0;
		int bestRight = 0;
		int index = 0;
		while (index < width)
		{
			while (index < width && smoothed[index] > StaticThreshold)
			{
				index++;
			}
			int start = index;
			int end = index;
			int lastContent = index;
			while (index < width)
			{
				if (smoothed[index] <= StaticThreshold)
				{
					lastContent = index;
					index++;
					continue;
				}
				int gapEnd = index;
				while (gapEnd < width && smoothed[gapEnd] > StaticThreshold)
				{
					gapEnd++;
				}
				if (gapEnd - index > GapTolerance || gapEnd >= width)
				{
					break;
				}
				index = gapEnd;
			}
			end = lastContent + 1;
			if (end > start && end - start > bestRight - bestLeft)
			{
				bestLeft = start;
				bestRight = end;
			}
			if (index == start)
			{
				index++;
			}
		}
		int minimumWidth = Math.Max(320, width * 45 / 100);
		if (bestRight - bestLeft < minimumWidth
			|| (bestLeft <= 8 && bestRight >= width - 8))
		{
			return (prev, next, first, 0, width);
		}
		ScreenFrame neutralPrev = NeutralizeColumns(prev, width, height, bestLeft, bestRight);
		ScreenFrame neutralNext = NeutralizeColumns(next, width, height, bestLeft, bestRight);
		ScreenFrame? neutralFirst = first == null
			? null
			: NeutralizeColumns(first, Math.Min(first.Width, width), Math.Min(first.Height, height), bestLeft, bestRight);
		if (TraceEnabled)
		{
			Console.WriteLine($"TRACE alignment columns {bestLeft}..{bestRight} shift={shift} width={width}");
			if (staticOverlays.Count > 0)
			{
				Console.WriteLine($"TRACE static overlays {string.Join(",", staticOverlays.Select(item => $"{item.X},{item.Y},{item.Width},{item.Height}"))}");
			}
		}
		return (neutralPrev, neutralNext, neutralFirst, bestLeft, bestRight);
	}

	private static ScreenFrame NeutralizeColumns(ScreenFrame frame, int width, int height, int left, int right)
	{
		byte[] gray = new byte[frame.Gray.Length];
		Array.Copy(frame.Gray, gray, frame.Gray.Length);
		for (int row = 0; row < height; row++)
		{
			int offset = row * frame.Width;
			for (int column = 0; column < left && column < frame.Width; column++)
			{
				gray[offset + column] = 127;
			}
			for (int column = right; column < frame.Width; column++)
			{
				gray[offset + column] = 127;
			}
		}
		return new ScreenFrame
		{
			Width = frame.Width,
			Height = frame.Height,
			Pixels = frame.Pixels,
			Gray = gray
		};
	}

	private static List<Rectangle> DetectStaticOverlayRegions(
		ScreenFrame prev,
		ScreenFrame next,
		int width,
		int height)
	{
		List<Rectangle> regions = new List<Rectangle>();
		if (width < 320 || height < 240
			|| prev.Gray.Length < width * height
			|| next.Gray.Length < width * height)
		{
			return regions;
		}
		int blockSize = Math.Clamp(Math.Min(width, height) / 40, 8, 18);
		int columns = (width + blockSize - 1) / blockSize;
		int rows = (height + blockSize - 1) / blockSize;
		bool[] seedBlocks = new bool[columns * rows];
		for (int blockY = 0; blockY < rows; blockY++)
		{
			int top = blockY * blockSize;
			int bottom = Math.Min(height, top + blockSize);
			for (int blockX = 0; blockX < columns; blockX++)
			{
				int left = blockX * blockSize;
				int right = Math.Min(width, left + blockSize);
				if (right - left < 6 || bottom - top < 6)
				{
					continue;
				}
				int samples = 0;
				int changed = 0;
				int edges = 0;
				for (int y = top; y < bottom; y++)
				{
					int offset = y * width;
					for (int x = left; x < right; x++)
					{
						int before = prev.Gray[offset + x];
						int after = next.Gray[offset + x];
						if (Math.Abs(before - after) > 3)
						{
							changed++;
						}
						if (x > left && Math.Abs(before - prev.Gray[offset + x - 1]) >= 16)
						{
							edges++;
						}
						samples++;
					}
				}
				if (samples == 0)
				{
					continue;
				}
				int maximumChanged = Math.Max(4, samples / 4);
				int minimumEdges = Math.Max(2, samples / 80);
				seedBlocks[blockY * columns + blockX] =
					changed <= maximumChanged && edges >= minimumEdges;
			}
		}
		bool[] staticBlocks = new bool[seedBlocks.Length];
		for (int blockY = 0; blockY < rows; blockY++)
		{
			for (int blockX = 0; blockX < columns; blockX++)
			{
				if (!seedBlocks[blockY * columns + blockX])
				{
					continue;
				}
				for (int offsetY = -1; offsetY <= 1; offsetY++)
				{
					int targetY = blockY + offsetY;
					if (targetY < 0 || targetY >= rows)
					{
						continue;
					}
					for (int offsetX = -1; offsetX <= 1; offsetX++)
					{
						int targetX = blockX + offsetX;
						if (targetX >= 0 && targetX < columns)
						{
							staticBlocks[targetY * columns + targetX] = true;
						}
					}
				}
			}
		}
		regions.AddRange(DetectDenseStaticRectangles(
			seedBlocks,
			columns,
			rows,
			blockSize,
			width,
			height,
			prev.Gray));
		bool[] visited = new bool[staticBlocks.Length];
		Queue<int> pending = new Queue<int>();
		for (int start = 0; start < staticBlocks.Length; start++)
		{
			if (!staticBlocks[start] || visited[start])
			{
				continue;
			}
			pending.Enqueue(start);
			visited[start] = true;
			int count = 0;
			int minBlockX = columns;
			int minBlockY = rows;
			int maxBlockX = -1;
			int maxBlockY = -1;
			int seedCount = 0;
			int seedMinBlockX = columns;
			int seedMinBlockY = rows;
			int seedMaxBlockX = -1;
			int seedMaxBlockY = -1;
			while (pending.Count > 0)
			{
				int index = pending.Dequeue();
				int blockX = index % columns;
				int blockY = index / columns;
				count++;
				minBlockX = Math.Min(minBlockX, blockX);
				minBlockY = Math.Min(minBlockY, blockY);
				maxBlockX = Math.Max(maxBlockX, blockX);
				maxBlockY = Math.Max(maxBlockY, blockY);
				if (seedBlocks[index])
				{
					seedCount++;
					seedMinBlockX = Math.Min(seedMinBlockX, blockX);
					seedMinBlockY = Math.Min(seedMinBlockY, blockY);
					seedMaxBlockX = Math.Max(seedMaxBlockX, blockX);
					seedMaxBlockY = Math.Max(seedMaxBlockY, blockY);
				}
				Visit(blockX - 1, blockY);
				Visit(blockX + 1, blockY);
				Visit(blockX, blockY - 1);
				Visit(blockX, blockY + 1);
			}
			if (seedCount == 0)
			{
				continue;
			}
			int seedLeft = seedMinBlockX * blockSize;
			int seedTop = seedMinBlockY * blockSize;
			int seedRight = Math.Min(width, (seedMaxBlockX + 1) * blockSize);
			int seedBottom = Math.Min(height, (seedMaxBlockY + 1) * blockSize);
			int regionWidth = seedRight - seedLeft;
			int regionHeight = seedBottom - seedTop;
			int boxBlocks = (maxBlockX - minBlockX + 1) * (maxBlockY - minBlockY + 1);
			double density = count / (double)Math.Max(1, boxBlocks);
			int seedBoxBlocks = (seedMaxBlockX - seedMinBlockX + 1) * (seedMaxBlockY - seedMinBlockY + 1);
			double seedDensity = seedCount / (double)Math.Max(1, seedBoxBlocks);
			double areaRatio = (double)regionWidth * regionHeight / ((double)width * height);
			double centerY = (seedTop + seedBottom) / 2.0 / height;
			bool dominantOverlay = areaRatio >= 0.06
				&& regionWidth >= width / 5
				&& regionHeight >= height / 4;
			bool largeCentralOverlay = areaRatio >= 0.10
				&& regionWidth >= width / 5
				&& regionHeight >= height / 10
				&& centerY >= 0.15
				&& centerY <= 0.85;
			bool meaningfulSize = dominantOverlay || largeCentralOverlay;
			bool notWholeFrame = regionWidth <= width * 15 / 16 || regionHeight <= height * 15 / 16;
			if (TraceEnabled && count >= 8)
			{
				Console.WriteLine($"TRACE overlay component blocks={count} box={regionWidth}x{regionHeight} density={density:F2} seed={seedDensity:F2} area={areaRatio:F2} size={meaningfulSize} whole={!notWholeFrame}");
			}
			bool overlapsExisting = regions.Any(existing =>
			{
				int left = Math.Max(existing.Left, seedLeft);
				int top = Math.Max(existing.Top, seedTop);
				int right = Math.Min(existing.Right, seedRight);
				int bottom = Math.Min(existing.Bottom, seedBottom);
				int overlap = Math.Max(0, right - left) * Math.Max(0, bottom - top);
				return overlap >= (long)regionWidth * regionHeight * 3 / 4;
			});
			if (meaningfulSize
				&& notWholeFrame
				&& areaRatio <= 0.55
				&& RegionHasOverlayContrast(
					prev.Gray,
					width,
					height,
					seedLeft,
					seedTop,
					regionWidth,
					regionHeight)
				&& density >= 0.55
				&& seedDensity >= 0.25
				&& !overlapsExisting)
			{
				const int Padding = 6;
				regions.Add(new Rectangle(
					Math.Max(0, seedLeft - Padding),
					Math.Max(0, seedTop - Padding),
					Math.Min(width, seedRight + Padding) - Math.Max(0, seedLeft - Padding),
					Math.Min(height, seedBottom + Padding) - Math.Max(0, seedTop - Padding)));
			}
		}
		List<Rectangle> refined = new List<Rectangle>(regions.Count);
		foreach (Rectangle region in regions)
		{
			Rectangle core = FindStaticCore(prev.Gray, next.Gray, width, height, region);
			if (core.Width < width / 6
				|| core.Height < height / 10
				|| core.Width * (long)core.Height > width * (long)height * 11 / 20)
			{
				continue;
			}
			if (!RegionHasOverlayContrast(
				prev.Gray,
				width,
				height,
				core.Left,
				core.Top,
				core.Width,
				core.Height,
				minimumDeviation: 45.0))
			{
				if (TraceEnabled)
				{
					Console.WriteLine($"TRACE overlay core contrast rejected {core.X},{core.Y},{core.Width},{core.Height}");
				}
				continue;
			}
			if (TraceEnabled)
			{
				Console.WriteLine($"TRACE overlay core {core.X},{core.Y},{core.Width},{core.Height}");
			}
			refined.Add(core);
		}
		regions = refined;
		if (regions.Count > 1)
		{
			regions = MergeRegions(regions, width, height);
		}
		return regions;

		void Visit(int blockX, int blockY)
		{
			if (blockX < 0 || blockX >= columns || blockY < 0 || blockY >= rows)
			{
				return;
			}
			int index = blockY * columns + blockX;
			if (!staticBlocks[index] || visited[index])
			{
				return;
			}
			visited[index] = true;
			pending.Enqueue(index);
		}
	}

	private static List<Rectangle> DetectDenseStaticRectangles(
		bool[] seedBlocks,
		int columns,
		int rows,
		int blockSize,
		int width,
		int height,
		byte[] gray)
	{
		List<Rectangle> result = new List<Rectangle>();
		if (columns < 8 || rows < 8)
		{
			return result;
		}
		int[] integral = new int[(columns + 1) * (rows + 1)];
		for (int y = 0; y < rows; y++)
		{
			int rowSum = 0;
			int rowOffset = (y + 1) * (columns + 1);
			int previousOffset = y * (columns + 1);
			for (int x = 0; x < columns; x++)
			{
				rowSum += seedBlocks[y * columns + x] ? 1 : 0;
				integral[rowOffset + x + 1] = integral[previousOffset + x + 1] + rowSum;
			}
		}
		double[] fractions = { 0.18, 0.24, 0.30, 0.36, 0.42, 0.50, 0.60 };
		List<(Rectangle Region, double Score)> candidates = new List<(Rectangle, double)>();
		foreach (double widthFraction in fractions)
		{
			int windowWidth = Math.Clamp((int)Math.Round(columns * widthFraction), 4, columns);
			foreach (double heightFraction in fractions)
			{
				int windowHeight = Math.Clamp((int)Math.Round(rows * heightFraction), 4, rows);
				int stepX = Math.Max(1, windowWidth / 8);
				int stepY = Math.Max(1, windowHeight / 8);
				for (int top = 0; top + windowHeight <= rows; top += stepY)
				{
					for (int left = 0; left + windowWidth <= columns; left += stepX)
					{
						int count = IntegralSum(
							integral,
							columns,
							left,
							top,
							windowWidth,
							windowHeight);
						double density = count / (double)Math.Max(1, windowWidth * windowHeight);
						if (density < 0.30)
						{
							continue;
						}
						int boxLeft = left * blockSize;
						int boxTop = top * blockSize;
						int boxRight = Math.Min(width, (left + windowWidth) * blockSize);
						int boxBottom = Math.Min(height, (top + windowHeight) * blockSize);
						int boxWidth = boxRight - boxLeft;
						int boxHeight = boxBottom - boxTop;
						double areaRatio = (double)boxWidth * boxHeight / ((double)width * height);
						double centerY = (boxTop + boxBottom) / 2.0 / height;
						if (boxWidth < width / 5
							|| boxHeight < height / 10
							|| areaRatio < 0.06
							|| centerY < 0.12
							|| centerY > 0.88)
						{
							continue;
						}
						candidates.Add((new Rectangle(boxLeft, boxTop, boxWidth, boxHeight), density));
					}
				}
			}
		}
		candidates.Sort((a, b) =>
		{
			int areaOrder = ((long)b.Region.Width * b.Region.Height)
				.CompareTo((long)a.Region.Width * a.Region.Height);
			return areaOrder != 0 ? areaOrder : b.Score.CompareTo(a.Score);
		});
		foreach (var candidate in candidates)
		{
			Rectangle box = candidate.Region;
			int leftBlock = Math.Clamp(box.Left / blockSize, 0, columns - 1);
			int topBlock = Math.Clamp(box.Top / blockSize, 0, rows - 1);
			int rightBlock = Math.Clamp((box.Right + blockSize - 1) / blockSize, leftBlock + 1, columns);
			int bottomBlock = Math.Clamp((box.Bottom + blockSize - 1) / blockSize, topBlock + 1, rows);
			TrimSeedRectangle(
				seedBlocks,
				columns,
				rows,
				ref leftBlock,
				ref topBlock,
				ref rightBlock,
				ref bottomBlock);
			int seedCount = 0;
			int seedLeft = columns;
			int seedTop = rows;
			int seedRight = -1;
			int seedBottom = -1;
			for (int y = topBlock; y < bottomBlock; y++)
			{
				for (int x = leftBlock; x < rightBlock; x++)
				{
					if (!seedBlocks[y * columns + x])
					{
						continue;
					}
					seedCount++;
					seedLeft = Math.Min(seedLeft, x);
					seedTop = Math.Min(seedTop, y);
					seedRight = Math.Max(seedRight, x);
					seedBottom = Math.Max(seedBottom, y);
				}
			}
			if (seedCount < 12 || seedRight < seedLeft || seedBottom < seedTop)
			{
				continue;
			}
			int regionLeft = seedLeft * blockSize;
			int regionTop = seedTop * blockSize;
			int regionRight = Math.Min(width, (seedRight + 1) * blockSize);
			int regionBottom = Math.Min(height, (seedBottom + 1) * blockSize);
			int regionWidth = regionRight - regionLeft;
			int regionHeight = regionBottom - regionTop;
			int seedBoxBlocks = (seedRight - seedLeft + 1) * (seedBottom - seedTop + 1);
			double seedDensity = seedCount / (double)Math.Max(1, seedBoxBlocks);
			double areaRatio = (double)regionWidth * regionHeight / ((double)width * height);
			if (seedDensity < 0.30
				|| areaRatio < 0.06
				|| areaRatio > 0.55
				|| regionWidth < width / 5
				|| regionHeight < height / 10)
			{
				continue;
			}
			if (!RegionHasOverlayContrast(
				gray,
				width,
				height,
				regionLeft,
				regionTop,
				regionWidth,
				regionHeight))
			{
				continue;
			}
			Rectangle region = new Rectangle(
				Math.Max(0, regionLeft - 6),
				Math.Max(0, regionTop - 6),
				Math.Min(width, regionRight + 6) - Math.Max(0, regionLeft - 6),
				Math.Min(height, regionBottom + 6) - Math.Max(0, regionTop - 6));
			bool duplicate = result.Any(existing =>
			{
				int left = Math.Max(existing.Left, region.Left);
				int top = Math.Max(existing.Top, region.Top);
				int right = Math.Min(existing.Right, region.Right);
				int bottom = Math.Min(existing.Bottom, region.Bottom);
				int overlap = Math.Max(0, right - left) * Math.Max(0, bottom - top);
				return overlap >= (long)Math.Min(existing.Width * existing.Height, region.Width * region.Height) / 2;
			});
			if (!duplicate)
			{
				result.Add(region);
			}
			if (result.Count >= 1)
			{
				break;
			}
		}
		return result;
	}

	private static Rectangle FindStaticCore(
		byte[] previous,
		byte[] current,
		int width,
		int height,
		Rectangle region)
	{
		int marginX = Math.Clamp(width / 8, 32, 120);
		int marginY = Math.Clamp(height / 6, 48, 160);
		int left = Math.Clamp(region.Left - marginX, 0, width);
		int right = Math.Clamp(region.Right + marginX, left, width);
		int top = Math.Clamp(region.Top - marginY, 0, height);
		int bottom = Math.Clamp(region.Bottom + marginY, top, height);
		if (right - left < 40 || bottom - top < 40
			|| previous.Length < width * height
			|| current.Length < width * height)
		{
			return Rectangle.Empty;
		}
		const int CellSize = 8;
		int columns = (right - left) / CellSize;
		int rows = (bottom - top) / CellSize;
		if (columns < 8 || rows < 8)
		{
			return Rectangle.Empty;
		}
		bool[] stable = new bool[columns * rows];
		for (int cellY = 0; cellY < rows; cellY++)
		{
			int cellTop = top + cellY * CellSize;
			for (int cellX = 0; cellX < columns; cellX++)
			{
				int cellLeft = left + cellX * CellSize;
				int changed = 0;
				int samples = 0;
				for (int y = cellTop; y < cellTop + CellSize; y += 2)
				{
					int offset = y * width;
					for (int x = cellLeft; x < cellLeft + CellSize; x += 2)
					{
						if (Math.Abs(previous[offset + x] - current[offset + x]) > 3)
						{
							changed++;
						}
						samples++;
					}
				}
				stable[cellY * columns + cellX] = changed <= Math.Max(1, samples / 16);
			}
		}
		double[] columnCoverage = new double[columns];
		for (int cellX = 0; cellX < columns; cellX++)
		{
			int count = 0;
			for (int cellY = 0; cellY < rows; cellY++)
			{
				if (stable[cellY * columns + cellX])
				{
					count++;
				}
			}
			columnCoverage[cellX] = count / (double)rows;
		}
		(int columnStart, int columnLength) = LongestCoveredRun(columnCoverage, 0.50);
		if (columnLength < Math.Max(10, columns / 5))
		{
			return Rectangle.Empty;
		}
		double[] rowCoverage = new double[rows];
		for (int cellY = 0; cellY < rows; cellY++)
		{
			int count = 0;
			for (int cellX = columnStart; cellX < columnStart + columnLength; cellX++)
			{
				if (stable[cellY * columns + cellX])
				{
					count++;
				}
			}
			rowCoverage[cellY] = count / (double)columnLength;
		}
		(int rowStart, int rowLength) = LongestCoveredRun(rowCoverage, 0.50);
		if (TraceEnabled)
		{
			Console.WriteLine($"TRACE overlay coverage rows={rowStart}+{rowLength} columns={columnStart}+{columnLength}");
		}
		if (rowLength < Math.Max(5, rows / 10))
		{
			return Rectangle.Empty;
		}
		int bestLeft = left + columnStart * CellSize;
		int bestTop = top + rowStart * CellSize;
		int bestRight = left + (columnStart + columnLength) * CellSize;
		int bestBottom = top + (rowStart + rowLength) * CellSize;
		const int Padding = 6;
		return Rectangle.FromLTRB(
			Math.Max(0, bestLeft - Padding),
			Math.Max(0, bestTop - Padding),
			Math.Min(width, bestRight + Padding),
			Math.Min(height, bestBottom + Padding));
	}

	private static (int Start, int Length) LongestCoveredRun(double[] coverage, double minimum)
	{
		int bestStart = 0;
		int bestLength = 0;
		int runStart = 0;
		int runLength = 0;
		for (int index = 0; index < coverage.Length; index++)
		{
			if (coverage[index] >= minimum)
			{
				if (runLength == 0)
				{
					runStart = index;
				}
				runLength++;
				if (runLength > bestLength)
				{
					bestStart = runStart;
					bestLength = runLength;
				}
			}
			else
			{
				runLength = 0;
			}
		}
		return (bestStart, bestLength);
	}

	private static void TrimSeedRectangle(
		bool[] seedBlocks,
		int columns,
		int rows,
		ref int left,
		ref int top,
		ref int right,
		ref int bottom)
	{
		const double EdgeSeedFraction = 0.18;
		bool changed = true;
		while (changed)
		{
			changed = false;
			if (right - left > 8)
			{
				int count = 0;
				for (int y = top; y < bottom; y++)
				{
					if (seedBlocks[y * columns + left])
					{
						count++;
					}
				}
				if (count / (double)Math.Max(1, bottom - top) < EdgeSeedFraction)
				{
					left++;
					changed = true;
				}
			}
			if (right - left > 8)
			{
				int count = 0;
				for (int y = top; y < bottom; y++)
				{
					if (seedBlocks[y * columns + right - 1])
					{
						count++;
					}
				}
				if (count / (double)Math.Max(1, bottom - top) < EdgeSeedFraction)
				{
					right--;
					changed = true;
				}
			}
			if (bottom - top > 8)
			{
				int count = 0;
				for (int x = left; x < right; x++)
				{
					if (seedBlocks[top * columns + x])
					{
						count++;
					}
				}
				if (count / (double)Math.Max(1, right - left) < EdgeSeedFraction)
				{
					top++;
					changed = true;
				}
			}
			if (bottom - top > 8)
			{
				int count = 0;
				for (int x = left; x < right; x++)
				{
					if (seedBlocks[(bottom - 1) * columns + x])
					{
						count++;
					}
				}
				if (count / (double)Math.Max(1, right - left) < EdgeSeedFraction)
				{
					bottom--;
					changed = true;
				}
			}
		}
	}

	private static bool RegionHasOverlayContrast(
		byte[] gray,
		int width,
		int height,
		int left,
		int top,
		int regionWidth,
		int regionHeight,
		double minimumDeviation = 75.0)
	{
		if (gray.Length < width * height || regionWidth <= 0 || regionHeight <= 0)
		{
			return false;
		}
		int right = Math.Min(width, left + regionWidth);
		int bottom = Math.Min(height, top + regionHeight);
		int sampleStep = Math.Max(1, Math.Min(regionWidth, regionHeight) / 120);
		long sum = 0L;
		long sumSquares = 0L;
		int samples = 0;
		for (int y = Math.Max(0, top); y < bottom; y += sampleStep)
		{
			int offset = y * width;
			for (int x = Math.Max(0, left); x < right; x += sampleStep)
			{
				int value = gray[offset + x];
				sum += value;
				sumSquares += value * value;
				samples++;
			}
		}
		if (samples < 64)
		{
			return false;
		}
		double mean = sum / (double)samples;
		double variance = Math.Max(0.0, sumSquares / (double)samples - mean * mean);
		return Math.Sqrt(variance) >= minimumDeviation || mean <= 212.0;
	}

	private static int IntegralSum(
		int[] integral,
		int columns,
		int left,
		int top,
		int width,
		int height)
	{
		int stride = columns + 1;
		int right = left + width;
		int bottom = top + height;
		return integral[bottom * stride + right]
			- integral[top * stride + right]
			- integral[bottom * stride + left]
			+ integral[top * stride + left];
	}

	private static List<Rectangle> MergeRegions(List<Rectangle> source, int width, int height)
	{
		List<Rectangle> merged = new List<Rectangle>(source);
		bool changed = true;
		while (changed)
		{
			changed = false;
			for (int first = 0; first < merged.Count; first++)
			{
				for (int second = first + 1; second < merged.Count; second++)
				{
					Rectangle a = merged[first];
					Rectangle b = merged[second];
					Rectangle padded = Rectangle.Inflate(a, 4, 4);
					if (!padded.IntersectsWith(b))
					{
						continue;
					}
					int left = Math.Min(a.Left, b.Left);
					int top = Math.Min(a.Top, b.Top);
					int right = Math.Min(width, Math.Max(a.Right, b.Right));
					int bottom = Math.Min(height, Math.Max(a.Bottom, b.Bottom));
					merged[first] = Rectangle.FromLTRB(left, top, right, bottom);
					merged.RemoveAt(second);
					changed = true;
					break;
				}
				if (changed)
				{
					break;
				}
			}
		}
		return merged;
	}

	private static ScreenFrame NeutralizeRegions(ScreenFrame frame, List<Rectangle> regions)
	{
		return NeutralizeRegions(frame, regions, frame.Width, frame.Height);
	}

	private static ScreenFrame NeutralizeRegions(ScreenFrame frame, List<Rectangle> regions, int width, int height)
	{
		if (regions.Count == 0 || width <= 0 || height <= 0)
		{
			return frame;
		}
		byte[] gray = new byte[frame.Gray.Length];
		Array.Copy(frame.Gray, gray, frame.Gray.Length);
		foreach (Rectangle region in regions)
		{
			int left = Math.Clamp(region.Left, 0, width);
			int right = Math.Clamp(region.Right, left, width);
			int top = Math.Clamp(region.Top, 0, height);
			int bottom = Math.Clamp(region.Bottom, top, height);
			for (int y = top; y < bottom; y++)
			{
				int offset = y * frame.Width;
				for (int x = left; x < right; x++)
				{
					gray[offset + x] = 127;
				}
			}
		}
		return new ScreenFrame
		{
			Width = frame.Width,
			Height = frame.Height,
			Pixels = frame.Pixels,
			Gray = gray
		};
	}

	internal static ScreenFrame CropColumns(ScreenFrame frame, int left, int right)
	{
		left = Math.Clamp(left, 0, frame.Width);
		right = Math.Clamp(right, left, frame.Width);
		int width = right - left;
		if (width <= 0 || width == frame.Width)
		{
			return frame;
		}
		byte[] gray = new byte[width * frame.Height];
		for (int row = 0; row < frame.Height; row++)
		{
			Array.Copy(frame.Gray, row * frame.Width + left, gray, row * width, width);
		}
		return new ScreenFrame
		{
			Width = width,
			Height = frame.Height,
			Pixels = Array.Empty<int>(),
			Gray = gray
		};
	}

	internal static ScreenFrame CropColumnsWithPixels(ScreenFrame frame, int left, int right)
	{
		left = Math.Clamp(left, 0, frame.Width);
		right = Math.Clamp(right, left, frame.Width);
		int width = right - left;
		if (width <= 0 || width == frame.Width)
		{
			return frame;
		}
		int height = frame.Height;
		byte[] gray = new byte[width * height];
		int[] pixels = new int[width * height];
		bool hasPixels = frame.Pixels.Length == frame.Width * height;
		for (int row = 0; row < height; row++)
		{
			Array.Copy(frame.Gray, row * frame.Width + left, gray, row * width, width);
			if (hasPixels)
			{
				Array.Copy(frame.Pixels, row * frame.Width + left, pixels, row * width, width);
			}
		}
		return new ScreenFrame
		{
			Width = width,
			Height = height,
			Pixels = hasPixels ? pixels : Array.Empty<int>(),
			Gray = gray
		};
	}

	// 判断选区两侧是否存在不随页面滚动的固定区域（如网页侧栏、窗口滚动条）。
	// 这类区域在相邻帧中像素几乎完全一致，如果逐帧拼接会在长图里重复出现，
	// 并稀释配准用的行均值。要求在中间区域确实发生滚动时才给出结论。
	internal static bool TryDetectFixedColumns(
		ScreenFrame prev,
		ScreenFrame next,
		out int left,
		out int right)
	{
		return TryDetectFixedColumns(prev, next, out left, out right, out _, out _);
	}

	internal static bool TryDetectFixedColumns(
		ScreenFrame prev,
		ScreenFrame next,
		out int left,
		out int right,
		out string reason, out bool sparse,
		int top = 0, int bottom = 0)
	{
		sparse = false;
		left = 0;
		right = 0;
		reason = string.Empty;
		int width = Math.Min(prev.Width, next.Width);
		int height = Math.Min(prev.Height, next.Height);
		if (width < 120
			|| height < 120
			|| prev.Gray.Length < width * height
			|| next.Gray.Length < width * height)
		{
			reason = $"尺寸不足 {width}×{height}";
			return false;
		}
		if (top < 0 || bottom < 0 || height - top - bottom < 120) return false;
		int block = Math.Max(4, width / 64);
		int blocks = width / block;
		if (blocks < 8)
		{
			reason = $"列块过少 {blocks}";
			return false;
		}
		int rowStep = Math.Max(2, (height - top - bottom) / 160);
		int columnStep = Math.Max(1, block / 8);
		double[] differences = new double[blocks];
		double[] changeRatios = new double[blocks];
		for (int index = 0; index < blocks; index++)
		{
			int startX = index * block;
			int endX = Math.Min(width, startX + block);
			long sum = 0L;
			int samples = 0;
			int changed = 0;
			for (int y = top; y < height - bottom; y += rowStep)
			{
				int offset = y * width;
				for (int x = startX; x < endX; x += columnStep)
				{
					int delta = Math.Abs(prev.Gray[offset + x] - next.Gray[offset + x]);
					sum += delta;
					if (delta > FixedColumnChangePixel)
					{
						changed++;
					}
					samples++;
				}
			}
			differences[index] = samples > 0 ? sum / (double)samples : double.MaxValue;
			changeRatios[index] = samples > 0 ? changed / (double)samples : 1.0;
		}
		int middleStart = blocks / 4;
		int middleEnd = blocks - blocks / 4;
		int middleCount = middleEnd - middleStart;
		int movingCount = 0;
		for (int index = middleStart; index < middleEnd; index++)
		{
			if (IsMovingColumn(differences[index], changeRatios[index]))
			{
				movingCount++;
			}
		}
		// 稀疏文字只会改变少数列块。先验证分散的文字变化，再寻找有可见分隔线的静止面板。
		sparse = movingCount * 2 < middleCount;
		if (sparse)
		{
			int active = 0;
			for (int index = 0; index < blocks; index++)
				if (differences[index] > 2 && changeRatios[index] > 0.015) active++;
			if (active >= 2)
			{
				left = FindPanelEdge(prev, next, top, height - bottom, false);
				right = FindPanelEdge(prev, next, top, height - bottom, true);
				if (left + right > 0 && left + right <= width * FixedColumnMaximumRatio)
				{
					return true;
				}
				left = right = 0;
			}
		}
		if (middleCount <= 0 || sparse)
		{
			reason = $"中间内容未移动 {movingCount}/{middleCount}";
			return false;
		}
		int leftBlocks = 0;
		while (leftBlocks < blocks && IsStaticColumn(differences[leftBlocks], changeRatios[leftBlocks]))
		{
			leftBlocks++;
		}
		int rightBlocks = 0;
		while (rightBlocks < blocks - leftBlocks
			&& IsStaticColumn(differences[blocks - 1 - rightBlocks], changeRatios[blocks - 1 - rightBlocks]))
		{
			rightBlocks++;
		}
		int leftPixels = leftBlocks * block;
		int rightPixels = rightBlocks * block;
		int minimumFixed = Math.Max(8, width / 40);
		if (leftPixels < minimumFixed)
		{
			leftPixels = 0;
		}
		if (rightPixels < minimumFixed)
		{
			rightPixels = 0;
		}
		if (leftPixels == 0 && rightPixels == 0)
		{
			reason = $"边缘未达到最小固定宽度 左={leftPixels} 右={rightPixels}";
			return false;
		}
		if (leftPixels + rightPixels > width * FixedColumnMaximumRatio)
		{
			reason = $"固定列合计过宽 {leftPixels}+{rightPixels}/{width}";
			return false;
		}
		left = leftPixels;
		right = rightPixels;
		return true;
	}

	// 空白边距也可能属于正文。仅在两帧中都存在连续纵向分隔线且外侧静止时认定面板。
	private static int FindPanelEdge(ScreenFrame prev, ScreenFrame next, int start, int end, bool right)
	{
		int width = prev.Width;
		int min = Math.Max(8, width / 40);
		int step = Math.Max(1, (end - start) / 100);
		int best = 0;
		int dir = right ? -1 : 1;
		int origin = right ? width - 1 : 0;
		for (int x = 0; x < width * 2 / 5; x++)
		{
			int samples = 0, changed = 0, divider = 0;
			for (int y = start; y < end; y += step)
			{
				int i = y * width + origin + dir * x;
				if (Math.Abs(prev.Gray[i] - next.Gray[i]) > FixedColumnChangePixel) changed++;
				// 窄滚动条的轨道可能只有 8~16 像素宽，滑块本身也会移动。
				int threshold = x <= 20 ? 7 : 12;
				if ((x >= min || x is >= 6 and <= 20)
					&& Math.Abs(prev.Gray[i] - prev.Gray[i - dir]) >= threshold
					&& Math.Abs(next.Gray[i] - next.Gray[i - dir]) >= threshold)
					divider++;
				samples++;
			}
			if (divider * 4 >= samples * 3) best = x;
			if (changed * 20 > samples && (x >= 20 || changed * 3 > samples)) break;
		}
		return best;
	}

	private static bool IsStaticColumn(double mean, double ratio)
	{
		return mean <= FixedColumnDifferenceCeiling || ratio <= FixedColumnStaticRatio;
	}

	private static bool IsMovingColumn(double mean, double ratio)
	{
		return mean > FixedColumnMotionFloor && ratio > FixedColumnMotionRatio;
	}

	private static bool IsStaticColumnPixels(
		ScreenFrame prev,
		ScreenFrame next,
		int width,
		int height,
		int column,
		int rowStep, int top, int bottom)
	{
		int changed = 0;
		int samples = 0;
		for (int y = top; y < height - bottom; y += rowStep)
		{
			int index = y * width + column;
			if (Math.Abs(prev.Gray[index] - next.Gray[index]) > FixedColumnChangePixel)
			{
				changed++;
			}
			samples++;
		}
		return samples > 0 && changed / (double)samples <= FixedColumnSingleColumnRatio;
	}

	// 块边界是粗粒度的：交界处的列块一半固定、一半内容，会被判成「在动」，
	// 识别出的固定列因此比真实少几像素，长图边缘会残留一条重复竖条。
	// 这里按列把边界补齐（只在「首帧保留一屏」的填充模式下使用）。
	internal static void RefineFixedColumnEdges(
		ScreenFrame prev,
		ScreenFrame next,
		ref int left,
		ref int right, int top = 0, int bottom = 0)
	{
		int width = Math.Min(prev.Width, next.Width);
		int height = Math.Min(prev.Height, next.Height);
		if (width <= 0
			|| height <= 0
			|| prev.Gray.Length < width * height
			|| next.Gray.Length < width * height)
		{
			return;
		}
		int block = Math.Max(4, width / 64);
		int rowStep = Math.Max(2, height / 160);
		if (left > 0)
		{
			int limit = Math.Min(width - right, left + block);
			while (left < limit && IsStaticColumnPixels(prev, next, width, height, left, rowStep, top, bottom))
			{
				left++;
			}
		}
		if (right > 0)
		{
			int floor = Math.Max(left, width - right - block);
			while (right > 0
				&& width - right - 1 >= floor
				&& IsStaticColumnPixels(prev, next, width, height, width - right - 1, rowStep, top, bottom))
			{
				right++;
			}
		}
	}

	internal static readonly (double Left, double Right)[] CenterBands =
	{
		(0.16, 0.84),
		(0.20, 0.76),
		(0.24, 0.70),
		(0.28, 0.72),
		(0.30, 0.68)
	};

	private static int EstimateColumnShift(byte[] prev, byte[] next, int width, int height)
	{
		int columnStep = width > 768 ? 6 : 3;
		double[] prevMeans = new double[height];
		double[] nextMeans = new double[height];
		for (int row = 0; row < height; row++)
		{
			int offset = row * width;
			long prevSum = 0L;
			long nextSum = 0L;
			int samples = 0;
			for (int column = 0; column < width; column += columnStep)
			{
				prevSum += prev[offset + column];
				nextSum += next[offset + column];
				samples++;
			}
			prevMeans[row] = prevSum / (double)samples;
			nextMeans[row] = nextSum / (double)samples;
		}
		int maximumShift = height - MinOverlapFor(height) - 1;
		int rowStep = Math.Max(2, height / 260);
		double bestScore = double.MaxValue;
		int bestShift = 0;
		for (int shift = 8; shift <= maximumShift; shift += 4)
		{
			double downScore = ProfileScore(prevMeans, nextMeans, height, shift, rowStep);
			if (downScore < bestScore)
			{
				bestScore = downScore;
				bestShift = shift;
			}
			double upScore = ProfileScore(prevMeans, nextMeans, height, -shift, rowStep);
			if (upScore < bestScore)
			{
				bestScore = upScore;
				bestShift = -shift;
			}
		}
		if (bestShift == 0)
		{
			return 0;
		}
		int magnitude = Math.Abs(bestShift);
		for (int shift = Math.Max(8, magnitude - 4); shift <= Math.Min(maximumShift, magnitude + 4); shift++)
		{
			double downScore = ProfileScore(prevMeans, nextMeans, height, shift, 1);
			if (downScore < bestScore)
			{
				bestScore = downScore;
				bestShift = shift;
			}
			double upScore = ProfileScore(prevMeans, nextMeans, height, -shift, 1);
			if (upScore < bestScore)
			{
				bestScore = upScore;
				bestShift = -shift;
			}
		}
		return bestShift;
	}

	private static double ProfileScore(double[] prevMeans, double[] nextMeans, int height, int shift, int rowStep)
	{
		int magnitude = Math.Abs(shift);
		int overlap = height - magnitude;
		if (overlap < MinOverlapFor(height))
		{
			return double.MaxValue;
		}
		int prevStart = shift >= 0 ? magnitude : 0;
		int nextStart = shift >= 0 ? 0 : magnitude;
		double sum = 0.0;
		int samples = 0;
		for (int row = 0; row < overlap; row += rowStep)
		{
			sum += Math.Abs(prevMeans[prevStart + row] - nextMeans[nextStart + row]);
			samples++;
		}
		return samples > 0 ? sum / samples : double.MaxValue;
	}

	// 只有重叠区唯一时才延伸小选区。空白和重复纹理不提供可靠位移。
	internal static bool TrySmallShift(ScreenFrame prev, ScreenFrame next, out int shift)
	{
		int w = prev.Width, h = prev.Height;
		shift = 0;
		if (next.Width != w || next.Height != h || w < 1 || h < 1) return false;
		if (prev.Gray.AsSpan().SequenceEqual(next.Gray)) return true;
		int min = Math.Max(3, h / 4);
		for (int d = min - h; d <= h - min; d++)
		{
			if (d == 0) continue;
			int n = w * (h - Math.Abs(d));
			if (!prev.Gray.AsSpan(w * Math.Max(0, d), n)
				.SequenceEqual(next.Gray.AsSpan(w * Math.Max(0, -d), n))) continue;
			if (shift != 0) return false;
			shift = d;
		}
		return shift != 0;
	}

	// 在旧设置声称静止的区域寻找随正文一起移动的笔画。时钟、光标等局部重绘不算。
	internal static int CheckFixedBand(ScreenFrame prev, ScreenFrame next, int dh, int inset, bool bottom)
	{
		int w = prev.Width, h = prev.Height, distance = Math.Abs(dh);
		if (inset <= 0 || distance == 0 || distance >= h || next.Width != w || next.Height != h) return inset;
		var before = dh > 0 ? prev.Gray : next.Gray;
		var after = dh > 0 ? next.Gray : prev.Gray;
		int hits = 0, first = 0;
		for (int margin = 0; margin < Math.Min(inset, h - distance); margin++)
		{
			int y = bottom ? h - 1 - margin - distance : margin;
			int a = (y + distance) * w, b = y * w;
			int changes = 0;
			for (int x = 0; x < w; x += 16)
			{
				int len = Math.Min(16, w - x);
				if (!before.AsSpan(a + x, len).SequenceEqual(after.AsSpan(b + x, len))) continue;
				int offset = bottom ? a : b;
				for (int i = offset + x; i < offset + x + len; i++)
					if (Math.Abs(before[i] - after[i]) > 12) changes++;
				if (changes >= Math.Min(6, w)) break;
			}
			if (changes < Math.Min(6, w)) continue;
			if (++hits == 1) first = margin;
			if (hits < 4) continue;
			// 只接受两帧都有的横向分隔线，不把正文空白当成固定栏。
			int step = bottom ? w : -w;
			for (int edge = first; edge > 0; edge--)
			{
				int start = (bottom ? h - 1 - edge : edge) * w + w / 4, edges = 0;
				for (int i = start; i < start + w / 2; i += 4)
					if (Math.Abs(before[i] - before[i + step]) > 8 && Math.Abs(after[i] - after[i + step]) > 8) edges++;
				if (edges * 5 >= w / 2 && edges > 0) return edge;
			}
			return 0;
		}
		return inset;
	}

	// 稀疏文字的整行均差很小，4px 的滚动容易被判为静止。
	// 用变化区域中只出现一次的行投票，再逐行检查整段重叠，拒绝周期和局部动画干扰。
	internal static bool TryExactTextShift(ScreenFrame prev, ScreenFrame next, int manualTop, int manualBottom,
		out int shift, out int top, out int bottom)
	{
		int w = prev.Width, h = prev.Height;
		top = manualTop;
		bottom = manualBottom;
		shift = 0;
		if (w < 480 || h < 160 || w != next.Width || h != next.Height
			|| prev.Gray.Length != w * h || next.Gray.Length != w * h) return false;

		int minX = w, maxX = -1;
		int first = h, last = -1, changed = 0;
		// 屏幕边缘可能包含滚动条。仅用足够宽的变化定位正文，避免时钟跳字干扰边界。
		const int margin = 16;
		for (int y = top; y < h - bottom; y++)
		{
			int i = y * w;
			if (prev.Gray.AsSpan(i, w).SequenceEqual(next.Gray.AsSpan(i, w))) continue;
			int rowChanges = 0, x0 = w, x1 = -1;
			for (int x = margin; x < w - margin; x += 4)
			{
				if (Math.Abs(prev.Gray[i + x] - next.Gray[i + x]) <= 12) continue;
				rowChanges++;
				x0 = Math.Min(x0, x);
				x1 = x;
			}
			if (rowChanges < 4) continue;
			first = Math.Min(first, y);
			last = y;
			changed += rowChanges;
			minX = Math.Min(minX, x0);
			maxX = Math.Max(maxX, x1);
			// 候选位移仍须通过下方整个重叠区的逐像素核对。
			if (changed > w * (h - top - bottom) / 20) return false;
		}
		if (last - first < 60 || changed < 40 || maxX - minX < 32) return false;
		int left = Math.Max(margin, minX - 8);
		int count = Math.Min(w - margin, maxX + 9) - left;
		// 只在静止边缘内寻找贯穿正文宽度的分隔线，不把段落空白算入固定栏。
		if (top == 0) top = FindSeparator(first, -1);
		if (bottom == 0) bottom = FindSeparator(last, 1);
		int end = h - bottom;
		if (end - top < 120) return false;
		var rows = new Dictionary<int, int>();
		for (int y = top; y < end; y++)
		{
			int key = RowKey(prev.Gray, y);
			if (!rows.TryAdd(key, y)) rows[key] = -1;
		}
		int[] votes = new int[2 * h];
		int best = 0, total = 0;
		for (int y = top; y < end; y++)
		{
			if (!rows.TryGetValue(RowKey(next.Gray, y), out int source) || source < 0 || source == y) continue;
			total++;
			int n = ++votes[h + source - y];
			if (n > best)
			{
				best = n;
				shift = source - y;
			}
		}
		if (best < 8 || best * 3 < total * 2 || end - top - Math.Abs(shift) < MinOverlapFor(end - top))
			return false;
		int firstMatch = h, lastMatch = -1;
		for (int y = top + Math.Max(0, -shift); y < end - Math.Max(0, shift); y++)
		{
			int i = y * w + left;
			var row = next.Gray.AsSpan(i, count);
			if (!row.SequenceEqual(prev.Gray.AsSpan(i + shift * w, count))) return false;
			if (!row.SequenceEqual(prev.Gray.AsSpan(i, count)))
			{
				firstMatch = Math.Min(y, firstMatch);
				lastMatch = y;
			}
		}
		return lastMatch - firstMatch >= 48;

		int RowKey(byte[] gray, int y)
		{
			int value = 17;
			int offset = y * w + left;
			for (int i = offset; i < offset + count; i += 2)
				value = unchecked(value * 31 + gray[i]);
			return value;
		}

		int FindSeparator(int start, int dir)
		{
			for (int y = start; y + dir >= 0 && y + dir < h; y += dir)
			{
				int edges = 0;
				int i = y * w + w / 4;
				for (int x = i; x < i + w / 2; x += 4)
					if (Math.Abs(prev.Gray[x] - prev.Gray[x + dir * w]) > 8
						&& Math.Abs(next.Gray[x] - next.Gray[x + dir * w]) > 8) edges++;
				if (edges * 5 >= w / 2) return dir < 0 ? y : h - y - 1;
			}
			return 0;
		}
	}

	internal static bool ValidateScrollShift(
		ScreenFrame prev,
		ScreenFrame next,
		int dh,
		ref int fixedTopRows,
		ref int fixedBottomRows,
		ScreenFrame? first,
		out string reason,
		int hint = 0, int manualTop = 0, int manualBottom = 0)
	{
		reason = string.Empty;
		if (dh == 0)
		{
			// 有滚轮输入却被判成零位移时，再用严格静止判定复核一次：
			// 若画面其实仍在变化，直接按零位移拼接会把已有内容重复一遍。
			int zeroWidth = Math.Min(prev.Width, next.Width);
			int zeroHeight = Math.Min(prev.Height, next.Height);
			if (hint != 0
				&& zeroWidth > 0
				&& zeroHeight >= 24
				&& prev.Gray.Length >= zeroWidth * zeroHeight
				&& next.Gray.Length >= zeroWidth * zeroHeight
				&& !TryEstimateNoMotion(prev.Gray, next.Gray, zeroWidth, zeroHeight, allowLargeDynamicArea: false, out _))
			{
				reason = "有滚动输入但画面仍在变化";
				return false;
			}
			return true;
		}
		int expectedShift = Math.Abs(hint);
		int detectedShift = Math.Abs(dh);
		// 检测位移与滚轮估计差太多时拒绝：偏小通常是页面还没绘制完，
		// 偏大通常是内容周期性重复导致的错误匹配。允许的偏差收窄到 40 行，
		// 真正的大跨度滚动由“跨度超限自动回滚补齐”兜底。
		if (expectedShift >= 12
			&& Math.Abs(detectedShift - expectedShift) > Math.Max(40, expectedShift / 2))
		{
			reason = $"滚动跨度异常 dh={detectedShift} hint={expectedShift}";
			return false;
		}
		if (expectedShift >= 12 && Math.Sign(dh) != Math.Sign(hint))
		{
			reason = $"滚动方向相反 dh={dh} hint={hint}";
			return false;
		}
		if (expectedShift >= 32 && detectedShift <= Math.Max(6, expectedShift / 8))
		{
			reason = $"滚动幅度过小 dh={detectedShift} hint={expectedShift}";
			return false;
		}
		int width = Math.Min(prev.Width, next.Width);
		int height = Math.Min(prev.Height, next.Height);
		if (width <= 0 || height < 24 || prev.Gray.Length < width * height || next.Gray.Length < width * height)
		{
			reason = "尺寸无效";
			return false;
		}
		if (manualTop > 0) fixedTopRows = manualTop;
		else if (fixedTopRows > 0
			&& first != null
			&& !EdgeBandMatches(first, next, width, height, fixedTopRows, top: true))
		{
			if (!EdgeBandMatches(prev, next, width, height, fixedTopRows, top: true))
			{
				fixedTopRows = 0;
			}
		}
		if (manualBottom == 0 && fixedBottomRows > 0
			&& first != null
			&& fixedBottomRows < Math.Max(8, height / 20))
		{
			fixedBottomRows = 0;
		}
		if (manualBottom == 0 && fixedBottomRows > 0
			&& first != null
			&& !EdgeBandMatches(first, next, width, height, fixedBottomRows, top: false))
		{
			if (EdgeBandMatches(prev, next, width, height, fixedBottomRows, top: false))
			{
				reason = "底部未刷新";
				return false;
			}
			fixedBottomRows = 0;
		}
		if (manualBottom > 0) fixedBottomRows = manualBottom;
		int maximumInsets = height - MinOverlapFor(height);
		fixedTopRows = Math.Clamp(fixedTopRows, 0, maximumInsets);
		fixedBottomRows = Math.Clamp(fixedBottomRows, 0, maximumInsets - fixedTopRows);
		if (TraceEnabled)
		{
			Console.WriteLine($"TRACE validate dh={dh} fixed={fixedTopRows}/{fixedBottomRows} width={width} height={height}");
		}
		int contentTop = fixedTopRows;
		int contentBottom = height - fixedBottomRows;
		int shift = Math.Abs(dh);
		int contentHeight = contentBottom - contentTop;
		int overlap = contentHeight - shift;
		if (overlap < MinOverlapFor(contentHeight))
		{
			reason = "重叠不足";
			return false;
		}
		int prevStart = contentTop + Math.Max(0, dh);
		int nextStart = contentTop + Math.Max(0, -dh);
		bool[] prevStructured = new bool[height];
		bool[] nextStructured = new bool[height];
		for (int row = contentTop; row < contentBottom; row++)
		{
			prevStructured[row] = RowHasStructure(prev.Gray, width, row, 4);
			nextStructured[row] = RowHasStructure(next.Gray, width, row, 4);
		}
		int seamStep = Math.Max(1, overlap / 90);
		int evidenced = 0;
		int structuredSeamRows = 0;
		int seamFixedRows = 0;
		int seamGoodRows = 0;
		double seamShiftSum = 0;
		double seamZeroSum = 0;
		int seamBadRows = 0;
		const int tearSegments = 8;
		double[] tearSegmentSums = new double[tearSegments];
		int[] tearSegmentRows = new int[tearSegments];
		int[,] tearSamplePrev = new int[tearSegments, 3];
		int[,] tearSampleNext = new int[tearSegments, 3];
		for (int row = 0; row < overlap; row += seamStep)
		{
			int prevRow = prevStart + row;
			int nextRow = nextStart + row;
			if (prevRow < contentTop
				|| prevRow >= contentBottom
				|| nextRow < contentTop
				|| nextRow >= contentBottom)
			{
				continue;
			}
			if (!prevStructured[prevRow] && !nextStructured[nextRow])
			{
				continue;
			}
			long shiftTotal = 0;
			long zeroTotal = 0;
			int samples = 0;
			int zeroSamples = 0;
			for (int column = 0; column < width; column += 4)
			{
				shiftTotal += Math.Abs(prev.Gray[prevRow * width + column] - next.Gray[nextRow * width + column]);
				zeroTotal += Math.Abs(prev.Gray[prevRow * width + column] - next.Gray[prevRow * width + column]);
				samples++;
				zeroSamples++;
			}
			if (samples == 0)
			{
				continue;
			}
			double rowShift = shiftTotal / (double)samples;
			double rowZero = zeroTotal / (double)zeroSamples;
			structuredSeamRows++;
			if (rowZero <= 3.0)
			{
				seamFixedRows++;
				continue;
			}
			seamShiftSum += rowShift;
			seamZeroSum += rowZero;
			if (rowShift > 12.0)
			{
				seamBadRows++;
			}
			else if (rowShift <= 8.0)
			{
				seamGoodRows++;
			}
			int tearSegment = Math.Min(tearSegments - 1, row * tearSegments / overlap);
			if (tearSegmentRows[tearSegment] < 3)
			{
				tearSamplePrev[tearSegment, tearSegmentRows[tearSegment]] = prevRow;
				tearSampleNext[tearSegment, tearSegmentRows[tearSegment]] = nextRow;
			}
			tearSegmentSums[tearSegment] += rowShift;
			tearSegmentRows[tearSegment]++;
			evidenced++;
		}
		if (structuredSeamRows >= 6 && seamFixedRows >= structuredSeamRows - 1 && seamShiftSum < 0.5)
		{
			reason = "接缝未刷新（画面未变化）";
			return false;
		}
		if (evidenced >= 4)
		{
			// 帧内撕裂：画面上下半部对应不同滚动位置（常见于滚动动画中途抓帧）。
			// 正确位移下各段接缝都应接近 0；若相邻两段一段几乎完全对齐、另一段明显错位，
			// 且错位段的内容能在上一帧更早的位置找到（只是滞后，不是真的新内容），
			// 说明这一帧内部已经裂开，拼接会把文字切成两半。动态内容不满足滞后匹配，因此不会误拒。
			for (int index = 0; index + 1 < tearSegments; index++)
			{
				if (tearSegmentRows[index] < 3 || tearSegmentRows[index + 1] < 3)
				{
					continue;
				}
				double firstSegment = tearSegmentSums[index] / tearSegmentRows[index];
				double secondSegment = tearSegmentSums[index + 1] / tearSegmentRows[index + 1];
				double lowerSegment = Math.Min(firstSegment, secondSegment);
				double higherSegment = Math.Max(firstSegment, secondSegment);
				if (higherSegment < 14.0 || lowerSegment > 1.0 || higherSegment - lowerSegment < 13.0)
				{
					continue;
				}
				int mismatchSegment = firstSegment >= secondSegment ? index : index + 1;
				double bestLagSad = double.MaxValue;
				int samples = Math.Min(3, tearSegmentRows[mismatchSegment]);
				for (int sample = 0; sample < samples; sample++)
				{
					int samplePrevRow = tearSamplePrev[mismatchSegment, sample];
					int sampleNextRow = tearSampleNext[mismatchSegment, sample];
					for (int lag = 4; lag <= 64; lag += 2)
					{
						int candidate = samplePrevRow - lag;
						if (candidate < contentTop)
						{
							break;
						}
						double sad = EdgeSad(prev.Gray, next.Gray, width, candidate, sampleNextRow, 1);
						if (sad < bestLagSad)
						{
							bestLagSad = sad;
						}
					}
				}
				if (bestLagSad <= 2.5)
				{
					reason = $"帧内撕裂 段{index}={firstSegment:F1} 段{index + 1}={secondSegment:F1} 滞后匹配={bestLagSad:F1}";
					return false;
				}
			}
			double seamShift = seamShiftSum / evidenced;
			double seamZero = seamZeroSum / evidenced;
			double seamBadFraction = seamBadRows / (double)evidenced;
			bool smallSeam = seamShift <= 28.0;
			if (TraceEnabled)
			{
				Console.WriteLine($"TRACE seam dh={dh} shift={seamShift:F1} zero={seamZero:F2} bad={seamBadFraction:F2} good={seamGoodRows}/{evidenced}");
			}
			int minimumGoodRows = Math.Max(3, evidenced / 5);
			int maximumBadRows = Math.Max(4, (evidenced * 3) / 5);
			if (seamZero <= 0.75
				&& seamShift >= (smallSeam ? 24.0 : 2.5)
				&& seamGoodRows < minimumGoodRows)
			{
				reason = $"接缝未刷新 shift={seamShift:F1}";
				return false;
			}
			bool severeBad = seamBadRows >= maximumBadRows
				&& seamGoodRows < minimumGoodRows
				&& (!smallSeam || seamBadFraction >= 0.92 || seamShift >= 40.0);
			if (severeBad)
			{
				reason = $"接缝错位 shift={seamShift:F1} bad={seamBadFraction:F2} good={seamGoodRows}/{evidenced}";
				return false;
			}
			if (seamShift >= (smallSeam ? 24.0 : 20.0)
				&& seamBadRows >= (evidenced * 3) / 4)
			{
				reason = $"接缝错位 shift={seamShift:F1} bad={seamBadFraction:F2}";
				return false;
			}
		}
		if (dh > 0 && overlap >= 60)
		{
			int edgeRows = Math.Min(40, overlap / 2);
			int nextEdgeStart = nextStart + overlap - edgeRows;
			int prevEdgeStart = prevStart + overlap - edgeRows;
			double edgeZero = EdgeSad(prev.Gray, next.Gray, width, prevEdgeStart, nextEdgeStart, edgeRows);
			if (TraceEnabled)
			{
				Console.WriteLine($"TRACE bottom edgeZeroCandidate={edgeZero:F2}");
			}
			if (edgeZero >= 10.0)
			{
				int windowRows = Math.Min(160, overlap);
				int nextWindowStart = nextStart + overlap - windowRows;
				int prevWindowStart = prevStart + overlap - windowRows;
				int bestRun = 0;
				int bestOffset = 0;
				double bestRunAverage = double.MaxValue;
				int bestStructuredRun = 0;
				for (int offset = -64; offset <= 64; offset += 2)
				{
					if (offset == 0)
					{
						continue;
					}
					int candidatePrev = prevWindowStart + offset;
					if (candidatePrev < contentTop)
					{
						continue;
					}
					int availableRows = Math.Min(windowRows, contentBottom - candidatePrev);
					if (availableRows < 40)
					{
						continue;
					}
					int run = 0;
					int structuredRun = 0;
					double runSum = 0.0;
					for (int row = 0; row < availableRows; row++)
					{
						double sad = EdgeSad(prev.Gray, next.Gray, width, candidatePrev + row, nextWindowStart + row, 1);
						if (sad <= 5.0)
						{
							run++;
							if (prevStructured[candidatePrev + row])
							{
								structuredRun++;
							}
							runSum += sad;
							if (run > bestRun)
							{
								bestRun = run;
								bestOffset = offset;
								bestRunAverage = runSum / run;
								bestStructuredRun = structuredRun;
							}
						}
						else
						{
							run = 0;
							structuredRun = 0;
							runSum = 0.0;
						}
					}
				}
				int minimumMisalignedRun = Math.Max(64, windowRows * 3 / 4);
				int minimumStructuredRun = Math.Max(12, bestRun / 5);
				if (TraceEnabled)
				{
					Console.WriteLine($"TRACE bottom edgeZero={edgeZero:F2} offset={bestOffset} run={bestRun} structured={bestStructuredRun}/{minimumStructuredRun} avg={bestRunAverage:F2} minimum={minimumMisalignedRun}");
				}
				bool structuredEvidence = bestStructuredRun >= minimumStructuredRun;
				bool exactShortOffset = structuredEvidence && bestRun >= 40 && bestRunAverage <= 1.2;
				bool longOffset = structuredEvidence && bestRun >= minimumMisalignedRun;
				if ((exactShortOffset || longOffset) && Math.Abs(bestOffset) >= 4)
				{
					reason = $"底部错位 offset={bestOffset} run={bestRun}";
					return false;
				}
			}
			if (overlap >= 700)
			{
			if (TraceEnabled)
			{
				Console.WriteLine($"TRACE append gate overlap={overlap} shift={shift} height={height}");
			}
			int appendStart = contentBottom - shift;
			int appendRows = Math.Min(160, shift);
			int nearMinimumRun = Math.Max(60, appendRows * 2 / 5);
			for (int offset = -64; offset <= 64; offset++)
			{
				if (offset == 0)
				{
					continue;
				}
				if (offset % 16 == 0)
				{
					continue;
				}
				int candidatePrev = appendStart + offset;
				if (candidatePrev < contentTop)
				{
					continue;
				}
				int availableRows = Math.Min(appendRows, contentBottom - candidatePrev);
				if (availableRows < nearMinimumRun)
				{
					continue;
				}
				int run = 0;
				int longestRun = 0;
				double runSum = 0.0;
				double longestAverage = double.MaxValue;
				for (int row = 0; row < availableRows; row++)
				{
					double sad = EdgeSad(
						prev.Gray,
						next.Gray,
						width,
						candidatePrev + row,
						appendStart + row,
						1);
					if (sad > 1.2 && candidatePrev + row + 1 < contentBottom)
					{
						int firstRow = (candidatePrev + row) * width;
						int secondRow = firstRow + width;
						int nextRow = (appendStart + row) * width;
						long blendTotal = 0L;
						int blendSamples = 0;
						for (int column = 0; column < width; column += 4)
						{
							int blend = (prev.Gray[firstRow + column] + prev.Gray[secondRow + column]) / 2;
							blendTotal += Math.Abs(blend - next.Gray[nextRow + column]);
							blendSamples++;
						}
						if (blendSamples > 0)
						{
							sad = Math.Min(sad, blendTotal / (double)blendSamples);
						}
					}
					if (sad <= 3.0)
					{
						run++;
						runSum += sad;
						if (run > longestRun)
						{
							longestRun = run;
							longestAverage = runSum / run;
						}
					}
					else
					{
						run = 0;
						runSum = 0.0;
					}
				}
				if (TraceEnabled && longestRun >= 20)
				{
					Console.WriteLine($"TRACE append offset={offset} run={longestRun} avg={longestAverage:F2}");
				}
				if (longestRun >= nearMinimumRun && longestAverage <= 1.0)
				{
					reason = $"底部内容重复 offset={offset} run={longestRun}";
					return false;
				}
			}
			}
		}
		if (AppendBlockRepeatsPrevious(
			prev,
			next,
			width,
			height,
			dh,
			contentTop,
			contentBottom,
			prevStructured,
			nextStructured))
		{
			reason = "新增条带重复";
			return false;
		}
		return true;
	}

	private static double EdgeSad(byte[] prev, byte[] next, int width, int prevStart, int nextStart, int rows)
	{
		long total = 0L;
		int samples = 0;
		for (int row = 0; row < rows; row++)
		{
			int prevOffset = (prevStart + row) * width;
			int nextOffset = (nextStart + row) * width;
			for (int column = 0; column < width; column += 4)
			{
				total += Math.Abs(prev[prevOffset + column] - next[nextOffset + column]);
				samples++;
			}
		}
		return samples > 0 ? total / (double)samples : double.MaxValue;
	}

	// 诊断用：正确位移时，上一帧底部 shift 行与下一帧顶部 shift 行应是不同内容；
	// 如果两者高度相似，说明这个位移把已有内容又拼了一遍（重复/错位）。
	internal static double MeasureSeamRepeat(ScreenFrame prev, ScreenFrame next, int dh)
	{
		int width = Math.Min(prev.Width, next.Width);
		int height = Math.Min(prev.Height, next.Height);
		int shift = Math.Abs(dh);
		if (width <= 0 || shift < 4 || shift >= height - 4
			|| prev.Gray.Length < width * height
			|| next.Gray.Length < width * height)
		{
			return double.MaxValue;
		}
		return EdgeSad(prev.Gray, next.Gray, width, height - shift, 0, shift);
	}

	private static bool AppendBlockRepeatsPrevious(
		ScreenFrame prev,
		ScreenFrame next,
		int width,
		int height,
		int dh,
		int contentTop,
		int contentBottom,
		bool[] prevStructured,
		bool[] nextStructured)
	{
		int shift = Math.Abs(dh);
		if (shift < 8 || shift >= contentBottom - contentTop - MinOverlapFor(height))
		{
			return false;
		}
		int appendStart = dh > 0 ? contentBottom - shift : contentTop;
		int appendEnd = dh > 0 ? contentBottom : contentTop + shift;
		int appendRows = Math.Max(1, appendEnd - appendStart);
		int requiredRun = Math.Max(10, Math.Min(20, shift / 3));
		int maximumEarlier = Math.Min(shift - 4, 128);
		int bestEarlier = -1;
		double bestAverage = double.MaxValue;
		int exactEnd = Math.Min(16, maximumEarlier);
		for (int earlier = 0; earlier <= exactEnd; earlier++)
		{
			var scanned = ScanEarlier(earlier);
			if (IsDuplicate(earlier, scanned))
			{
				return true;
			}
			if (scanned.Structured >= 8 && scanned.Average < bestAverage)
			{
				bestAverage = scanned.Average;
				bestEarlier = earlier;
			}
		}
		int coarseStart = (exactEnd / 4 + 1) * 4;
		for (int earlier = coarseStart; earlier <= maximumEarlier; earlier += 4)
		{
			var scanned = ScanEarlier(earlier);
			if (IsDuplicate(earlier, scanned))
			{
				return true;
			}
			if (scanned.Structured >= 8 && scanned.Average < bestAverage)
			{
				bestAverage = scanned.Average;
				bestEarlier = earlier;
			}
		}
		if (bestEarlier >= 0 && bestAverage <= 8.0)
		{
			int refineStart = Math.Max(0, bestEarlier - 3);
			int refineEnd = Math.Min(maximumEarlier, bestEarlier + 3);
			for (int earlier = refineStart; earlier <= refineEnd; earlier++)
			{
				if (earlier % 4 == 0)
				{
					continue;
				}
				var scanned = ScanEarlier(earlier);
				if (IsDuplicate(earlier, scanned))
				{
					return true;
				}
			}
		}
		return false;

		bool IsDuplicate(int earlier, (int Run, int Structured, double Average) scanned)
		{
			// 只有“新增条带几乎整条与更早条带相同”才判重复。
			// 旧阈值（1/3 条带）会把表格/卡片列表等周期内容误判为重复拼接。
			int minimumRun = Math.Max(requiredRun, (appendRows * 9 + 9) / 10);
			if (earlier > 40)
			{
				minimumRun = Math.Max(minimumRun, appendRows * 3 / 4);
			}
			return scanned.Run >= minimumRun
				&& scanned.Structured >= minimumRun + 4
				&& scanned.Average <= 3.0;
		}

		(int Run, int Structured, double Average) ScanEarlier(int earlier)
		{
			int run = 0;
			int longestRun = 0;
			int structured = 0;
			double errorSum = 0;
			for (int row = appendStart; row < appendEnd; row++)
			{
				int previousRow = row + earlier;
				if (previousRow >= contentBottom)
				{
					break;
				}
				if (!nextStructured[row] && !prevStructured[previousRow])
				{
					continue;
				}
				long total = 0;
				int samples = 0;
				for (int column = 0; column < width; column += 16)
				{
					total += Math.Abs(next.Gray[row * width + column] - prev.Gray[previousRow * width + column]);
					samples++;
				}
				double difference = samples > 0 ? total / (double)samples : double.MaxValue;
				if (difference > 5.0 && previousRow + 1 < contentBottom)
				{
					long blendTotal = 0;
					int blendSamples = 0;
					for (int column = 0; column < width; column += 16)
					{
						int blend = (prev.Gray[previousRow * width + column] + prev.Gray[(previousRow + 1) * width + column]) / 2;
						blendTotal += Math.Abs(next.Gray[row * width + column] - blend);
						blendSamples++;
					}
					if (blendSamples > 0)
					{
						difference = Math.Min(difference, blendTotal / (double)blendSamples);
					}
				}
				structured++;
				errorSum += difference;
				if (difference <= 5.0)
				{
					run++;
					longestRun = Math.Max(longestRun, run);
					continue;
				}
				run = 0;
			}
			double average = structured > 0 ? errorSum / structured : double.MaxValue;
			if (TraceEnabled && longestRun >= requiredRun)
			{
				Console.WriteLine($"TRACE repeat earlier={earlier} run={longestRun} structured={structured} avg={average:F2}");
			}
			return (longestRun, structured, average);
		}
	}

	private static bool EdgeBandMatches(
		ScreenFrame first,
		ScreenFrame current,
		int width,
		int height,
		int rows,
		bool top)
	{
		if (rows <= 0)
		{
			return true;
		}
		if (first.Gray.Length < width * height || current.Gray.Length < width * height)
		{
			return false;
		}
		int start = top ? 0 : height - rows;
		long total = 0;
		int samples = 0;
		for (int row = start; row < start + rows; row++)
		{
			for (int column = 0; column < width; column += 4)
			{
				total += Math.Abs(first.Gray[row * width + column] - current.Gray[row * width + column]);
				samples++;
			}
		}
		return samples > 0 && total / (double)samples <= 3.0;
	}

	public static bool IsNearlyStatic(ScreenFrame prev, ScreenFrame next, out double score)
	{
		score = double.MaxValue;
		int width = Math.Min(prev.Width, next.Width);
		int height = Math.Min(prev.Height, next.Height);
		if (width <= 0 || height <= 0 || prev.Width != next.Width || prev.Height != next.Height) return false;
		if (width < 32 || height < 120)
		{
			if (!prev.Gray.AsSpan().SequenceEqual(next.Gray)) return false;
			score = 0;
			return true;
		}
		return TryEstimateNoMotion(prev.Gray, next.Gray, width, height, allowLargeDynamicArea: true, out score);
	}

	public static bool IsSettled(ScreenFrame prev, ScreenFrame next, out double score)
	{
		if (!IsNearlyStatic(prev, next, out score))
		{
			return false;
		}
		if (prev.Width < 32 || prev.Height < 120) return true;
		if (!TryEstimateOffset(prev, next, out int dh, out double offsetScore))
		{
			score = offsetScore;
			return false;
		}
		score = offsetScore;
		return dh == 0;
	}

	// 判断连续两帧是否"足够接近静止"：用行差异中位数衡量。
	// 慢速滚动（每帧几行）仍会被视为稳定并立即处理；快速滚动中的大幅画面变化
	// 会被判为未稳定，从而等到页面绘制完成再抓帧，避免撕裂帧进入拼接。
	internal static bool IsStableEnough(ScreenFrame prev, ScreenFrame next, double maximumMedianRowDifference)
	{
		int width = Math.Min(prev.Width, next.Width);
		int height = Math.Min(prev.Height, next.Height);
		if (width <= 0
			|| height < 24
			|| prev.Gray.Length < width * height
			|| next.Gray.Length < width * height)
		{
			return false;
		}
		double[] differences = RowDifferences(prev.Gray, next.Gray, width, height);
		Array.Sort(differences);
		return differences[differences.Length / 2] <= maximumMedianRowDifference;
	}

	internal static bool TryEstimateRelativeOffset(
		ScreenFrame first,
		ScreenFrame frame,
		int cursor,
		out int dh,
		out double score,
		out int fixedTopRows,
		out int fixedBottomRows)
	{
		if (!TryEstimateOffset(first, frame, out int absoluteDh, out score, out fixedTopRows, out fixedBottomRows))
		{
			dh = 0;
			return false;
		}
		dh = absoluteDh - cursor;
		return true;
	}

	public static bool TryEstimateOffset(ScreenFrame prev, ScreenFrame next, out int dh, out double score, int hint = 0)
	{
		return TryEstimateOffset(prev, next, out dh, out score, out _, out _, hint);
	}

	public static bool TryEstimateOffset(ScreenFrame prev, ScreenFrame next, out int dh, out double score, out int fixedTopRows, out int fixedBottomRows, int hint = 0)
	{
		dh = 0;
		score = double.MaxValue;
		fixedTopRows = 0;
		fixedBottomRows = 0;
		int num = Math.Min(prev.Width, next.Width);
		int num2 = Math.Min(prev.Height, next.Height);
		if (num <= 0 || num2 < 24)
		{
			return false;
		}
		if (TryEstimateNoMotion(
			prev.Gray,
			next.Gray,
			num,
			num2,
			allowLargeDynamicArea: false,
			out double noMotionScore,
			out int strictChangedRows))
		{
			if (TryProbeCompactMotionBandOffset(prev.Gray, next.Gray, num, num2, hint, out int bandDh, out double bandScore))
			{
				if (TraceEnabled)
				{
					Console.WriteLine($"TRACE compact band found dh={bandDh} score={bandScore:F2}");
				}
				dh = bandDh;
				score = bandScore;
				return true;
			}
			if (TryConfirmHintedMotion(prev.Gray, next.Gray, num, num2, hint, out double hintedMotionScore))
			{
				if (TraceEnabled)
				{
					Console.WriteLine($"TRACE {num}x{num2} hint={hint} no-motion hinted score={hintedMotionScore:F2}");
				}
				dh = hint;
				score = hintedMotionScore;
				return true;
			}
			if (hint != 0)
			{
				if (strictChangedRows > 0 && HasPeriodicStructuredContent(prev.Gray, num, num2))
				{
					if (TraceEnabled)
					{
						Console.WriteLine($"TRACE {num}x{num2} hinted periodic motion ambiguous dh={hint}");
					}
					score = noMotionScore;
					return false;
				}
			}
			if (hint == 0 && HasPeriodicStructuredContent(prev.Gray, num, num2))
			{
				if (TraceEnabled)
				{
					Console.WriteLine($"TRACE {num}x{num2} no-motion periodic ambiguous");
				}
				score = noMotionScore;
				return false;
			}
			if (TraceEnabled)
			{
				Console.WriteLine($"TRACE {num}x{num2} hint={hint} no-motion strict score={noMotionScore:F2}");
			}
			dh = 0;
			score = noMotionScore;
			return true;
		}
		bool largeDynamicNoMotion = TryEstimateNoMotion(prev.Gray, next.Gray, num, num2, allowLargeDynamicArea: true, out double largeDynamicNoMotionScore);
		bool[] array = MovingRows(prev.Gray, next.Gray, num, num2);
		int num4 = 0;
		bool[] array2 = array;
		for (int i = 0; i < array2.Length; i++)
		{
			if (array2[i])
			{
				num4++;
			}
		}
		if (num4 < 4)
		{
			if (TraceEnabled)
			{
				Console.WriteLine($"TRACE {num}x{num2} hint={hint} moving rows={num4} reject");
			}
			return false;
		}
		CountEdgeFixedRows(array, out fixedTopRows, out fixedBottomRows);
		CountStableContentEdges(array, out int stableFixedTopRows, out int stableFixedBottomRows);
		if (TraceEnabled)
		{
			Console.WriteLine($"TRACE {num}x{num2} hint={hint} largeNoMotion={largeDynamicNoMotion} score={largeDynamicNoMotionScore:F2} moving={num4} fixed={fixedTopRows}/{fixedBottomRows} stableFixed={stableFixedTopRows}/{stableFixedBottomRows}");
		}
		int num5 = num2 - MinOverlapFor(num2) - 1;
		if (num5 < 4)
		{
			return false;
		}
		if (largeDynamicNoMotion)
		{
			var dynamicResult = SearchStableContent(prev.Gray, next.Gray, num, num2, -num5, num5, hint, stableFixedTopRows, stableFixedBottomRows);
			if (dynamicResult.Found)
			{
				if (TraceEnabled)
				{
					Console.WriteLine($"TRACE dynamic stable found dh={dynamicResult.Dh} score={dynamicResult.Score:F2}");
				}
				dh = dynamicResult.Dh;
				score = dynamicResult.Score;
				return true;
			}
			var dynamicProfile = SearchRowProfileContent(prev.Gray, next.Gray, num, num2, -num5, num5, hint, fixedTopRows, fixedBottomRows);
			if (dynamicProfile.Found)
			{
				if (TraceEnabled)
				{
					Console.WriteLine($"TRACE dynamic profile found dh={dynamicProfile.Dh} score={dynamicProfile.Score:F2}");
				}
				dh = dynamicProfile.Dh;
				score = dynamicProfile.Score;
				return true;
			}
			if (TraceEnabled)
			{
				Console.WriteLine($"TRACE dynamic stable not found, fallback zero score={largeDynamicNoMotionScore:F2}");
			}
			bool hintedStableEvidence = hint != 0
				&& dynamicResult.Dh != 0
				&& Math.Abs(dynamicResult.Dh - hint) <= 2;
			bool hintedProfileEvidence = hint != 0
				&& dynamicProfile.Dh != 0
				&& Math.Abs(dynamicProfile.Dh - hint) <= 2;
			bool agreedPeriodicMotion = Math.Abs(dynamicResult.Dh) > 2
				&& Math.Abs(dynamicProfile.Dh) > 2
				&& Math.Abs(dynamicResult.Dh - dynamicProfile.Dh) <= 2;
			bool hintedUnverifiedMotion = hint != 0
				&& (Math.Abs(dynamicResult.Dh) > 2 || Math.Abs(dynamicProfile.Dh) > 2);
			if (hintedStableEvidence || hintedProfileEvidence || agreedPeriodicMotion || hintedUnverifiedMotion)
			{
				score = Math.Min(dynamicResult.Score, dynamicProfile.Score);
				return false;
			}
			var edgeRun = LargestMotionRun(array);
			if (edgeRun.Start > 0 && edgeRun.End < array.Length)
			{
				score = largeDynamicNoMotionScore;
				return false;
			}
			dh = 0;
			score = largeDynamicNoMotionScore;
			return true;
		}
		bool profileProbeAmbiguous = false;
		if (num4 >= Math.Max(8, num2 * 3 / 4))
		{
			long profileProbeStarted = Environment.TickCount64;
			var profileProbe = SearchRowProfileContent(
				prev.Gray,
				next.Gray,
				num,
				num2,
				-num5,
				num5,
				hint,
				fixedTopRows,
				fixedBottomRows,
				trimDynamicEdges: true,
				out bool ambiguous);
			profileProbeAmbiguous = ambiguous;
			bool profileHintCompatible = hint == 0 || Math.Abs(profileProbe.Dh - hint) <= 2;
			if (profileProbe.Found
				&& profileHintCompatible
				&& (profileProbe.Score <= StrongRowProfileScore
					|| VerifyStableCandidate(
						prev.Gray,
						next.Gray,
						num,
						num2,
						profileProbe.Dh,
						stableFixedTopRows,
						stableFixedBottomRows)))
			{
				if (TraceEnabled)
				{
					Console.WriteLine($"TRACE profile probe found dh={profileProbe.Dh} score={profileProbe.Score:F2} elapsed={Environment.TickCount64 - profileProbeStarted}ms");
				}
				dh = profileProbe.Dh;
				score = profileProbe.Score;
				return true;
			}
			if (TraceEnabled)
			{
				Console.WriteLine($"TRACE profile probe rejected found={profileProbe.Found} dh={profileProbe.Dh} elapsed={Environment.TickCount64 - profileProbeStarted}ms");
			}
		}
		bool searchTrusted = false;
		int searchDh = 0;
		double searchScore = double.MaxValue;
		long searchStarted = Environment.TickCount64;
		if (num4 >= Math.Max(8, num2 / 16))
		{
			(searchTrusted, searchDh, searchScore) = Search(prev.Gray, next.Gray, num, num2, -num5, num5, array, hint);
		}
		if (TraceEnabled)
		{
			Console.WriteLine($"TRACE primary search {Environment.TickCount64 - searchStarted}ms trusted={searchTrusted} score={searchScore:F2}");
		}
		if (!searchTrusted || searchScore > 10.0)
		{
			bool[] band = ContentBand(array.Length, fixedTopRows, fixedBottomRows);
			if (!MasksEqual(array, band))
			{
				long bandStarted = Environment.TickCount64;
				var (bandTrusted, bandDh, bandScore) = Search(prev.Gray, next.Gray, num, num2, -num5, num5, band, hint);
				if (TraceEnabled)
				{
					Console.WriteLine($"TRACE band search {Environment.TickCount64 - bandStarted}ms trusted={bandTrusted} score={bandScore:F2}");
				}
				if (bandTrusted && bandScore <= 10.0)
				{
					searchTrusted = true;
					searchDh = bandDh;
					searchScore = bandScore;
				}
			}
		}
		if (searchTrusted
			&& hint == 0
			&& profileProbeAmbiguous
			&& searchScore > PeriodicSearchExactCeiling)
		{
			if (TraceEnabled)
			{
				Console.WriteLine($"TRACE periodic search rejected dh={searchDh} score={searchScore:F2}");
			}
			searchTrusted = false;
		}
		if (!searchTrusted)
		{
			if (TrySearchStableOrProfile(
				prev.Gray,
				next.Gray,
				num,
				num2,
				-num5,
				num5,
				hint,
				stableFixedTopRows,
				stableFixedBottomRows,
				fixedTopRows,
				fixedBottomRows,
				out dh,
				out score))
			{
				return true;
			}
			score = searchScore;
			return false;
		}
		if (searchScore <= 10.0)
		{
			dh = searchDh;
			score = searchScore;
			return true;
		}
		if ((hint == 0 || Math.Abs(searchDh - hint) <= 2)
			&& VerifyStableCandidate(
			prev.Gray,
			next.Gray,
			num,
			num2,
			searchDh,
			stableFixedTopRows,
			stableFixedBottomRows))
		{
			dh = searchDh;
			score = searchScore;
			return true;
		}
		if (TrySearchStableOrProfile(
			prev.Gray,
			next.Gray,
			num,
			num2,
			-num5,
			num5,
			hint,
			stableFixedTopRows,
			stableFixedBottomRows,
			fixedTopRows,
			fixedBottomRows,
			out dh,
			out score))
		{
			return true;
		}
		score = searchScore;
		return false;
	}

	internal static bool TryEstimateOffsetForWheel(
		ScreenFrame prev,
		ScreenFrame next,
		out int dh,
		out double score,
		out int fixedTopRows,
		out int fixedBottomRows,
		int hint,
		int maximumShift)
	{
		dh = 0;
		score = double.MaxValue;
		fixedTopRows = 0;
		fixedBottomRows = 0;
		int width = Math.Min(prev.Width, next.Width);
		int height = Math.Min(prev.Height, next.Height);
		if (width <= 0 || height < 24 || hint == 0)
		{
			return false;
		}
		if (TryEstimateNoMotion(prev.Gray, next.Gray, width, height, allowLargeDynamicArea: false, out double noMotionScore))
		{
			score = noMotionScore;
			return true;
		}
		bool[] moving = MovingRows(prev.Gray, next.Gray, width, height);
		int movingRows = 0;
		foreach (bool value in moving)
		{
			if (value)
			{
				movingRows++;
			}
		}
		if (movingRows < 4)
		{
			return false;
		}
		CountEdgeFixedRows(moving, out fixedTopRows, out fixedBottomRows);
		int fullRange = height - MinOverlapFor(height) - 1;
		if (fullRange < 4)
		{
			return false;
		}
		int expected = Math.Abs(hint);
		int limit = Math.Min(fullRange, Math.Max(64, Math.Min(Math.Max(0, maximumShift), expected * 4 + 48)));
		int min = hint > 0 ? -8 : -limit;
		int max = hint > 0 ? limit : 8;
		int contentTop = Math.Clamp(fixedTopRows, 0, height - 1);
		int contentBottom = Math.Clamp(height - Math.Max(0, fixedBottomRows), contentTop + 1, height);
		int contentRows = contentBottom - contentTop;
		if (contentRows < MinOverlapFor(height))
		{
			if (TraceEnabled)
			{
				Console.WriteLine($"TRACE wheel content rows={contentRows} reject");
			}
			return false;
		}
		double[] prevMeans = RowMeans(prev.Gray, width, height);
		double[] nextMeans = RowMeans(next.Gray, width, height);
		double bestScore = double.MaxValue;
		double secondScore = double.MaxValue;
		int bestDh = 0;
		int secondDh = 0;
		int bestMatches = 0;
		int secondMatches = 0;
		void Consider(int candidate, (double Score, int Matches) scored)
		{
			if (scored.Score < bestScore)
			{
				if (Math.Abs(candidate - bestDh) > 2)
				{
					secondScore = bestScore;
					secondDh = bestDh;
					secondMatches = bestMatches;
				}
				bestScore = scored.Score;
				bestDh = candidate;
				bestMatches = scored.Matches;
			}
			else if (Math.Abs(candidate - bestDh) > 2 && scored.Score < secondScore)
			{
				secondScore = scored.Score;
				secondDh = candidate;
				secondMatches = scored.Matches;
			}
		}
		for (int candidate = min; candidate <= max; candidate += 2)
		{
			Consider(candidate, ScoreRowProfile(prevMeans, nextMeans, contentTop, contentBottom, candidate));
		}
		if (hint >= min && hint <= max && (Math.Abs(hint - bestDh) > 2 || Math.Abs(hint) % 2 != 0))
		{
			Consider(hint, ScoreRowProfile(prevMeans, nextMeans, contentTop, contentBottom, hint));
		}
		int bestOverlap = contentRows - Math.Abs(bestDh);
		if (bestScore == double.MaxValue
			|| bestOverlap < MinOverlapFor(contentRows)
			|| bestMatches < Math.Max(8, bestOverlap / 25))
		{
			if (TraceEnabled)
			{
				Console.WriteLine($"TRACE wheel best={bestDh} score={bestScore:F2} matches={bestMatches} reject");
			}
			return false;
		}
		int fixedTop = fixedTopRows;
		int fixedBottom = fixedBottomRows;
		bool TryConfirm(int candidate, out int confirmedDh, out double confirmedScore)
		{
			confirmedDh = 0;
			confirmedScore = double.MaxValue;
			int narrowMin = Math.Max(min, candidate - 3);
			int narrowMax = Math.Min(max, candidate + 3);
			var result = Search(prev.Gray, next.Gray, width, height, narrowMin, narrowMax, moving, hint);
			if (!result.Found || result.Score > TrustThreshold)
			{
				if (TraceEnabled)
				{
					Console.WriteLine($"TRACE wheel candidate={candidate} searchDh={result.Dh} found={result.Found} score={result.Score:F2} reject");
				}
				return false;
			}
			if (result.Score > StrongRowProfileScore
				&& !VerifyStableCandidate(prev.Gray, next.Gray, width, height, result.Dh, fixedTop, fixedBottom))
			{
				if (TraceEnabled)
				{
					Console.WriteLine($"TRACE wheel candidate={candidate} searchDh={result.Dh} score={result.Score:F2} verifyReject");
				}
				return false;
			}
			confirmedDh = result.Dh;
			confirmedScore = result.Score;
			return true;
		}
		bool ambiguous = secondScore <= bestScore + RowProfileAmbiguityMargin
			&& secondMatches >= Math.Max(8, (contentRows - Math.Abs(secondDh)) / 25)
			&& Math.Abs(secondDh - bestDh) > 2;
		if (!TryConfirm(bestDh, out dh, out score))
		{
			if (TraceEnabled)
			{
				Console.WriteLine($"TRACE wheel best={bestDh}/{bestScore:F2} ambiguous={ambiguous} confirmReject");
			}
			return false;
		}
		if (ambiguous)
		{
			if (TraceEnabled)
			{
				Console.WriteLine($"TRACE wheel best={bestDh}/{bestScore:F2} second={secondDh}/{secondScore:F2} ambiguous");
			}
			if (!TryConfirm(secondDh, out int secondConfirmedDh, out double secondConfirmedScore))
			{
				if (TraceEnabled)
				{
					Console.WriteLine($"TRACE wheel accepted best={dh} score={score:F2} second rejected");
				}
				return true;
			}
			if (Math.Abs(secondConfirmedDh - dh) <= 2)
			{
				if (secondConfirmedScore < score)
				{
					dh = secondConfirmedDh;
					score = secondConfirmedScore;
				}
				return true;
			}
			if (score + SearchAmbiguityMargin < secondConfirmedScore)
			{
				if (TraceEnabled)
				{
					Console.WriteLine($"TRACE wheel accepted best={dh} score={score:F2} over second={secondConfirmedDh} score={secondConfirmedScore:F2}");
				}
				return true;
			}
			if (TraceEnabled)
			{
				Console.WriteLine($"TRACE wheel ambiguous confirmed dh={dh}/{secondConfirmedDh} score={score:F2}/{secondConfirmedScore:F2}");
			}
			return false;
		}
		if (TraceEnabled)
		{
			Console.WriteLine($"TRACE wheel accepted dh={dh} score={score:F2}");
		}
		return true;
	}

	private static (double Score, int Matches) ScoreRowProfile(
		double[] prevMeans,
		double[] nextMeans,
		int contentTop,
		int contentBottom,
		int dh)
	{
		int contentRows = contentBottom - contentTop;
		int shift = Math.Abs(dh);
		int overlap = contentRows - shift;
		if (overlap < MinOverlapFor(contentRows))
		{
			return (Score: double.MaxValue, Matches: 0);
		}
		int prevStart = contentTop + ((dh >= 0) ? shift : 0);
		int nextStart = contentTop + ((dh < 0) ? shift : 0);
		double sum = 0.0;
		int matches = 0;
		int samples = 0;
		int rowStep = contentRows >= 600 ? 2 : 1;
		for (int row = 0; row < overlap; row += rowStep)
		{
			double difference = Math.Abs(prevMeans[prevStart + row] - nextMeans[nextStart + row]);
			sum += difference;
			if (difference <= 1.5)
			{
				matches += rowStep;
			}
			samples++;
		}
		return (Score: samples > 0 ? sum / samples : double.MaxValue, Matches: Math.Min(overlap, matches));
	}

	private static bool VerifyStableCandidate(
		byte[] prev,
		byte[] next,
		int width,
		int height,
		int dh,
		int fixedTopRows,
		int fixedBottomRows)
	{
		int contentTop = Math.Clamp(fixedTopRows, 0, height - 1);
		int contentBottom = Math.Clamp(height - Math.Max(0, fixedBottomRows), contentTop + 1, height);
		int structureStep = ((width > 512) ? 4 : 2);
		bool[] prevStructure = BuildStructureMask(prev, width, height, structureStep);
		bool[] nextStructure = BuildStructureMask(next, width, height, structureStep);
		int refineColumnStep = ((width > 1024) ? 4 : 2);
		var evaluated = EvaluateStableContentCandidate(
			prev,
			next,
			width,
			height,
			dh,
			1,
			refineColumnStep,
			prevStructure,
			nextStructure,
			contentTop,
			contentBottom);
		var candidate = (Dh: dh, evaluated.Score, evaluated.Inliers, evaluated.Structured, evaluated.Mean);
		return HasEnoughStableContent(candidate, contentTop, contentBottom);
	}

	private static bool TryProbeCompactMotionBandOffset(
		byte[] prev,
		byte[] next,
		int width,
		int height,
		int hint,
		out int dh,
		out double score)
	{
		dh = 0;
		score = double.MaxValue;
		var band = LargestMotionRun(MovingRows(prev, next, width, height));
		int bandRows = band.End - band.Start;
		if (bandRows < Math.Max(12, height / 40) || bandRows >= height * 2 / 3)
		{
			return false;
		}
		int bandBottomRows = height - band.End;
		int maximumShift = height - MinOverlapFor(height) - 1;
		if (maximumShift < 4)
		{
			return false;
		}
		var profile = SearchRowProfileContent(
			prev,
			next,
			width,
			height,
			-maximumShift,
			maximumShift,
			hint,
			band.Start,
			bandBottomRows,
			trimDynamicEdges: false);
		if (!profile.Found || Math.Abs(profile.Dh) < 4)
		{
			return false;
		}
		if (profile.Score > StrongRowProfileScore
			&& !VerifyStableCandidate(prev, next, width, height, profile.Dh, band.Start, bandBottomRows))
		{
			return false;
		}
		dh = profile.Dh;
		score = profile.Score;
		return true;
	}

	private static bool TryConfirmHintedMotion(byte[] prev, byte[] next, int w, int h, int hint, out double score)
	{
		score = double.MaxValue;
		int shift = Math.Abs(hint);
		if (shift < 4 || shift > h - MinOverlapFor(h) - 1)
		{
			return false;
		}
		score = NormalizedSad(prev, next, w, h, hint, 1, null);
		return score <= HintNoMotionScoreCeiling;
	}

	private static bool HasPeriodicStructuredContent(byte[] pixels, int w, int h)
	{
		int horizontalStep = ((w > 512) ? 4 : 2);
		int structuredRows = 0;
		for (int row = 0; row < h; row += 2)
		{
			if (RowHasStructure(pixels, w, row, horizontalStep)
				&& ++structuredRows >= Math.Max(3, h / 100))
			{
				break;
			}
		}
		if (structuredRows < Math.Max(3, h / 100))
		{
			return false;
		}
		double[] means = RowMeans(pixels, w, h);
		int maximumShift = h - MinOverlapFor(h) - 1;
		int minimumRun = Math.Max(MinOverlapFor(h), h / 3);
		int longestRun = 0;
		int longestShift = 0;
		for (int shift = 4; shift <= maximumShift; shift++)
		{
			int overlap = h - shift;
			int currentRun = 0;
			for (int row = 0; row < overlap; row++)
			{
				if (Math.Abs(means[row] - means[row + shift]) <= 0.25)
				{
					currentRun++;
					if (currentRun >= minimumRun)
					{
						if (TraceEnabled)
						{
							Console.WriteLine($"TRACE periodic rows={h} shift={shift} run={currentRun} min={minimumRun}");
						}
						return true;
					}
					if (currentRun > longestRun)
					{
						longestRun = currentRun;
						longestShift = shift;
					}
				}
				else
				{
					currentRun = 0;
				}
			}
		}
		if (TraceEnabled)
		{
			Console.WriteLine($"TRACE periodic rows={h} longest={longestRun} shift={longestShift} min={minimumRun}");
		}
		return false;
	}

	private static (int Start, int End) LargestMotionRun(bool[] moving)
	{
		int largestStart = 0;
		int largestEnd = 0;
		int currentStart = 0;
		int currentLength = 0;
		for (int i = 0; i < moving.Length; i++)
		{
			if (moving[i])
			{
				if (currentLength == 0)
				{
					currentStart = i;
				}
				currentLength++;
				if (currentLength > largestEnd - largestStart)
				{
					largestStart = currentStart;
					largestEnd = i + 1;
				}
			}
			else
			{
				currentLength = 0;
			}
		}
		return (largestStart, largestEnd);
	}

	private static bool TrySearchStableOrProfile(
		byte[] prev,
		byte[] next,
		int width,
		int height,
		int min,
		int max,
		int hint,
		int stableFixedTopRows,
		int stableFixedBottomRows,
		int fixedTopRows,
		int fixedBottomRows,
		out int dh,
		out double score)
	{
		dh = 0;
		score = double.MaxValue;
		long stableStarted = Environment.TickCount64;
		var stableResult = SearchStableContent(prev, next, width, height, min, max, hint, stableFixedTopRows, stableFixedBottomRows);
		if (TraceEnabled)
		{
			Console.WriteLine($"TRACE stable search {Environment.TickCount64 - stableStarted}ms");
		}
		if (stableResult.Found)
		{
			if (TraceEnabled)
			{
				Console.WriteLine($"TRACE stable found dh={stableResult.Dh} score={stableResult.Score:F2}");
			}
			dh = stableResult.Dh;
			score = stableResult.Score;
			return true;
		}
		long profileStarted = Environment.TickCount64;
		var profileResult = SearchRowProfileContent(prev, next, width, height, min, max, hint, fixedTopRows, fixedBottomRows);
		if (TraceEnabled)
		{
			Console.WriteLine($"TRACE profile search {Environment.TickCount64 - profileStarted}ms");
		}
		if (profileResult.Found)
		{
			if (TraceEnabled)
			{
				Console.WriteLine($"TRACE profile found dh={profileResult.Dh} score={profileResult.Score:F2}");
			}
			dh = profileResult.Dh;
			score = profileResult.Score;
			return true;
		}
		if (TraceEnabled)
		{
			Console.WriteLine($"TRACE stable not found candidate={stableResult.Dh}:{stableResult.Score:F2}");
		}
		return false;
	}

	private static bool[] ContentBand(int height, int top, int bottom)
	{
		bool[] array = new bool[height];
		int end = Math.Max(top, height - bottom);
		for (int i = top; i < end; i++)
		{
			array[i] = true;
		}
		return array;
	}

	private static bool MasksEqual(bool[] left, bool[] right)
	{
		if (left.Length != right.Length)
		{
			return false;
		}
		for (int i = 0; i < left.Length; i++)
		{
			if (left[i] != right[i])
			{
				return false;
			}
		}
		return true;
	}

	// 对齐阶段偶尔给不出固定行数（刚滚动、画面还没稳定）。
	// 这里用与配准相同的行差异数据补测一次，避免固定栏被当成内容拼进长图。
	internal static bool TryDetectFixedRows(
		ScreenFrame prev,
		ScreenFrame next,
		out int top,
		out int bottom)
	{
		return TryDetectFixedRows(prev, next, out top, out bottom, out _);
	}

	internal static bool TryDetectFixedRows(
		ScreenFrame prev,
		ScreenFrame next,
		out int top,
		out int bottom,
		out string reason)
	{
		top = 0;
		bottom = 0;
		reason = string.Empty;
		int width = Math.Min(prev.Width, next.Width);
		int height = Math.Min(prev.Height, next.Height);
		if (width < 32
			|| height < 120
			|| prev.Gray.Length < width * height
			|| next.Gray.Length < width * height)
		{
			reason = $"尺寸不足 {width}×{height}";
			return false;
		}
		bool[] moving = MovingRows(prev.Gray, next.Gray, width, height);
		// 补测允许合并贴着顶/底的短移动段：固定栏内部的动画常常紧挨边缘，
		// 若不合并，固定栏前半段会被行差异切成「移动」，整条固定栏就认不出来。
		SmoothShortMovingRuns(moving, Math.Max(8, height / 24), allowEdge: true);
		int movingRows = 0;
		foreach (bool value in moving)
		{
			if (value)
			{
				movingRows++;
			}
		}
		// 画面还没真正滚动时，整帧都「没动」，补测会把内容误判成固定栏。
		if (movingRows < Math.Max(8, height / 6))
		{
			reason = $"移动行 {movingRows} 不足";
			return false;
		}
		CountEdgeFixedRows(moving, out top, out bottom);
		int minimum = Math.Max(8, height / 20);
		int maximum = height / 3;
		if (top > maximum || bottom > maximum)
		{
			int detectedTop = top;
			int detectedBottom = bottom;
			top = 0;
			bottom = 0;
			reason = $"固定行过大 {detectedTop}/{detectedBottom}（上限 {maximum}）";
			return false;
		}
		if (top < minimum && bottom < minimum)
		{
			int detectedTop = top;
			int detectedBottom = bottom;
			top = 0;
			bottom = 0;
			reason = $"固定行不足 {detectedTop}/{detectedBottom}（下限 {minimum}，移动行 {movingRows}，首行移动={moving[0]}，末行移动={moving[moving.Length - 1]}，prev0={prev.Gray[0]},{prev.Gray[1]},{prev.Gray[2]} next0={next.Gray[0]},{next.Gray[1]},{next.Gray[2]}）";
			return false;
		}
		return true;
	}

	// 固定栏里的局部动画（时间、状态文字）会形成很短的「移动」段。
	// 这些段不是真正的滚动内容，并回固定段后再统计边缘固定行数。
	private static void SmoothShortMovingRuns(bool[] moving, int maxRun, bool allowEdge = false)
	{
		int index = 0;
		while (index < moving.Length)
		{
			if (!moving[index])
			{
				index++;
				continue;
			}
			int start = index;
			while (index < moving.Length && moving[index])
			{
				index++;
			}
			// 只合并被静态行夹在中间的短移动段（固定栏内部的动画）；
			// 贴着顶/底边缘的移动段属于滚动内容，不能并回固定段。
			if (index - start < maxRun && (allowEdge || (start > 0 && index < moving.Length)))
			{
				for (int row = start; row < index; row++)
				{
					moving[row] = false;
				}
			}
		}
	}

	private static void CountEdgeFixedRows(bool[] moving, out int top, out int bottom)
	{
		top = 0;
		while (top < moving.Length && !moving[top])
		{
			top++;
		}
		bottom = 0;
		while (bottom < moving.Length - top && !moving[moving.Length - 1 - bottom])
		{
			bottom++;
		}
		int maxEdge = Math.Max(0, moving.Length - MinOverlapFor(moving.Length));
		top = Math.Min(top, maxEdge);
		bottom = Math.Min(bottom, maxEdge - top);
	}

	private static int FixedRunFor(int h)
	{
		return Math.Max(20, h / 32);
	}

	private static bool[] MovingRows(byte[] prev, byte[] next, int w, int h)
	{
		double[] rowDifferences = RowDifferences(prev, next, w, h);
		bool[] array = new bool[h];
		for (int i = 0; i < h; i++)
		{
			array[i] = rowDifferences[i] > MovingThreshold;
		}
		bool[] array2 = new bool[h];
		int num2 = FixedRunFor(h);
		int k = 0;
		while (k < h)
		{
			if (array[k])
			{
				array2[k] = true;
				k++;
				continue;
			}
			int num3 = k;
			for (; k < h && !array[k]; k++)
			{
			}
			bool flag = k - num3 >= num2;
			for (int l = num3; l < k; l++)
			{
				array2[l] = !flag;
			}
		}
		return array2;
	}

	private static double[] RowDifferences(byte[] prev, byte[] next, int w, int h)
	{
		double[] array = new double[h];
		int step = ((w > 512) ? 4 : 2);
		for (int i = 0; i < h; i++)
		{
			int num = i * w;
			long num2 = 0L;
			int num3 = 0;
			for (int j = 0; j < w; j += step)
			{
				num2 += Math.Abs(prev[num + j] - next[num + j]);
				num3++;
			}
			array[i] = ((num3 > 0) ? ((double)num2 / (double)num3) : double.MaxValue);
		}
		return array;
	}

	private static bool TryEstimateNoMotion(byte[] prev, byte[] next, int w, int h, bool allowLargeDynamicArea, out double score)
	{
		return TryEstimateNoMotion(prev, next, w, h, allowLargeDynamicArea, out score, out _);
	}

	private static bool TryEstimateNoMotion(
		byte[] prev,
		byte[] next,
		int w,
		int h,
		bool allowLargeDynamicArea,
		out double score,
		out int changedRows)
	{
		score = double.MaxValue;
		changedRows = 0;
		double[] rowDifferences = RowDifferences(prev, next, w, h);
		bool[] moving = new bool[h];
		for (int i = 0; i < h; i++)
		{
			moving[i] = rowDifferences[i] > MovingThreshold;
			if (moving[i])
			{
				changedRows++;
			}
		}
		if (changedRows == 0)
		{
			score = 0.0;
			return true;
		}
		double[] sorted = (double[])rowDifferences.Clone();
		Array.Sort(sorted);
		score = sorted[sorted.Length / 2];
		bool dynamicRatioOk = (double)changedRows / (double)h <= MaxDynamicRowsRatio;
		bool medianOk = score <= NoMotionMedianCeiling;
		int horizontalStep = ((w > 512) ? 4 : 2);
		int structuredStableRows = 0;
		for (int i = 0; i < h; i++)
		{
			if (rowDifferences[i] <= StableRowDifferenceCeiling
				&& RowHasStructure(prev, w, i, horizontalStep))
			{
				structuredStableRows++;
			}
		}
		bool compactMotion = HasCompactMotion(moving);
		if (dynamicRatioOk && medianOk && compactMotion && structuredStableRows >= StructuredStableRowsMinimum)
		{
			return true;
		}
		if (allowLargeDynamicArea && compactMotion && structuredStableRows >= Math.Max(6, h / 80))
		{
			return true;
		}
		return false;
	}

	private static bool HasCompactMotion(bool[] moving)
	{
		int total = 0;
		int largestRun = 0;
		int currentRun = 0;
		foreach (bool value in moving)
		{
			if (!value)
			{
				currentRun = 0;
				continue;
			}
			total++;
			currentRun++;
			largestRun = Math.Max(largestRun, currentRun);
		}
		int allowedIsolatedRows = Math.Max(4, moving.Length / 100);
		return total - largestRun <= allowedIsolatedRows;
	}

	private static void CountFixedEdgesCapped(bool[] moving, out int top, out int bottom)
	{
		top = 0;
		while (top < moving.Length && !moving[top])
		{
			top++;
		}
		bottom = 0;
		while (bottom < moving.Length - top && !moving[moving.Length - 1 - bottom])
		{
			bottom++;
		}
		int maximumEdge = Math.Max(0, (int)((double)moving.Length * FixedEdgeRatio));
		if (top > maximumEdge)
		{
			top = 0;
		}
		if (bottom > maximumEdge)
		{
			bottom = 0;
		}
	}

	private static void CountStableContentEdges(bool[] moving, out int top, out int bottom)
	{
		CountFixedEdgesCapped(moving, out top, out bottom);
		int limit = Math.Max(1, (int)((double)moving.Length * StableFixedEdgeRatio));
		if (top > limit)
		{
			top = 0;
		}
		if (bottom > limit)
		{
			bottom = 0;
		}
	}

	private static bool RowHasStructure(byte[] pixels, int w, int row, int step)
	{
		int offset = row * w;
		long edgeTotal = 0L;
		int strongEdges = 0;
		int samples = 0;
		for (int column = step; column < w; column += step)
		{
			int difference = Math.Abs(pixels[offset + column] - pixels[offset + column - step]);
			edgeTotal += difference;
			if (difference >= 16)
			{
				strongEdges++;
			}
			samples++;
		}
		return samples > 0
			&& strongEdges >= StructuredRowStrongEdges
			&& (double)edgeTotal / (double)samples >= StructuredRowEdgeMean;
	}

	private static (bool Found, int Dh, double Score) SearchStableContent(byte[] prev, byte[] next, int w, int h, int min, int max, int hint, int fixedTopRows, int fixedBottomRows)
	{
		min = Math.Min(min, 0);
		max = Math.Max(max, 0);
		int contentTop = Math.Clamp(fixedTopRows, 0, h - 1);
		int contentBottom = Math.Clamp(h - Math.Max(0, fixedBottomRows), contentTop + 1, h);
		int structureStep = ((w > 512) ? 4 : 2);
		bool[] prevStructure = BuildStructureMask(prev, w, h, structureStep);
		bool[] nextStructure = BuildStructureMask(next, w, h, structureStep);
		int structureRows = Math.Min(CountTrue(prevStructure), CountTrue(nextStructure));
		if (TraceEnabled)
		{
			string structuredSample = string.Join(",", Enumerable.Range(0, h).Where(row => prevStructure[row] && row < contentTop + 420).Take(24));
			Console.WriteLine($"TRACE stable structures prev={CountTrue(prevStructure)} next={CountTrue(nextStructure)} sample={structuredSample}");
		}
		if (structureRows < Math.Max(12, h / 6))
		{
			if (TraceEnabled)
			{
				Console.WriteLine($"TRACE stable structure rows={structureRows} below {Math.Max(12, h / 6)}");
			}
			return (Found: false, Dh: 0, Score: double.MaxValue);
		}
		int coarseRowStep = (structureRows >= Math.Max(24, h / 8)
			&& structureRows >= h * 3 / 4) ? 3 : 1;
		int coarseColumnStep = ((w > 1024) ? 8 : 4);
		List<int> shifts = new List<int>(max - min + 1);
		for (int shift = min; shift <= max; shift++)
		{
			shifts.Add(shift);
		}
		double[] coarseScores = new double[shifts.Count];
		long coarseStarted = Environment.TickCount64;
		Parallel.For(0, shifts.Count, delegate(int index)
		{
			var candidate = EvaluateStableContentCandidate(prev, next, w, h, shifts[index], coarseRowStep, coarseColumnStep, prevStructure, nextStructure, contentTop, contentBottom);
			coarseScores[index] = candidate.Score;
		});
		if (TraceEnabled)
		{
			Console.WriteLine($"TRACE stable coarse {Environment.TickCount64 - coarseStarted}ms rows={coarseRowStep} columns={coarseColumnStep}");
		}
		List<(int Dh, double Score)> coarse = new List<(int Dh, double Score)>(shifts.Count);
		for (int i = 0; i < shifts.Count; i++)
		{
			if (coarseScores[i] < double.MaxValue)
			{
				coarse.Add((shifts[i], coarseScores[i]));
			}
		}
		if (coarse.Count == 0)
		{
			return (Found: false, Dh: 0, Score: double.MaxValue);
		}
		SortStableCandidates(coarse, hint);
		HashSet<int> refinedShifts = new HashSet<int>();
		foreach (var candidate2 in coarse.Take(StableSearchTopK))
		{
			int start = Math.Max(min, candidate2.Dh - 2);
			int end = Math.Min(max, candidate2.Dh + 2);
			for (int shift2 = start; shift2 <= end; shift2++)
			{
				refinedShifts.Add(shift2);
			}
		}
		if (hint != 0)
		{
			int start = Math.Max(min, hint - 2);
			int end = Math.Min(max, hint + 2);
			for (int shift2 = start; shift2 <= end; shift2++)
			{
				refinedShifts.Add(shift2);
			}
		}
		refinedShifts.Add(0);
		int refineColumnStep = ((w > 1024) ? 4 : 2);
		List<(int Dh, double Score, int Inliers, int Structured, double Mean)> refined = new List<(int Dh, double Score, int Inliers, int Structured, double Mean)>(refinedShifts.Count);
		long refineStarted = Environment.TickCount64;
		foreach (int shift3 in refinedShifts)
		{
			var candidate3 = EvaluateStableContentCandidate(prev, next, w, h, shift3, 1, refineColumnStep, prevStructure, nextStructure, contentTop, contentBottom);
			if (candidate3.Structured > 0)
			{
				refined.Add((shift3, candidate3.Score, candidate3.Inliers, candidate3.Structured, candidate3.Mean));
			}
		}
		if (TraceEnabled)
		{
			Console.WriteLine($"TRACE stable refine {Environment.TickCount64 - refineStarted}ms shifts={refinedShifts.Count}");
		}
		if (refined.Count == 0)
		{
			if (TraceEnabled)
			{
				Console.WriteLine("TRACE stable refined empty");
			}
			return (Found: false, Dh: 0, Score: double.MaxValue);
		}
		refined.Sort(((int Dh, double Score, int Inliers, int Structured, double Mean) a, (int Dh, double Score, int Inliers, int Structured, double Mean) b) =>
		{
			int scoreOrder = a.Score.CompareTo(b.Score);
			if (scoreOrder != 0)
			{
				return scoreOrder;
			}
			int aHint = ((hint == 0) ? Math.Abs(a.Dh) : Math.Abs(a.Dh - hint));
			int bHint = ((hint == 0) ? Math.Abs(b.Dh) : Math.Abs(b.Dh - hint));
			int hintOrder = aHint.CompareTo(bHint);
			if (hintOrder != 0)
			{
				return hintOrder;
			}
			return Math.Abs(a.Dh).CompareTo(Math.Abs(b.Dh));
		});
		var best = refined[0];
		if (TraceEnabled)
		{
			Console.WriteLine($"TRACE stable content={contentTop}..{contentBottom} candidates={string.Join(",", refined.Take(8).Select(item => $"{item.Dh}:{item.Score:F2}/{item.Inliers}:{item.Structured}"))}");
			Console.WriteLine($"TRACE stable inliers={string.Join(",", refined.OrderByDescending(item => item.Inliers).Take(16).Select(item => $"{item.Dh}:{item.Inliers}:{item.Score:F2}"))}");
		}
		bool hinted = false;
		if (hint != 0)
		{
			bool foundHint = false;
			var hintedCandidate = default((int Dh, double Score, int Inliers, int Structured, double Mean));
			foreach (var candidate4 in refined)
			{
				if (Math.Abs(candidate4.Dh - hint) > 2
					|| !HasEnoughStableContent(candidate4, contentTop, contentBottom))
				{
					continue;
				}
				if (!foundHint
					|| Math.Abs(candidate4.Dh - hint) < Math.Abs(hintedCandidate.Dh - hint)
					|| (Math.Abs(candidate4.Dh - hint) == Math.Abs(hintedCandidate.Dh - hint)
						&& candidate4.Score < hintedCandidate.Score))
				{
					hintedCandidate = candidate4;
					foundHint = true;
				}
			}
			if (foundHint)
			{
				bool bestUsable = HasEnoughStableContent(best, contentTop, contentBottom);
				bool comparable = !bestUsable
					|| hintedCandidate.Score <= best.Score + StableSearchAmbiguityMargin
					|| HasComparableStableEvidence(hintedCandidate, best, contentTop, contentBottom);
				if (comparable)
				{
					best = hintedCandidate;
					hinted = true;
				}
			}
		}
		if (!HasEnoughStableContent(best, contentTop, contentBottom))
		{
			if (TraceEnabled)
			{
				Console.WriteLine($"TRACE stable best {best.Dh} insufficient evidence inliers={best.Inliers} structured={best.Structured}");
			}
			return (Found: false, Dh: best.Dh, Score: best.Score);
		}
		if (best.Dh != 0
			&& hint != 0
			&& Math.Sign(best.Dh) != Math.Sign(hint)
			&& Math.Abs(best.Dh - hint) > Math.Max(24, Math.Abs(hint) / 2))
		{
			return (Found: false, Dh: best.Dh, Score: best.Score);
		}
		if (!hinted)
		{
			foreach (var candidate4 in refined)
			{
				if (Math.Abs(candidate4.Dh - best.Dh) <= 2
					|| !HasEnoughStableContent(candidate4, contentTop, contentBottom))
				{
					continue;
				}
				bool scoreAmbiguous = candidate4.Score <= best.Score + StableSearchAmbiguityMargin;
				bool evidenceAmbiguous = HasComparableStableEvidence(candidate4, best, contentTop, contentBottom);
				if (scoreAmbiguous || evidenceAmbiguous)
				{
					if (TraceEnabled)
					{
						Console.WriteLine($"TRACE stable ambiguous best={best.Dh} other={candidate4.Dh} score={candidate4.Score:F2} inliers={candidate4.Inliers}");
					}
					return (Found: false, Dh: best.Dh, Score: best.Score);
				}
			}
		}
		return (Found: true, Dh: best.Dh, Score: best.Score);
	}

	private static (bool Found, int Dh, double Score) SearchRowProfileContent(
		byte[] prev,
		byte[] next,
		int w,
		int h,
		int min,
		int max,
		int hint,
		int fixedTopRows,
		int fixedBottomRows,
		bool trimDynamicEdges = true)
	{
		return SearchRowProfileContent(
			prev,
			next,
			w,
			h,
			min,
			max,
			hint,
			fixedTopRows,
			fixedBottomRows,
			trimDynamicEdges,
			out _);
	}

	private static (bool Found, int Dh, double Score) SearchRowProfileContent(
		byte[] prev,
		byte[] next,
		int w,
		int h,
		int min,
		int max,
		int hint,
		int fixedTopRows,
		int fixedBottomRows,
		bool trimDynamicEdges,
		out bool ambiguous)
	{
		ambiguous = false;
		int contentTop = Math.Clamp(fixedTopRows, 0, h - 1);
		int contentBottom = Math.Clamp(h - Math.Max(0, fixedBottomRows), contentTop + 1, h);
		if (trimDynamicEdges)
		{
			TrimDynamicProfileEdges(prev, next, w, h, fixedTopRows, fixedBottomRows, ref contentTop, ref contentBottom);
		}
		int contentRows = contentBottom - contentTop;
		if (contentRows < MinOverlapFor(h))
		{
			return (Found: false, Dh: 0, Score: double.MaxValue);
		}
		double[] prevMeans = RowMeans(prev, w, h);
		double[] nextMeans = RowMeans(next, w, h);
		double[] differences = new double[h];
		List<(int Dh, double Score, int Matches)> candidates = new List<(int Dh, double Score, int Matches)>(max - min + 1);
		for (int dh = min; dh <= max; dh++)
		{
			var scored = ScoreRowProfileRange(
				prevMeans,
				nextMeans,
				contentTop,
				contentBottom,
				dh,
				differences);
			if (scored.Score == double.MaxValue)
			{
				continue;
			}
			double score = scored.Score;
			int matches = scored.Matches;
			candidates.Add((dh, score, matches));
		}
		if (candidates.Count == 0)
		{
			return (Found: false, Dh: 0, Score: double.MaxValue);
		}
		candidates.Sort((a, b) =>
		{
			int scoreOrder = a.Score.CompareTo(b.Score);
			if (scoreOrder != 0)
			{
				return scoreOrder;
			}
			int aHint = ((hint == 0) ? Math.Abs(a.Dh) : Math.Abs(a.Dh - hint));
			int bHint = ((hint == 0) ? Math.Abs(b.Dh) : Math.Abs(b.Dh - hint));
			int hintOrder = aHint.CompareTo(bHint);
			return (hintOrder != 0) ? hintOrder : Math.Abs(a.Dh).CompareTo(Math.Abs(b.Dh));
		});
		if (TraceEnabled)
		{
			Console.WriteLine($"TRACE profile candidates {string.Join(",", candidates.Take(10).Select(item => $"{item.Dh}:{item.Score:F2}/{item.Matches}"))}");
		}
		var best = candidates[0];
		bool hinted = false;
		if (hint != 0)
		{
			bool foundHint = false;
			var hintedCandidate = default((int Dh, double Score, int Matches));
			foreach (var candidate in candidates)
			{
				if (Math.Abs(candidate.Dh - hint) > 2
					|| candidate.Score > best.Score + 0.75
					|| !HasEnoughRowProfile(candidate, contentRows))
				{
					continue;
				}
				if (!foundHint
					|| Math.Abs(candidate.Dh - hint) < Math.Abs(hintedCandidate.Dh - hint)
					|| (Math.Abs(candidate.Dh - hint) == Math.Abs(hintedCandidate.Dh - hint)
						&& candidate.Score < hintedCandidate.Score))
				{
					hintedCandidate = candidate;
					foundHint = true;
				}
			}
			if (foundHint)
			{
				best = hintedCandidate;
				hinted = true;
			}
		}
		if (best.Score > RowProfileMaxScore || !HasEnoughRowProfile(best, contentRows))
		{
			if (TraceEnabled)
			{
				Console.WriteLine($"TRACE profile best={best.Dh} score={best.Score:F2} matches={best.Matches} insufficient");
			}
			return (Found: false, Dh: best.Dh, Score: best.Score);
		}
		if (!hinted)
		{
			foreach (var candidate in candidates)
			{
				if (Math.Abs(candidate.Dh - best.Dh) <= 2
					|| !HasEnoughRowProfile(candidate, contentRows))
				{
					continue;
				}
				if (candidate.Score <= best.Score + RowProfileAmbiguityMargin)
				{
					if (TraceEnabled)
					{
						Console.WriteLine($"TRACE profile ambiguous best={best.Dh} other={candidate.Dh} scores={best.Score:F2}/{candidate.Score:F2}");
					}
					if (TryConfirmProfileByPixels(
						prev,
						next,
						w,
						h,
						candidates,
						best,
						contentTop,
						contentBottom,
						out int confirmedDh,
						out double confirmedScore))
					{
						return (Found: true, Dh: confirmedDh, Score: confirmedScore);
					}
					ambiguous = true;
					return (Found: false, Dh: best.Dh, Score: best.Score);
				}
			}
		}
		return (Found: true, Dh: best.Dh, Score: best.Score);
	}

	private static bool TryConfirmProfileByPixels(
		byte[] prev,
		byte[] next,
		int w,
		int h,
		List<(int Dh, double Score, int Matches)> candidates,
		(int Dh, double Score, int Matches) best,
		int contentTop,
		int contentBottom,
		out int confirmedDh,
		out double confirmedScore)
	{
		confirmedDh = 0;
		confirmedScore = double.MaxValue;
		double secondScore = double.MaxValue;
		int checkedCandidates = 0;
		int contentRows = contentBottom - contentTop;
		int structureStep = ((w > 512) ? 4 : 2);
		int compareColumnStep = ((w > 1024) ? 4 : 2);
		bool[] prevStructure = BuildStructureMask(prev, w, h, structureStep);
		bool[] nextStructure = BuildStructureMask(next, w, h, structureStep);
		foreach (var candidate in candidates)
		{
			if (Math.Abs(candidate.Dh - best.Dh) > 2
				&& candidate.Score > best.Score + RowProfileAmbiguityMargin)
			{
				continue;
			}
			if (candidate.Score > ProfileCandidateConfirmCeiling)
			{
				continue;
			}
			if (!HasEnoughRowProfile(candidate, contentRows))
			{
				continue;
			}
			int overlap = contentRows - Math.Abs(candidate.Dh);
			if (overlap < MinOverlapFor(contentRows))
			{
				continue;
			}
			int structuredRows = 0;
			double pixelScore = StructuredRowDifference(
				prev,
				next,
				w,
				h,
				contentTop,
				contentBottom,
				candidate.Dh,
				1,
				compareColumnStep,
				prevStructure,
				nextStructure,
				ref structuredRows);
			if (structuredRows < Math.Max(4, overlap / 200))
			{
				continue;
			}
			if (pixelScore < confirmedScore)
			{
				secondScore = confirmedScore;
				confirmedScore = pixelScore;
				confirmedDh = candidate.Dh;
			}
			else if (pixelScore < secondScore)
			{
				secondScore = pixelScore;
			}
			checkedCandidates++;
			if (checkedCandidates >= 6)
			{
				break;
			}
		}
		if (checkedCandidates == 0 || confirmedScore > ProfilePixelConfirmCeiling)
		{
			return false;
		}
		if (checkedCandidates == 1)
		{
			return true;
		}
		return secondScore >= confirmedScore + ProfilePixelConfirmMargin;
	}

	private static double StructuredRowDifference(
		byte[] prev,
		byte[] next,
		int w,
		int h,
		int contentTop,
		int contentBottom,
		int dh,
		int rowStep,
		int columnStep,
		bool[] prevStructure,
		bool[] nextStructure,
		ref int structuredRows)
	{
		int shift = Math.Abs(dh);
		int contentRows = contentBottom - contentTop;
		int overlap = contentRows - shift;
		if (overlap < MinOverlapFor(contentRows))
		{
			return double.MaxValue;
		}
		int prevStart = contentTop + ((dh >= 0) ? shift : 0);
		int nextStart = contentTop + ((dh < 0) ? shift : 0);
		long total = 0L;
		int samples = 0;
		for (int row = 0; row < overlap; row += rowStep)
		{
			int prevRow = row + prevStart;
			int nextRow = row + nextStart;
			if (!prevStructure[prevRow] || !nextStructure[nextRow])
			{
				continue;
			}
			structuredRows++;
			int prevOffset = prevRow * w;
			int nextOffset = nextRow * w;
			for (int column = 0; column < w; column += columnStep)
			{
				total += Math.Abs(prev[prevOffset + column] - next[nextOffset + column]);
				samples++;
			}
		}
		if (samples == 0)
		{
			return double.MaxValue;
		}
		return (double)total / (double)samples;
	}

	private static void TrimDynamicProfileEdges(
		byte[] prev,
		byte[] next,
		int w,
		int h,
		int fixedTopRows,
		int fixedBottomRows,
		ref int contentTop,
		ref int contentBottom)
	{
		double[] differences = RowDifferences(prev, next, w, h);
		double[] sorted = (double[])differences.Clone();
		Array.Sort(sorted);
		double threshold = Math.Max(24.0, sorted[sorted.Length / 2] * 8.0);
		int minimumRun = Math.Max(12, h / 50);
		int fixedTop = Math.Clamp(fixedTopRows, 0, h - 1);
		int fixedBottom = Math.Clamp(fixedBottomRows, 0, h - fixedTop - 1);
		int topRun = 0;
		while (fixedTop + topRun < h - fixedBottom
			&& differences[fixedTop + topRun] > threshold)
		{
			topRun++;
		}
		int bottomRun = 0;
		while (h - fixedBottom - 1 - bottomRun >= fixedTop
			&& differences[h - fixedBottom - 1 - bottomRun] > threshold)
		{
			bottomRun++;
		}
		if (topRun < minimumRun)
		{
			topRun = 0;
		}
		if (bottomRun < minimumRun)
		{
			bottomRun = 0;
		}
		int available = contentBottom - contentTop;
		int maximumTrimmed = Math.Max(0, available - Math.Max(MinOverlapFor(available), available / 3));
		if (topRun + bottomRun > maximumTrimmed)
		{
			if (topRun >= bottomRun)
			{
				bottomRun = 0;
			}
			else
			{
				topRun = 0;
			}
		}
		contentTop = Math.Min(contentBottom - 1, contentTop + topRun);
		contentBottom = Math.Max(contentTop + 1, contentBottom - bottomRun);
	}

	private static bool HasEnoughRowProfile((int Dh, double Score, int Matches) candidate, int contentRows)
	{
		int overlap = contentRows - Math.Abs(candidate.Dh);
		return overlap >= MinOverlapFor(contentRows)
			&& candidate.Matches >= Math.Max(8, overlap / 25);
	}

	private static (double Score, int Matches) ScoreRowProfileRange(
		double[] prevMeans,
		double[] nextMeans,
		int contentTop,
		int contentBottom,
		int dh,
		double[] differences)
	{
		int contentRows = contentBottom - contentTop;
		int shift = Math.Abs(dh);
		int overlap = contentRows - shift;
		if (overlap < MinOverlapFor(contentRows))
		{
			return (double.MaxValue, 0);
		}
		int prevStart = contentTop + ((dh >= 0) ? shift : 0);
		int nextStart = contentTop + ((dh < 0) ? shift : 0);
		int matches = 0;
		for (int row = 0; row < overlap; row++)
		{
			double difference = Math.Abs(prevMeans[prevStart + row] - nextMeans[nextStart + row]);
			differences[row] = difference;
			if (difference <= 1.5)
			{
				matches++;
			}
		}
		int kept = Math.Max(1, (int)Math.Ceiling((double)overlap * 0.65));
		SelectKth(differences, 0, overlap - 1, kept - 1);
		double sum = 0.0;
		for (int index = 0; index < kept; index++)
		{
			sum += differences[index];
		}
		double percentile = differences[kept - 1];
		double score = percentile * 0.75 + (sum / (double)overlap) * 0.25;
		return (score, matches);
	}

	private static void SelectKth(double[] values, int left, int right, int k)
	{
		int guard = 0;
		int guardLimit = Math.Max(32, (right - left + 1) * 2);
		while (left < right)
		{
			if (right - left < 16 || ++guard > guardLimit)
			{
				Array.Sort(values, left, right - left + 1);
				return;
			}
			double pivot = MedianOfThree(values[left], values[left + (right - left) / 2], values[right]);
			int low = left;
			int high = right;
			while (low <= high)
			{
				while (values[low] < pivot)
				{
					low++;
				}
				while (values[high] > pivot)
				{
					high--;
				}
				if (low <= high)
				{
					double swap = values[low];
					values[low] = values[high];
					values[high] = swap;
					low++;
					high--;
				}
			}
			if (k <= high)
			{
				right = high;
			}
			else if (k >= low)
			{
				left = low;
			}
			else
			{
				return;
			}
		}
	}

	private static double MedianOfThree(double first, double second, double third)
	{
		if (first < second)
		{
			if (second < third)
			{
				return second;
			}
			return (first < third) ? third : first;
		}
		if (first < third)
		{
			return first;
		}
		return (second < third) ? third : second;
	}

	private static double[] RowMeans(byte[] pixels, int w, int h)
	{
		double[] means = new double[h];
		int step = ((w > 512) ? 4 : 2);
		for (int row = 0; row < h; row++)
		{
			int offset = row * w;
			long total = 0L;
			int samples = 0;
			for (int column = 0; column < w; column += step)
			{
				total += pixels[offset + column];
				samples++;
			}
			means[row] = (double)total / (double)Math.Max(1, samples);
		}
		return means;
	}

	private static bool HasEnoughStableContent(
		(int Dh, double Score, int Inliers, int Structured, double Mean) candidate,
		int contentTop,
		int contentBottom)
	{
		int contentRows = contentBottom - contentTop;
		int overlap = contentRows - Math.Abs(candidate.Dh);
		int minimumStructured = Math.Max(4, overlap / 200);
		int minimumInliers = Math.Max(3, overlap / 250);
		double coverage = (double)candidate.Inliers / (double)Math.Max(1, contentRows);
		bool enoughSparseEvidence = candidate.Inliers >= Math.Max(8, overlap / 200);
		return overlap >= MinOverlapFor(contentRows)
			&& candidate.Structured >= minimumStructured
			&& candidate.Inliers >= minimumInliers
			&& (coverage >= MinimumStableContentCoverage || enoughSparseEvidence);
	}

	private static bool HasComparableStableEvidence(
		(int Dh, double Score, int Inliers, int Structured, double Mean) candidate,
		(int Dh, double Score, int Inliers, int Structured, double Mean) best,
		int contentTop,
		int contentBottom)
	{
		double candidateRatio = (double)candidate.Inliers / (double)Math.Max(1, candidate.Structured);
		double bestRatio = (double)best.Inliers / (double)Math.Max(1, best.Structured);
		int contentRows = contentBottom - contentTop;
		int candidateOverlap = Math.Max(1, contentRows - Math.Abs(candidate.Dh));
		int bestOverlap = Math.Max(1, contentRows - Math.Abs(best.Dh));
		double candidateDensity = (double)candidate.Inliers / (double)candidateOverlap;
		double bestDensity = (double)best.Inliers / (double)bestOverlap;
		return candidateRatio + 0.15 >= bestRatio
			&& candidate.Inliers * 5 >= best.Inliers * 4
			&& candidateDensity + 0.08 >= bestDensity;
	}

	private static (double Score, int Inliers, int Structured, double Mean) EvaluateStableContentCandidate(
		byte[] prev,
		byte[] next,
		int w,
		int h,
		int dh,
		int rowStep,
		int columnStep,
		bool[] prevStructure,
		bool[] nextStructure,
		int contentTop,
		int contentBottom)
	{
		int shift = Math.Abs(dh);
		int contentRows = contentBottom - contentTop;
		int visibleRows = contentRows - shift;
		if (contentRows <= 0 || visibleRows < MinOverlapFor(contentRows))
		{
			return (double.MaxValue, 0, 0, double.MaxValue);
		}
		int prevStart = ((dh >= 0) ? dh : 0);
		int nextStart = ((dh < 0) ? shift : 0);
		int structured = 0;
		int inliers = 0;
		double inlierTotal = 0.0;
		for (int row = contentTop; row < contentBottom - shift; row += rowStep)
		{
			int prevRow = row + prevStart;
			int nextRow = row + nextStart;
			if (!prevStructure[prevRow] || !nextStructure[nextRow])
			{
				continue;
			}
			structured++;
			int prevOffset = prevRow * w;
			int nextOffset = nextRow * w;
			long total = 0L;
			int samples = 0;
			for (int column = 0; column < w; column += columnStep)
			{
				total += Math.Abs(prev[prevOffset + column] - next[nextOffset + column]);
				samples++;
			}
			if (samples == 0)
			{
				continue;
			}
			double rowDifference = (double)total / (double)samples;
			if (rowDifference <= StableContentInlierCeiling)
			{
				inliers++;
				inlierTotal += rowDifference;
			}
		}
		if (structured == 0 || inliers == 0)
		{
			return (10.0 + StableContentInlierCeiling, inliers, structured, double.MaxValue);
		}
		double ratio = (double)inliers / (double)structured;
		double coverage = (double)inliers / (double)contentRows;
		double mean = inlierTotal / (double)inliers;
		double score = (1.0 - coverage) * 10.0 + (1.0 - ratio) + Math.Min(mean, StableContentInlierCeiling);
		return (score, inliers, structured, mean);
	}

	private static bool[] BuildStructureMask(byte[] pixels, int w, int h, int step)
	{
		bool[] mask = new bool[h];
		for (int row = 0; row < h; row++)
		{
			mask[row] = RowHasStructure(pixels, w, row, step);
		}
		return mask;
	}

	private static int CountTrue(bool[] values)
	{
		int count = 0;
		for (int i = 0; i < values.Length; i++)
		{
			if (values[i])
			{
				count++;
			}
		}
		return count;
	}

	private static void SortStableCandidates(List<(int Dh, double Score)> candidates, int hint)
	{
		candidates.Sort(((int Dh, double Score) a, (int Dh, double Score) b) =>
		{
			int scoreOrder = a.Score.CompareTo(b.Score);
			if (scoreOrder != 0)
			{
				return scoreOrder;
			}
			int aHint = ((hint == 0) ? Math.Abs(a.Dh) : Math.Abs(a.Dh - hint));
			int bHint = ((hint == 0) ? Math.Abs(b.Dh) : Math.Abs(b.Dh - hint));
			int hintOrder = aHint.CompareTo(bHint);
			if (hintOrder != 0)
			{
				return hintOrder;
			}
			return Math.Abs(a.Dh).CompareTo(Math.Abs(b.Dh));
		});
	}

	private static (bool Found, int Dh, double Score) Search(byte[] prev, byte[] next, int w, int h, int min, int max, bool[] moving, int hint)
	{
		List<int> shifts = new List<int>(max - min + 1);
		for (int i = min; i <= max; i++)
		{
			if (Math.Abs(i) >= 4)
			{
				shifts.Add(i);
			}
		}
		if (shifts.Count == 0)
		{
			return (Found: false, Dh: 0, Score: double.MaxValue);
		}
		double[] coarseScores = new double[shifts.Count];
		Parallel.For(0, shifts.Count, delegate(int index)
		{
			coarseScores[index] = NormalizedSad(prev, next, w, h, shifts[index], 8, moving);
		});
		List<(int, double)> list = new List<(int, double)>(shifts.Count);
		for (int i = 0; i < shifts.Count; i++)
		{
			list.Add((shifts[i], coarseScores[i]));
		}
		SortCoarse(list, hint);
		if (TraceEnabled)
		{
			Console.WriteLine($"TRACE search coarse {string.Join(",", list.Take(12).Select(item => $"{item.Item1}:{item.Item2:F2}"))}");
		}
		double num = list[0].Item2 + 0.5;
		int middleCount = Math.Min(list.Count, CoarseRefineMax);
		double[] middleScores = new double[middleCount];
		Parallel.For(0, middleCount, delegate(int index)
		{
			middleScores[index] = NormalizedSad(prev, next, w, h, list[index].Item1, 4, moving);
		});
		for (int j = 0; j < middleCount; j++)
		{
			if (!(list[j].Item2 > num))
			{
				list[j] = (list[j].Item1, middleScores[j]);
			}
		}
		SortCoarse(list, hint);
		if (TraceEnabled)
		{
			Console.WriteLine($"TRACE search middle {string.Join(",", list.Take(12).Select(item => $"{item.Item1}:{item.Item2:F2}"))}");
		}
		List<int> finalShifts = new List<int>(CoarseTopK * 5);
		HashSet<int> finalShiftSet = new HashSet<int>();
		foreach (var item2 in list.Take(CoarseTopK))
		{
			int item = item2.Item1;
			int num4 = Math.Max(min, item - 2);
			int num5 = Math.Min(max, item + 2);
			for (int k = num4; k <= num5; k++)
			{
				if (Math.Abs(k) >= 4 && finalShiftSet.Add(k))
				{
					finalShifts.Add(k);
				}
			}
		}
		if (hint != 0
			&& Math.Abs(hint) >= 4
			&& hint >= min
			&& hint <= max
			&& finalShiftSet.Add(hint))
		{
			finalShifts.Add(hint);
		}
		double[] normalScores = new double[finalShifts.Count];
		Parallel.For(0, finalShifts.Count, delegate(int index)
		{
			normalScores[index] = NormalizedSad(prev, next, w, h, finalShifts[index], 1, moving);
		});
		int normalIndex = SelectBestScoreIndex(finalShifts, normalScores, hint);
		int normalDh = finalShifts[normalIndex];
		double normalScore = normalScores[normalIndex];
		if (TraceEnabled)
		{
			Console.WriteLine($"TRACE search refined {string.Join(",", finalShifts.Select((shift, index) => (Shift: shift, Score: normalScores[index])).OrderBy(item => item.Score).Take(16).Select(item => $"{item.Shift}:{item.Score:F2}"))}");
		}
		double[]? robustScores = null;
		int robustDh = 0;
		double robustScore = double.MaxValue;
		if (normalScore > 1.0)
		{
			robustScores = new double[finalShifts.Count];
			Parallel.For(0, finalShifts.Count, delegate(int index)
			{
				robustScores[index] = RobustRowScore(prev, next, w, h, finalShifts[index], moving);
			});
			int robustIndex = SelectBestScoreIndex(finalShifts, robustScores, hint);
			robustDh = finalShifts[robustIndex];
			robustScore = robustScores[robustIndex];
		}
		bool useRobust = false;
		if (robustScores != null && robustScore < double.MaxValue)
		{
			double normalCandidateRobust = RobustRowScore(prev, next, w, h, normalDh, moving);
			bool sameCandidate = robustDh == normalDh;
			bool robustWins = sameCandidate
				? normalScore > 10.0 && robustScore <= 10.0
				: robustScore + 2.0 < normalCandidateRobust;
			if (robustWins)
			{
				int competing = 0;
				bool hinted = false;
				for (int m = 0; m < finalShifts.Count; m++)
				{
					if (!(robustScores[m] > robustScore + 0.5))
					{
						if (hint != 0 && Math.Abs(finalShifts[m] - hint) <= 2)
						{
							hinted = true;
						}
						if (Math.Abs(finalShifts[m] - robustDh) > 2)
						{
							competing++;
						}
					}
				}
				useRobust = competing == 0 || hinted;
			}
		}
		int num2 = useRobust ? robustDh : normalDh;
		double num3 = useRobust ? robustScore : normalScore;
		List<(int, double)> list2 = new List<(int, double)>(finalShifts.Count);
		for (int n = 0; n < finalShifts.Count; n++)
		{
			list2.Add((finalShifts[n], useRobust ? robustScores![n] : normalScores[n]));
		}
		int num7 = 0;
		bool flag = false;
		foreach (var item3 in list2)
		{
			var (num8, _) = item3;
			if (!(item3.Item2 > num3 + SearchAmbiguityMargin))
			{
				if (hint != 0 && Math.Abs(num8 - hint) <= 2)
				{
					flag = true;
				}
				if (Math.Abs(num8 - num2) > 2)
				{
					num7++;
				}
			}
		}
		if (num7 > 0 && !flag)
		{
			return (Found: false, Dh: num2, Score: num3);
		}
		if (num3 > 6.0)
		{
			double num9 = useRobust
				? RobustRowScore(prev, next, w, h, num2 - 1, moving)
				: NormalizedSad(prev, next, w, h, num2 - 1, 4, moving);
			double num10 = useRobust
				? RobustRowScore(prev, next, w, h, num2 + 1, moving)
				: NormalizedSad(prev, next, w, h, num2 + 1, 4, moving);
			if (TraceEnabled)
			{
				Console.WriteLine($"TRACE search peak dh={num2} score={num3:F2} neighbors={num9:F2}/{num10:F2}");
			}
			if (num9 < num3 * 2.0 || num10 < num3 * 2.0 || num9 - num3 < 1.0 || num10 - num3 < 1.0)
			{
				return (Found: false, Dh: num2, Score: num3);
			}
		}
		return (Found: true, Dh: num2, Score: num3);
	}

	private static int SelectBestScoreIndex(List<int> shifts, double[] scores, int hint)
	{
		int bestIndex = 0;
		for (int index = 1; index < scores.Length; index++)
		{
			if (scores[index] < scores[bestIndex])
			{
				bestIndex = index;
			}
		}
		if (hint == 0)
		{
			return bestIndex;
		}
		int hintIndex = shifts.IndexOf(hint);
		if (hintIndex >= 0
			&& scores[hintIndex] < double.MaxValue
			&& scores[hintIndex] <= scores[bestIndex] + HintTieScoreMargin)
		{
			return hintIndex;
		}
		return bestIndex;
	}

	private static void SortCoarse(List<(int Dh, double Score)> coarse, int hint)
	{
		coarse.Sort(((int Dh, double Score) a, (int Dh, double Score) b) => SortKey(a, hint).CompareTo(SortKey(b, hint)));
	}

	private static double SortKey((int Dh, double Score) candidate, int hint)
	{
		int val = ((hint == 0) ? Math.Abs(candidate.Dh) : Math.Abs(candidate.Dh - hint));
		return candidate.Score + 0.001 * (double)Math.Min(val, 1000);
	}

	private static double RobustRowScore(byte[] prev, byte[] next, int w, int h, int dh, bool[]? moving)
	{
		int shift = Math.Abs(dh);
		int overlap = h - shift;
		if (overlap < MinOverlapFor(h))
		{
			return double.MaxValue;
		}
		int prevStart = ((dh >= 0) ? dh : 0);
		int nextStart = ((dh < 0) ? shift : 0);
		List<double> rowScores = new List<double>(overlap);
		const int horizontalStep = 4;
		for (int i = 0; i < overlap; i++)
		{
			if (moving != null && !(moving[i + prevStart] && moving[i + nextStart]))
			{
				continue;
			}
			int prevRow = (i + prevStart) * w;
			int nextRow = (i + nextStart) * w;
			long total = 0L;
			int samples = 0;
			for (int column = 0; column < w; column += horizontalStep)
			{
				total += Math.Abs(prev[prevRow + column] - next[nextRow + column]);
				samples++;
			}
			if (samples > 0)
			{
				rowScores.Add((double)total / (double)samples);
			}
		}
		int minimumRows = Math.Max(16, overlap / 24);
		if (rowScores.Count < minimumRows)
		{
			return double.MaxValue;
		}
		rowScores.Sort();
		int kept = Math.Max(1, (int)Math.Ceiling((double)rowScores.Count * 0.65));
		double percentile = rowScores[kept - 1];
		double sum = 0.0;
		for (int i = 0; i < kept; i++)
		{
			sum += rowScores[i];
		}
		return percentile * 0.75 + (sum / (double)kept) * 0.25;
	}

	private static double NormalizedSad(byte[] prev, byte[] next, int w, int h, int dh, int step, bool[]? moving)
	{
		int num = Math.Abs(dh);
		int num2 = h - num;
		if (num2 < MinOverlapFor(h))
		{
			return double.MaxValue;
		}
		int num3 = ((dh >= 0) ? dh : 0);
		int num4 = ((dh < 0) ? num : 0);
		long num5 = 0L;
		long num6 = 0L;
		for (int i = 0; i < num2; i += step)
		{
			if (moving == null || (moving[i + num3] && moving[i + num4]))
			{
				int num7 = (i + num3) * w;
				int num8 = (i + num4) * w;
				for (int j = 0; j < w; j += step)
				{
					num5 += Math.Abs(prev[num7 + j] - next[num8 + j]);
					num6++;
				}
			}
		}
		if (num6 != 0L)
		{
			return (double)num5 / (double)num6;
		}
		return double.MaxValue;
	}
}
