using System.Text;
using TdbIO.Internal;

namespace TdbIO;

/// <summary>A stored bolting attribute record in table 108.</summary>
/// <param name="Id">The stored attribute identifier.</param>
/// <param name="PointCount">The stored count of points in the referenced bolt group point list.</param>
/// <param name="Text50">The stored text starting at body offset 50.</param>
/// <param name="Text94">The stored text starting at body offset 94.</param>
/// <param name="Standard">The stored bolt catalog standard.</param>
/// <param name="Diameter">The stored nominal bolt diameter in millimetres.</param>
public readonly record struct BoltAttrRow(int Id, int PointCount, string Text50, string Text94, string Standard, float Diameter)
{
    /// <summary>The table key.</summary>
    public const int TableKey = 108;

    /// <summary>The expected row body size in bytes.</summary>
    public const int ExpectedRowSize = 316;

    /// <summary>The five stored selection bits for the group's special hole settings, beginning at the low bit.</summary>
    public uint SpecialHoleSelection { get; internal init; }

    internal (int First, int Second, int Third, int Fourth, int Fifth) HoleSettingsIds { get; init; }

    /// <summary>The stored difference between the round hole diameter and the nominal bolt diameter, in millimetres.</summary>
    public float HoleTolerance { get; internal init; }

    /// <summary>The round hole diameter from the stored nominal size and tolerance, when both yield a positive finite diameter.</summary>
    public double? RoundHoleDiameter
    {
        get
        {
            double diameter = (double)Diameter + HoleTolerance;
            return Diameter > 0 && double.IsFinite(diameter) && diameter > 0 ? diameter : null;
        }
    }

    /// <summary>The single-precision value stored at body offset 264.</summary>
    public float Field264 { get; internal init; }

    /// <summary>The stored center of the penetration span along the local bolt axis, in millimetres, at body offset 268.</summary>
    public float PenetrationCenter { get; internal init; }

    /// <summary>The signed 32-bit value stored at body offset 276.</summary>
    public int Field276 { get; internal init; }

    /// <summary>The single-precision value stored at body offset 280.</summary>
    /// <seealso cref="BoltAssemblyCatalog.FindScrewAtStoredLength"/>
    public float Field280 { get; internal init; }

    /// <summary>The single-precision value stored at body offset 284.</summary>
    public float Field284 { get; internal init; }

    /// <summary>The stored span of the part penetrations along the axis, at body offset 288.</summary>
    public float PenetrationSpan { get; internal init; }

    /// <summary>Decodes the given body with the default text decoding rules.</summary>
    public static BoltAttrRow Decode(ReadOnlySpan<byte> body) => Decode(body, null);

    /// <summary>Decodes the given body with the specified text encoding, or the default rules when it is null.</summary>
    public static BoltAttrRow Decode(ReadOnlySpan<byte> body, Encoding? textEncoding) => Decode(body, textEncoding, null);

    /// <summary>Decodes the given row using its document's text decoding rules.</summary>
    public static BoltAttrRow Decode(TableRow row)
    {
        try
        {
            return Decode(row.Body.Span, row.TextEncoding, row.Text?.CodePage);
        }
        catch (InvalidDataException error) when (error.Data[FormatError.OffsetKey] is long offset)
        {
            throw FormatError.At(FormatError.WithoutOffset(error.Message), row.Offset + 1 + offset, error.InnerException ?? error);
        }
    }

    private static BoltAttrRow Decode(ReadOnlySpan<byte> body, Encoding? encoding, int? codePage)
    {
        if (body.Length < ExpectedRowSize)
            throw new ArgumentException("The row body is too short for a bolt attribute record.", nameof(body));

        return new(Bytes.I32(body, 0), Bytes.I32(body, 20),
            Bytes.Text(body, 50, 42, encoding, codePage), Bytes.Text(body, 94, 62, encoding, codePage),
            Bytes.Text(body, 156, 96, encoding, codePage), Bytes.F32(body, 252))
        {
            SpecialHoleSelection = Bytes.U32(body, 12) & 31,
            HoleTolerance = Bytes.F32(body, 256),
            Field264 = Bytes.F32(body, 264),
            PenetrationCenter = Bytes.F32(body, 268),
            Field276 = Bytes.I32(body, 276),
            Field280 = Bytes.F32(body, 280),
            Field284 = Bytes.F32(body, 284),
            PenetrationSpan = Bytes.F32(body, 288),
            HoleSettingsIds = (Bytes.I32(body, 296), Bytes.I32(body, 300), Bytes.I32(body, 304),
                Bytes.I32(body, 308), Bytes.I32(body, 312))
        };
    }
}
