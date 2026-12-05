using TdbIO.Internal;

namespace TdbIO;

/// <summary>A geometry node stored in table 127.</summary>
/// <param name="Id">The node identifier.</param>
/// <param name="KindCode">The stored node kind code.</param>
/// <param name="Field16">The raw identifier at byte 16. It links to table 36 for codes 1 and 3.</param>
public readonly record struct PartGeometryNodeRow(int Id, int KindCode, int Field16)
{
    /// <summary>The table key.</summary>
    public const int TableKey = 127;

    /// <summary>The expected row body size in bytes.</summary>
    public const int ExpectedRowSize = 24;

    /// <summary>The referenced point list ID for node kinds 1 and 3, when positive.</summary>
    public int? PointListId => KindCode is 1 or 3 && Field16 > 0 ? Field16 : null;

    /// <summary>Decodes a node from a row body.</summary>
    public static PartGeometryNodeRow Decode(ReadOnlySpan<byte> body)
    {
        if (body.Length < ExpectedRowSize)
            throw new ArgumentException("The row body is too short for a part geometry node.", nameof(body));
        return new PartGeometryNodeRow(Bytes.I32(body, 0), Bytes.I32(body, 8), Bytes.I32(body, 16));
    }

    /// <summary>Decodes a node from the given row.</summary>
    public static PartGeometryNodeRow Decode(TableRow row) => Decode(row.Body.Span);
}

/// <summary>One block of a point sequence stored in table 36.</summary>
/// <param name="Id">The point list identifier.</param>
/// <param name="BlockIndex">The zero-based block index within the list.</param>
/// <param name="Points">The positions and codes in stored order, through the end marker or all ten slots.</param>
public readonly record struct GeometryPointListRow(int Id, int BlockIndex, IReadOnlyList<GeometryListPoint> Points)
{
    /// <summary>The table key.</summary>
    public const int TableKey = 36;

    /// <summary>The expected row body size in bytes.</summary>
    public const int ExpectedRowSize = 456;

    internal const int BlockIndexOffset = 4;
    internal const int CodeOffset = 336;
    private const int SlotCount = 10;
    private const int XOffset = 16;
    private const int YOffset = 96;
    private const int ZOffset = 176;
    private const int Parameter1Offset = 256;
    private const int Parameter2Offset = 296;
    private const int Parameter3Offset = 376;
    private const int Parameter4Offset = 416;

    /// <summary>Whether this block has an end marker after its points.</summary>
    public bool HasEndMarker => Points is { Count: < SlotCount };

    /// <summary>Decodes a point list from a row body.</summary>
    public static GeometryPointListRow Decode(ReadOnlySpan<byte> body) => Decode(body, 0);

    /// <summary>Decodes a point list from the given row.</summary>
    public static GeometryPointListRow Decode(TableRow row) => Decode(row.Body.Span, row.Offset + 1);

    private static GeometryPointListRow Decode(ReadOnlySpan<byte> body, long offset)
    {
        if (body.Length < ExpectedRowSize)
            throw new ArgumentException("The row body is too short for a geometry point list.", nameof(body));

        var points = new List<GeometryListPoint>(SlotCount);
        for (int i = 0; i < SlotCount; i++)
        {
            int code = Bytes.I32(body, CodeOffset + i * sizeof(int));
            if (code == int.MaxValue) break;

            int coordinate = i * sizeof(double);
            int parameter = i * sizeof(float);
            var position = new ModelVector3D(ReadCoordinate(body, XOffset + coordinate, offset),
                ReadCoordinate(body, YOffset + coordinate, offset), ReadCoordinate(body, ZOffset + coordinate, offset));
            points.Add(new GeometryListPoint(position, code)
            {
                Parameters = new GeometryListPointParameters(
                    ReadParameter(body, Parameter1Offset + parameter, offset),
                    ReadParameter(body, Parameter2Offset + parameter, offset),
                    ReadParameter(body, Parameter3Offset + parameter, offset),
                    ReadParameter(body, Parameter4Offset + parameter, offset)),
            });
        }
        return new GeometryPointListRow(Bytes.I32(body, 0), Bytes.I32(body, BlockIndexOffset), points.AsReadOnly());
    }

    private static double ReadCoordinate(ReadOnlySpan<byte> body, int index, long offset)
    {
        double value = Bytes.F64(body, index);
        if (!double.IsFinite(value))
            throw FormatError.At("geometry point coordinate must be finite", offset + index);
        return value;
    }

    private static float ReadParameter(ReadOnlySpan<byte> body, int index, long offset)
    {
        float value = Bytes.F32(body, index);
        if (!float.IsFinite(value))
            throw FormatError.At("geometry point parameter must be finite", offset + index);
        return value;
    }
}

/// <summary>A point and its stored code in a geometry list.</summary>
/// <param name="Position">The three coordinates in the point list's own frame.</param>
/// <param name="Code">The raw integer associated with this point.</param>
public readonly record struct GeometryListPoint(ModelVector3D Position, int Code)
{
    /// <summary>The four stored single-precision parameters for this point.</summary>
    public GeometryListPointParameters Parameters { get; internal init; }

    /// <summary>The stored corner radius in millimetres for rounding code 20 and arc code 30, or null for other codes.</summary>
    public float? CornerRadius => Code is 20 or 30 ? Parameters.Field256 : null;
}

/// <summary>Values associated with one point in the four parameter arrays of a table 36 block.</summary>
/// <param name="Field256">The value from the array at byte 256 of the row body.</param>
/// <param name="Field296">The value from the array at byte 296 of the row body.</param>
/// <param name="Field376">The value from the array at byte 376 of the row body.</param>
/// <param name="Field416">The value from the array at byte 416 of the row body.</param>
public readonly record struct GeometryListPointParameters(float Field256, float Field296, float Field376, float Field416);

/// <summary>The geometry root resolved for a part.</summary>
/// <param name="Root">The referenced row of table 127.</param>
/// <param name="Points">The resolved points from all table 36 blocks, or null when the list is unavailable.</param>
public readonly record struct ModelPartGeometry(PartGeometryNodeRow Root, IReadOnlyList<GeometryListPoint>? Points);
