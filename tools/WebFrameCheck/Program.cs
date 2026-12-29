using System.Drawing;
using System.Drawing.Imaging;
using System.Text.Json;
using LongShot;

bool metaMode = args.Length >= 2 && args[0] == "--meta";
if (!metaMode && args.Length < 2)
{
    Console.WriteLine("usage: WebFrameCheck <frame1.png> <frame2.png> [...]");
    Console.WriteLine("       WebFrameCheck --meta <meta.json>");
    return 1;
}

string? siteName = null;
List<(string File, int Hint)> inputs = new();
if (metaMode)
{
    string metaPath = Path.GetFullPath(args[1]);
    using JsonDocument document = JsonDocument.Parse(File.ReadAllText(metaPath));
    JsonElement root = document.RootElement;
    siteName = root.TryGetProperty("site", out JsonElement siteElement) ? siteElement.GetString() : null;
    string framesFolder = Path.Combine(Path.GetDirectoryName(metaPath) ?? ".", "frames");
    JsonElement frames = root.GetProperty("frames");
    int previousActual = int.MinValue;
    foreach (JsonElement frame in frames.EnumerateArray())
    {
        int actual = (int)Math.Round(frame.GetProperty("actual").GetDouble());
        int hint = previousActual == int.MinValue ? 0 : actual - previousActual;
        inputs.Add((Path.Combine(framesFolder, frame.GetProperty("file").GetString() ?? ""), hint));
        previousActual = actual;
    }
    if (inputs.Count >= 2)
    {
        inputs[0] = (inputs[0].File, inputs[1].Hint);
    }
}
else
{
    int hint = int.TryParse(Environment.GetEnvironmentVariable("WEB_HINT"), out int parsedHint) ? parsedHint : 0;
    foreach (string file in args)
    {
        inputs.Add((file, hint));
    }
}

ScreenFrame? previous = null;
ScreenFrame? first = null;
ScrollAccumulator? accumulator = null;
int pairs = 0;
int validPairs = 0;
int exactPairs = 0;
int rejectedPairs = 0;
long absoluteError = 0;
int maximumError = 0;
List<string> failures = new();
foreach ((string file, int hint) in inputs)
{
    ScreenFrame frame = Load(file);
    if (previous == null)
    {
        first = frame;
        accumulator = new ScrollAccumulator(trimFixedBars: true, maxPixels: 30000000);
        accumulator.AddFirstFrame(frame);
        previous = frame;
        continue;
    }
    pairs++;
    ScreenFrame alignPrev = previous;
    ScreenFrame alignNext = frame;
    ScreenFrame? alignFirst = first;
    Evaluation eval = default;
    bool fastRaw = Environment.GetEnvironmentVariable("WEB_FAST_FIRST") == "1";
    bool rawAccepted = false;
    if (fastRaw)
    {
        eval = Evaluate(alignPrev, alignNext, alignFirst, hint);
        rawAccepted = eval.Accepted;
    }
    if (!rawAccepted)
    {
        var prepared = FrameStitcher.PrepareAlignmentPair(previous, frame, first, hint);
        alignPrev = prepared.Prev;
        alignNext = prepared.Next;
        alignFirst = prepared.First;
        eval = Evaluate(alignPrev, alignNext, alignFirst, hint);
    }
    if (!eval.Accepted)
    {
        int width = Math.Min(alignPrev.Width, alignNext.Width);
        foreach ((double leftFraction, double rightFraction) in FrameStitcher.CenterBands)
        {
            int left = (int)Math.Round(width * leftFraction);
            int right = (int)Math.Round(width * rightFraction);
            if (right - left < 360)
            {
                continue;
            }
            ScreenFrame bandPrev = FrameStitcher.CropColumns(alignPrev, left, right);
            ScreenFrame bandNext = FrameStitcher.CropColumns(alignNext, left, right);
            ScreenFrame? bandFirst = alignFirst == null
                ? null
                : FrameStitcher.CropColumns(alignFirst, left, right);
            Evaluation bandEval = Evaluate(bandPrev, bandNext, bandFirst, hint);
            if (Environment.GetEnvironmentVariable("WEB_TRACE_BANDS") == "1")
            {
                Console.WriteLine($"BAND {left}..{right} accepted={bandEval.Accepted} dh={bandEval.Dh} score={bandEval.Score:F2} reason={bandEval.EdgeReason}");
            }
            if (bandEval.Accepted)
            {
                eval = bandEval with { Reason = $"band {left}..{right} " + bandEval.Reason };
                break;
            }
        }
    }
    int dh = eval.Dh;
    int detectedTop = eval.Top;
    int detectedBottom = eval.Bottom;
    bool accepted = eval.Accepted && accumulator != null;
    if (accepted)
    {
        accumulator!.Push(frame, dh, detectedTop, detectedBottom);
        validPairs++;
        int error = Math.Abs(dh - hint);
        absoluteError += error;
        maximumError = Math.Max(maximumError, error);
        if (error <= 1)
        {
            exactPairs++;
        }
    }
    else
    {
        rejectedPairs++;
        failures.Add($"{Path.GetFileName(file)}:hint={hint},dh={dh},reject={eval.EdgeReason}");
    }
    Console.WriteLine(
        $"{Path.GetFileName(file)}: actual={hint} full={eval.Full} dh={dh} score={eval.Score:F2} edges={eval.Top}/{eval.Bottom} " +
        $"accepted={accepted} reason={eval.Reason} edgesReason={eval.EdgeReason} " +
        $"fast={eval.Fast} fastDh={eval.FastDh} fastScore={eval.FastScore:F2}");
    previous = frame;
}

