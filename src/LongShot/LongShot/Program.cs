using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace LongShot;

internal static class Program
{
	private struct StartupInfo
	{
		public int cb;

		public nint lpReserved;

		public nint lpDesktop;

		public nint lpTitle;

		public int dwX;

		public int dwY;

		public int dwXSize;

		public int dwYSize;

		public int dwXCountChars;

		public int dwYCountChars;

		public int dwFillAttribute;

		public int dwFlags;

		public short wShowWindow;

		public short cbReserved2;

		public nint lpReserved2;

		public nint hStdInput;

		public nint hStdOutput;

		public nint hStdError;
	}

	private sealed class TeeWriter(TextWriter console, TextWriter file) : TextWriter
	{
		public override Encoding Encoding => console.Encoding;

		public override void Write(char value)
		{
			console.Write(value);
			file.Write(value);
		}

		public override void Write(string? value)
		{
			console.Write(value);
			file.Write(value);
		}

		public override void WriteLine(string? value)
		{
			console.WriteLine(value);
			file.WriteLine(value);
		}
	}

	private const int StartfUseShowWindow = 1;

	private static bool _suppressCrashUi;

	[DllImport("kernel32.dll")]
	private static extern nint GetConsoleWindow();

	[DllImport("user32.dll")]
	private static extern bool ShowWindow(nint hWnd, int nCmdShow);

