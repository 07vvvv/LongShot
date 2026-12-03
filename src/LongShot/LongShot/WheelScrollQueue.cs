using System;
using System.Collections.Generic;

namespace LongShot;

internal sealed class WheelScrollQueue
{
	public const int StandardWheelDelta = 120;

	private const int PendingFlushIntervalMilliseconds = 16;

	private readonly Queue<int> _steps = new Queue<int>();

	private readonly object _gate = new object();

	private long _pendingDelta;

	private long _pendingFlushAtMilliseconds;

	public int Count
	{
		get
		{
			lock (_gate)
			{
				return _steps.Count + ((_pendingDelta != 0L) ? 1 : 0);
			}
		}
	}

	public bool HasPending
	{
		get
		{
			lock (_gate)
			{
				return _pendingDelta != 0L;
			}
		}
	}

	public void Enqueue(int delta)
	{
		if (delta == 0)
		{
			return;
		}
		int sign = Math.Sign(delta);
		lock (_gate)
		{
			if (_pendingDelta != 0L && Math.Sign(_pendingDelta) != sign)
			{
				FlushPendingLocked();
			}
			bool wasEmpty = _pendingDelta == 0L;
			_pendingDelta += delta;
			if (wasEmpty)
			{
				_pendingFlushAtMilliseconds = Environment.TickCount64 + PendingFlushIntervalMilliseconds;
			}
			EmitFullStepsLocked();
		}
	}

	private void EmitFullStepsLocked()
	{
		while (Math.Abs(_pendingDelta) >= StandardWheelDelta)
		{
			int step = Math.Sign(_pendingDelta) * StandardWheelDelta;
			_steps.Enqueue(step);
			_pendingDelta -= step;
		}
		if (_pendingDelta == 0L)
		{
			_pendingFlushAtMilliseconds = 0L;
		}
	}

	private void FlushPendingLocked()
	{
		if (_pendingDelta != 0L)
		{
			_steps.Enqueue((int)_pendingDelta);
			_pendingDelta = 0L;
			_pendingFlushAtMilliseconds = 0L;
		}
	}

	public bool TryDequeue(out int delta)
	{
		return TryDequeue(out delta, flushPending: false);
	}

	public bool TryDequeue(out int delta, bool flushPending)
	{
		lock (_gate)
		{
			if (_steps.TryDequeue(out delta))
			{
				return true;
			}
			if (_pendingDelta != 0L
				&& (flushPending || Environment.TickCount64 >= _pendingFlushAtMilliseconds))
			{
				delta = (int)_pendingDelta;
				_pendingDelta = 0L;
				_pendingFlushAtMilliseconds = 0L;
				return true;
			}
			delta = 0;
			return false;
		}
	}

	public bool TryDequeueBatch(int maximumSteps, out int[] deltas)
	{
		deltas = Array.Empty<int>();
		if (maximumSteps <= 0)
		{
			return false;
		}
		lock (_gate)
		{
			if (_steps.Count == 0
				&& _pendingDelta != 0L
				&& Environment.TickCount64 >= _pendingFlushAtMilliseconds)
			{
				FlushPendingLocked();
			}
			if (_steps.Count == 0)
			{
				return false;
			}
			int direction = Math.Sign(_steps.Peek());
			int count = 0;
			int[] batch = new int[Math.Min(maximumSteps, _steps.Count)];
			while (count < batch.Length)
			{
				int next = _steps.Peek();
				if (Math.Sign(next) != direction)
				{
					break;
				}
				batch[count++] = _steps.Dequeue();
			}
			if (count != batch.Length)
			{
				Array.Resize(ref batch, count);
			}
			deltas = batch;
			return count > 0;
		}
	}

	public void Clear()
	{
		lock (_gate)
		{
			_steps.Clear();
			_pendingDelta = 0L;
			_pendingFlushAtMilliseconds = 0L;
		}
	}
}
