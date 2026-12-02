using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Forms;

namespace LongShot;

public sealed record HotkeyConfig(HotkeyModifiers Modifiers, Keys Key)
{
	public static string FilePath => Path.Combine(Folder, "hotkey.json");

	public static string? SavedTo { get; private set; }

	private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LongShot");

	internal static string LegacyPath => Path.Combine(AppContext.BaseDirectory, "hotkey.json");

	public static HotkeyConfig? Load()
	{
		string[] array = new string[3] { FilePath, FilePath + ".bak", LegacyPath };
		foreach (string text in array)
		{
			try
			{
				if (!File.Exists(text))
				{
					continue;
				}
				HotkeyConfig? hotkeyConfig = JsonSerializer.Deserialize(File.ReadAllText(text), HotkeyConfigJsonContext.Default.HotkeyConfig);
				if ((object)hotkeyConfig == null)
				{
					continue;
				}
				if (text == LegacyPath)
				{
					if (hotkeyConfig.Save())
					{
						try
						{
							File.Delete(LegacyPath);
						}
						catch
						{
						}
					}
				}
				return hotkeyConfig;
			}
			catch
			{
			}
		}
		return null;
	}

	public bool Save()
	{
		try
		{
			string contents = JsonSerializer.Serialize(this, HotkeyConfigJsonContext.Default.HotkeyConfig);
			AtomicFile.WriteAllText(FilePath, contents);
			SavedTo = FilePath;
			return true;
		}
		catch (Exception ex)
		{
			StartLog.Write("保存快捷键失败：" + ex.GetType().Name + " " + ex.Message);
			SavedTo = null;
			return false;
		}
	}

	public static bool Clear()
	{
		return Clear(out _);
	}

	public static bool Clear(out string? error)
	{
		bool success = true;
		error = null;
		string[] array = new string[3] { FilePath, FilePath + ".bak", LegacyPath };
		foreach (string path in array)
		{
			try
			{
				if (File.Exists(path))
				{
					File.Delete(path);
				}
			}
			catch (Exception ex)
			{
				success = false;
				error = ex.GetType().Name + "：" + ex.Message;
			}
		}
		if (success)
		{
			SavedTo = null;
		}
		return success;
	}
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(HotkeyConfig))]
internal partial class HotkeyConfigJsonContext : JsonSerializerContext
{
}
