using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text;
using System.Text.Json;

namespace VrcRecentOcrChecker;

internal sealed class OcrPipeline
{
    private const int RecentGridColumns = 4;
    private const int RecentGridRows = 9;
    private const int MinimumAcceptedOcrNameLength = 4;
    private static readonly double[] RowCenters = [0.035, 0.148, 0.261, 0.374, 0.487, 0.600, 0.713, 0.826, 0.939];
    private static readonly double[] ColumnCenters = [0.070, 0.320, 0.570, 0.820];

    private readonly ToolAppContext _app;
    private readonly RecentOcrState _state;

    public OcrPipeline(ToolAppContext app, RecentOcrState state)
    {
        _app = app;
        _state = state;
    }

    public string CaptureRectangle(Rectangle rectangle)
    {
        Directory.CreateDirectory(_app.TempDirectory);
        var path = Path.Combine(_app.TempDirectory, $"capture-{Guid.NewGuid():N}.png");
        Thread.Sleep(350);

        using var bitmap = new Bitmap(rectangle.Width, rectangle.Height);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.CopyFromScreen(rectangle.X, rectangle.Y, 0, 0, rectangle.Size);
        }

        const int maxDimension = 2400;
        const int targetDimension = 1800;
        var largest = Math.Max(rectangle.Width, rectangle.Height);
        var scale = 1.0;
        if (largest > maxDimension)
        {
            scale = maxDimension / (double)largest;
        }
        else if (largest < targetDimension)
        {
            scale = Math.Min(targetDimension / (double)largest, maxDimension / (double)largest);
        }

        if (Math.Abs(scale - 1.0) > 0.01)
        {
            var scaledWidth = Math.Max(1, (int)Math.Round(rectangle.Width * scale));
            var scaledHeight = Math.Max(1, (int)Math.Round(rectangle.Height * scale));
            using var scaled = new Bitmap(scaledWidth, scaledHeight);
            using (var scaledGraphics = Graphics.FromImage(scaled))
            {
                scaledGraphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                scaledGraphics.DrawImage(bitmap, 0, 0, scaledWidth, scaledHeight);
            }
            scaled.Save(path, ImageFormat.Png);
            _app.DebugLog.Write($"Capture scaled image from {rectangle.Width}x{rectangle.Height} to {scaledWidth}x{scaledHeight}, scale={scale:n2}");
        }
        else
        {
            bitmap.Save(path, ImageFormat.Png);
        }

