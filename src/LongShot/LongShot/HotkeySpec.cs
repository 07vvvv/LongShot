using System.Collections.Generic;
using System.Windows.Forms;

namespace LongShot;

public sealed record HotkeySpec(HotkeyModifiers Modifiers, Keys Key)
{
	public HotkeyModifiers EffectiveModifiers => Modifiers & ~HotkeyModifiers.NoRepeat;

	public bool HasWin => EffectiveModifiers.HasFlag(HotkeyModifiers.Win);

	public string Display
	{
		get
		{
			List<string> list = new List<string>(5);
			if (EffectiveModifiers.HasFlag(HotkeyModifiers.Control))
			{
				list.Add("Ctrl");
			}
			if (EffectiveModifiers.HasFlag(HotkeyModifiers.Alt))
			{
				list.Add("Alt");
			}
			if (EffectiveModifiers.HasFlag(HotkeyModifiers.Shift))
			{
				list.Add("Shift");
			}
			if (EffectiveModifiers.HasFlag(HotkeyModifiers.Win))
			{
				list.Add("Win");
			}
			list.Add(HotkeyRules.KeyName(Key));
			return string.Join("+", list);
		}
	}

	public override string ToString()
	{
		return Display;
	}
}