	[STAThread]
	private static void Main(string[] args)
	{
		AppDomain.CurrentDomain.UnhandledException += (object _, UnhandledExceptionEventArgs e) =>
		{
			ReportCrash(e.ExceptionObject as Exception, uiThread: false);
		};
		string? requestedMode = args.FirstOrDefault((string item) => item.StartsWith("--", StringComparison.Ordinal))?.ToLowerInvariant();
		bool classic = IsClassicRequest(args);
#if DEBUG
		bool diagnostic = IsDiagnosticMode(requestedMode);
		string? text = requestedMode;
#else
		bool diagnostic = false;
		string? text = null;
		if (requestedMode != null && requestedMode != "--classic")
		{
			StartLog.Write("忽略仅在调试版可用的参数：" + requestedMode);
		}
#endif
		_suppressCrashUi = diagnostic;
		StartLog.Write($"=== 启动 pid={Environment.ProcessId} 模式={(diagnostic ? text : "ui")} 进程创建至今 {StartLog.SinceProcessStart()}");
		StartLog.Write("启动环境 " + DescribeLaunchEnvironment());
		if (!diagnostic && !SingleInstance.TryClaim())
		{
			StartLog.Write("单实例：已有实例，本次退出");
			if (SingleInstance.HasOlderInstance())
			{
				StartLog.Write("单实例：检测到不同路径的实例在运行（可能是更新前的旧版本）");
				MessageBox.Show(
					"检测到还有一个旧版 LongShot 正在运行（可能是更新前启动、一直驻留托盘的进程）。\n\n请右键任务栏托盘里的 LongShot 图标，选择「彻底退出」，然后再启动本版本。\n\n否则你用的仍是旧版本，修复不会生效。",
					"LongShot 需要重新启动",
					MessageBoxButtons.OK,
					MessageBoxIcon.Information);
			}
			return;
		}
		if (diagnostic)
		{
			MirrorDiagnosticsToFile();
		}
		else
		{
			nint consoleWindow = GetConsoleWindow();
			if (consoleWindow != IntPtr.Zero)
			{
				ShowWindow(consoleWindow, 0);
			}
		}
		try
		{
			InitWinForms();
		}
		catch (Exception ex)
		{
			StartLog.Write($"!!! 界面初始化失败，程序无法启动：{ex}");
			Environment.ExitCode = 1;
			ReportCrash(new InvalidOperationException("程序启动失败：界面初始化没能完成。\n\n详细信息已记录到：\n" + StartLog.FilePath + "\n\n若用的是单文件绿色版，通常是临时目录不可写或被杀毒软件拦截了解压——把程序换个目录（例如 D 盘）再试。", ex), uiThread: true);
			return;
		}
		AppSettings.ForceClassicMode = classic;
#if DEBUG
		if (RequiresVisualOptIn(text) && !VisualTestsAllowed())
		{
			Console.WriteLine("SKIP：该测试会显示窗口、读取屏幕或注入输入，默认不在后台运行。");
			Console.WriteLine("      如确实需要人工观察，请先设置 LONGSHOT_ALLOW_VISUAL_TESTS=1 再重新运行。");
			return;
		}
		switch (text)
		{
		case "--probe":
			ProbeRunner.Run();
			break;
		case "--selftest":
			SelftestRunner.Run();
			break;
		case "--uitest":
			UiSmokeRunner.Run();
			break;
		case "--stitchtest":
			StitchTestRunner.Run();
			break;
                case "--stitchstress":
                        StitchTestRunner.RunStress();
                        break;
		case "--tearprobe":
			TearProbeRunner.Run();
			break;
		case "--headlesscapturetest":
			HeadlessCaptureTestRunner.Run();
			break;
		case "--realwindowtest":
			RealWindowTestRunner.Run(Environment.GetEnvironmentVariable("LONGSHOT_REAL_WINDOW_TITLE") ?? "DeepSeek Harness");
			break;
		case "--datatest":
			DataTestRunner.Run();
			break;
		case "--grabtest":
			GrabTestRunner.Run();
			break;
		case "--overlaytest":
			OverlayTestRunner.Run();
			break;
		case "--livetest":
			LiveScrollTestRunner.Run();
			break;
		case "--livetestsmooth":
			LiveScrollTestRunner.RunSmooth();
			break;
		case "--livetestignored":
			LiveScrollTestRunner.RunIgnored();
			break;
		case "--uishot":
			UiShotRunner.Run();
			break;
		case "--uiborder":
			BorderProbeRunner.Run();
			break;
		case "--aligntest":
			AlignTestRunner.Run();
			break;
		case "--startuptest":
			StartupTestRunner.Run();
			break;
		case "--makeicon":
			IconMaker.Run();
			break;
		case "--pathtest":
			PathTestRunner.Run();
			break;
		case "--logprobe":
			LogPathProbe();
			return;
		case "--classic":
			break;
		default:
			if (text != null)
			{
				StartLog.Write("未知参数，按普通界面模式启动：" + text);
			}
			break;
		}
		if (diagnostic)
		{
			return;
		}
#endif
		try
		{
			Application.Run(new SettingsForm());
		}
		catch (Exception ex)
		{
			Environment.ExitCode = 1;
			StartLog.Write("!!! 设置主窗口运行失败：" + ex);
			ReportCrash(new InvalidOperationException(
				"程序无法继续运行。详细信息已记录到：\n" + StartLog.FilePath,
				ex), uiThread: true);
		}
	}

