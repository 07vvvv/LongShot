using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LongShot;

public sealed class SettingsForm : HotkeyHostForm
{
	private enum StatusKind
	{
		Ok,
		Warn,
		Error
	}

	private sealed class ModifierToggle : PillButton
	{
		public HotkeyModifiers Modifier { get; }

		public bool IsOn { get; private set; }

		public ModifierToggle(HotkeyModifiers modifier, string text)
		{
			Modifier = modifier;
			Text = text;
			Size = new Size(50, 32);
			Font = AppleTheme.SmallFont;
			CornerRadius = 8;
			AccessibleRole = AccessibleRole.CheckButton;
			AccessibleName = text + " 修饰键";
			Apply(on: false);
			Click += (object? _, EventArgs _) => Apply(!IsOn);
		}

		public void Apply(bool on)
		{
			IsOn = on;
			FillColor = (on ? AppleTheme.Ink : AppleTheme.Card);
			HoverColor = (on ? Color.FromArgb(51, 51, 51) : AppleTheme.Field);
			PressedColor = (on ? Color.Black : AppleTheme.Line);
			TextColor = (on ? Color.White : AppleTheme.Ink);
			BorderColor = (on ? Color.Transparent : AppleTheme.Line);
			AccessibleDescription = on ? "已启用" : "未启用";
			Invalidate();
		}
	}

	private static readonly Color OkInk = Color.FromArgb(52, 101, 56);

	private static readonly Color WarnInk = Color.FromArgb(149, 100, 0);

	private static readonly Color ErrorInk = Color.FromArgb(159, 47, 45);

	private readonly AppSettings _settings;

	private readonly ModifierToggle _tglCtrl = new ModifierToggle(HotkeyModifiers.Control, "Ctrl");

	private readonly ModifierToggle _tglAlt = new ModifierToggle(HotkeyModifiers.Alt, "Alt");

	private readonly ModifierToggle _tglShift = new ModifierToggle(HotkeyModifiers.Shift, "Shift");

	private readonly ModifierToggle _tglWin = new ModifierToggle(HotkeyModifiers.Win, "Win");

	private readonly TextBox _txtKey = new TextBox();

	private readonly Label _lblStatus = new Label();

	private readonly PillButton _btnClear = new PillButton();

	private readonly PillButton _btnApply = new PillButton();

	private readonly PillButton _btnCaptureNow = new PillButton();

	private readonly PillButton _btnSaveSettings = new PillButton();

	private readonly SegmentedControl _segments = new SegmentedControl("通用", "高级");

	private readonly Panel _contentHost = new Panel();

	private readonly Control?[] _pages = new Control?[2];

	private readonly SwitchCheckBox _chkAutoCopy = new SwitchCheckBox();

	private readonly SwitchCheckBox _chkAutoOpen = new SwitchCheckBox();

	private readonly SwitchCheckBox _chkTrimFixedBars = new SwitchCheckBox();

	private readonly SwitchCheckBox _chkAdaptive = new SwitchCheckBox();

	private readonly SwitchCheckBox _chkExcludeHud = new SwitchCheckBox();

	private readonly SwitchCheckBox _chkCloseToTray = new SwitchCheckBox();

	private readonly SwitchCheckBox _chkTrayNotifications = new SwitchCheckBox();

	private readonly TextBox _txtFolder = new TextBox();

	private readonly TextBox _txtPrefix = new TextBox();

	private readonly ComboBox _cmbFormat = new ComboBox();

	private readonly NumericUpDown _numQuality = new NumericUpDown();

	private readonly NumericUpDown _numMegapixels = new NumericUpDown();

	private readonly NotifyIcon _trayIcon = new NotifyIcon();

	private readonly ContextMenuStrip _trayMenu = new ContextMenuStrip();

	private readonly ToolStripMenuItem _mnuCapture = new ToolStripMenuItem();

	private readonly ToolStripMenuItem _mnuPause = new ToolStripMenuItem();

	private readonly ToolStripMenuItem _mnuOpenLast = new ToolStripMenuItem();

	private readonly Timer _confirmTimer = new Timer
	{
		Interval = 5000
	};

	private bool _startupUiPending;

	private TaskCompletionSource<bool>? _confirm;

	private bool _cancelPendingHotkeyCommit;

	private RegionSelectorForm? _capture;

	private HotkeySpec? _pausedSpec;

	private Keys _key;

	private string? _lastFilePath;

	private bool _allowExit;

	private bool _trayHintShown;

	private bool _trayReady;

	private bool _buildingPage;

	private bool _minimumSizeApplied;

	private int _selectedPage;

	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	internal bool SuppressTrayForTest { get; set; }

#if DEBUG
	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	internal bool SuppressActivationForTest { get; set; }

	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	internal bool SuppressHotkeyRegistrationForTest { get; set; }
#endif

	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	internal AppSettings CurrentSettings => _settings.Clone();

	internal SegmentedControl SegmentsForTest => _segments;

	internal int PageCountForTest => _pages.Length;

	internal string SelectedPageNameForTest => _segments.SelectedIndex == 0 ? "通用" : "高级";

	internal bool CurrentPageHasScrollbarsForTest => _pages[_selectedPage] is ScrollableControl page
		&& (page.HorizontalScroll.Visible || page.VerticalScroll.Visible);

	internal Rectangle SaveButtonScreenBoundsForTest => _btnSaveSettings.RectangleToScreen(_btnSaveSettings.ClientRectangle);

	internal Rectangle CaptureButtonScreenBoundsForTest => _btnCaptureNow.RectangleToScreen(_btnCaptureNow.ClientRectangle);

	internal nint SaveButtonHandleForTest => _btnSaveSettings.Handle;

	internal nint CaptureButtonHandleForTest => _btnCaptureNow.Handle;

#if DEBUG
	internal AppSettings CheckFixedSettingsForTest(AppSettings next)
	{
		CopySettingsFrom(next);
		return ReadSettingsFromControls();
	}
#endif

	internal void BuildAllTabsForTest()
	{
		EnsureAllTabsBuilt();
	}

	internal void SelectPageForTest(int index)
	{
		SelectPage(index);
	}

	public SettingsForm()
	{
#if DEBUG
		Stopwatch startupClock = Stopwatch.StartNew();
#endif
		_settings = AppSettings.Load();
#if DEBUG
		StartLog.Write($"STARTUP 设置 {startupClock.ElapsedMilliseconds}ms");
#endif
		Text = "LongShot";
		FormBorderStyle = FormBorderStyle.Sizable;
		MaximizeBox = true;
		MinimizeBox = true;
		ShowIcon = true;
		Icon = AppIcon.Value;
		StartPosition = FormStartPosition.CenterScreen;
		ClientSize = new Size(660, 440);
		MinimumSize = new Size(640, 420);
		BackColor = AppleTheme.Canvas;
		Font = AppleTheme.BodyFont;
		AutoScaleMode = AutoScaleMode.Dpi;
		KeyPreview = true;
		SuspendLayout();
		try
		{
			BuildLayout();
		}
		finally
		{
			ResumeLayout(performLayout: true);
		}
#if DEBUG
		StartLog.Write($"STARTUP 布局 {startupClock.ElapsedMilliseconds}ms");
#endif
		_txtKey.KeyDown += OnKeyDownCapture;
		_btnApply.Click += OnApplyClick;
		_btnClear.Click += OnClearClick;
		_confirmTimer.Tick += OnConfirmTimeout;
		ActiveControl = null;
		Resize += (object? _, EventArgs _) =>
		{
			if (WindowState == FormWindowState.Minimized && _settings.CloseToTray && !SuppressTrayForTest)
			{
				Hide();
				ShowTrayHint("LongShot 已最小化到托盘，热键仍可使用。");
			}
		};
	}

