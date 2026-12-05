namespace TdbIO;

/// <summary>The collection or run described by a snapshot command.</summary>
public enum DrawingSnapshotCommandKind : byte
{
    /// <summary>An unrecognized tag.</summary>
    Unknown,
    /// <summary>A run header and its style.</summary>
    Style,
    /// <summary>One or more entries in <see cref="DrawingSnapshotGraphicObject.Lines"/>.</summary>
    Lines,
    /// <summary>An entry in <see cref="DrawingSnapshotGraphicObject.Arcs"/>.</summary>
    Arc,
    /// <summary>An entry in <see cref="DrawingSnapshotGraphicObject.Texts"/>.</summary>
    Text,
    /// <summary>An entry in <see cref="DrawingSnapshotGraphicObject.Symbols"/>.</summary>
    Symbol,
    /// <summary>An entry in <see cref="DrawingSnapshotGraphicObject.Circles"/>.</summary>
    Circle,
    /// <summary>An entry in <see cref="DrawingSnapshotGraphicObject.Points"/>.</summary>
    Point,
    /// <summary>An entry in <see cref="DrawingSnapshotGraphicObject.ContourGroups"/>.</summary>
    ContourGroup,
    /// <summary>An entry in <see cref="DrawingSnapshotGraphicObject.Images"/>.</summary>
    Image,
}

/// <summary>The stored byte range and decoded entries of one graphic command in a drawing snapshot.</summary>
/// <param name="Offset">The offset of the command tag in the snapshot.</param>
/// <param name="Length">The encoded length in bytes. A style command spans its own header.</param>
/// <param name="Tag">The stored command tag.</param>
/// <param name="FirstIndex">The zero-based index into the collection given by <see cref="Kind"/>.</param>
/// <param name="ItemCount">The number of entries in that collection. A style command has zero entries.</param>
/// <param name="StoredRunCount">The stored run count for a style or line batch, when present.</param>
public readonly record struct DrawingSnapshotCommand(long Offset, int Length, byte Tag, int FirstIndex, int ItemCount,
    uint? StoredRunCount)
{
    /// <summary>The style stored on this run header or line batch, when present.</summary>
    public DrawingSnapshotRunStyle? Style { get; internal init; }

    /// <summary>The collection addressed by <see cref="FirstIndex"/> and <see cref="ItemCount"/>.</summary>
    public DrawingSnapshotCommandKind Kind => Tag switch
    {
        1 => DrawingSnapshotCommandKind.Style,
        2 or 13 => DrawingSnapshotCommandKind.Lines,
        3 => DrawingSnapshotCommandKind.Arc,
        5 => DrawingSnapshotCommandKind.Text,
        7 => DrawingSnapshotCommandKind.Symbol,
        8 => DrawingSnapshotCommandKind.Circle,
        9 => DrawingSnapshotCommandKind.Point,
        10 or 11 or 12 => DrawingSnapshotCommandKind.ContourGroup,
        14 or 16 => DrawingSnapshotCommandKind.Image,
        _ => DrawingSnapshotCommandKind.Unknown,
    };
}

/// <summary>The initial run header of a snapshot graphic object.</summary>
/// <param name="Offset">The byte offset of the stored run count.</param>
/// <param name="Length">The encoded length of the count and style in bytes.</param>
/// <param name="StoredCommandCount">The stored count before the object's first command.</param>
public readonly record struct DrawingSnapshotRunHeader(long Offset, int Length, uint StoredCommandCount)
{
    /// <summary>The stored style of the initial run.</summary>
    public DrawingSnapshotRunStyle Style { get; internal init; }
}

/// <summary>The stored style of a snapshot run.</summary>
/// <param name="Offset">The byte offset of the style after the run count.</param>
/// <param name="Length">The encoded length of the style, including an attached hatch pattern.</param>
/// <param name="ColorCode">The first stored color code.</param>
/// <param name="LineTypeCode">The stored line type code.</param>
/// <param name="AdditionalColorCode">The extra stored color code, when present.</param>
public readonly record struct DrawingSnapshotRunStyle(long Offset, int Length, uint ColorCode, byte LineTypeCode,
    uint? AdditionalColorCode);
