using TdbIO.Internal;

namespace TdbIO;

/// <summary>A three-dimensional vector in the model.</summary>
/// <param name="X">The X component.</param>
/// <param name="Y">The Y component.</param>
/// <param name="Z">The Z component.</param>
public readonly record struct ModelVector3D(double X, double Y, double Z)
{
    internal ModelVector3D? Unit()
    {
        double length = double.Hypot(double.Hypot(X, Y), Z);
        return double.IsFinite(length) && length > 0 ? new ModelVector3D(X / length, Y / length, Z / length) : null;
    }

    internal double Dot(ModelVector3D other) => X * other.X + Y * other.Y + Z * other.Z;

    internal ModelVector3D Cross(ModelVector3D other) =>
        new(Y * other.Z - Z * other.Y, Z * other.X - X * other.Z, X * other.Y - Y * other.X);
}

/// <summary>Shifts the center of a symmetric I-section relative to the part reference line.</summary>
/// <param name="HeightFactor">Fraction of the profile height to shift along positive local Y.</param>
/// <param name="WidthFactor">Fraction of the profile width to shift along positive local Z.</param>
public readonly record struct ModelISectionPlacement(double HeightFactor, double WidthFactor);

/// <summary>The two direction vectors of a model coordinate system.</summary>
/// <param name="Id">The attribute identifier referenced by <see cref="CoordsysRow.AttrId"/> or <see cref="PartRow.CoordsysAttrId"/>.</param>
/// <param name="FirstDirection">The first stored direction vector.</param>
/// <param name="SecondDirection">The second stored direction vector.</param>
public readonly record struct CoordsysAxesRow(int Id, ModelVector3D FirstDirection, ModelVector3D SecondDirection)
{
    /// <summary>The expected row body size in bytes.</summary>
    public const int ExpectedRowSize = 52;

    /// <summary>The table key in model database sections.</summary>
    public const int TableKey = 47;

    internal const int IdOffset = 48;

    /// <summary>Decodes the directions of a coordinate system from a row body.</summary>
    public static CoordsysAxesRow Decode(ReadOnlySpan<byte> body)
    {
        if (body.Length < ExpectedRowSize)
            throw new ArgumentException("The row body is too short for coordinate system directions.", nameof(body));

        return new CoordsysAxesRow(Bytes.I32(body, IdOffset),
            new ModelVector3D(ReadComponent(body, 0), ReadComponent(body, 8), ReadComponent(body, 16)),
            new ModelVector3D(ReadComponent(body, 24), ReadComponent(body, 32), ReadComponent(body, 40)));
    }

    /// <summary>Decodes the directions of a coordinate system from the given row.</summary>
    public static CoordsysAxesRow Decode(TableRow row)
    {
        try
        {
            return Decode(row.Body.Span);
        }
        catch (InvalidDataException e) when (e.Data[FormatError.OffsetKey] is long inner)
        {
            throw FormatError.At(FormatError.WithoutOffset(e.Message), row.Offset + 1 + inner, e.InnerException ?? e);
        }
    }

    private static double ReadComponent(ReadOnlySpan<byte> body, int offset)
    {
        double value = Bytes.F64(body, offset);
        if (!double.IsFinite(value)) throw FormatError.At("coordinate system direction must be finite", offset);
        return value;
    }
}