	private void BuildLayout()
	{
		_segments.AccessibleName = "LongShot 设置分类";
		_segments.Size = new Size(200, 34);
		_segments.Location = new Point((ClientSize.Width - _segments.Width) / 2, 16);
		_segments.Anchor = AnchorStyles.Top;
		_segments.SelectedIndexChanged += (object? _, EventArgs _) =>
		{
			if (_selectedPage != _segments.SelectedIndex)
			{
				SelectPage(_segments.SelectedIndex);
			}
		};

		Panel top = new Panel
		{
			Dock = DockStyle.Top,
			Height = 58,
			BackColor = AppleTheme.Canvas
		};
		top.Controls.Add(_segments);
		top.Resize += (object? _, EventArgs _) =>
		{
			_segments.Left = Math.Max(12, (top.ClientSize.Width - _segments.Width) / 2);
		};

		_contentHost.Dock = DockStyle.Fill;
		_contentHost.Padding = new Padding(24, 2, 24, 12);
		_contentHost.BackColor = AppleTheme.Canvas;

		Panel footer = new Panel
		{
			Dock = DockStyle.Bottom,
			Height = 64,
			Padding = new Padding(24, 10, 24, 10),
			BackColor = AppleTheme.Canvas
		};
		Panel footerLine = new Panel
		{
			Dock = DockStyle.Top,
			Height = 1,
			BackColor = AppleTheme.Line
		};
		_lblStatus.Font = AppleTheme.SmallFont;
		_lblStatus.ForeColor = AppleTheme.Secondary;
		_lblStatus.AutoSize = false;
		_lblStatus.AutoEllipsis = true;
		_lblStatus.BackColor = Color.Transparent;
		_lblStatus.Location = new Point(24, 24);
		_lblStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
		_lblStatus.Size = new Size(ClientSize.Width - 240, 20);
		_lblStatus.AccessibleName = "状态信息";
		StylePrimary(_btnSaveSettings, "保存");
		_btnSaveSettings.Size = new Size(84, 34);
		_btnSaveSettings.Location = new Point(footer.Width - 108, 15);
		_btnSaveSettings.Anchor = AnchorStyles.Top | AnchorStyles.Right;
		_btnSaveSettings.Click += (object? _, EventArgs _) => SaveSettingsFromControls(showConfirmation: true);
		StyleSecondary(_btnCaptureNow, "截图");
		_btnCaptureNow.Size = new Size(76, 34);
		_btnCaptureNow.Location = new Point(footer.Width - 192, 15);
		_btnCaptureNow.Anchor = AnchorStyles.Top | AnchorStyles.Right;
		_btnCaptureNow.Click += (object? _, EventArgs _) => StartCapture();
		footer.Controls.Add(footerLine);
		footer.Controls.Add(_lblStatus);
		footer.Controls.Add(_btnCaptureNow);
		footer.Controls.Add(_btnSaveSettings);
		footer.Resize += (object? _, EventArgs _) =>
		{
			_lblStatus.Width = Math.Max(100, footer.ClientSize.Width - 240);
			_btnSaveSettings.Left = Math.Max(8, footer.ClientSize.Width - 108);
			_btnCaptureNow.Left = Math.Max(8, footer.ClientSize.Width - 192);
		};
		Controls.Add(_contentHost);
		Controls.Add(footer);
		Controls.Add(top);
		AcceptButton = null;
		_lblStatus.Text = "正在就绪…";
	}

	private Control BuildCommonPage()
	{
		RoundedPanel card = CreateCard();
		CardTable table = CreateCardTable(3);
		table.Controls.Add(CreateStackedRow("快捷键", null, BuildCompactHotkeyRow()), 0, 0);
		table.Controls.Add(CreateStackedRow("保存位置", null, BuildFolderRow()), 0, 1);
		table.Controls.Add(CreateToggleGroupRow("完成后", (_chkAutoCopy, "复制到剪贴板"), (_chkAutoOpen, "用系统看图程序打开")), 0, 2);
		card.Controls.Add(table);
		PopulateCommonSettings();
		return card;
	}

	private Control BuildCompactAdvancedPage()
	{
		RoundedPanel card = CreateCard();
		CardTable table = CreateCardTable(4);
		table.Controls.Add(CreateToggleGroupRow("拼接", null, (_chkTrimFixedBars, "去除固定栏"), (_chkAdaptive, "自适应抓帧"), (_chkExcludeHud, "隐藏浮层")), 0, 0);
		table.Controls.Add(CreateStackedRow("输出", null, BuildFormatRow()), 0, 1);
		table.Controls.Add(CreateToggleGroupRow("托盘", (_chkCloseToTray, "关闭后驻留"), (_chkTrayNotifications, "显示完成通知")), 0, 2);
		Control tools = BuildToolLinks();
		tools.Padding = new Padding(0, 8, 0, 8);
		table.Controls.Add(tools, 0, 3);
		card.Controls.Add(table);
		PopulateAdvancedSettings();
		return card;
	}

	private static RoundedPanel CreateCard()
	{
		return new RoundedPanel
		{
			Dock = DockStyle.Top,
			AutoSize = true,
			AutoSizeMode = AutoSizeMode.GrowAndShrink,
			FillColor = AppleTheme.Card,
			BorderColor = AppleTheme.Line,
			CornerRadius = 16,
			Padding = new Padding(20, 4, 20, 4),
			BackColor = Color.Transparent
		};
	}

	private static CardTable CreateCardTable(int rows)
	{
		CardTable table = new CardTable
		{
			Dock = DockStyle.Top,
			AutoSize = true,
			AutoSizeMode = AutoSizeMode.GrowAndShrink,
			ColumnCount = 1,
			RowCount = rows,
			Margin = Padding.Empty,
			Padding = Padding.Empty,
			BackColor = Color.Transparent
		};
		table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		for (int index = 0; index < rows; index++)
		{
			table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		}
		return table;
	}

	private static Control CreateStackedRow(string title, string? subtitle, Control content)
	{
		TableLayoutPanel row = new TableLayoutPanel
		{
			ColumnCount = 1,
			RowCount = 2,
			AutoSize = true,
			AutoSizeMode = AutoSizeMode.GrowAndShrink,
			Dock = DockStyle.Top,
			Margin = Padding.Empty,
			Padding = new Padding(0, 12, 0, 12),
			BackColor = Color.Transparent
		};
		row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		row.Controls.Add(CreateTextStack(title, subtitle), 0, 0);
		content.Dock = DockStyle.Top;
		content.Margin = new Padding(0, 10, 0, 0);
		row.Controls.Add(content, 0, 1);
		return row;
	}

	private static Control CreateTextStack(string title, string? subtitle)
	{
		FlowLayoutPanel stack = new FlowLayoutPanel
		{
			FlowDirection = FlowDirection.TopDown,
			WrapContents = false,
			AutoSize = true,
			AutoSizeMode = AutoSizeMode.GrowAndShrink,
			Dock = DockStyle.Top,
			Margin = Padding.Empty,
			BackColor = Color.Transparent
		};
		stack.Controls.Add(new Label
		{
			Text = title,
			AutoSize = true,
			Font = AppleTheme.BodyFont,
			ForeColor = AppleTheme.Ink,
			Margin = Padding.Empty
		});
		if (!string.IsNullOrEmpty(subtitle))
		{
			stack.Controls.Add(new Label
			{
				Text = subtitle,
				AutoSize = true,
				Font = AppleTheme.SmallFont,
				ForeColor = AppleTheme.Secondary,
				Margin = new Padding(0, 3, 0, 0)
			});
		}
		return stack;
	}

