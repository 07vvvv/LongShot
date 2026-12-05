using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LongShot;

internal enum CaptureGuidePart
{
	Top,
	Bottom,
	Left,
	Right
}

internal sealed class CaptureGuideForm : Form
{
	private const int WsExLayered = 0x00080000;

	private const int WsExTransparent = 0x00000020;

	private const int WsExNoActivate = 0x08000000;

	private const int WsExToolWindow = 0x00000080;

	private const int UlwAlpha = 0x00000002;

	private readonly CaptureGuidePart _part;

	private readonly int _padding;

	private readonly int _gap;

	private readonly int _corner;

	private readonly int _mark;

	private readonly float _scale;

	private Bitmap? _surface;

	[StructLayout(LayoutKind.Sequential)]
	private struct NativePoint
	{
		public int X;

		public int Y;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct NativeSize
	{
		public int Width;

		public int Height;
	}

	[StructLayout(LayoutKind.Sequential, Pack = 1)]
	private struct BlendFunction
	{
		public byte BlendOp;

		public byte BlendFlags;

		public byte SourceConstantAlpha;

		public byte AlphaFormat;
	}

	[DllImport("user32.dll", SetLastError = true)]
	private static extern nint GetDC(nint hWnd);

	[DllImport("user32.dll")]
	private static extern int ReleaseDC(nint hWnd, nint hDC);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool UpdateLayeredWindow(
		nint hWnd,
		nint hdcDst,
		ref NativePoint pptDst,
		ref NativeSize psize,
		nint hdcSrc,
		ref NativePoint pptSrc,
		int crKey,
		ref BlendFunction pblend,
		int dwFlags);

	[DllImport("gdi32.dll")]
	private static extern nint CreateCompatibleDC(nint hdc);

	[DllImport("gdi32.dll")]
	private static extern nint SelectObject(nint hdc, nint hgdiobj);

	[DllImport("gdi32.dll")]
	private static extern bool DeleteObject(nint hObject);

	[DllImport("gdi32.dll")]
	private static extern bool DeleteDC(nint hdc);

	protected override bool ShowWithoutActivation => true;

	protected override CreateParams CreateParams
	{
		get
		{
			CreateParams parameters = base.CreateParams;
			parameters.ExStyle |= WsExLayered | WsExTransparent | WsExNoActivate | WsExToolWindow;
			return parameters;
		}
	}

	internal CaptureGuideForm(
		Rectangle bounds,
		CaptureGuidePart part,
		int padding,
		int gap,
		int corner,
		int mark,
		float scale)
	{
		_part = part;
		_padding = Math.Max(1, padding);
		_gap = Math.Max(1, gap);
		_corner = Math.Max(1, corner);
		_mark = Math.Max(1, mark);
		_scale = Math.Max(1f, scale);
		FormBorderStyle = FormBorderStyle.None;
		StartPosition = FormStartPosition.Manual;
		ShowInTaskbar = false;
		TopMost = true;
		AutoScaleMode = AutoScaleMode.None;
		SetStyle(
			ControlStyles.Opaque
			| ControlStyles.UserPaint
			| ControlStyles.AllPaintingInWmPaint
			| ControlStyles.SupportsTransparentBackColor,
			true);
		BackColor = Color.Transparent;
		Bounds = bounds;
	}

	protected override void OnShown(EventArgs e)
	{
		base.OnShown(e);
		CaptureNative.ForceTopmost(Handle);
		CaptureNative.MakeClickThrough(Handle);
		CaptureNative.TryExcludeFromCapture(Handle);
		RenderLayered();
	}

	protected override void OnResize(EventArgs e)
	{
		base.OnResize(e);
		RenderLayered();
	}

	protected override void OnDpiChanged(DpiChangedEventArgs e)
	{
		base.OnDpiChanged(e);
		RenderLayered();
	}

	protected override void OnPaintBackground(PaintEventArgs e)
	{
	}

	protected override void OnPaint(PaintEventArgs e)
	{
	}

	internal void CloseFromOwner()
	{
		if (IsDisposed || Disposing)
		{
			return;
		}
		Close();
	}

	internal bool RenderForTest()
	{
		if (!IsHandleCreated)
		{
			CreateHandle();
		}
		RenderLayered();
		if (_surface == null || _surface.Width != Width || _surface.Height != Height)
		{
			return false;
		}
		Point sample = GuideSamplePoint();
		if (sample.X < 0 || sample.Y < 0 || sample.X >= Width || sample.Y >= Height)
		{
			return false;
		}
		return _surface.GetPixel(0, 0).A == 0
			&& _surface.GetPixel(sample.X, sample.Y).A > 0;
	}

	private Point GuideSamplePoint()
	{
		return _part switch
		{
			CaptureGuidePart.Top => new Point(Width / 2, _padding - _gap),
			CaptureGuidePart.Bottom => new Point(Width / 2, _corner + _gap),
			CaptureGuidePart.Left => new Point(_padding - _gap, Height / 2),
			_ => new Point(Width - (_padding - _gap), Height / 2)
		};
	}

