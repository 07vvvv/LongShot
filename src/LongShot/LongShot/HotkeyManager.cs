using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LongShot;

public sealed class HotkeyManager : IDisposable
{
	private const int WmHotkey = 786;

	private const int IdCurrent = 19536;

	private const int IdPending = 19537;

	private const int IdProbe = 19538;

	private readonly nint _hwnd;

	private HotkeySpec? _current;

	private HotkeySpec? _pending;

	private bool _disposed;

	public HotkeySpec? Current => _current;

	public HotkeySpec? Pending => _pending;

	public event Action<HotkeySpec>? Pressed;

	public event Action<HotkeySpec>? PendingPressed;

	public HotkeyManager(nint hwnd)
	{
		_hwnd = hwnd;
	}

	private static uint ToNative(HotkeySpec spec)
	{
		return (uint)(spec.EffectiveModifiers | HotkeyModifiers.NoRepeat);
	}

	internal static bool IsSameBinding(HotkeySpec left, HotkeySpec right)
	{
		return left.EffectiveModifiers == right.EffectiveModifiers && left.Key == right.Key;
	}

	public static bool TryProbe(nint hwnd, HotkeySpec spec, out string? error)
	{
		if (NativeMethods.RegisterHotKey(hwnd, IdProbe, ToNative(spec), (uint)spec.Key))
		{
			NativeMethods.UnregisterHotKey(hwnd, IdProbe);
			error = null;
			return true;
		}
		error = DescribeError(Marshal.GetLastWin32Error());
		return false;
	}

	public static string DescribeError(int code)
	{
		return code switch
		{
			1409 => "该组合键已被其他程序占用（ERROR_HOTKEY_ALREADY_REGISTERED）", 
			1400 => "窗口句柄无效（内部错误）", 
			87 => "组合键参数非法", 
			5 => "权限不足", 
			_ => $"注册失败（Win32 错误码 {code}）", 
		};
	}

	public bool RegisterCurrent(HotkeySpec spec, out string? error)
	{
		HotkeySpec current = _current;
		if ((object)current != null)
		{
			NativeMethods.UnregisterHotKey(_hwnd, IdCurrent);
			_current = null;
		}
		if (NativeMethods.RegisterHotKey(_hwnd, IdCurrent, ToNative(spec), (uint)spec.Key))
		{
			_current = spec;
			error = null;
			return true;
		}
		error = DescribeError(Marshal.GetLastWin32Error());
		if ((object)current != null && NativeMethods.RegisterHotKey(_hwnd, IdCurrent, ToNative(current), (uint)current.Key))
		{
			_current = current;
		}
		return false;
	}

	public bool RegisterPending(HotkeySpec spec, out string? error)
	{
		RollbackPending();
		if (NativeMethods.RegisterHotKey(_hwnd, IdPending, ToNative(spec), (uint)spec.Key))
		{
			_pending = spec;
			error = null;
			return true;
		}
		error = DescribeError(Marshal.GetLastWin32Error());
		return false;
	}

	public bool CommitPending(out string? error)
	{
		error = null;
		if ((object)_pending == null)
		{
			error = "没有待确认的热键";
			return false;
		}
		HotkeySpec pending = _pending;
		HotkeySpec current = _current;
		NativeMethods.UnregisterHotKey(_hwnd, IdPending);
		_pending = null;
		if ((object)current != null)
		{
			NativeMethods.UnregisterHotKey(_hwnd, IdCurrent);
			_current = null;
		}
		if (NativeMethods.RegisterHotKey(_hwnd, IdCurrent, ToNative(pending), (uint)pending.Key))
		{
			_current = pending;
			return true;
		}
		error = DescribeError(Marshal.GetLastWin32Error());
		if ((object)current != null && NativeMethods.RegisterHotKey(_hwnd, IdCurrent, ToNative(current), (uint)current.Key))
		{
			_current = current;
		}
		return false;
	}

	internal void SimulateCurrentPressed()
	{
		NativeMethods.PostMessage(_hwnd, (uint)WmHotkey, IdCurrent, IntPtr.Zero);
	}

	public void RollbackPending()
	{
		NativeMethods.UnregisterHotKey(_hwnd, IdPending);
		_pending = null;
	}

	public void UnregisterCurrent()
	{
		NativeMethods.UnregisterHotKey(_hwnd, IdCurrent);
		_current = null;
	}

	public bool HandleMessage(ref Message m)
	{
		if (m.Msg != WmHotkey)
		{
			return false;
		}
		int num = ((IntPtr)m.WParam).ToInt32();
		if (num == IdCurrent)
		{
			HotkeySpec current = _current;
			if ((object)current != null)
			{
				Pressed?.Invoke(current);
				return true;
			}
		}
		if (num == IdPending)
		{
			HotkeySpec pending = _pending;
			if ((object)pending != null)
			{
				PendingPressed?.Invoke(pending);
				return true;
			}
		}
		return true;
	}

	public void Dispose()
	{
		if (!_disposed)
		{
			_disposed = true;
			RollbackPending();
			UnregisterCurrent();
		}
	}
}