int stitchedHeight = 0;
if (accumulator != null && accumulator.HasContent)
{
    using Bitmap stitched = accumulator.BuildBitmap();
    string output = Path.Combine(
        Path.GetDirectoryName(Path.GetFullPath(inputs[0].File)) ?? ".",
        "stitched.png");
    stitched.Save(output, ImageFormat.Png);
    stitchedHeight = stitched.Height;
    Console.WriteLine($"STITCHED {output} {stitched.Width}x{stitched.Height}");
}
double meanError = validPairs > 0 ? absoluteError / (double)validPairs : double.MaxValue;
Console.WriteLine(
    $"SUMMARY site={siteName ?? Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(inputs[0].File)))} " +
    $"pairs={pairs} valid={validPairs} exact={exactPairs} rejected={rejectedPairs} " +
    $"meanErr={meanError:F2} maxErr={maximumError} stitchedH={stitchedHeight}");
foreach (string failure in failures)
{
    Console.WriteLine($"  FAILURE {failure}");
}
return rejectedPairs == 0 ? 0 : 2;

static Evaluation Evaluate(ScreenFrame alignPrev, ScreenFrame alignNext, ScreenFrame? alignFirst, int hint)
{
    bool fast = false;
    int fastDh = 0;
    double fastScore = double.MaxValue;
    int fastTop = 0;
    int fastBottom = 0;
    if (hint != 0)
    {
        fast = FrameStitcher.TryEstimateOffsetForWheel(
            alignPrev,
            alignNext,
            out fastDh,
            out fastScore,
            out fastTop,
            out fastBottom,
            hint,
            maximumShift: 1440);
    }
    (bool Ok, int Top, int Bottom, string Reason) Validate(int candidate, int candidateTop, int candidateBottom)
    {
        int validateTop = candidateTop;
        int validateBottom = candidateBottom;
        bool ok = FrameStitcher.ValidateScrollShift(
            alignPrev,
            alignNext,
            candidate,
            ref validateTop,
            ref validateBottom,
            alignFirst,
            out string reason,
            hint);
        return (ok, validateTop, validateBottom, reason);
    }
    Evaluation Accept(
        int candidate,
        double candidateScore,
        int candidateTop,
        int candidateBottom,
        bool full,
        bool hintValid,
        string reason)
    {
        var validated = Validate(candidate, candidateTop, candidateBottom);
        bool implausibleJump = candidate != 0
            && Math.Abs(hint) >= alignNext.Height * 3 / 4
            && Math.Abs(candidate) <= Math.Max(8, alignNext.Height / 64);
        if (implausibleJump)
        {
            validated = (false, validated.Top, validated.Bottom, "跨度过大");
        }
        if (Environment.GetEnvironmentVariable("WEB_TRACE_EVAL") == "1")
        {
            Console.WriteLine($"EVAL {reason} candidate={candidate} score={candidateScore:F2} ok={validated.Ok} edgeReason={validated.Reason}");
        }
        return new Evaluation(
            validated.Ok && candidate != 0,
            candidate,
            candidateScore,
            validated.Top,
            validated.Bottom,
            full,
            hintValid,
            fast,
            fastDh,
            fastScore,
            reason,
            validated.Reason);
    }
    string lastReason = "no-match";
    if (hint != 0 && fast)
    {
        Evaluation hinted = Accept(hint, fastScore, fastTop, fastBottom, true, true, "");
        if (hinted.Accepted)
        {
            return hinted;
        }
        lastReason = hinted.EdgeReason;
    }
    if (fast && fastDh != 0)
    {
        Evaluation fastCandidate = Accept(fastDh, fastScore, fastTop, fastBottom, true, false, "");
        if (fastCandidate.Accepted && fastScore <= FrameStitcher.TrustThreshold)
        {
            return fastCandidate;
        }
        lastReason = fastCandidate.EdgeReason;
    }
    if (FrameStitcher.TryEstimateOffset(alignPrev, alignNext, out int visualDh, out double visualScore, out int visualTop, out int visualBottom, 0))
    {
        Evaluation visual = Accept(visualDh, visualScore, visualTop, visualBottom, true, false, "visual");
        if (visual.Accepted)
        {
            return visual;
        }
        lastReason = visual.EdgeReason;
    }
    if (hint != 0
        && FrameStitcher.TryEstimateOffset(alignPrev, alignNext, out int hintedDh, out double hintedScore, out int hintedTop, out int hintedBottom, hint))
    {
        Evaluation hintedFull = Accept(hintedDh, hintedScore, hintedTop, hintedBottom, true, false, "hinted");
        if (hintedFull.Accepted)
        {
            return hintedFull;
        }
        lastReason = hintedFull.EdgeReason;
    }
    if (fast && fastDh != 0)
    {
        Evaluation fastFallback = Accept(fastDh, fastScore, fastTop, fastBottom, true, false, "fast");
        if (fastFallback.Accepted)
        {
            return fastFallback;
        }
        lastReason = fastFallback.EdgeReason;
    }
    return new Evaluation(false, 0, double.MaxValue, 0, 0, false, false, fast, fastDh, fastScore, "no-match", lastReason);
}

