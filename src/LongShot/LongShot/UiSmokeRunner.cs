using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace LongShot;

internal static class UiSmokeRunner
{
	public static void Run()
	{
		ProbeRunner.UseUtf8Console();
		Console.WriteLine("=== UI 冒烟自检（后台，不显示窗口）===");
		bool ok = true;
		SettingsForm? form = null;
		try
		{
			form = new SettingsForm
			{
				SuppressTrayForTest = true
			};
			form.CreateControl();
			form.BuildAllTabsForTest();
			form.PerformLayout();
			Console.WriteLine("  PASS：设置窗体构造、句柄创建、热键管理器初始化均无异常。");
			Console.WriteLine("  当前热键 = " + (form.Hotkeys?.Current?.Display ?? "(未设置)"));
			Console.WriteLine($"  配置文件 = {HotkeyConfig.FilePath}（存在：{File.Exists(HotkeyConfig.FilePath)}）");
			using (RegionSelectorForm selector = new RegionSelectorForm())
			{
				Console.WriteLine($"  PASS：选区窗口构造正常，覆盖范围 {selector.Bounds.Width}×{selector.Bounds.Height}（未显示）");
			}
			bool compact = form.PageCountForTest == 2 && form.SegmentsForTest.ItemCount == 2;
			bool fixedRegionOk;
			using (FixedRegionDialog dialog = new FixedRegionDialog(new AppSettings
			{
				FixedLeft = 117,
				FixedTop = 69,
				FixedBottom = 240
			}))
			{
				dialog.CreateControl();
				fixedRegionOk = dialog.FixedLeft == 117
					&& dialog.FixedRight == 0
					&& dialog.FixedTop == 69
					&& dialog.FixedBottom == 240;
				Console.WriteLine(fixedRegionOk
					? "  PASS：固定区域对话框可创建并回填（左 117、顶 69、底 240）。"
					: $"  FAIL：固定区域对话框回填异常（左={dialog.FixedLeft} 右={dialog.FixedRight} 顶={dialog.FixedTop} 底={dialog.FixedBottom}）。");
			}
			var preserved = form.CheckFixedSettingsForTest(new AppSettings
			{
				FixedLeft = 117, FixedRight = 95, FixedTop = 69, FixedBottom = 240
			});
			bool retained = preserved.FixedLeft == 117 && preserved.FixedRight == 95
				&& preserved.FixedTop == 69 && preserved.FixedBottom == 240;
			using (var dialog = new FixedRegionDialog(preserved))
			{
				dialog.ResetToAutomatic();
				retained &= dialog.FixedLeft == 0 && dialog.FixedRight == 0
					&& dialog.FixedTop == 0 && dialog.FixedBottom == 0;
			}
			fixedRegionOk &= retained;
			Console.WriteLine(retained ? "  PASS：普通设置保留四侧固定值，全部自动可重置。" : "  FAIL：固定区域设置丢失或重置失败。");
			TextBox? folderBox = FindControlByAccessibleName(form, "截图保存目录") as TextBox;
			bool folderHintVisible = folderBox?.PlaceholderText.Contains("LongShot", StringComparison.Ordinal) == true;
			bool focusCuesSuppressed = true;
			VerifyFocusCues(form, ref focusCuesSuppressed);
			form.SelectPageForTest(1);
			bool advancedSelected = form.SelectedPageNameForTest == "高级";
			form.SelectPageForTest(0);
			bool returnedToCommon = form.SelectedPageNameForTest == "通用";
			Rectangle[] workingAreas =
			{
				new Rectangle(0, 0, 1920, 1080),
				new Rectangle(-1920, 0, 1920, 1080)
			};
			bool offscreenDetected = !SettingsForm.IsReachableOnWorkingAreas(new Rectangle(-10000, -10000, 660, 440), workingAreas);
			bool onscreenAccepted = SettingsForm.IsReachableOnWorkingAreas(new Rectangle(100, 100, 660, 440), workingAreas);
			Console.WriteLine(compact
				? "  PASS：设置界面已精简为“通用 / 高级”两个页面。"
				: $"  FAIL：设置页面数量异常：{form.PageCountForTest}");
			Console.WriteLine((advancedSelected && returnedToCommon)
				? "  PASS：通用页与高级页可正常切换并返回顶部。"
				: $"  FAIL：页面切换异常（高级={advancedSelected}，返回通用={returnedToCommon}）。");
			Console.WriteLine((offscreenDetected && onscreenAccepted)
				? "  PASS：设置窗口离开所有显示器时会被识别并可重新居中。"
				: $"  FAIL：显示器可见性判断异常（离屏={offscreenDetected}，屏内={onscreenAccepted}）。");
			Console.WriteLine(folderHintVisible
				? "  PASS：保存位置为空时会显示默认图片目录提示。"
				: "  FAIL：保存位置缺少默认目录提示。");
			Console.WriteLine(focusCuesSuppressed
				? "  PASS：自绘按钮已关闭系统焦点矩形，启动时不会出现额外边框。"
				: "  FAIL：仍有自绘按钮会绘制系统焦点矩形。");
			ok = compact
				&& fixedRegionOk
				&& folderHintVisible
				&& advancedSelected
				&& returnedToCommon
				&& offscreenDetected
				&& onscreenAccepted
				&& focusCuesSuppressed;
		}
		catch (Exception ex)
		{
			ok = false;
			Console.WriteLine("  FAIL：后台 UI 自检异常 " + ex);
		}
		finally
		{
			if (form != null)
			{
				form.Close();
				form.Dispose();
			}
		}
		ok &= CheckClearHotkey();
		if (!ok)
		{
			Environment.ExitCode = 1;
		}
	}

