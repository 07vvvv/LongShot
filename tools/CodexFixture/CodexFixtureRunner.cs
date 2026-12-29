using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LongShot;

// Read-only sampler. The operator scrolls the foreground conversation.
// No simulated input, window activation, clipboard writes or global hooks.
internal static partial class CodexFixtureRunner
{
	[DllImport("user32.dll")] private static extern nint GetForegroundWindow();
	[DllImport("user32.dll")] private static extern bool GetClientRect(nint hwnd,out Rectangle bounds);
	[DllImport("user32.dll")] private static extern bool ClientToScreen(nint hwnd,ref Point pt);
	[DllImport("user32.dll")] private static extern nint WindowFromPoint(Point pt);
	[DllImport("user32.dll")] private static extern nint GetAncestor(nint hwnd,int flag);

	[STAThread]
	public static int Main(string[] args)
	{
		if (args.Length < 3 || args[0] is not ("capture" or "check" or "replay"))
		{
			Console.Error.WriteLine("check|capture <pid> <folder> or replay <folder> <run> [start end cutTop width order referenceCsv]");
			return 2;
		}
		Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
		Application.EnableVisualStyles();
		if (args[0] == "replay") return RunTests(args);
		if (!int.TryParse(args[1],out int pid) || pid <= 0) return 2;
		return Capture(pid,args[2],args[0]=="check");
	}
	private static partial int RunTests(string[] args);

	private static int Capture(int pid,string folder,bool check)
	{
		using var target=Process.GetProcessById(pid);
		nint hwnd=target.MainWindowHandle;
		string path=target.MainModule!.FileName;
		if(hwnd==0 || !(path.Contains(@"\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)
			|| target.ProcessName is "Codex" or "CodexZhCN")) return 2;
		Rectangle Area()
		{
			Point p=Point.Empty;
			if(!GetClientRect(hwnd,out var r)||!ClientToScreen(hwnd,ref p)||r.Width<500||r.Height<350) return default;
			int w=Math.Min(1152,r.Width-28),h=Math.Min(490,r.Height-88);
			return new Rectangle(p.X+10,p.Y+r.Height-h-10,w,h);
		}
		bool Visible(Rectangle r)
		{
			if (target.HasExited || GetForegroundWindow()!=hwnd || r.IsEmpty || !SystemInformation.VirtualScreen.Contains(r)) return false;
			for(int x=0;x<4;x++)for(int y=0;y<3;y++)
				if(GetAncestor(WindowFromPoint(new Point(r.Left+2+x*(r.Width-5)/3,r.Top+2+y*(r.Height-5)/2)),2)!=hwnd)
					return false;
			return true;
		}
		var rect=Area();
		Console.WriteLine($"PID={pid} {target.ProcessName} selected={rect.Width}x{rect.Height} foreground={GetForegroundWindow()==hwnd} clear={Visible(rect)}");
		if(check) return 0;
		Directory.CreateDirectory(folder);
		var clock=Stopwatch.StartNew();
		while(!Visible(rect=Area()) && clock.Elapsed.TotalSeconds<90) Thread.Sleep(120);
		if(!Visible(rect)) return 3;
		int width=rect.Width,height=rect.Height;
		ScreenFrame Frame()=>new(){Width=width,Height=height,Gray=new byte[width*height],Pixels=new int[width*height]};
		var queue=new BlockingCollection<(long t,ScreenFrame frame)>(18);
		var pool=new ConcurrentBag<ScreenFrame>();
		var writer=Task.Run(()=>
		{
			using var file=new FileStream(Path.Combine(folder,"frames.bin"),FileMode.CreateNew,FileAccess.Write,FileShare.None);
			using var stream=new DeflateStream(file,CompressionLevel.Fastest);
			using var output=new BinaryWriter(stream);
			output.Write(width);output.Write(height);
			foreach(var pair in queue.GetConsumingEnumerable())
			{
				output.Write(pair.t);
				output.Write(MemoryMarshal.AsBytes<int>(pair.frame.Pixels));
				pool.Add(pair.frame);
			}
			output.Write(-1L);
		});
		Console.WriteLine("READY");
		int sampled=0,changed=0,dropped=0;
		byte[] last=new byte[width*height];
		clock.Restart();
		long lastChange=0;
		try
		{
			while(clock.Elapsed.TotalSeconds<120 && changed<420)
			{
				long t=clock.ElapsedMilliseconds;
				if(!Visible(rect) || Area()!=rect) break;
				if(!pool.TryTake(out var current)) current=Frame();
				ScreenGrabber.GrabInto(rect,1000000,current);
				if(!Visible(rect)) break;
				sampled++;
				int delta=0;
				for(int y=0;y<height-90;y+=3)
					for(int x=width/4;x<width;x+=3)
						if(Math.Abs(last[y*width+x]-current.Gray[y*width+x])>=16) delta++;
				if(changed==0 || delta>=35)
				{
					current.Gray.CopyTo(last,0);
					if(queue.TryAdd((t,current))) changed++;else dropped++;
					lastChange=t;
					if(changed%25==0) Console.WriteLine($"t={t} changed={changed}");
				}
				else pool.Add(current);
				if(changed>=40 && t-lastChange>8000) break;
				Thread.Sleep((int)Math.Max(1,9-clock.ElapsedMilliseconds+t));
			}
		}
		finally {queue.CompleteAdding();writer.GetAwaiter().GetResult();queue.Dispose();}
		Console.WriteLine($"END sampled={sampled} changed={changed} dropped={dropped} ms={clock.ElapsedMilliseconds}");
		return changed>1?0:4;
	}
}
