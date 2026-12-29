using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Threading.Tasks;

namespace LongShot;

internal static class BrowserFixtureRunner
{
	// Use the rendered text from ChatFixture to generate different fixed panel layouts.
	[STAThread]
	public static void Main(string[] args)
	{
		string temp = Directory.CreateTempSubdirectory("LongShot-Panels-").FullName;
		foreach (var key in new[] { "CONFIG", "LOG", "TEST_OUTPUT" })
			Environment.SetEnvironmentVariable($"LONGSHOT_{key}_DIR", temp);
		using var png = new Bitmap(args[0]);
		var page = ScreenGrabber.DecodeBitmap(png);
		// Use dense text for the small viewport. In the wider reference page,
		// some gaps between chat bubbles exceed the whole 155px of visible text.
		using var lines = new Bitmap(350,1700);
		using (var g = Graphics.FromImage(lines))
		using (var font = new Font("Microsoft YaHei UI",10))
		{
			g.Clear(Color.White);
			for (int i=0;i<70;i++)
			{
				string message = i%3==0 ? "核对文字和接缝。" : "侧栏和底部固定，只让右上角的内容滚动。";
				g.DrawString($"第 {i+10} 条  {message}",font,Brushes.Black,24,i*23);
			}
		}
		var dense=ScreenGrabber.DecodeBitmap(lines);
		using var example = args.Length > 1 ? new Bitmap(args[1]) : null;
		var captured = example == null ? null : ScreenGrabber.DecodeBitmap(example);
		const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
		foreach (var (name,w,h,left,right,top,bottom,split) in new[] {
			("questionOriginal",607,350,257,0,0,195,0),
			("question",607,350,257,0,0,195,0),
			("questionFloat",607,350,257,0,0,195,0),
			("questionGap",607,350,257,0,0,195,0),
			("sidebar",564,374,246,0,0,129,0),
			("composer",564,374,246,0,0,129,0),
			("framed",1060,545,256,218,73,112,0),
			("narrow",960,400,425,315,52,82,0),
			("strip",985,166,254,0,0,0,0),
			("split",846,438,110,90,57,93,96),
			("stacked",684,353,188,123,67,95,0)
		})
		foreach (string mode in new[]{"up","down","reverse","fastUp","jumpBack","jumpForward"})
		{
			bool compact = name.StartsWith("question");
			bool original = name=="questionOriginal";
			if (original && (captured?.Width!=w || captured.Height!=h || mode is not ("up" or "fastUp" or "reverse"))) continue;
			if (args.Length>2 && args[2]=="--compact" && !compact) continue;
			int[] steps = mode switch {
				"jumpBack" => new[]{69,74,77,72,70,68,-522,-84,-70,456,73},
				"jumpForward" => new[]{-69,-74,-77,-72,-70,-68,522,84,70,-456,-73},
				"fastUp" => new[]{-Math.Min(161,h-top-bottom-48),-41,-86,-39,5,-30,-11,-8,-1},
				"up" => new[]{-4,-28,-31,-47,-77,-62,-41,-30,-9,-1,-52,-81},
				"down" => new[]{1,8,22,23,66,51,83,39,11,41,71,45},
				_ => new[]{-6,-53,-73,-26,57,75,29,53,77,57,31,-82,-74,-28,-19,-63,-70,-85}
			};
			if (original && mode=="reverse") steps = new[]{-8,-25,-50,-64,-69,-54,80,57,-68,-41,-75,-86};
			int min = 0, max = 0, pos = 0, center = (left + w - right - split) / 2;
			int[] chrome;
			using (var canvas = new Bitmap(w,h,PixelFormat.Format32bppArgb))
			using (var g = Graphics.FromImage(canvas))
			{
				g.Clear(Color.FromArgb(246,247,248));
				using var font = new Font("Segoe UI",11);
				for (int y=4;y<h;y+=28)
					for(int x=6;x<w;x+=132)
						g.DrawString("Panel "+x+"/"+y,font,Brushes.DimGray,x,y);
				g.FillRectangle(Brushes.White,left,top,w-left-right,h-top-bottom);
				if (left>0) g.DrawLine(Pens.LightGray,left-1,0,left-1,h);
				if (left>180) g.DrawLine(Pens.LightGray,87,0,87,h);
				if (right>0) g.DrawLine(Pens.LightGray,w-right,0,w-right,h);
				if (top>0) g.DrawLine(Pens.LightGray,left,top-1,w-right-1,top-1);
				if (bottom>0 && name!="sidebar") g.DrawLine(Pens.LightGray,left,h-bottom,w-right-1,h-bottom);
				if (name=="composer")
				{
					using var shadow = new SolidBrush(Color.FromArgb(254,254,254));
					g.FillRectangle(shadow,left,h-bottom,w-left,24);
					g.DrawLine(Pens.LightGray,left,h-bottom+24,w,h-bottom+24);
				}
				if (split>0)
				{
					g.FillRectangle(Brushes.AliceBlue,center,top,split,h-top-bottom);
					for (int y=top+4;y<h-bottom-16;y+=28) g.DrawString("fixed "+y,font,Brushes.Gray,center+3,y);
					g.DrawLine(Pens.Gray,center,top,center,h-bottom-1);
					g.DrawLine(Pens.Gray,center+split-1,top,center+split-1,h-bottom-1);
				}
				chrome=ScreenGrabber.DecodeBitmap(canvas).Pixels;
			}

			if (compact)
			{
				if (captured?.Width == w && captured.Height == h) chrome = captured.Pixels;
				else
				{
					Array.Fill(chrome, Color.White.ToArgb(), (h-bottom)*w+left, w-left);
					for(int y=h-bottom;y<h-bottom+12;y++) Array.Fill(chrome,Color.White.ToArgb(),y*w+left,w-left);
					Array.Fill(chrome, Color.FromArgb(237,237,237).ToArgb(), (h-bottom+3)*w+32+left, w-left-32);
				}
			}
			bool Fixed(int x) => x<left || x>=w-right || (x>=center && x<center+split);
			int Text(int x,int y) => original && y>=0 ? chrome[y*w+x] : compact ? dense.Pixels[(665+y)*350+x-left] : page.Pixels[(665+y)*page.Width+(name=="strip"?360:426)+x-left-(x>=center+split ? split : 0)];
			ScreenFrame Sample()
			{
				int[] pixels=(int[])chrome.Clone();
				for(int y=top;y<h-bottom;y++)
					for(int x=left;x<w-right;x++)
						if(!Fixed(x)) pixels[y*w+x]=Text(x,y+pos);
				if (compact && name!="question")
				{
					// A floating control occludes part of the last two text lines.
					for(int y=116;y<153;y++) Array.Copy(chrome,y*w+574,pixels,y*w+574,33);
					if (Math.Abs(pos)%2==1)
						for(int y=248;y<264;y++) pixels[y*w+307] = Color.Black.ToArgb();
					// Text can move through the narrow gap between stacked inputs.
					if((name=="questionGap" || original) && pos!=0)
						for(int y=294;y<=300;y++)
							for(int x=left+25;x<w;x++) pixels[y*w+x]=dense.Pixels[(665+y+pos)*350+x-left];
				}
				if (name=="composer" && pos!=0)
					for (int row=h-bottom+42;row<h-bottom+58;row++) pixels[row*w+left+30]=Color.Black.ToArgb();
				if (original && pos==0 && !pixels.AsSpan().SequenceEqual(captured!.Pixels))
					throw new InvalidDataException("Initial viewport must be identical to the input screenshot.");
				byte[] gray=new byte[pixels.Length];
				for(int i=0;i<gray.Length;i++) gray[i]=(byte)((pixels[i]>>8)&255);
				return new ScreenFrame { Width=w,Height=h,Pixels=pixels,Gray=gray };
			}
			using var form=new RegionSelectorForm(new AppSettings { AutoOpen=false,AutoCopy=false,TrimFixedBars=false,
				FixedTop=69,FixedBottom=240 }) { FrameProviderForTest=Sample };
			form.StartHeadlessCaptureForTest(new Rectangle(0,0,w,h));
			SynchronizationContext.SetSynchronizationContext(null);
			var type=typeof(RegionSelectorForm);
			int State(string field)=>(int)type.GetField(field,flags)!.GetValue(form)!;
			var process=type.GetMethod("ProcessFrameAsync",flags)!.CreateDelegate<Func<ScreenFrame,int,Task<bool>>>(form);
			var read=type.GetMethod("CaptureFrame",flags)!.CreateDelegate<Func<ScreenFrame>>(form);
			int wrong=0,miss=0,first=0;
			int count=0;
			foreach(int step in steps)
			{
				pos+=step;min=Math.Min(pos,min);max=Math.Max(pos,max);count++;
				type.GetField("_wheelDirectionHint",flags)!.SetValue(form,Math.Sign(step));
				if (!process(read(),State("_wheelPumpRunId")).GetAwaiter().GetResult()) miss++;
				if (form.CursorForTest!=pos && wrong++==0) first=count;
			}
			using var image=form.BuildBitmapForTest();
			var actual=ScreenGrabber.DecodeBitmap(image);
			int body=0,fixedErrors=0;
			for(int i=0;i<Math.Min(h+max-min,image.Height);i++)
			for(int x=0;x<w;x++)
			{
				int y=i+min;
				bool bar=i<top || i>=h+max-min-bottom;
				int value=bar?chrome[(i<top?i:i-max+min)*w+x]:
					Fixed(x)? (y<top || y>=h-bottom ? -1 : chrome[y*w+x]) : Text(x,y);
				if (x<left || x>=w-right) value = y<0 || y>=h ? -1 : chrome[y*w+x];
				if (compact && !original && name!="question" && x>=574 && !bar && y-max>=116 && y-max<153)
					value=chrome[(y-max)*w+x];
				if(actual.Pixels[i*w+x]!=value)
				{
					if (bar || Fixed(x)) fixedErrors++;else body++;
				}
			}
			bool ok=wrong+miss+body+fixedErrors==0 && image.Height==h+max-min && !form.IncompleteForTest;
			Console.WriteLine($"{(ok?"PASS":"FAIL")} {name} {mode} wrong={wrong}/{steps.Length} first={first} miss={miss} body={body} panels={fixedErrors} LRTB={State("_fixedColumnLeft")}/{State("_fixedColumnRight")}/{State("_observedFixedTop")}/{State("_observedFixedBottom")}");
			if(!ok)Environment.ExitCode=1;
		}
		if(args.Length > 2 && args[2] != "--compact")
		{
			using var strip = new Bitmap(args[2]);
			var saved = ScreenGrabber.DecodeBitmap(strip);
			if (saved.Width != 942 || saved.Height != 600) throw new InvalidDataException("Expected a 942x600 strip.");
			foreach(bool hover in new[]{false,true}) ReplayStrip(saved,page,hover);
		}
		Directory.Delete(temp,true);
	}

