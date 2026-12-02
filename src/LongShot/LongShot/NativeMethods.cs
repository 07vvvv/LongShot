using System.Runtime.InteropServices;

namespace LongShot;

internal static class NativeMethods
{
	[DllImport("user32.dll", SetLastError = true)]
	public static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

	[DllImport("user32.dll", SetLastError = true)]
	public static extern bool UnregisterHotKey(nint hWnd, int id);

	[DllImport("user32.dll", SetLastError = true)]
	public static extern bool PostMessage(nint hWnd, uint msg, nint wParam, nint lParam);
}
