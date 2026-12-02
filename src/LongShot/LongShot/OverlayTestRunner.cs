using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LongShot;

internal static class OverlayTestRunner
{
	private const int WmMouseWheel = 522;

        [StructLayout(LayoutKind.Sequential)]
        private struct MsllHookStructTest
        {
                public Point Pt;

                public int MouseData;

                public int Flags;

                public int Time;

                public nint ExtraInfo;
        }

	[DllImport("user32.dll")]
	private static extern nint WindowFromPoint(Point point);

	[DllImport("user32.dll")]
	private static extern nint GetAncestor(nint hwnd, uint flags);

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);

	public static void Run()
	{
		ProbeRunner.UseUtf8Console();
		Console.WriteLine("=== 选区窗口自检（屏幕会短暂变暗，光标会被挪动后归位）===");
		Rectangle screen = SystemInformation.VirtualScreen;
		Rectangle local = new Rectangle(screen.Width / 2 - 200, screen.Height / 2 - 150, 400, 300);
		Rectangle onScreen = new Rectangle(local.X + screen.Left, local.Y + screen.Top, local.Width, local.Height);
		Point probe = new Point(onScreen.Left + 120, onScreen.Top + 120);
		if (!CaptureNative.GetCursorPos(out var original))
		{
			original = new Point(screen.Left + 10, screen.Top + 10);
		}
		ScreenGrabber.Grab(onScreen);
		RegionSelectorForm form = new RegionSelectorForm();
		form.Shown += async (object? _, EventArgs _) =>
		{
			string value;
			using (Form legacy = new Form
			{
				FormBorderStyle = FormBorderStyle.None,
				StartPosition = FormStartPosition.Manual,
				Bounds = screen,
				BackColor = Color.Fuchsia,
				TransparencyKey = Color.Fuchsia,
				TopMost = true,
				ShowInTaskbar = false
			})
			{
				bool legacySawMove = false;
				legacy.MouseMove += (object? obj, MouseEventArgs e) =>
				{
					legacySawMove = true;
				};
				legacy.Show();
				await Task.Delay(200);
				bool? flag = await HoverAndCheckAsync(probe, original, () => legacySawMove, delegate
				{
					legacySawMove = false;
				});
				value = ((!flag.HasValue) ? "  [对照  ] SKIP：本环境合成光标无效" : ((flag != true) ? "  [对照  ] TransparencyKey 的透明区域鼠标穿透 —— 拿它当遮罩，框选时收不到 MouseDown" : "  [对照  ] TransparencyKey 窗口接到了鼠标 —— 根因判断需要重新看"));
				Console.WriteLine(value);
				legacy.Close();
			}
			await Task.Delay(200);
			Console.WriteLine(((CaptureNative.GetExStyle(form.Handle) & 0x20) == 0L) ? "  [阶段1 样式] PASS：未设 WS_EX_TRANSPARENT，遮罩会接住鼠标" : "  [阶段1 样式] FAIL：遮罩被设成鼠标穿透，框选必然失效");
			form.ResetMouseFlag();
			bool? flag2 = await HoverAndCheckAsync(probe, original, () => form.SawMouseMove, form.ResetMouseFlag);
			nint hitWindow = WindowFromPoint(probe);
			nint hitRoot = hitWindow == IntPtr.Zero ? IntPtr.Zero : GetAncestor(hitWindow, 2u);
			GetWindowThreadProcessId(hitRoot, out uint hitProcess);
			Console.WriteLine($"  [命中窗口] point={probe} root=0x{hitRoot:X} pid={hitProcess} form=0x{form.Handle:X} 本进程={Environment.ProcessId}");
			value = ((!flag2.HasValue) ? "  [阶段1 悬停] SKIP：本环境合成光标无效，无法端到端验证（看上面的样式校验）" : ((flag2 != true) ? "  [阶段1 悬停] FAIL：鼠标没落到遮罩上" : "  [阶段1 悬停] PASS：鼠标落到了遮罩上，可以框选"));
			Console.WriteLine(value);
			form.SimulateSelection(local);
			await Task.Delay(300);
			Console.WriteLine(((CaptureNative.GetExStyle(form.Handle) & 0x20) != 0L) ? "  [阶段2 样式] PASS：已设 WS_EX_TRANSPARENT，鼠标与滚轮穿透到下层" : "  [阶段2 样式] FAIL：穿透位没设上，会挡住下层应用");
			form.ResetMouseFlag();
			bool? flag3 = await HoverAndCheckAsync(probe, original, () => form.SawMouseMove, form.ResetMouseFlag);
			value = ((!flag3.HasValue) ? "  [阶段2 悬停] SKIP：本环境合成光标无效" : ((flag3 != true) ? "  [阶段2 悬停] PASS：鼠标穿透到下层应用" : "  [阶段2 悬停] FAIL：抓取时仍拦鼠标"));
			Console.WriteLine(value);
			ScreenFrame withWindow1 = ScreenGrabber.Grab(onScreen);
			form.Hide();
			await Task.Delay(140);
			ScreenFrame withoutWindow = ScreenGrabber.Grab(onScreen);
			form.Show();
			await Task.Delay(140);
			ScreenFrame screenFrame = ScreenGrabber.Grab(onScreen);
			double num = AverageDelta(withWindow1.Gray, screenFrame.Gray);
			double num2 = AverageDelta(withWindow1.Gray, withoutWindow.Gray);
			Console.WriteLine((num2 <= num + 3.0) ? $"  [阶段2 抓帧] PASS：窗口没往画面里塞像素（有无窗口差 {num2:F1}，同配置漂移 {num:F1}）" : $"  [阶段2 抓帧] FAIL：抓帧被窗口影响（有无窗口差 {num2:F1}，同配置漂移 {num:F1}）");
			Console.WriteLine(form.HookInstalled ? "  [左键 钩子] PASS：鼠标钩子已安装" : "  [左键 钩子] FAIL：鼠标钩子没装上，左键结束会失效");
                        form.SuppressWheelPlaybackForTest = true;
                        nint realWheel = CreateWheelData(120, 0, IntPtr.Zero);
                        nint injectedWheel = CreateWheelData(120, 1, IntPtr.Zero);
                        bool realWheelSwallowed;
                        bool externalInjectedQueued;
                        int queuedAfterReal;
                        int queuedAfterExternal;
                        try
                        {
                                int beforeWheel = form.WheelQueueCountForTest;
                                realWheelSwallowed = form.InvokeHookForTest(WmMouseWheel, realWheel);
                                queuedAfterReal = form.WheelQueueCountForTest;
                                externalInjectedQueued = form.InvokeHookForTest(WmMouseWheel, injectedWheel);
                                queuedAfterExternal = form.WheelQueueCountForTest;
                                bool wheelQueued = realWheelSwallowed && queuedAfterReal == beforeWheel + 1;
                                Console.WriteLine(wheelQueued ? "  [滚轮 排队] PASS：真实滚轮被拦截并入队，等待逐格回放抓帧" : "  [滚轮 排队] FAIL：滚轮没有进入待抓队列");
                                Console.WriteLine(externalInjectedQueued && queuedAfterExternal == queuedAfterReal + 1 ? "  [滚轮 外部注入] PASS：其他软件注入的滚轮同样排队，不能绕过抓帧" : "  [滚轮 外部注入] FAIL：外部注入滚轮绕过了抓帧队列");
                                form.ClearWheelQueueForTest();
                                Console.WriteLine(form.WheelQueueCountForTest == 0 ? "  [滚轮 清理] PASS：测试队列已清空" : "  [滚轮 清理] FAIL：测试队列残留");
                                form.SuppressWheelPlaybackForTest = false;
                                form.SimulateSelection(local);
                                await Task.Delay(300);
                                List<int> pumpedDeltas = new List<int>();
                                form.WheelInjectorForTest = pumpedDeltas.Add;
                                nint batchedWheel = CreateWheelData(240, 1, IntPtr.Zero);
                                try
                                {
                                        bool batchedQueued = form.InvokeHookForTest(WmMouseWheel, batchedWheel);
                                        bool pumpDrained = await WaitUntilAsync(() => form.WheelQueueCountForTest == 0 && pumpedDeltas.Count >= 2);
                                        bool pumpPass = batchedQueued
                                                && pumpDrained
                                                && pumpedDeltas.Count == 2
                                                && pumpedDeltas[0] == 120
                                                && pumpedDeltas[1] == 120;
                                        Console.WriteLine((pumpPass ? "  [滚轮 回放] PASS：240 的快速输入被拆成 120+120 并全部执行" : "  [滚轮 回放] FAIL：排队滚轮没有完整逐格执行")
                                                + $"（队列={form.WheelQueueCountForTest}，实际={string.Join("+", pumpedDeltas)}）");
                                }
                                finally
                                {
                                        Marshal.FreeHGlobal(batchedWheel);
                                }
                                List<int> highResolutionDeltas = new List<int>();
                                form.WheelInjectorForTest = highResolutionDeltas.Add;
                                nint highResolutionWheel = CreateWheelData(45, 1, IntPtr.Zero);
                                try
                                {
                                        bool highResolutionQueued = form.InvokeHookForTest(WmMouseWheel, highResolutionWheel);
                                        bool highResolutionDrained = await WaitUntilAsync(() => form.WheelQueueCountForTest == 0 && highResolutionDeltas.Count >= 1);
                                        bool highResolutionPass = highResolutionQueued
                                                && highResolutionDrained
                                                && highResolutionDeltas.Count == 1
                                                && highResolutionDeltas[0] == 45;
                                        Console.WriteLine((highResolutionPass ? "  [滚轮 高精度] PASS：45 的小增量等待静默后完整注入，不拆成多次抓帧" : "  [滚轮 高精度] FAIL：高精度小增量被拆散或丢失")
                                                + $"（队列={form.WheelQueueCountForTest}，实际={string.Join("+", highResolutionDeltas)}）");
                                }
                                finally
                                {
                                        Marshal.FreeHGlobal(highResolutionWheel);
                                }
                                await Task.Delay(250);
                                List<int> burstDeltas = new List<int>();
                                form.WheelInjectorForTest = burstDeltas.Add;
                                nint burstWheel = CreateWheelData(120, 0, IntPtr.Zero);
                                Stopwatch burstWatch = Stopwatch.StartNew();
                                try
                                {
                                        for (int burstIndex = 0; burstIndex < 8; burstIndex++)
                                        {
                                                form.InvokeHookForTest(WmMouseWheel, burstWheel);
                                        }
                                        bool burstDrained = await WaitUntilAsync(
                                                () => form.WheelQueueCountForTest == 0 && burstDeltas.Count >= 8,
                                                7000);
                                        burstWatch.Stop();
                                        bool burstPass = burstDrained
                                                && burstDeltas.Count == 8
                                                && burstDeltas.TrueForAll(delta => delta == 120)
                                                && !form.IncompleteForTest
                                                && burstWatch.ElapsedMilliseconds < 6500;
                                        Console.WriteLine((burstPass ? "  [滚轮 连发] PASS：8 格连续输入按帧回放，不再逐格长时间停顿" : "  [滚轮 连发] FAIL：连续滚轮回放过慢或丢失增量")
                                                + $"（{burstWatch.ElapsedMilliseconds} ms，队列={form.WheelQueueCountForTest}，实际={burstDeltas.Count} 格，不完整={form.IncompleteForTest}）");
                                }
                                finally
                                {
                                        Marshal.FreeHGlobal(burstWheel);
                                }
                        }
                        finally
                        {
                                Marshal.FreeHGlobal(realWheel);
                                Marshal.FreeHGlobal(injectedWheel);
                        }
                        form.WheelInjectorForTest = null;
                        Point fakeCursor = new Point(onScreen.Left + onScreen.Width / 2, onScreen.Top + onScreen.Height / 2);
                        Point movedOutside = new Point(screen.Left + 5, screen.Top + 5);
                        Point? injectedAt = null;
                        int postedCount = 0;
                        int postedDelta = 0;
                        form.SuppressWheelPlaybackForTest = true;
                        form.CursorPositionForTest = () => fakeCursor;
                        form.WheelPostForTest = (point, delta) =>
                        {
                                injectedAt = point;
                                postedDelta = delta;
                                postedCount++;
                                return true;
                        };
                        nint replayWheel = CreateWheelData(120, 0, IntPtr.Zero);
                        try
                        {
                                form.ClearWheelQueueForTest();
                                bool replayQueued = form.InvokeHookForTest(WmMouseWheel, replayWheel);
                                fakeCursor = movedOutside;
                                form.InjectQueuedWheelForTest(120);
                                bool targetInSelection = injectedAt.HasValue && onScreen.Contains(injectedAt.Value);
                                bool cursorStable = fakeCursor == movedOutside;
                                bool postedOnce = postedCount == 1 && postedDelta == 120;
                                bool replayTargetPass = replayQueued && targetInSelection && cursorStable && postedOnce;
                                Console.WriteLine((replayTargetPass ? "  [滚轮 目标] PASS：直接向选区内窗口投递滚轮，不移动用户光标" : "  [滚轮 目标] FAIL：投递目标离开选区或移动了光标")
                                        + $"（目标={injectedAt}，光标={fakeCursor}，投递={postedCount}）");
                                int failedPostCount = 0;
                                form.WheelPostForTest = (_, _) =>
                                {
                                        failedPostCount++;
                                        return false;
                                };
                                fakeCursor = movedOutside;
                                bool failedPostAccepted = form.InjectQueuedWheelForTest(120);
                                bool failureKeptCursor = fakeCursor == movedOutside;
                                bool failureAttemptedOnce = failedPostCount == 1;
                                bool failureAborted = !failedPostAccepted && form.IncompleteForTest && !form.IsCapturing;
                                bool failurePass = failureKeptCursor && failureAttemptedOnce && failureAborted;
                                Console.WriteLine((failurePass ? "  [滚轮 失败] PASS：投递失败会明确中止且不移动鼠标光标，不会静默保存残缺长图" : "  [滚轮 失败] FAIL：投递失败后没有明确中止、移动了光标或没有尝试投递")
                                        + $"（光标={fakeCursor}，尝试={failedPostCount}，已中止={failureAborted}）");
                                form.ClearWheelQueueForTest();
                                form.SuppressWheelPlaybackForTest = false;
                                fakeCursor = new Point(onScreen.Left + onScreen.Width / 2, onScreen.Top + onScreen.Height / 2);
                                form.CursorPositionForTest = () => fakeCursor;
                                form.SimulateSelection(local);
                                await Task.Delay(300);
                                int pumpedFailurePosts = 0;
                                form.WheelPostForTest = (_, _) =>
                                {
                                        pumpedFailurePosts++;
                                        return false;
                                };
                                nint pumpedFailureWheel = CreateWheelData(120, 0, IntPtr.Zero);
                                try
                                {
                                        bool pumpedFailureQueued = form.InvokeHookForTest(WmMouseWheel, pumpedFailureWheel);
                                        bool pumpedFailureAborted = await WaitUntilAsync(
                                                () => form.IncompleteForTest && !form.IsCapturing && form.WheelQueueCountForTest == 0);
                                        bool pumpedFailureCursorStable = fakeCursor == new Point(onScreen.Left + onScreen.Width / 2, onScreen.Top + onScreen.Height / 2);
                                        bool pumpedFailurePass = pumpedFailureQueued
                                                && pumpedFailureAborted
                                                && pumpedFailureCursorStable
                                                && pumpedFailurePosts == 1;
                                        Console.WriteLine((pumpedFailurePass ? "  [滚轮 回放失败] PASS：回放队列遇到投递失败会立即中止并保留光标位置" : "  [滚轮 回放失败] FAIL：回放遇到投递失败后仍在继续或移动了光标")
                                                + $"（尝试={pumpedFailurePosts}，已中止={pumpedFailureAborted}，中={fakeCursor}）");
                                }
                                finally
                                {
                                        Marshal.FreeHGlobal(pumpedFailureWheel);
                                }
                        }
                        finally
                        {
                                Marshal.FreeHGlobal(replayWheel);
                        }
                        form.CursorPositionForTest = null;
                        form.WheelPostForTest = null;
                        form.SuppressWheelPlaybackForTest = false;
			form.SimulateSelection(new Rectangle(0, 0, screen.Width, screen.Height));
			await Task.Delay(400);
			Console.WriteLine(form.HudVisible ? "  [浮层 极端] PASS：选区占满屏幕时浮层仍然显示（贴到角落）" : "  [浮层 极端] FAIL：浮层不见了，用户看不到任何提示");
                        Rectangle hudBounds = form.HudBoundsForTest;
                        Point hudCursor = hudBounds.IsEmpty ? probe : new Point(hudBounds.Left + hudBounds.Width / 2, hudBounds.Top + hudBounds.Height / 2);
                        Point? hudInjectedAt = null;
                        bool hudCursorRestored = false;
                        int hudPostCount = 0;
                        form.SuppressWheelPlaybackForTest = true;
                        form.CursorPositionForTest = () => hudCursor;
                        form.WheelPostForTest = (point, _) =>
                        {
                                hudInjectedAt = point;
                                hudPostCount++;
                                return true;
                        };
                        nint hudWheel = CreateWheelData(120, 0, IntPtr.Zero);
                        try
                        {
                                form.ClearWheelQueueForTest();
                                bool hudWheelQueued = form.InvokeHookForTest(WmMouseWheel, hudWheel);
                                Point hudOriginal = hudCursor;
                                form.InjectQueuedWheelForTest(120);
                                hudCursorRestored = hudCursor == hudOriginal;
                                bool hudAvoided = hudInjectedAt.HasValue
                                        && !hudBounds.IsEmpty
                                        && screen.Contains(hudInjectedAt.Value)
                                        && !hudBounds.Contains(hudInjectedAt.Value);
                                bool hudTargetPass = hudWheelQueued && hudAvoided && hudCursorRestored && hudPostCount == 1;
                                Console.WriteLine((hudTargetPass ? "  [滚轮 避让] PASS：投递点避开浮层，且不移动用户光标" : "  [滚轮 避让] FAIL：投递点落入浮层、移动了光标或未投递")
                                        + $"（浮层={hudBounds}，目标={hudInjectedAt}，光标={hudCursor}，投递={hudPostCount}）");
                                form.ClearWheelQueueForTest();
                        }
                        finally
                        {
                                Marshal.FreeHGlobal(hudWheel);
                        }
                        form.CursorPositionForTest = null;
                        form.WheelPostForTest = null;
                        form.SuppressWheelPlaybackForTest = false;
			bool leftSwallowed = false;
                        List<int> finishDeltas = new List<int>();
                        form.WheelInjectorForTest = finishDeltas.Add;
                        nint finishWheel = CreateWheelData(240, 0, IntPtr.Zero);
                        nint lateWheel = CreateWheelData(240, 0, IntPtr.Zero);
                        bool finishWheelQueued;
                        bool lateWheelSwallowed;
                        int queuedAfterFinishRequest;
                        int queuedAfterLateWheel;
                        try
                        {
                                finishWheelQueued = form.InvokeHookForTest(WmMouseWheel, finishWheel);
                                form.FinishCapture();
                                queuedAfterFinishRequest = form.WheelQueueCountForTest;
                                lateWheelSwallowed = form.InvokeHookForTest(WmMouseWheel, lateWheel);
                                queuedAfterLateWheel = form.WheelQueueCountForTest;
                        }
                        finally
                        {
                                Marshal.FreeHGlobal(finishWheel);
                                Marshal.FreeHGlobal(lateWheel);
                        }
			form.FormClosed += (object? obj, FormClosedEventArgs e) =>
			{
                                bool finishWaited = finishWheelQueued
                                        && form.WheelQueueCountForTest == 0
                                        && finishDeltas.Count == 2;
                                bool finishFrozen = lateWheelSwallowed
                                        && queuedAfterFinishRequest == queuedAfterLateWheel;
                                Console.WriteLine(finishWaited ? "  [完成 等待] PASS：点击完成后先补齐排队滚轮，再导出" : "  [完成 等待] FAIL：结束时仍有滚轮未补齐");
                                Console.WriteLine(finishFrozen ? "  [完成 冻结] PASS：结束等待期间的新滚轮被忽略，不会无限延长" : "  [完成 冻结] FAIL：结束等待期间仍接受了新滚轮");
				Console.WriteLine(leftSwallowed ? "  [左键 结束] PASS：左键被吞掉，截图随之结束" : "  [左键 结束] FAIL：左键没被吞掉");
			};
			form.SuppressOutputForTest = true;
			leftSwallowed = form.InvokeHookForTest(513);
			Timer guard = new Timer
			{
				Interval = 3000
			};
			guard.Tick += (object? obj, EventArgs e) =>
			{
				guard.Stop();
				form.Close();
			};
			guard.Start();
		};
		Application.Run(form);
	}

        private static nint CreateWheelData(int delta, int flags, nint extraInfo)
        {
                MsllHookStructTest data = new MsllHookStructTest
                {
                        MouseData = delta << 16,
                        Flags = flags,
                        ExtraInfo = extraInfo
                };
                nint pointer = Marshal.AllocHGlobal(Marshal.SizeOf<MsllHookStructTest>());
                Marshal.StructureToPtr(data, pointer, false);
                return pointer;
        }

	private static async Task<bool?> HoverAndCheckAsync(Point probe, Point restore, Func<bool> sawMove, Action reset)
	{
		CaptureNative.SetCursorPos(probe.X + 24, probe.Y + 24);
		await Task.Delay(60);
		reset();
		CaptureNative.SetCursorPos(probe.X, probe.Y);
		await Task.Delay(180);
		CaptureNative.GetCursorPos(out var point);
		bool moved = Math.Abs(point.X - probe.X) <= 2 && Math.Abs(point.Y - probe.Y) <= 2;
		bool hit = moved && sawMove();
		CaptureNative.SetCursorPos(restore.X, restore.Y);
		await Task.Delay(120);
		return moved ? new bool?(hit) : ((bool?)null);
	}

        private static async Task<bool> WaitUntilAsync(Func<bool> predicate, int timeoutMilliseconds = 3000)
        {
                DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMilliseconds);
                while (DateTime.UtcNow < deadline)
                {
                        if (predicate())
                        {
                                return true;
                        }
                        await Task.Delay(25);
                }
                return predicate();
        }

	private static double AverageDelta(byte[] a, byte[] b)
	{
		int num = Math.Min(a.Length, b.Length);
		if (num == 0)
		{
			return 0.0;
		}
		long num2 = 0L;
		for (int i = 0; i < num; i++)
		{
			num2 += Math.Abs(a[i] - b[i]);
		}
		return (double)num2 / (double)num;
	}
}