	private static Control CreateToggleGroupRow(string title, params (SwitchCheckBox toggle, string text)[] items)
	{
		return CreateToggleGroupRow(title, null, items);
	}

	private static Control CreateToggleGroupRow(string title, string? subtitle, params (SwitchCheckBox toggle, string text)[] items)
	{
		TableLayoutPanel row = new TableLayoutPanel
		{
			ColumnCount = 1,
			RowCount = 2,
			AutoSize = true,
			AutoSizeMode = AutoSizeMode.GrowAndShrink,
			Dock = DockStyle.Top,
			Margin = Padding.Empty,
			Padding = new Padding(0, 12, 0, 12),
			BackColor = Color.Transparent
		};
		row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		row.Controls.Add(CreateTextStack(title, subtitle), 0, 0);
		FlowLayoutPanel flow = new FlowLayoutPanel
		{
			AutoSize = true,
			AutoSizeMode = AutoSizeMode.GrowAndShrink,
			Dock = DockStyle.Top,
			WrapContents = false,
			Margin = new Padding(0, 8, 0, 0),
			BackColor = Color.Transparent
		};
		foreach ((SwitchCheckBox toggle, string text) item in items)
		{
			FlowLayoutPanel pair = new FlowLayoutPanel
			{
				AutoSize = true,
				AutoSizeMode = AutoSizeMode.GrowAndShrink,
				WrapContents = false,
				Margin = new Padding(0, 0, 26, 0),
				BackColor = Color.Transparent
			};
			item.toggle.AccessibleName = item.text;
			item.toggle.AccessibleDescription = item.text;
			item.toggle.Margin = Padding.Empty;
			pair.Controls.Add(item.toggle);
			pair.Controls.Add(new Label
			{
				Text = item.text,
				AutoSize = true,
				Font = AppleTheme.BodyFont,
				ForeColor = AppleTheme.Ink,
				Margin = new Padding(7, 4, 0, 0)
			});
			flow.Controls.Add(pair);
		}
		row.Controls.Add(flow, 0, 1);
		return row;
	}

	private Control BuildFolderRow()
	{
		_txtFolder.AccessibleName = "截图保存目录";
		_txtFolder.AccessibleDescription = "留空时使用系统图片目录下的 LongShot 文件夹";
		_txtFolder.PlaceholderText = "默认：图片\\LongShot";
		RoundedPanel shell = CreateFieldShell(_txtFolder, 34);
		shell.Dock = DockStyle.Fill;
		shell.Margin = new Padding(0, 0, 10, 0);
		PillButton browse = new PillButton
		{
			AccessibleName = "选择截图保存目录"
		};
		StyleSecondary(browse, "浏览…");
		browse.Size = new Size(72, 34);
		browse.Margin = Padding.Empty;
		browse.Click += (object? _, EventArgs _) => BrowseFolder();
		TableLayoutPanel row = new TableLayoutPanel
		{
			ColumnCount = 2,
			RowCount = 1,
			AutoSize = true,
			AutoSizeMode = AutoSizeMode.GrowAndShrink,
			Dock = DockStyle.Top,
			Margin = Padding.Empty,
			BackColor = Color.Transparent
		};
		row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
		row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		row.Controls.Add(shell, 0, 0);
		row.Controls.Add(browse, 1, 0);
		return row;
	}

	private static RoundedPanel CreateFieldShell(Control inner, int height)
	{
		if (inner is TextBoxBase textBox)
		{
			textBox.BorderStyle = BorderStyle.None;
		}
		else if (inner is NumericUpDown numeric)
		{
			numeric.BorderStyle = BorderStyle.None;
		}
		else if (inner is ComboBox combo)
		{
			combo.FlatStyle = FlatStyle.Flat;
			combo.IntegralHeight = false;
		}
		inner.BackColor = AppleTheme.Field;
		inner.ForeColor = AppleTheme.Ink;
		inner.Font = AppleTheme.BodyFont;
		inner.Dock = DockStyle.Fill;
		RoundedPanel shell = new RoundedPanel
		{
			FillColor = AppleTheme.Field,
			BorderColor = Color.Transparent,
			CornerRadius = 9,
			Height = height,
			Padding = new Padding(8, 4, 8, 4),
			Margin = Padding.Empty,
			BackColor = Color.Transparent
		};
		shell.Controls.Add(inner);
		return shell;
	}

	private static Label CreateFieldLabel(string text)
	{
		return new Label
		{
			Text = text,
			AutoSize = true,
			Font = AppleTheme.SmallFont,
			ForeColor = AppleTheme.Secondary,
			Margin = new Padding(0, 9, 6, 0)
		};
	}

	private Control BuildToolLinks()
	{
		FlowLayoutPanel row = new FlowLayoutPanel
		{
			AutoSize = true,
			AutoSizeMode = AutoSizeMode.GrowAndShrink,
			Dock = DockStyle.Top,
			WrapContents = false,
			Margin = Padding.Empty,
			BackColor = Color.Transparent
		};
		row.Controls.Add(CreateToolLink("固定区域", ShowFixedRegionDialog));
		row.Controls.Add(CreateToolLink("打开目录", OpenOutputFolder));
		row.Controls.Add(CreateToolLink("清除日志", ClearLogs));
		row.Controls.Add(CreateToolLink("经典模式", ApplyClassicMode));
		row.Controls.Add(CreateToolLink("恢复默认", RestoreDefaults));
		return row;
	}

	private static LinkLabel CreateToolLink(string text, Action action)
	{
		LinkLabel link = new LinkLabel
		{
			Text = text,
			AutoSize = true,
			Font = AppleTheme.BodyFont,
			LinkBehavior = LinkBehavior.HoverUnderline,
			LinkColor = AppleTheme.Accent,
			ActiveLinkColor = AppleTheme.AccentPressed,
			VisitedLinkColor = AppleTheme.Accent,
			Margin = new Padding(0, 0, 22, 0)
		};
		link.Click += (object? _, EventArgs _) => action();
		return link;
	}

	private Control BuildCompactHotkeyRow()
	{
		FlowLayoutPanel row = new FlowLayoutPanel
		{
			AutoSize = true,
			AutoSizeMode = AutoSizeMode.GrowAndShrink,
			Dock = DockStyle.Top,
			WrapContents = false,
			Margin = Padding.Empty,
			BackColor = Color.Transparent
		};
		_txtKey.ReadOnly = true;
		_txtKey.TabStop = true;
		_txtKey.Text = string.Empty;
		_txtKey.AccessibleName = "热键按键，点击后按下组合键";
		RoundedPanel keyShell = CreateFieldShell(_txtKey, 32);
		keyShell.Width = 66;
		_txtKey.Font = AppleTheme.MonoFont;
		StylePrimary(_btnApply, "应用");
		_btnApply.Size = new Size(62, 32);
		_btnApply.AccessibleName = "保存并应用全局热键";
		StyleGhost(_btnClear, "清除");
		_btnClear.Size = new Size(54, 32);
		_btnClear.AccessibleName = "清除全局热键";
		Control[] controls = new Control[7] { _tglCtrl, _tglAlt, _tglShift, _tglWin, keyShell, _btnApply, _btnClear };
		foreach (Control control in controls)
		{
			control.Margin = new Padding(0, 0, 8, 0);
		}
		row.Controls.AddRange(controls);
		return row;
	}