	private void RenderLayered()
	{
		if (!IsHandleCreated || Width <= 1 || Height <= 1)
		{
			return;
		}
		_surface?.Dispose();
		_surface = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
		using (Graphics graphics = Graphics.FromImage(_surface))
		{
			DrawGuide(graphics);
		}
		nint screenDc = GetDC(IntPtr.Zero);
		nint memoryDc = CreateCompatibleDC(screenDc);
		nint bitmap = _surface.GetHbitmap(Color.FromArgb(0));
		nint previous = SelectObject(memoryDc, bitmap);
		try
		{
			NativePoint destination = new NativePoint { X = Left, Y = Top };
			NativeSize size = new NativeSize { Width = Width, Height = Height };
			NativePoint source = default;
			BlendFunction blend = new BlendFunction
			{
				BlendOp = 0,
				BlendFlags = 0,
				SourceConstantAlpha = 255,
				AlphaFormat = 1
			};
			UpdateLayeredWindow(
				Handle,
				screenDc,
				ref destination,
				ref size,
				memoryDc,
				ref source,
				0,
				ref blend,
				UlwAlpha);
		}
		finally
		{
			SelectObject(memoryDc, previous);
			DeleteObject(bitmap);
			DeleteDC(memoryDc);
			ReleaseDC(IntPtr.Zero, screenDc);
		}
	}

	private void DrawGuide(Graphics graphics)
	{
		graphics.SmoothingMode = SmoothingMode.AntiAlias;
		graphics.CompositingQuality = CompositingQuality.HighQuality;
		switch (_part)
		{
			case CaptureGuidePart.Top:
				DrawTop(graphics);
				break;
			case CaptureGuidePart.Bottom:
				DrawBottom(graphics);
				break;
			case CaptureGuidePart.Left:
				DrawLeft(graphics);
				break;
			case CaptureGuidePart.Right:
				DrawRight(graphics);
				break;
		}
	}

	private void DrawTop(Graphics graphics)
	{
		float lineY = _padding - _gap;
		float left = _padding - _gap;
		float right = Width - (_padding - _gap);
		DrawHorizontal(graphics, lineY, left, right);
		DrawVertical(graphics, left, lineY, lineY + _corner);
		DrawVertical(graphics, right, lineY, lineY + _corner);
		DrawMidVertical(graphics, Width / 2f, lineY, lineY + _mark);
	}

	private void DrawBottom(Graphics graphics)
	{
		float lineY = _corner + _gap;
		float left = _padding - _gap;
		float right = Width - (_padding - _gap);
		DrawHorizontal(graphics, lineY, left, right);
		DrawVertical(graphics, left, lineY, lineY - _corner);
		DrawVertical(graphics, right, lineY, lineY - _corner);
		DrawMidVertical(graphics, Width / 2f, lineY, lineY - _mark);
	}

	private void DrawLeft(Graphics graphics)
	{
		float lineX = _padding - _gap;
		DrawVertical(graphics, lineX, 0f, Height);
		DrawMidHorizontal(graphics, Height / 2f, lineX, lineX + _mark);
	}

	private void DrawRight(Graphics graphics)
	{
		float lineX = Width - (_padding - _gap);
		DrawVertical(graphics, lineX, 0f, Height);
		DrawMidHorizontal(graphics, Height / 2f, lineX, lineX - _mark);
	}

	private void DrawHorizontal(Graphics graphics, float y, float x1, float x2)
	{
		using (Pen shadow = new Pen(Color.FromArgb(95, 0, 0, 0), 5f * _scale))
		{
			graphics.DrawLine(shadow, x1, y, x2, y);
		}
		using (Pen outline = new Pen(Color.FromArgb(238, 255, 255, 255), 3f * _scale))
		{
			graphics.DrawLine(outline, x1, y, x2, y);
		}
		using (Pen accent = new Pen(Color.FromArgb(245, AppleTheme.Accent), 1.5f * _scale))
		{
			graphics.DrawLine(accent, x1, y, x2, y);
		}
	}

	private void DrawVertical(Graphics graphics, float x, float y1, float y2)
	{
		using (Pen shadow = new Pen(Color.FromArgb(95, 0, 0, 0), 5f * _scale))
		{
			graphics.DrawLine(shadow, x, y1, x, y2);
		}
		using (Pen outline = new Pen(Color.FromArgb(238, 255, 255, 255), 3f * _scale))
		{
			graphics.DrawLine(outline, x, y1, x, y2);
		}
		using (Pen accent = new Pen(Color.FromArgb(245, AppleTheme.Accent), 1.5f * _scale))
		{
			graphics.DrawLine(accent, x, y1, x, y2);
		}
	}

	private void DrawMidVertical(Graphics graphics, float x, float y1, float y2)
	{
		DrawMidMark(graphics, x, y1, x, y2);
	}

	private void DrawMidHorizontal(Graphics graphics, float y, float x1, float x2)
	{
		DrawMidMark(graphics, x1, y, x2, y);
	}

	private void DrawMidMark(Graphics graphics, float x1, float y1, float x2, float y2)
	{
		using (Pen outline = new Pen(Color.FromArgb(215, 255, 255, 255), 5f * _scale))
		{
			graphics.DrawLine(outline, x1, y1, x2, y2);
		}
		using (Pen accent = new Pen(Color.FromArgb(245, AppleTheme.Accent), 2f * _scale))
		{
			graphics.DrawLine(accent, x1, y1, x2, y2);
			float dot = 2.1f * _scale;
			using SolidBrush brush = new SolidBrush(Color.FromArgb(250, AppleTheme.Accent));
			graphics.FillEllipse(brush, x2 - dot, y2 - dot, dot * 2f, dot * 2f);
		}
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_surface?.Dispose();
			_surface = null;
		}
		base.Dispose(disposing);
	}
}
