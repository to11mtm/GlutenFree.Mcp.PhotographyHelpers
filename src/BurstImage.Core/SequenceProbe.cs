namespace BurstImage.Core;

public sealed record ProbeFrame
{
    public required int Index { get; init; }
    public required string File { get; init; }
    public required long Bytes { get; init; }
    public required JpegFacts Jpeg { get; init; }
    /// <summary>Seconds since the previous frame in the list; null when either capture time is unknown.</summary>
    public double? GapSeconds { get; init; }
    public string? Error { get; init; }
}

public sealed record ProbeResult
{
    public required int FrameCount { get; init; }
    public required int CompleteCount { get; init; }
    /// <summary>True when there is at least one frame, all are complete, and the count matches expected_count if given.</summary>
    public required bool Ready { get; init; }
    public required bool SameSize { get; init; }
    public double? MedianGapSeconds { get; init; }
    public double? DurationSeconds { get; init; }
    /// <summary>Indices of frames that start after a gap of more than 2.5 times the median: candidate cuts.</summary>
    public required IReadOnlyList<int> BreaksBefore { get; init; }
    public required IReadOnlyList<string> Warnings { get; init; }
    public required IReadOnlyList<ProbeFrame> Frames { get; init; }
}

public sealed class SequenceProbe(AllowedRoots roots)
{
    public const int MaxFrames = 2000;
    private const double BreakFactor = 2.5;

    public ProbeResult Probe(string folder, string? pattern = null, int? expectedCount = null)
    {
        string full = roots.RequireFolder(folder);
        string[] patterns = (pattern ?? "*.jpg;*.jpeg").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (patterns.Length == 0) throw new ToolInputException("pattern is empty.");
        if (patterns.Any(p => p.Contains('/') || p.Contains('\\') || p.Contains("..")))
            throw new ToolInputException("pattern must be a file name pattern, without folders.");
        if (expectedCount is < 1) throw new ToolInputException("expected_count must be 1 or more.");

        var options = new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive, RecurseSubdirectories = false };
        var warnings = new List<string>();
        var files = patterns.SelectMany(p => Directory.EnumerateFiles(full, p, options)).Distinct()
            .Order(NaturalFileNameComparer.Instance).ToList();
        int outside = files.RemoveAll(f => !roots.ContainsFile(f));
        if (outside > 0) warnings.Add($"Skipped {outside} file(s) that link outside the allowed root folders.");
        if (files.Count > MaxFrames) throw new ToolInputException($"{files.Count} files match; the limit is {MaxFrames}. Use a narrower pattern.");

        var frames = new List<ProbeFrame>(files.Count);
        foreach (string f in files)
        {
            var jpeg = new JpegFacts();
            long bytes = 0;
            string? error = null;
            try
            {
                // An exporter may still be writing the file, so allow it to keep its handle.
                using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                bytes = s.Length;
                jpeg = JpegReader.Read(s);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                error = $"Could not read the file ({e.GetType().Name}).";
            }
            double? gap = frames.Count > 0 && jpeg.CapturedAt is { } now && frames[^1].Jpeg.CapturedAt is { } before
                ? Math.Round((now - before).TotalSeconds, 4) : null;
            frames.Add(new ProbeFrame { Index = frames.Count, File = Path.GetFileName(f), Bytes = bytes, Jpeg = jpeg, GapSeconds = gap, Error = error });
        }

        double[] gaps = frames.Where(f => f.GapSeconds is not null).Select(f => f.GapSeconds!.Value).Order().ToArray();
        double? median = gaps.Length == 0 ? null
            : Math.Round((gaps[(gaps.Length - 1) / 2] + gaps[gaps.Length / 2]) / 2, 4);
        int complete = frames.Count(f => f.Jpeg.Complete);
        var sizes = frames.Where(f => f.Jpeg.Width is not null).Select(f => (f.Jpeg.Width, f.Jpeg.Height)).Distinct().Count();

        if (frames.Count == 0) warnings.Add("No files match the pattern.");
        if (complete < frames.Count) warnings.Add($"{frames.Count - complete} file(s) do not end with the JPEG end marker FF D9: an export may still be running, or a file is damaged.");
        if (expectedCount is { } want && want != frames.Count) warnings.Add($"Expected {want} files but found {frames.Count}.");
        if (sizes > 1) warnings.Add("Frames have different pixel sizes.");
        int undated = frames.Count(f => f.Jpeg.CapturedAt is null);
        if (undated > 0) warnings.Add($"{undated} file(s) have no readable capture time.");
        if (gaps.Any(g => g < 0)) warnings.Add("File name order and capture time order differ.");

        return new ProbeResult
        {
            FrameCount = frames.Count,
            CompleteCount = complete,
            Ready = frames.Count > 0 && complete == frames.Count && (expectedCount ?? frames.Count) == frames.Count,
            SameSize = sizes <= 1,
            MedianGapSeconds = median,
            DurationSeconds = frames.Count > 1 && frames[0].Jpeg.CapturedAt is { } a && frames[^1].Jpeg.CapturedAt is { } b
                ? Math.Round((b - a).TotalSeconds, 4) : null,
            BreaksBefore = median is > 0 ? frames.Where(f => f.GapSeconds > BreakFactor * median).Select(f => f.Index).ToList() : [],
            Warnings = warnings,
            Frames = frames,
        };
    }
}

/// <summary>Orders frame2 before frame10.</summary>
public sealed class NaturalFileNameComparer : IComparer<string>
{
    public static readonly NaturalFileNameComparer Instance = new();

    public int Compare(string? x, string? y)
    {
        ReadOnlySpan<char> a = Path.GetFileName(x.AsSpan()), b = Path.GetFileName(y.AsSpan());
        while (a.Length > 0 && b.Length > 0)
        {
            if (char.IsAsciiDigit(a[0]) && char.IsAsciiDigit(b[0]))
            {
                var da = TakeNumber(ref a);
                var db = TakeNumber(ref b);
                int c = da.Length != db.Length ? da.Length.CompareTo(db.Length) : da.SequenceCompareTo(db);
                if (c != 0) return c;
            }
            else
            {
                int c = char.ToUpperInvariant(a[0]).CompareTo(char.ToUpperInvariant(b[0]));
                if (c != 0) return c;
                a = a[1..];
                b = b[1..];
            }
        }
        int rest = a.Length.CompareTo(b.Length);
        return rest != 0 ? rest : string.CompareOrdinal(x, y);
    }

    private static ReadOnlySpan<char> TakeNumber(ref ReadOnlySpan<char> s)
    {
        int n = 0;
        while (n < s.Length && char.IsAsciiDigit(s[n])) n++;
        var digits = s[..n].TrimStart('0');
        s = s[n..];
        return digits;
    }
}
