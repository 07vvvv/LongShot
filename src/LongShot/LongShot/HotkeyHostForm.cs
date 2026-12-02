using System.ComponentModel;
using System.Windows.Forms;

namespace LongShot;

public class HotkeyHostForm : Form
{
	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	public HotkeyManager? Hotkeys { get; set; }

	protected override void WndProc(ref Message m)
	{
		if (Hotkeys == null || !Hotkeys.HandleMessage(ref m))
		{
			base.WndProc(ref m);
		}
	}
}
