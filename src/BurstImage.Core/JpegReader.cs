using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace BurstImage.Core;

public sealed record JpegFacts
{
    public int? Width { get; init; }
    public int? Height { get; init; }
    /// <summary>True when the file starts with FF D8 and its last two bytes are FF D9.</summary>
    public bool Complete { get; init; }
    public int? Orientation { get; init; }
    public DateTime? CapturedAt { get; init; }
    public string? UtcOffset { get; init; }
    public double? ExposureSeconds { get; init; }
    public double? FNumber { get; init; }
    public int? Iso { get; init; }
    public double? FocalLengthMm { get; init; }
    public int? ColorSpace { get; init; }
}

/// <summary>
/// Reads only the JPEG headers that probe_sequence needs. It never decodes pixels, and it never reads
/// GPS, owner or serial-number tags.
/// </summary>
public static class JpegReader
{
    public static JpegFacts Read(Stream s)
    {
        bool complete = false;
        if (s.Length >= 4)
        {
            s.Position = s.Length - 2;
            complete = s.ReadByte() == 0xFF && s.ReadByte() == 0xD9;
            s.Position = 0;
        }
        if (s.ReadByte() != 0xFF || s.ReadByte() != 0xD8) return new JpegFacts();

        var facts = new JpegFacts { Complete = complete };
        bool haveExif = false;
        Span<byte> two = stackalloc byte[2];
        while (true)
        {
            int b = s.ReadByte();
            if (b != 0xFF) return facts;                       // end of file or damaged segment
            int marker;
            do marker = s.ReadByte(); while (marker == 0xFF);  // fill bytes
            if (marker is -1 or 0xD9 or 0xDA) return facts;    // image data starts: headers are over
            if (marker is 0x01 or (>= 0xD0 and <= 0xD7)) continue;
            if (s.ReadAtLeast(two, 2, throwOnEndOfStream: false) < 2) return facts;
            int length = BinaryPrimitives.ReadUInt16BigEndian(two) - 2;
            if (length < 0) return facts;
            long next = s.Position + length;
            bool isFrameHeader = marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC);
            if (isFrameHeader || (marker == 0xE1 && !haveExif))
            {
                byte[] data = new byte[length];
                if (s.ReadAtLeast(data, length, throwOnEndOfStream: false) < length) return facts;
                if (isFrameHeader && length >= 5)
                    facts = facts with
                    {
                        Height = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(1)),
                        Width = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(3)),
                    };
                else if (marker == 0xE1 && data.AsSpan().StartsWith("Exif\0\0"u8))
                {
                    haveExif = true;
                    facts = ReadExif(new Tiff(data.AsMemory(6)), facts);
                }
            }
            s.Position = next;
        }
    }

    private static JpegFacts ReadExif(Tiff t, JpegFacts facts)
    {
        if (!t.Valid) return facts;
        var ifd0 = t.ReadIfd(t.U32(4));
        facts = facts with { Orientation = t.Int(ifd0, 0x0112) };
        if (t.Int(ifd0, 0x8769) is not { } exifOffset) return facts;
        var x = t.ReadIfd((uint)exifOffset);

        DateTime? captured = null;
        if (DateTime.TryParseExact(t.Ascii(x, 0x9003), "yyyy:MM:dd HH:mm:ss",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var when))
        {
            string sub = t.Ascii(x, 0x9291)?.Trim() ?? "";
            if (sub.Length > 0 && sub.All(char.IsAsciiDigit))  // "05" means .05 s, so keep leading zeros
                when = when.AddTicks(long.Parse(sub.PadRight(7, '0')[..7], CultureInfo.InvariantCulture));
            captured = when;
        }
        return facts with
        {
            CapturedAt = captured,
            UtcOffset = t.Ascii(x, 0x9011)?.Trim() is { Length: > 0 } o ? o : null,
            ExposureSeconds = t.Rational(x, 0x829A),
            FNumber = t.Rational(x, 0x829D),
            Iso = t.Int(x, 0x8827),
            FocalLengthMm = t.Rational(x, 0x920A),
            ColorSpace = t.Int(x, 0xA001),
        };
    }

    /// <summary>Minimal TIFF directory reader. Every read is bounds-checked, because the input is untrusted.</summary>
    private sealed class Tiff
    {
        private readonly ReadOnlyMemory<byte> _d;
        private readonly bool _little;

        public bool Valid { get; }

        public Tiff(ReadOnlyMemory<byte> d)
        {
            _d = d;
            if (d.Length < 8) return;
            _little = d.Span[0] == 'I' && d.Span[1] == 'I';
            Valid = (_little || (d.Span[0] == 'M' && d.Span[1] == 'M')) && U16(2) == 42;
        }

        private bool Has(long at, long n) => at >= 0 && at + n <= _d.Length;

        public ushort U16(long at) => !Has(at, 2) ? (ushort)0 :
            _little ? BinaryPrimitives.ReadUInt16LittleEndian(_d.Span[(int)at..]) : BinaryPrimitives.ReadUInt16BigEndian(_d.Span[(int)at..]);

        public uint U32(long at) => !Has(at, 4) ? 0 :
            _little ? BinaryPrimitives.ReadUInt32LittleEndian(_d.Span[(int)at..]) : BinaryPrimitives.ReadUInt32BigEndian(_d.Span[(int)at..]);

        public Dictionary<int, (int Type, uint Count, long At)> ReadIfd(uint offset)
        {
            var tags = new Dictionary<int, (int, uint, long)>();
            int n = U16(offset);
            for (int i = 0; i < n; i++)
            {
                long e = offset + 2L + 12L * i;
                if (!Has(e, 12)) break;
                int type = U16(e + 2);
                uint count = U32(e + 4);
                int size = type switch { 1 or 2 or 6 or 7 => 1, 3 or 8 => 2, 4 or 9 or 11 => 4, 5 or 10 or 12 => 8, _ => 0 };
                if (size == 0) continue;
                long bytes = (long)size * count;
                long at = bytes <= 4 ? e + 8 : U32(e + 8);
                if (bytes > 0 && Has(at, bytes)) tags[U16(e)] = (type, count, at);
            }
            return tags;
        }

        public int? Int(Dictionary<int, (int Type, uint Count, long At)> ifd, int tag) =>
            !ifd.TryGetValue(tag, out var v) ? null
            : v.Type == 3 ? U16(v.At)
            : v.Type == 4 && U32(v.At) <= int.MaxValue ? (int)U32(v.At) : null;

        public double? Rational(Dictionary<int, (int Type, uint Count, long At)> ifd, int tag) =>
            ifd.TryGetValue(tag, out var v) && v.Type == 5 && U32(v.At + 4) is not 0 and var d ? (double)U32(v.At) / d : null;

        public string? Ascii(Dictionary<int, (int Type, uint Count, long At)> ifd, int tag) =>
            ifd.TryGetValue(tag, out var v) && v.Type == 2
                ? Encoding.ASCII.GetString(_d.Span.Slice((int)v.At, (int)v.Count)).Split('\0')[0] : null;
    }
}
