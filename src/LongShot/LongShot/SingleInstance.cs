using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace LongShot;

internal static class SingleInstance
{
	private const string MutexName = "Local\\LongShot.SingleInstance";

	private const string ActivateMessageName = "LongShot.ActivateWindow.v1";

	private const int HwndBroadcast = 0xFFFF;

	private const uint SmtoBlock = 0x0001;

	private const uint SmtoAbortIfHung = 0x0002;

	private static Mutex? _mutex;

	public static int ActivationMessage { get; } = RegisterWindowMessage(ActivateMessageName);

	[DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern int RegisterWindowMessage(string message);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern nint SendMessageTimeout(nint hWnd, int msg, nint wParam, nint lParam, uint flags, uint timeout, out nint result);

	public static bool TryClaim()
	{
		try
		{
			_mutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
			if (createdNew)
			{
				return true;
			}
		}
		catch
		{
			StartLog.Write("单实例：Mutex 创建失败，照常启动");
			return true;
		}
		if (ActivationMessage == 0)
		{
			StartLog.Write("单实例：激活消息注册失败，本次退出以避免静默多开");
			return false;
		}
		for (int attempt = 0; attempt < 8; attempt++)
		{
			try
			{
				nint sent = SendMessageTimeout(new nint(HwndBroadcast), ActivationMessage, nint.Zero, nint.Zero, SmtoBlock | SmtoAbortIfHung, 150, out _);
				if (sent != nint.Zero)
				{
					StartLog.Write("单实例：已请求已有实例显示设置窗口");
				}
			}
			catch
			{
			}
			Thread.Sleep(100);
		}
		return false;
	}
}
