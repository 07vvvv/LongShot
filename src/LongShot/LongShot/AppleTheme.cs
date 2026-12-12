using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LongShot;

internal static class AppleTheme
{
	public static bool HighContrast => SystemInformation.HighContrast;

	public static Color Canvas => HighContrast ? SystemColors.Window : Color.FromArgb(245, 245, 247);

	public static Color Card => HighContrast ? SystemColors.Window : Color.White;

	public static Color Ink => HighContrast ? SystemColors.WindowText : Color.FromArgb(29, 29, 31);

	public static Color Secondary => HighContrast ? SystemColors.GrayText : Color.FromArgb(110, 110, 115);

	public static Color Line => HighContrast ? SystemColors.ControlDark : Color.FromArgb(229, 229, 234);

	public static Color Field => HighContrast ? SystemColors.Control : Color.FromArgb(242, 242, 247);

	public static Color Accent => HighContrast ? SystemColors.Highlight : Color.FromArgb(0, 122, 255);

	public static Color AccentHover => HighContrast ? SystemColors.Highlight : Color.FromArgb(0, 110, 235);

	public static Color AccentPressed => HighContrast ? SystemColors.Highlight : Color.FromArgb(0, 98, 214);

	public static Color SwitchOn => HighContrast ? SystemColors.Highlight : Color.FromArgb(52, 199, 89);

	public static Color SwitchOff => HighContrast ? SystemColors.ControlDark : Color.FromArgb(209, 209, 214);

	public static Font BodyFont { get; } = CreateFont(9.5f, FontStyle.Regular);

	public static Font EmphFont { get; } = CreateFont(9.5f, FontStyle.Bold);

	public static Font SmallFont { get; } = CreateFont(8.25f, FontStyle.Regular);

	public static Font MonoFont { get; } = CreateFont(10.5f, FontStyle.Regular, "Consolas");

	private static Font CreateFont(float size, FontStyle style, string family = "Segoe UI")
	{
		try
		{
			return new Font(family, size, style, GraphicsUnit.Point);
		}
		catch
		{
			return new Font(FontFamily.GenericSansSerif, size, style, GraphicsUnit.Point);
		}
	}

	public static GraphicsPath RoundedRect(RectangleF bounds, float radius)
	{
		float diameter = Math.Max(1f, radius * 2f);
		GraphicsPath path = new GraphicsPath();
		path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180f, 90f);
		path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270f, 90f);
		path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0f, 90f);
		path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90f, 90f);
		path.CloseFigure();
		return path;
	}

	public static void FillRounded(Graphics graphics, RectangleF bounds, float radius, Color color)
	{
		if (color.A == 0)
		{
			return;
		}
		using GraphicsPath path = RoundedRect(bounds, radius);
		using SolidBrush brush = new SolidBrush(color);
		graphics.FillPath(brush, path);
	}
}

internal class PillButton : Button
{
	private bool _hover;

	private bool _pressed;

	private bool _keyboardFocus;

	private bool _firstShowRepaintDone;

	private Timer? _firstShowTimer;

	protected override bool ShowFocusCues => false;

	internal bool SystemFocusCueEnabledForTest => ShowFocusCues;

	internal void ClearKeyboardFocusCue()
	{
		_keyboardFocus = false;
		Invalidate();
	}

	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	public Color FillColor { get; set; } = Color.Transparent;

	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	public Color HoverColor { get; set; } = Color.Transparent;

	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	public Color PressedColor { get; set; } = Color.Transparent;

	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	public Color TextColor { get; set; } = AppleTheme.Ink;

	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	public Color BorderColor { get; set; } = Color.Transparent;

	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	public Color SurfaceColor { get; set; } = Color.Transparent;

	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	public int CornerRadius { get; set; } = 14;