	private static void ReplayStrip(ScreenFrame saved, ScreenFrame extension, bool hover)
	{
		const int w=942,h=200,left=245;
		int pos=0;
		int Pixel(int x,int y) => x<left ? (y<0 ? -1 : saved.Pixels[(400+y)*w+x]) :
			y>=-400 ? saved.Pixels[(400+y)*w+x] : extension.Pixels[(900+y)*extension.Width+300+x-left];
		ScreenFrame Sample()
		{
			var pixels=new int[w*h];
			var gray=new byte[w*h];
			for(int row=0;row<h;row++)
			for(int x=0;x<w;x++)
			{
				int i=row*w+x;
				int color=Pixel(x,row+(x<left?0:pos));
				if(hover && pos<=-400 && row>=62 && row<88 && x>=w-64 && x<w-12)
					color=Color.Gainsboro.ToArgb();
				pixels[i]=color;
				gray[i]=(byte)((((color>>16)&255)*299+((color>>8)&255)*587+(color&255)*114)/1000);
			}
			return new ScreenFrame { Width=w,Height=h,Pixels=pixels,Gray=gray };
		}
		using var form=new RegionSelectorForm(new AppSettings{AutoOpen=false,AutoCopy=false,TrimFixedBars=false,
			FixedTop=69,FixedBottom=240}){FrameProviderForTest=Sample};
		form.StartHeadlessCaptureForTest(new Rectangle(0,0,w,h));
		SynchronizationContext.SetSynchronizationContext(null);
		int[] positions={-4,-7,-12,-16,-28,-31,-45,-53,-66,-81,-98,-200,-221,-278,-290,-301,-312,-333,-347,-351,-361,-370,-383,-390,-397,-400,-415,-447,-488,-536,-580};
		int wrong=0,miss=0,first=0,body=0,panels=0;
		foreach (int y in positions)
		{
			pos=y;
			if(!form.ReadFrameForTest()) miss++;
			if (form.CursorForTest!=pos && wrong++==0) first=y;
		}
		using var bitmap=form.BuildBitmapForTest();
		var actual=ScreenGrabber.DecodeBitmap(bitmap);
		for(int row=0;row<Math.Min(h-pos,bitmap.Height);row++)
		for(int x=0;x<w;x++)
			if(actual.Pixels[row*w+x]!=Pixel(x,row+pos))
			{
				if(x<left) panels++; else body++;
			}
		bool ok=bitmap.Height==h-pos && wrong+miss+body+panels==0 && !form.IncompleteForTest;
		Console.WriteLine($"{(ok?"PASS":"FAIL")} shortCode {(hover?"hover":"up")} wrong={wrong}/{positions.Length} first={first} miss={miss} body={body} panels={panels}");
		if(!ok)Environment.ExitCode=1;
	}
}
