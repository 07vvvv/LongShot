using System;
using System.Text;
using System.Windows.Forms;

namespace LongShot;

internal static class ProbeRunner
{
	private static readonly (string Name, HotkeySpec Spec)[] Candidates = new (string, HotkeySpec)[15]
	{
		("Ctrl+Alt+L", new HotkeySpec(HotkeyModifiers.Alt | HotkeyModifiers.Control, Keys.L)),
		("Ctrl+Alt+A", new HotkeySpec(HotkeyModifiers.Alt | HotkeyModifiers.Control, Keys.A)),
		("Ctrl+Alt+S", new HotkeySpec(HotkeyModifiers.Alt | HotkeyModifiers.Control, Keys.S)),
		("Ctrl+Alt+P", new HotkeySpec(HotkeyModifiers.Alt | HotkeyModifiers.Control, Keys.P)),
		("Ctrl+Shift+A", new HotkeySpec(HotkeyModifiers.Control | HotkeyModifiers.Shift, Keys.A)),
		("Ctrl+Shift+S", new HotkeySpec(HotkeyModifiers.Control | HotkeyModifiers.Shift, Keys.S)),
		("Win+Shift+S", new HotkeySpec(HotkeyModifiers.Shift | HotkeyModifiers.Win, Keys.S)),
		("Win+E", new HotkeySpec(HotkeyModifiers.Win, Keys.E)),
		("Win+R", new HotkeySpec(HotkeyModifiers.Win, Keys.R)),
		("Win+L", new HotkeySpec(HotkeyModifiers.Win, Keys.L)),
		("Win+Tab", new HotkeySpec(HotkeyModifiers.Win, Keys.Tab)),
		("Ctrl+Shift+Esc", new HotkeySpec(HotkeyModifiers.Control | HotkeyModifiers.Shift, Keys.Escape)),
		("Alt+Tab", new HotkeySpec(HotkeyModifiers.Alt, Keys.Tab)),
		("Ctrl+Alt+Del", new HotkeySpec(HotkeyModifiers.Alt | HotkeyModifiers.Control, Keys.Delete)),
		("PrintScreen（无修饰键）", new HotkeySpec(HotkeyModifiers.None, Keys.Snapshot))
	};

	public static void Run()
	{
		UseUtf8Console();
		using HotkeyHostForm host = HiddenHost.Create();
		try
		{
			host.CreateControl();
			Dump(host.Handle);
		}
		finally
		{
			host.Close();
		}
	}

	private static void Dump(nint hwnd)
	{
		Console.WriteLine("=== 全局热键占用探测（试注册后立即注销，不改变系统状态）===");
		Console.WriteLine();
		(string, HotkeySpec)[] candidates = Candidates;
		for (int i = 0; i < candidates.Length; i++)
		{
			(string, HotkeySpec) tuple = candidates[i];
			string item = tuple.Item1;
			HotkeySpec item2 = tuple.Item2;
			CheckResult checkResult = HotkeyRules.Check(item2);
			string value;
			if (checkResult.Severity != CheckSeverity.Reject)
			{
				if (HotkeyManager.TryProbe(hwnd, item2, out string error))
				{
					value = ((checkResult.Severity == CheckSeverity.Warn) ? "可注册（系统保留键，已警告）" : "可注册（未被占用）");
				}
				else
				{
					value = "不可用：" + error;
				}
			}
			else
			{
				value = "本地规则拒绝：" + checkResult.Message;
			}
			Console.WriteLine($"  {item,-24} {value}");
		}
		Console.WriteLine();
		Console.WriteLine("=== 探测结束 ===");
	}

	internal static void UseUtf8Console()
	{
		try
		{
			Console.OutputEncoding = Encoding.UTF8;
		}
		catch
		{
		}
	}
}
