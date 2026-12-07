using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int DimensionSectionOrdinal = 1;
    private const int DimensionSetSectionOrdinal = 2;
    private const int DimensionModelObjectLinkSectionOrdinal = 27;
    private const int DimensionReferenceSectionOrdinal = 29;
    private const int CompactDimensionReferenceSectionOrdinal = 30;
    private const int DimensionSetObjectReferenceSectionOrdinal = 35;

    /// <summary>Reads the drawing's stored dimensions in file order.</summary>
    /// <returns>Dimensions with their set IDs, endpoint geometry, direction and mark text links.</returns>
    /// <exception cref="InvalidDataException">A section through the dimension section or a dimension record is malformed.</exception>
    public IEnumerable<DrawingDimension> ReadDimensions() =>
        ReadDrawingRowOffsets(DimensionSectionOrdinal, DrawingDimensionReader.DimensionRowSize, "dimension")
            .Select(row => DrawingDimensionReader.ReadDimension(_payload, row));

    /// <summary>Reads the drawing's stored dimension sets in file order.</summary>
    /// <returns>The set IDs and their stored view numbers.</returns>
    /// <exception cref="InvalidDataException">A section through the dimension set section or one of its records is malformed.</exception>
    public IEnumerable<DrawingDimensionSet> ReadDimensionSets() =>
        ReadDrawingRowOffsets(DimensionSetSectionOrdinal, DrawingDimensionReader.DimensionSetRowSize, "dimension set")
            .Select(row => DrawingDimensionReader.ReadSet(_payload, row));

    /// <summary>Reads stored links from dimensions and their sets to model objects in file order.</summary>
    /// <returns>The stored set IDs, dimension IDs and model object GUIDs.</returns>
    /// <exception cref="InvalidDataException">A section through the model object link section or one of its rows is malformed.</exception>
    public IEnumerable<DrawingDimensionModelObjectLink> ReadDimensionModelObjectLinks() =>
        ReadDrawingRowOffsets(DimensionModelObjectLinkSectionOrdinal, DrawingDimensionReader.ModelObjectLinkRowSize,
            "dimension model object link").Select(row => DrawingDimensionReader.ReadModelObjectLink(_payload, row));

    /// <summary>Reads the dimension-to-model references stored in drawing sections 29 and 30 in file order.</summary>
    /// <returns>The stored dimension IDs, codes, model GUIDs and original trailing bytes.</returns>
    /// <exception cref="InvalidDataException">A section through the reference sections or one of their rows is malformed.</exception>
    public IEnumerable<DrawingDimensionObjectReference> ReadDimensionObjectReferences() =>
        ReadDimensionObjectReferences(DimensionReferenceSectionOrdinal, DrawingDimensionReader.ReferenceRowSize)
            .Concat(ReadDimensionObjectReferences(CompactDimensionReferenceSectionOrdinal, DrawingDimensionReader.CompactReferenceRowSize));

    /// <summary>Reads the dimension set references stored in drawing section 35 in file order.</summary>
    /// <returns>The stored reference IDs, dimension set IDs, model GUIDs and original trailing bytes.</returns>
    /// <exception cref="InvalidDataException">A section through the dimension set reference section or one of its rows is malformed.</exception>
    public IEnumerable<DrawingDimensionSetObjectReference> ReadDimensionSetObjectReferences() =>
        ReadDrawingRowOffsets(DimensionSetObjectReferenceSectionOrdinal, DrawingDimensionReader.SetObjectReferenceRowSize,
            "dimension set object reference").Select(row => DrawingDimensionReader.ReadSetObjectReference(_payload, row));

    private IEnumerable<DrawingDimensionObjectReference> ReadDimensionObjectReferences(int ordinal, int rowSize) =>
        ReadDrawingRowOffsets(ordinal, rowSize, "dimension object reference")
            .Select(row => DrawingDimensionReader.ReadObjectReference(_payload, row, ordinal, rowSize));
}
