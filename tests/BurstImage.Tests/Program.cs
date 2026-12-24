// A plain console runner: no test framework package was reachable when this repo was created.
// Run with: dotnet run --project tests/BurstImage.Tests      (exit code 1 when a test fails)
using System.Text.Json.Nodes;
using BurstImage.Core;
using BurstImage.McpServer;
using BurstImage.Tests;

string temp = Directory.CreateTempSubdirectory("burst-image-tests-").FullName;
int number = 0, failed = 0;

string NewFolder(params (string Name, byte[] Data)[] files)
{
    string dir = Directory.CreateDirectory(Path.Combine(temp, $"t{number}", "root")).FullName;
    foreach (var (name, data) in files) File.WriteAllBytes(Path.Combine(dir, name), data);
    return dir;
}
ProbeResult Probe(string dir, string? pattern = null, int? expected = null) =>
    new SequenceProbe(new AllowedRoots([dir])).Probe(dir, pattern, expected);
void Equal<T>(T expected, T actual, string what)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{what}: expected {expected}, got {actual}");
}
void Refused(Action a, string part)
{
    try { a(); }
    catch (ToolInputException e) when (e.Message.Contains(part)) { return; }
    throw new Exception($"Expected a refusal containing '{part}'.");
}
void Test(string name, Action body)
{
    number++;
    try { body(); Console.WriteLine($"PASS {name}"); }
    catch (Exception e) { failed++; Console.WriteLine($"FAIL {name}: {e.Message}"); }
}

foreach (bool le in new[] { true, false })
    Test($"reads size and EXIF, {(le ? "little" : "big")} endian", () =>
    {
        var j = Probe(NewFolder(("a.jpg", TestJpeg.Make(7008, 4672, sub: "05", littleEndian: le)))).Frames[0].Jpeg;
        Equal(7008, j.Width, "width");
        Equal(4672, j.Height, "height");
        Equal(new DateTime(2026, 1, 2, 3, 4, 5, 50), j.CapturedAt, "capture time keeps the leading zero of the subseconds");
        Equal(1.0 / 250, j.ExposureSeconds, "exposure");
        Equal(2.8, j.FNumber, "f-number");
        Equal(800, j.Iso, "iso");
        Equal(35.0, j.FocalLengthMm, "focal length");
        Equal(1, j.ColorSpace, "color space");
        Equal(1, j.Orientation, "orientation");
    });

Test("natural order, gaps, median and breaks", () =>
{
    var r = Probe(NewFolder(
        ("f10.jpg", TestJpeg.Make(taken: "2026:01:02 03:04:07", sub: "30")),
        ("f2.JPG", TestJpeg.Make(sub: "10")), ("f1.jpg", TestJpeg.Make(sub: "00")), ("f3.jpeg", TestJpeg.Make(sub: "20"))));
    Equal("f1.jpg,f2.JPG,f3.jpeg,f10.jpg", string.Join(",", r.Frames.Select(f => f.File)), "order");
    Equal(null, r.Frames[0].GapSeconds, "first gap");
    Equal(0.1, r.Frames[1].GapSeconds, "second gap");
    Equal(2.1, r.Frames[3].GapSeconds, "last gap");
    Equal(0.1, r.MedianGapSeconds, "median");
    Equal(2.3, r.DurationSeconds, "duration");
    Equal("3", string.Join(",", r.BreaksBefore), "breaks");
    Equal(true, r.Ready, "ready");
});

Test("a truncated file is incomplete and not ready", () =>
{
    var r = Probe(NewFolder(("a.jpg", TestJpeg.Make()), ("b.jpg", TestJpeg.Make(complete: false))));
    Equal(1, r.CompleteCount, "complete");
    Equal(false, r.Ready, "ready");
    Equal(600, r.Frames[1].Jpeg.Width, "headers are still read");
});

Test("expected_count controls ready", () =>
{
    string dir = NewFolder(("a.jpg", TestJpeg.Make()));
    Equal(false, Probe(dir, expected: 2).Ready, "ready with 2 expected");
    Equal(true, Probe(dir, expected: 1).Ready, "ready with 1 expected");
    Equal(false, Probe(NewFolder(), "*.none").Ready, "ready with no files");
});

