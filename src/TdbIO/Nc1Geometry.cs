namespace TdbIO;

/// <summary>A DSTV reference face.</summary>
public enum Nc1Face
{
    /// <summary>A face code outside the four standard faces.</summary>
    Unknown,
    /// <summary>Front face (<c>v</c>).</summary>
    Front,
    /// <summary>Top face (<c>o</c>).</summary>
    Top,
    /// <summary>Bottom face (<c>u</c>).</summary>
    Bottom,
    /// <summary>Rear face (<c>h</c>).</summary>
    Rear,
}

/// <summary>The dimension reference indicated by the suffix in the X slot.</summary>
public enum Nc1DimensionReference
{
    /// <summary>The suffix is absent. DSTV carries forward the preceding reference.</summary>
    Previous,
    /// <summary>Top edge (<c>o</c>).</summary>
    TopEdge,
    /// <summary>Axis (<c>s</c>).</summary>
    Axis,
    /// <summary>Bottom edge (<c>u</c>).</summary>
    BottomEdge,
    /// <summary>A suffix outside the standard references.</summary>
    Unknown,
}

/// <summary>The notch annotation indicated by the suffix in the contour Y slot.</summary>
public enum Nc1NotchKind
{
    /// <summary>There is no notch annotation on the row.</summary>
    None,
    /// <summary>Tangential notch (<c>t</c>).</summary>
    Tangential,
    /// <summary>Round notch (<c>w</c>).</summary>
    Round,
    /// <summary>A Y suffix outside the standard notch annotations.</summary>
    Unknown,
}

/// <summary>A stored weld preparation pair on a contour entry.</summary>
/// <param name="AngleDegrees">Signed preparation angle in degrees.</param>
/// <param name="Distance">Preparation distance in millimetres.</param>
public readonly record struct Nc1EdgePreparation(decimal AngleDegrees, decimal Distance);

/// <summary>One stored entry of a DSTV exterior contour, including notch annotations.</summary>
/// <param name="Face">The face of the contour block.</param>
/// <param name="X">The X coordinate in millimetres, as stored.</param>
/// <param name="Y">The Y coordinate in millimetres, as stored.</param>
/// <param name="Reference">The dimension reference on this entry.</param>
/// <param name="SignedRadius">The stored signed radius in millimetres.</param>
/// <param name="Notch">The notch annotation. An annotated row describes the notch at a corner.</param>
/// <param name="FirstPreparation">The first stored edge preparation pair.</param>
/// <param name="SecondPreparation">The second stored edge preparation pair.</param>
public readonly record struct Nc1ContourEntry(Nc1Face Face, decimal X, decimal Y, Nc1DimensionReference Reference,
    decimal SignedRadius, Nc1NotchKind Notch, Nc1EdgePreparation FirstPreparation, Nc1EdgePreparation SecondPreparation);

/// <summary>One stored row of the basic three-number DSTV hole layout.</summary>
/// <param name="Face">The face referenced by the row.</param>
/// <param name="X">The X coordinate in millimetres, as stored.</param>
/// <param name="Y">The Y coordinate in millimetres, as stored.</param>
/// <param name="Reference">The dimension reference on this row.</param>
/// <param name="Diameter">The stored hole diameter in millimetres.</param>
public readonly record struct Nc1Hole(Nc1Face Face, decimal X, decimal Y, Nc1DimensionReference Reference, decimal Diameter);
