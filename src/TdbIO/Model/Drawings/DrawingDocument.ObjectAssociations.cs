using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int ObjectAssociationSectionOrdinal = 16;

    /// <summary>Reads stored associations between drawing objects and model object GUIDs in file order.</summary>
    /// <returns>Associations with codes 264, 100010 and 100011.</returns>
    /// <exception cref="InvalidDataException">A section through the object association section or one of its rows is malformed.</exception>
    public IEnumerable<DrawingModelObjectAssociation> ReadModelObjectAssociations() =>
        DrawingAssociationReader.ReadModelObjectAssociations(_payload, ReadObjectAssociationRows());

    /// <summary>Reads the stored links from drawing plug-ins to drawing objects in file order.</summary>
    /// <returns>Associations with code 100006.</returns>
    /// <exception cref="InvalidDataException">A section through the object association section or one of its rows is malformed.</exception>
    public IEnumerable<DrawingPluginObjectLink> ReadPluginObjectLinks() =>
        DrawingAssociationReader.ReadPluginObjectLinks(_payload, ReadObjectAssociationRows());

    private IEnumerable<long> ReadObjectAssociationRows() =>
        ReadDrawingRowOffsets(ObjectAssociationSectionOrdinal, DrawingAssociationReader.AssociationRowSize, "object association");
}
