using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace LongShot;

internal static class GrabTestRunner
{
	public static void Run()
	{
		ProbeRunner.UseUtf8Console();
		Console.WriteLine("=== 抓屏自检 ===");
		Rectangle virtualScreen = SystemInformation.VirtualScreen;
		Rectangle rectangle = new Rectangle(virtualScreen.Left + virtualScreen.Width / 4, virtualScreen.Top + virtualScreen.Height / 4, 200, 200);
		try
		{
			ScreenFrame screenFrame = ScreenGrabber.Grab(rectangle);
			long num = 0L;
			byte[] gray = screenFrame.Gray;
			foreach (byte b in gray)
			{
				num += b;
			}
			double num2 = (double)num / (double)screenFrame.Gray.Length;
			int num3 = screenFrame.Gray.Distinct().Count();
			Console.WriteLine($"  屏幕范围 {virtualScreen.Width}×{virtualScreen.Height}，抓取区域 {rectangle}");
			Console.WriteLine($"  结果 {screenFrame.Width}×{screenFrame.Height}\u3000平均灰度 {num2:F1}\u3000不同灰度 {num3} 种");
			Console.WriteLine((num2 > 1.0 && num3 > 5) ? "  PASS：抓到的是真实画面内容。" : "  注意：几乎纯色，桌面可能处于锁屏或空屏状态。");
		}
		catch (Exception ex)
		{
			Console.WriteLine("  FAIL：抓屏抛异常 " + ex.Message);
		}
	}
}
