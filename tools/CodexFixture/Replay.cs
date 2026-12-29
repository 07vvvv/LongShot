using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
namespace LongShot;

internal static partial class CodexFixtureRunner
{
	private static partial int RunTests(string[] args)
	{
		string folder=Path.GetFullPath(args[1]);
		if (string.IsNullOrWhiteSpace(args[2]) || args[2] is "." or ".."
			|| args[2].IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return 2;
		string output=Path.Combine(folder,args[2]);
		Directory.CreateDirectory(output);
		foreach(string name in new[]{"CONFIG","LOG","TEST_OUTPUT"})
			Environment.SetEnvironmentVariable("LONGSHOT_"+name+"_DIR",output);
		using var stream=new DeflateStream(File.OpenRead(Path.Combine(folder,"frames.bin")),CompressionMode.Decompress);
		using var reader=new BinaryReader(stream);
		int w=reader.ReadInt32(),h=reader.ReadInt32();
		if(w<1||h<1||w*(long)h>1000000)throw new InvalidDataException();
		int start=args.Length>3?int.Parse(args[3]):0;
		int stop=args.Length>4?int.Parse(args[4]):500;
		int cut=args.Length>5?int.Parse(args[5]):0;
		int width=args.Length>6?int.Parse(args[6]):w;
		if (start<0 || stop<start || cut<0 || cut>h-50 || width<1 || width>w) return 2;
		byte[] bytes=new byte[w*h*4];
		int[]? order=args.Length>7 ? args[7].Split(',').Select(int.Parse).ToArray() : null;
		int[]? expected=args.Length>8 ? File.ReadLines(args[8]).Skip(1)
			.Select(line=>int.Parse(line.Split(',')[5])).ToArray() : null;
		var selected=new Dictionary<int,(long time,byte[] pixels)>();
		if(order!=null)
		{
			var wanted=order.ToHashSet();
			for(int i=0;wanted.Count>0;i++)
			{
				long time=reader.ReadInt64();
				if(time<0)throw new InvalidDataException("Missing source frame");
				reader.BaseStream.ReadExactly(bytes);
				if(wanted.Remove(i))
				{
					if ((selected.Count+1L)*bytes.Length > 1024L*1024*1024)
						throw new InvalidDataException("Replay selection exceeds 1 GiB. Use a shorter sequence.");
					selected[i]=(time,bytes.ToArray());
				}
			}
			stop=Math.Min(stop,order.Length-1);
		}
		ScreenFrame? previous=null,current=null;
		using var form=new RegionSelectorForm(new AppSettings{AutoOpen=false,AutoCopy=false,TrimFixedBars=false,
			FixedTop=69,FixedBottom=240,OutputFolder=output}){FrameProviderForTest=()=>current!};
		SynchronizationContext.SetSynchronizationContext(null);
		const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
		var type=typeof(RegionSelectorForm);
		int State(string k)=>(int)type.GetField(k,flags)!.GetValue(form)!;
		var process=type.GetMethod("ProcessFrameAsync",flags)!.CreateDelegate<Func<ScreenFrame,int,Task<bool>>>(form);
		var read=type.GetMethod("CaptureFrame",flags)!.CreateDelegate<Func<ScreenFrame>>(form);
		int total=0,low=0,high=0,reject=0,wrong=0,first=-1,up=0,down=0,frames=0;
		using var trace=new StreamWriter(Path.Combine(output,"positions.csv"));
		trace.WriteLine("index,ms,step,support,runnerUp,expected,actual,accepted,rows,left,right,top,bottom,source");
		for(int n=0;n<=stop;n++)
		{
			int source=order?[n]??n;
			long ms;
			if(order==null)
			{
				ms=reader.ReadInt64();
				if(ms<0)break;
				reader.BaseStream.ReadExactly(bytes);
			}
			else (ms,bytes)=selected[source];
			if(n<start)continue;
			int count=width*(h-cut);
			var pixels=new int[count];
			var gray=new byte[count];
			var raw=MemoryMarshal.Cast<byte,int>(bytes);
			for(int row=cut;row<h;row++)raw.Slice(row*w,width).CopyTo(pixels.AsSpan((row-cut)*width,width));
			for(int i=0;i<count;i++)
			{
				int c=pixels[i];
				gray[i]=(byte)((299*((c>>16)&255)+587*((c>>8)&255)+114*(c&255))/1000);
			}
			current=new ScreenFrame{Width=width,Height=h-cut,Pixels=pixels,Gray=gray};
			if(n==start)
			{
				form.StartHeadlessCaptureForTest(new Rectangle(0,0,width,h-cut));
				using var initial=form.BuildBitmapForTest();
				initial.Save(Path.Combine(output,"initial.png"),ImageFormat.Png);
				previous=current;
			}
			var (step,score,next)=Shift(previous!,current);
			// The reference is used for assertions. Only the sign of a
			// simulated wheel event reaches LongShot, never its distance.
			if(expected!=null)step=expected[source]-expected[order?[start]??start]-total;
			total+=step;
			low=Math.Min(low,total);
			high=Math.Max(high,total);
			if(step<0)up++;if(step>0)down++;
			bool ok=true;
			if(n!=start)
			{
				if(step!=0)type.GetField("_wheelDirectionHint",flags)!.SetValue(form,Math.Sign(step));
				ok=process(read(),State("_wheelPumpRunId")).GetAwaiter().GetResult();
				if(!ok)reject++;
				if(form.CursorForTest!=total && wrong++==0)first=n;
			}
			trace.WriteLine($"{n},{ms},{step},{score},{next},{total},{form.CursorForTest},{ok},{form.RowsForTest},{State("_fixedColumnLeft")},{State("_fixedColumnRight")},{State("_observedFixedTop")},{State("_observedFixedBottom")},{source}");
			previous=current;frames++;
		}
		if(frames==0)return 2;
		using var image=form.BuildBitmapForTest();
		image.Save(Path.Combine(output,"out.png"),ImageFormat.Png);
		Console.WriteLine($"frames={frames} up={up} down={down} range={low}..{high} pos={form.CursorForTest}/{total} height={image.Height}/{h-cut+high-low} miss={reject} wrong={wrong} first={first} incomplete={form.IncompleteForTest}");
		return reject!=0 || wrong!=0 || form.IncompleteForTest || image.Height!=h-cut+high-low ? 1 : 0;
	}

	// Independent reference on short, high-contrast horizontal snippets.
	// Do not use the app's pane finder, motion estimator or history.
	private static (int,int,int) Shift(ScreenFrame a,ScreenFrame b)
	{
		int w=a.Width,h=a.Height,limit=Math.Max(50,h-106);
		int[] votes=new int[h*2];
		var rows=new Dictionary<ulong,int>();
		for(int x=w/4;x+46<w;x+=41)
		{
			ulong Key(byte[] gray,int y)
			{
				int i=y*w+x;
				ulong k=0;
				for(int dx=0;dx<42;dx+=3) k=k*131+gray[i+dx];
				return k;
			}
			rows.Clear();
			for(int y=0;y<limit;y++)
				if(!rows.TryAdd(Key(a.Gray,y),y))rows[Key(a.Gray,y)]=-1;
			for(int y=0;y<limit;y++)
			{
				if(!rows.TryGetValue(Key(b.Gray,y),out int src) || src<0) continue;
				if(a.Gray.AsSpan(src*w+x,42).SequenceEqual(b.Gray.AsSpan(y*w+x,42)))
					votes[h+src-y]++;
			}
		}
		int stationary=votes[h];
		votes[h]=0;
		int best=Array.IndexOf(votes,votes.Max()),score=votes[best];
		if(stationary>score*2) return (0,stationary,score);
		votes[best]=0;
		return (score<5 ? 0 : best-h,score,votes.Max());
	}
}
