using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LongShot;

internal static class SelftestRunner
{
	private struct KEYBDINPUT
	{
		public ushort wVk;

		public ushort wScan;

		public uint dwFlags;

		public uint time;

		public nint dwExtraInfo;
	}

	private struct MOUSEINPUT
	{
		public int dx;

		public int dy;

		public uint mouseData;

		public uint dwFlags;

		public uint time;

		public nint dwExtraInfo;
	}

	[StructLayout(LayoutKind.Explicit)]
	private struct InputUnion
	{
		[FieldOffset(0)]
		public KEYBDINPUT ki;

		[FieldOffset(0)]
		public MOUSEINPUT mi;
	}

	private struct INPUT
	{
		public uint type;

		public InputUnion u;
	}

	private const byte VkControl = 17;

	private const byte VkMenu = 18;

	private const byte VkShift = 16;

	private const byte VkLWin = 91;

	private const byte VkRWin = 92;

	private const byte VkF9 = 120;

	private const uint KeyEventKeyUp = 2u;

	private const uint InputKeyboard = 1u;

	[DllImport("user32.dll", SetLastError = true)]
	private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

	[DllImport("user32.dll")]
	private static extern short GetAsyncKeyState(int vKey);

	public static void Run()
	{
		ProbeRunner.UseUtf8Console();
		HotkeySpec spec = new HotkeySpec(HotkeyModifiers.Alt | HotkeyModifiers.Control, Keys.F9);
		HotkeyHostForm host = HiddenHost.Create();
		HotkeyManager manager = null;
		int hits = 0;
		host.Shown += async (object? _, EventArgs _) =>
		{
			manager = new HotkeyManager(host.Handle);
			host.Hotkeys = manager;
			manager.Pressed += (HotkeySpec hotkeySpec) =>
			{
				hits++;
			};
			if (!manager.RegisterCurrent(spec, out string error))
			{
				Console.WriteLine($"SKIP：{spec.Display} 已被占用，无法自检（{error}）");
				host.Close();
			}
			else
			{
				Console.WriteLine("=== 端到端自检：" + spec.Display + " ===");
				Console.WriteLine($"  INPUT 结构体大小 = {Marshal.SizeOf<INPUT>()}（x64 应为 40）");
				Console.WriteLine("  注入前按下中的修饰键：" + ModifierState());
				manager.SimulateCurrentPressed();
				await Task.Delay(250);
				Console.WriteLine((hits >= 1) ? "  [1/2] PASS：消息处理链路正常（自投 WM_HOTKEY 已收到）" : "  [1/2] FAIL：自投 WM_HOTKEY 也没收到 —— 问题在消息处理链路");
				bool flag = false;
				for (int attempt = 1; attempt <= 2; attempt++)
				{
					if (flag)
					{
						break;
					}
					ReleaseAllModifiers();
					int before = hits;
					uint injected = Synthesize();
					int lastError = Marshal.GetLastWin32Error();
					await Task.Delay(1200);
					flag = hits > before;
					Console.WriteLine($"  [2/2] 第 {attempt} 次注入 {injected}/6 个事件（错误码 {lastError}）→ {(flag ? "触发成功" : "未触发")}，注入后修饰键：{ModifierState()}");
				}
				Console.WriteLine(flag ? "  [2/2] PASS：合成按键触发了热键 —— 注册→系统派发→消息处理全链路通。" : "  [2/2] FAIL：按键已注入但未触发热键（试了两次）。这一环依赖会话输入状态，可能受远程会话/沙箱影响。");
				host.Close();
			}
		};
		Application.Run(host);
		manager?.Dispose();
	}

	private static uint Synthesize()
	{
		INPUT[] array = new INPUT[6]
		{
			Key(VkControl, keyUp: false),
			Key(VkMenu, keyUp: false),
			Key(VkF9, keyUp: false),
			Key(VkF9, keyUp: true),
			Key(VkMenu, keyUp: true),
			Key(VkControl, keyUp: true)
		};
		return SendInput((uint)array.Length, array, Marshal.SizeOf<INPUT>());
	}

	private static void ReleaseAllModifiers()
	{
		ushort[] array = new ushort[5] { VkControl, VkMenu, VkShift, VkLWin, VkRWin };
		for (int i = 0; i < array.Length; i++)
		{
			Emit(array[i], keyUp: true);
		}
	}

	private static uint Emit(ushort vk, bool keyUp)
	{
		INPUT[] pInputs = new INPUT[1] { Key(vk, keyUp) };
		uint result = SendInput(1u, pInputs, Marshal.SizeOf<INPUT>());
		Thread.Sleep(40);
		return result;
	}

	private static INPUT Key(ushort vk, bool keyUp)
	{
		return new INPUT
		{
			type = InputKeyboard,
			u = new InputUnion
			{
				ki = new KEYBDINPUT
				{
					wVk = vk,
					dwFlags = (keyUp ? KeyEventKeyUp : 0u)
				}
			}
		};
	}

	private static string ModifierState()
	{
		List<string> list = new List<string>(4);
		if ((GetAsyncKeyState(VkControl) & 0x8000) != 0)
		{
			list.Add("Ctrl");
		}
		if ((GetAsyncKeyState(VkMenu) & 0x8000) != 0)
		{
			list.Add("Alt");
		}
		if ((GetAsyncKeyState(VkShift) & 0x8000) != 0)
		{
			list.Add("Shift");
		}
		if (((GetAsyncKeyState(VkLWin) | GetAsyncKeyState(VkRWin)) & 0x8000) != 0)
		{
			list.Add("Win");
		}
		if (list.Count != 0)
		{
			return string.Join("+", list);
		}
		return "(无)";
	}
}
