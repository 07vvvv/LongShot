using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace LongShot;

internal static class CaptureNative
{
	public delegate nint LowLevelMouseProc(int nCode, nint wParam, nint lParam);

	private const int GwlExstyle = -20;

	public const int WsExTransparent = 32;

	public const int WmLeftButtonDown = 513;

	public const int WmRightButtonDown = 516;

	public const int WmMouseWheel = 522;

	private const uint WdaExcludeFromCapture = 17u;

	private static readonly nint HwndTopmost = new IntPtr(-1);

	private const uint SwpNoSize = 1u;

	private const uint SwpNoMove = 2u;

	private const uint SwpShowWindow = 64u;

	private const uint GaRoot = 2u;

	[StructLayout(LayoutKind.Sequential)]
	private struct MsllHookStruct
	{
		public Point Pt;

		public int MouseData;

		public int Flags;

		public int Time;

		public nint ExtraInfo;
	}

	[DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
	private static extern nint GetWindowLongPtr64(nint hWnd, int nIndex);

	[DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
	private static extern nint SetWindowLongPtr64(nint hWnd, int nIndex, nint dwNewLong);

#if DEBUG
[DllImport("user32.dll")]
public static extern bool SetCursorPos(int x, int y);
#endif

	[DllImport("user32.dll")]
	public static extern bool GetCursorPos(out Point point);

	[DllImport("user32.dll", SetLastError = true)]
	public static extern nint SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, nint hMod, uint dwThreadId);

	[DllImport("user32.dll", SetLastError = true)]
	public static extern bool UnhookWindowsHookEx(nint hhk);

	[DllImport("user32.dll")]
	public static extern nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

	[DllImport("user32.dll")]
	private static extern nint WindowFromPoint(Point point);

	[DllImport("user32.dll")]
	private static extern nint GetAncestor(nint hwnd, uint flags);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool PostMessage(nint hWnd, uint msg, nint wParam, nint lParam);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool SetWindowDisplayAffinity(nint hWnd, uint dwAffinity);

	public static void ForceTopmost(nint hwnd)
	{
		SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0, SwpNoSize | SwpNoMove | SwpShowWindow);
	}

	public static void MakeClickThrough(nint hwnd)
	{
		long style = GetExStyle(hwnd);
		SetWindowLongPtr64(hwnd, GwlExstyle, new nint(style | WsExTransparent));
	}

	public static long GetExStyle(nint hwnd)
	{
		return ((IntPtr)GetWindowLongPtr64(hwnd, GwlExstyle)).ToInt64();
	}

	public static bool TryExcludeFromCapture(nint hwnd)
	{
		return SetWindowDisplayAffinity(hwnd, WdaExcludeFromCapture);
	}

	public static bool TryGetWheelDelta(nint lParam, out int delta)
	{
		delta = 0;
		if (lParam == IntPtr.Zero)
		{
			return false;
		}
		MsllHookStruct data = Marshal.PtrToStructure<MsllHookStruct>(lParam);
		delta = (short)((data.MouseData >> 16) & 0xFFFF);
		return delta != 0;
	}

	public static bool TryGetMouseScreenPoint(nint lParam, out Point point)
	{
		point = default;
		if (lParam == IntPtr.Zero)
		{
			return false;
		}
		MsllHookStruct data = Marshal.PtrToStructure<MsllHookStruct>(lParam);
		point = data.Pt;
		return true;
	}

	public static bool TryPostMouseWheel(Point screenPoint, int delta)
	{
		if (delta == 0)
		{
			return true;
		}
		nint target = WindowFromPoint(screenPoint);
		if (target == IntPtr.Zero)
		{
			return false;
		}
		long wheelState = ((long)(delta & 0xFFFF) << 16) & 0xFFFFFFFFL;
		long location = ((long)(screenPoint.Y & 0xFFFF) << 16) | (uint)(screenPoint.X & 0xFFFF);
		if (PostMessage(target, WmMouseWheel, (nint)wheelState, (nint)location))
		{
			return true;
		}
		nint root = GetAncestor(target, GaRoot);
		return root != IntPtr.Zero
			&& root != target
			&& PostMessage(root, WmMouseWheel, (nint)wheelState, (nint)location);
	}
}
