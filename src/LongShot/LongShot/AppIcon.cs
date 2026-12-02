using System;
using System.Drawing;
using System.IO;
using System.Reflection;

namespace LongShot;

internal static class AppIcon
{
	public static Icon Value { get; } = Load();

	private static Icon Load()
	{
		try
		{
			using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("LongShot.app.ico");
			if (stream != null)
			{
				return new Icon(stream);
			}
		}
		catch
		{
		}
		return (Icon)SystemIcons.Application.Clone();
	}
}
