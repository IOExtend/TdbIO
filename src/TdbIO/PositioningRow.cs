using TdbIO.Internal;

namespace TdbIO;

/// <summary>A positioning record shared by model objects in table 119.</summary>
/// <param name="Id">The stored positioning identifier.</param>
/// <param name="Field4">The single-precision value at body offset 4.</param>
/// <param name="Field8">The single-precision value at body offset 8.</param>
/// <param name="Field12">The single-precision value at body offset 12.</param>
/// <param name="Field16">The single-precision value at body offset 16.</param>
/// <param name="Field20">The single-precision value at body offset 20.</param>
/// <param name="Field24">The single-precision value at body offset 24.</param>
/// <param name="PlaneCode">The stored plane code at body offset 28.</param>
/// <param name="PlaneOffset">The single-precision value at body offset 32, used for plane placement of supported parts.</param>
/// <param name="Field36">The signed integer at body offset 36.</param>
/// <param name="Field40">The single-precision value at body offset 40.</param>
/// <param name="DepthCode">The stored depth code at body offset 44.</param>
/// <param name="DepthOffset">The single-precision value at body offset 48, used for depth placement of supported parts.</param>
public readonly record struct PositioningRow(int Id, float Field4, float Field8, float Field12, float Field16,
    float Field20, float Field24, int PlaneCode, float PlaneOffset, int Field36, float Field40, int DepthCode, float DepthOffset)
{
    /// <summary>The table key.</summary>
    public const int TableKey = 119;

    /// <summary>The expected row body size in bytes.</summary>
    public const int ExpectedRowSize = 52;

    internal bool IsDefault => HasZeroNonDepthFields(planeCode: 0) && DepthCode == 0 && IsEncodedZero(DepthOffset);

    internal bool HasZeroNonDepthFields(int planeCode) =>
        PlaneCode == planeCode && Field36 == 0 &&
        IsEncodedZero(Field4) && IsEncodedZero(Field8) && IsEncodedZero(Field12) && IsEncodedZero(Field16) &&
        IsEncodedZero(Field20) && IsEncodedZero(Field24) && IsEncodedZero(PlaneOffset) && IsEncodedZero(Field40);

    // These placement signatures require zero bytes, so a stored negative zero does not match.
    private static bool IsEncodedZero(float value) => BitConverter.SingleToInt32Bits(value) == 0;

    internal bool SupportsBoltPlanarOffsets => this is
        { Field8: 0, Field12: 0, Field16: 0, Field20: 0, Field24: 0, PlaneCode: 0, Field36: 0, Field40: 0, DepthCode: 0 } &&
        float.IsFinite(Field4) && float.IsFinite(PlaneOffset);

    /// <summary>Reads the stored fields of a positioning row body.</summary>
    public static PositioningRow Decode(ReadOnlySpan<byte> body)
    {
        if (body.Length < ExpectedRowSize)
            throw new ArgumentException("The row body is too short for a positioning record.", nameof(body));

        return new(Bytes.I32(body, 0), Bytes.F32(body, 4), Bytes.F32(body, 8), Bytes.F32(body, 12),
            Bytes.F32(body, 16), Bytes.F32(body, 20), Bytes.F32(body, 24), Bytes.I32(body, 28),
            Bytes.F32(body, 32), Bytes.I32(body, 36), Bytes.F32(body, 40), Bytes.I32(body, 44), Bytes.F32(body, 48));
    }

    /// <summary>Reads the stored fields of the given row.</summary>
    public static PositioningRow Decode(TableRow row) => Decode(row.Body.Span);
}
