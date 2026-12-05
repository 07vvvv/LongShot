using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace LongShot;

internal static class CaptureNative
{
	public delegate nint LowLevelMouseProc(int nCode, nint wParam, nint lParam);

	private const int GwlExstyle = -20;

	public const int WsExTransparent = 32;

	public const int WmLeftButtonDown = 513;

	public const int WmRightButtonDown = 516;

	public const int WmMouseWheel = 522;

	public const int WhKeyboardLl = 13;

	public const int WmKeyDown = 256;

	public const int WmSysKeyDown = 260;

	public const int WmKeyUp = 257;

	public const int WmSysKeyUp = 261;

	public const int VkEscape = 27;

	public const int VkReturn = 13;

	private const uint WdaExcludeFromCapture = 17u;

	private static readonly nint HwndTopmost = new IntPtr(-1);

	private const uint SwpNoSize = 1u;

	private const uint SwpNoMove = 2u;

	private const uint SwpShowWindow = 64u;

	private const uint GaRoot = 2u;

	private const int DwmwaCloaked = 14;

	private const long WsExNoActivate = 0x08000000L;

	private delegate bool EnumChildProc(nint hwnd, nint lParam);

	private delegate bool EnumWindowsProc(nint hwnd, nint lParam);

	[StructLayout(LayoutKind.Sequential)]
	private struct MsllHookStruct
	{
		public Point Pt;

		public int MouseData;

		public int Flags;

		public int Time;

		public nint ExtraInfo;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct WindowRect
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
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

	[DllImport("user32.dll")]
	private static extern nint GetParent(nint hwnd);

	[DllImport("user32.dll")]
	private static extern bool EnumChildWindows(nint parent, EnumChildProc callback, nint lParam);

	[DllImport("user32.dll")]
	private static extern bool EnumWindows(EnumWindowsProc callback, nint lParam);

	[DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetClassNameW")]
	private static extern int GetClassName(nint hwnd, StringBuilder className, int maxCount);

	[DllImport("user32.dll")]
	private static extern bool IsWindowVisible(nint hwnd);

	[DllImport("user32.dll")]
	private static extern bool GetWindowRect(nint hwnd, out WindowRect rect);

	[DllImport("user32.dll")]
	private static extern bool SetForegroundWindow(nint hWnd);

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(nint hWnd, out uint processId);

	[DllImport("dwmapi.dll")]
	private static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out int value, int size);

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
		nint hit = WindowFromPoint(screenPoint);
		if (hit == IntPtr.Zero)
		{
			return false;
		}
		long wheelState = ((long)(delta & 0xFFFF) << 16) & 0xFFFFFFFFL;
		long location = ((long)(screenPoint.Y & 0xFFFF) << 16) | (uint)(screenPoint.X & 0xFFFF);
		nint browserTarget = FindBrowserAncestor(hit);
		nint chromeTarget = FindChromeRenderTarget(hit, screenPoint, browserTarget);
		if (chromeTarget != IntPtr.Zero
			&& PostMessage(chromeTarget, WmMouseWheel, (nint)wheelState, (nint)location))
		{
			return true;
		}
		if (browserTarget != IntPtr.Zero
			&& browserTarget != hit
			&& PostMessage(browserTarget, WmMouseWheel, (nint)wheelState, (nint)location))
		{
			return true;
		}
		if (PostMessage(hit, WmMouseWheel, (nint)wheelState, (nint)location))
		{
			return true;
		}
		nint root = GetAncestor(hit, GaRoot);
		return root != IntPtr.Zero
			&& root != hit
			&& PostMessage(root, WmMouseWheel, (nint)wheelState, (nint)location);
	}

	public static bool TryActivateWindowAt(Point screenPoint)
	{
		uint self = (uint)Environment.ProcessId;
		nint found = IntPtr.Zero;
		EnumWindows(delegate(nint hwnd, nint _)
		{
			if (!IsWindowVisible(hwnd) || !GetWindowRect(hwnd, out WindowRect rect))
			{
				return true;
			}
			Rectangle bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
			if (!bounds.Contains(screenPoint) || bounds.Width < 32 || bounds.Height < 32)
			{
				return true;
			}
			GetWindowThreadProcessId(hwnd, out uint processId);
			if (processId == self)
			{
				return true;
			}
			if (DwmGetWindowAttribute(hwnd, DwmwaCloaked, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
			{
				return true;
			}
			if ((GetExStyle(hwnd) & (WsExNoActivate | (long)WsExTransparent)) != 0L)
			{
				return true;
			}
			string className = GetWindowClass(hwnd);
			if (string.Equals(className, "Progman", StringComparison.Ordinal)
				|| string.Equals(className, "WorkerW", StringComparison.Ordinal)
				|| string.Equals(className, "Shell_TrayWnd", StringComparison.Ordinal)
				|| string.Equals(className, "Shell_SecondaryTrayWnd", StringComparison.Ordinal))
			{
				return true;
			}
			found = hwnd;
			return false;
		}, IntPtr.Zero);
		return found != IntPtr.Zero && SetForegroundWindow(found);
	}

	private static nint FindChromeRenderTarget(nint hit, Point screenPoint, nint browserTarget)
	{
		string hitClass = GetWindowClass(hit);
		if (string.Equals(hitClass, "Chrome_RenderWidgetHostHWND", StringComparison.Ordinal))
		{
			return hit;
		}
		if (browserTarget == IntPtr.Zero
			&& !string.Equals(hitClass, "Intermediate D3D Window", StringComparison.Ordinal))
		{
			return IntPtr.Zero;
		}
		nint root = GetAncestor(hit, GaRoot);
		if (root == IntPtr.Zero)
		{
			root = hit;
		}
		nint best = IntPtr.Zero;
		long bestArea = long.MaxValue;
		EnumChildWindows(root, delegate(nint hwnd, nint _)
		{
			if (!IsWindowVisible(hwnd)
				|| !string.Equals(GetWindowClass(hwnd), "Chrome_RenderWidgetHostHWND", StringComparison.Ordinal)
				|| !GetWindowRect(hwnd, out WindowRect rect))
			{
				return true;
			}
			Rectangle bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
			if (!bounds.Contains(screenPoint))
			{
				return true;
			}
			long area = (long)bounds.Width * bounds.Height;
			if (area < bestArea)
			{
				bestArea = area;
				best = hwnd;
			}
			return true;
		}, IntPtr.Zero);
		return best;
	}

	private static nint FindBrowserAncestor(nint hit)
	{
		nint current = hit;
		for (int depth = 0; depth < 8 && current != IntPtr.Zero; depth++)
		{
			string className = GetWindowClass(current);
			if (string.Equals(className, "Chrome_WidgetWin_1", StringComparison.Ordinal)
				|| string.Equals(className, "CefBrowserWindow", StringComparison.Ordinal))
			{
				return current;
			}
			current = GetParent(current);
		}
		return IntPtr.Zero;
	}

	private static string GetWindowClass(nint hwnd)
	{
		StringBuilder className = new StringBuilder(256);
		return GetClassName(hwnd, className, className.Capacity) > 0
			? className.ToString()
			: string.Empty;
	}
}
