using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;

namespace LongShot;

internal static class CaptureStorage
{
	public static string ResolveOutputFolder(AppSettings settings, out string? warning)
	{
		warning = null;
		string custom = ExpandFolder(settings.OutputFolder);
		string pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
		string[] candidates = new string[4]
		{
			custom,
			string.IsNullOrEmpty(pictures) ? string.Empty : Path.Combine(pictures, "LongShot"),
			Path.Combine(AppContext.BaseDirectory, "captures"),
			Path.Combine(Path.GetTempPath(), "LongShot")
		};
		for (int i = 0; i < candidates.Length; i++)
		{
			string path = candidates[i];
			if (string.IsNullOrWhiteSpace(path))
			{
				continue;
			}
			try
			{
				Directory.CreateDirectory(path);
				string probe = Path.Combine(path, ".writable");
				File.WriteAllText(probe, string.Empty);
				File.Delete(probe);
				return path;
			}
			catch (Exception ex)
			{
				if (i == 0)
				{
					warning = "自定义保存目录不可写，已改用备用目录：" + ex.Message;
				}
			}
		}
		warning = "找不到可写目录，已使用临时目录。";
		return Path.GetTempPath();
	}

	public static string Save(Bitmap bitmap, AppSettings settings, DateTime? now = null, string? explicitFolder = null, bool partial = false)
	{
		string folder = explicitFolder ?? ResolveOutputFolder(settings, out _);
		string prefix = string.IsNullOrWhiteSpace(settings.FileNamePrefix) ? "longshot" : settings.FileNamePrefix;
		string extension = settings.ImageFormat == ImageFileFormat.Jpeg ? ".jpg" : ".png";
		string stamp = (now ?? DateTime.Now).ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture);
		string stem = prefix + "_" + stamp + (partial ? "_部分" : "");
		string path = UniquePath(folder, stem, extension);
		string tempPath = path + "." + Environment.ProcessId + "." + Guid.NewGuid().ToString("N") + ".tmp";
		try
		{
			if (settings.ImageFormat == ImageFileFormat.Jpeg)
			{
				SaveJpeg(bitmap, tempPath, settings.JpegQuality);
			}
			else
			{
				bitmap.Save(tempPath, ImageFormat.Png);
			}
			for (int attempt = 0; attempt < 8; attempt++)
			{
				try
				{
					File.Move(tempPath, path);
					return path;
				}
				catch (IOException) when (File.Exists(path))
				{
					path = UniquePath(folder, stem, extension);
				}
			}
			throw new IOException("无法为导出文件分配唯一名称。");
		}
		finally
		{
			try
			{
				if (File.Exists(tempPath))
				{
					File.Delete(tempPath);
				}
			}
			catch
			{
			}
		}
	}

	private static void SaveJpeg(Bitmap bitmap, string path, int quality)
	{
		using Bitmap flattened = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format24bppRgb);
		using (Graphics graphics = Graphics.FromImage(flattened))
		{
			graphics.Clear(Color.White);
			graphics.DrawImageUnscaled(bitmap, 0, 0);
		}
		ImageCodecInfo? codec = ImageCodecInfo.GetImageEncoders().FirstOrDefault((ImageCodecInfo item) => item.FormatID == ImageFormat.Jpeg.Guid);
		if (codec == null)
		{
			flattened.Save(path, ImageFormat.Jpeg);
			return;
		}
		using EncoderParameters parameters = new EncoderParameters(1);
		parameters.Param[0] = new EncoderParameter(Encoder.Quality, (long)Math.Clamp(quality, 50, 100));
		flattened.Save(path, codec, parameters);
	}

	private static string UniquePath(string folder, string stem, string extension)
	{
		string path = Path.Combine(folder, stem + extension);
		for (int suffix = 2; File.Exists(path); suffix++)
		{
			path = Path.Combine(folder, stem + "_" + suffix + extension);
		}
		return path;
	}

	private static string ExpandFolder(string folder)
	{
		if (string.IsNullOrWhiteSpace(folder))
		{
			return string.Empty;
		}
		try
		{
			return Path.GetFullPath(Environment.ExpandEnvironmentVariables(folder.Trim().Trim('"')));
		}
		catch
		{
			return folder.Trim();
		}
	}
}
