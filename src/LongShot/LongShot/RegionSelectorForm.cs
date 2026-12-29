using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LongShot;

public sealed class RegionSelectorForm : Form
{
	private enum SettledFrameOutcome
	{
		Captured,
		Interrupted,
		QueueRefilled,
		Unstable,
		CaptureFailed
	}

	private readonly record struct FrameAlignment(bool Aligned, int Dh, int FixedTopRows, int FixedBottomRows);

#if DEBUG
	private static bool TraceAlignmentRejects => Environment.GetEnvironmentVariable("LONGSHOT_TRACE") == "1";
#else
	private static bool TraceAlignmentRejects => false;
#endif

	private const int ActiveCaptureIntervalMs = 90;

	private const int IdleCaptureIntervalMs = 280;

	private const int WheelBoostMilliseconds = 650;

	private const int WheelStepPaintDelayMilliseconds = 12;

	private const int WheelStepPollMilliseconds = 8;

	private const int WheelStepNoMotionWindowMilliseconds = 220;

	private const int WheelStepAlignmentWindowMilliseconds = 360;

	private const int WheelSettlePollMilliseconds = 12;

	private const int WheelSettleTimeoutMilliseconds = 3500;

	private const int WheelStableComparisonsRequired = 2;

	private const int WheelAmbiguousStableComparisons = 12;

	private const int WheelSettleQuietMilliseconds = 140;

	// 连续抓帧的行差异中位数低于该值才认为画面已经稳定，可以配准。
	// 慢速滚动（每帧几行）仍会立即处理；快速滚动中的大幅变化会等到绘制完成。
	private const double WheelCaptureStableMedianDifference = 6.0;

	private const int MaxGapRecoveryAttempts = 2;

	private const int MaxGapRecoveryTotal = 8;

	private const int WheelGapRecoveryDefaultRowsPerStep = 96;

	private const int MinHintShiftRows = 8;

	private const int WheelFinishSettleQuietMilliseconds = 220;

	private const int WheelDrainQuietMilliseconds = 40;

	private const int WheelPendingPollMilliseconds = 8;

	private const int WheelTailSettleMilliseconds = 70;

	private const int WheelFinishSettleMilliseconds = 140;

	private const int AlignmentRecoveryDelayMilliseconds = 140;

	private const int MaxMissesBeforeIncomplete = 5;

	private const int MaxWheelStepsWithoutMotionBeforeIncomplete = 3;

	private const int WheelBatchMaxSteps = 3;

	private const int WheelBatchSafetyDivisor = 3;

	private const int WheelSlowStepLogMilliseconds = 250;

	private const int NativeWheelQuietMilliseconds = 420;

	private const int NativeWheelFastIntervalMilliseconds = 16;

	// A single wheel notch can move most of a short viewport. Sample twice
	// per 60 Hz refresh during the active part of a gesture, then back off.
	private const int ShortViewportFrameMilliseconds = 8;
	private const int ShortViewportBurstMilliseconds = 160;

	private const int NativeWheelStableFramesToFinish = 3;

	private const int NativeWheelMaxConsecutiveMisses = 18;

	private const int NativeWheelTailTimeoutMilliseconds = 3500;

	private const int NativeWheelFinishTimeoutMilliseconds = 2500;

	private const double WheelFastTrustScore = 0.75;

	private static readonly TimeSpan HintLifetime = TimeSpan.FromMilliseconds(1500);

	private const int InitialDirectionHintRows = 64;

	private const int MaxAlignmentRejectLogs = 20;

	private const int MaxAlignmentAcceptLogs = 20;

	private const string AlignmentWarning = "正在确认滚动位置…";

	private const string IncompleteOnMiss = "连续无法配准滚动位置，部分内容可能未抓取。";

	private const string IncompleteOnGap = "画面变化跨度过大，部分内容未抓取，请扩大选区或取消后重试。";

	private const string IncompleteOnUnresolvedMiss = "结束前仍有画面未能确认拼接位置，部分内容可能未抓取，请重新截图。";

	private const string IncompleteOnCaptureFailure = "连续抓帧失败，无法确认页面内容是否完整，请关闭其他占用资源较大的程序后重试。";

	private const string IncompleteOnUnstable = "页面持续滚动或动画变化，未能确认画面停稳，请稍后重试。";

	private const string IncompleteOnWheelDelivery = "无法向目标窗口发送滚动，请确认选区仍在目标页面内后重试。";

	private const string IncompleteOnWheelNoResponse = "目标页面没有响应滚轮，请把指针移到可滚动内容上后重试。";

	private const string IncompleteOnLimit = "已达长图尺寸上限，继续滚动会丢失后续内容；本次未保存长图。请提高上限、缩小选区或分段截图后重试。";

	private const string IncompleteOnGeometry = "截图区域尺寸在抓取过程中发生变化，无法保证拼接内容完整，请重新框选后重试。";

	private static readonly Color Line = Color.FromArgb(234, 234, 234);

	private readonly AppSettings _settings;

	private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer();

	private readonly CaptureNative.LowLevelMouseProc _mouseProc;

	private readonly CaptureNative.LowLevelMouseProc _keyboardProc;

	private ScrollAccumulator _accumulator;

	private readonly WheelScrollQueue _wheelQueue = new WheelScrollQueue();

	private readonly List<ScreenFrame> _nativeFramePool = new List<ScreenFrame>(3);

	private nint _mouseHook;

	private nint _keyboardHook;

	private Point _dragStart;

	private bool _dragging;

	private Rectangle _selection;

	private Point _wheelTargetPoint;

	private bool _wheelTargetReady;

	private volatile bool _capturing;

	private volatile bool _finishStarted;

	private volatile bool _finishAfterWheelQueue;

	private bool _timerGrabRunning;

	private bool _wheelPumpRunning;

	private bool _finishSettlementVerified;

	private bool _wheelDeliveryFailureLogged;

	private int _wheelPumpRunId;

	private bool _resultRaised;

	private int _alignmentRejectLogs;

	private int _alignmentAcceptLogs;

	private CaptureHud? _hud;

	private bool _hudOverlapsSelection;

	private ScreenFrame? _previous;


	private readonly CaptureHistory _history = new();
	private readonly bool _traceCapture = Environment.GetEnvironmentVariable("LONGSHOT_CAPTURE_TRACE") == "1";
	private string _session = "";
	private int _frameId;
	private int _referenceId;

	private void TraceFrame(string outcome, int dh = 0, int added = 0)
	{
		if (!_traceCapture) return;
		StartLog.Write($"session={_session} frame={++_frameId} ref={_referenceId} outcome={outcome} " +
			$"dh={dh} cursor={_accumulator.Cursor} min={_accumulator.MinCursor} max={_accumulator.MaxCursor} " +
			$"rows={_accumulator.Rows} added={added} gap={_accumulator.MissingRows} " +
			$"insets={_fixedColumnLeft},{_observedFixedTop},{_fixedColumnRight},{_observedFixedBottom}");
	}


	private int _observedFixedTop;

	private int _observedFixedBottom;


	private int _manualFixedTop;

	private int _manualFixedBottom;

	// 手动指定左右固定宽度时，首帧要保留完整宽度（填充模式），后续帧才裁剪。
	private bool _manualFixedColumns;



	private ScreenFrame? _first;

	private ScreenFrame? _rawFirst;

	private bool _fixedColumnsResolved;

	private int _fixedColumnLeft;

	private int _fixedColumnRight;

	private ScrollPane? _pane;

	private int _fixedColumnProbeAttempts;
	private (int Left, int Right, int Cursor)? _panelCandidate;

	private string? _fixedColumnsMessage;

	private bool _gapRecoveryPending;

	private int _gapRecoveryAttempts;

	private int _gapRecoveryTotal;

	private int _skipped;

	private int _missStreak;

	private int _lastDh;

	private int _wheelDirectionHint;

	private int _wheelStepsWithoutMotion;

	private int _wheelRowsPerStandardStep;

	private DateTime _lastMovementUtc = DateTime.UtcNow;

	private long _wheelBoostUntilTicks;

	private string? _incompleteMessage;

	private long _lastWheelInputTicks;

	private volatile bool _nativeWheelCaptureRunning;

	private bool _replayWheelForTest;

	private CaptureGuide? _guide;

	private string? _completionWarning;

	internal bool IsCapturing => _capturing;

	internal bool HookInstalled => _mouseHook != IntPtr.Zero;

	internal bool HudVisible => _hud?.Visible ?? false;

	internal bool IncompleteForTest => _incompleteMessage != null || _accumulator.GapDetected || _accumulator.LimitReached;

	internal int WheelQueueCountForTest => _wheelQueue.Count;

	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	internal bool SuppressWheelPlaybackForTest { get; set; }

	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	internal Action<int>? WheelInjectorForTest { get; set; }

	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	internal Func<Point>? CursorPositionForTest { get; set; }

	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	internal Func<Point, int, bool>? WheelPostForTest { get; set; }

#if DEBUG
	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	internal bool HeadlessForTest { get; set; }

	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	internal Func<ScreenFrame>? FrameProviderForTest { get; set; }

	internal int RowsForTest => _accumulator.Rows;

	internal int SegmentsForTest => _accumulator.Segments;

	internal int CursorForTest => _accumulator.Cursor;

	internal int OutputWidthForTest => _accumulator.Width;

	internal string? FixedColumnsMessageForTest => _fixedColumnsMessage;

	internal int MissingRowsForTest => _accumulator.MissingRows;

	internal bool HasContentForTest => _accumulator.HasContent;

	internal bool GapDetectedForTest => _accumulator.GapDetected;

	internal bool LimitReachedForTest => _accumulator.LimitReached;

	internal string? IncompleteMessageForTest => _incompleteMessage;
#endif

	internal Rectangle HudBoundsForTest => _hud is { Visible: true } hud ? hud.Bounds : Rectangle.Empty;

	public event EventHandler<CaptureResult>? CaptureFinished;

	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	internal bool SuppressOutputForTest { get; set; }

	internal bool SawMouseMove { get; private set; }

	public RegionSelectorForm()
		: this(AppSettings.Load())
	{
	}

	public RegionSelectorForm(AppSettings settings)
	{
		_settings = settings.Clone();
		_settings.Normalize();
		_accumulator = new ScrollAccumulator(_settings.TrimFixedBars, _settings.MaxPixels);
		FormBorderStyle = FormBorderStyle.None;
		StartPosition = FormStartPosition.Manual;
		Bounds = SystemInformation.VirtualScreen;
		TopMost = true;
		ShowInTaskbar = false;
		DoubleBuffered = true;
		KeyPreview = true;
		Cursor = Cursors.Cross;
		BackColor = Color.Black;
		Opacity = 0.35;
		Text = "LongShot 选区";
		AutoScaleMode = AutoScaleMode.Dpi;
		_mouseProc = OnMouseHook;
		_keyboardProc = OnKeyboardHook;
		_timer.Tick += (object? _, EventArgs _) => { _ = GrabOnceAsync(); };
	}

	internal bool InvokeHookForTest(int message)
	{
		bool previous = _replayWheelForTest;
		_replayWheelForTest = true;
		try
		{
			return OnMouseHook(0, new IntPtr(message), IntPtr.Zero) != IntPtr.Zero;
		}
		finally
		{
			_replayWheelForTest = previous;
		}
	}

	internal bool InvokeHookForTest(int message, nint lParam)
	{
		bool previous = _replayWheelForTest;
		_replayWheelForTest = true;
		try
		{
			return OnMouseHook(0, new IntPtr(message), lParam) != IntPtr.Zero;
		}
		finally
		{
			_replayWheelForTest = previous;
		}
	}

	internal void ClearWheelQueueForTest()
	{
		_wheelQueue.Clear();
	}

	internal bool InjectQueuedWheelForTest(int delta)
	{
		return InjectQueuedWheel(delta);
	}

#if DEBUG
	internal void StartHeadlessCaptureForTest(Rectangle clientRect)
	{
		HeadlessForTest = true;
		SimulateSelection(clientRect);
	}

	internal void QueueWheelForTest(int delta)
	{
		_wheelQueue.Enqueue(delta);
	}

	internal Task PumpWheelQueueForTestAsync()
	{
		return PumpWheelQueueAsync();
	}

	internal Task PumpNativeWheelCaptureForTestAsync()
	{
		Interlocked.Exchange(ref _lastWheelInputTicks, Environment.TickCount64);
		int runId = Interlocked.Increment(ref _wheelPumpRunId);
		_nativeWheelCaptureRunning = true;
		return PumpNativeWheelCaptureAsync(runId);
	}

	internal bool InvokeNativeWheelHookForTest(nint lParam)
	{
		bool previous = _replayWheelForTest;
		_replayWheelForTest = false;
		try
		{
			return OnMouseHook(0, new IntPtr(CaptureNative.WmMouseWheel), lParam) != IntPtr.Zero;
		}
		finally
		{
			_replayWheelForTest = previous;
		}
	}

	internal long LastWheelInputTicksForTest => Interlocked.Read(ref _lastWheelInputTicks);

	internal int WheelDirectionForTest => _wheelDirectionHint;

	internal ScreenFrame RentNativeFrameForTest(ScreenFrame? excludeA, ScreenFrame? excludeB)
	{
		return RentNativeFrame(excludeA, excludeB);
	}

	internal bool ApplyOffsetForTest(ScreenFrame frame, int dh, int top, int bottom)
	{
		return ApplyAlignedFrame(frame, dh, top, bottom);
	}

	internal bool ReadFrameForTest() => ProcessFrame(CaptureFrame());

	internal void DragForTest(Point from, Point to)
	{
		HeadlessForTest = true;
		OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, from.X, from.Y, 0));
		OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, to.X, to.Y, 0));
	}

	internal Bitmap BuildBitmapForTest()
	{
		return _accumulator.BuildBitmap();
	}

	internal Task GrabOnceForTestAsync()
	{
		return GrabOnceAsync();
	}

	internal void EndHeadlessCaptureForTest()
	{
		_capturing = false;
		_finishStarted = true;
		ResetWheelQueueState();
		_timer.Stop();
		UninstallMouseHook();
	}
