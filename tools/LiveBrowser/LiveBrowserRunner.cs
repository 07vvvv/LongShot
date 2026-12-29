using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LongShot;

internal static class LiveBrowserRunner
{
	[DllImport("user32.dll")] static extern bool GetWindowRect(nint hwnd, out Rectangle rect);
	[DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(nint hwnd,StringBuilder text,int n);
	private delegate bool Visit(nint hwnd, nint param);
	[DllImport("user32.dll")] static extern bool EnumWindows(Visit visit, nint param);
	[DllImport("user32.dll")] static extern bool SetWindowPos(nint hwnd,nint after,int x,int y,int w,int h,int flags);
	[DllImport("user32.dll")] static extern nint WindowFromPoint(Point point);
	[DllImport("user32.dll")] static extern nint GetAncestor(nint window,int flag);
	[DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(nint h, StringBuilder t, int n);
	[STAThread]
	public static void Main(string[] args)
	{
		Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
		Application.EnableVisualStyles();
		using var dispatcher = new Control();
		dispatcher.CreateControl();
		dispatcher.BeginInvoke(async () =>
		{
			try { await Check(args[0]); }
			catch (Exception ex) { Console.Error.WriteLine(ex); Environment.ExitCode=2; }
			finally { Application.ExitThread(); }
		});
		Application.Run();
	}

	private static async Task Check(string script)
	{
		bool compact=Environment.GetEnvironmentVariable("LONGSHOT_COMPACT")=="1";
		int h=compact?350:588;
		int w=compact?607:Environment.GetEnvironmentVariable("LONGSHOT_WIDE_TEST")=="1" ? 960 : 740;
		int sideWidth=compact?257:(w-520)/2;
		bool bodyOnly=Environment.GetEnvironmentVariable("LONGSHOT_BODY_ONLY")=="1";
		var info=new ProcessStartInfo("node") {UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardInput=true};
		info.ArgumentList.Add(script);
		using var node=Process.Start(info)!;
		var refs=new List<ScreenFrame>();
		var rect=Rectangle.Empty;
		nint browser=0;
		RegionSelectorForm? form=null;
		string title="", name="";
		ScreenFrame? peak=null;
		ScreenFrame? first=null;
		TaskCompletionSource<CaptureResult>? result=null;
		int tests=0;
		bool checkRecovery=Environment.GetEnvironmentVariable("LONGSHOT_CHECK_RECOVERY")=="1";
		string folder=Environment.GetEnvironmentVariable("LONGSHOT_TEST_OUTPUT_DIR")!;
		try
		{
			while(await node.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(18)) is string line)
			{
				string[] parts=line.Split(' ');
				int N(int i)=>int.Parse(parts[i]);
				if(parts[0]=="window")
				{
					title=parts[1];
					rect=new Rectangle(N(2),N(3),w,h);
					if(!SystemInformation.VirtualScreen.Contains(rect)) throw new Exception("Viewport outside desktop");
					EnumWindows((hwnd,_)=>{
						var text=new StringBuilder(512);
						GetWindowText(hwnd,text,text.Capacity);
						if(!text.ToString().Contains(title)) return true;
						browser=hwnd;
						return false;
					},0);
					GetWindowRect(browser,out var old);
					bool onLeft=Environment.GetEnvironmentVariable("LONGSHOT_WINDOW_LEFT") switch
					{
						"0" => false, "1" => true, _ => Cursor.Position.X >= SystemInformation.VirtualScreen.Left+SystemInformation.VirtualScreen.Width/2
					};
					int windowX=onLeft ? SystemInformation.VirtualScreen.Left+4 : SystemInformation.VirtualScreen.Right-Math.Max(w,740)-24;
					int windowY=Environment.GetEnvironmentVariable("LONGSHOT_WINDOW_BOTTOM")=="1"
						? Math.Max(0,Screen.PrimaryScreen!.WorkingArea.Bottom-(old.Height-old.Y)-24) : 24;
					if(browser==0 || !SetWindowPos(browser,-1,windowX,windowY,0,0,0x11)) throw new Exception("Browser not found");
					await Task.Delay(250);
					GetWindowRect(browser,out var win);
					rect.Offset(win.X-old.X,win.Y-old.Y);
					Console.WriteLine($"Firefox {parts[4]} {rect} window LTRB={win} id={browser}");
				}
				foreach(int x in new[]{8,w/2,w-8})
					foreach(int y in new[]{8,h/2,h-8})
						if(GetAncestor(WindowFromPoint(new Point(rect.X+x,rect.Y+y)),2)!=browser)
						{
							nint other=GetAncestor(WindowFromPoint(new Point(rect.X+x,rect.Y+y)),2);
							var c=new StringBuilder(128);
							GetClassName(other,c,128);
							throw new Exception($"Browser viewport obscured {x}/{y} other={other} class={c} command={parts[0]}");
						}
				if(parts[0]=="ref")
				{
					var frame=ScreenGrabber.Grab(rect);
					if(Math.Abs((frame.Pixels[16*w+16]&255)-250)>6 || Math.Abs((frame.Pixels[80*w+sideWidth-1]&255)-224)>6) throw new Exception($"Unexpected origin {frame.Pixels[16*w+16]:X} {frame.Pixels[250*w+135]:X} {frame.Pixels[300*w+324]:X} {frame.Pixels[80*w+sideWidth-1]:X}");
					refs.Add(frame);
				}
				if(parts[0]=="start")
				{
					name=parts[1];
					if(name=="recoverPanel") bodyOnly=false;
					var settings=new AppSettings{AutoCopy=false,AutoOpen=false,TrimFixedBars=false,FixedTop=69,FixedBottom=240,
						OutputFolder=folder,FileNamePrefix=name,MaxPixels=30000000};
					form=new RegionSelectorForm(settings);
					_=form.Handle;
					result=new TaskCompletionSource<CaptureResult>(TaskCreationOptions.RunContinuationsAsynchronously);
					form.CaptureFinished+=(_,r)=>result.TrySetResult(r);
					peak=first=ScreenGrabber.Grab(rect);
					Rectangle selection = bodyOnly ? new Rectangle(rect.X+sideWidth,rect.Y+68,520,400) : rect;
					selection.Offset(-SystemInformation.VirtualScreen.X,-SystemInformation.VirtualScreen.Y);
					form.StartHeadlessCaptureForTest(selection);
				}
				if(parts[0]=="wheel")
				{
					nint data=Marshal.AllocHGlobal(32);
					try {
						Marshal.WriteInt32(data,0,rect.X+455);
						Marshal.WriteInt32(data,4,rect.Y+(compact?80:220));
						Marshal.WriteInt32(data,8,(-120*Math.Sign(N(1)))<<16);
						form.InvokeNativeWheelHookForTest(data);
					} finally { Marshal.FreeHGlobal(data); }
					continue;
				}
				if(parts[0]=="peak") peak=ScreenGrabber.Grab(rect);
				if(parts[0]=="finish")
				{
					int lo=N(1),hi=N(2),last=N(3);
					// Deliberately skipping an entire viewport should only export the verified prefix.
					bool firstSkip=name.StartsWith("firstSkip",StringComparison.Ordinal);
					firstSkip |= name=="mixedSkip" || name=="compactSkip";
					bool expectPartial=firstSkip||name=="gap"||name=="gapUp";
					if(firstSkip) lo=hi=last=1600;
					if (name=="gap") hi=last=1600+624;
					if (name=="gapUp") lo=last=1600-624;
					form.FinishCapture();
					var completed=await result.Task.WaitAsync(TimeSpan.FromSeconds(10));
					if(completed.FilePath==null) throw new Exception("No output: "+completed.Message);
					using var png=new Bitmap(completed.FilePath);
					var actual=ScreenGrabber.DecodeBitmap(png);
					int body=0,chrome=0,bad=-1,paint=0;
					int expectedHeight=(bodyOnly?400:h)+hi-lo;
					for(int row=0;row<Math.Min(expectedHeight,png.Height);row++)
					for(int col=0;col<png.Width;col++)
					{
						if(compact)
						{
							int doc=lo+row, viewRow=doc-1600;
							bool sidebar=col<sideWidth, footer=row>=155+hi-lo;
							int targetPixel=sidebar ? (viewRow<0 || viewRow>=h ? -1 : first.Pixels[viewRow*w+col]) :
								footer ? first.Pixels[(row-hi+lo)*w+col] : refs[doc/155].Pixels[(doc%155)*w+col];
							// Only the fixed button may cover text, at the lower edge of the last viewport.
							if(!footer && col>=574 && row-hi+lo>=116 && row-hi+lo<153)
								targetPixel=peak.Pixels[(row-hi+lo)*w+col];
							if(actual.Pixels[row*png.Width+col]!=targetPixel)
							{
								if(sidebar||footer) chrome++;
								else { body++; if(bad<0) bad=row; }
							}
							continue;
						}
						int i=row+(bodyOnly?68:0),x=col+(bodyOnly?sideWidth:0);
						int y=lo+i-68;
						bool bar=i<68 || i>=h+hi-lo-120;
						bool side=x<sideWidth||x>=w-sideWidth;
						int value=bar?first.Pixels[(i<68?i:i-hi+lo)*w+x]:
							side?(y>=1600 && y<2000?first.Pixels[(68+y-1600)*w+x]:-1):
							refs[y/400].Pixels[(68+y%400)*w+x];
						// A continuous divider keeps each full-height sidebar in one piece.
						if (side && !firstSkip)
							value = y>=1532 && y<2120 ? first.Pixels[(y-1532)*w+x] : -1;
						int pixel=actual.Pixels[row*png.Width+col];
						// Compare the text and panels independently of the transient hover paint.
						if(!bar && !side && (name.StartsWith("hover") || name.StartsWith("mixed"))
							&& x-sideWidth>=448 && x-sideWidth<490 && y%154>=12 && y%154<36) continue;
						if(!bar && !side && (name.StartsWith("tint") || name.StartsWith("mixed"))
							&& Math.Abs((pixel & 255)-(value & 255))<=6
							&& Math.Abs(((pixel>>8)&255)-((value>>8)&255))<=8
							&& Math.Abs(((pixel>>16)&255)-((value>>16)&255))<=10) continue;
						// Distinguish subpixel text rasterization from moved glyphs.
						// The green channel occupies the middle of the pixel on this display.
						if(!bar && !side && (name.StartsWith("tint") || name.StartsWith("hover") || name.StartsWith("mixed"))
							&& pixel!=value && Math.Abs(((pixel>>8)&255)-((value>>8)&255))<=18
							&& Math.Max(Math.Abs((pixel&255)-(value&255)), Math.Abs(((pixel>>16)&255)-((value>>16)&255)))<=128)
						{
							paint++;
							continue;
						}
						if(pixel!=value)
						{
							if(bar||side)chrome++;
							else {body++; if(bad<0)bad=i;}
						}
					}
					bool ok=(lo<hi || firstSkip) && completed.Status==(expectPartial?CaptureResultStatus.Partial:CaptureResultStatus.Completed) && body+chrome==0 && png.Height==expectedHeight && png.Width==(bodyOnly?520:w) && form.CursorForTest==last-1600;
					Console.WriteLine($"{(ok?"PASS":"FAIL")} {name} {completed.Status} rows={png.Height}/{expectedHeight} pos={form.CursorForTest}/{last-1600} badBody={body} badPanels={chrome} first={bad} subpixel={paint}");
					if(!ok) Environment.ExitCode=1;
					form.Dispose();
					form=null;
					tests++;
				}
				await node.StandardInput.WriteLineAsync("OK");
			}
			await node.WaitForExitAsync();
			int expected=(Environment.GetEnvironmentVariable("LONGSHOT_JUMPS")=="1"?8:6)+(checkRecovery?1:0);
			if(compact || Environment.GetEnvironmentVariable("LONGSHOT_UI_TEST")=="1") expected=8;
			if(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LONGSHOT_CASE"))) expected=1;
			if(node.ExitCode!=0 || tests!=expected) throw new Exception("Browser run incomplete");
		}
		finally { form?.Dispose(); node.StandardInput.Close(); }
	}
}
