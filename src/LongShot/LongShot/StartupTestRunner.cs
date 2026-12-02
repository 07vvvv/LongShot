using System;
using System.Diagnostics;
using System.Windows.Forms;

namespace LongShot;

internal static class StartupTestRunner
{
	public static void Run()
	{
		ProbeRunner.UseUtf8Console();
		Console.WriteLine("=== 启动耗时自检（后台，不显示窗口）===");
		Stopwatch clock = Stopwatch.StartNew();
		SettingsForm? form = null;
		try
		{
			form = new SettingsForm
			{
				SuppressTrayForTest = true
			};
			long constructed = clock.ElapsedMilliseconds;
			form.CreateControl();
			long handleReady = clock.ElapsedMilliseconds;
			form.BuildAllTabsForTest();
			form.PerformLayout();
			long contentReady = clock.ElapsedMilliseconds;
			Console.WriteLine($"  构造窗口          {constructed,5} ms");
			Console.WriteLine($"  构造 → 句柄就绪  {handleReady,5} ms");
			Console.WriteLine($"  构造 → 内容就绪  {contentReady,5} ms");
			bool pass = contentReady < 800;
			Console.WriteLine(pass ? "  PASS：后台内容就绪在 800ms 以内" : "  FAIL：后台内容就绪超过 800ms");
			if (!pass)
			{
				Environment.ExitCode = 1;
			}
		}
		catch (Exception ex)
		{
			Environment.ExitCode = 1;
			Console.WriteLine("  FAIL：后台启动自检异常 " + ex);
		}
		finally
		{
			if (form != null)
			{
				form.Close();
				form.Dispose();
			}
		}
	}
}
