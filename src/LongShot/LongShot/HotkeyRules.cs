using System.Windows.Forms;

namespace LongShot;

public static class HotkeyRules
{
	private static readonly (HotkeyModifiers Mods, Keys Key, string Why)[] SystemReserved = new (HotkeyModifiers, Keys, string)[17]
	{
		(HotkeyModifiers.Win, Keys.E, "Win+E 由资源管理器占用"),
		(HotkeyModifiers.Win, Keys.R, "Win+R 由“运行”对话框占用"),
		(HotkeyModifiers.Win, Keys.D, "Win+D 由“显示桌面”占用"),
		(HotkeyModifiers.Win, Keys.I, "Win+I 由系统设置占用"),
		(HotkeyModifiers.Win, Keys.A, "Win+A 由操作中心占用"),
		(HotkeyModifiers.Win, Keys.X, "Win+X 由快速链接菜单占用"),
		(HotkeyModifiers.Win, Keys.S, "Win+S 由系统搜索占用"),
		(HotkeyModifiers.Win, Keys.L, "Win+L 由系统锁定屏幕占用"),
		(HotkeyModifiers.Win, Keys.Tab, "Win+Tab 由任务视图占用"),
		(HotkeyModifiers.Win, Keys.Space, "Win+Space 由输入法切换占用"),
		(HotkeyModifiers.Alt, Keys.Tab, "Alt+Tab 由任务切换器占用"),
		(HotkeyModifiers.Alt, Keys.Escape, "Alt+Esc 由系统窗口切换占用"),
		(HotkeyModifiers.Alt, Keys.F4, "Alt+F4 由系统关闭窗口占用"),
		(HotkeyModifiers.Alt, Keys.Space, "Alt+Space 由窗口系统菜单占用"),
		(HotkeyModifiers.Control | HotkeyModifiers.Shift, Keys.Escape, "Ctrl+Shift+Esc 由任务管理器占用"),
		(HotkeyModifiers.Control, Keys.Space, "Ctrl+Space 通常由输入法切换占用"),
		(HotkeyModifiers.None, Keys.Snapshot, "PrintScreen 通常被系统截图设置占用")
	};

	private static readonly (HotkeyModifiers Mods, Keys Key, string Why)[] Impossible = new (HotkeyModifiers, Keys, string)[1] { (HotkeyModifiers.Alt | HotkeyModifiers.Control, Keys.Delete, "Ctrl+Alt+Del 是系统安全注意序列（SAS），任何程序都无法注册") };

	public static bool IsModifierKey(Keys key)
	{
		if ((uint)(key - 16) <= 2u || (uint)(key - 91) <= 1u || (uint)(key - 160) <= 5u)
		{
			return true;
		}
		return false;
	}

	public static string KeyName(Keys key)
	{
		switch (key)
		{
		case Keys.D0:
		case Keys.D1:
		case Keys.D2:
		case Keys.D3:
		case Keys.D4:
		case Keys.D5:
		case Keys.D6:
		case Keys.D7:
		case Keys.D8:
		case Keys.D9:
			return ((int)(key - 48)).ToString();
		case Keys.NumPad0:
		case Keys.NumPad1:
		case Keys.NumPad2:
		case Keys.NumPad3:
		case Keys.NumPad4:
		case Keys.NumPad5:
		case Keys.NumPad6:
		case Keys.NumPad7:
		case Keys.NumPad8:
		case Keys.NumPad9:
			return "Num" + (int)(key - 96);
		case Keys.Oem3:
			return "`";
		case Keys.OemMinus:
			return "-";
		case Keys.Oemplus:
			return "=";
		case Keys.OemOpenBrackets:
			return "[";
		case Keys.OemCloseBrackets:
			return "]";
		case Keys.OemPipe:
			return "\\";
		case Keys.OemSemicolon:
			return ";";
		case Keys.Oem7:
			return "'";
		case Keys.Oemcomma:
			return ",";
		case Keys.OemPeriod:
			return ".";
		case Keys.OemQuestion:
			return "/";
		case Keys.None:
			return "(未设置)";
		default:
			return key.ToString();
		}
	}

	public static CheckResult Check(HotkeySpec spec)
	{
		HotkeyModifiers effectiveModifiers = spec.EffectiveModifiers;
		if (spec.Key == Keys.None)
		{
			return new CheckResult(CheckSeverity.Reject, "请先按下一个主键。");
		}
		if (IsModifierKey(spec.Key))
		{
			return new CheckResult(CheckSeverity.Reject, "主键不能是修饰键本身。");
		}
		if (effectiveModifiers == HotkeyModifiers.None)
		{
			return new CheckResult(CheckSeverity.Reject, "必须至少包含一个修饰键（Ctrl / Alt / Shift / Win），否则会吞掉正常按键输入。");
		}
		(HotkeyModifiers, Keys, string)[] impossible = Impossible;
		for (int i = 0; i < impossible.Length; i++)
		{
			var (hotkeyModifiers, keys, text) = impossible[i];
			if (hotkeyModifiers == effectiveModifiers && keys == spec.Key)
			{
				return new CheckResult(CheckSeverity.Reject, text + "，该组合键无法设置。");
			}
		}
		impossible = SystemReserved;
		for (int i = 0; i < impossible.Length; i++)
		{
			var (hotkeyModifiers2, keys2, text2) = impossible[i];
			if (hotkeyModifiers2 == effectiveModifiers && keys2 == spec.Key)
			{
				return new CheckResult(CheckSeverity.Warn, text2 + "，多半无法设置。");
			}
		}
		return new CheckResult(CheckSeverity.Ok, string.Empty);
	}
}
