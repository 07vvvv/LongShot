using System;
using System.Diagnostics;

namespace LongShot;

internal static class SystemFileOpener
{
	internal static Func<string, bool>? TestOverride { get; set; }

	public static bool TryOpen(string path)
	{
		if (TestOverride != null)
		{
			return TestOverride(path);
		}
		try
		{
			Process.Start(new ProcessStartInfo(path)
			{
				UseShellExecute = true
			});
			return true;
		}
		catch
		{
			return false;
		}
	}
}