	public PillButton()
	{
		SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw | ControlStyles.Opaque, true);
		FlatStyle = FlatStyle.Flat;
		FlatAppearance.BorderSize = 0;
		BackColor = Color.Transparent;
		UseVisualStyleBackColor = false;
		Font = AppleTheme.BodyFont;
		Cursor = Cursors.Hand;
		TabStop = true;
	}

	protected override void OnPaintBackground(PaintEventArgs e)
	{
		using SolidBrush surface = new SolidBrush(ResolveSurfaceColor());
		e.Graphics.FillRectangle(surface, ClientRectangle);
	}

	protected override void WndProc(ref Message m)
	{
		if (m.Msg == 0x0014)
		{
			m.Result = new IntPtr(1);
			return;
		}
		if (m.Msg == 0x0318 || m.Msg == 0x0317)
		{
			using Graphics graphics = Graphics.FromHdc(m.WParam);
			using PaintEventArgs args = new PaintEventArgs(graphics, ClientRectangle);
			OnPaint(args);
			m.Result = IntPtr.Zero;
			return;
		}
		base.WndProc(ref m);
	}

	protected override void OnHandleCreated(EventArgs e)
	{
		base.OnHandleCreated(e);
		ScheduleFirstShowRepaint();
	}

	protected override void OnVisibleChanged(EventArgs e)
	{
		base.OnVisibleChanged(e);
		if (Visible)
		{
			ScheduleFirstShowRepaint();
		}
	}

	private void ScheduleFirstShowRepaint()
	{
		if (_firstShowRepaintDone || _firstShowTimer != null || !IsHandleCreated || !Visible)
		{
			return;
		}
		_firstShowTimer = new Timer
		{
			Interval = 140
		};
		_firstShowTimer.Tick += (object? _, EventArgs _) =>
		{
			_firstShowTimer?.Stop();
			_firstShowTimer?.Dispose();
			_firstShowTimer = null;
			if (IsDisposed || Disposing)
			{
				return;
			}
			_firstShowRepaintDone = true;
			Invalidate();
			Update();
		};
		_firstShowTimer.Start();
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		Graphics graphics = e.Graphics;
		graphics.SmoothingMode = SmoothingMode.AntiAlias;
		RectangleF bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
		using (SolidBrush surface = new SolidBrush(ResolveSurfaceColor()))
		{
			graphics.FillRectangle(surface, ClientRectangle);
		}
		Color fill = _pressed ? PressedColor : (_hover ? HoverColor : FillColor);
		AppleTheme.FillRounded(graphics, bounds, CornerRadius, fill);
		if (BorderColor.A > 0)
		{
			using GraphicsPath path = AppleTheme.RoundedRect(bounds, CornerRadius);
			using Pen pen = new Pen(BorderColor, 1f);
			graphics.DrawPath(pen, path);
		}
		Color textColor = Enabled ? TextColor : AppleTheme.Secondary;
		TextRenderer.DrawText(graphics, Text, Font, Rectangle.Round(bounds), textColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
		if (_keyboardFocus && Focused)
		{
			RectangleF focus = RectangleF.Inflate(bounds, -3f, -3f);
			using GraphicsPath path = AppleTheme.RoundedRect(focus, Math.Max(2f, CornerRadius - 2f));
			using Pen pen = new Pen(AppleTheme.Accent, 1.4f) { DashStyle = DashStyle.Dot };
			graphics.DrawPath(pen, path);
		}
	}

	private Color ResolveSurfaceColor()
	{
		if (SurfaceColor.A == 255)
		{
			return SurfaceColor;
		}
		for (Control? parent = Parent; parent != null; parent = parent.Parent)
		{
			if (parent.BackColor.A == 255)
			{
				return parent.BackColor;
			}
		}
		return AppleTheme.Card;
	}

	protected override void OnMouseEnter(EventArgs e)
	{
		_hover = true;
		_keyboardFocus = false;
		Invalidate();
		base.OnMouseEnter(e);
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		if (_keyboardFocus)
		{
			_keyboardFocus = false;
		}
		base.OnMouseMove(e);
	}

	protected override void OnMouseLeave(EventArgs e)
	{
		_hover = false;
		_pressed = false;
		Invalidate();
		base.OnMouseLeave(e);
	}

	protected override void OnMouseDown(MouseEventArgs mevent)
	{
		_keyboardFocus = false;
		_pressed = true;
		Invalidate();
		base.OnMouseDown(mevent);
	}

	protected override void OnMouseUp(MouseEventArgs mevent)
	{
		_pressed = false;
		Invalidate();
		base.OnMouseUp(mevent);
	}

	protected override void OnEnabledChanged(EventArgs e)
	{
		Invalidate();
		base.OnEnabledChanged(e);
	}

	protected override void OnGotFocus(EventArgs e)
	{
		_keyboardFocus = false;
		Invalidate();
		base.OnGotFocus(e);
	}

	protected override void OnLostFocus(EventArgs e)
	{
		_keyboardFocus = false;
		Invalidate();
		base.OnLostFocus(e);
	}

	protected override void OnKeyDown(KeyEventArgs e)
	{
		_keyboardFocus = true;
		Invalidate();
		base.OnKeyDown(e);
	}

	protected override void OnPreviewKeyDown(PreviewKeyDownEventArgs e)
	{
		if (e.KeyCode is Keys.Tab or Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Space or Keys.Enter)
		{
			_keyboardFocus = true;
			Invalidate();
		}
		base.OnPreviewKeyDown(e);
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_firstShowTimer?.Stop();
			_firstShowTimer?.Dispose();
			_firstShowTimer = null;
		}
		base.Dispose(disposing);
	}
}

