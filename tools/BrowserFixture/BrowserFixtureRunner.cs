using System;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing.Imaging;

namespace LongShot;

internal static class BrowserFixtureRunner
{
    [STAThread]
    public static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        string outputRoot = Path.GetFullPath(args.Length > 0 ? args[0] : "results");
        Directory.CreateDirectory(outputRoot);
        Environment.SetEnvironmentVariable("LONGSHOT_CONFIG_DIR", outputRoot);
        Environment.SetEnvironmentVariable("LONGSHOT_LOG_DIR", outputRoot);
        Environment.SetEnvironmentVariable("LONGSHOT_TEST_OUTPUT_DIR", outputRoot);
        // Bind the same private pipeline in both the original build and current sources.
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var capture = typeof(RegionSelectorForm).GetMethod("CaptureFrame", flags)!;
        var process = typeof(RegionSelectorForm).GetMethod("ProcessFrame", flags)!;
        bool wheel = args.Contains("--wheel");
        var asyncProcess = typeof(RegionSelectorForm).GetMethod("ProcessFrameAsync", flags)!;
        var runId = typeof(RegionSelectorForm).GetField("_wheelPumpRunId", flags)!;
        foreach (int width in new[] { 1182, 1383 })
        {
            string input = "frames-" + width;
            int[] positions = File.ReadAllLines(input + "/positions.txt").Select(int.Parse).ToArray();
            ScreenFrame Load(string stem)
            {
                using var bitmap = new Bitmap(input + "/" + stem + ".png");
                return ScreenGrabber.DecodeBitmap(bitmap);
            }
            ScreenFrame[] frames = positions.Select((_, i) => Load(i.ToString())).ToArray();
            int height = frames[0].Height;
            const int left = 140, right = 102, top = 69, bottom = 240;
            ScreenFrame reference = Load("expected");
            int first = -positions.Min();
            if (reference.Width != width || reference.Height != height + positions.Max() - positions.Min())
                throw new InvalidDataException("Reference viewport dimensions differ from scroll range.");
            // Keep the sidebar only at the absolute position of the initial viewport.
            for (int y = top; y < reference.Height - bottom; y++)
            {
                int srcY = y - first;
                for (int x = 0; x < width; x++)
                    if (x < left || x >= width - right)
                        reference.Pixels[y * width + x] = srcY < top || srcY >= height - bottom ? -1 : frames[0].Pixels[srcY * width + x];
            }
            // Prove that the browser rendered identical text at each real scroll offset.
            // A changed layout or fractional re-rasterization invalidates this fixture.
            for (int k = 0; k < frames.Length; k++)
                for (int y = top; y < height - bottom; y++)
                {
                    int rowWidth = width - left - right;
                    Span<int> seen = frames[k].Pixels.AsSpan(y * width + left, rowWidth);
                    Span<int> truth = reference.Pixels.AsSpan((y + first + positions[k]) * width + left, rowWidth);
                    if (!seen.SequenceEqual(truth))
                        throw new InvalidDataException($"Browser pixels changed at width={width}, frame={k}, y={y}");
                }
            foreach (string mode in new[] { "manual", "autoSides", "trim", "leftTopBottom", "topOnly", "leftTop", "leftOnly", "allAuto", "bottomOnly" })
            {
                bool trim = mode == "trim";
                var settings = new AppSettings
                {
                    AutoCopy = false,
                    AutoOpen = false,
                    TrimFixedBars = trim,
                    MaxPixels = 30000000,
                    FixedLeft = mode == "manual" || mode.StartsWith("left", StringComparison.Ordinal) ? left : 0,
                    FixedRight = mode == "manual" ? right : 0,
                    FixedTop = mode is "allAuto" or "leftOnly" or "bottomOnly" ? 0 : top,
                    FixedBottom = mode is "allAuto" or "leftOnly" or "leftTop" or "topOnly" ? 0 : bottom
                };
                settings.Normalize();
                int i = 0;
                using var form = new RegionSelectorForm(settings) { FrameProviderForTest = () => frames[i], WheelPostForTest = (_, _) => true };
                form.StartHeadlessCaptureForTest(new Rectangle(0, 0, width, height));
                var read = capture.CreateDelegate<Func<ScreenFrame>>(form);
                var apply = process.CreateDelegate<Func<ScreenFrame, bool>>(form);
                var applyWheel = asyncProcess.CreateDelegate<Func<ScreenFrame, int, Task<bool>>>(form);
                int id = (int)runId.GetValue(form)!;
                SynchronizationContext.SetSynchronizationContext(null);
                var wrong = new List<string>();
                int rejected = 0;
                long before = GC.GetTotalAllocatedBytes(true);
                Stopwatch timer = Stopwatch.StartNew();
                for (i = 1; i < positions.Length; i++)
                {
                    ScreenFrame frame = read();
                    bool accepted = wheel ? applyWheel(frame, id).GetAwaiter().GetResult() : apply(frame);
                    if (!accepted) rejected++;
                    if (form.CursorForTest != positions[i]) wrong.Add($"{i}:{form.CursorForTest}/{positions[i]}");
                }
                timer.Stop();
                long allocated = GC.GetTotalAllocatedBytes(true) - before;
                using Bitmap actualBitmap = form.BuildBitmapForTest();
                ScreenFrame actual = ScreenGrabber.DecodeBitmap(actualBitmap);
                string output = Path.Combine(outputRoot, width + "-" + mode + ".png");
                actualBitmap.Save(output, ImageFormat.Png);
                if (actual.Width != width)
                    throw new InvalidDataException($"Output width={actual.Width}, expected={width}");
                int expectedHeight = reference.Height - (trim ? top + bottom : 0);
                int chrome = 0, text = 0, lines = 0;
                for (int y = 0; y < Math.Min(actual.Height, expectedHeight); y++)
                {
                    int previous = text;
                    int iy = y + (trim ? top : 0);
                    for (int x = 0; x < width; x++)
                        if (actual.Pixels[y * width + x] != reference.Pixels[iy * width + x])
                        {
                            if (x < left || x >= width - right || iy < top || iy >= reference.Height - bottom) chrome++;
                            else text++;
                        }
                    if (previous != text) lines++;
                }
                bool passed = !form.IncompleteForTest && rejected == 0 && chrome == 0 && text == 0 && wrong.Count == 0 && actual.Height == expectedHeight;
                if (!passed) Environment.ExitCode = 1;
                Console.WriteLine($"{(passed ? "PASS" : "FAIL")} {width} {mode} wheel={wheel} rows={actual.Height}/{expectedHeight} wrongPos={wrong.Count}/{positions.Length - 1} rejected={rejected} bodyPx={text} bodyRows={lines} chromePx={chrome} alignMs={timer.Elapsed.TotalMilliseconds:F1} allocatedMiB={allocated / 1048576.0:F1} firstWrong={wrong.FirstOrDefault()} columns={form.FixedColumnsMessageForTest} problem={form.IncompleteMessageForTest}");
                form.EndHeadlessCaptureForTest();
            }
        }
    }
}
