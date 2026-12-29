using System;
using System.Drawing;
using System.Windows.Forms;

namespace LongShot;

// 托盘菜单里的「固定区域」小对话框：自动识别不准时，用户直接填固定区域像素。
internal sealed class FixedRegionDialog : Form
{
	private readonly NumericUpDown _left = CreateNumber();

	private readonly NumericUpDown _right = CreateNumber();

	private readonly NumericUpDown _top = CreateNumber();

	private readonly NumericUpDown _bottom = CreateNumber();

	public int FixedLeft => (int)_left.Value;

	public int FixedRight => (int)_right.Value;

	public int FixedTop => (int)_top.Value;

	public int FixedBottom => (int)_bottom.Value;

	public FixedRegionDialog(AppSettings settings)
	{
		Text = "固定区域（像素）";
		FormBorderStyle = FormBorderStyle.FixedDialog;
		StartPosition = FormStartPosition.CenterParent;
		MaximizeBox = false;
		MinimizeBox = false;
		ShowInTaskbar = false;
		AutoScaleMode = AutoScaleMode.Dpi;
		AutoScaleDimensions = new SizeF(96f, 96f);
		ClientSize = new Size(344, 272);
		Font = new Font("Microsoft YaHei UI", 9f);
		BackColor = Color.White;

		Label hint = new Label
		{
			Text = "每侧可单独设置，填 0 自动识别。\r\n设置会保留到下次截图，切换窗口后可恢复自动。",
			Bounds = new Rectangle(18, 14, 310, 44)
		};
		Controls.Add(hint);

		AddRow("左侧宽度", _left, 16, 64, settings.FixedLeft);
		AddRow("右侧宽度", _right, 16, 100, settings.FixedRight);
		AddRow("顶部高度", _top, 16, 136, settings.FixedTop);
		AddRow("底部高度", _bottom, 16, 172, settings.FixedBottom);

		Button reset = new Button
		{
			Text = "全部自动",
			Bounds = new Rectangle(18, 222, 92, 32)
		};
		reset.Click += (_, _) => ResetToAutomatic();
		Controls.Add(reset);

		Button ok = new Button
		{
			Text = "保存",
			DialogResult = DialogResult.OK,
			Bounds = new Rectangle(158, 222, 80, 32)
		};
		Button cancel = new Button
		{
			Text = "取消",
			DialogResult = DialogResult.Cancel,
			Bounds = new Rectangle(246, 222, 80, 32)
		};
		Controls.Add(ok);
		Controls.Add(cancel);
		AcceptButton = ok;
		CancelButton = cancel;
	}

	internal void ResetToAutomatic()
	{
		_left.Value = _right.Value = _top.Value = _bottom.Value = 0;
	}

	private void AddRow(string label, NumericUpDown numeric, int x, int y, int value)
	{
		Controls.Add(new Label
		{
			Text = label,
			Bounds = new Rectangle(x, y + 3, 80, 22)
		});
		numeric.AccessibleName = label + "（像素）";
		numeric.TextAlign = HorizontalAlignment.Right;
		numeric.Bounds = new Rectangle(x + 104, y, 162, 24);
		Controls.Add(new Label { Text = "px", Bounds = new Rectangle(292, y + 3, 32, 22) });
		numeric.Value = Math.Clamp(value, 0, 4000);
		Controls.Add(numeric);
	}

	private static NumericUpDown CreateNumber()
	{
		return new NumericUpDown
		{
			Minimum = 0m,
			Maximum = 4000m,
			DecimalPlaces = 0,
			Increment = 1m
		};
	}
}