	private Control BuildFormatRow()
	{
		_cmbFormat.DropDownStyle = ComboBoxStyle.DropDownList;
		if (_cmbFormat.Items.Count == 0)
		{
			_cmbFormat.Items.AddRange(new object[2] { "PNG", "JPEG" });
		}
		_cmbFormat.AccessibleName = "图片格式";
		_cmbFormat.SelectedIndexChanged += (object? _, EventArgs _) =>
		{
			_numQuality.Enabled = _cmbFormat.SelectedIndex == 1;
		};
		_txtPrefix.AccessibleName = "文件名前缀";
		_numQuality.Minimum = 50;
		_numQuality.Maximum = 100;
		_numQuality.AccessibleName = "JPEG 质量";
		_numMegapixels.Minimum = 1;
		_numMegapixels.Maximum = 100;
		_numMegapixels.DecimalPlaces = 0;
		_numMegapixels.AccessibleName = "单张截图最大像素，单位百万";
		RoundedPanel formatShell = CreateFieldShell(_cmbFormat, 32);
		formatShell.Width = 82;
		RoundedPanel prefixShell = CreateFieldShell(_txtPrefix, 32);
		prefixShell.Width = 105;
		RoundedPanel qualityShell = CreateFieldShell(_numQuality, 32);
		qualityShell.Width = 68;
		RoundedPanel pixelsShell = CreateFieldShell(_numMegapixels, 32);
		pixelsShell.Width = 68;
		formatShell.Margin = new Padding(0, 0, 12, 0);
		prefixShell.Margin = new Padding(0, 0, 12, 0);
		qualityShell.Margin = new Padding(0, 0, 12, 0);
		pixelsShell.Margin = Padding.Empty;
		FlowLayoutPanel row = new FlowLayoutPanel
		{
			AutoSize = true,
			AutoSizeMode = AutoSizeMode.GrowAndShrink,
			Dock = DockStyle.Top,
			WrapContents = false,
			Margin = Padding.Empty,
			BackColor = Color.Transparent
		};
		row.Controls.AddRange(new Control[8]
		{
			CreateFieldLabel("格式"),
			formatShell,
			CreateFieldLabel("前缀"),
			prefixShell,
			CreateFieldLabel("质量"),
			qualityShell,
			CreateFieldLabel("上限 MP"),
			pixelsShell
		});
		return row;
	}

	private void EnsureAllTabsBuilt()
	{
		for (int index = 0; index < _pages.Length; index++)
		{
			EnsurePageBuilt(index);
		}
	}

	private void SelectPage(int index)
	{
		if (index < 0 || index >= _pages.Length)
		{
			return;
		}
		_selectedPage = index;
		bool justBuilt = _pages[index] == null;
		_contentHost.SuspendLayout();
		try
		{
			EnsurePageBuilt(index);
			for (int pageIndex = 0; pageIndex < _pages.Length; pageIndex++)
			{
				Control? page = _pages[pageIndex];
				if (page != null)
				{
					if (pageIndex == index)
					{
						if (!justBuilt)
						{
							page.Visible = true;
						}
						page.BringToFront();
						if (page is ScrollableControl scrollable)
						{
							scrollable.AutoScrollPosition = Point.Empty;
						}
					}
					else
					{
						page.Visible = false;
					}
				}
			}
		}
		finally
		{
			_contentHost.ResumeLayout(performLayout: !justBuilt);
		}
		if (justBuilt && _pages[index] is Control selectedPage)
		{
			selectedPage.Visible = true;
			selectedPage.BringToFront();
			if (selectedPage is ScrollableControl scrollable)
			{
				scrollable.AutoScrollPosition = Point.Empty;
			}
			_contentHost.PerformLayout();
		}
		if (_segments.SelectedIndex != index)
		{
			_segments.SelectedIndex = index;
		}
	}

	private void EnsurePageBuilt(int index)
	{
		if (_buildingPage || index < 0 || index >= _pages.Length || _pages[index] != null)
		{
			return;
		}
		_buildingPage = true;
		try
		{
			Control content = index == 0 ? BuildCommonPage() : BuildCompactAdvancedPage();
			content.Dock = DockStyle.Top;
			Panel page = new Panel
			{
				Dock = DockStyle.Fill,
				AutoScroll = true,
				Margin = Padding.Empty,
				Padding = Padding.Empty,
				BackColor = Color.Transparent
			};
			page.Visible = false;
			page.SuspendLayout();
			page.Controls.Add(content);
			page.ResumeLayout(performLayout: false);
			_pages[index] = page;
			_contentHost.Controls.Add(page);
		}
		finally
		{
			_buildingPage = false;
		}
	}

	private static void StylePrimary(PillButton button, string text)
	{
		button.Text = text;
		button.FillColor = AppleTheme.Accent;
		button.HoverColor = AppleTheme.AccentHover;
		button.PressedColor = AppleTheme.AccentPressed;
		button.TextColor = AppleTheme.HighContrast ? SystemColors.HighlightText : Color.White;
		button.BorderColor = Color.Transparent;
		button.Font = AppleTheme.EmphFont;
		button.CornerRadius = 10;
		button.Cursor = Cursors.Hand;
		button.TabStop = true;
	}

	private static void StyleSecondary(PillButton button, string text)
	{
		button.Text = text;
		button.FillColor = AppleTheme.HighContrast ? SystemColors.Control : AppleTheme.Card;
		button.HoverColor = AppleTheme.HighContrast ? SystemColors.ControlLight : AppleTheme.Field;
		button.PressedColor = AppleTheme.HighContrast ? SystemColors.ControlDark : AppleTheme.Line;
		button.TextColor = AppleTheme.HighContrast ? SystemColors.ControlText : AppleTheme.Ink;
		button.BorderColor = Color.Transparent;
		button.Font = AppleTheme.BodyFont;
		button.CornerRadius = 10;
		button.Cursor = Cursors.Hand;
		button.TabStop = true;
	}

	private static void StyleGhost(PillButton button, string text)
	{
		button.Text = text;
		button.FillColor = AppleTheme.HighContrast ? SystemColors.Window : AppleTheme.Card;
		button.HoverColor = AppleTheme.Field;
		button.PressedColor = AppleTheme.Line;
		button.TextColor = AppleTheme.Accent;
		button.BorderColor = Color.Transparent;
		button.Font = AppleTheme.BodyFont;
		button.CornerRadius = 10;
		button.Cursor = Cursors.Hand;
		button.TabStop = true;
	}

	private void PopulateSettings()
	{
		PopulateCommonSettings();
		PopulateAdvancedSettings();
	}

	private void PopulateCaptureSettings()
	{
		_numMegapixels.Minimum = 1;
		_numMegapixels.Maximum = 100;
		_chkAutoCopy.Checked = _settings.AutoCopy;
		_chkTrimFixedBars.Checked = _settings.TrimFixedBars;
		_chkAdaptive.Checked = _settings.AdaptiveCapture;
		_chkExcludeHud.Checked = _settings.ExcludeHudFromCapture;
		_numMegapixels.Value = Math.Clamp(_settings.MaxPixels / 1000000m, 1m, 100m);
	}

	private void PopulateCommonSettings()
	{
		PopulateCaptureSettings();
		PopulateSaveSettings();
		_chkCloseToTray.Checked = _settings.CloseToTray;
	}

