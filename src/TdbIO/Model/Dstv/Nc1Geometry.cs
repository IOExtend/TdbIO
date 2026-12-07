namespace TdbIO;

/// <summary>The nominal dimensions of a DSTV sheet or plate, in millimetres.</summary>
/// <param name="Length">The first length in field 9.</param>
/// <param name="Width">The width in field 10.</param>
/// <param name="Thickness">The thickness in field 13.</param>
public readonly record struct Nc1PlateDimensions(decimal Length, decimal Width, decimal Thickness);

/// <summary>A DSTV reference face.</summary>
public enum Nc1Face
{
    /// <summary>No standard face, as in geometry on an additional plane or a row with an unrecognized face code.</summary>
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

/// <summary>A stored point in the part's coordinate system, in millimetres.</summary>
/// <param name="X">The stored X coordinate.</param>
/// <param name="Y">The stored Y coordinate.</param>
/// <param name="Z">The stored Z coordinate.</param>
public readonly record struct Nc1PlanePoint(decimal X, decimal Y, decimal Z);

/// <summary>The three stored points of a numbered DSTV plane definition.</summary>
/// <param name="Number">The number from 0 through 9 in the block code.</param>
/// <param name="Origin">The origin of the plane.</param>
/// <param name="XAxisPoint">The stored point on the plane's positive X axis.</param>
/// <param name="YAxisPoint">The stored point on the plane's positive Y axis.</param>
public sealed record Nc1PlaneDefinition(int Number, Nc1PlanePoint Origin, Nc1PlanePoint XAxisPoint, Nc1PlanePoint YAxisPoint);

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

/// <summary>One stored vertex of a DSTV user-defined profile.</summary>
/// <param name="Y">The stored Y coordinate in millimetres.</param>
/// <param name="Z">The stored Z coordinate in millimetres.</param>
/// <param name="SignedRadius">The stored signed radius in millimetres.</param>
public readonly record struct Nc1ProfileVertex(decimal Y, decimal Z, decimal SignedRadius);

/// <summary>One closed cross-section contour in a DSTV <c>PR</c> block.</summary>
/// <param name="IsInterior">True for rows marked <c>-</c>, false for rows marked <c>+</c>.</param>
/// <param name="Vertices">The stored vertices in file order, including the closing row.</param>
public sealed record Nc1ProfileContour(bool IsInterior, IReadOnlyList<Nc1ProfileVertex> Vertices);

/// <summary>A section cut specified by a DSTV <c>SC</c> row.</summary>
/// <param name="Point">The stored point on the section.</param>
/// <param name="NormalX">The stored X component of the outward normal.</param>
/// <param name="NormalY">The stored Y component of the outward normal.</param>
/// <param name="NormalZ">The stored Z component of the outward normal.</param>
public readonly record struct Nc1CutPlane(Nc1PlanePoint Point, decimal NormalX, decimal NormalY, decimal NormalZ);

/// <summary>A length tolerance range stored in a DSTV <c>TO</c> row.</summary>
/// <param name="Minimum">The stored minimum tolerance in millimetres.</param>
/// <param name="Maximum">The stored maximum tolerance in millimetres.</param>
public readonly record struct Nc1LengthTolerance(decimal Minimum, decimal Maximum);

/// <summary>A camber point stored in a DSTV <c>UE</c> row.</summary>
/// <param name="Face">The standard face to which the camber applies.</param>
/// <param name="X">The stored camber X dimension in millimetres.</param>
/// <param name="Y">The stored camber Y dimension in millimetres.</param>
public readonly record struct Nc1CamberPoint(Nc1Face Face, decimal X, decimal Y);

/// <summary>A bend in a DSTV <c>KA</c> block, with its axis in the flat part's XY plane.</summary>
/// <param name="StartX">The first axis point's X coordinate, in millimetres.</param>
/// <param name="StartY">The first axis point's Y coordinate, in millimetres.</param>
/// <param name="EndX">The second axis point's X coordinate, in millimetres.</param>
/// <param name="EndY">The second axis point's Y coordinate, in millimetres.</param>
/// <param name="AngleDegrees">The stored signed angle in degrees. A positive angle bends towards positive Z.</param>
/// <param name="Radius">The stored bend radius in millimetres, or null when omitted.</param>
public readonly record struct Nc1Bend(decimal StartX, decimal StartY, decimal EndX, decimal EndY,
    decimal AngleDegrees, decimal? Radius);

/// <summary>One stored information entry in a DSTV <c>IN</c> block.</summary>
/// <param name="Description">The text before the first colon, without surrounding spaces.</param>
/// <param name="Content">The text after the first colon, without surrounding spaces.</param>
public readonly record struct Nc1InformationEntry(string Description, string Content);

/// <summary>One stored DSTV text mark.</summary>
/// <param name="Face">The standard face, or <see cref="Nc1Face.Unknown"/> for an additional plane.</param>
/// <param name="X">The stored X coordinate in millimetres.</param>
/// <param name="Y">The stored Y coordinate in millimetres.</param>
/// <param name="Reference">The dimension reference on the row.</param>
/// <param name="AngleDegrees">The stored angle in degrees.</param>
/// <param name="Height">The stored text height in millimetres.</param>
/// <param name="ModeCode"><c>r</c> follows the piece when turned, <c>z</c> requires all parameters, and null keeps the text position.</param>
/// <param name="Text">The text after the structural separator and mode slot, including any remaining spaces.</param>
public readonly record struct Nc1TextMark(Nc1Face Face, decimal X, decimal Y, Nc1DimensionReference Reference,
    decimal AngleDegrees, int Height, char? ModeCode, string Text);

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