	private static bool IsClassicRequest(string[] args)
	{
		string? environment = Environment.GetEnvironmentVariable("LONGSHOT_CLASSIC");
		if (string.Equals(environment, "1", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(environment, "true", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(environment, "yes", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		return args.Any((string item) => string.Equals(item, "--classic", StringComparison.OrdinalIgnoreCase));
	}

#if DEBUG
	private static bool RequiresVisualOptIn(string? mode)
	{
		return mode is "--overlaytest" or "--selftest" or "--aligntest"
			or "--livetest" or "--livetestsmooth" or "--livetestignored";
	}

	private static bool VisualTestsAllowed()
	{
		return string.Equals(Environment.GetEnvironmentVariable("LONGSHOT_ALLOW_VISUAL_TESTS"), "1", StringComparison.OrdinalIgnoreCase);
	}

	private static bool IsDiagnosticMode(string? mode)
	{
                return mode is "--probe" or "--selftest" or "--uitest" or "--stitchtest" or "--stitchstress" or "--grabtest"
			or "--overlaytest" or "--livetest" or "--uishot" or "--aligntest" or "--startuptest" or "--makeicon"
                        or "--pathtest" or "--datatest" or "--logprobe" or "--livetestsmooth" or "--livetestignored"
			or "--headlesscapturetest" or "--tearprobe" or "--uiborder" or "--realwindowtest";
	}
#endif

	private static void LogPathProbe()
	{
		string contents = DescribeLogPaths();
		try
		{
			File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "_logprobe.txt"), contents);
		}
		catch
		{
			try
			{
				File.WriteAllText(Path.Combine(Path.GetTempPath(), "_logprobe.txt"), contents);
			}
			catch
			{
			}
		}
	}

	private static string DescribeLogPaths()
	{
		StringBuilder stringBuilder = new StringBuilder();
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(19, 1, stringBuilder2);
		handler.AppendLiteral("BaseDirectory    = ");
		handler.AppendFormatted(AppContext.BaseDirectory);
		stringBuilder3.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(19, 1, stringBuilder2);
		handler.AppendLiteral("CurrentDirectory = ");
		handler.AppendFormatted(Environment.CurrentDirectory);
		stringBuilder4.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder5 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(21, 1, stringBuilder2);
		handler.AppendLiteral("LocalAppData     = [");
		handler.AppendFormatted(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
		handler.AppendLiteral("]");
		stringBuilder5.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder6 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(21, 1, stringBuilder2);
		handler.AppendLiteral("AppData          = [");
		handler.AppendFormatted(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
		handler.AppendLiteral("]");
		stringBuilder6.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder7 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(21, 1, stringBuilder2);
		handler.AppendLiteral("GetTempPath      = [");
		handler.AppendFormatted(Path.GetTempPath());
		handler.AppendLiteral("]");
		stringBuilder7.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder8 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(21, 1, stringBuilder2);
		handler.AppendLiteral("StartLog.Folder  = [");
		handler.AppendFormatted(StartLog.Folder);
		handler.AppendLiteral("]");
		stringBuilder8.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder9 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(21, 1, stringBuilder2);
		handler.AppendLiteral("StartLog.FilePath= [");
		handler.AppendFormatted(StartLog.FilePath);
		handler.AppendLiteral("]");
		stringBuilder9.AppendLine(ref handler);
		stringBuilder.AppendLine();
		(string, string)[] array = new (string, string)[4]
		{
			("LocalAppData\\LongShot", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LongShot")),
			("AppData\\LongShot", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LongShot")),
			("Temp", Path.GetTempPath()),
			("exe 旁边", AppContext.BaseDirectory)
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (value, text) = array[i];
			try
			{
				Directory.CreateDirectory(text);
				string path = Path.Combine(text, ".probe");
				File.WriteAllText(path, "x");
				File.Delete(path);
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder10 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(10, 2, stringBuilder2);
				handler.AppendFormatted(value);
				handler.AppendLiteral(": 完全可写  (");
				handler.AppendFormatted(text);
				handler.AppendLiteral(")");
				stringBuilder10.AppendLine(ref handler);
			}
			catch (Exception ex)
			{
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder11 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(11, 4, stringBuilder2);
				handler.AppendFormatted(value);
				handler.AppendLiteral(": 失败 ");
				handler.AppendFormatted(ex.GetType().Name);
				handler.AppendLiteral(": ");
				handler.AppendFormatted(ex.Message);
				handler.AppendLiteral("  (");
				handler.AppendFormatted(text);
				handler.AppendLiteral(")");
				stringBuilder11.AppendLine(ref handler);
			}
		}
		stringBuilder.AppendLine();
		try
		{
			File.AppendAllText(StartLog.FilePath, string.Empty);
			stringBuilder.AppendLine("向 StartLog.FilePath 追加写入: 成功");
		}
		catch (Exception ex2)
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder12 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(31, 2, stringBuilder2);
			handler.AppendLiteral("向 StartLog.FilePath 追加写入: 失败 ");
			handler.AppendFormatted(ex2.GetType().Name);
			handler.AppendLiteral(": ");
			handler.AppendFormatted(ex2.Message);
			stringBuilder12.AppendLine(ref handler);
		}
		return stringBuilder.ToString();
	}

	private static void InitWinForms()
	{
		Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
		try
		{
			Application.EnableVisualStyles();
		}
		catch (Exception ex)
		{
			StartLog.Write("!!! 视觉样式启用失败，界面回退为经典外观（功能不受影响）：" + ex.Message);
		}
		Application.SetCompatibleTextRenderingDefault(defaultValue: false);
		Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
		Application.ThreadException += (object _, ThreadExceptionEventArgs e) =>
		{
			ReportCrash(e.Exception, uiThread: true);
		};
	}

	private static string DescribeLaunchEnvironment()
	{
		StringBuilder stringBuilder2;
		StringBuilder stringBuilder = (stringBuilder2 = new StringBuilder());
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(4, 1, stringBuilder2);
		handler.AppendLiteral("exe=");
		handler.AppendFormatted(Path.GetFileName(Application.ExecutablePath));
		stringBuilder3.Append(ref handler);
#if DEBUG
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(8, 1, stringBuilder2);
		handler.AppendLiteral(" | 基础目录=");
		handler.AppendFormatted(AppContext.BaseDirectory);
		stringBuilder4.Append(ref handler);
#else
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(8, 1, stringBuilder2);
		handler.AppendLiteral(" | 架构=");
		handler.AppendFormatted(RuntimeInformation.ProcessArchitecture);
		stringBuilder4.Append(ref handler);
#endif
#if DEBUG
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder5 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(8, 1, stringBuilder2);
		handler.AppendLiteral(" | 当前目录=");
		handler.AppendFormatted(Environment.CurrentDirectory);
		stringBuilder5.Append(ref handler);
#endif
#if DEBUG
		string[] value = Environment.GetCommandLineArgs().Skip(1).ToArray();
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder6 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(8, 1, stringBuilder2);
		handler.AppendLiteral(" | 参数=[");
		handler.AppendFormatted(string.Join(' ', value));
		handler.AppendLiteral("]");
		stringBuilder6.Append(ref handler);
#endif
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder7 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(8, 1, stringBuilder2);
		handler.AppendLiteral(" | 显示方式=");
		handler.AppendFormatted(DescribeShowWindow());
		stringBuilder7.Append(ref handler);
		return stringBuilder.ToString();
	}

	private static string DescribeShowWindow()
	{
		try
		{
			StartupInfo si = new StartupInfo
			{
				cb = Marshal.SizeOf<StartupInfo>()
			};
			GetStartupInfo(ref si);
			if ((si.dwFlags & StartfUseShowWindow) == 0)
			{
				return "未指定（等同于正常窗口）";
			}
			return si.wShowWindow switch
			{
				0 => "SW_HIDE（隐藏）", 
				1 => "SW_SHOWNORMAL（正常）", 
				2 => "SW_SHOWMINIMIZED（最小化）", 
				3 => "SW_SHOWMAXIMIZED（最大化）", 
				6 => "SW_MINIMIZE（最小化）", 
				7 => "SW_SHOWMINNOACTIVE（最小化且不激活）", 
				_ => $"未知（{si.wShowWindow}）", 
			};
		}
		catch
		{
			return "n/a";
		}
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern void GetStartupInfo(ref StartupInfo si);

	private static void ReportCrash(Exception? exception, bool uiThread)
	{
		StartLog.Write($"!!! 未处理异常（{(uiThread ? "UI" : "非 UI")}线程）：{exception}");
		if (!uiThread || _suppressCrashUi)
		{
			return;
		}
		try
		{
			MessageBox.Show("出错了：" + exception?.Message + "\n\n详细信息已记录到：\n" + StartLog.FilePath, "LongShot", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
		}
		catch
		{
		}
	}

	private static void MirrorDiagnosticsToFile()
	{
		try
		{
			StreamWriter file = new StreamWriter(Path.Combine(StartLog.Folder, "diag.log"), append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true))
			{
				AutoFlush = true
			};
			Console.SetOut(new TeeWriter(Console.Out, file));
		}
		catch
		{
		}
	}
}
