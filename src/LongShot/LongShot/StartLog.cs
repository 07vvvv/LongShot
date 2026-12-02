using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace LongShot;

internal static class StartLog
{
	private const long MaxBytes = 524288L;

	private const int MaxArchives = 3;

	private static readonly object Sync = new object();

	private static StreamWriter? _writer;

	public static string Folder { get; } = PickFolder();

	public static string FilePath { get; } = Path.Combine(Folder, "LongShot-startup.log");

	private static string PickFolder()
	{
		List<string> list = new List<string>(4);
		list.Add(RuntimePaths.LogFolder);
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		if (!string.IsNullOrEmpty(folderPath))
		{
			string localFolder = Path.Combine(folderPath, "LongShot");
			if (!string.Equals(localFolder, RuntimePaths.LogFolder, StringComparison.OrdinalIgnoreCase))
			{
				list.Add(localFolder);
			}
		}
		string folderPath2 = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
		if (!string.IsNullOrEmpty(folderPath2))
		{
			list.Add(Path.Combine(folderPath2, "LongShot"));
		}
		list.Add(AppContext.BaseDirectory);
		foreach (string item in list)
		{
			try
			{
				Directory.CreateDirectory(item);
				return item;
			}
			catch
			{
			}
		}
		return Path.GetTempPath();
	}

	public static void Write(string message)
	{
		try
		{
			lock (Sync)
			{
				StreamWriter writer = _writer ?? OpenWriter();
				if (writer.BaseStream.Length > MaxBytes)
				{
					writer.Dispose();
					_writer = null;
					Rotate();
					writer = OpenWriter();
				}
				writer.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {message}");
			}
		}
		catch
		{
			lock (Sync)
			{
				CloseWriter();
			}
		}
	}

	public static void FlushAndClose()
	{
		lock (Sync)
		{
			CloseWriter();
		}
	}

	private static StreamWriter OpenWriter()
	{
		Directory.CreateDirectory(Folder);
		FileStream stream = new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
		_writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
		{
			AutoFlush = true
		};
		return _writer;
	}

	private static void CloseWriter()
	{
		try
		{
			_writer?.Dispose();
		}
		catch
		{
		}
		_writer = null;
	}

	private static void Rotate()
	{
		try
		{
			string last = FilePath + "." + MaxArchives;
			if (File.Exists(last))
			{
				File.Delete(last);
			}
			for (int index = MaxArchives - 1; index >= 1; index--)
			{
				string source = FilePath + "." + index;
				string destination = FilePath + "." + (index + 1);
				if (File.Exists(source))
				{
					File.Move(source, destination, overwrite: true);
				}
			}
			if (File.Exists(FilePath))
			{
				File.Move(FilePath, FilePath + ".1", overwrite: true);
			}
		}
		catch
		{
		}
	}

	public static string SinceProcessStart()
	{
		try
		{
			TimeSpan timeSpan = DateTime.Now - Process.GetCurrentProcess().StartTime;
			return $"{timeSpan.TotalMilliseconds:F0}ms";
		}
		catch
		{
			return "n/a";
		}
	}
}