Test("a file cut or damaged at any byte never throws", () =>
{
    byte[] good = TestJpeg.Make();
    for (int n = 0; n < good.Length; n++) JpegReader.Read(new MemoryStream(good[..n]));
    var random = new Random(1);
    for (int n = 0; n < 20000; n++)
    {
        byte[] bad = [.. good];
        for (int k = 0; k < 4; k++) bad[random.Next(bad.Length)] = (byte)random.Next(256);
        JpegReader.Read(new MemoryStream(bad));
    }
});

Test("different sizes and missing capture time give warnings", () =>
{
    var r = Probe(NewFolder(("a.jpg", TestJpeg.Make()), ("b.jpg", TestJpeg.Make(400, 600, taken: null))));
    Equal(false, r.SameSize, "same size");
    Equal(2, r.Warnings.Count, "warnings");
    Equal(null, r.Frames[1].GapSeconds, "gap");
});

Test("paths outside the roots are refused", () =>
{
    string root = NewFolder();
    string sibling = Directory.CreateDirectory(root + "-other").FullName;
    var probe = new SequenceProbe(new AllowedRoots([root]));
    Refused(() => probe.Probe(sibling), "outside");
    Refused(() => probe.Probe(Path.Combine(root, "..")), "outside");
    Refused(() => probe.Probe("relative"), "absolute");
    Refused(() => probe.Probe(root, "../*.jpg"), "pattern");
    if (OperatingSystem.IsWindows()) return;  // creating links needs extra rights there
    File.WriteAllBytes(Path.Combine(sibling, "x.jpg"), TestJpeg.Make());
    Directory.CreateSymbolicLink(Path.Combine(root, "link"), sibling);
    Refused(() => probe.Probe(Path.Combine(root, "link")), "outside");
    File.CreateSymbolicLink(Path.Combine(root, "x.jpg"), Path.Combine(sibling, "x.jpg"));
    Equal(0, probe.Probe(root).FrameCount, "linked files are skipped");
});

Test("protocol: handshake, list, call, errors", () =>
{
    string dir = NewFolder(("a.jpg", TestJpeg.Make()));
    var server = new StdioServer(new ProbeSequenceTool(new AllowedRoots([dir])), TextReader.Null, TextWriter.Null, TextWriter.Null);
    JsonObject? Send(string method, JsonObject? p = null) =>
        server.Handle(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = 7, ["method"] = method, ["params"] = p }.ToJsonString());
    JsonObject Call(JsonObject a) => Send("tools/call", new JsonObject { ["name"] = "probe_sequence", ["arguments"] = a })!["result"]!.AsObject();

    Equal("2025-06-18", (string?)Send("initialize", new JsonObject { ["protocolVersion"] = "2025-06-18" })!["result"]!["protocolVersion"], "version");
    Equal("2025-11-25", (string?)Send("initialize", new JsonObject { ["protocolVersion"] = "2099-01-01" })!["result"]!["protocolVersion"], "fallback version");
    Equal("probe_sequence", (string?)Send("tools/list")!["result"]!["tools"]![0]!["name"], "tool name");
    Equal(1, (int)Call(new JsonObject { ["folder"] = dir })["structuredContent"]!["frame_count"]!, "frame count");
    Equal(true, (bool?)Call(new JsonObject { ["folder"] = temp })["isError"], "outside root");
    Equal(true, (bool?)Call(new JsonObject { ["folder"] = 5 })["isError"], "wrong type");
    Equal(true, (bool?)Call(new JsonObject { ["folder"] = dir, ["nope"] = 1 })["isError"], "unknown argument");
    Equal(-32601, (int)Send("server/discover")!["error"]!["code"]!, "unknown method");
    Equal(-32700, (int)server.Handle("{oops")!["error"]!["code"]!, "bad JSON");
    Equal(null, server.Handle("""{"jsonrpc":"2.0","method":"notifications/initialized"}"""), "notification");
});

Directory.Delete(temp, recursive: true);
Console.WriteLine($"{number - failed} of {number} tests passed");
return failed == 0 ? 0 : 1;