	private void PopulateSaveSettings()
	{
		_cmbFormat.DropDownStyle = ComboBoxStyle.DropDownList;
		if (_cmbFormat.Items.Count == 0)
		{
			_cmbFormat.Items.AddRange(new object[2] { "PNG", "JPEG" });
		}
		_chkAutoOpen.Checked = _settings.AutoOpen;
		_txtFolder.Text = _settings.OutputFolder;
		_txtPrefix.Text = _settings.FileNamePrefix;
		_cmbFormat.SelectedIndex = _settings.ImageFormat == ImageFileFormat.Jpeg ? 1 : 0;
		_numQuality.Value = Math.Clamp(_settings.JpegQuality, 50, 100);
		_numQuality.Enabled = _settings.ImageFormat == ImageFileFormat.Jpeg;
	}

	private void PopulateAdvancedSettings()
	{
		_chkTrimFixedBars.Checked = _settings.TrimFixedBars;
		_chkAdaptive.Checked = _settings.AdaptiveCapture;
		_chkExcludeHud.Checked = _settings.ExcludeHudFromCapture;
		_chkCloseToTray.Checked = _settings.CloseToTray;
		_chkTrayNotifications.Checked = _settings.ShowTrayNotifications;
	}

	private AppSettings ReadSettingsFromControls()
	{
		EnsureAllTabsBuilt();
		AppSettings next = _settings.Clone();
		next.AutoCopy = _chkAutoCopy.Checked;
		next.AutoOpen = _chkAutoOpen.Checked;
		next.OutputFolder = _txtFolder.Text.Trim();
		next.FileNamePrefix = _txtPrefix.Text;
		next.ImageFormat = _cmbFormat.SelectedIndex == 1 ? ImageFileFormat.Jpeg : ImageFileFormat.Png;
		next.JpegQuality = (int)_numQuality.Value;
		next.MaxPixels = (int)(_numMegapixels.Value * 1000000m);
		next.TrimFixedBars = _chkTrimFixedBars.Checked;
		next.AdaptiveCapture = _chkAdaptive.Checked;
		next.CompatibilityIntervalMs = _settings.CompatibilityIntervalMs;
		next.ExcludeHudFromCapture = _chkExcludeHud.Checked;
		next.CloseToTray = _chkCloseToTray.Checked;
		next.ShowTrayNotifications = _chkTrayNotifications.Checked;
		return next;
	}

	private void SaveSettingsFromControls(bool showConfirmation)
	{
		AppSettings next = ReadSettingsFromControls();
		if (!AppSettings.Save(next, out string? error))
		{
			SetStatus("保存设置失败：" + error, StatusKind.Error);
			return;
		}
		CopySettingsFrom(next);
		if (showConfirmation)
		{
			SetStatus("已保存", StatusKind.Ok);
		}
	}

	private void CopySettingsFrom(AppSettings next)
	{
		_settings.AutoCopy = next.AutoCopy;
		_settings.AutoOpen = next.AutoOpen;
		_settings.OutputFolder = next.OutputFolder;
		_settings.FileNamePrefix = next.FileNamePrefix;
		_settings.ImageFormat = next.ImageFormat;
		_settings.JpegQuality = next.JpegQuality;
		_settings.MaxPixels = next.MaxPixels;
		_settings.TrimFixedBars = next.TrimFixedBars;
		_settings.AdaptiveCapture = next.AdaptiveCapture;
		_settings.CompatibilityIntervalMs = next.CompatibilityIntervalMs;
		_settings.ExcludeHudFromCapture = next.ExcludeHudFromCapture;
		_settings.CloseToTray = next.CloseToTray;
		_settings.ShowTrayNotifications = next.ShowTrayNotifications;
		_settings.FixedLeft = next.FixedLeft;
		_settings.FixedRight = next.FixedRight;
		_settings.FixedTop = next.FixedTop;
		_settings.FixedBottom = next.FixedBottom;
	}

	private void BrowseFolder()
	{
		using FolderBrowserDialog dialog = new FolderBrowserDialog
		{
			Description = "选择长截图保存目录",
			UseDescriptionForTitle = true,
			ShowNewFolderButton = true,
			SelectedPath = _txtFolder.Text
		};
		if (dialog.ShowDialog(this) == DialogResult.OK)
		{
			_txtFolder.Text = dialog.SelectedPath;
		}
	}

