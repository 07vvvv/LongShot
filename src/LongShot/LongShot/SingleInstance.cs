using System;
using System.Diagnostics;
using System.IO;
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

	// 单实例名是全局的：旧版本还驻留托盘时，双击新版本只会激活旧进程，
	// 用户会以为「更新没生效」。这里判断是否有其他路径的 LongShot 在运行。
	public static bool HasOlderInstance()
	{
		try
		{
			using Process current = Process.GetCurrentProcess();
			string? currentPath = Environment.ProcessPath;
			DateTime? exeWriteTime = null;
			if (!string.IsNullOrEmpty(currentPath) && File.Exists(currentPath))
			{
				exeWriteTime = File.GetLastWriteTimeUtc(currentPath);
			}
			foreach (Process process in Process.GetProcessesByName(current.ProcessName))
			{
				try
				{
					if (process.Id == current.Id)
					{
						continue;
					}
					string? path = process.MainModule?.FileName;
					bool differentPath = !string.IsNullOrEmpty(path)
						&& !string.IsNullOrEmpty(currentPath)
						&& !string.Equals(path, currentPath, StringComparison.OrdinalIgnoreCase);
					// 同路径也要判断：exe 已被替换，但旧进程仍在跑旧代码。
					bool olderThanExe = exeWriteTime.HasValue
						&& process.StartTime.ToUniversalTime() < exeWriteTime.Value.AddSeconds(-1);
					if (differentPath || olderThanExe)
					{
						return true;
					}
				}
				catch
				{
				}
				finally
				{
					process.Dispose();
				}
			}
		}
		catch
		{
		}
		return false;
	}
}
