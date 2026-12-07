namespace TdbIO;

/// <summary>A graphic object in a drawing snapshot.</summary>
/// <param name="Offset">The byte offset of the object tag in the snapshot.</param>
/// <param name="Id">The stored object ID.</param>
/// <param name="TypeCode">The stored object type code.</param>
/// <param name="Lines">The straight line segments in view-relative paper millimetres, in file order.</param>
/// <param name="Record">The full object record, including style and other graphic commands.</param>
public readonly record struct DrawingSnapshotGraphicObject(long Offset, int Id, byte TypeCode,
    IReadOnlyList<DrawingLineSegment> Lines, ReadOnlyMemory<byte> Record)
{
    private readonly IReadOnlyList<DrawingArcSegment>? _arcs;
    private readonly IReadOnlyList<DrawingCircle>? _circles;
    private readonly IReadOnlyList<DrawingPoint2D>? _points;
    private readonly IReadOnlyList<DrawingSnapshotText>? _texts;
    private readonly IReadOnlyList<DrawingSnapshotSymbol>? _symbols;
    private readonly IReadOnlyList<DrawingSnapshotImage>? _images;
    private readonly IReadOnlyList<DrawingSnapshotContourGroup>? _contourGroups;
    private readonly IReadOnlyList<DrawingSnapshotCommand>? _commands;

    internal DrawingSnapshotGraphicObject(long offset, int id, byte typeCode, IReadOnlyList<DrawingLineSegment> lines,
        ReadOnlyMemory<byte> record, IReadOnlyList<DrawingArcSegment>? arcs, IReadOnlyList<DrawingCircle>? circles,
        IReadOnlyList<DrawingPoint2D>? points, IReadOnlyList<DrawingSnapshotText>? texts,
        IReadOnlyList<DrawingSnapshotSymbol>? symbols, IReadOnlyList<DrawingSnapshotImage>? images,
        IReadOnlyList<DrawingSnapshotContourGroup>? contourGroups)
        : this(offset, id, typeCode, lines, record)
    {
        _arcs = arcs;
        _circles = circles;
        _points = points;
        _texts = texts;
        _symbols = symbols;
        _images = images;
        _contourGroups = contourGroups;
    }

    /// <summary>The circular arc segments in view-relative paper millimetres, in file order.</summary>
    public IReadOnlyList<DrawingArcSegment> Arcs => _arcs ?? [];

    /// <summary>The circles in view-relative paper millimetres, in file order.</summary>
    public IReadOnlyList<DrawingCircle> Circles => _circles ?? [];

    /// <summary>The standalone point commands in view-relative paper millimetres, in file order.</summary>
    public IReadOnlyList<DrawingPoint2D> Points => _points ?? [];

    /// <summary>The stored text commands in file order.</summary>
    public IReadOnlyList<DrawingSnapshotText> Texts => _texts ?? [];

    /// <summary>The stored symbol references in file order.</summary>
    public IReadOnlyList<DrawingSnapshotSymbol> Symbols => _symbols ?? [];

    /// <summary>The stored image references in file order.</summary>
    public IReadOnlyList<DrawingSnapshotImage> Images => _images ?? [];

    /// <summary>The stored contour groups and their attached hatch patterns in file order.</summary>
    public IReadOnlyList<DrawingSnapshotContourGroup> ContourGroups => _contourGroups ?? [];

    /// <summary>The untagged run header before the object's commands.</summary>
    public DrawingSnapshotRunHeader InitialRun { get; internal init; }

    /// <summary>The graphic commands in physical file order, including intervening style headers.</summary>
    public IReadOnlyList<DrawingSnapshotCommand> Commands
    {
        get => _commands ?? [];
        internal init => _commands = value;
    }
}