	private void OpenOutputFolder()
	{
		string folder = CaptureStorage.ResolveOutputFolder(_settings, out string? warning);
		if (!string.IsNullOrEmpty(warning))
		{
			SetStatus(warning, StatusKind.Warn);
		}
		try
		{
			Process.Start(new ProcessStartInfo(folder)
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			SetStatus("无法打开目录：" + ex.Message, StatusKind.Error);
		}
	}

	private void ClearLogs()
	{
		StartLog.FlushAndClose();
		int removed = 0;
		string[] paths = new string[4]
		{
			StartLog.FilePath,
			StartLog.FilePath + ".1",
			StartLog.FilePath + ".2",
			StartLog.FilePath + ".3"
		};
		foreach (string path in paths)
		{
			try
			{
				if (File.Exists(path))
				{
					File.Delete(path);
					removed++;
				}
			}
			catch
			{
			}
		}
		SetStatus($"已清理 {removed} 个日志", StatusKind.Ok);
	}

	private void ApplyClassicMode()
	{
		EnsureAllTabsBuilt();
		AppSettings classic = new AppSettings();
		classic.ApplyClassicMode();
		if (!AppSettings.Save(classic, out string? error))
		{
			SetStatus("切换兼容模式失败：" + error, StatusKind.Error);
			return;
		}
		CopySettingsFrom(classic);
		PopulateSettings();
		SetStatus("已切换经典模式", StatusKind.Warn);
	}

	private void RestoreDefaults()
	{
		EnsureAllTabsBuilt();
		AppSettings defaults = new AppSettings();
		if (!AppSettings.Save(defaults, out string? error))
		{
			SetStatus("恢复默认值失败：" + error, StatusKind.Error);
			return;
		}
		CopySettingsFrom(defaults);
		PopulateSettings();
		SetStatus("已恢复默认值", StatusKind.Ok);
	}

	private void ShowFixedRegionDialog()
	{
		using FixedRegionDialog dialog = new FixedRegionDialog(_settings);
		if (dialog.ShowDialog(Visible ? this : null) != DialogResult.OK)
		{
			return;
		}
		AppSettings next = _settings.Clone();
		next.FixedLeft = dialog.FixedLeft;
		next.FixedRight = dialog.FixedRight;
		next.FixedTop = dialog.FixedTop;
		next.FixedBottom = dialog.FixedBottom;
		if (!AppSettings.Save(next, out string? error))
		{
			MessageBox.Show("保存固定区域设置失败：" + error, "LongShot", MessageBoxButtons.OK, MessageBoxIcon.Warning);
			return;
		}
		CopySettingsFrom(next);
		SetStatus("固定区域已保存，下次截图生效。", StatusKind.Ok);
	}

	private void BuildTray()
	{
		if (_trayReady)
		{
			return;
		}
		_mnuCapture.Text = "开始截图";
		_mnuCapture.Click += (object? _, EventArgs _) => StartCapture();
		_mnuPause.Text = "暂停热键";
		_mnuPause.Click += (object? _, EventArgs _) => TogglePauseHotkey();
		_mnuOpenLast.Text = "打开上次图片";
		_mnuOpenLast.Enabled = false;
		_mnuOpenLast.Click += (object? _, EventArgs _) => OpenLastImage();
		ToolStripMenuItem settings = new ToolStripMenuItem("设置");
		settings.Click += (object? _, EventArgs _) => ShowSettingsFromTray();
		ToolStripMenuItem fixedRegion = new ToolStripMenuItem("固定区域…");
		fixedRegion.Click += (object? _, EventArgs _) => ShowFixedRegionDialog();
		ToolStripMenuItem exit = new ToolStripMenuItem("退出 LongShot");
		exit.Click += (object? _, EventArgs _) => ExitApplication();
		_trayMenu.Items.AddRange(new ToolStripItem[6] { _mnuCapture, _mnuPause, _mnuOpenLast, fixedRegion, settings, exit });
		_trayMenu.Opening += (object? _, System.ComponentModel.CancelEventArgs _) => UpdateTrayState();
		_trayIcon.Icon = AppIcon.Value;
		_trayIcon.Text = "LongShot 滚动截图";
		_trayIcon.Visible = true;
		_trayIcon.ContextMenuStrip = _trayMenu;
		_trayIcon.DoubleClick += (object? _, EventArgs _) => ShowSettingsFromTray();
		_trayReady = true;
	}

	private void UpdateTrayState()
	{
		if (!_trayReady || IsDisposed || Disposing || _trayMenu.IsDisposed)
		{
			return;
		}
		_mnuCapture.Enabled = _capture == null || _capture.IsDisposed;
		_mnuPause.Text = _pausedSpec == null ? "暂停热键" : "启用热键";
		_mnuPause.Enabled = _pausedSpec != null || Hotkeys?.Current != null;
		_mnuOpenLast.Enabled = !string.IsNullOrEmpty(_lastFilePath) && File.Exists(_lastFilePath);
	}

	private void TogglePauseHotkey()
	{
		if (Hotkeys == null)
		{
			return;
		}
		if (_pausedSpec == null)
		{
			if (Hotkeys.Current == null)
			{
				return;
			}
			_pausedSpec = Hotkeys.Current;
			Hotkeys.UnregisterCurrent();
			SetStatus("热键已暂停", StatusKind.Warn);
		}
		else
		{
			HotkeySpec spec = _pausedSpec;
			if (Hotkeys.RegisterCurrent(spec, out string? error))
			{
				_pausedSpec = null;
				SetStatus("已恢复 " + spec.Display, StatusKind.Ok);
			}
			else
			{
				SetStatus("热键恢复失败：" + error, StatusKind.Error);
			}
		}
		UpdateTrayState();
	}

	private void OpenLastImage()
	{
		if (string.IsNullOrEmpty(_lastFilePath) || !File.Exists(_lastFilePath))
		{
			return;
		}
		try
		{
			Process.Start(new ProcessStartInfo(_lastFilePath)
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			SetStatus("打开上次图片失败：" + ex.Message, StatusKind.Error);
		}
	}

	private void ShowSettingsFromTray()
	{
		if (IsDisposed || Disposing)
		{
			return;
		}
		EnsureOnScreen();
	}

	private void ShowTrayHint(string message)
	{
		EnsureTray();
		if (!_trayReady)
		{
			return;
		}
		if (_settings.ShowTrayNotifications && !_trayHintShown)
		{
			_trayHintShown = true;
			_trayIcon.ShowBalloonTip(2500, "LongShot", message, ToolTipIcon.Info);
		}
	}

	private void EnsureTray()
	{
		if (_trayReady || SuppressTrayForTest || IsDisposed || Disposing)
		{
			return;
		}
		BuildTray();
	}

	private void ExitApplication()
	{
		_allowExit = true;
		if (_trayReady)
		{
			_trayIcon.Visible = false;
		}
		Close();
		Application.Exit();
	}

	protected override void OnHandleCreated(EventArgs e)
	{
		base.OnHandleCreated(e);
		if (Hotkeys == null)
		{
			Hotkeys = new HotkeyManager(Handle);
			Hotkeys.Pressed += OnHotkeyPressed;
			Hotkeys.PendingPressed += (HotkeySpec _) =>
			{
				_confirm?.TrySetResult(result: true);
			};
		}
#if DEBUG
		StartLog.Write($"STARTUP 句柄/热键 {StartLog.SinceProcessStart()}");
#endif
	}

	protected override void WndProc(ref Message m)
	{
		if (SingleInstance.ActivationMessage != 0 && m.Msg == SingleInstance.ActivationMessage)
		{
			if (IsHandleCreated && !IsDisposed)
			{
				BeginInvoke(new Action(ShowSettingsFromTray));
			}
			m.Result = IntPtr.Zero;
			return;
		}
		base.WndProc(ref m);
	}

	protected override void OnShown(EventArgs e)
	{
		base.OnShown(e);
		if (IsDisposed || Disposing)
		{
			return;
		}
		EnsureOnScreen();
		if (!_minimumSizeApplied)
		{
			Size minimumSize = WindowState == FormWindowState.Normal ? Size : RestoreBounds.Size;
			if (minimumSize.Width > 0 && minimumSize.Height > 0)
			{
				MinimumSize = minimumSize;
			}
			_minimumSizeApplied = true;
		}
		ActiveControl = null;
		_segments.ClearKeyboardFocusCue();
		_btnCaptureNow.ClearKeyboardFocusCue();
		_btnSaveSettings.ClearKeyboardFocusCue();
		RefreshPrimaryControls();
		StartLog.Write("设置界面显示，进程启动以来 " + StartLog.SinceProcessStart());
#if DEBUG
		StartLog.Write($"STARTUP 已显示 {StartLog.SinceProcessStart()}");
#endif
		try
		{
			if (!_startupUiPending)
			{
				_startupUiPending = true;
				Refresh();
				BeginInvoke(new Action(() =>
				{
					if (IsDisposed || Disposing)
					{
						return;
					}
					ActiveControl = null;
					_segments.ClearKeyboardFocusCue();
					_btnCaptureNow.ClearKeyboardFocusCue();
					_btnSaveSettings.ClearKeyboardFocusCue();
					RefreshPrimaryControls();
					if (_pages[_selectedPage] == null)
					{
						SelectPage(_selectedPage);
					}
#if DEBUG
					StartLog.Write($"STARTUP 内容 {StartLog.SinceProcessStart()}");
#endif
					LoadSavedHotkey();
#if DEBUG
					StartLog.Write($"STARTUP 热键 {StartLog.SinceProcessStart()}");
#endif
					EnsureTray();
				}));
			}
		}
		catch (InvalidOperationException)
		{
			_startupUiPending = false;
		}
	}

	private void RefreshPrimaryControls()
	{
		_segments.Refresh();
		_btnCaptureNow.Refresh();
		_btnSaveSettings.Refresh();
	}

	private void EnsureOnScreen()
	{
		if (IsDisposed || Disposing)
		{
			return;
		}
#if DEBUG
		if (SuppressActivationForTest)
		{
			return;
		}
#endif
		if (WindowState == FormWindowState.Minimized)
		{
			WindowState = FormWindowState.Normal;
		}
		Rectangle reachabilityBounds = WindowState == FormWindowState.Maximized ? RestoreBounds : Bounds;
		Rectangle[] workingAreas = new Rectangle[Screen.AllScreens.Length];
		for (int index = 0; index < workingAreas.Length; index++)
		{
			workingAreas[index] = Screen.AllScreens[index].WorkingArea;
		}
		if (!IsReachableOnWorkingAreas(reachabilityBounds, workingAreas))
		{
			if (WindowState == FormWindowState.Maximized)
			{
				WindowState = FormWindowState.Normal;
			}
			Rectangle workingArea = Screen.PrimaryScreen?.WorkingArea ?? SystemInformation.VirtualScreen;
			Location = new Point(
				workingArea.Left + Math.Max(0, (workingArea.Width - Width) / 2),
				workingArea.Top + Math.Max(0, (workingArea.Height - Height) / 2));
		}
		if (!Visible)
		{
			Show();
		}
		Activate();
		if (!SetForegroundWindow(Handle))
		{
			FlashWindow(Handle, invert: true);
		}
	}

	internal static bool IsReachableOnWorkingAreas(Rectangle windowBounds, Rectangle[] workingAreas)
	{
		foreach (Rectangle workingArea in workingAreas)
		{
			Rectangle visible = Rectangle.Intersect(windowBounds, workingArea);
			if (visible.Width >= 48 && visible.Height >= 32)
			{
				return true;
			}
		}
		return false;
	}

	[DllImport("user32.dll")]
	private static extern bool SetForegroundWindow(nint hWnd);

	[DllImport("user32.dll")]
	private static extern bool FlashWindow(nint hWnd, bool invert);

	protected override void OnFormClosing(FormClosingEventArgs e)
	{
		if (!_allowExit && !SuppressTrayForTest && _settings.CloseToTray && e.CloseReason == CloseReason.UserClosing)
		{
			e.Cancel = true;
			EnsureTray();
			Hide();
			ShowTrayHint("LongShot 仍在托盘运行，全局热键继续有效。");
			return;
		}
		base.OnFormClosing(e);
	}

	protected override void OnFormClosed(FormClosedEventArgs e)
	{
		_cancelPendingHotkeyCommit = true;
		_confirmTimer.Stop();
		_confirm?.TrySetResult(result: false);
		_trayReady = false;
		_trayIcon.Visible = false;
		_trayIcon.Dispose();
		_trayMenu.Dispose();
		_confirmTimer.Dispose();
		Hotkeys?.Dispose();
		StartLog.FlushAndClose();
		base.OnFormClosed(e);
	}

	private void OnKeyDownCapture(object? sender, KeyEventArgs e)
	{
		if (e.KeyCode == Keys.Tab)
		{
			e.SuppressKeyPress = true;
			e.Handled = true;
			SelectNextControl(_txtKey, forward: !e.Shift, tabStopOnly: true, nested: true, wrap: true);
			return;
		}
		if (e.KeyCode == Keys.Escape)
		{
			e.SuppressKeyPress = true;
			e.Handled = true;
			_btnApply.Focus();
			return;
		}
		if (HotkeyRules.IsModifierKey(e.KeyCode))
		{
			e.SuppressKeyPress = true;
			return;
		}
		_key = e.KeyCode;
		_txtKey.Text = HotkeyRules.KeyName(_key);
		e.SuppressKeyPress = true;
		e.Handled = true;
	}

	private void OnConfirmTimeout(object? sender, EventArgs e)
	{
		_confirmTimer.Stop();
		_confirm?.TrySetResult(result: false);
	}

	private void OnClearClick(object? sender, EventArgs e)
	{
		_cancelPendingHotkeyCommit = true;
		_confirmTimer.Stop();
		_confirm?.TrySetResult(result: false);
		Hotkeys?.RollbackPending();
		Hotkeys?.UnregisterCurrent();
		if (!HotkeyConfig.Clear(out string? error))
		{
			SetStatus("热键已在本次运行中清除，但配置文件删除失败，重启后可能恢复：" + error, StatusKind.Error);
		}
		else
		{
			SetStatus("热键已清除", StatusKind.Warn);
		}
		_pausedSpec = null;
		_tglCtrl.Apply(on: false);
		_tglAlt.Apply(on: false);
		_tglShift.Apply(on: false);
		_tglWin.Apply(on: false);
		_key = Keys.None;
		_txtKey.Text = string.Empty;
		UpdateTrayState();
	}

	private void OnHotkeyPressed(HotkeySpec _)
	{
#if DEBUG
		if (SuppressHotkeyRegistrationForTest)
		{
			return;
		}
#endif
		StartCapture();
	}

	private void StartCapture()
	{
		RegionSelectorForm? capture = _capture;
		if (capture != null && !capture.IsDisposed)
		{
			try
			{
				capture.FinishCapture();
			}
			catch (Exception ex)
			{
				SetStatus("无法结束当前截图：" + ex.Message, StatusKind.Error);
				StartLog.Write("结束当前截图失败：" + ex);
			}
			return;
		}
		RegionSelectorForm? selector = null;
		try
		{
			selector = new RegionSelectorForm(_settings.Clone());
			selector.CaptureFinished += OnCaptureFinished;
			selector.FormClosed += (object? _, FormClosedEventArgs _) =>
			{
				_capture = null;
				UpdateTrayState();
			};
			_capture = selector;
			selector.Show();
			SetStatus("选区中 · 单击左键结束", StatusKind.Ok);
		}
		catch (Exception ex)
		{
			StartLog.Write("开始截图失败：" + ex);
			if (selector != null)
			{
				selector.CaptureFinished -= OnCaptureFinished;
				selector.Dispose();
			}
			if (ReferenceEquals(_capture, selector))
			{
				_capture = null;
			}
			SetStatus("无法开始截图：" + ex.Message, StatusKind.Error);
			UpdateTrayState();
		}
	}

	private void OnCaptureFinished(object? sender, CaptureResult result)
	{
		bool partial = result.Status == CaptureResultStatus.Partial;
		if (result.IsSuccess || partial)
		{
			string details;
			if (result.Saved && result.FilePath != null)
			{
						details = result.AutoOpened
							? "已保存并打开：" + result.FilePath
							: "已保存：" + result.FilePath;
				_lastFilePath = result.FilePath;
			}
			else if (result.ClipboardCopied)
			{
						details = "已复制到剪贴板";
			}
			else
			{
						details = "未保存文件";
			}
			if (result.ClipboardCopied && result.Saved)
			{
				details += "（已复制）";
			}
			if (partial)
			{
				details = "仅保存部分截图 · " + result.Message + " " + details;
			}
			else if (!string.IsNullOrEmpty(result.Message))
			{
				details += " · " + result.Message;
			}
			SetStatus(details, result.Message == null && !partial ? StatusKind.Ok : StatusKind.Warn);
			if (_settings.ShowTrayNotifications && _trayReady && !IsDisposed && !Disposing)
			{
				_trayIcon.ShowBalloonTip(partial ? 5000 : 2200,
					partial ? "LongShot 仅保存部分截图" : "LongShot 截图完成",
					details, result.Message == null && !partial ? ToolTipIcon.Info : ToolTipIcon.Warning);
			}
		}
		else if (result.Status == CaptureResultStatus.Cancelled)
		{
			SetStatus("已取消", StatusKind.Warn);
		}
		else
		{
			SetStatus(result.Message ?? "截图失败。", StatusKind.Error);
			if (_settings.ShowTrayNotifications && _trayReady && !IsDisposed && !Disposing)
			{
				_trayIcon.ShowBalloonTip(3000, "LongShot 截图失败", result.Message ?? "未知错误", ToolTipIcon.Error);
			}
		}
		UpdateTrayState();
	}

	private async void OnApplyClick(object? sender, EventArgs e)
	{
		if (Hotkeys == null)
		{
			return;
		}
		HotkeySpec spec = BuildSpec();
		CheckResult checkResult = HotkeyRules.Check(spec);
		if (!checkResult.CanProceed)
		{
			SetStatus(checkResult.Message, StatusKind.Error);
			return;
		}
		HotkeySpec? currentSpec = Hotkeys.Current;
		if (currentSpec != null && HotkeyManager.IsSameBinding(currentSpec, spec))
		{
			ShowSpec(spec);
			bool saved = new HotkeyConfig(spec.EffectiveModifiers, spec.Key).Save();
			SetStatus(saved
				? "当前已在使用 " + spec.Display + "，配置已保存。"
				: "当前已在使用 " + spec.Display + "，但配置写入失败，重启后可能丢失。",
				saved ? StatusKind.Ok : StatusKind.Warn);
			return;
		}
		_cancelPendingHotkeyCommit = false;
		_btnApply.Enabled = false;
		try
		{
			if (!HotkeyManager.TryProbe(Handle, spec, out string? error))
			{
				SetStatus($"无法注册 {spec.Display}：{error}，请换一个组合键。", StatusKind.Error);
				return;
			}
			if (!Hotkeys.RegisterPending(spec, out error))
			{
				SetStatus($"无法注册 {spec.Display}：{error}，请换一个组合键。", StatusKind.Error);
				return;
			}
			if (!spec.HasWin)
			{
				Commit(spec);
				return;
			}
			string text = (string.IsNullOrEmpty(checkResult.Message) ? string.Empty : ("（注意：" + checkResult.Message + "）"));
			_confirm = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			SetStatus("请在五秒内再按一次 " + spec.Display + " 以确认。" + text, StatusKind.Warn);
			_confirmTimer.Start();
			bool flag = await _confirm.Task;
			_confirmTimer.Stop();
			if (IsDisposed || Disposing)
			{
				return;
			}
			if (_cancelPendingHotkeyCommit)
			{
				_confirm = null;
				return;
			}
			if (!flag)
			{
				Hotkeys.RollbackPending();
				SetStatus(spec.Display + " 没有收到确认。该组合很可能被 Windows 保留，建议换一个。", StatusKind.Error);
			}
			else
			{
				Commit(spec);
			}
		}
		catch (Exception ex)
		{
			_cancelPendingHotkeyCommit = true;
			Hotkeys?.RollbackPending();
			if (!IsDisposed && !Disposing)
			{
				SetStatus("保存热键失败：" + ex.Message, StatusKind.Error);
			}
		}
		finally
		{
			_confirm = null;
			if (!IsDisposed && !Disposing)
			{
				_btnApply.Enabled = true;
			}
		}
	}

	private HotkeySpec BuildSpec()
	{
		HotkeyModifiers modifiers = HotkeyModifiers.None;
		if (_tglCtrl.IsOn)
		{
			modifiers |= HotkeyModifiers.Control;
		}
		if (_tglAlt.IsOn)
		{
			modifiers |= HotkeyModifiers.Alt;
		}
		if (_tglShift.IsOn)
		{
			modifiers |= HotkeyModifiers.Shift;
		}
		if (_tglWin.IsOn)
		{
			modifiers |= HotkeyModifiers.Win;
		}
		return new HotkeySpec(modifiers, _key);
	}

	private void ShowSpec(HotkeySpec spec)
	{
		_tglCtrl.Apply(spec.EffectiveModifiers.HasFlag(HotkeyModifiers.Control));
		_tglAlt.Apply(spec.EffectiveModifiers.HasFlag(HotkeyModifiers.Alt));
		_tglShift.Apply(spec.EffectiveModifiers.HasFlag(HotkeyModifiers.Shift));
		_tglWin.Apply(spec.EffectiveModifiers.HasFlag(HotkeyModifiers.Win));
		_key = spec.Key;
		_txtKey.Text = HotkeyRules.KeyName(spec.Key);
	}

	private void Commit(HotkeySpec spec)
	{
		if (!Hotkeys.CommitPending(out string? error))
		{
			SetStatus("应用失败：" + error, StatusKind.Error);
			return;
		}
		ShowSpec(spec);
		_pausedSpec = null;
		bool saved = new HotkeyConfig(spec.EffectiveModifiers, spec.Key).Save();
		SetStatus(saved ? ("已应用 " + spec.Display) : ("已应用 " + spec.Display + "，但配置未写入，重启后需重设"), saved ? StatusKind.Ok : StatusKind.Warn);
		UpdateTrayState();
	}

	private void LoadSavedHotkey()
	{
#if DEBUG
		if (SuppressHotkeyRegistrationForTest)
		{
			HotkeyConfig? previewConfig = HotkeyConfig.Load();
			HotkeySpec previewSpec = previewConfig == null
				? new HotkeySpec(HotkeyModifiers.Alt | HotkeyModifiers.Control, Keys.L)
				: new HotkeySpec(previewConfig.Modifiers, previewConfig.Key);
			ShowSpec(previewSpec);
			SetStatus("就绪 · " + previewSpec.Display, StatusKind.Ok);
			return;
		}
#endif
		HotkeyConfig? config = HotkeyConfig.Load();
		if (config == null)
		{
			OfferDefaultHotkey();
			return;
		}
		HotkeySpec spec = new HotkeySpec(config.Modifiers, config.Key);
		if (Hotkeys.RegisterCurrent(spec, out string? error))
		{
			ShowSpec(spec);
			SetStatus("就绪 · " + spec.Display, StatusKind.Ok);
			return;
		}
		ShowSpec(spec);
		SetStatus($"上次保存的 {spec.Display} 当前不可用：{error}，请重新设置。", StatusKind.Error);
	}

	private void OfferDefaultHotkey()
	{
		HotkeySpec spec = new HotkeySpec(HotkeyModifiers.Alt | HotkeyModifiers.Control, Keys.L);
		ShowSpec(spec);
		if (Hotkeys.RegisterCurrent(spec, out string? error))
		{
			bool saved = new HotkeyConfig(spec.EffectiveModifiers, spec.Key).Save();
			string text = (saved ? string.Empty : "，配置未写入，重启后需重设");
			SetStatus("已启用 " + spec.Display + text, saved ? StatusKind.Ok : StatusKind.Warn);
			return;
		}
		SetStatus($"默认的 {spec.Display} 已被占用：{error}。请选择其他组合键。", StatusKind.Warn);
	}

	private void SetStatus(string text, StatusKind kind)
	{
		StartLog.Write($"[{kind}] {text}");
		if (IsDisposed || Disposing)
		{
			return;
		}
		_lblStatus.Text = text;
		_lblStatus.ForeColor = SystemInformation.HighContrast ? SystemColors.WindowText : kind switch
		{
			StatusKind.Ok => OkInk,
			StatusKind.Warn => WarnInk,
			_ => ErrorInk
		};
	}

	protected override void OnKeyDown(KeyEventArgs e)
	{
		if (e.KeyCode == Keys.Escape && !_txtKey.Focused)
		{
			Close();
			e.Handled = true;
			return;
		}
		base.OnKeyDown(e);
	}

	protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
	{
		if (keyData == Keys.Enter
			&& !_txtKey.Focused
			&& ActiveControl is not TextBoxBase
			&& ActiveControl is not UpDownBase)
		{
			SaveSettingsFromControls(showConfirmation: true);
			return true;
		}
		return base.ProcessCmdKey(ref msg, keyData);
	}
}