internal sealed class SwitchCheckBox : CheckBox
{
	private bool _hover;

	private bool _keyboardFocus;

	private bool _firstShowRepaintDone;

	private Timer? _firstShowTimer;

	protected override bool ShowFocusCues => false;

	public SwitchCheckBox()
	{
		SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
		AutoSize = false;
		Size = new Size(44, 26);
		Text = string.Empty;
		BackColor = Color.Transparent;
		Cursor = Cursors.Hand;
		TabStop = true;
	}

	protected override void OnHandleCreated(EventArgs e)
	{
		base.OnHandleCreated(e);
		ScheduleFirstShowRepaint();
	}

	protected override void OnVisibleChanged(EventArgs e)
	{
		base.OnVisibleChanged(e);
		if (Visible)
		{
			ScheduleFirstShowRepaint();
		}
	}

	private void ScheduleFirstShowRepaint()
	{
		if (_firstShowRepaintDone || _firstShowTimer != null || !IsHandleCreated || !Visible)
		{
			return;
		}
		_firstShowTimer = new Timer
		{
			Interval = 140
		};
		_firstShowTimer.Tick += (object? _, EventArgs _) =>
		{
			_firstShowTimer?.Stop();
			_firstShowTimer?.Dispose();
			_firstShowTimer = null;
			if (IsDisposed || Disposing)
			{
				return;
			}
			_firstShowRepaintDone = true;
			Invalidate();
			Update();
		};
		_firstShowTimer.Start();
	}

	protected override void OnPaint(PaintEventArgs pevent)
	{
		Graphics graphics = pevent.Graphics;
		graphics.SmoothingMode = SmoothingMode.AntiAlias;
		RectangleF track = new RectangleF(1f, 4f, Width - 2f, Height - 8f);
		float radius = track.Height / 2f;
		Color trackColor = Checked ? AppleTheme.SwitchOn : (_hover ? Color.FromArgb(196, 196, 201) : AppleTheme.SwitchOff);
		if (!Enabled)
		{
			trackColor = AppleTheme.Line;
		}
		float knob = track.Height - 4f;
		float knobX = Checked ? (track.Right - knob - 2f) : (track.Left + 2f);
		RectangleF knobBounds = new RectangleF(knobX, track.Top + 2f, knob, knob);
		using (SolidBrush surface = new SolidBrush(ResolveSurfaceColor(pevent.Graphics)))
		{
			graphics.FillRectangle(surface, ClientRectangle);
		}
		if (Focused && ShowFocusCues && !_keyboardFocus)
		{
			using SolidBrush clear = new SolidBrush(ResolveSurfaceColor(pevent.Graphics));
			RectangleF clearBounds = RectangleF.Inflate(track, 2f, 2f);
			graphics.FillRectangle(clear, clearBounds);
		}
		AppleTheme.FillRounded(graphics, track, radius, trackColor);
		using SolidBrush knobBrush = new SolidBrush(Enabled ? Color.White : SystemColors.Window);
		graphics.FillEllipse(knobBrush, knobBounds);
		if (_keyboardFocus && Focused)
		{
			using Pen pen = new Pen(AppleTheme.Accent, 1.2f) { DashStyle = DashStyle.Dot };
			graphics.DrawEllipse(pen, track.Left - 1f, track.Top - 1f, track.Width + 2f, track.Height + 2f);
		}
	}

	private Color ResolveSurfaceColor(Graphics graphics)
	{
		for (Control? parent = Parent; parent != null; parent = parent.Parent)
		{
			if (parent.BackColor.A == 255)
			{
				return parent.BackColor;
			}
		}
		if (graphics.ClipBounds.Width > 0f && graphics.ClipBounds.Height > 0f)
		{
			return AppleTheme.Card;
		}
		return AppleTheme.Card;
	}

	protected override void OnCheckedChanged(EventArgs e)
	{
		Invalidate();
		base.OnCheckedChanged(e);
	}

	protected override void OnMouseEnter(EventArgs eventargs)
	{
		_hover = true;
		_keyboardFocus = false;
		Invalidate();
		base.OnMouseEnter(eventargs);
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		if (_keyboardFocus)
		{
			_keyboardFocus = false;
		}
		base.OnMouseMove(e);
	}

