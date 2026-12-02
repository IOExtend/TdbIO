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

    internal DrawingSnapshotGraphicObject(long offset, int id, byte typeCode, IReadOnlyList<DrawingLineSegment> lines,
        ReadOnlyMemory<byte> record, IReadOnlyList<DrawingArcSegment>? arcs, IReadOnlyList<DrawingCircle>? circles,
        IReadOnlyList<DrawingPoint2D>? points)
        : this(offset, id, typeCode, lines, record)
    {
        _arcs = arcs;
        _circles = circles;
        _points = points;
    }

    /// <summary>The circular arc segments in view-relative paper millimetres, in file order.</summary>
    public IReadOnlyList<DrawingArcSegment> Arcs => _arcs ?? [];

    /// <summary>The circles in view-relative paper millimetres, in file order.</summary>
    public IReadOnlyList<DrawingCircle> Circles => _circles ?? [];

    /// <summary>The standalone point commands in view-relative paper millimetres, in file order.</summary>
    public IReadOnlyList<DrawingPoint2D> Points => _points ?? [];
}
