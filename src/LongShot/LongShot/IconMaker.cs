using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace LongShot;

internal static class IconMaker
{
	private static readonly int[] Sizes = new int[7] { 16, 24, 32, 48, 64, 128, 256 };

	public static void Run()
	{
		ProbeRunner.UseUtf8Console();
		string text = Path.Combine(AppContext.BaseDirectory, "app.ico");
		List<byte[]> list = new List<byte[]>(Sizes.Length);
		int[] sizes = Sizes;
		for (int i = 0; i < sizes.Length; i++)
		{
			using Bitmap bmp = Draw(sizes[i]);
			list.Add(ToPng(bmp));
		}
		WriteIco(list, Sizes, text);
		Console.WriteLine($"图标已生成：{text}（{Sizes.Length} 个尺寸，{(double)new FileInfo(text).Length / 1024.0:F1} KB）");
		using Bitmap bitmap = Draw(Sizes[^1]);
		string text2 = Path.Combine(AppContext.BaseDirectory, "app-icon-preview.png");
		bitmap.Save(text2, ImageFormat.Png);
		Console.WriteLine("预览图：" + text2);
	}

	private static Bitmap Draw(int size)
	{
		Bitmap bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
		using Graphics graphics = Graphics.FromImage(bitmap);
		graphics.SmoothingMode = SmoothingMode.AntiAlias;
		graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
		graphics.Clear(Color.Transparent);
		float num = (float)size * 0.02f;
		using (GraphicsPath path = RoundedRect(new RectangleF(num, num, (float)size - num * 2f, (float)size - num * 2f), (float)size * 0.22f))
		{
			using SolidBrush brush = new SolidBrush(Color.FromArgb(17, 17, 17));
			graphics.FillPath(brush, path);
		}
		using SolidBrush brush2 = new SolidBrush(Color.White);
		float num2 = (float)size * 0.34f;
		float height = (float)size * 0.42f;
		using (GraphicsPath path2 = RoundedRect(new RectangleF(((float)size - num2) / 2f, (float)size * 0.17f, num2, height), (float)size * 0.05f))
		{
			graphics.FillPath(brush2, path2);
		}
		PointF[] points = new PointF[3]
		{
			new PointF((float)size * 0.5f, (float)size * 0.83f),
			new PointF((float)size * 0.29f, (float)size * 0.65f),
			new PointF((float)size * 0.71f, (float)size * 0.65f)
		};
		graphics.FillPolygon(brush2, points);
		return bitmap;
	}

	private static GraphicsPath RoundedRect(RectangleF rect, float radius)
	{
		float num = radius * 2f;
		GraphicsPath graphicsPath = new GraphicsPath();
		graphicsPath.AddArc(rect.X, rect.Y, num, num, 180f, 90f);
		graphicsPath.AddArc(rect.Right - num, rect.Y, num, num, 270f, 90f);
		graphicsPath.AddArc(rect.Right - num, rect.Bottom - num, num, num, 0f, 90f);
		graphicsPath.AddArc(rect.X, rect.Bottom - num, num, num, 90f, 90f);
		graphicsPath.CloseFigure();
		return graphicsPath;
	}

	private static byte[] ToPng(Bitmap bmp)
	{
		using MemoryStream memoryStream = new MemoryStream();
		bmp.Save(memoryStream, ImageFormat.Png);
		return memoryStream.ToArray();
	}

	private static void WriteIco(IReadOnlyList<byte[]> images, IReadOnlyList<int> sizes, string path)
	{
		using FileStream output = File.Create(path);
		using BinaryWriter binaryWriter = new BinaryWriter(output);
		binaryWriter.Write((ushort)0);
		binaryWriter.Write((ushort)1);
		binaryWriter.Write((ushort)images.Count);
		int num = 6 + 16 * images.Count;
		for (int i = 0; i < images.Count; i++)
		{
			int num2 = sizes[i];
			binaryWriter.Write((byte)((num2 < 256) ? ((uint)num2) : 0u));
			binaryWriter.Write((byte)((num2 < 256) ? ((uint)num2) : 0u));
			binaryWriter.Write((byte)0);
			binaryWriter.Write((byte)0);
			binaryWriter.Write((ushort)1);
			binaryWriter.Write((ushort)32);
			binaryWriter.Write(images[i].Length);
			binaryWriter.Write(num);
			num += images[i].Length;
		}
		foreach (byte[] image in images)
		{
			binaryWriter.Write(image);
		}
	}
}