	protected override void OnMouseLeave(EventArgs eventargs)
	{
		_hover = false;
		Invalidate();
		base.OnMouseLeave(eventargs);
	}

	protected override void OnGotFocus(EventArgs e)
	{
		_keyboardFocus = false;
		Invalidate();
		base.OnGotFocus(e);
	}

	protected override void OnLostFocus(EventArgs e)
	{
		_keyboardFocus = false;
		Invalidate();
		base.OnLostFocus(e);
	}

	protected override void OnKeyDown(KeyEventArgs e)
	{
		_keyboardFocus = true;
		Invalidate();
		base.OnKeyDown(e);
	}

	protected override void OnPreviewKeyDown(PreviewKeyDownEventArgs e)
	{
		if (e.KeyCode is Keys.Tab or Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Space or Keys.Enter)
		{
			_keyboardFocus = true;
			Invalidate();
		}
		base.OnPreviewKeyDown(e);
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_firstShowTimer?.Stop();
			_firstShowTimer?.Dispose();
			_firstShowTimer = null;
		}
		base.Dispose(disposing);
	}
}

internal class RoundedPanel : Panel
{
	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	public Color FillColor { get; set; } = AppleTheme.Card;

	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	public Color BorderColor { get; set; } = Color.Transparent;

	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	public int CornerRadius { get; set; } = 14;

	public RoundedPanel()
	{
		SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
		BackColor = Color.Transparent;
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		base.OnPaint(e);
		Graphics graphics = e.Graphics;
		graphics.SmoothingMode = SmoothingMode.AntiAlias;
		RectangleF bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
		AppleTheme.FillRounded(graphics, bounds, CornerRadius, FillColor);
		if (BorderColor.A > 0)
		{
			using GraphicsPath path = AppleTheme.RoundedRect(bounds, CornerRadius);
			using Pen pen = new Pen(BorderColor, 1f);
			graphics.DrawPath(pen, path);
		}
	}
}

internal sealed class SegmentedControl : Control
{
	private readonly string[] _items;

	private int _selectedIndex;

	private int _hoverIndex = -1;

	private bool _keyboardFocus;

	private bool _firstShowRepaintDone;

	private Timer? _firstShowTimer;

	protected override bool ShowFocusCues => false;

	internal void ClearKeyboardFocusCue()
	{
		_keyboardFocus = false;
		Invalidate();
	}

	public event EventHandler? SelectedIndexChanged;

	public int ItemCount => _items.Length;

	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	public int SelectedIndex
	{
		get => _selectedIndex;
		set
		{
			int index = Math.Max(0, Math.Min(_items.Length - 1, value));
			if (_selectedIndex != index)
			{
				_selectedIndex = index;
				Invalidate();
				SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
			}
		}
	}

	public SegmentedControl(params string[] items)
	{
		_items = items.Length == 0 ? new string[1] { string.Empty } : items;
		SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
		BackColor = Color.Transparent;
		Size = new Size(196, 34);
		Font = AppleTheme.EmphFont;
		Cursor = Cursors.Hand;
		TabStop = true;
		AccessibleRole = AccessibleRole.PageTabList;
	}

	protected override void OnHandleCreated(EventArgs e)
	{
		base.OnHandleCreated(e);
		ScheduleFirstShowRepaint();
	}

	protected override void OnVisibleChanged(EventArgs e)
	{
		base.OnVisibleChanged(e);
		if (Visible)
		{
			ScheduleFirstShowRepaint();
		}
	}

