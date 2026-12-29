using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LongShot;

internal static class UiShotRunner
{
	private const int GwlExstyle = -20;

	private const int WsExNoActivate = 0x08000000;

	private const int WsExToolWindow = 0x00000080;

	[DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
	private static extern nint GetWindowLongPtr64(nint hWnd, int nIndex);

	[DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
	private static extern nint SetWindowLongPtr64(nint hWnd, int nIndex, nint dwNewLong);

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(nint hWnd, out uint processId);

	public static void Run()
	{
		ProbeRunner.UseUtf8Console();
		Console.WriteLine("=== UI 截图自检（后台离屏渲染，不抢焦点）===");
		SettingsForm? form = null;
		try
		{
			form = new SettingsForm
			{
				SuppressTrayForTest = true,
				SuppressActivationForTest = true,
				SuppressHotkeyRegistrationForTest = true
			};
			form.CreateControl();
			form.BuildAllTabsForTest();
			form.PerformLayout();
			PrepareOffscreen(form);
			VerifyNoForegroundHijack();
			VerifyNoHotkeyRegistration(form);
			form.SelectPageForTest(0);
			Application.DoEvents();
			form.PerformLayout();
			SaveForm(form, "ui-preview.png");
			Size normalSize = form.Size;
			form.Size = form.MinimumSize;
			for (int page = 0; page < form.PageCountForTest; page++)
			{
				form.SelectPageForTest(page);
				Application.DoEvents();
				form.PerformLayout();
				if (form.CurrentPageHasScrollbarsForTest)
				{
					throw new InvalidOperationException($"最小窗口下第 {page + 1} 页出现滚动条。");
				}
				SaveForm(form, "ui-minimum-" + page + ".png");
			}
			form.SelectPageForTest(0);
			form.Size = normalSize;
			Application.DoEvents();
			form.PerformLayout();
			for (int page = 1; page < form.PageCountForTest; page++)
			{
				form.SelectPageForTest(page);
				Application.DoEvents();
				form.PerformLayout();
				SaveForm(form, "ui-tab-" + page + ".png");
			}
			form.SelectPageForTest(0);
			Application.DoEvents();
			form.PerformLayout();
			SaveForm(form, "ui-tab-0-return.png");
			using (var dialog = new FixedRegionDialog(new AppSettings { FixedTop = 69, FixedBottom = 240 }))
			{
				PrepareOffscreen(dialog);
				VerifyNoForegroundHijack();
				SaveForm(dialog, "ui-fixed.png");
				dialog.Hide();
			}
			int doneClicks = 0;
			int cancelClicks = 0;
			using CaptureHud captureHud = new CaptureHud(
				() => doneClicks++,
				() => cancelClicks++,
				excludeFromCapture: false);
			captureHud.SetBounds(100, 100, CaptureHud.HudWidth, CaptureHud.HudHeight);
			captureHud.CreateControl();
			Size hudSize = captureHud.PreferredHudSize;
			captureHud.SetBounds(100, 100, hudSize.Width, hudSize.Height);
			captureHud.UpdateStatus(12, 1834, 2, limitReached: false);
			captureHud.PerformLayout();
			PrepareOffscreen(captureHud);
			VerifyNoForegroundHijack();
			captureHud.ClickDoneForTest();
			if (doneClicks != 1 || cancelClicks != 0)
			{
				throw new InvalidOperationException("浮层“完成”按钮点击没有触发完成回调。");
			}
			Rectangle hudClient = new Rectangle(Point.Empty, captureHud.ClientSize);
			Rectangle cancelBounds = captureHud.CancelBoundsForTest;
			Rectangle doneBounds = captureHud.DoneBoundsForTest;
			if (!hudClient.Contains(cancelBounds)
				|| !hudClient.Contains(doneBounds)
				|| cancelBounds.Right > doneBounds.Left)
			{
				throw new InvalidOperationException("浮层按钮布局超出客户区或“完成”不在右侧。");
			}
			Console.WriteLine("  PASS：浮层“完成”按钮位于右侧、完整可见并可触发完成回调。");
			SaveForm(captureHud, "hud-preview.png");
			captureHud.Hide();
		}
		catch (Exception ex)
		{
			Environment.ExitCode = 1;
			Console.WriteLine("  FAIL：后台 UI 截图失败 " + ex);
		}
		finally
		{
			if (form != null)
			{
				form.Hide();
				form.Close();
				form.Dispose();
			}
		}
	}

	private static void SaveForm(Form form, string fileName)
	{
		using Bitmap bitmap = new Bitmap(form.Width, form.Height);
		form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
		string path = Path.Combine(AppContext.BaseDirectory, fileName);
		bitmap.Save(path, ImageFormat.Png);
		Console.WriteLine($"  PASS：{fileName}（{bitmap.Width}×{bitmap.Height}）");
	}

	private static void PrepareOffscreen(Form form)
	{
		form.StartPosition = FormStartPosition.Manual;
		form.Location = new Point(-32000, -32000);
		form.ShowInTaskbar = false;
		form.TopMost = false;
		long style = ((nint)GetWindowLongPtr64(form.Handle, GwlExstyle)).ToInt64();
		SetWindowLongPtr64(form.Handle, GwlExstyle, new nint(style | WsExNoActivate | WsExToolWindow));
		form.Show();
		Application.DoEvents();
		form.PerformLayout();
	}

	private static void VerifyNoForegroundHijack()
	{
		nint foreground = GetForegroundWindow();
		if (foreground == IntPtr.Zero)
		{
			return;
		}
		GetWindowThreadProcessId(foreground, out uint processId);
		if (processId == Environment.ProcessId)
		{
			throw new InvalidOperationException("离屏自检把自己变成了前台窗口，已中止。");
		}
	}

	private static void VerifyNoHotkeyRegistration(SettingsForm form)
	{
		if (form.Hotkeys?.Current != null)
		{
			throw new InvalidOperationException("离屏自检注册了全局热键，已中止。");
		}
	}
}
