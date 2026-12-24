using System.Buffers.Binary;
using System.Text;

namespace BurstImage.Tests;

/// <summary>Builds small files with real JPEG segment structure and EXIF. There is no decodable picture inside.</summary>
internal static class TestJpeg
{
    public static byte[] Make(int width = 600, int height = 400, string? taken = "2026:01:02 03:04:05", string? sub = "00",
        bool littleEndian = true, bool complete = true)
    {
        var b = new List<byte> { 0xFF, 0xD8 };
        byte[] tiff = Tiff(taken, sub, littleEndian);
        Segment(b, 0xE1, [.. "Exif\0\0"u8, .. tiff]);
        Segment(b, 0xC0, [8, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 1, 1, 0x11, 0]);
        Segment(b, 0xDA, [1, 1, 0, 0, 63, 0]);
        b.AddRange([1, 2, 3, 4]);
        if (complete) b.AddRange([0xFF, 0xD9]);
        return [.. b];
    }

    private static void Segment(List<byte> b, byte marker, byte[] data) =>
        b.AddRange([0xFF, marker, (byte)((data.Length + 2) >> 8), (byte)(data.Length + 2), .. data]);

    private static byte[] Tiff(string? taken, string? sub, bool le)
    {
        byte[] U16(int v) { var x = new byte[2]; if (le) BinaryPrimitives.WriteUInt16LittleEndian(x, (ushort)v); else BinaryPrimitives.WriteUInt16BigEndian(x, (ushort)v); return x; }
        byte[] U32(uint v) { var x = new byte[4]; if (le) BinaryPrimitives.WriteUInt32LittleEndian(x, v); else BinaryPrimitives.WriteUInt32BigEndian(x, v); return x; }
        byte[] Ascii(string s) => Encoding.ASCII.GetBytes(s + "\0");
        byte[] Ratio(uint n, uint d) => [.. U32(n), .. U32(d)];

        byte[] Ifd(uint at, List<(int Tag, int Type, uint Count, byte[] Data)> tags)
        {
            var head = new List<byte>(U16(tags.Count));
            var tail = new List<byte>();
            uint dataAt = at + 2 + 12 * (uint)tags.Count + 4;
            foreach (var t in tags)
            {
                head.AddRange([.. U16(t.Tag), .. U16(t.Type), .. U32(t.Count)]);
                if (t.Data.Length <= 4) head.AddRange([.. t.Data, .. new byte[4 - t.Data.Length]]);
                else { head.AddRange(U32(dataAt + (uint)tail.Count)); tail.AddRange(t.Data); }
            }
            return [.. head, .. U32(0), .. tail];
        }

        var exif = new List<(int, int, uint, byte[])>
        {
            (0x829A, 5, 1, Ratio(1, 250)), (0x829D, 5, 1, Ratio(28, 10)), (0x8827, 3, 1, U16(800)),
        };
        if (taken is not null) exif.Add((0x9003, 2, (uint)taken.Length + 1, Ascii(taken)));
        if (sub is not null) exif.Add((0x9291, 2, (uint)sub.Length + 1, Ascii(sub)));
        exif.Add((0x920A, 5, 1, Ratio(35, 1)));
        exif.Add((0xA001, 3, 1, U16(1)));

        // Header (8) + IFD0 with two inline tags (2 + 24 + 4) puts the EXIF directory at 38.
        byte[] ifd0 = Ifd(8, [(0x0112, 3, 1, U16(1)), (0x8769, 4, 1, U32(38))]);
        return [.. le ? "II"u8 : "MM"u8, .. U16(42), .. U32(8), .. ifd0, .. Ifd(38, exif)];
    }
}