static ScreenFrame Load(string path)
{
    using Bitmap bitmap = new(path);
    int width = bitmap.Width;
    int height = bitmap.Height;
    int[] pixels = new int[width * height];
    byte[] gray = new byte[width * height];
    BitmapData data = bitmap.LockBits(
        new Rectangle(0, 0, width, height),
        ImageLockMode.ReadOnly,
        PixelFormat.Format32bppArgb);
    try
    {
        unsafe
        {
            for (int row = 0; row < height; row++)
            {
                int* source = (int*)((byte*)data.Scan0 + row * data.Stride);
                int offset = row * width;
                for (int column = 0; column < width; column++)
                {
                    int color = source[column];
                    pixels[offset + column] = color;
                    int blue = color & 0xFF;
                    int green = (color >> 8) & 0xFF;
                    int red = (color >> 16) & 0xFF;
                    gray[offset + column] = (byte)((red * 299 + green * 587 + blue * 114) / 1000);
                }
            }
        }
    }
    finally
    {
        bitmap.UnlockBits(data);
    }
    return new ScreenFrame
    {
        Width = width,
        Height = height,
        Pixels = pixels,
        Gray = gray,
    };
}

readonly record struct Evaluation(
    bool Accepted,
    int Dh,
    double Score,
    int Top,
    int Bottom,
    bool Full,
    bool HintValid,
    bool Fast,
    int FastDh,
    double FastScore,
    string Reason,
    string EdgeReason);
