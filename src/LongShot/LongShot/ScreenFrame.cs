using System;

namespace LongShot;

public sealed class ScreenFrame
{
	public int Width { get; init; }

	public int Height { get; init; }

	public byte[] Gray { get; init; } = Array.Empty<byte>();

	public int[] Pixels { get; init; } = Array.Empty<int>();
}
