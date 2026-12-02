using System;
using System.IO;
using System.Text;

namespace LongShot;

internal static class AtomicFile
{
	public static void WriteAllText(string path, string contents)
	{
		string? directory = Path.GetDirectoryName(path);
		if (!string.IsNullOrEmpty(directory))
		{
			Directory.CreateDirectory(directory);
		}
		string tempPath = path + "." + Environment.ProcessId + "." + Guid.NewGuid().ToString("N") + ".tmp";
		try
		{
			using (FileStream stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
			{
				using StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				writer.Write(contents);
				writer.Flush();
				stream.Flush(flushToDisk: true);
			}
			if (File.Exists(path))
			{
				try
				{
					File.Copy(path, path + ".bak", overwrite: true);
				}
				catch
				{
				}
			}
			File.Move(tempPath, path, overwrite: true);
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
}
