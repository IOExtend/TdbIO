using TdbIO.Internal;

namespace TdbIO;

/// <summary>A saved seam attribute record from table 46.</summary>
/// <param name="Id">The saved attribute identifier.</param>
/// <param name="Size">The saved weld size in millimetres.</param>
/// <param name="TypeCode">The saved weld type code.</param>
public readonly record struct WeldSeamAttrRow(int Id, float Size, int TypeCode)
{
    /// <summary>The table key.</summary>
    public const int TableKey = 46;

    /// <summary>The expected row body size in bytes.</summary>
    public const int ExpectedRowSize = 104;

    /// <summary>Decodes the saved seam attributes from a row body.</summary>
    public static WeldSeamAttrRow Decode(ReadOnlySpan<byte> body) => Decode(body, 0);

    /// <summary>Decodes the saved seam attributes with file offsets for errors.</summary>
    public static WeldSeamAttrRow Decode(TableRow row) => Decode(row.Body.Span, row.Offset + 1);

    private static WeldSeamAttrRow Decode(ReadOnlySpan<byte> body, long offset)
    {
        if (body.Length < ExpectedRowSize)
            throw new ArgumentException("The row body is too short for a weld seam attribute record.", nameof(body));

        float size = Bytes.F32(body, 8);
        if (!float.IsFinite(size)) throw FormatError.At("weld size must be finite", offset + 8);
        return new(Bytes.I32(body, 0), size, Bytes.I32(body, 12));
    }
}

/// <summary>A saved common weld attribute record from table 98.</summary>
/// <param name="Id">The saved attribute identifier.</param>
/// <param name="ReferenceTextId">The string pool reference for the weld reference text.</param>
/// <param name="StoredDirection">The three direction components as stored.</param>
public readonly record struct WeldCommonAttrRow(int Id, int ReferenceTextId, ModelVector3D StoredDirection)
{
    /// <summary>The table key.</summary>
    public const int TableKey = 98;

    /// <summary>The expected row body size in bytes.</summary>
    public const int ExpectedRowSize = 116;

    /// <summary>Decodes the saved common weld attributes from a row body.</summary>
    public static WeldCommonAttrRow Decode(ReadOnlySpan<byte> body) => Decode(body, 0);

    /// <summary>Decodes the saved common weld attributes with file offsets for errors.</summary>
    public static WeldCommonAttrRow Decode(TableRow row) => Decode(row.Body.Span, row.Offset + 1);

    private static WeldCommonAttrRow Decode(ReadOnlySpan<byte> body, long offset)
    {
        if (body.Length < ExpectedRowSize)
            throw new ArgumentException("The row body is too short for a common weld attribute record.", nameof(body));

        return new(Bytes.I32(body, 0), Bytes.I32(body, 24),
            new ModelVector3D(DirectionComponent(body, 96, offset), DirectionComponent(body, 100, offset),
                DirectionComponent(body, 104, offset)));
    }

    private static float DirectionComponent(ReadOnlySpan<byte> body, int position, long offset)
    {
        float value = Bytes.F32(body, position);
        return float.IsFinite(value) ? value : throw FormatError.At("weld direction must be finite", offset + position);
    }
}
