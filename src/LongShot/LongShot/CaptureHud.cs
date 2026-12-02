using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LongShot;

public sealed class CaptureHud : Form
{
	public const int HudWidth = 430;

	public const int HudHeight = 72;

	public const string ReadyTitle = "滚动页面 · 单击结束";

	private readonly Label _title = new Label();

	private readonly Label _status = new Label();

	private readonly ToolTip _toolTip = new ToolTip();

	private readonly Button _done;

	private readonly Button _cancel;

	private readonly bool _excludeFromCapture;

	private bool _allowClose;

	protected override bool ShowWithoutActivation => true;

	public bool CaptureExcluded { get; private set; }

	public CaptureHud(Action onDone, Action? onCancel = null, bool excludeFromCapture = true)
	{
		_excludeFromCapture = excludeFromCapture;
		FormBorderStyle = FormBorderStyle.None;
		StartPosition = FormStartPosition.Manual;
		ShowInTaskbar = false;
		TopMost = true;
		BackColor = AppleTheme.Card;
		KeyPreview = true;
		AutoScaleMode = AutoScaleMode.Dpi;
		DoubleBuffered = true;
		_title.Text = ReadyTitle;
		_title.Font = AppleTheme.BodyFont;
		_title.ForeColor = AppleTheme.Ink;
		_title.AutoSize = false;
		_title.AutoEllipsis = true;
		_title.Size = new Size(228, 21);
		_title.Location = new Point(16, 12);
		_title.AccessibleName = "抓取状态";
		_toolTip.SetToolTip(_title, ReadyTitle);
		_status.Text = "1 段";
		_status.Font = AppleTheme.SmallFont;
		_status.ForeColor = AppleTheme.Secondary;
		_status.AutoSize = false;
		_status.AutoEllipsis = true;
		_status.Size = new Size(228, 18);
		_status.Location = new Point(16, 38);
		_status.AccessibleName = "抓取进度";
		_done = CreateButton("完成", new Point(264, 20), new Size(72, 32), onDone, primary: true);
		_done.AccessibleName = "完成截图";
		_cancel = CreateButton("取消", new Point(350, 20), new Size(64, 32), onCancel ?? onDone, primary: false);
		_cancel.AccessibleName = "取消截图";
		Controls.Add(_title);
		Controls.Add(_status);
		Controls.Add(_done);
		Controls.Add(_cancel);
		KeyDown += (object? _, KeyEventArgs e) =>
		{
			if (e.KeyCode == Keys.Enter)
			{
				onDone();
				e.Handled = true;
			}
			else if (e.KeyCode == Keys.Escape)
			{
				(onCancel ?? onDone)();
				e.Handled = true;
			}
		};
	}

	protected override void OnHandleCreated(EventArgs e)
	{
		base.OnHandleCreated(e);
		ApplyRoundedRegion();
		if (_excludeFromCapture)
		{
			CaptureExcluded = CaptureNative.TryExcludeFromCapture(Handle);
		}
	}

	protected override void OnShown(EventArgs e)
	{
		base.OnShown(e);
		CaptureNative.ForceTopmost(Handle);
	}

	internal void CloseFromOwner()
	{
		if (IsDisposed || Disposing)
		{
			return;
		}
		_allowClose = true;
		Close();
	}

	internal static bool ShouldBlockUserClose(CloseReason reason, bool allowClose)
	{
		return reason == CloseReason.UserClosing && !allowClose;
	}

	protected override void OnFormClosing(FormClosingEventArgs e)
	{
		if (ShouldBlockUserClose(e.CloseReason, _allowClose))
		{
			e.Cancel = true;
			return;
		}
		base.OnFormClosing(e);
	}

	private static Button CreateButton(string text, Point location, Size size, Action action, bool primary)
	{
		PillButton button = new PillButton
		{
			Text = text,
			Location = location,
			Size = size,
			Font = AppleTheme.EmphFont,
			CornerRadius = 9,
			FillColor = primary ? AppleTheme.Accent : AppleTheme.Card,
			HoverColor = primary ? AppleTheme.AccentHover : AppleTheme.Field,
			PressedColor = primary ? AppleTheme.AccentPressed : AppleTheme.Line,
			TextColor = primary ? Color.White : AppleTheme.Ink,
			BorderColor = primary ? Color.Transparent : AppleTheme.Line
		};
		button.Click += (object? _, EventArgs _) => action();
		return button;
	}

	private void ApplyRoundedRegion()
	{
		using GraphicsPath path = AppleTheme.RoundedRect(new RectangleF(0f, 0f, Width, Height), 15f);
		Region? previous = Region;
		Region = new Region(path);
		previous?.Dispose();
	}

	protected override void OnResize(EventArgs e)
	{
		base.OnResize(e);
		if (IsHandleCreated)
		{
			ApplyRoundedRegion();
		}
	}

	public void SetTitle(string text)
	{
		_title.Text = text;
		_toolTip.SetToolTip(_title, text);
	}

	public void SetBusy(string title)
	{
		SetTitle(title);
		_status.Text = "请稍候…";
		_done.Enabled = false;
		_cancel.Enabled = false;
		Cursor = Cursors.WaitCursor;
	}

	public void SetIncomplete(string message)
	{
		SetTitle("内容不完整，未保存长图");
		_status.Text = message;
		_status.AccessibleDescription = message;
		_toolTip.SetToolTip(_status, message);
		_done.Text = "关闭";
		_done.Enabled = true;
		_cancel.Enabled = false;
		_cancel.Visible = false;
	}

	public void UpdateStatus(int segments, int rows, int skipped, bool limitReached)
	{
		if (limitReached)
		{
			_status.Text = $"已达 {rows} 行上限";
			return;
		}
		string value = ((skipped > 0) ? $" · 跳过 {skipped} 帧" : string.Empty);
		_status.Text = $"{segments} 段 · {rows} 行{value}";
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		base.OnPaint(e);
		e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
		RectangleF bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
		AppleTheme.FillRounded(e.Graphics, bounds, 15f, AppleTheme.Card);
		using GraphicsPath path = AppleTheme.RoundedRect(bounds, 15f);
		using Pen pen = new Pen(SystemInformation.HighContrast ? SystemColors.WindowFrame : AppleTheme.Line, 1f);
		e.Graphics.DrawPath(pen, path);
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_toolTip.Dispose();
		}
		base.Dispose(disposing);
	}
}
