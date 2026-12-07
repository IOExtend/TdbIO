using System.Text;

namespace TdbIO.Internal;

/// <summary>The 49-byte header of model containers (<c>.db1</c>, <c>.db2</c>): <c>Xsteel</c>, a type byte, a space, the
/// version <c>d.dd</c>, a space and the model GUID as 36 lower-case characters.</summary>
internal static class XsteelHeader
{
    public const int Length = 49;
    public const int VersionEnd = 12;
    public const byte Db1Type = 0x85;
    public const byte Db2Type = 0x80;
    public const byte DrawingType = 0x20;
    public const byte DrawingDatabaseType = 0x23;

    public static (byte Type, string Version, Guid ModelGuid) Read(ReadOnlySpan<byte> payload, byte expectedType = 0)
    {
        if (payload.Length < 7 || !payload.StartsWith("Xsteel"u8)) throw FormatError.At("not a model container", 0);
        byte type = payload[6];
        if (type == DrawingType) throw new NotSupportedException("drawing containers do not have a model header");
        if (expectedType != 0 && type != expectedType)
            throw FormatError.At(type is Db1Type or Db2Type
                ? $"Xsteel file type 0x{type:X2} is not a {(expectedType == Db1Type ? "model database" : "records file")}"
                : $"Xsteel file type 0x{type:X2} is not known", 6);
        if (type != Db1Type && type != Db2Type) throw FormatError.At($"Xsteel file type 0x{type:X2} is not known", 6);
        Bytes.Need(0, Length, payload.Length, "Xsteel header");
        string version = ReadVersion(payload, "model container");
        if (payload[12] != (byte)' ') throw FormatError.At("not a model container: no space after the version", 12);
        if (!TryParseLowerGuid(payload.Slice(13, 36), out Guid model))
            throw FormatError.At("not a model container: the model GUID is not 36 lower-case characters", 13);
        return (type, version, model);
    }

    public static string ReadVersion(ReadOnlySpan<byte> payload, string container)
    {
        Bytes.Need(0, VersionEnd, payload.Length, "Xsteel version");
        if (payload[7] != (byte)' ') throw FormatError.At($"not a {container}: no space after the type", 7);
        if (!IsDigit(payload[8]) || payload[9] != (byte)'.' || !IsDigit(payload[10]) || !IsDigit(payload[11]))
            throw FormatError.At($"not a {container}: the version is not d.dd", 8);
        return Encoding.ASCII.GetString(payload.Slice(8, 4));
    }

    /// <summary>Parses a GUID written as 8-4-4-4-12 lower-case hex digits; anything else (upper case, braces, other
    /// lengths) fails.</summary>
    public static bool TryParseLowerGuid(ReadOnlySpan<byte> text, out Guid guid)
    {
        guid = default;
        if (text.Length != 36) return false;
        Span<char> chars = stackalloc char[36];
        for (int i = 0; i < 36; i++)
        {
            byte c = text[i];
            bool dash = i is 8 or 13 or 18 or 23;
            if (dash ? c != (byte)'-' : !(IsDigit(c) || c is >= (byte)'a' and <= (byte)'f')) return false;
            chars[i] = (char)c;
        }
        return Guid.TryParseExact(chars, "D", out guid);
    }

    private static bool IsDigit(byte c) => c is >= (byte)'0' and <= (byte)'9';
}