	private static bool CheckClearHotkey()
	{
		string filePath = HotkeyConfig.FilePath;
		string backupPath = filePath + ".bak";
		string legacyPath = HotkeyConfig.LegacyPath;
		string? content = File.Exists(filePath) ? File.ReadAllText(filePath) : null;
		string? backupContent = File.Exists(backupPath) ? File.ReadAllText(backupPath) : null;
		string? legacyContent = File.Exists(legacyPath) ? File.ReadAllText(legacyPath) : null;
		bool pass;
		try
		{
			bool saved = new HotkeyConfig(HotkeyModifiers.Control, Keys.F9).Save();
			HotkeyConfig? reloaded = HotkeyConfig.Load();
			bool roundTrip = reloaded != null && reloaded.Modifiers == HotkeyModifiers.Control && reloaded.Key == Keys.F9;
			string? savedTo = HotkeyConfig.SavedTo;
			bool cleared = HotkeyConfig.Clear(out string? clearError);
			HotkeyConfig? afterClear = HotkeyConfig.Load();
			bool removed = cleared
				&& (savedTo == null || !File.Exists(savedTo))
				&& !File.Exists(backupPath)
				&& !File.Exists(legacyPath)
				&& HotkeyConfig.SavedTo == null;
			bool reloadRemoved = afterClear == null;
			pass = saved && roundTrip && removed && reloadRemoved;
			Console.WriteLine(pass
				? "  PASS：快捷键配置可写入、重读并清除（" + savedTo + "）"
				: $"  FAIL：快捷键配置异常（写入={saved}\u3000重读={roundTrip}\u3000路径={savedTo}\u3000删除={removed}\u3000重载={reloadRemoved}\u3000错误={clearError}）");
		}
		catch (Exception ex)
		{
			pass = false;
			Console.WriteLine("  FAIL：快捷键配置自检异常 " + ex);
		}
		finally
		{
			HotkeyConfig.Clear();
			TryRestore(filePath, content);
			TryRestore(backupPath, backupContent);
			TryRestore(legacyPath, legacyContent);
		}
		return pass;
	}

	private static void TryRestore(string path, string? content)
	{
		if (content == null)
		{
			return;
		}
		try
		{
			string? directoryName = Path.GetDirectoryName(path);
			if (!string.IsNullOrEmpty(directoryName))
			{
				Directory.CreateDirectory(directoryName);
			}
			File.WriteAllText(path, content);
		}
		catch
		{
		}
	}

	private static Control? FindControlByAccessibleName(Control parent, string accessibleName)
	{
		if (string.Equals(parent.AccessibleName, accessibleName, StringComparison.Ordinal))
		{
			return parent;
		}
		foreach (Control child in parent.Controls)
		{
			Control? match = FindControlByAccessibleName(child, accessibleName);
			if (match != null)
			{
				return match;
			}
		}
		return null;
	}

	private static void VerifyFocusCues(Control parent, ref bool allSuppressed)
	{
		if (parent is PillButton button && button.SystemFocusCueEnabledForTest)
		{
			allSuppressed = false;
		}
		foreach (Control child in parent.Controls)
		{
			VerifyFocusCues(child, ref allSuppressed);
		}
	}
}
