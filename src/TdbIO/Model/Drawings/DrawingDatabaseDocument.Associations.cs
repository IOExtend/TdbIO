using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDatabaseDocument
{
    private const int ObjectAssociationSectionOrdinal = 18;
    private const int ModelObjectLabelSectionOrdinal = 30;
    private const int MarkPositionSectionOrdinal = 34;
    private const int PlaneLabelSectionOrdinal = 38;

    /// <summary>Reads the stored associations between drawing objects and model object GUIDs in file order.</summary>
    /// <returns>Associations with codes 264, 100010 and 100011.</returns>
    /// <exception cref="InvalidDataException">The object association section is malformed.</exception>
    public IEnumerable<DrawingModelObjectAssociation> ReadModelObjectAssociations() =>
        DrawingAssociationReader.ReadModelObjectAssociations(Payload, ReadObjectAssociationRows());

    /// <summary>Reads the stored associations with code 311 from drawing objects to mark positions.</summary>
    /// <exception cref="InvalidDataException">The object association section is malformed.</exception>
    public IEnumerable<DrawingMarkPositionLink> ReadMarkPositionLinks() =>
        DrawingAssociationReader.ReadMarkPositionLinks(Payload, ReadObjectAssociationRows());

    /// <summary>Reads the saved label text links and model object GUIDs in file order.</summary>
    /// <exception cref="InvalidDataException">The model object label section is malformed.</exception>
    public IEnumerable<DrawingModelObjectLabelLink> ReadModelObjectLabelLinks() =>
        ReadDrawingRowOffsets(ModelObjectLabelSectionOrdinal, DrawingAssociationReader.ModelObjectLabelRowSize,
            "model object label link").Select(row => DrawingAssociationReader.ReadModelObjectLabelLink(Payload.Span, row));

    /// <summary>Reads both stored coordinate pairs of the mark positions.</summary>
    /// <exception cref="InvalidDataException">The mark position section or a coordinate is malformed.</exception>
    public IEnumerable<DrawingMarkPosition> ReadMarkPositions() =>
        ReadDrawingRowOffsets(MarkPositionSectionOrdinal, DrawingAssociationReader.MarkPositionRowSize, "mark position")
            .Select(row => DrawingAssociationReader.ReadMarkPosition(Payload.Span, row));

    /// <summary>Reads the plane label references, text head IDs and stored coordinate pairs.</summary>
    /// <exception cref="InvalidDataException">The plane label section or a coordinate is malformed.</exception>
    public IEnumerable<DrawingPlaneLabelReference> ReadPlaneLabelReferences() =>
        ReadDrawingRowOffsets(PlaneLabelSectionOrdinal, DrawingAssociationReader.PlaneLabelRowSize, "plane label reference")
            .Select(row => DrawingAssociationReader.ReadPlaneLabelReference(Payload.Span, row));

    private IEnumerable<long> ReadObjectAssociationRows() =>
        ReadDrawingRowOffsets(ObjectAssociationSectionOrdinal, DrawingAssociationReader.AssociationRowSize, "object association");
}
