using System;
using System.IO;

namespace LongShot;

internal static class RuntimePaths
{
	public const string ConfigDirectoryEnvironmentVariable = "LONGSHOT_CONFIG_DIR";

	public const string LogDirectoryEnvironmentVariable = "LONGSHOT_LOG_DIR";

	public static string ConfigFolder { get; } = Resolve(
		ConfigDirectoryEnvironmentVariable,
		Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LongShot"));

	public static string LogFolder { get; } = Resolve(
		LogDirectoryEnvironmentVariable,
		Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LongShot"));

	private static string Resolve(string environmentVariable, string fallback)
	{
#if DEBUG
		string? value = Environment.GetEnvironmentVariable(environmentVariable);
		if (string.IsNullOrWhiteSpace(value))
		{
			return fallback;
		}
		try
		{
			return Path.GetFullPath(value.Trim().Trim('"'));
		}
		catch
		{
			return value.Trim();
		}
#else
		_ = environmentVariable;
		return fallback;
#endif
	}
}
