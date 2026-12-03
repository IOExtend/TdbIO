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

/// <summary>One stored entry of a DSTV contour, including notch annotations.</summary>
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

/// <summary>The operation indicated by the code before a DSTV hole diameter.</summary>
public enum Nc1HoleOperation
{
    /// <summary>No special operation code.</summary>
    Plain,
    /// <summary>Threaded hole (<c>g</c>).</summary>
    Thread,
    /// <summary>Left-hand thread (<c>l</c>).</summary>
    LeftHandThread,
    /// <summary>Mark or trace (<c>m</c>).</summary>
    Mark,
    /// <summary>Countersink (<c>s</c>).</summary>
    Countersink,
    /// <summary>A code outside the defined list.</summary>
    Unknown,
}

/// <summary>The optional dimension and angle group of an extended DSTV hole row.</summary>
/// <param name="ShapeCode">The stored code before the width. The code <c>l</c> denotes a slotted or rectangular opening.</param>
/// <param name="Width">The width slot, in millimetres.</param>
/// <param name="Height">The height slot, in millimetres.</param>
/// <param name="AngleDegrees">The angle slot, in degrees.</param>
public readonly record struct Nc1HoleExtension(char? ShapeCode, decimal Width, decimal Height, decimal AngleDegrees);

/// <summary>One stored row of a DSTV hole block.</summary>
/// <param name="Face">The face referenced by the row.</param>
/// <param name="X">The X coordinate in millimetres, as stored.</param>
/// <param name="Y">The Y coordinate in millimetres, as stored.</param>
/// <param name="Reference">The dimension reference on this row.</param>
/// <param name="Diameter">The stored hole diameter in millimetres.</param>
public readonly record struct Nc1Hole(Nc1Face Face, decimal X, decimal Y, Nc1DimensionReference Reference, decimal Diameter)
{
    /// <summary>The stored operation code before the diameter, or null when absent.</summary>
    public char? OperationCode { get; init; }

    /// <summary>The interpretation of <see cref="OperationCode"/>.</summary>
    public Nc1HoleOperation Operation => OperationCode switch
    {
        null => Nc1HoleOperation.Plain,
        'g' => Nc1HoleOperation.Thread,
        'l' => Nc1HoleOperation.LeftHandThread,
        'm' => Nc1HoleOperation.Mark,
        's' => Nc1HoleOperation.Countersink,
        _ => Nc1HoleOperation.Unknown,
    };

    /// <summary>The stored depth in millimetres, or null if the depth slot is absent.</summary>
    public decimal? Depth { get; init; }

    /// <summary>The stored optional dimensions and angle, or null if the group is absent.</summary>
    public Nc1HoleExtension? Extension { get; init; }
}
