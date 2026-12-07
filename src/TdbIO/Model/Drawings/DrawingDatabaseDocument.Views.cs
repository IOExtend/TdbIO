using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDatabaseDocument
{
    private const int ModelObjectReferenceSectionOrdinal = 5;
    private const int ViewSectionOrdinal = 6;
    private const int MarkSectionOrdinal = 8;
    private const int ViewShorteningSectionOrdinal = 10;
    private const int SectionMarkSectionOrdinal = 12;
    private const int GridSectionOrdinal = 13;
    private const int GridLineSectionOrdinal = 25;
    private const int ObjectIndexSectionOrdinal = 27;
    private const int ViewPlacementLinkSectionOrdinal = 47;

    /// <summary>Reads the stored view identifiers and numbers in file order.</summary>
    /// <exception cref="InvalidDataException">The view section or one of its records is malformed.</exception>
    public IEnumerable<DrawingView> ReadViews() =>
        ReadDrawingRowOffsets(ViewSectionOrdinal, DrawingRecordReader.ViewRowSize, "view")
            .Select(row => DrawingRecordReader.ReadView(Payload.Span, row));

    /// <summary>Reads the coordinate systems, planar bounds, scale and positions stored with each view.</summary>
    /// <exception cref="InvalidDataException">The view section, a view record, or a geometry field is malformed.</exception>
    public IEnumerable<DrawingViewGeometry> ReadViewGeometry() =>
        ReadViews().Select(view => DrawingRecordReader.ReadViewGeometry(Payload.Span, view));

    /// <summary>Reads the saved view numbers and model object GUIDs of type 259 records.</summary>
    /// <exception cref="InvalidDataException">The reference section or one of its records is malformed.</exception>
    public IEnumerable<DrawingModelObjectReference> ReadModelObjectReferences() =>
        ReadDrawingRowOffsets(ModelObjectReferenceSectionOrdinal, DrawingRecordReader.ModelObjectReferenceRowSize,
            "model object reference").Select(row => DrawingRecordReader.ReadModelObjectReference(Payload.Span, row));

    /// <summary>Reads the saved object type codes, identifiers and view numbers in index order.</summary>
    /// <exception cref="InvalidDataException">The object index section is malformed.</exception>
    public IEnumerable<DrawingObjectIndexEntry> ReadObjectIndex() =>
        ReadDrawingRowOffsets(ObjectIndexSectionOrdinal, DrawingRecordReader.ObjectIndexRowSize, "object index")
            .Select(row => DrawingRecordReader.ReadObjectIndexEntry(Payload.Span, row));

    /// <summary>Reads nonzero view label text links in view and field order.</summary>
    /// <exception cref="InvalidDataException">The view section or one of its records is malformed.</exception>
    public IEnumerable<DrawingViewLabelLink> ReadViewLabelLinks() =>
        DrawingRecordReader.ReadViewLabelLinks(Payload, ReadViews());

    /// <summary>Reads the text links of type 264 mark records in row and field order.</summary>
    /// <exception cref="InvalidDataException">The mark section or one of its records is malformed.</exception>
    public IEnumerable<DrawingMarkTextLink> ReadMarkTextLinks() =>
        DrawingRecordReader.ReadMarkTextLinks(Payload,
            ReadDrawingRowOffsets(MarkSectionOrdinal, DrawingRecordReader.MarkRowSize, "mark"));

    /// <summary>Reads the stored intervals that shorten each view along its X axis.</summary>
    /// <exception cref="InvalidDataException">The shortening section or one of its records is malformed.</exception>
    public IEnumerable<DrawingViewShorteningInterval> ReadViewShorteningIntervals() =>
        ReadDrawingRowOffsets(ViewShorteningSectionOrdinal, DrawingRecordReader.ViewShorteningRowSize, "view shortening")
            .Select(row => DrawingRecordReader.ReadViewShorteningInterval(Payload.Span, row));

    /// <summary>Reads the source view, related view and direction of stored placement links.</summary>
    /// <exception cref="InvalidDataException">The placement section is malformed.</exception>
    public IEnumerable<DrawingViewPlacementLink> ReadViewPlacementLinks() =>
        ReadDrawingRowOffsets(ViewPlacementLinkSectionOrdinal, DrawingRecordReader.ViewPlacementLinkRowSize,
            "view placement link").Select(row => DrawingRecordReader.ReadViewPlacementLink(Payload, row));

    /// <summary>Reads the stored drawing grids and their model object GUIDs.</summary>
    /// <exception cref="InvalidDataException">The grid section or one of its records is malformed.</exception>
    public IEnumerable<DrawingGrid> ReadGrids() =>
        ReadDrawingRowOffsets(GridSectionOrdinal, DrawingRecordReader.GridRowSize, "grid")
            .Select(row => DrawingRecordReader.ReadGrid(Payload.Span, row));

    /// <summary>Reads the stored grid line owners, label links, style fields and coordinates.</summary>
    /// <exception cref="InvalidDataException">The grid line section or one of its records is malformed.</exception>
    public IEnumerable<DrawingGridLine> ReadGridLines() =>
        ReadDrawingRowOffsets(GridLineSectionOrdinal, DrawingRecordReader.GridLineRowSize, "grid line")
            .Select(row => DrawingRecordReader.ReadGridLine(Payload.Span, row));

    /// <summary>Reads section marks with their source and target views, saved points and label links.</summary>
    /// <exception cref="InvalidDataException">The section mark section or one of its records is malformed.</exception>
    public IEnumerable<DrawingSectionMark> ReadSectionMarks() =>
        ReadDrawingRowOffsets(SectionMarkSectionOrdinal, DrawingRecordReader.SectionMarkRowSize, "section mark")
            .Select(row => DrawingRecordReader.ReadSectionMark(Payload.Span, row));

    private IEnumerable<long> ReadDrawingRowOffsets(int ordinal, int rowSize, string name)
    {
        var section = ReadSection(ordinal, rowSize, name);
        for (int i = 0; i < section.Count; i++)
            yield return section.RowsOffset + i * section.RowStride;
    }
}
