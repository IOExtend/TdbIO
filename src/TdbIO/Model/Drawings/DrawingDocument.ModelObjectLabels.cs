using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int ModelObjectLabelLinkSectionOrdinal = 28;

    /// <summary>Reads the stored model object GUIDs and label text links in drawing record order.</summary>
    /// <returns>Each row's drawing object ID and its label references in their stored positions.</returns>
    /// <exception cref="InvalidDataException">A section through the model object label link section or one of its rows is malformed.</exception>
    public IEnumerable<DrawingModelObjectLabelLink> ReadModelObjectLabelLinks() =>
        ReadDrawingRowOffsets(ModelObjectLabelLinkSectionOrdinal, DrawingAssociationReader.ModelObjectLabelRowSize,
            "model object label link").Select(row => DrawingAssociationReader.ReadModelObjectLabelLink(_payload, row));
}