	private void ScheduleFirstShowRepaint()
	{
		if (_firstShowRepaintDone || _firstShowTimer != null || !IsHandleCreated || !Visible)
		{
			return;
		}
		_firstShowTimer = new Timer
		{
			Interval = 140
		};
		_firstShowTimer.Tick += (object? _, EventArgs _) =>
		{
			_firstShowTimer?.Stop();
			_firstShowTimer?.Dispose();
			_firstShowTimer = null;
			if (IsDisposed || Disposing)
			{
				return;
			}
			_firstShowRepaintDone = true;
			Invalidate();
			Update();
		};
		_firstShowTimer.Start();
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		Graphics graphics = e.Graphics;
		graphics.SmoothingMode = SmoothingMode.AntiAlias;
		RectangleF bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
		AppleTheme.FillRounded(graphics, bounds, Height / 2f, AppleTheme.HighContrast ? SystemColors.Control : Color.FromArgb(233, 233, 237));
		for (int index = 0; index < _items.Length; index++)
		{
			RectangleF segment = SegmentBounds(index);
			bool selected = index == _selectedIndex;
			if (selected)
			{
				float radius = segment.Height / 2f;
				AppleTheme.FillRounded(graphics, new RectangleF(segment.X + 0.5f, segment.Y + 1.5f, segment.Width - 1f, segment.Height), radius, Color.FromArgb(18, 0, 0, 0));
				AppleTheme.FillRounded(graphics, segment, radius, AppleTheme.HighContrast ? SystemColors.Highlight : Color.White);
			}
			else if (index == _hoverIndex)
			{
				AppleTheme.FillRounded(graphics, segment, (segment.Height - 6f) / 2f, Color.FromArgb(28, 0, 0, 0));
			}
			Color textColor = selected
				? (AppleTheme.HighContrast ? SystemColors.HighlightText : AppleTheme.Ink)
				: (AppleTheme.HighContrast ? SystemColors.ControlText : AppleTheme.Secondary);
			Rectangle textBounds = Rectangle.Round(segment);
			TextRenderer.DrawText(graphics, _items[index], Font, textBounds, textColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
		}
		if (_keyboardFocus && Focused)
		{
			using GraphicsPath path = AppleTheme.RoundedRect(bounds, Height / 2f);
			using Pen pen = new Pen(AppleTheme.Accent, 1.4f) { DashStyle = DashStyle.Dot };
			graphics.DrawPath(pen, path);
		}
	}

	private RectangleF SegmentBounds(int index)
	{
		float inset = 3f;
		float width = (Width - inset * 2f) / _items.Length;
		return new RectangleF(inset + width * index, inset, width, Height - inset * 2f);
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		int hover = HitTest(e.Location);
		if (hover != _hoverIndex)
		{
			_hoverIndex = hover;
			Invalidate();
		}
		if (_keyboardFocus)
		{
			_keyboardFocus = false;
			Invalidate();
		}
		base.OnMouseMove(e);
	}

	protected override void OnMouseEnter(EventArgs e)
	{
		if (_keyboardFocus)
		{
			_keyboardFocus = false;
			Invalidate();
		}
		base.OnMouseEnter(e);
	}

	protected override void OnMouseLeave(EventArgs e)
	{
		_hoverIndex = -1;
		Invalidate();
		base.OnMouseLeave(e);
	}

	protected override void OnMouseDown(MouseEventArgs e)
	{
                _keyboardFocus = false;
		int hit = HitTest(e.Location);
		if (hit >= 0)
		{
			SelectedIndex = hit;
			Focus();
		}
		base.OnMouseDown(e);
	}

	protected override void OnKeyDown(KeyEventArgs e)
	{
                _keyboardFocus = true;
                Invalidate();
		if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Up)
		{
			SelectedIndex = _selectedIndex - 1;
			e.Handled = true;
		}
		else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Down)
		{
			SelectedIndex = _selectedIndex + 1;
			e.Handled = true;
		}
		else if (e.KeyCode == Keys.Home)
		{
			SelectedIndex = 0;
			e.Handled = true;
		}
		else if (e.KeyCode == Keys.End)
		{
			SelectedIndex = _items.Length - 1;
			e.Handled = true;
		}
		base.OnKeyDown(e);
	}

        protected override void OnPreviewKeyDown(PreviewKeyDownEventArgs e)
        {
                if (e.KeyCode is Keys.Tab or Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Space or Keys.Enter)
                {
                        _keyboardFocus = true;
                        Invalidate();
                }
                base.OnPreviewKeyDown(e);
        }

	protected override void OnGotFocus(EventArgs e)
	{
                _keyboardFocus = false;
		Invalidate();
		base.OnGotFocus(e);
	}

	protected override void OnLostFocus(EventArgs e)
	{
                _keyboardFocus = false;
		Invalidate();
		base.OnLostFocus(e);
	}

	private int HitTest(Point point)
	{
		for (int index = 0; index < _items.Length; index++)
		{
			if (SegmentBounds(index).Contains(point))
			{
				return index;
			}
		}
		return -1;
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_firstShowTimer?.Stop();
			_firstShowTimer?.Dispose();
			_firstShowTimer = null;
		}
		base.Dispose(disposing);
	}
}

internal sealed class CardTable : TableLayoutPanel
{
	public CardTable()
	{
		SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
		BackColor = Color.Transparent;
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		base.OnPaint(e);
		int height = 0;
		int[] rowHeights = GetRowHeights();
		using Pen pen = new Pen(AppleTheme.Line, 1f);
		for (int index = 0; index < rowHeights.Length - 1; index++)
		{
			height += rowHeights[index];
			e.Graphics.DrawLine(pen, 0, height - 1, Width, height - 1);
		}
	}
}
