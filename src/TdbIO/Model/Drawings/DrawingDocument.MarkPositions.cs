using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int MarkPositionSectionOrdinal = 32;
    private const int PlaneLabelReferenceSectionOrdinal = 36;

    /// <summary>Reads the stored links from marks to type-311 drawing objects in file order.</summary>
    /// <returns>Links with the stored mark IDs and mark position IDs.</returns>
    /// <exception cref="InvalidDataException">A section through the object association section or one of its rows is malformed.</exception>
    public IEnumerable<DrawingMarkPositionLink> ReadMarkPositionLinks() =>
        DrawingAssociationReader.ReadMarkPositionLinks(_payload, ReadObjectAssociationRows());

    /// <summary>Reads the stored coordinate pairs of type-311 drawing objects in file order.</summary>
    /// <returns>Position records with both coordinate pairs and the raw field at offset 61.</returns>
    /// <exception cref="InvalidDataException">A section through the mark position section or one of its records is malformed.</exception>
    public IEnumerable<DrawingMarkPosition> ReadMarkPositions() =>
        ReadDrawingRowOffsets(MarkPositionSectionOrdinal, DrawingAssociationReader.MarkPositionRowSize, "mark position")
            .Select(row => DrawingAssociationReader.ReadMarkPosition(_payload, row));

    /// <summary>Reads the drawing's plane label references in file order.</summary>
    /// <returns>Stored object IDs, links to plane names in the drawing text section and both stored pairs.</returns>
    /// <exception cref="InvalidDataException">A section through the plane label reference section
    /// or a coordinate in one of its rows is malformed.</exception>
    public IEnumerable<DrawingPlaneLabelReference> ReadPlaneLabelReferences() =>
        ReadDrawingRowOffsets(PlaneLabelReferenceSectionOrdinal, DrawingAssociationReader.PlaneLabelRowSize,
            "plane label reference").Select(row => DrawingAssociationReader.ReadPlaneLabelReference(_payload, row));
}
