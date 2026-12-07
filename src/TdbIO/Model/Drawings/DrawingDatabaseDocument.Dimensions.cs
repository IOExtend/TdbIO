using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDatabaseDocument
{
    private const int DimensionSectionOrdinal = 3;
    private const int DimensionSetSectionOrdinal = 4;
    private const int DimensionModelObjectLinkSectionOrdinal = 29;
    private const int DimensionReferenceSectionOrdinal = 31;
    private const int CompactDimensionReferenceSectionOrdinal = 32;
    private const int DimensionSetObjectReferenceSectionOrdinal = 37;

    /// <summary>Reads the stored endpoints, set IDs, directions and label links of the drawing's dimensions.</summary>
    /// <exception cref="InvalidDataException">The dimension section or one of its records is malformed.</exception>
    public IEnumerable<DrawingDimension> ReadDimensions() =>
        ReadDrawingRowOffsets(DimensionSectionOrdinal, DrawingDimensionReader.DimensionRowSize, "dimension")
            .Select(row => DrawingDimensionReader.ReadDimension(Payload.Span, row));

    /// <summary>Reads the stored dimension set identifiers and view numbers in file order.</summary>
    /// <exception cref="InvalidDataException">The dimension set section or one of its records is malformed.</exception>
    public IEnumerable<DrawingDimensionSet> ReadDimensionSets() =>
        ReadDrawingRowOffsets(DimensionSetSectionOrdinal, DrawingDimensionReader.DimensionSetRowSize, "dimension set")
            .Select(row => DrawingDimensionReader.ReadSet(Payload.Span, row));

    /// <summary>Reads the stored links between dimension sets, dimensions and model object GUIDs.</summary>
    /// <exception cref="InvalidDataException">The dimension model object link section is malformed.</exception>
    public IEnumerable<DrawingDimensionModelObjectLink> ReadDimensionModelObjectLinks() =>
        ReadDrawingRowOffsets(DimensionModelObjectLinkSectionOrdinal, DrawingDimensionReader.ModelObjectLinkRowSize,
            "dimension model object link").Select(row => DrawingDimensionReader.ReadModelObjectLink(Payload.Span, row));

    /// <summary>Reads the stored dimension-to-model references and their trailing bytes in table order.</summary>
    /// <exception cref="InvalidDataException">A dimension object reference section is malformed.</exception>
    public IEnumerable<DrawingDimensionObjectReference> ReadDimensionObjectReferences() =>
        ReadDimensionObjectReferences(DimensionReferenceSectionOrdinal, DrawingDimensionReader.ReferenceRowSize)
            .Concat(ReadDimensionObjectReferences(CompactDimensionReferenceSectionOrdinal, DrawingDimensionReader.CompactReferenceRowSize));

    /// <summary>Reads the stored dimension set references to model GUIDs and their trailing bytes.</summary>
    /// <exception cref="InvalidDataException">The dimension set object reference section is malformed.</exception>
    public IEnumerable<DrawingDimensionSetObjectReference> ReadDimensionSetObjectReferences() =>
        ReadDrawingRowOffsets(DimensionSetObjectReferenceSectionOrdinal, DrawingDimensionReader.SetObjectReferenceRowSize,
            "dimension set object reference").Select(row => DrawingDimensionReader.ReadSetObjectReference(Payload, row));

    private IEnumerable<DrawingDimensionObjectReference> ReadDimensionObjectReferences(int ordinal, int rowSize) =>
        ReadDrawingRowOffsets(ordinal, rowSize, "dimension object reference")
            .Select(row => DrawingDimensionReader.ReadObjectReference(Payload, row, ordinal, rowSize));
}
