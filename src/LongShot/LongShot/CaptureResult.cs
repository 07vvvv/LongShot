using System;

namespace LongShot;

public enum CaptureResultStatus
{
	Completed,
	Cancelled,
	Failed,
	Partial
}

public sealed record CaptureResult(
	CaptureResultStatus Status,
	string? FilePath,
	bool Saved,
	bool ClipboardCopied,
	bool LimitReached,
	bool AutoOpened,
	string? Message)
{
	public bool IsSuccess => Status == CaptureResultStatus.Completed;

	public static CaptureResult Cancelled(bool limitReached = false)
	{
		return new CaptureResult(CaptureResultStatus.Cancelled, null, false, false, limitReached, false, "已取消截图。");
	}

	public static CaptureResult Failed(string message, bool limitReached = false)
	{
		return new CaptureResult(CaptureResultStatus.Failed, null, false, false, limitReached, false, message);
	}
}
