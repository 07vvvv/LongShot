using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace LongShot;

internal static class PathTestRunner
{
	public static void Run()
	{
		ProbeRunner.UseUtf8Console();
		Console.WriteLine("=== 长图输出目录自检 ===");
		AppSettings settings = new AppSettings();
		string? isolatedOutput = Environment.GetEnvironmentVariable("LONGSHOT_TEST_OUTPUT_DIR");
		if (!string.IsNullOrWhiteSpace(isolatedOutput))
		{
			isolatedOutput = Path.GetFullPath(isolatedOutput.Trim().Trim('"'));
			Directory.CreateDirectory(isolatedOutput);
			Console.WriteLine("  测试隔离目录 : " + isolatedOutput);
			Console.WriteLine("    └ 可写？   : " + Probe(isolatedOutput));
			settings.OutputFolder = isolatedOutput;
		}
		else
		{
			string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
			Console.WriteLine("  图片目录   : " + folderPath);
			Console.WriteLine("    └ 可写？ : " + Probe(string.IsNullOrEmpty(folderPath) ? string.Empty : Path.Combine(folderPath, "LongShot")));
			Console.WriteLine("  exe 目录   : " + AppContext.BaseDirectory);
			Console.WriteLine("    └ 可写？ : " + Probe(Path.Combine(AppContext.BaseDirectory, "captures")));
			Console.WriteLine("  临时目录   : " + Path.GetTempPath());
			Console.WriteLine("    └ 可写？ : " + Probe(Path.Combine(Path.GetTempPath(), "LongShot")));
		}
		string text = CaptureStorage.ResolveOutputFolder(settings, out string? _);
		Console.WriteLine("  实际选用   : " + text);
		try
		{
			using Bitmap bitmap = new Bitmap(40, 40);
			using (Graphics graphics = Graphics.FromImage(bitmap))
			{
				graphics.Clear(Color.Magenta);
			}
			string text2 = Path.Combine(text, "pathtest.png");
			bitmap.Save(text2, ImageFormat.Png);
			long length = new FileInfo(text2).Length;
			File.Delete(text2);
			Console.WriteLine($"  PASS：真实保存成功（{length} 字节）——长图会落到上面这个目录");
		}
		catch (Exception ex)
		{
			Console.WriteLine("  FAIL：真实保存失败：" + ex.GetType().Name + " " + ex.Message);
		}
	}

	private static string Probe(string path)
	{
		if (string.IsNullOrEmpty(path))
		{
			return "跳过（路径为空）";
		}
		try
		{
			Directory.CreateDirectory(path);
			string path2 = Path.Combine(path, ".probe");
			File.WriteAllText(path2, string.Empty);
			File.Delete(path2);
			return "是";
		}
		catch (Exception ex)
		{
			return "否（" + ex.GetType().Name + "）";
		}
	}
}
