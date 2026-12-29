using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LongShot;

public sealed class CaptureHud : Form
{
	public const int HudWidth = 430;

	public const int HudHeight = 72;

	public const string ReadyTitle = "滚动页面 · 点击完成";

	internal readonly record struct HudLayout(
		Size Size,
		Rectangle Title,
		Rectangle Status,
		Rectangle Cancel,
		Rectangle Done);

	private readonly Label _title = new Label();

	private readonly Label _status = new Label();

	private const long NearLimitRows = 500;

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
		AutoScaleMode = AutoScaleMode.None;
		DoubleBuffered = true;
		_title.Text = ReadyTitle;
		_title.Font = AppleTheme.BodyFont;
		_title.ForeColor = AppleTheme.Ink;
		_title.AutoSize = false;
		_title.AutoEllipsis = true;
		_title.AccessibleName = "抓取状态";
		_toolTip.SetToolTip(_title, ReadyTitle);
		_status.Text = "1 段";
		_status.Font = AppleTheme.SmallFont;
		_status.ForeColor = AppleTheme.Secondary;
		_status.AutoSize = false;
		_status.AutoEllipsis = true;
		_status.AccessibleName = "抓取进度";
		_done = CreateButton("完成", Rectangle.Empty, onDone, primary: true);
		_done.AccessibleName = "完成截图";
		_cancel = CreateButton("取消", Rectangle.Empty, onCancel ?? onDone, primary: false);
		_cancel.AccessibleName = "取消截图";
		Controls.Add(_title);
		Controls.Add(_status);
		Controls.Add(_done);
		Controls.Add(_cancel);
		ApplyPreferredLayout();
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
		ApplyPreferredLayout();
		ApplyRoundedRegion();
		if (_excludeFromCapture)
		{
			CaptureExcluded = CaptureNative.TryExcludeFromCapture(Handle);
		}
	}

	protected override void OnShown(EventArgs e)
	{
		base.OnShown(e);
		ApplyPreferredLayout();
		CaptureNative.ForceTopmost(Handle);
	}

	protected override void OnDpiChanged(DpiChangedEventArgs e)
	{
		base.OnDpiChanged(e);
		ApplyPreferredLayout();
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

	private static Button CreateButton(string text, Rectangle bounds, Action action, bool primary)
	{
		PillButton button = new PillButton
		{
			Text = text,
			Bounds = bounds,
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

	internal Size PreferredHudSize => CalculateLayout(DeviceDpi).Size;

	internal Rectangle DoneBoundsForTest => _done.Bounds;

	internal Rectangle CancelBoundsForTest => _cancel.Bounds;

	internal void ClickDoneForTest()
	{
		_done.PerformClick();
	}

	internal static HudLayout CalculateLayout(int dpi)
	{
		float scale = Math.Clamp(dpi, 96, 384) / 96f;
		int Scale(int value) => Math.Max(1, (int)Math.Round(value * scale));
		int width = Scale(HudWidth);
		int height = Scale(HudHeight);
		int margin = Scale(16);
		int top = Scale(20);
		int buttonHeight = Scale(32);
		int doneWidth = Scale(72);
		int cancelWidth = Scale(64);
		int buttonGap = Scale(10);
		int doneLeft = width - margin - doneWidth;
		int cancelLeft = doneLeft - buttonGap - cancelWidth;
		int labelWidth = Math.Max(Scale(96), cancelLeft - margin - Scale(12));
		return new HudLayout(
			new Size(width, height),
			new Rectangle(margin, Scale(12), labelWidth, Scale(21)),
			new Rectangle(margin, Scale(38), labelWidth, Scale(18)),
			new Rectangle(cancelLeft, top, cancelWidth, buttonHeight),
			new Rectangle(doneLeft, top, doneWidth, buttonHeight));
	}

	private void ApplyPreferredLayout()
	{
		HudLayout layout = CalculateLayout(DeviceDpi);
		if (ClientSize != layout.Size)
		{
			ClientSize = layout.Size;
		}
		_title.Bounds = layout.Title;
		_status.Bounds = layout.Status;
		_cancel.Bounds = layout.Cancel;
		_done.Bounds = layout.Done;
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

	public void SetIncomplete(string message, int rows)
	{
		bool canSave = rows > 0;
		SetTitle(canSave ? "拼接中断，可保存已抓内容" : "未能抓取画面");
		_status.Text = canSave ? $"已确认 {rows:N0} 行" : message;
		_status.AccessibleDescription = message;
		_toolTip.SetToolTip(_status, message);
		_done.Text = canSave ? "保存" : "关闭";
		_done.AccessibleName = canSave ? "保存已确认的部分截图" : "关闭截图";
		_done.Enabled = true;
		_cancel.Enabled = canSave;
		_cancel.Visible = canSave;
	}

	public void UpdateStatus(int segments, int rows, int skipped, bool limitReached, long remainingRows = long.MaxValue)
	{
		if (limitReached)
		{
			_status.Text = $"已达 {rows} 行上限";
			return;
		}
		string value = ((skipped > 0) ? $" · 跳过 {skipped} 帧" : string.Empty);
		if (remainingRows >= 0 && remainingRows <= NearLimitRows)
		{
			_status.Text = $"接近上限：剩余约 {remainingRows} 行{value}";
			return;
		}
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
