using System.Drawing;
using System.Windows.Forms;

namespace LongShot;

internal static class HiddenHost
{
	public static HotkeyHostForm Create()
	{
		return new HotkeyHostForm
		{
			Opacity = 0.0,
			ShowInTaskbar = false,
			FormBorderStyle = FormBorderStyle.None,
			StartPosition = FormStartPosition.Manual,
			Location = new Point(-4000, -4000),
			Size = new Size(1, 1)
		};
	}
}