        return path;
    }

    public string ConvertToNameTextOcrImage(string imagePath)
    {
        var path = Path.Combine(_app.TempDirectory, $"capture-{Guid.NewGuid():N}-name-text.png");
        using var original = new Bitmap(imagePath);
        using var output = new Bitmap(original.Width, original.Height, PixelFormat.Format32bppArgb);

        for (var y = 0; y < original.Height; y++)
        {
            var yRatio = y / (double)original.Height;
            var inNameY = RowCenters.Any(center => Math.Abs(yRatio - center) <= 0.028);
            for (var x = 0; x < original.Width; x++)
            {
                var xRatio = x / (double)original.Width;
                var color = original.GetPixel(x, y);
                var keep = inNameY && IsInNameXBand(xRatio) &&
                    color.A >= 32 &&
                    (IsNeutralNameTextPixel(color, 135, 55) || IsFriendYellowNameTextPixel(color, 135));

                var value = 255;
                if (keep)
                {
                    var brightness = IsFriendYellowNameTextPixel(color, 135) ? Math.Max(color.R, color.G) : Math.Min(color.R, Math.Min(color.G, color.B));
                    value = Math.Clamp(255 - brightness, 0, 150);
                }
                output.SetPixel(x, y, Color.FromArgb(255, value, value, value));
            }
        }

        output.Save(path, ImageFormat.Png);
        return path;
    }

    public DetailedOcrResult InvokeWindowsOcr(string imagePath)
    {
        var script = BuildOcrPowerShellScript(imagePath);
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -EncodedCommand {encoded}",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = _app.ToolRoot
        };
        psi.Environment["TEMP"] = _app.TempDirectory;
        psi.Environment["TMP"] = _app.TempDirectory;

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("PowerShell OCR process could not start.");
        var stdout = process.StandardOutput.ReadToEnd();
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit(60000);
        if (!process.HasExited)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("Windows OCR timed out.");
        }
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"Windows OCR failed: {stderr.Trim()}");
        }

        return ParseOcrJson(stdout);
    }

    public IReadOnlyList<ParsedOcrLine> ConvertOcrTextToLines(string text, int page)
    {
        var lines = new List<ParsedOcrLine>();
        if (string.IsNullOrEmpty(text))
        {
            return lines;
        }

        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var line = RecentOcrState.CleanOcrLine(raw);
            var norm = NameMatching.NormalizeName(line);
            if (norm.Length < MinimumAcceptedOcrNameLength)
            {
                _state.AddDiscarded(new OcrDiscardedLine("raw-text", page, raw, line, norm, "too_short"));
                continue;
            }
            if (line.Length > 48)
            {
                _state.AddDiscarded(new OcrDiscardedLine("raw-text", page, raw, line, norm, "too_long"));
                continue;
            }

            var ignored = RecentOcrState.OcrIgnoredWords.FirstOrDefault(word => norm == NameMatching.NormalizeName(word));
            if (!string.IsNullOrEmpty(ignored))
            {
                _state.AddDiscarded(new OcrDiscardedLine("raw-text", page, raw, line, norm, $"ignored_ui_word:{ignored}"));
                continue;
            }
            if (lines.Any(existing => string.Equals(existing.Text, line, StringComparison.Ordinal)))
            {
                _state.AddDiscarded(new OcrDiscardedLine("raw-text", page, raw, line, norm, "duplicate_within_capture"));
                continue;
            }

            lines.Add(new ParsedOcrLine(line, 0));
        }

        return lines;
    }

    public IReadOnlyList<ParsedOcrLine> ConvertOcrStructuredLinesToLines(
        IReadOnlyList<OcrLineInfo> ocrLines,
        int imageWidth,
        int imageHeight,
        int maxEntries,
        int alreadySeenSlots,
        int page)
    {
        var lineInfos = ocrLines.Where(l => !string.IsNullOrWhiteSpace(l.Text)).ToList();
        if (lineInfos.Count == 0)
        {
            return [];
        }

        if (imageWidth <= 0)
        {
            imageWidth = (int)Math.Ceiling(lineInfos.Max(l => l.Right));
        }
        if (imageHeight <= 0)
        {
            imageHeight = (int)Math.Ceiling(lineInfos.Max(l => l.Bottom));
        }

        var slotted = lineInfos
            .Select(item =>
            {
                var position = GetRecentNameGridPosition(item, imageWidth, imageHeight);
                return new SlottedLine(item, position);
            })
            .OrderBy(v => v.Position.SlotIndex)
            .ThenBy(v => v.Line.Top)
            .ThenBy(v => v.Line.Left)
            .ToList();

        var slotItems = new Dictionary<int, List<SlotPart>>();
        foreach (var item in slotted)
        {
            var line = RecentOcrState.CleanOcrLine(item.Line.Text);
            if (!item.Position.IsNameSlot)
            {
                _state.AddDiscarded(new OcrDiscardedLine("structured-line", page, item.Line.Text, line, NameMatching.NormalizeName(line), "outside_name_band", SlotIndex: item.Position.SlotIndex));
                continue;
            }

            var absoluteSlotIndex = alreadySeenSlots + item.Position.SlotIndex;
            if (maxEntries > 0 && absoluteSlotIndex >= maxEntries)
            {
                _state.AddDiscarded(new OcrDiscardedLine("structured-line", page, item.Line.Text, line, NameMatching.NormalizeName(line), "beyond_read_target", absoluteSlotIndex + 1, item.Position.SlotIndex));
                break;
            }

            var norm = NameMatching.NormalizeName(line);
            if (norm.Length < MinimumAcceptedOcrNameLength)
            {
                _state.AddDiscarded(new OcrDiscardedLine("structured-line", page, item.Line.Text, line, norm, "too_short", absoluteSlotIndex + 1, item.Position.SlotIndex));
                continue;
            }
            if (line.Length > 48)
            {
                _state.AddDiscarded(new OcrDiscardedLine("structured-line", page, item.Line.Text, line, norm, "too_long", absoluteSlotIndex + 1, item.Position.SlotIndex));
                continue;
            }

            var ignored = RecentOcrState.OcrIgnoredWords.FirstOrDefault(word => norm == NameMatching.NormalizeName(word));
            if (!string.IsNullOrEmpty(ignored))
            {
                _state.AddDiscarded(new OcrDiscardedLine("structured-line", page, item.Line.Text, line, norm, $"ignored_status_or_ui:{ignored}", absoluteSlotIndex + 1, item.Position.SlotIndex));
                continue;
            }

            if (!slotItems.TryGetValue(item.Position.SlotIndex, out var parts))
            {
                parts = [];
                slotItems[item.Position.SlotIndex] = parts;
            }
            parts.Add(new SlotPart(line, item.Line.Left, item.Line.Top, item.Line.Right, item.Line.Bottom, item.Line.Height, item.Position.SlotIndex, absoluteSlotIndex, norm));
        }

        var accepted = new List<ParsedOcrLine>();
        var acceptedKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pair in slotItems.OrderBy(p => p.Key))
        {
            var parts = pair.Value.OrderBy(p => p.Top).ThenBy(p => p.Left).ToList();
            var minTop = parts.Min(p => p.Top);
            var avgHeight = parts.Average(p => p.Height);
            if (avgHeight <= 0) avgHeight = 12.0;
            var nameTopLimit = minTop + Math.Max(8.0, avgHeight * 0.75);
            var nameParts = parts
                .Where(p => p.Top <= nameTopLimit)
                .OrderBy(p => p.Left)
                .ThenBy(p => p.Top)
                .ToList();
            var line = RecentOcrState.CleanOcrLine(string.Join(" ", nameParts.Select(p => p.Text)));
            var norm = NameMatching.NormalizeName(line);
            var absoluteSlotIndex = parts.Count > 0 ? parts[0].AbsoluteSlotIndex : -1;

            if (norm.Length < MinimumAcceptedOcrNameLength)
            {
                _state.AddDiscarded(new OcrDiscardedLine("structured-slot", page, line, line, norm, "combined_too_short", absoluteSlotIndex + 1, pair.Key));
                continue;
            }
            if (line.Length > 48)
            {
                _state.AddDiscarded(new OcrDiscardedLine("structured-slot", page, line, line, norm, "combined_too_long", absoluteSlotIndex + 1, pair.Key));
                continue;
            }
            if (!acceptedKeys.Add(norm))
            {
                _state.AddDiscarded(new OcrDiscardedLine("structured-slot", page, line, line, norm, "duplicate_within_capture", absoluteSlotIndex + 1, pair.Key));
                continue;
            }

            accepted.Add(new ParsedOcrLine(line, absoluteSlotIndex + 1, pair.Key, absoluteSlotIndex));
        }

        return accepted;
    }

    public OcrAreaCheckResult InvokeOcrAreaCheck(Rectangle rectangle)
    {
        var previousDiscarded = _state.DiscardedLines.ToList();
        _state.DiscardedLines.Clear();
        string? imagePath = null;
        string? preprocessedImagePath = null;
        try
        {
            imagePath = CaptureRectangle(rectangle);
            var ocrImagePath = imagePath;
            var source = "元キャプチャ";
            try
            {
                preprocessedImagePath = ConvertToNameTextOcrImage(imagePath);
                ocrImagePath = preprocessedImagePath;
                source = "名前部分を前処理した画像";
            }
            catch (Exception ex)
            {
                source = "元キャプチャ（前処理失敗）";
                _app.DebugLog.Write($"OCR area check preprocessing failed: {ex.Message}");
            }

            var result = InvokeWindowsOcr(ocrImagePath);
            var visibleSlots = RecentGridColumns * RecentGridRows;
            var parsed = ConvertOcrStructuredLinesToLines(result.Lines, result.ImageWidth, result.ImageHeight, visibleSlots, 0, 1).ToList();
            var adoptionRate = result.Lines.Count > 0 ? parsed.Count / (double)result.Lines.Count : 0.0;
            var lowAdoption = result.Lines.Count >= 6 && adoptionRate < 0.15;
            if (result.Text.Length > 0 && (parsed.Count == 0 || lowAdoption))
            {
                var fallback = ConvertOcrTextToLines(result.Text, 1);
                parsed = parsed.Count == 0 ? fallback.ToList() : parsed.Concat(fallback).ToList();
            }

            return new OcrAreaCheckResult(
                parsed.Count,
                _state.DiscardedLines.Count,
                parsed.Select(p => p.Text).Where(v => !string.IsNullOrWhiteSpace(v)).Take(8).ToList(),
                source,
                result.Text.Length,
                result.Lines.Count,
                result.ImageWidth,
                result.ImageHeight);
        }
        finally
        {
            TryDelete(imagePath);
            TryDelete(preprocessedImagePath);
            _state.DiscardedLines.Clear();
            _state.DiscardedLines.AddRange(previousDiscarded);
            CleanupTemporaryFiles();
        }
    }

    public void CleanupTemporaryFiles()
    {
        // Capture images are deleted after each OCR operation. Diagnostic files
        // intentionally remain in .tmp so heuristic decisions can be inspected.
    }

    private static GridPosition GetRecentNameGridPosition(OcrLineInfo line, int imageWidth, int imageHeight)
    {
        if (imageWidth <= 0 || imageHeight <= 0)
        {
            return new GridPosition(false, -1, -1, -1, 0.0, 0.0);
        }

        var centerYRatio = line.CenterY / imageHeight;
        var leftRatio = line.Left / imageWidth;
        var rowIndex = GetNearestGridIndex(centerYRatio, RowCenters, 0.055);
        var columnIndex = GetNearestGridIndex(leftRatio, ColumnCenters, 0.13);
        if (rowIndex < 0 || columnIndex < 0)
        {
            return new GridPosition(false, rowIndex, columnIndex, -1, centerYRatio, leftRatio);
        }

        return new GridPosition(true, rowIndex, columnIndex, rowIndex * RecentGridColumns + columnIndex, centerYRatio, leftRatio);
    }

    private static int GetNearestGridIndex(double value, double[] centers, double maxDistance)
    {
        var bestIndex = -1;
        var bestDistance = double.PositiveInfinity;
        for (var i = 0; i < centers.Length; i++)
        {
            var distance = Math.Abs(value - centers[i]);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestIndex = i;
            }
        }
        return bestDistance <= maxDistance ? bestIndex : -1;
    }

    private static bool IsInNameXBand(double xRatio)
    {
        for (var column = 0; column < RecentGridColumns; column++)
        {
            var columnStart = column / (double)RecentGridColumns;
            if (xRatio >= columnStart + 0.070 && xRatio <= columnStart + 0.248)
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsNeutralNameTextPixel(Color color, int minChannel, int maxChannelSpread)
    {
        var max = Math.Max(color.R, Math.Max(color.G, color.B));
        var min = Math.Min(color.R, Math.Min(color.G, color.B));
        return min >= minChannel && max - min <= maxChannelSpread;
    }

    private static bool IsFriendYellowNameTextPixel(Color color, int minChannel)
    {
        var rgMax = Math.Max(color.R, color.G);
        var rgDelta = color.R - color.G;
        return color.R >= 110 &&
            color.G >= 90 &&
            rgMax >= Math.Max(105, minChannel - 35) &&
            color.B <= 130 &&
            color.R - color.B >= 55 &&
            color.G - color.B >= 35 &&
            rgDelta >= -35 &&
            rgDelta <= 95;
    }

    private static DetailedOcrResult ParseOcrJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var lines = new List<OcrLineInfo>();
        foreach (var line in root.GetProperty("Lines").EnumerateArray())
        {
            lines.Add(new OcrLineInfo(
                line.GetProperty("Text").GetString() ?? string.Empty,
                line.TryGetProperty("Words", out var words) ? words.EnumerateArray().Select(w => w.GetString() ?? string.Empty).ToList() : [],
                line.GetProperty("Left").GetDouble(),
                line.GetProperty("Top").GetDouble(),
                line.GetProperty("Right").GetDouble(),
                line.GetProperty("Bottom").GetDouble(),
                line.GetProperty("Width").GetDouble(),
                line.GetProperty("Height").GetDouble(),
                line.GetProperty("CenterX").GetDouble(),
                line.GetProperty("CenterY").GetDouble()));
        }

        return new DetailedOcrResult(
            root.GetProperty("Text").GetString() ?? string.Empty,
            root.GetProperty("EngineLanguage").GetString() ?? string.Empty,
            root.GetProperty("ImageWidth").GetInt32(),
            root.GetProperty("ImageHeight").GetInt32(),
            lines);
    }

    private static string BuildOcrPowerShellScript(string imagePath)
    {
        var escaped = imagePath.Replace("'", "''");
        return @"
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null = [Windows.Storage.StorageFile, Windows.Storage, ContentType=WindowsRuntime]
$null = [Windows.Graphics.Imaging.BitmapDecoder, Windows.Graphics.Imaging, ContentType=WindowsRuntime]
$null = [Windows.Graphics.Imaging.SoftwareBitmap, Windows.Graphics.Imaging, ContentType=WindowsRuntime]
$null = [Windows.Media.Ocr.OcrEngine, Windows.Foundation.UniversalApiContract, ContentType=WindowsRuntime]
function Await($Operation, [Type]$ResultType) {
    $method = [System.WindowsRuntimeSystemExtensions].GetMethods() |
        Where-Object { $_.Name -eq 'AsTask' -and $_.IsGenericMethodDefinition -and $_.GetParameters().Count -eq 1 } |
        Select-Object -First 1
    $task = $method.MakeGenericMethod($ResultType).Invoke($null, @($Operation))
    $task.Wait()
    return $task.Result
}
function TextValue($value) {
    if ($null -eq $value) { return '' }
    return [string]$value
}
$langs = [Windows.Media.Ocr.OcrEngine]::AvailableRecognizerLanguages
$ja = $langs | Where-Object { $_.LanguageTag -eq 'ja' } | Select-Object -First 1
if ($ja) { $engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromLanguage($ja) } else { $engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromUserProfileLanguages() }
if (-not $engine) { throw 'Windows OCR engine is not available.' }
$file = Await ([Windows.Storage.StorageFile]::GetFileFromPathAsync('" + escaped + @"')) ([Windows.Storage.StorageFile])
$stream = Await ($file.OpenReadAsync()) ([Windows.Storage.Streams.IRandomAccessStreamWithContentType])
try {
    $decoder = Await ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($stream)) ([Windows.Graphics.Imaging.BitmapDecoder])
    $bitmap = Await ($decoder.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap])
    if ($bitmap.BitmapPixelFormat -ne [Windows.Graphics.Imaging.BitmapPixelFormat]::Bgra8) {
        $bitmap = [Windows.Graphics.Imaging.SoftwareBitmap]::Convert($bitmap, [Windows.Graphics.Imaging.BitmapPixelFormat]::Bgra8, [Windows.Graphics.Imaging.BitmapAlphaMode]::Ignore)
    }
    $result = Await ($engine.RecognizeAsync($bitmap)) ([Windows.Media.Ocr.OcrResult])
    $lineInfos = @()
    foreach ($ocrLine in $result.Lines) {
        $wordTexts = @()
        $left = [double]::PositiveInfinity
        $top = [double]::PositiveInfinity
        $right = [double]::NegativeInfinity
        $bottom = [double]::NegativeInfinity
        foreach ($word in $ocrLine.Words) {
            $wordTexts += (TextValue $word.Text)
            $rect = $word.BoundingRect
            $left = [Math]::Min($left, [double]$rect.X)
            $top = [Math]::Min($top, [double]$rect.Y)
            $right = [Math]::Max($right, [double]($rect.X + $rect.Width))
            $bottom = [Math]::Max($bottom, [double]($rect.Y + $rect.Height))
        }
        if ([double]::IsInfinity($left)) {
            $left = 0; $top = 0; $right = 0; $bottom = 0
        }
        $lineInfos += [pscustomobject]@{
            Text = TextValue $ocrLine.Text
            Words = @($wordTexts)
            Left = $left
            Top = $top
            Right = $right
            Bottom = $bottom
            Width = [Math]::Max(0, $right - $left)
            Height = [Math]::Max(0, $bottom - $top)
            CenterX = $left + (($right - $left) / 2.0)
            CenterY = $top + (($bottom - $top) / 2.0)
        }
    }
    [pscustomobject]@{
        Text = TextValue $result.Text
        EngineLanguage = TextValue $engine.RecognizerLanguage.LanguageTag
        ImageWidth = [int]$bitmap.PixelWidth
        ImageHeight = [int]$bitmap.PixelHeight
        Lines = @($lineInfos)
    } | ConvertTo-Json -Depth 8
}
finally {
    if ($stream) { $stream.Dispose() }
}
";
    }

    private static void TryDelete(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try { File.Delete(path); } catch { }
    }

    private sealed record GridPosition(bool IsNameSlot, int RowIndex, int ColumnIndex, int SlotIndex, double CenterYRatio, double LeftRatio);
    private sealed record SlottedLine(OcrLineInfo Line, GridPosition Position);
    private sealed record SlotPart(string Text, double Left, double Top, double Right, double Bottom, double Height, int SlotIndex, int AbsoluteSlotIndex, string Normalized);
}
