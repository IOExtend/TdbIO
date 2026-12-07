using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int ObjectAssociationSectionOrdinal = 16;
    private const int ObjectAssociationRowSize = 32;
    private const uint MarkPositionType = 311;
    private const uint MarkModelObjectLinkType = 264;
    private const uint PluginObjectLinkType = 100006;

    /// <summary>Reads stored associations between drawing objects and model object GUIDs in file order.</summary>
    /// <returns>Associations with codes 264, 100010 and 100011.</returns>
    /// <exception cref="InvalidDataException">A section through the object association section or one of its rows is malformed.</exception>
    public IEnumerable<DrawingModelObjectAssociation> ReadModelObjectAssociations()
    {
        foreach (long row in ReadObjectAssociationRows())
        {
            uint type = Bytes.U32(_payload, row + 5);
            int drawingObjectOffset;
            switch (type)
            {
                case MarkModelObjectLinkType:
                    drawingObjectOffset = 29;
                    break;
                case 100010 or 100011:
                    drawingObjectOffset = 9;
                    break;
                default:
                    continue;
            }

            yield return new DrawingModelObjectAssociation(row, Bytes.U32(_payload, row + 1), type,
                Bytes.U32(_payload, row + drawingObjectOffset), Bytes.Guid(_payload, row + 13));
        }
    }

    /// <summary>Reads the stored links from drawing plug-ins to drawing objects in file order.</summary>
    /// <returns>Associations with code 100006.</returns>
    /// <exception cref="InvalidDataException">A section through the object association section or one of its rows is malformed.</exception>
    public IEnumerable<DrawingPluginObjectLink> ReadPluginObjectLinks()
    {
        foreach (long row in ReadObjectAssociationRows())
        {
            if (Bytes.U32(_payload, row + 5) == PluginObjectLinkType)
                yield return new DrawingPluginObjectLink(row, Bytes.U32(_payload, row + 1), Bytes.U32(_payload, row + 9),
                    Bytes.U32(_payload, row + 29));
        }
    }

    private IEnumerable<long> ReadObjectAssociationRows()
    {
        DrawingSection section = ReadSection(ObjectAssociationSectionOrdinal, ObjectAssociationRowSize, "object association");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += ObjectAssociationRowSize + 1)
            yield return start + offset;
    }
}
