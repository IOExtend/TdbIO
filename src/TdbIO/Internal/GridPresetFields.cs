using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;

namespace TdbIO.Internal;

internal sealed class GridPresetFields(string encodingName, Dictionary<string, string> values)
{
    internal string EncodingName { get; } = encodingName;
    internal IReadOnlyDictionary<string, string> Settings { get; } = new ReadOnlyDictionary<string, string>(values);

    internal static bool HasLayoutHeader(ReadOnlySpan<byte> data)
    {
        var head = ContentStart(data);
        if (!head.StartsWith("encoding "u8)) return false;
        var layout = AfterLine(head);
        var coordinates = AfterLine(layout);
        return layout.StartsWith("Type "u8) && (coordinates.StartsWith("xcoord "u8) || coordinates.StartsWith("xcoord\t"u8));
    }

    internal static ReadOnlySpan<byte> ContentStart(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith("\uFEFF"u8)) data = data[3..];
        return data.TrimStart(" \t\r\n"u8);
    }

    internal static GridPresetFields Read(byte[] data, Encoding? encoding, string prefix)
    {
        ReadOnlySpan<byte> head = data.AsSpan().TrimStart(" \t\r\n"u8);
        if (encoding is null && head.StartsWith("encoding "u8))
        {
            int end = head.IndexOfAny((byte)'\r', (byte)'\n');
            if (end < 0 || !int.TryParse(Encoding.ASCII.GetString(head[9..end].Trim(" \t"u8)),
                NumberStyles.None, CultureInfo.InvariantCulture, out int codePage) || codePage is <= 0 or > ushort.MaxValue)
                throw FormatError.At("invalid grid preset encoding", 0);

            encoding = codePage switch
            {
                65001 => new UTF8Encoding(false, true),
                20127 => TextDecoding.StrictAscii,
                _ => CodePagesEncodingProvider.Instance.GetEncoding(codePage,
                    EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback),
            };
            if (encoding is null || !encoding.IsSingleByte && codePage != 65001)
                throw new NotSupportedException($"Grid preset code page {codePage} is not supported.");
        }

        string text = TextDecoding.Decode(data, encoding, out string encodingName);
        var settings = new Dictionary<string, string>(StringComparer.Ordinal);
        using var reader = new StringReader(text);
        for (int lineNumber = 1; reader.ReadLine() is { } line; lineNumber++)
        {
            line = line.Trim();
            if (line.Length == 0) continue;
            int split = line.AsSpan().IndexOfAny(' ', '\t');
            if (split <= 0 || split == line.Length - 1)
                throw new InvalidDataException($"Invalid grid preset field on line {lineNumber}.");
            string key = line[..split];
            if (key.StartsWith(prefix, StringComparison.Ordinal)) key = key[prefix.Length..];
            if (key.Length == 0 || !settings.TryAdd(key, line[(split + 1)..].TrimStart()))
                throw new InvalidDataException($"Empty or repeated grid preset field on line {lineNumber}.");
        }
        return new(encodingName, settings);
    }

    private static ReadOnlySpan<byte> AfterLine(ReadOnlySpan<byte> bytes)
    {
        int end = bytes.IndexOfAny((byte)'\r', (byte)'\n');
        return end < 0 ? [] : bytes[(end + 1)..].TrimStart(" \t\r\n"u8);
    }

    internal string? ReadText(string key)
    {
        if (!Settings.TryGetValue(key, out string? value)) return null;
        if (value.Length < 2 || value[0] != '"' || value[^1] != '"')
            throw new InvalidDataException($"Grid preset field '{key}' must be quoted.");
        return value[1..^1];
    }

    internal string RequireText(string key) =>
        ReadText(key) ?? throw new InvalidDataException($"Missing grid preset field '{key}'.");

    internal double? ReadNumber(string key) =>
        Settings.TryGetValue(key, out string? value) ? ParseNumber(key, value) : null;

    internal (double First, double Second)? ReadPair(string key)
    {
        if (ReadText(key) is not { } value) return null;
        if (value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) is not [var first, var second])
            throw new InvalidDataException($"Grid preset field '{key}' must contain two numbers.");
        return (ParseNumber(key, first), ParseNumber(key, second));
    }

    internal ModelVector3D? ReadOrigin()
    {
        double? x = ReadNumber("x0"), y = ReadNumber("y0"), z = ReadNumber("z0");
        return x is double px && y is double py && z is double pz ? new(px, py, pz) : null;
    }

    private static double ParseNumber(string key, string value)
    {
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double result) || !double.IsFinite(result))
            throw new InvalidDataException($"Grid preset field '{key}' must be finite.");
        return result;
    }

    internal bool? ReadSwitch(string key) => Settings.GetValueOrDefault(key) switch
    {
        null => null,
        "0" => false,
        "1" => true,
        _ => throw new InvalidDataException($"Grid preset field '{key}' must be 0 or 1."),
    };
}