#endif

	internal void ResetMouseFlag()
	{
		SawMouseMove = false;
	}

	internal void SimulateSelection(Rectangle clientRect)
	{
		if (_capturing || _finishStarted || _incompleteMessage != null)
		{
			ResetCaptureForTest();
		}
		_selection = clientRect;
		BeginCapture();
	}

	private void ResetCaptureForTest()
	{
		_finishStarted = false;
		_capturing = false;
		_timer.Stop();
		UninstallMouseHook();
		CloseGuide();
		CloseHud();
		_hud = null;
		_accumulator.Reset();
		_nativeFramePool.Clear();
		_previous = null;
		_first = null;
		_rawFirst = null;
		_history.Clear();
		_manualFixedColumns = false;
		_fixedColumnLeft = _fixedColumnRight = 0;
		_fixedColumnsResolved = false;
		_pane = null;
		_fixedColumnProbeAttempts = 0;
		_panelCandidate = null;
		_observedFixedTop = 0;
		_observedFixedBottom = 0;
		_manualFixedTop = 0;
		_manualFixedBottom = 0;
		_fixedColumnsMessage = null;
		_skipped = 0;
		_missStreak = 0;
		_alignmentRejectLogs = 0;
		_alignmentAcceptLogs = 0;
		_gapRecoveryPending = false;
		_gapRecoveryAttempts = 0;
		_gapRecoveryTotal = 0;
		_lastDh = 0;
		_wheelDirectionHint = 0;
		_wheelStepsWithoutMotion = 0;
		_wheelRowsPerStandardStep = 0;
		ResetWheelQueueState();
		_incompleteMessage = null;
		_resultRaised = false;
		_lastMovementUtc = DateTime.UtcNow;
		Interlocked.Exchange(ref _wheelBoostUntilTicks, 0L);
		Interlocked.Exchange(ref _lastWheelInputTicks, 0L);
		_completionWarning = null;
	}

	internal bool SimulateAlignmentMissForTest()
	{
		return HandleAlignmentMiss();
	}

	internal void CancelCaptureForTest()
	{
		CancelCapture();
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		base.OnPaint(e);
		if (_selection.Width > 0 && _selection.Height > 0)
		{
			using (Pen pen = new Pen(Color.FromArgb(150, 0, 0, 0), 1f))
			{
				e.Graphics.DrawRectangle(pen, _selection.X - 7, _selection.Y - 7, _selection.Width + 12, _selection.Height + 12);
				using Pen pen2 = new Pen(Color.White, 2f);
				e.Graphics.DrawRectangle(pen2, _selection.X - 5, _selection.Y - 5, _selection.Width + 8, _selection.Height + 8);
			}
			DrawSizeBadge(e.Graphics);
			return;
		}
		string text = "拖拽框选要抓取的区域　·　Esc 取消";
		using Font font = new Font("Microsoft YaHei UI", 10.5f);
		SizeF sizeF = e.Graphics.MeasureString(text, font);
		RectangleF rect = new RectangleF(((float)Width - sizeF.Width) / 2f - 18f, 28f, sizeF.Width + 36f, sizeF.Height + 22f);
		e.Graphics.FillRectangle(Brushes.White, rect);
		using Pen pen3 = new Pen(Line, 1f);
		e.Graphics.DrawRectangle(pen3, rect.X, rect.Y, rect.Width - 1f, rect.Height - 1f);
		e.Graphics.DrawString(text, font, Brushes.Black, rect.X + 18f, rect.Y + 11f);
	}

	protected override void OnShown(EventArgs e)
	{
		base.OnShown(e);
		CaptureNative.ForceTopmost(Handle);
		Activate();
	}

	private void DrawSizeBadge(Graphics graphics)
	{
		string text = $"{_selection.Width} × {_selection.Height} px";
		using Font font = new Font("Microsoft YaHei UI", 9f);
		SizeF size = graphics.MeasureString(text, font);
		float x = Math.Min(_selection.Right - size.Width - 10f, Width - size.Width - 18f);
		float y = Math.Min(_selection.Bottom + 10f, Height - size.Height - 16f);
		x = Math.Max(8f, x);
		y = Math.Max(8f, y);
		RectangleF badge = new RectangleF(x - 8f, y - 4f, size.Width + 16f, size.Height + 8f);
		using SolidBrush background = new SolidBrush(SystemInformation.HighContrast ? SystemColors.Window : Color.FromArgb(235, 255, 255, 255));
		using SolidBrush foreground = new SolidBrush(SystemInformation.HighContrast ? SystemColors.WindowText : Color.Black);
		graphics.FillRectangle(background, badge);
		graphics.DrawString(text, font, foreground, x, y);
	}

	protected override void OnMouseDown(MouseEventArgs e)
	{
		if (e.Button == MouseButtons.Left && !_capturing && !_finishStarted)
		{
			_dragging = true;
			_dragStart = e.Location;
			_selection = Rectangle.Empty;
			Invalidate();
		}
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		SawMouseMove = true;
		if (_dragging)
		{
			_selection = Normalize(_dragStart, e.Location);
			Invalidate();
		}
	}

	protected override void OnMouseUp(MouseEventArgs e)
	{
		if (!_dragging || e.Button != MouseButtons.Left)
		{
			return;
		}
		_dragging = false;
		_selection = Normalize(_dragStart, e.Location);
		BeginCapture();
	}

	private static Rectangle Normalize(Point a, Point b)
	{
		return new Rectangle(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
	}

	private void BeginCapture()
	{
		if (_selection.Width <= 0 || _selection.Height <= 0)
		{
			_selection = Rectangle.Empty;
			Invalidate();
			return;
		}
		try
		{
			Rectangle bounds = SelectionOnScreen();
			// 输出预算至少容纳所选的完整首屏。只调整本次会话，内存预检仍生效。
			int pixels = checked(bounds.Width * bounds.Height);
			if (pixels > _settings.MaxPixels)
			{
				_settings.MaxPixels = pixels;
				_accumulator = new ScrollAccumulator(_settings.TrimFixedBars, pixels);
			}
			ScreenGrabber.ValidateSize(bounds, _settings.MaxPixels);
		}
		catch (Exception ex)
		{
			_selection = Rectangle.Empty;
			Invalidate();
#if DEBUG
			if (HeadlessForTest)
			{
				StartLog.Write("无界面捕获初始化失败：" + ex.Message);
				return;
			}
#endif
			MessageBox.Show(this, ex.Message, "LongShot", MessageBoxButtons.OK, MessageBoxIcon.Warning);
			return;
		}
		_capturing = true;
		_alignmentRejectLogs = 0;
		_wheelRowsPerStandardStep = 0;
		_wheelTargetReady = false;
		ApplyManualFixedRegions();
		_session = Guid.NewGuid().ToString("N")[..10];
		_frameId = _referenceId = 0;
		if (_traceCapture)
			StartLog.Write($"session={_session} selection={_selection.Width}x{_selection.Height} dpi={DeviceDpi} manual={_fixedColumnLeft},{_manualFixedTop},{_fixedColumnRight},{_manualFixedBottom} trim={_settings.TrimFixedBars}");
		try
		{
#if DEBUG
			if (HeadlessForTest)
			{
				Rectangle headlessSelection = SelectionOnScreen();
				_wheelTargetPoint = new Point(
					headlessSelection.Left + headlessSelection.Width / 2,
					headlessSelection.Top + headlessSelection.Height / 2);
				_wheelTargetReady = true;
				GrabOnce();
				return;
			}
#endif
			RememberWheelTarget();
			Rectangle targetSelection = SelectionOnScreen();
			CaptureNative.TryActivateWindowAt(new Point(
				targetSelection.Left + targetSelection.Width / 2,
				targetSelection.Top + targetSelection.Height / 2));
			Cursor = Cursors.Default;
			Opacity = 0.0;
			CaptureNative.MakeClickThrough(Handle);
			ShowGuide();
			ShowHud();
			InstallMouseHook();
			GrabOnce();
			SetTimerInterval(_settings.AdaptiveCapture ? IdleCaptureIntervalMs : _settings.CompatibilityIntervalMs);
			_timer.Start();
		}
		catch (Exception ex)
		{
			StartLog.Write("无法开始长截图：" + ex);
			ResetWheelQueueState();
			UninstallMouseHook();
			_timer.Stop();
			_capturing = false;
			CloseHud();
			Complete(CaptureResult.Failed("无法开始长截图：" + ex.Message));
			Close();
		}
	}

	private Rectangle SelectionOnScreen()
	{
		return new Rectangle(_selection.X + Bounds.Left, _selection.Y + Bounds.Top, _selection.Width, _selection.Height);
	}

	private void InstallMouseHook()
	{
		_mouseHook = CaptureNative.SetWindowsHookEx(14, _mouseProc, IntPtr.Zero, 0u);
		if (_mouseHook == IntPtr.Zero)
		{
			throw new InvalidOperationException("无法启用全局鼠标钩子，无法保证快速滚动时的内容完整性；本次未保存。");
		}
		_keyboardHook = CaptureNative.SetWindowsHookEx(CaptureNative.WhKeyboardLl, _keyboardProc, IntPtr.Zero, 0u);
		if (_keyboardHook == IntPtr.Zero)
		{
			StartLog.Write("无法启用全局键盘钩子；仍可使用浮层按钮或左键完成截图。");
		}
	}

	private void UninstallMouseHook()
	{
		if (_keyboardHook != IntPtr.Zero)
		{
			CaptureNative.UnhookWindowsHookEx(_keyboardHook);
			_keyboardHook = IntPtr.Zero;
		}
		if (_mouseHook != IntPtr.Zero)
		{
			CaptureNative.UnhookWindowsHookEx(_mouseHook);
			_mouseHook = IntPtr.Zero;
		}
	}

	private nint OnMouseHook(int nCode, nint wParam, nint lParam)
	{
		if (nCode >= 0)
		{
			int message = ((IntPtr)wParam).ToInt32();
			if (message == CaptureNative.WmMouseWheel)
			{
				if (!_capturing)
				{
					return CaptureNative.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
				}
				bool parsed = CaptureNative.TryGetWheelDelta(lParam, out int delta);
				if (_finishStarted || _finishAfterWheelQueue)
				{
					return new IntPtr(1);
				}
				if (parsed)
				{
					_wheelDirectionHint = -Math.Sign(delta);
					RememberWheelTarget();
					Interlocked.Exchange(
						ref _wheelBoostUntilTicks,
						DateTime.UtcNow.AddMilliseconds(WheelBoostMilliseconds).Ticks);
					if (_replayWheelForTest || SuppressWheelPlaybackForTest)
					{
						_wheelQueue.Enqueue(delta);
						QueueWheelPump();
						return new IntPtr(1);
					}
					Interlocked.Exchange(ref _lastWheelInputTicks, Environment.TickCount64);
					_hud?.SetTitle("正在跟随滚动…");
					QueueNativeWheelCapture();
					return CaptureNative.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
				}
				return CaptureNative.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
			}
			if (_capturing)
			{
				if ((message == CaptureNative.WmLeftButtonDown || message == CaptureNative.WmRightButtonDown)
					&& ShouldRoutePointerToHud(_hud is { Visible: true }, _hud?.Bounds ?? Rectangle.Empty, lParam))
				{
					return CaptureNative.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
				}
				if (_finishAfterWheelQueue)
				{
					return new IntPtr(1);
				}
				if (message == CaptureNative.WmLeftButtonDown)
				{
					try
					{
						BeginInvoke(FinishCapture);
					}
					catch (InvalidOperationException)
					{
					}
					return new IntPtr(1);
				}
				if (message == CaptureNative.WmRightButtonDown)
				{
					return new IntPtr(1);
				}
			}
		}
		return CaptureNative.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
	}

	private nint OnKeyboardHook(int nCode, nint wParam, nint lParam)
	{
		if (nCode >= 0 && _capturing && !_finishStarted && lParam != IntPtr.Zero)
		{
			int message = ((IntPtr)wParam).ToInt32();
			bool keyDown = message == CaptureNative.WmKeyDown || message == CaptureNative.WmSysKeyDown;
			bool keyUp = message == CaptureNative.WmKeyUp || message == CaptureNative.WmSysKeyUp;
			if (keyDown || keyUp)
			{
				int virtualKey = Marshal.ReadInt32(lParam);
				if (virtualKey == CaptureNative.VkEscape)
				{
					if (keyDown)
					{
						try
						{
							BeginInvoke(CancelCapture);
						}
						catch (InvalidOperationException)
						{
						}
					}
					return new IntPtr(1);
				}
				if (virtualKey == CaptureNative.VkReturn)
				{
					if (keyDown)
					{
						try
						{
							BeginInvoke(FinishCapture);
						}
						catch (InvalidOperationException)
						{
						}
					}
					return new IntPtr(1);
				}
			}
		}
		return CaptureNative.CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
	}

	internal static bool ShouldRoutePointerToHud(bool hudVisible, Rectangle hudBounds, nint mouseHookData)
	{
		if (!hudVisible || hudBounds.IsEmpty || !CaptureNative.TryGetMouseScreenPoint(mouseHookData, out Point point))
		{
			return false;
		}
		return hudBounds.Contains(point);
	}

	private void QueueWheelPump()
	{
		if (SuppressWheelPlaybackForTest || _wheelPumpRunning || !_capturing || _finishStarted || IsDisposed)
		{
			return;
		}
		try
		{
			BeginInvoke(new Action(delegate
			{
				_ = PumpWheelQueueAsync();
			}));
		}
		catch (InvalidOperationException)
		{
		}
	}

	private bool QueueNativeWheelCapture()
	{
		if (_nativeWheelCaptureRunning)
		{
			return true;
		}
		if (SuppressWheelPlaybackForTest || !_capturing || _finishStarted || IsDisposed)
		{
			return false;
		}
		_nativeWheelCaptureRunning = true;
		_completionWarning = null;
		int runId = Interlocked.Increment(ref _wheelPumpRunId);
		try
		{
			BeginInvoke(new Action(async delegate
			{
				await PumpNativeWheelCaptureAsync(runId);
			}));
			return true;
		}
		catch (InvalidOperationException)
		{
			if (runId == _wheelPumpRunId)
			{
				_nativeWheelCaptureRunning = false;
			}
			return false;
		}
	}

	private async Task PumpNativeWheelCaptureAsync(int runId)
	{
		_timer.Stop();
		bool completed = false;
		bool unstable = false;
		int stableFrames = 0;
		int unalignedStillFrames = 0;
		bool movedSinceStart = false;
		long idleDeadlineTicks = long.MaxValue;
		bool captureFailureLogged = false;
		int captureFailures = 0;
		long lastAlignedTick = Environment.TickCount64;
		ScreenFrame? lastSample = null;
		try
		{
			while (IsWheelPumpActive(runId))
			{
				long sinceWheel = Environment.TickCount64 - Interlocked.Read(ref _lastWheelInputTicks);
				bool finishing = _finishAfterWheelQueue;
				// 用户可能在页面开始绘制前就点了完成，仍须等最后一次滚轮输入停稳。
				bool idle = sinceWheel >= NativeWheelQuietMilliseconds;
				if (idle)
				{
					if (idleDeadlineTicks == long.MaxValue)
					{
						idleDeadlineTicks = Environment.TickCount64
							+ (finishing ? NativeWheelFinishTimeoutMilliseconds : NativeWheelTailTimeoutMilliseconds);
					}
					if (stableFrames >= NativeWheelStableFramesToFinish)
					{
						completed = true;
						break;
					}
					if (Environment.TickCount64 >= idleDeadlineTicks)
					{
						unstable = true;
						break;
					}
				}
				else
				{
					stableFrames = 0;
					unalignedStillFrames = 0;
					idleDeadlineTicks = long.MaxValue;
				}
				long sampleStart = Stopwatch.GetTimestamp();
				ScreenFrame sample;
				try
				{
					sample = await CaptureNativeFrameAsync(_previous, lastSample);
				}
				catch (Exception ex)
				{
					stableFrames = 0;
					unalignedStillFrames = 0;
					_skipped++;
					captureFailures++;
					if (!captureFailureLogged)
					{
						captureFailureLogged = true;
						StartLog.Write("跟随滚动抓帧失败，继续重试：" + ex.GetType().Name + " " + ex.Message);
					}
					if (captureFailures >= 24)
					{
						StartLog.Write("跟随滚动连续抓帧失败，已中止本次长截图。");
						AbortForIncomplete(IncompleteOnCaptureFailure);
						break;
					}
					await Task.Delay(NativeWheelFastIntervalMilliseconds);
					continue;
				}
				captureFailures = 0;
				if (!IsWheelPumpActive(runId))
				{
					break;
				}
				if (AbortIfFrameGeometryChanged(sample))
				{
					break;
				}
				ScreenFrame? priorSample = lastSample;
				lastSample = sample;
				FrameAlignment alignment = await EstimateAlignmentAsync(sample);
				if (!IsWheelPumpActive(runId))
				{
					break;
				}
				if (alignment.Aligned)
				{
					unalignedStillFrames = 0;
					if (!ApplyAlignedFrame(sample, alignment))
					{
						stableFrames = 0;
						if (_gapRecoveryPending && await TryFillGapAsync(runId))
						{
							continue;
						}
						break;
					}
					lastAlignedTick = Environment.TickCount64;
					if (alignment.Dh != 0)
					{
						movedSinceStart = true;
					}
					if (idle && alignment.Dh == 0)
					{
						stableFrames++;
					}
					else
					{
						stableFrames = 0;
					}
				}
				else
				{
					TraceFrame("unaligned");
					// 两张未对准的画面相同只能说明页面停了，不能证明与已拼内容相连。
					stableFrames = 0;
					_skipped++;
					bool movingNow = false;
					if (priorSample != null)
					{
						ScreenFrame prior = priorSample;
						movingNow = !await Task.Run(() => FrameStitcher.IsNearlyStatic(prior, sample, out double _));
						if (!IsWheelPumpActive(runId))
						{
							break;
						}
					}
					if ((movingNow || !idle) && Environment.TickCount64 - lastAlignedTick > 2500)
					{
						_accumulator.MarkIncomplete();
						AbortForIncomplete(IncompleteOnMiss);
						break;
					}
					if (idle && priorSample != null && !movingNow)
					{
						unalignedStillFrames++;
						_missStreak = 1;
						_hud?.SetTitle("正在确认最终画面…");
						if (unalignedStillFrames >= NativeWheelMaxConsecutiveMisses)
						{
							completed = true;
							StartLog.Write($"末屏已停稳，但连续 {unalignedStillFrames} 帧未对准。");
							break;
						}
					}
					else
					{
						unalignedStillFrames = 0;
						_missStreak = 1;
						_hud?.SetTitle(movingNow ? "正在跟随滚动…" : AlignmentWarning);
					}
					UpdateHud();
				}
				bool moved = alignment.Aligned && alignment.Dh != 0;
				int pause = moved ? 2 : NativeWheelFastIntervalMilliseconds;
				if (sinceWheel < ShortViewportBurstMilliseconds &&
					(_accumulator.Height <= 260 || (_pane == null && _selection.Height <= 400)))
				{
					// Capturing, aligning and updating the HUD count towards the
					// interval. Under load, do not add a full timer tick on top.
					int elapsed = (int)Stopwatch.GetElapsedTime(sampleStart).TotalMilliseconds;
					pause = moved ? 0 : Math.Max(0, ShortViewportFrameMilliseconds-elapsed);
				}
				if (pause > 0) await Task.Delay(pause);
				else await Task.Yield();
			}
		}
		catch (Exception ex)
		{
			StartLog.Write("跟随滚动抓帧失败：" + ex.GetType().Name + " " + ex.Message);
			if (_capturing && _incompleteMessage == null && runId == _wheelPumpRunId)
			{
				AbortForIncomplete(IncompleteOnCaptureFailure);
			}
		}
		finally
		{
			if (runId == _wheelPumpRunId)
			{
				_nativeWheelCaptureRunning = false;
			}
		}
		if (!IsWheelPumpActive(runId))
		{
			return;
		}
		if (unstable)
		{
			if (_accumulator.HasContent && !_accumulator.GapDetected && !_accumulator.LimitReached)
			{
				_completionWarning = $"页面未停稳，仅保存已确认的 {_accumulator.Rows:N0} 行。请等待页面稳定后重试。";
				_missStreak = 0;
				completed = true;
				StartLog.Write("跟随滚动等待停稳超时，保留已确认的连续内容。");
			}
			else
			{
				AbortForIncomplete(IncompleteOnUnstable);
				return;
			}
		}
		if (!completed)
		{
			return;
		}
		if (!movedSinceStart && _accumulator.Segments <= 1 && _missStreak == 0)
		{
			_completionWarning ??= "未检测到有效页面滚动，已保存当前可见内容；请确认选区包含可滚动内容。";
		}
		if (_finishAfterWheelQueue)
		{
			_finishAfterWheelQueue = false;
			_finishSettlementVerified = true;
			FinishCapture();
			return;
		}
		_hud?.SetTitle(_missStreak > 0 ? "末屏未对准，请慢慢回滚" : CaptureHud.ReadyTitle);
		UpdateHud();
		AdjustTimer(moved: false);
#if DEBUG
		if (HeadlessForTest)
		{
			return;
		}
#endif
		if (_capturing && !_timer.Enabled)
		{
			_timer.Start();
		}
	}

	private void ResetWheelQueueState()
	{
		Interlocked.Increment(ref _wheelPumpRunId);
		_wheelQueue.Clear();
		_finishAfterWheelQueue = false;
		_wheelPumpRunning = false;
		_nativeWheelCaptureRunning = false;
		_wheelDeliveryFailureLogged = false;
		_finishSettlementVerified = false;
	}

	private bool IsWheelPumpActive(int runId)
	{
		return _capturing && !_finishStarted && !IsDisposed && runId == _wheelPumpRunId;
	}

	private void RememberWheelTarget()
	{
		if (TryGetCursorPosition(out Point cursor) && SelectionOnScreen().Contains(cursor))
		{
			_wheelTargetPoint = cursor;
			_wheelTargetReady = true;
		}
	}

	private Point ChooseWheelTarget()
	{
		Rectangle selection = SelectionOnScreen();
		Point target = _wheelTargetReady && selection.Contains(_wheelTargetPoint)
			? _wheelTargetPoint
			: new Point(selection.Left + selection.Width / 2, selection.Top + selection.Height / 2);
		if (!_hudOverlapsSelection || !(_hud is { Visible: true } hud) || !hud.Bounds.Contains(target))
		{
			return target;
		}
		int xInset = Math.Max(1, selection.Width / 10);
		int yInset = Math.Max(1, selection.Height / 10);
		Point[] candidates =
		{
			new Point(selection.Left + xInset, selection.Top + yInset),
			new Point(selection.Right - xInset - 1, selection.Top + yInset),
			new Point(selection.Left + xInset, selection.Bottom - yInset - 1),
			new Point(selection.Right - xInset - 1, selection.Bottom - yInset - 1),
			new Point(selection.Left + selection.Width / 2, selection.Top + selection.Height / 2)
		};
		foreach (Point candidate in candidates)
		{
			if (selection.Contains(candidate) && !hud.Bounds.Contains(candidate))
			{
				return candidate;
			}
		}
		return target;
	}

	private bool InjectQueuedWheel(int delta)
	{
		Point target = ChooseWheelTarget();
		Func<Point, int, bool>? poster = WheelPostForTest;
		bool posted = poster != null
			? poster(target, delta)
			: CaptureNative.TryPostMouseWheel(target, delta);
		if (posted)
		{
			return true;
		}
		if (!_wheelDeliveryFailureLogged)
		{
			_wheelDeliveryFailureLogged = true;
			StartLog.Write("无法把滚轮消息投递给目标窗口，已停止本次长截图；不会移动鼠标指针。");
		}
		AbortForIncomplete(IncompleteOnWheelDelivery);
		return false;
	}

	private int DetermineWheelBatchSteps()
	{
		if (_wheelRowsPerStandardStep <= 0 || !_accumulator.HasContent)
		{
			return 1;
		}
		int viewportRows = Math.Max(24, _accumulator.Height);
		long safeAdvance = Math.Max(24, viewportRows / WheelBatchSafetyDivisor);
		int geometryLimit = Math.Max(1, (int)(safeAdvance / _wheelRowsPerStandardStep));
		long remainingRows = _accumulator.RemainingRows;
		int budgetLimit = Math.Max(1, (int)(remainingRows / _wheelRowsPerStandardStep));
		return Math.Clamp(Math.Min(geometryLimit, budgetLimit), 1, WheelBatchMaxSteps);
	}

	private bool TryGetCursorPosition(out Point point)
	{
		Func<Point>? reader = CursorPositionForTest;
		if (reader != null)
		{
			point = reader();
			return true;
		}
		return CaptureNative.GetCursorPos(out point);
	}

	private async Task PumpWheelQueueAsync()
	{
		if (_wheelPumpRunning || SuppressWheelPlaybackForTest || !_capturing || _finishStarted)
		{
			return;
		}
		int runId = Interlocked.Increment(ref _wheelPumpRunId);
		_wheelPumpRunning = true;
		_timer.Stop();
		try
		{
			bool tailSettled = false;
			while (IsWheelPumpActive(runId))
			{
				if (_wheelQueue.TryDequeueBatch(DetermineWheelBatchSteps(), out int[] deltas))
				{
					tailSettled = false;
					if (deltas.Length > 0)
					{
						_wheelDirectionHint = Math.Sign(deltas[0]);
					}
					_hud?.SetTitle(_finishAfterWheelQueue ? "正在补齐排队滚动…" : "滚动较快，正在自动分步补齐…");
					Stopwatch stepWatch = Stopwatch.StartNew();
					int deltaMagnitude = 0;
					bool injectionFailed = false;
					foreach (int delta in deltas)
					{
						deltaMagnitude += Math.Abs(delta);
						if (WheelInjectorForTest != null)
						{
							WheelInjectorForTest(delta);
						}
						else if (!InjectQueuedWheel(delta))
						{
							injectionFailed = true;
							break;
						}
					}
					if (injectionFailed)
					{
						break;
					}
					var step = await CaptureWheelStepFrameAsync(runId);
					if (!IsWheelPumpActive(runId))
					{
						break;
					}
					if (step.Frame == null || !step.Alignment.Aligned)
					{
						if (!await RecoverWheelStepAsync(runId, step.Frame))
						{
							break;
						}
						continue;
					}
					if (!ApplyAlignedFrame(step.Frame, step.Alignment))
					{
						break;
					}
					int movementUnits = Math.Max(
						1,
						(int)Math.Round(
							deltaMagnitude / (double)WheelScrollQueue.StandardWheelDelta,
							MidpointRounding.AwayFromZero));
					if (step.Alignment.Dh == 0)
					{
						_wheelStepsWithoutMotion += movementUnits;
						if (WheelInjectorForTest == null
							&& _accumulator.Segments <= 1
							&& _wheelStepsWithoutMotion >= MaxWheelStepsWithoutMotionBeforeIncomplete)
						{
							AbortForIncomplete(IncompleteOnWheelNoResponse);
							break;
						}
					}
					else
					{
						_wheelStepsWithoutMotion = 0;
						_wheelRowsPerStandardStep = Math.Max(
							_wheelRowsPerStandardStep,
							(int)Math.Round(Math.Abs(step.Alignment.Dh) / (double)movementUnits));
					}
					if (stepWatch.ElapsedMilliseconds >= WheelSlowStepLogMilliseconds)
					{
						StartLog.Write($"滚轮回放单批耗时 {stepWatch.ElapsedMilliseconds} ms（{deltas.Length} 格，队列剩余 {_wheelQueue.Count}）。");
					}
					if (_gapRecoveryPending)
					{
						if (await TryFillGapAsync(runId))
						{
							continue;
						}
						AbortForIncomplete(BuildGapMessage());
						break;
					}
					if (_incompleteMessage != null || _accumulator.GapDetected)
					{
						break;
					}
					continue;
				}
				if (!_finishAfterWheelQueue)
				{
					if (_wheelQueue.HasPending)
					{
						await Task.Delay(WheelPendingPollMilliseconds);
						continue;
					}
					if (!tailSettled)
					{
						tailSettled = true;
						_hud?.SetTitle("正在确认滚动画面…");
						var tail = await CaptureSettledFrameAsync(runId, WheelTailSettleMilliseconds, "正在确认滚动画面…");
						if (tail.Outcome == SettledFrameOutcome.QueueRefilled)
						{
							tailSettled = false;
							continue;
						}
						if (tail.Frame == null)
						{
							HandleSettledFrameFailure(tail.Outcome, runId);
							break;
						}
						if (_wheelQueue.Count > 0)
						{
							tailSettled = false;
							continue;
						}
						if (!await ProcessFrameWithRecoveryAsync(tail.Frame, runId))
						{
							break;
						}
						if (_wheelQueue.Count > 0)
						{
							tailSettled = false;
							continue;
						}
					}
					break;
				}
				_hud?.SetTitle("正在补齐排队滚动…");
				await Task.Delay(WheelDrainQuietMilliseconds);
				if (!IsWheelPumpActive(runId))
				{
					break;
				}
				if (_wheelQueue.Count > 0)
				{
					continue;
				}
				var finalSettled = await CaptureSettledFrameAsync(
					runId,
					WheelFinishSettleMilliseconds,
					WheelFinishSettleQuietMilliseconds,
					"正在确认最终画面…");
				if (finalSettled.Outcome == SettledFrameOutcome.QueueRefilled)
				{
					continue;
				}
				if (finalSettled.Frame == null)
				{
					HandleSettledFrameFailure(finalSettled.Outcome, runId);
					break;
				}
				if (_wheelQueue.Count > 0)
				{
					continue;
				}
				if (!await ProcessFrameWithRecoveryAsync(finalSettled.Frame, runId))
				{
					break;
				}
				if (_incompleteMessage != null || _accumulator.GapDetected)
				{
					break;
				}
				if (_wheelQueue.Count > 0)
				{
					continue;
				}
				break;
			}
		}
		catch (Exception ex)
		{
			StartLog.Write("排队滚动回放失败：" + ex.GetType().Name + " " + ex.Message);
			if (_capturing && _incompleteMessage == null && runId == _wheelPumpRunId)
			{
				AbortForIncomplete(IncompleteOnCaptureFailure);
			}
		}
		finally
		{
			if (runId == _wheelPumpRunId)
			{
				_wheelPumpRunning = false;
			}
		}
		if (runId != _wheelPumpRunId || !_capturing || _finishStarted || IsDisposed)
		{
			return;
		}
		if (_wheelQueue.Count > 0)
		{
			QueueWheelPump();
			return;
		}
		if (_finishAfterWheelQueue)
		{
			_finishAfterWheelQueue = false;
			_finishSettlementVerified = true;
			FinishCapture();
			return;
		}
		_hud?.SetTitle(CaptureHud.ReadyTitle);
		UpdateHud();
		AdjustTimer(moved: false);
#if DEBUG
		if (HeadlessForTest)
		{
			return;
		}
#endif
		if (_capturing && !_timer.Enabled)
		{
			_timer.Start();
		}
	}

	private void ShowHud()
	{
		CloseHud();
		Size logicalSize = new Size(CaptureHud.HudWidth, CaptureHud.HudHeight);
		(int X, int Y) initial = PlaceHud(logicalSize);
		_hud = new CaptureHud(FinishCapture, CancelCapture, _settings.ExcludeHudFromCapture);
		_hud.SetBounds(initial.X, initial.Y, logicalSize.Width, logicalSize.Height);
		_hud.CreateControl();
		Size hudSize = _hud.PreferredHudSize;
		(int X, int Y) final = PlaceHud(hudSize);
		_hud.SetBounds(final.X, final.Y, hudSize.Width, hudSize.Height);
		_hud.Show();
		int maxLeft = Math.Max(Bounds.Left + 8, Bounds.Right - _hud.Width - 8);
		int maxTop = Math.Max(Bounds.Top + 8, Bounds.Bottom - _hud.Height - 8);
		_hud.Location = new Point(
			Math.Clamp(_hud.Left, Bounds.Left + 8, maxLeft),
			Math.Clamp(_hud.Top, Bounds.Top + 8, maxTop));
		_hudOverlapsSelection = SelectionOnScreen().IntersectsWith(_hud.Bounds);
	}

	private void ShowGuide()
	{
		CloseGuide();
		float scale = Math.Max(1f, DeviceDpi / 96f);
		int padding = Math.Max(14, (int)Math.Round(18f * scale));
		int gap = Math.Max(10, (int)Math.Round(13f * scale));
		int corner = Math.Max(12, (int)Math.Round(16f * scale));
		int mark = Math.Max(6, (int)Math.Round(8f * scale));
		CaptureGuide guide = new CaptureGuide(SelectionOnScreen(), padding, gap, corner, mark, scale);
		_guide = guide;
		try
		{
			guide.Show();
		}
		catch (Exception ex)
		{
			StartLog.Write("截图范围提示线显示失败：" + ex.GetType().Name + " " + ex.Message);
			CloseGuide();
		}
	}

	private void CloseGuide()
	{
		CaptureGuide? guide = _guide;
		_guide = null;
		if (guide == null)
		{
			return;
		}
		guide.Dispose();
	}

	private void CloseHud()
	{
		CaptureHud? hud = _hud;
		_hud = null;
		if (hud == null)
		{
			return;
		}
		hud.CloseFromOwner();
		if (!hud.IsDisposed && !hud.Disposing)
		{
			hud.Dispose();
		}
	}

	private (int X, int Y) PlaceHud(Size hudSize)
	{
		int val = _selection.X + (_selection.Width - hudSize.Width) / 2 + Bounds.Left;
		val = Math.Max(Bounds.Left + 8, Math.Min(val, Bounds.Right - hudSize.Width - 8));
		int offset = Math.Max(16, hudSize.Height / 4);
		int num = _selection.Y - hudSize.Height - offset + Bounds.Top;
		if (num >= Bounds.Top + 8)
		{
			return (X: val, Y: num);
		}
		int num2 = _selection.Bottom + offset + Bounds.Top;
		if (num2 + hudSize.Height <= Bounds.Bottom - 8)
		{
			return (X: val, Y: num2);
		}
		return (X: Bounds.Right - hudSize.Width - 16, Y: Bounds.Bottom - hudSize.Height - 16);
	}

	private void GrabOnce()
	{
		if (!_capturing || _finishStarted || _finishAfterWheelQueue || _wheelPumpRunning || _nativeWheelCaptureRunning || _incompleteMessage != null)
		{
			return;
		}
		try
		{
			ProcessFrame(CaptureFrame());
		}
		catch (Exception ex)
		{
			_skipped++;
			StartLog.Write("抓帧失败，跳过这一帧：" + ex.GetType().Name + " " + ex.Message);
			UpdateHud();
		}
	}

	private async Task GrabOnceAsync()
	{
		if (_timerGrabRunning
			|| !_capturing
			|| _finishStarted
			|| _finishAfterWheelQueue
			|| _wheelPumpRunning
			|| _nativeWheelCaptureRunning
			|| _incompleteMessage != null)
		{
			return;
		}
		_timerGrabRunning = true;
		try
		{
			ScreenFrame frame = await CaptureFrameAsync();
			if (!_capturing
				|| _finishStarted
				|| _finishAfterWheelQueue
				|| _wheelPumpRunning
				|| _nativeWheelCaptureRunning
				|| _incompleteMessage != null)
			{
				return;
			}
			FrameAlignment alignment = await Task.Run(() => EstimateAlignment(frame));
			if (!_capturing
				|| _finishStarted
				|| _finishAfterWheelQueue
				|| _wheelPumpRunning
				|| _nativeWheelCaptureRunning
				|| _incompleteMessage != null)
			{
				return;
			}
			if (alignment.Aligned)
			{
				ApplyAlignedFrame(frame, alignment);
			}
			else
			{
				HandleAlignmentMiss(frame, ignoreDynamicOnly: true);
			}
		}
		catch (Exception ex)
		{
			_skipped++;
			StartLog.Write("抓帧失败，跳过这一帧：" + ex.GetType().Name + " " + ex.Message);
			UpdateHud();
		}
		finally
		{
			_timerGrabRunning = false;
		}
	}

	private ScreenFrame CaptureFrame()
	{
#if DEBUG
		if (HeadlessForTest && FrameProviderForTest != null)
		{
			return ApplyFixedColumns(FrameProviderForTest());
		}
#endif
		Rectangle rect = CaptureRect();
		bool hideHud = NeedsHudHideForCapture();
		if (hideHud)
		{
			_hud.Visible = false;
			Thread.Sleep(30);
		}
		ScreenFrame screenFrame;
		try
		{
			screenFrame = ScreenGrabber.Grab(rect, _settings.MaxPixels);
		}
		finally
		{
			if (hideHud)
			{
				_hud.Visible = true;
			}
		}
		return _fixedColumnsResolved ? screenFrame : ApplyFixedColumns(screenFrame);
	}

	private bool NeedsHudHideForCapture()
	{
		return _hudOverlapsSelection && (_hud?.Visible ?? false) && !(_hud?.CaptureExcluded ?? false);
	}

	// 确定存在固定列带后，后续帧直接按滚动内容区域抓取，避免每帧再复制一遍大图。
	private Rectangle CaptureRect()
	{
		Rectangle rect = SelectionOnScreen();
		if (_fixedColumnsResolved)
		{
			int cropLeft = Math.Clamp(_fixedColumnLeft, 0, rect.Width);
			int cropRight = Math.Clamp(_fixedColumnRight, 0, rect.Width - cropLeft);
			rect.X += cropLeft;
			rect.Width -= cropLeft + cropRight;
		}
		return rect;
	}

	private ScreenFrame RentNativeFrame(ScreenFrame? excludeA, ScreenFrame? excludeB)
	{
		Rectangle rect = CaptureRect();
		int width = rect.Width;
		int height = rect.Height;
		foreach (ScreenFrame frame in _nativeFramePool)
		{
			if (frame.Width == width
				&& frame.Height == height
				&& frame != excludeA
				&& frame != excludeB
				&& frame != _first && frame != _rawFirst && frame != _previous)
			{
				return frame;
			}
		}
		ScreenFrame created = new ScreenFrame
		{
			Width = width,
			Height = height,
			Pixels = GC.AllocateUninitializedArray<int>(width * height),
			Gray = GC.AllocateUninitializedArray<byte>(width * height)
		};
		_nativeFramePool.Add(created);
		return created;
	}

	private async Task<ScreenFrame> CaptureFrameAsync()
	{
#if DEBUG
		if (HeadlessForTest && FrameProviderForTest != null)
		{
			return ApplyFixedColumns(FrameProviderForTest());
		}
#endif
		if (NeedsHudHideForCapture())
		{
			return CaptureFrame();
		}
		Rectangle rect = CaptureRect();
		long maxPixels = _settings.MaxPixels;
		ScreenFrame captured = await Task.Run(() => ScreenGrabber.Grab(rect, maxPixels));
		return _fixedColumnsResolved ? captured : ApplyFixedColumns(captured);
	}

	private async Task<ScreenFrame> CaptureNativeFrameAsync(ScreenFrame? excludeA, ScreenFrame? excludeB)
	{
#if DEBUG
		if (HeadlessForTest && FrameProviderForTest != null)
		{
			return ApplyFixedColumns(FrameProviderForTest());
		}
#endif
		Rectangle rect = CaptureRect();
		long maxPixels = _settings.MaxPixels;
		ScreenFrame target = RentNativeFrame(excludeA, excludeB);
		if (NeedsHudHideForCapture())
		{
			_hud.Visible = false;
			Thread.Sleep(30);
			try
			{
				ScreenGrabber.GrabInto(rect, maxPixels, target);
			}
			finally
			{
				_hud.Visible = true;
			}
			return _fixedColumnsResolved ? target : ApplyFixedColumns(target);
		}
		await Task.Run(() => ScreenGrabber.GrabInto(rect, maxPixels, target));
		return _fixedColumnsResolved ? target : ApplyFixedColumns(target);
	}

	private async Task<(ScreenFrame? Frame, FrameAlignment Alignment)> CaptureWheelStepFrameAsync(int runId)
	{
		if (WheelStepPaintDelayMilliseconds > 0)
		{
			await Task.Delay(WheelStepPaintDelayMilliseconds);
		}
		DateTime started = DateTime.UtcNow;
		DateTime deadline = started.AddMilliseconds(WheelStepAlignmentWindowMilliseconds);
		ScreenFrame? noMotionFrame = null;
		FrameAlignment noMotionAlignment = default;
		bool lastAlignedNoMotion = false;
		bool captureFailureLogged = false;
		bool stabilityTimeoutLogged = false;
		ScreenFrame? stabilityPrevious = null;
		while (IsWheelPumpActive(runId))
		{
			ScreenFrame sample;
			try
			{
				sample = await CaptureFrameAsync();
			}
			catch (Exception ex)
			{
				_skipped++;
				if (!captureFailureLogged)
				{
					captureFailureLogged = true;
					StartLog.Write("滚轮跟随抓帧失败，继续重试：" + ex.GetType().Name + " " + ex.Message);
				}
				if (DateTime.UtcNow >= deadline)
				{
					return (Frame: null, Alignment: default);
				}
				await Task.Delay(WheelStepPollMilliseconds);
				continue;
			}
			if (!IsWheelPumpActive(runId))
			{
				return (Frame: null, Alignment: default);
			}
			if (AbortIfFrameGeometryChanged(sample))
			{
				return (Frame: null, Alignment: default);
			}
			// 快速滚动时页面可能还在绘制：先确认与上一抓帧差异足够小，
			// 否则抓到的帧内部会上下错位，配准出的位移不可信。
			if (stabilityPrevious != null)
			{
				ScreenFrame stablePrevious = stabilityPrevious;
				bool stable = await Task.Run(
					() => FrameStitcher.IsStableEnough(stablePrevious, sample, WheelCaptureStableMedianDifference));
				if (!IsWheelPumpActive(runId))
				{
					return (Frame: null, Alignment: default);
				}
				if (!stable)
				{
					stabilityPrevious = sample;
					if (DateTime.UtcNow >= deadline)
					{
						if (!stabilityTimeoutLogged)
						{
							stabilityTimeoutLogged = true;
							StartLog.Write("等待画面稳定超时，转入停稳重试。");
						}
						return (Frame: null, Alignment: default);
					}
					await Task.Delay(WheelStepPollMilliseconds);
					continue;
				}
			}
			stabilityPrevious = sample;
			FrameAlignment alignment = await EstimateAlignmentAsync(sample);
			if (!IsWheelPumpActive(runId))
			{
				return (Frame: null, Alignment: default);
			}
			if (alignment.Aligned)
			{
				if (_previous == null || alignment.Dh != 0)
				{
					return (Frame: sample, Alignment: alignment);
				}
				noMotionFrame = sample;
				noMotionAlignment = alignment;
				lastAlignedNoMotion = true;
				if ((DateTime.UtcNow - started).TotalMilliseconds >= WheelStepNoMotionWindowMilliseconds)
				{
					return (Frame: sample, Alignment: alignment);
				}
			}
			else
			{
				lastAlignedNoMotion = false;
			}
			if (DateTime.UtcNow >= deadline)
			{
				return noMotionFrame != null && lastAlignedNoMotion
					? (Frame: noMotionFrame, Alignment: noMotionAlignment)
					: (Frame: null, Alignment: default);
			}
			await Task.Delay(WheelStepPollMilliseconds);
		}
		return (Frame: null, Alignment: default);
	}

	// 检测到两帧之间跨度超过可拼接范围时，不直接放弃：
	// 向反方向回滚一小段（漏抓量 + 重叠余量），等停稳后重新抓帧、配准、拼接。
	// 最多尝试 2 次，仍失败才判定不完整。
	private async Task<bool> TryFillGapAsync(int runId)
	{
		if (!_gapRecoveryPending
			|| _gapRecoveryAttempts >= MaxGapRecoveryAttempts
			|| _gapRecoveryTotal >= MaxGapRecoveryTotal
			|| !_accumulator.GapDetected)
		{
			return false;
		}
		int missing = _accumulator.MissingRows;
		if (missing <= 0 || missing >= _accumulator.Height)
		{
			return false;
		}
		_gapRecoveryAttempts++;
		_gapRecoveryTotal++;
		_gapRecoveryPending = false;
		// 跟随模式下用户可能还在滚动：先等滚轮静默，否则回滚会被用户的下一次滚动覆盖。
		long sinceWheel = Environment.TickCount64 - Interlocked.Read(ref _lastWheelInputTicks);
		if (sinceWheel < NativeWheelQuietMilliseconds && !_finishAfterWheelQueue)
		{
			await Task.Delay((int)(NativeWheelQuietMilliseconds - sinceWheel));
			if (!IsWheelPumpActive(runId))
			{
				return false;
			}
		}
		int overlapRows = Math.Max(48, _accumulator.Height / 5);
		int rollbackRows = Math.Min(_accumulator.Height - 40, missing + overlapRows);
		// 还没测出“每格滚轮对应行数”时用保守值，避免回滚过量把位置滚过头。
		int rowsPerStep = _wheelRowsPerStandardStep > 0
			? Math.Max(24, _wheelRowsPerStandardStep)
			: WheelGapRecoveryDefaultRowsPerStep;
		int steps = Math.Max(1, (int)Math.Ceiling(rollbackRows / (double)rowsPerStep));
		int direction = _lastDh > 0 ? -1 : 1;
		StartLog.Write($"自动回滚补齐：漏抓 {missing} 行，回滚约 {rollbackRows} 行（{steps} 格）。");
		_hud?.SetTitle("检测到漏抓，正在回滚补齐…");
		for (int index = 0; index < steps; index++)
		{
			if (!IsWheelPumpActive(runId))
			{
				return false;
			}
			if (!InjectQueuedWheel(direction * WheelScrollQueue.StandardWheelDelta))
			{
				return false;
			}
		}
		var settled = await CaptureSettledFrameAsync(runId, WheelTailSettleMilliseconds, "正在确认回滚位置…");
		if (settled.Frame == null || !IsWheelPumpActive(runId))
		{
			StartLog.Write("自动回滚补齐：回滚后未取得稳定画面。");
			return false;
		}
		FrameAlignment alignment = await EstimateAlignmentAsync(settled.Frame);
		if (!alignment.Aligned)
		{
			StartLog.Write("自动回滚补齐：回滚后仍无法配准。");
			return false;
		}
		_accumulator.ClearGap();
		if (!ApplyAlignedFrame(settled.Frame, alignment))
		{
			StartLog.Write("自动回滚补齐：回滚帧拼接失败。");
			return false;
		}
		if (_accumulator.GapDetected)
		{
			StartLog.Write("自动回滚补齐：回滚后仍有跨度缺口。");
			return false;
		}
		// 回滚只是把画面拉回到缺口之前；必须再正向滚回原位置，
		// 才能把缺口那一段真正补进长图，否则长图会停在回滚处、后半段全部缺失。
		_hud?.SetTitle("正在回到原位置…");
		for (int index = 0; index < steps; index++)
		{
			if (!IsWheelPumpActive(runId))
			{
				return false;
			}
			if (!InjectQueuedWheel(-direction * WheelScrollQueue.StandardWheelDelta))
			{
				return false;
			}
		}
		var forward = await CaptureSettledFrameAsync(runId, WheelTailSettleMilliseconds, "正在确认补齐位置…");
		if (forward.Frame == null || !IsWheelPumpActive(runId))
		{
			StartLog.Write("自动回滚补齐：正向滚回后未取得稳定画面。");
			return false;
		}
		FrameAlignment forwardAlignment = await EstimateAlignmentAsync(forward.Frame);
		if (!forwardAlignment.Aligned || !ApplyAlignedFrame(forward.Frame, forwardAlignment))
		{
			StartLog.Write("自动回滚补齐：正向滚回后拼接失败。");
			return false;
		}
		if (_accumulator.GapDetected)
		{
			StartLog.Write("自动回滚补齐：正向滚回后仍有跨度缺口。");
			return false;
		}
		StartLog.Write("自动回滚补齐完成。");
		// 本次补齐成功后重置次数，后续再出现缺口仍可继续补。
		_gapRecoveryAttempts = 0;
		return true;
	}

	private async Task<bool> RecoverWheelStepAsync(int runId, ScreenFrame? uncertainFrame)
	{
		if (uncertainFrame != null && HandleAlignmentMiss(uncertainFrame))
		{
			return false;
		}
		for (int attempt = 0; attempt < MaxMissesBeforeIncomplete; attempt++)
		{
			await Task.Delay(AlignmentRecoveryDelayMilliseconds);
			if (!IsWheelPumpActive(runId))
			{
				return false;
			}
			var retry = await CaptureSettledFrameAsync(runId, 0, "正在重新确认滚动位置…");
			if (retry.Outcome == SettledFrameOutcome.QueueRefilled)
			{
				return true;
			}
			if (retry.Frame == null)
			{
				HandleSettledFrameFailure(retry.Outcome, runId);
				return false;
			}
			FrameAlignment alignment = await EstimateAlignmentAsync(retry.Frame);
			if (!IsWheelPumpActive(runId))
			{
				return false;
			}
			if (alignment.Aligned)
			{
				if (ApplyAlignedFrame(retry.Frame, alignment))
				{
					return true;
				}
				return false;
			}
			if (HandleAlignmentMiss(retry.Frame))
			{
				return false;
			}
		}
		return false;
	}

	private Task<(ScreenFrame? Frame, SettledFrameOutcome Outcome)> CaptureSettledFrameAsync(int runId, int minimumDelayMilliseconds, string title)
	{
		return CaptureSettledFrameAsync(runId, minimumDelayMilliseconds, WheelSettleQuietMilliseconds, title);
	}

	private async Task<(ScreenFrame? Frame, SettledFrameOutcome Outcome)> CaptureSettledFrameAsync(
		int runId,
		int minimumDelayMilliseconds,
		int minimumQuietMilliseconds,
		string title)
	{
		_hud?.SetTitle(title);
		if (minimumDelayMilliseconds > 0)
		{
			SettledFrameOutcome? delayOutcome = await DelayForSettledCaptureAsync(runId, minimumDelayMilliseconds);
			if (delayOutcome.HasValue)
			{
				return (Frame: null, Outcome: delayOutcome.Value);
			}
		}
		if (!_finishAfterWheelQueue && _wheelQueue.Count > 0)
		{
			return (Frame: null, Outcome: SettledFrameOutcome.QueueRefilled);
		}
		DateTime deadline = DateTime.UtcNow.AddMilliseconds(WheelSettleTimeoutMilliseconds);
		ScreenFrame? previousSample = null;
		int stableComparisons = 0;
		DateTime quietSinceUtc = DateTime.MinValue;
		bool captureFailureLogged = false;
		while (_capturing && !_finishStarted && !IsDisposed && runId == _wheelPumpRunId)
		{
			if (!_finishAfterWheelQueue && _wheelQueue.Count > 0)
			{
				return (Frame: null, Outcome: SettledFrameOutcome.QueueRefilled);
			}
			ScreenFrame sample;
			try
			{
				sample = await CaptureFrameAsync();
			}
			catch (Exception ex)
			{
				_skipped++;
				if (!captureFailureLogged)
				{
					captureFailureLogged = true;
					StartLog.Write("等待页面停稳时抓帧失败，继续重试：" + ex.GetType().Name + " " + ex.Message);
				}
				if (DateTime.UtcNow >= deadline)
				{
					StartLog.Write("等待页面停稳时连续抓帧失败，已中止本次长截图。");
					return (Frame: null, Outcome: SettledFrameOutcome.CaptureFailed);
				}
				SettledFrameOutcome? retryOutcome = await DelayForSettledCaptureAsync(runId, WheelSettlePollMilliseconds);
				if (retryOutcome.HasValue)
				{
					return (Frame: null, Outcome: retryOutcome.Value);
				}
				continue;
			}
			if (!_capturing || _finishStarted || IsDisposed || runId != _wheelPumpRunId)
			{
				return (Frame: null, Outcome: SettledFrameOutcome.Interrupted);
			}
			if (AbortIfFrameGeometryChanged(sample))
			{
				return (Frame: null, Outcome: SettledFrameOutcome.Interrupted);
			}
			bool nearlyStatic = false;
			if (previousSample != null)
			{
				ScreenFrame previousCapture = previousSample;
				nearlyStatic = await Task.Run(delegate
				{
					return FrameStitcher.IsNearlyStatic(previousCapture, sample, out double _);
				});
				if (!IsWheelPumpActive(runId))
				{
					return (Frame: null, Outcome: SettledFrameOutcome.Interrupted);
				}
			}
			if (nearlyStatic)
			{
				if (stableComparisons == 0)
				{
					quietSinceUtc = DateTime.UtcNow;
				}
				stableComparisons++;
				bool quietLongEnough = (DateTime.UtcNow - quietSinceUtc).TotalMilliseconds >= minimumQuietMilliseconds;
				if (stableComparisons >= WheelStableComparisonsRequired && quietLongEnough)
				{
					ScreenFrame previousCapture = previousSample!;
					bool settled = await Task.Run(delegate
					{
						return FrameStitcher.IsSettled(previousCapture, sample, out double _);
					});
					if (!IsWheelPumpActive(runId))
					{
						return (Frame: null, Outcome: SettledFrameOutcome.Interrupted);
					}
					if (settled)
					{
						return (Frame: sample, Outcome: SettledFrameOutcome.Captured);
					}
					if (stableComparisons >= WheelAmbiguousStableComparisons)
					{
						return (Frame: sample, Outcome: SettledFrameOutcome.Captured);
					}
				}
			}
			else
			{
				stableComparisons = 0;
				quietSinceUtc = DateTime.MinValue;
			}
			previousSample = sample;
			if (DateTime.UtcNow >= deadline)
			{
				StartLog.Write($"等待页面停稳超时（{WheelSettleTimeoutMilliseconds} ms），未使用仍在变化的画面。");
				return (Frame: null, Outcome: SettledFrameOutcome.Unstable);
			}
			_hud?.SetTitle("正在等待页面停稳…");
			SettledFrameOutcome? pollOutcome = await DelayForSettledCaptureAsync(runId, WheelSettlePollMilliseconds);
			if (pollOutcome.HasValue)
			{
				return (Frame: null, Outcome: pollOutcome.Value);
			}
		}
		return (Frame: null, Outcome: SettledFrameOutcome.Interrupted);
	}

	private async Task<SettledFrameOutcome?> DelayForSettledCaptureAsync(int runId, int milliseconds)
	{
		DateTime deadline = DateTime.UtcNow.AddMilliseconds(Math.Max(0, milliseconds));
		while (true)
		{
			if (!IsWheelPumpActive(runId))
			{
				return SettledFrameOutcome.Interrupted;
			}
			if (!_finishAfterWheelQueue && _wheelQueue.Count > 0)
			{
				return SettledFrameOutcome.QueueRefilled;
			}
			int remaining = (int)Math.Ceiling((deadline - DateTime.UtcNow).TotalMilliseconds);
			if (remaining <= 0)
			{
				return null;
			}
			await Task.Delay(Math.Min(remaining, WheelPendingPollMilliseconds));
		}
	}

	private void HandleSettledFrameFailure(SettledFrameOutcome outcome, int runId)
	{
		if (outcome == SettledFrameOutcome.Interrupted
			|| outcome == SettledFrameOutcome.QueueRefilled
			|| !_capturing
			|| _finishStarted
			|| IsDisposed
			|| runId != _wheelPumpRunId)
		{
			return;
		}
		AbortForIncomplete(outcome == SettledFrameOutcome.Unstable ? IncompleteOnUnstable : IncompleteOnCaptureFailure);
	}

	private async Task<bool> ProcessFrameWithRecoveryAsync(ScreenFrame screenFrame, int runId)
	{
		if (await ProcessFrameAsync(screenFrame, runId))
		{
			return true;
		}
		while (_capturing && !_finishStarted && !IsDisposed && runId == _wheelPumpRunId)
		{
			if (_incompleteMessage != null || _accumulator.GapDetected)
			{
				return false;
			}
			await Task.Delay(AlignmentRecoveryDelayMilliseconds);
			if (!_capturing || _finishStarted || IsDisposed || runId != _wheelPumpRunId)
			{
				return false;
			}
			var retry = await CaptureSettledFrameAsync(runId, 0, "正在重新确认滚动位置…");
			if (retry.Frame == null)
			{
				HandleSettledFrameFailure(retry.Outcome, runId);
				return false;
			}
			if (await ProcessFrameAsync(retry.Frame, runId))
			{
				return true;
			}
		}
		return false;
	}

	private bool ProcessFrame(ScreenFrame screenFrame)
	{
		if (_previous == null)
		{
			return AddFirstFrame(screenFrame);
		}
		if (AbortIfFrameGeometryChanged(screenFrame))
		{
			return false;
		}
		FrameAlignment alignment = EstimateAlignment(screenFrame);
		if (!alignment.Aligned)
		{
			HandleAlignmentMiss(screenFrame, ignoreDynamicOnly: true);
			return false;
		}
		return ApplyAlignedFrame(screenFrame, alignment);
	}

	private async Task<bool> ProcessFrameAsync(ScreenFrame screenFrame, int runId)
	{
		if (_previous == null)
		{
			return AddFirstFrame(screenFrame);
		}
		if (AbortIfFrameGeometryChanged(screenFrame))
		{
			return false;
		}
		FrameAlignment alignment = await EstimateAlignmentAsync(screenFrame);
		if (!IsWheelPumpActive(runId))
		{
			return false;
		}
		if (!alignment.Aligned)
		{
			HandleAlignmentMiss(screenFrame);
			return false;
		}
		return ApplyAlignedFrame(screenFrame, alignment);
	}

	private bool AddFirstFrame(ScreenFrame screenFrame)
	{
		_accumulator.AddFirstFrame(screenFrame);
		_previous = screenFrame;
		_first = screenFrame;
		_rawFirst = screenFrame;
		if (_manualFixedColumns)
		{
			// 累积器用完整首帧（填充模式），配准用裁剪后的内容区。
			ScreenFrame cropped = FrameStitcher.CropColumnsWithPixels(
				screenFrame,
				_fixedColumnLeft,
				screenFrame.Width - _fixedColumnRight);
			_previous = cropped;
			_first = cropped;
			// 等第一帧实际移动后再缩小抓取范围，保留检查旧左右设置的机会。
			_fixedColumnsResolved = false;
		}
		TraceFrame("first", added: _accumulator.Rows);
		_referenceId = _frameId;
		UpdateHud();
		return true;
	}

	private bool AbortIfFrameGeometryChanged(ScreenFrame screenFrame)
	{
		if (_previous == null
			|| (screenFrame.Width == _previous.Width && screenFrame.Height == _previous.Height))
		{
			return false;
		}
		AbortForIncomplete(IncompleteOnGeometry);
		return true;
	}

	private FrameAlignment CheckFirstShift(ScreenFrame previous, ScreenFrame next, FrameAlignment alignment)
	{
		if (_pane != null || _accumulator.Segments != 1 || !alignment.Aligned || alignment.Dh == 0)
			return alignment;
		if (ScrollPane.IsLocalRepaint(previous, next, alignment.Dh, alignment.FixedTopRows, alignment.FixedBottomRows))
			return new FrameAlignment(true, 0, 0, 0);
		if (ScrollPane.HasConflictingText(previous, next, alignment.Dh))
		{
			if (_traceCapture) StartLog.Write($"session={_session} 重复布局中的文字冲突，拒绝位移 {alignment.Dh}");
			return default;
		}
		return alignment;
	}

	private FrameAlignment EstimateAlignment(ScreenFrame screenFrame)
	{
		if (_previous == null)
		{
			return new FrameAlignment(Aligned: true, Dh: 0, FixedTopRows: 0, FixedBottomRows: 0);
		}
		int hint = EffectiveAlignmentHint();
		FrameAlignment fast = EstimateAlignmentCore(
			_previous,
			screenFrame,
			_first,
			hint,
			wheel: false,
			_accumulator.Cursor);
		if (fast.Aligned || _pane != null)
		{
			return CheckFirstShift(_previous, screenFrame, fast);
		}
		(ScreenFrame alignPrev, ScreenFrame alignNext, ScreenFrame? alignFirst, _, _) =
			FrameStitcher.PrepareAlignmentPair(_previous, screenFrame, _first, hint);
		FrameAlignment alignment = EstimateAlignmentCore(
			alignPrev,
			alignNext,
			alignFirst,
			hint,
			wheel: false,
			_accumulator.Cursor);
		return CheckFirstShift(_previous, screenFrame, alignment.Aligned
			? alignment
			: TryAlignmentBands(alignPrev, alignNext, alignFirst, hint, wheel: false, _accumulator.Cursor));
	}

	private int EffectiveAlignmentHint()
	{
		if (_lastDh != 0 && _wheelDirectionHint != 0)
		{
			if (DateTime.UtcNow - _lastMovementUtc > HintLifetime)
			{
				return 0;
			}
			return Math.Abs(_lastDh) * _wheelDirectionHint;
		}
		if (_lastDh != 0)
		{
			return _lastDh;
		}
		if (_wheelDirectionHint != 0)
		{
			// 首次滚动还没有实测位移，但滚轮方向已知：给一个方向先验，
			// 避免周期内容（表格/卡片列表）在 ±N 多解时首帧无法配准。
			return _wheelDirectionHint * InitialDirectionHintRows;
		}
		return 0;
	}

	private FrameAlignment ValidateAlignment(
		ScreenFrame previous,
		ScreenFrame current,
		int dh,
		int fixedTop,
		int fixedBottom,
		ScreenFrame? first = null,
		int hint = 0)
	{
		if (!FrameStitcher.ValidateScrollShift(
			previous,
			current,
			dh,
			ref fixedTop,
			ref fixedBottom,
			first ?? _first,
			out string reason,
			hint, _manualFixedTop, _manualFixedBottom))
		{
			if (TraceAlignmentRejects || _traceCapture)
			{
				StartLog.Write($"session={_session} ref={_referenceId} hint={hint} 丢弃撕裂/错位帧 dh={dh}：{reason}");
			}
			else if (_alignmentRejectLogs < MaxAlignmentRejectLogs)
			{
				_alignmentRejectLogs++;
				StartLog.Write($"配准拒绝 dh={dh} hint={hint}：{reason}");
			}
			return default;
		}
		return new FrameAlignment(Aligned: true, dh, fixedTop, fixedBottom);
	}

	private async Task<FrameAlignment> EstimateAlignmentAsync(ScreenFrame screenFrame)
	{
		if (_previous == null)
		{
			return new FrameAlignment(Aligned: true, Dh: 0, FixedTopRows: 0, FixedBottomRows: 0);
		}
		ScreenFrame previous = _previous;
		// Avoid an extra thread-pool round trip for identical small frames.
		if (_pane != null && previous.Gray.Length <= 400000 && previous.Width == screenFrame.Width
			&& previous.Height == screenFrame.Height && previous.Gray.AsSpan().SequenceEqual(screenFrame.Gray))
			return new FrameAlignment(true, 0, _observedFixedTop, _observedFixedBottom);
		ScreenFrame? first = _first;
		int cursor = _accumulator.Cursor;
		int hint = EffectiveAlignmentHint();
		return await Task.Run(delegate
		{
			FrameAlignment fast = EstimateAlignmentCore(
				previous,
				screenFrame,
				first,
				hint,
				wheel: true,
				cursor);
			if (_pane != null || fast.Aligned
				&& !(screenFrame.Height >= 120 && screenFrame.Width >= 32 && Math.Abs(hint) >= screenFrame.Height * 3 / 4
					&& Math.Abs(fast.Dh) <= Math.Max(8, screenFrame.Height / 64)))
			{
				return CheckFirstShift(previous, screenFrame, fast);
			}
			(ScreenFrame alignPrev, ScreenFrame alignNext, ScreenFrame? alignFirst, _, _) =
				FrameStitcher.PrepareAlignmentPair(previous, screenFrame, first, hint);
			FrameAlignment alignment = EstimateAlignmentCore(
				alignPrev,
				alignNext,
				alignFirst,
				hint,
				wheel: true,
				cursor);
			FrameAlignment result = alignment.Aligned
				? alignment
				: TryAlignmentBands(alignPrev, alignNext, alignFirst, hint, wheel: true, cursor);
			if (result.Aligned && screenFrame.Height >= 120 && screenFrame.Width >= 32
				&& Math.Abs(hint) >= screenFrame.Height * 3 / 4
				&& Math.Abs(result.Dh) <= Math.Max(8, screenFrame.Height / 64))
			{
				if (TraceAlignmentRejects)
				{
					StartLog.Write($"拒绝跨度过大帧 hint={hint} dh={result.Dh}");
				}
				return default;
			}
			return CheckFirstShift(previous, screenFrame, result);
		});
	}

	private FrameAlignment EstimateAlignmentCore(
		ScreenFrame alignPrev,
		ScreenFrame alignNext,
		ScreenFrame? alignFirst,
		int hint,
		bool wheel,
		int cursor)
	{
		int dh;
		int fixedTop;
		int fixedBottom;
		if (ReferenceEquals(alignPrev, _previous) && alignPrev.Width == alignNext.Width && alignPrev.Height == alignNext.Height
			&& alignPrev.Gray.AsSpan().SequenceEqual(alignNext.Gray))
			return new FrameAlignment(true, 0, _observedFixedTop, _observedFixedBottom);
		if (_pane is { } pane && alignPrev.Width == pane.Width)
		{
			bool relative = pane.TryShift(alignPrev, alignNext, out dh);
			if (relative && (dh == 0 || (dh > 0 ? cursor == _accumulator.MaxCursor : cursor == _accumulator.MinCursor)))
				return new FrameAlignment(true, dh, pane.Top, pane.Bottom);
			if (_accumulator.TryRelocate(alignNext, relative ? cursor + dh : null, out dh))
			{
				if (_traceCapture) StartLog.Write($"session={_session} 历史正文定位 {cursor} → {cursor + dh}");
				return new FrameAlignment(true, dh, pane.Top, pane.Bottom);
			}
			// 已经识别了正文边界，不能用局部列带的相似度覆盖整屏核对失败的结果。
			return default;
		}
		if (alignPrev.Height < 120 || alignPrev.Width < 32)
		{
			if (FrameStitcher.TrySmallShift(alignPrev, alignNext, out dh))
				return new FrameAlignment(true, dh, 0, 0);
			if (alignPrev.Height < 24) return default;
		}
		if ((_manualFixedTop > 0 || _manualFixedBottom > 0) && _accumulator.Segments == 1
			&& FrameStitcher.TryExactTextShift(alignPrev, alignNext, 0, 0, out dh, out fixedTop, out fixedBottom))
			return new FrameAlignment(true, dh, fixedTop, fixedBottom);
		if (FrameStitcher.TryExactTextShift(alignPrev, alignNext, _manualFixedTop, _manualFixedBottom,
			out dh, out fixedTop, out fixedBottom))
			return new FrameAlignment(true, dh, fixedTop, fixedBottom);
		if (wheel
			&& hint != 0
			&& FrameStitcher.TryEstimateOffsetForWheel(
				alignPrev,
				alignNext,
				out dh,
				out double fastScore,
				out fixedTop,
				out fixedBottom,
				hint,
				WheelFastSearchRange(hint)))
		{
			if (dh == 0)
			{
				// 快路径已判定画面静止：必须按实测 0 位移处理。
				// 若用 hint 顶替，会在“滚动尚未绘制”的帧上重复追加已有内容。
				return new FrameAlignment(Aligned: true, Dh: 0, FixedTopRows: fixedTop, FixedBottomRows: fixedBottom);
			}
			// 速度变化时 hint 可能仍能通过宽松的接缝检查，只提交图像配准得到的候选。
			FrameAlignment fastAlignment = ValidateAlignment(alignPrev, alignNext, dh, fixedTop, fixedBottom, alignFirst, 0);
			if (fastAlignment.Aligned && fastScore <= WheelFastTrustScore)
			{
				return fastAlignment;
			}
			if (FrameStitcher.TryEstimateOffset(
				alignPrev,
				alignNext,
				out int visualDh,
				out double visualScore,
				out int visualTop,
				out int visualBottom,
				0))
			{
				FrameAlignment visualAlignment = ValidateAlignment(
					alignPrev,
					alignNext,
					visualDh,
					visualTop,
					visualBottom,
					alignFirst,
					0);
				if (visualAlignment.Aligned)
				{
					return visualAlignment;
				}
			}
			if (dh != 0
				&& FrameStitcher.TryEstimateOffset(
					alignPrev,
					alignNext,
					out int confirmedDh,
					out double confirmedScore,
					out int confirmedTop,
					out int confirmedBottom,
					hint))
			{
				FrameAlignment confirmedAlignment = ValidateAlignment(
					alignPrev,
					alignNext,
					confirmedDh,
					confirmedTop,
					confirmedBottom,
					alignFirst,
					hint);
				if (confirmedAlignment.Aligned
					&& (!fastAlignment.Aligned || confirmedScore <= fastScore + 0.5))
				{
					return confirmedAlignment;
				}
			}
			if (fastAlignment.Aligned)
			{
				return fastAlignment;
			}
		}
		if (FrameStitcher.TryEstimateOffset(alignPrev, alignNext, out dh, out double _, out fixedTop, out fixedBottom, hint))
		{
			FrameAlignment hintedAlignment = ValidateAlignment(alignPrev, alignNext, dh, fixedTop, fixedBottom, alignFirst, hint);
			if (hintedAlignment.Aligned)
			{
				return hintedAlignment;
			}
		}
		if (hint != 0
			&& FrameStitcher.TryEstimateOffset(alignPrev, alignNext, out dh, out double _, out fixedTop, out fixedBottom, 0))
		{
			FrameAlignment visualAlignment = ValidateAlignment(alignPrev, alignNext, dh, fixedTop, fixedBottom, alignFirst, 0);
			if (visualAlignment.Aligned)
			{
				return visualAlignment;
			}
		}
		if (alignFirst != null
			&& FrameStitcher.TryEstimateRelativeOffset(alignFirst, alignNext, cursor, out dh, out double _, out fixedTop, out fixedBottom))
		{
			return ValidateAlignment(alignPrev, alignNext, dh, fixedTop, fixedBottom, alignFirst, 0);
		}
		return default;
	}

	private FrameAlignment TryAlignmentBands(
		ScreenFrame alignPrev,
		ScreenFrame alignNext,
		ScreenFrame? alignFirst,
		int hint,
		bool wheel,
		int cursor)
	{
		int width = Math.Min(alignPrev.Width, alignNext.Width);
		foreach ((double leftFraction, double rightFraction) in FrameStitcher.CenterBands)
		{
			int left = (int)Math.Round(width * leftFraction);
			int right = (int)Math.Round(width * rightFraction);
			if (right - left < 360)
			{
				continue;
			}
			ScreenFrame bandPrev = FrameStitcher.CropColumns(alignPrev, left, right);
			ScreenFrame bandNext = FrameStitcher.CropColumns(alignNext, left, right);
			ScreenFrame? bandFirst = alignFirst == null
				? null
				: FrameStitcher.CropColumns(alignFirst, left, right);
			FrameAlignment alignment = EstimateAlignmentCore(bandPrev, bandNext, bandFirst, hint, wheel, cursor);
			if (alignment.Aligned)
			{
				if (TraceAlignmentRejects)
				{
					StartLog.Write($"中心列带 {left}..{right} 对齐 dh={alignment.Dh}");
				}
				return alignment;
			}
		}
		return default;
	}

	private static int WheelFastSearchRange(int hint)
	{
		return Math.Max(WheelScrollQueue.StandardWheelDelta * 3, Math.Abs(hint) * 4 + 120);
	}

	private bool ApplyAlignedFrame(ScreenFrame screenFrame, FrameAlignment alignment)
	{
		return ApplyAlignedFrame(screenFrame, alignment.Dh, alignment.FixedTopRows, alignment.FixedBottomRows);
	}

	private bool ApplyAlignedFrame(ScreenFrame screenFrame, int dh, int fixedTop, int fixedBottom)
	{
		if (_previous == null)
		{
			return AddFirstFrame(screenFrame);
		}
		if (dh == 0 && _accumulator.Segments == 1)
		{
			_missStreak = 0;
			return true;
		}
		if (_pane == null && dh != 0 && _fixedColumnsResolved && !_accumulator.TrimApplied && fixedTop == 0 && fixedBottom == 0)
		{
			// 滚动刚开始的第一帧，对齐常常还看不出固定栏（fixedTop/Bottom 都是 0）。
			// 这里用首帧和当前帧补测一次，避免固定栏被当成滚动内容永久拼进长图。
			ScreenFrame probeFirst = _first!;
			bool detected = FrameStitcher.TryDetectFixedRows(
				probeFirst,
				screenFrame,
				out int detectedTop,
				out int detectedBottom,
				out string detectedReason);
			if (detected) StartLog.Write($"固定行补测：{detectedReason} 顶/底={detectedTop}/{detectedBottom} 探针={probeFirst.Width}×{probeFirst.Height} 当前={screenFrame.Width}×{screenFrame.Height}");
			if (detected)
			{
				fixedTop = detectedTop;
				fixedBottom = detectedBottom;
			}
		}
		// 切换选区后，旧固定栏可能覆盖正文。只调整本次会话，必要时按新边界回放。
		void VerifyInset(ref int manual, ref int observed, ref int current, bool bottom)
		{
			if (manual == 0) return;
			int verified = FrameStitcher.CheckFixedBand(_previous, screenFrame, dh, manual, bottom);
			if (current > 0 && Math.Abs(current - manual) == 1 && verified == manual)
				verified = current;
			if (verified == manual) return;
			StartLog.Write($"检测到固定区域随正文滚动，本次修正{(bottom ? "底" : "顶")}部 {manual} → {verified}");
			manual = 0;
			observed = current = verified;
		}
		int previousTop = _observedFixedTop, previousBottom = _observedFixedBottom;
		VerifyInset(ref _manualFixedTop, ref _observedFixedTop, ref fixedTop, false);
		VerifyInset(ref _manualFixedBottom, ref _observedFixedBottom, ref fixedBottom, true);
		// 手动值只覆盖填了的方向（>0）；填 0 的方向继续用自动识别。
		// 之前这里把两个方向一起覆盖，导致「只填了顶部」时底部输入框不再被识别、当成内容拼进去。
		if (_manualFixedTop > 0)
		{
			fixedTop = _manualFixedTop;
		}
		if (_manualFixedBottom > 0)
		{
			fixedBottom = _manualFixedBottom;
		}
		fixedTop = Math.Max(_observedFixedTop, fixedTop);
		fixedBottom = Math.Max(_observedFixedBottom, fixedBottom);
		if (_pane != null)
		{
			fixedTop = _pane.Top;
			fixedBottom = _pane.Bottom;
		}
		int visibleContentRows = screenFrame.Height - Math.Max(0, fixedTop) - Math.Max(0, fixedBottom);
		if (visibleContentRows < 2)
		{
			fixedTop = previousTop;
			fixedBottom = previousBottom;
		}
		if (fixedTop != previousTop || fixedBottom != previousBottom)
		{
			if (_accumulator.Segments > 1 && !RebuildCaptureFrames(fixedTop, fixedBottom))
			{
				AbortForIncomplete("固定栏高度改变，无法连续拼接。请扩大选区或在托盘「固定区域」中指定高度后重试。");
				return false;
			}
			_accumulator.ApplyFixedInsets(fixedTop, fixedBottom);
			_observedFixedTop = fixedTop;
			_observedFixedBottom = fixedBottom;
		}
		int rowsBefore = _accumulator.Rows;
		int target = _accumulator.Cursor + dh;
		bool pushed = _accumulator.Push(screenFrame, dh, fixedTop, fixedBottom);
		if (_accumulator.GeometryChanged)
		{
			_skipped++;
			AbortForIncomplete(IncompleteOnGeometry);
			return false;
		}
		if (_accumulator.LimitReached)
		{
			_skipped++;
			TraceFrame("limit", dh, _accumulator.Rows - rowsBefore);
			// 尺寸上限是明确的截断：保存已确认的连续内容并醒目标注，而不是整单丢弃。
			_completionWarning = AppendWarning(_completionWarning, $"已达长图尺寸上限，仅保存已确认的 {_accumulator.Rows:N0} 行。请分段截图或提高像素上限。");
			StartLog.Write($"已达长图尺寸上限，保存已确认的 {_accumulator.Rows} 行。");
			_hud?.SetBusy("已达尺寸上限，正在保存已确认内容…");
			_finishSettlementVerified = true;
			FinishCapture();
			return false;
		}
		if (_accumulator.GapDetected)
		{
			_skipped++;
			TraceFrame("gap", dh);
			int missingRows = _accumulator.MissingRows;
			if (!_gapRecoveryPending
				&& _gapRecoveryAttempts < MaxGapRecoveryAttempts
				&& missingRows > 0
				&& missingRows < _accumulator.Height)
			{
				_gapRecoveryPending = true;
				StartLog.Write($"检测到漏抓 {missingRows} 行，准备自动回滚补齐。");
				return false;
			}
			AbortForIncomplete(BuildGapMessage());
			return false;
		}
		if (_accumulator.Cursor != target)
		{
			HandleAlignmentMiss();
			return false;
		}
		_missStreak = 0;
		if (pushed)
		{
			_history.Record(screenFrame, target, _fixedColumnLeft);
			if (_fixedColumnLeft > 0 && _fixedColumnRight > 0) _fixedColumnsResolved = true;
		}
		_hud?.SetTitle(_finishAfterWheelQueue ? "正在确认最终画面…" : CaptureHud.ReadyTitle);
		if (dh != 0)
		{
			// 微小位移帧（延迟绘制/零进展）不作为后续帧的位移提示，
			// 否则 hint 会被拉成 1～2 行，跨度校验形同虚设，错误帧会被连续接受。
			if (Math.Abs(dh) >= MinHintShiftRows)
			{
				_lastDh = dh;
			}
			_lastMovementUtc = DateTime.UtcNow;
		}
		if (dh != 0 && _alignmentAcceptLogs < MaxAlignmentAcceptLogs)
		{
			_alignmentAcceptLogs++;
			double repeat = FrameStitcher.MeasureSeamRepeat(_previous, screenFrame, dh);
			string action = pushed ? "新增内容" : "回到已覆盖区域";
			StartLog.Write($"{action} dh={dh} 位置={target} 范围=[{_accumulator.MinCursor},{_accumulator.MaxCursor}] 接缝重复度={repeat:F1} 固定顶底={fixedTop}/{fixedBottom}");
		}
		TraceFrame(pushed ? "extended" : dh == 0 ? "stationary" : "revisited", dh, _accumulator.Rows - rowsBefore);
		_referenceId = _frameId;
		_previous = screenFrame;
		UpdateHud();
		AdjustTimer(moved: dh != 0 && pushed);
		return true;
	}

	private ScreenFrame ApplyFixedColumns(ScreenFrame screenFrame)
	{
		if (_rawFirst == null || screenFrame.Width != _rawFirst.Width || screenFrame.Height != _rawFirst.Height)
			return screenFrame;
		if (!_fixedColumnsResolved && _accumulator.Segments == 1 && _fixedColumnLeft + _fixedColumnRight == 0
			&& ScrollPane.Detect(_rawFirst, screenFrame) is { } pane)
		{
			_pane = pane;
			_fixedColumnLeft = pane.Left;
			_fixedColumnRight = pane.Right;
			_fixedColumnsResolved = true;
			_manualFixedTop = _manualFixedBottom = 0;
			_accumulator.ExtendColumnFill(pane.Left, pane.Right);
			_accumulator.SetScrollPane(pane);
			_first = _previous = FrameStitcher.CropColumnsWithPixels(_rawFirst, pane.Left, screenFrame.Width - pane.Right);
			if (pane.Left + pane.Right + pane.DividerWidth > 0)
				_fixedColumnsMessage = $"固定面板只显示一次（左 {pane.Left} px、右 {pane.Right} px、中间 {pane.DividerWidth} px）。";
			StartLog.Write($"滚动区域已核对：{pane}");
		}
		if (_manualFixedColumns && !_fixedColumnsResolved && _accumulator.Segments == 1)
			CheckManualColumns(screenFrame);
		if (!_fixedColumnsResolved && screenFrame.Width >= 120 && screenFrame.Height >= 120)
		{
			_fixedColumnProbeAttempts++;
			// 慢滚时保持探测。长会话降低频率，避免每次采样都扫描全宽。
			if (_accumulator.Segments <= 12 || _fixedColumnProbeAttempts <= 16 || _fixedColumnProbeAttempts % 6 == 0)
				ProbeFixedColumns(screenFrame);
		}
		return FrameStitcher.CropColumnsWithPixels(screenFrame, _fixedColumnLeft, screenFrame.Width - _fixedColumnRight);
	}

	private void CheckManualColumns(ScreenFrame frame)
	{
		ScreenFrame first = _rawFirst!;
		int w = first.Width, h = first.Height;
		bool HasChangingContent(int start, int end)
		{
			// 不把窄滚动条的滑块或局部光标闪烁当作正文。
			if (end - start < 24) return false;
			int firstRow = -1, rows = 0;
			for (int y = 0; y < h; y += Math.Max(1, h / 240))
			{
				int changes = 0;
				for (int x = start; x < end; x += 2)
					if (Math.Abs(first.Gray[y * w + x] - frame.Gray[y * w + x]) > 12 && ++changes >= 6) break;
				if (changes < 6) continue;
				if (firstRow == -1) firstRow = y;
				if (++rows >= 6 && y - firstRow >= h / 6) return true;
			}
			return false;
		}

		int left = HasChangingContent(0, _fixedColumnLeft) ? 0 : _fixedColumnLeft;
		int right = HasChangingContent(w - _fixedColumnRight, w) ? 0 : _fixedColumnRight;
		if (left == _fixedColumnLeft && right == _fixedColumnRight) return;
		StartLog.Write($"旧侧栏包含变化内容，本次调整左右固定区域为 {left}/{right}。");
		_fixedColumnLeft = left;
		_fixedColumnRight = right;
		_manualFixedColumns = left + right > 0;
		_fixedColumnsMessage = _manualFixedColumns ? $"左右固定区域（左 {left} px、右 {right} px）仅保留首屏。" : null;
		_accumulator = new ScrollAccumulator(_settings.TrimFixedBars, _settings.MaxPixels);
		if (_manualFixedColumns) _accumulator.SetColumnFill(left, right);
		_accumulator.AddFirstFrame(first);
		_first = _previous = FrameStitcher.CropColumnsWithPixels(first, left, w - right);
	}

	private void ProbeFixedColumns(ScreenFrame frame)
	{
		if (_rawFirst == null || _first == null || _previous == null) return;
		int top = Math.Max(_manualFixedTop, _observedFixedTop);
		int bottom = Math.Max(_manualFixedBottom, _observedFixedBottom);
		if (!FrameStitcher.TryDetectFixedColumns(_rawFirst, frame, out int left, out int right, out string reason, out bool sparse, top, bottom))
		{
			if (_fixedColumnProbeAttempts <= 4)
				StartLog.Write($"固定列未命中：{reason} 选区={frame.Width}×{frame.Height} 顶底={top}/{bottom}");
			return;
		}
		if (sparse)
		{
			if (_panelCandidate is not { } last || last.Left != left || last.Right != right)
			{
				_panelCandidate = (left, right, _accumulator.Cursor);
				return;
			}
			if (last.Cursor == _accumulator.Cursor) return;
		}
		else
		{
			FrameStitcher.RefineFixedColumnEdges(_rawFirst, frame, ref left, ref right, top, bottom);
		}
		if (_fixedColumnLeft > 0) left = _fixedColumnLeft;
		if (_fixedColumnRight > 0) right = _fixedColumnRight;
		if (left + right <= _fixedColumnLeft + _fixedColumnRight || frame.Width - left - right < 32) return;
		// 保留当前参考帧和绝对位置，尤其是刚刚回滚至已覆盖区时。
		int from = left - _fixedColumnLeft;
		int to = _previous.Width - (right - _fixedColumnRight);
		var first = FrameStitcher.CropColumnsWithPixels(_rawFirst, left, frame.Width - right);
		var previous = _previous == _first ? first : FrameStitcher.CropColumnsWithPixels(_previous, from, to);
		_accumulator.ExtendColumnFill(left, right);
		_first = first;
		_previous = previous;
		_fixedColumnLeft = left;
		_fixedColumnRight = right;
		_fixedColumnsResolved = true;
		_fixedColumnsMessage = $"左右固定区域（左 {left} px、右 {right} px）仅保留首屏，其余行对应区域留白。";
		StartLog.Write(_fixedColumnsMessage);
	}

	private bool HandleAlignmentMiss(ScreenFrame? screenFrame = null, bool ignoreDynamicOnly = false)
	{
		TraceFrame("unaligned");
		_skipped++;
		if (screenFrame != null
			&& _previous != null
			&& FrameStitcher.IsNearlyStatic(_previous, screenFrame, out double _))
		{
			_missStreak = 0;
			UpdateHud();
			AdjustTimer(moved: false);
			return false;
		}
		_missStreak++;
		if (_missStreak < MaxMissesBeforeIncomplete)
		{
			_hud?.SetTitle(AlignmentWarning);
			UpdateHud();
			AdjustTimer(moved: false);
			return false;
		}
		_accumulator.MarkIncomplete();
		AbortForIncomplete(IncompleteOnMiss);
		return true;
	}

	private void AbortForIncomplete(string message)
	{
		if (_incompleteMessage != null)
		{
			return;
		}
		bool finishRequested = _finishAfterWheelQueue && _accumulator.HasContent;
		_incompleteMessage = message;
		_accumulator.MarkIncomplete();
		ResetWheelQueueState();
		_timer.Stop();
		UninstallMouseHook();
		_capturing = false;
		CloseGuide();
		UpdateHud();
		_hud?.SetIncomplete(message, _accumulator.Rows);
		StartLog.Write("截图内容不完整：" + message);
		StartLog.Write($"失败上下文：hint={EffectiveAlignmentHint()} lastDh={_lastDh} miss={_missStreak} 选区={_accumulator.Width}x{_accumulator.Height} 已抓行={_accumulator.Rows} 光标={_accumulator.Cursor} 上限={_accumulator.LimitReached}");
		if (finishRequested) FinishCapture();
	}

	private string BuildGapMessage()
	{
		if (_accumulator.MissingRows <= 0)
		{
			return IncompleteOnGap;
		}
		return $"画面跨度超出可拼接范围，约漏抓 {_accumulator.MissingRows} 行内容；请扩大选区或取消后重试。";
	}

	private string BuildCurrentIncompleteMessage()
	{
		if (_incompleteMessage != null)
		{
			return _incompleteMessage;
		}
		return _accumulator.LimitReached ? BuildLimitMessage() : BuildGapMessage();
	}

	private string BuildLimitMessage()
	{
		if (!_accumulator.HasContent)
		{
			return IncompleteOnLimit;
		}
		return $"已达长图尺寸上限（当前选区宽 {_accumulator.Width} 像素，最多约 {_accumulator.RowLimitForMessage:N0} 行）；继续滚动会丢失后续内容，本次未保存长图。请提高上限、缩小选区或分段截图后重试。";
	}

	private bool TryRealignToFirst(ScreenFrame frame, out int dh, out int fixedTop, out int fixedBottom)
	{
		if (_first == null)
		{
			dh = 0;
			fixedTop = 0;
			fixedBottom = 0;
			return false;
		}
		return FrameStitcher.TryEstimateRelativeOffset(_first, frame, _accumulator.Cursor, out dh, out _, out fixedTop, out fixedBottom);
	}

	private void AdjustTimer(bool moved)
	{
		if (!_settings.AdaptiveCapture)
		{
			SetTimerInterval(_settings.CompatibilityIntervalMs);
			return;
		}
		bool wheelActive = DateTime.UtcNow.Ticks < Interlocked.Read(ref _wheelBoostUntilTicks);
		bool recentlyMoved = DateTime.UtcNow - _lastMovementUtc < TimeSpan.FromMilliseconds(700);
		SetTimerInterval(moved || wheelActive || recentlyMoved ? ActiveCaptureIntervalMs : IdleCaptureIntervalMs);
	}

	private void SetTimerInterval(int interval)
	{
		interval = Math.Clamp(interval, 50, 1000);
		if (_timer.Interval == interval)
		{
			return;
		}
		bool running = _timer.Enabled;
		_timer.Stop();
		_timer.Interval = interval;
		if (running)
		{
			_timer.Start();
		}
	}

	// 自动识别不可靠时，用户可以在设置里直接填固定区域的像素。
	// 在抓首帧之前应用：左右列立刻进入填充模式，顶部/底部高度在后续每帧使用。
	private void ApplyManualFixedRegions()
	{
		int left = Math.Max(0, _settings.FixedLeft);
		int right = Math.Max(0, _settings.FixedRight);
		_manualFixedTop = Math.Max(0, _settings.FixedTop);
		_manualFixedBottom = Math.Max(0, _settings.FixedBottom);
		// 旧选区保存的像素值未必适合新窗口。仅对本次选区中放不下的方向改用自动识别。
		if (left + right > 0 && _selection.Width - left - right < 32)
		{
			StartLog.Write($"选区宽 {_selection.Width}，本次忽略固定左右 {left}/{right}，改用自动识别。");
			left = right = 0;
		}
		if (_manualFixedTop + _manualFixedBottom > 0 && _selection.Height - _manualFixedTop - _manualFixedBottom < 120)
		{
			StartLog.Write($"选区高 {_selection.Height}，本次忽略固定顶底 {_manualFixedTop}/{_manualFixedBottom}，改用自动识别。");
			_manualFixedTop = _manualFixedBottom = 0;
		}
		if (left > 0 || right > 0)
		{
			_accumulator.SetColumnFill(left, right);
			_manualFixedColumns = true;
			_fixedColumnLeft = left;
			_fixedColumnRight = right;
			_fixedColumnsMessage = $"已按设置固定左右区域（左 {left} px、右 {right} px）：长图顶部保留完整一屏（含固定区域），其余部分只拼接滚动内容。";
			StartLog.Write(_fixedColumnsMessage);
		}
		if (_manualFixedTop > 0 || _manualFixedBottom > 0)
		{
			StartLog.Write($"已按设置固定顶/底区域（顶 {_manualFixedTop} px、底 {_manualFixedBottom} px）。");
		}
	}

	private bool RebuildCaptureFrames(int fixedTop, int fixedBottom)
	{
		if (_rawFirst == null) return false;
		var rebuilt = new ScrollAccumulator(_settings.TrimFixedBars, _settings.MaxPixels);
		if (_fixedColumnLeft + _fixedColumnRight > 0)
			rebuilt.SetColumnFill(_fixedColumnLeft, _fixedColumnRight);
		rebuilt.AddFirstFrame(_rawFirst);
		rebuilt.ApplyFixedInsets(fixedTop, fixedBottom);
		bool ok = _history.TryReplay(rebuilt, _accumulator, _fixedColumnLeft, _fixedColumnRight);
		StartLog.Write($"session={_session} 固定行重建 顶/底={fixedTop}/{fixedBottom} 帧={_history.Count} 范围=[{_accumulator.MinCursor},{_accumulator.MaxCursor}]→[{rebuilt.MinCursor},{rebuilt.MaxCursor}] 位置={rebuilt.Cursor} 成功={ok}");
		if (ok) _accumulator = rebuilt;
		return ok;
	}

	private void UpdateHud()
	{
		long remainingRows = _accumulator.HasContent ? _accumulator.RemainingRows : long.MaxValue;
		_hud?.UpdateStatus(_accumulator.Segments, _accumulator.Rows, _skipped, _accumulator.LimitReached, remainingRows);
	}

	public async void FinishCapture()
	{
		// 尺寸截断由提交帧的代码同步触发，此时采集循环尚未退出，不能再等待该循环。
		if (_finishStarted || (_finishAfterWheelQueue && !_accumulator.LimitReached))
		{
			return;
		}
		if (_nativeWheelCaptureRunning && !_accumulator.LimitReached)
		{
			_finishAfterWheelQueue = true;
			_timer.Stop();
			_hud?.SetTitle("正在确认最终画面…");
			return;
		}
		if ((_wheelPumpRunning || _wheelQueue.Count > 0) && !_accumulator.LimitReached)
		{
			_finishAfterWheelQueue = true;
			_timer.Stop();
			_hud?.SetTitle("正在补齐排队滚动…");
			if (!_wheelPumpRunning)
			{
				QueueWheelPump();
			}
			return;
		}
		if (_capturing
			&& _incompleteMessage == null
			&& !_accumulator.GapDetected
			&& !_accumulator.LimitReached
			&& !_finishSettlementVerified)
		{
			_finishAfterWheelQueue = true;
			_timer.Stop();
			_hud?.SetTitle("正在确认最终画面…");
			if (Interlocked.Read(ref _lastWheelInputTicks) > 0)
			{
				if (!QueueNativeWheelCapture())
				{
					QueueWheelPump();
				}
			}
			else
			{
				QueueWheelPump();
			}
			return;
		}
		_finishSettlementVerified = false;
		_finishStarted = true;
		ResetWheelQueueState();
		UninstallMouseHook();
		_timer.Stop();
		CloseGuide();
		if (_missStreak > 0 && _incompleteMessage == null && !_accumulator.LimitReached)
		{
			if (_accumulator.HasContent && !_accumulator.GapDetected && !_accumulator.LimitReached)
			{
				_completionWarning = $"最后一屏未能对准，仅保存已确认的 {_accumulator.Rows:N0} 行。请扩大选区或减慢滚动速度后重试。";
				StartLog.Write("结束前最后一屏未能确认，按已确认内容保存。");
				_missStreak = 0;
			}
			else
			{
				_incompleteMessage = IncompleteOnUnresolvedMiss;
				_accumulator.MarkIncomplete();
				StartLog.Write("结束前仍未确认拼接位置，且没有可保存的连续内容。");
			}
		}
		if (_incompleteMessage != null || _accumulator.GapDetected)
		{
			if (!_accumulator.HasContent || SuppressOutputForTest)
			{
				Complete(CaptureResult.Failed(BuildCurrentIncompleteMessage(), _accumulator.LimitReached));
				Close();
				return;
			}
			_completionWarning = $"滚动中断，仅保存已确认的 {_accumulator.Rows:N0} 行。";
		}
		else if (!_capturing)
		{
			Complete(CaptureResult.Cancelled());
			Close();
			return;
		}
		_capturing = false;
		if (SuppressOutputForTest || !_accumulator.HasContent)
		{
			Complete(CaptureResult.Cancelled(_accumulator.LimitReached));
			Close();
			return;
		}
		_history.Clear();
		bool partial = _accumulator.LimitReached || !string.IsNullOrEmpty(_completionWarning);
		_hud?.SetBusy(partial ? "正在保存已确认的部分…" : "正在导出长图…");
		Bitmap? bitmap = null;
		try
		{
			bitmap = await Task.Run(() => _accumulator.BuildBitmap());
			string? path = null;
			string? warning = null;
			(bitmap, path, warning) = await Task.Run(() =>
			{
				string folder = CaptureStorage.ResolveOutputFolder(_settings, out string? folderWarning);
				string saved = CaptureStorage.Save(bitmap, _settings, DateTime.Now, folder, partial);
				return (bitmap, saved, folderWarning);
			});
			bool copied = false;
			if (_settings.AutoCopy)
			{
				try
				{
					Clipboard.SetImage(bitmap);
					copied = true;
				}
				catch (Exception ex)
				{
					warning = AppendWarning(warning, "复制到剪贴板失败：" + ex.Message);
					StartLog.Write("复制到剪贴板失败：" + ex);
				}
			}
			bool opened = false;
			if (_settings.AutoOpen && path != null)
			{
				opened = TryOpen(path);
				if (!opened)
				{
					warning = AppendWarning(warning, "自动打开图片失败，请从保存目录手动打开。");
				}
			}
			if (!string.IsNullOrEmpty(_completionWarning))
			{
				warning = AppendWarning(warning, _completionWarning);
			}
			if (!string.IsNullOrEmpty(_fixedColumnsMessage))
			{
				warning = AppendWarning(warning, _fixedColumnsMessage);
			}
			var status = partial ? CaptureResultStatus.Partial : CaptureResultStatus.Completed;
			CaptureResult result = new CaptureResult(status, path, path != null, copied, _accumulator.LimitReached, opened, warning);
			StartLog.Write($"已保存：状态={status} 段={_accumulator.Segments} 行={_accumulator.Rows} 拒绝={_alignmentRejectLogs} 接受诊断={_alignmentAcceptLogs} 固定裁剪={_fixedColumnLeft}/{_fixedColumnRight} 原因={_completionWarning}");
			Complete(result);
			Close();
		}
		catch (Exception ex)
		{
			StartLog.Write("导出失败：" + ex);
			Complete(CaptureResult.Failed("导出失败：" + ex.Message, _accumulator.LimitReached));
			Close();
		}
		finally
		{
			bitmap?.Dispose();
		}
	}

	private static string? AppendWarning(string? existing, string message)
	{
		if (string.IsNullOrEmpty(existing))
		{
			return message;
		}
		return existing + " " + message;
	}

	private static bool TryOpen(string path)
	{
		return SystemFileOpener.TryOpen(path);
	}

	private void CancelCapture()
	{
		if (_finishStarted)
		{
			return;
		}
		if (!_accumulator.HasContent && (_incompleteMessage != null || _accumulator.GapDetected || _accumulator.LimitReached))
		{
			FinishCapture();
			return;
		}
		_finishStarted = true;
		ResetWheelQueueState();
		UninstallMouseHook();
		_timer.Stop();
		_capturing = false;
		CloseGuide();
		Complete(CaptureResult.Cancelled(_accumulator.LimitReached));
		Close();
	}

	private void Complete(CaptureResult result)
	{
		if (_resultRaised)
		{
			return;
		}
		_resultRaised = true;
		if (_traceCapture)
			StartLog.Write($"session={_session} status={result.Status} size={_accumulator.Width}x{_accumulator.Rows} gap={_accumulator.GapDetected} limit={result.LimitReached}");
		try
		{
			CaptureFinished?.Invoke(this, result);
		}
		catch (Exception ex)
		{
			StartLog.Write("处理截图结果时发生异常：" + ex);
		}
	}

	protected override void OnKeyDown(KeyEventArgs e)
	{
		if (e.KeyCode == Keys.Escape)
		{
			e.Handled = true;
			if (_capturing || _accumulator.HasContent)
			{
				CancelCapture();
			}
			else
			{
				FinishCapture();
			}
			return;
		}
		if (e.KeyCode == Keys.Return && (_capturing || _accumulator.HasContent))
		{
			e.Handled = true;
			FinishCapture();
			return;
		}
		base.OnKeyDown(e);
	}

	protected override void OnFormClosed(FormClosedEventArgs e)
	{
		ResetWheelQueueState();
		UninstallMouseHook();
		_timer.Stop();
		_timer.Dispose();
		_nativeFramePool.Clear();
		CloseGuide();
		CloseHud();
		if (!_resultRaised)
		{
			if (_incompleteMessage != null || _accumulator.GapDetected || _accumulator.LimitReached)
			{
				Complete(CaptureResult.Failed(BuildCurrentIncompleteMessage(), _accumulator.LimitReached));
			}
			else
			{
				Complete(CaptureResult.Cancelled(_accumulator.LimitReached));
			}
		}
		base.OnFormClosed(e);
	}
}
