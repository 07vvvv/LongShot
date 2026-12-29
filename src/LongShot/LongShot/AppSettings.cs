using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LongShot;

public enum ImageFileFormat
{
	Png,
	Jpeg
}

public sealed class AppSettings
{
	public const int CurrentSchemaVersion = 3;

	internal static bool ForceClassicMode { get; set; }

	public static string FilePath => Path.Combine(Folder, "settings.json");

	public static string Folder => RuntimePaths.ConfigFolder;

	public int SchemaVersion { get; set; } = CurrentSchemaVersion;

	public bool AutoCopy { get; set; } = true;

	public bool AutoOpen { get; set; } = true;

	public string OutputFolder { get; set; } = string.Empty;

	public string FileNamePrefix { get; set; } = "longshot";

	public ImageFileFormat ImageFormat { get; set; } = ImageFileFormat.Png;

	public int JpegQuality { get; set; } = 90;

	public int MaxPixels { get; set; } = 60000000;

	public bool TrimFixedBars { get; set; } = true;

	public bool AdaptiveCapture { get; set; } = true;

	public int CompatibilityIntervalMs { get; set; } = 200;

	public bool ExcludeHudFromCapture { get; set; } = true;

	public bool CloseToTray { get; set; } = true;

	public bool ShowTrayNotifications { get; set; } = true;

	// 手动指定固定区域（像素）。自动识别不可靠时，用户可把侧栏/标题栏/输入框的
	// 宽高填进来，直接跳过自动检测。0 表示自动。
	public int FixedLeft { get; set; }

	public int FixedRight { get; set; }

	public int FixedTop { get; set; }

	public int FixedBottom { get; set; }

	public AppSettings Clone()
	{
		return (AppSettings)MemberwiseClone();
	}

	public void Normalize()
	{
		if (SchemaVersion < 3 && MaxPixels == 30000000)
		{
			// 旧默认 30 MP 对 1440 宽页面只能截约 2 万行；迁移到 60 MP，
			// 用户若主动设置过其它值则保持不变。
			MaxPixels = 60000000;
		}
		if (SchemaVersion < CurrentSchemaVersion)
		{
			AutoOpen = true;
		}
		SchemaVersion = CurrentSchemaVersion;
		if (string.IsNullOrWhiteSpace(FileNamePrefix))
		{
			FileNamePrefix = "longshot";
		}
		FileNamePrefix = FileNamePrefix.Trim();
		if (FileNamePrefix.Length > 60)
		{
			FileNamePrefix = FileNamePrefix.Substring(0, 60);
		}
		foreach (char invalid in Path.GetInvalidFileNameChars())
		{
			FileNamePrefix = FileNamePrefix.Replace(invalid, '_');
		}
		JpegQuality = Math.Clamp(JpegQuality, 50, 100);
		MaxPixels = Math.Clamp(MaxPixels, 1000000, 100000000);
		CompatibilityIntervalMs = Math.Clamp(CompatibilityIntervalMs, 80, 1000);
		FixedLeft = Math.Clamp(FixedLeft, 0, 4000);
		FixedRight = Math.Clamp(FixedRight, 0, 4000);
		FixedTop = Math.Clamp(FixedTop, 0, 4000);
		FixedBottom = Math.Clamp(FixedBottom, 0, 4000);
	}

	public void ApplyClassicMode()
	{
		AutoCopy = true;
		AutoOpen = true;
		OutputFolder = string.Empty;
		FileNamePrefix = "longshot";
		ImageFormat = ImageFileFormat.Png;
		JpegQuality = 90;
		MaxPixels = 60000000;
		TrimFixedBars = false;
		AdaptiveCapture = false;
		CompatibilityIntervalMs = 200;
		ExcludeHudFromCapture = false;
		CloseToTray = false;
		ShowTrayNotifications = false;
		FixedLeft = 0;
		FixedRight = 0;
		FixedTop = 0;
		FixedBottom = 0;
	}

	public static AppSettings Load()
	{
		foreach (string path in new string[2] { FilePath, FilePath + ".bak" })
		{
			try
			{
				if (!File.Exists(path))
				{
					continue;
				}
				AppSettings? settings = JsonSerializer.Deserialize(File.ReadAllText(path), AppSettingsJsonContext.Default.AppSettings);
				if (settings == null)
				{
					continue;
				}
				settings.Normalize();
				if (ForceClassicMode)
				{
					settings.ApplyClassicMode();
				}
				return settings;
			}
			catch (Exception ex)
			{
				StartLog.Write("读取设置失败：" + path + " " + ex.GetType().Name + " " + ex.Message);
			}
		}
		AppSettings defaults = new AppSettings();
		if (ForceClassicMode)
		{
			defaults.ApplyClassicMode();
		}
		return defaults;
	}

	public static bool Save(AppSettings settings, out string? error)
	{
		try
		{
			settings.Normalize();
			string contents = JsonSerializer.Serialize(settings, AppSettingsJsonContext.Default.AppSettings);
			AtomicFile.WriteAllText(FilePath, contents);
			error = null;
			return true;
		}
		catch (Exception ex)
		{
			error = ex.GetType().Name + "：" + ex.Message;
			StartLog.Write("保存设置失败：" + error);
			return false;
		}
	}
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNameCaseInsensitive = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppSettings))]
internal partial class AppSettingsJsonContext : JsonSerializerContext
{
}
