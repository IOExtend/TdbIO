namespace TdbIO;

/// <summary>A 3D coordinate point in model space.</summary>
/// <param name="Id">The point identifier.</param>
/// <param name="X">The X coordinate in millimeters.</param>
/// <param name="Y">The Y coordinate in millimeters.</param>
/// <param name="Z">The Z coordinate in millimeters.</param>
public readonly record struct ModelPoint(int Id, double X, double Y, double Z)
{
    internal long Offset { get; init; }

    /// <inheritdoc/>
    public override string ToString() => $"({X:F2}, {Y:F2}, {Z:F2})";
}

/// <summary>A coordinate system origin and scale.</summary>
/// <param name="Id">The coordinate system identifier.</param>
/// <param name="X">Origin X coordinate.</param>
/// <param name="Y">Origin Y coordinate.</param>
/// <param name="Z">Origin Z coordinate.</param>
/// <param name="Length">Length or scale factor.</param>
public readonly record struct ModelCoordsys(int Id, double X, double Y, double Z, double Length)
{
    internal long Offset { get; init; }

    /// <inheritdoc/>
    public override string ToString() => $"Origin=({X:F2}, {Y:F2}, {Z:F2}), Length={Length:F2}";
}
