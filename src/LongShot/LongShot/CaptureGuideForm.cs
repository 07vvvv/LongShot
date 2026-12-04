using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LongShot;

internal sealed class CaptureGuideForm : Form
{
	private const int WsExLayered = 0x00080000;

	private const int WsExTransparent = 0x00000020;

	private const int WsExNoActivate = 0x08000000;

	private const int WsExToolWindow = 0x00000080;

	private const int UlwAlpha = 0x00000002;

	private readonly int _padding;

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
	private static extern IntPtr GetDC(nint hWnd);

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

	public CaptureGuideForm(Rectangle selectionOnScreen)
	{
		_padding = Math.Max(14, (int)Math.Round(18.0 * Math.Max(96, DeviceDpi) / 96.0));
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
		Bounds = Rectangle.Inflate(selectionOnScreen, _padding, _padding);
	}

	protected override void OnShown(EventArgs e)
	{
		base.OnShown(e);
		CaptureNative.ForceTopmost(Handle);
		CaptureNative.MakeClickThrough(Handle);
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
		return _surface != null && _surface.Width == Width && _surface.Height == Height;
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
		float scale = Math.Max(1f, Math.Max(96, DeviceDpi) / 96f);
		float inset = 4.5f * scale;
		float radius = 9f * scale;
		RectangleF frame = new RectangleF(inset, inset, Width - inset * 2f, Height - inset * 2f);
		if (frame.Width <= 2f || frame.Height <= 2f)
		{
			return;
		}
		using GraphicsPath path = AppleTheme.RoundedRect(frame, radius);
		using (Pen shadow = new Pen(Color.FromArgb(95, 0, 0, 0), 5f * scale))
		{
			graphics.DrawPath(shadow, path);
		}
		using (Pen outline = new Pen(Color.FromArgb(238, 255, 255, 255), 3f * scale))
		{
			graphics.DrawPath(outline, path);
		}
		using (Pen accent = new Pen(Color.FromArgb(245, AppleTheme.Accent), 1.5f * scale))
		{
			graphics.DrawPath(accent, path);
		}
		float corner = 17f * scale;
		DrawCorner(graphics, frame.Left, frame.Top, 1f, 1f, corner, scale);
		DrawCorner(graphics, frame.Right, frame.Top, -1f, 1f, corner, scale);
		DrawCorner(graphics, frame.Left, frame.Bottom, 1f, -1f, corner, scale);
		DrawCorner(graphics, frame.Right, frame.Bottom, -1f, -1f, corner, scale);
		DrawSideMark(graphics, new PointF(frame.Left, frame.Top + frame.Height / 2f), -1f, 0f, scale);
		DrawSideMark(graphics, new PointF(frame.Right, frame.Top + frame.Height / 2f), 1f, 0f, scale);
		DrawSideMark(graphics, new PointF(frame.Left + frame.Width / 2f, frame.Top), 0f, -1f, scale);
		DrawSideMark(graphics, new PointF(frame.Left + frame.Width / 2f, frame.Bottom), 0f, 1f, scale);
	}

	private static void DrawCorner(Graphics graphics, float x, float y, float dx, float dy, float length, float scale)
	{
		PointF vertical = new PointF(x, y + dy * length);
		PointF corner = new PointF(x, y);
		PointF horizontal = new PointF(x + dx * length, y);
		using (Pen halo = new Pen(Color.FromArgb(220, 255, 255, 255), 5.5f * scale))
		{
			graphics.DrawLine(halo, vertical, corner);
			graphics.DrawLine(halo, corner, horizontal);
		}
		using Pen accent = new Pen(Color.FromArgb(250, AppleTheme.Accent), 2.2f * scale);
		graphics.DrawLine(accent, vertical, corner);
		graphics.DrawLine(accent, corner, horizontal);
	}

	private static void DrawSideMark(Graphics graphics, PointF point, float dx, float dy, float scale)
	{
		float length = 9f * scale;
		PointF end = new PointF(point.X + dx * length, point.Y + dy * length);
		using (Pen halo = new Pen(Color.FromArgb(215, 255, 255, 255), 5f * scale))
		{
			graphics.DrawLine(halo, point, end);
		}
		using (Pen accent = new Pen(Color.FromArgb(245, AppleTheme.Accent), 2f * scale))
		{
			graphics.DrawLine(accent, point, end);
			float dot = 2.1f * scale;
			using SolidBrush brush = new SolidBrush(Color.FromArgb(250, AppleTheme.Accent));
			graphics.FillEllipse(brush, end.X - dot, end.Y - dot, dot * 2f, dot * 2f);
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
