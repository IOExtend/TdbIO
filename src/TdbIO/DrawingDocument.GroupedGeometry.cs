using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int Type278SectionOrdinal = 13;
    private const int Type278RowSize = 296;
    private const uint FramedObjectType = 278;
    private const int GeometryGroupSectionOrdinal = 14;
    private const int GeometryGroupRowSize = 496;
    private const uint GeometryGroupLinkType = 279;

    /// <summary>Reads the drawing's stored type-278 objects in file order.</summary>
    /// <returns>Object IDs, containing view numbers and stored coordinate systems.</returns>
    /// <exception cref="InvalidDataException">A section through the object section or one of its rows is malformed.</exception>
    public IEnumerable<DrawingType278Object> ReadType278Objects()
    {
        DrawingSection section = ReadSection(Type278SectionOrdinal, Type278RowSize, "type-278 object");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += Type278RowSize + 1)
        {
            long row = start + offset;
            if (Bytes.U32(_payload, row + 1) != FramedObjectType)
                throw FormatError.At("unexpected type in the drawing type-278 object section", row + 1);

            const string coordinate = "drawing type-278 object coordinate";
            yield return new DrawingType278Object(row, Bytes.U32(_payload, row + 5), Bytes.U32(_payload, row + 9),
                Bytes.U32(_payload, row + 13), ReadCoordinateSystem(row + 17, coordinate),
                Bytes.F64(_payload, row + 89), Bytes.F64(_payload, row + 97));
        }
    }

    /// <summary>Reads the drawing's stored geometry group records in file order.</summary>
    /// <returns>The records of section 14, with their stored IDs.</returns>
    /// <exception cref="InvalidDataException">A section through the geometry group section or one of its rows is malformed.</exception>
    public IEnumerable<DrawingGeometryGroup> ReadGeometryGroups()
    {
        DrawingSection section = ReadSection(GeometryGroupSectionOrdinal, GeometryGroupRowSize, "geometry group");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += GeometryGroupRowSize + 1)
        {
            long row = start + offset;
            yield return new DrawingGeometryGroup(row, Bytes.U32(_payload, row + 1), Bytes.U32(_payload, row + 5));
        }
    }

    /// <summary>Reads the stored type-279 associations to geometry groups in file order.</summary>
    /// <returns>Links with their stored object IDs and geometry group IDs.</returns>
    /// <exception cref="InvalidDataException">A section through the object association section or one of its rows is malformed.</exception>
    public IEnumerable<DrawingGeometryGroupLink> ReadGeometryGroupLinks()
    {
        foreach (long row in ReadObjectAssociationRows())
        {
            if (Bytes.U32(_payload, row + 5) == GeometryGroupLinkType)
                yield return new DrawingGeometryGroupLink(row, Bytes.U32(_payload, row + 1),
                    Bytes.U32(_payload, row + 9), Bytes.U32(_payload, row + 29));
        }
    }
}
