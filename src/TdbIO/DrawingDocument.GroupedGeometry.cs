using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int Type278SectionOrdinal = 13;
    private const int Type278RowSize = 296;
    private const uint FramedObjectType = 278;
    private const int GeometryGroupSectionOrdinal = 14;
    private const int GeometryGroupRowSize = 496;
    private const int GeometryPointSectionOrdinal = 15;
    private const int GeometryPointRowSize = 144;
    private const int GeometryNextIdOffset = 141;
    private const uint GeometryGroupLinkType = 279;

    /// <summary>Reads the drawing's stored type-278 objects in file order.</summary>
    /// <returns>Object IDs, containing view numbers, stored coordinate systems and geometry head IDs.</returns>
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
                Bytes.F64(_payload, row + 89), Bytes.F64(_payload, row + 97))
            {
                GeometryHeadId = Bytes.U32(_payload, row + 145),
            };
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

    /// <summary>Reads geometry point records in file order. The point layouts for types 1, 3 and 4 are decoded.</summary>
    /// <returns>The records of section 15, including the IDs used to link them into chains.</returns>
    /// <exception cref="InvalidDataException">A section through the geometry point section or one of its rows is malformed.</exception>
    public IEnumerable<DrawingGeometryPointRecord> ReadGeometryPointRecords()
    {
        DrawingSection section = ReadSection(GeometryPointSectionOrdinal, GeometryPointRowSize, "geometry point");
        foreach (long row in ReadGeometryPointRowOffsets(section))
            yield return ReadGeometryPointRecord(row);
    }

    /// <summary>Follows the stored links between the geometry point records of a drawing object.</summary>
    /// <param name="headId">The object's <see cref="DrawingType278Object.GeometryHeadId"/> in this drawing.</param>
    /// <returns>The records in chain order, or an empty list when <paramref name="headId"/> is zero.</returns>
    /// <exception cref="InvalidDataException">A record is malformed, record IDs are zero or repeated,
    /// or the chain has a missing record or a cycle.</exception>
    public IReadOnlyList<DrawingGeometryPointRecord> ReadGeometryChain(uint headId)
    {
        if (headId == 0) return [];

        DrawingSection section = ReadSection(GeometryPointSectionOrdinal, GeometryPointRowSize, "geometry point");
        var offsets = new Dictionary<uint, long>();
        foreach (long row in ReadGeometryPointRowOffsets(section))
        {
            uint id = Bytes.U32(_payload, row + 1);
            if (id == 0 || !offsets.TryAdd(id, row))
                throw FormatError.At("zero or repeated drawing geometry record ID", row + 1);
        }

        var chain = new List<DrawingGeometryPointRecord>();
        var seen = new HashSet<uint>();
        long linkOffset = section.Offset;
        for (uint id = headId; id != 0;)
        {
            if (!offsets.TryGetValue(id, out long row))
                throw FormatError.At("missing drawing geometry chain record", linkOffset);
            if (!seen.Add(id))
                throw FormatError.At("cycle in drawing geometry chain", linkOffset);
            DrawingGeometryPointRecord record = ReadGeometryPointRecord(row);
            chain.Add(record);
            id = record.NextId;
            linkOffset = record.Offset + GeometryNextIdOffset;
        }

        return chain.AsReadOnly();
    }

    private static IEnumerable<long> ReadGeometryPointRowOffsets(DrawingSection section)
    {
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += GeometryPointRowSize + 1)
            yield return start + offset;
    }

    private DrawingGeometryPointRecord ReadGeometryPointRecord(long row)
    {
        const int pointSize = 3 * sizeof(double);
        uint type = Bytes.U32(_payload, row + 5);
        int pointCount = type is 1 or 3 or 4 ? (int)type : 0;
        DrawingPoint3D[] points = pointCount == 0 ? [] : new DrawingPoint3D[pointCount];
        for (int i = 0; i < points.Length; i++)
            points[i] = ReadFinitePoint(row + 9 + i * pointSize, "drawing geometry point coordinate");
        return new DrawingGeometryPointRecord(row, Bytes.U32(_payload, row + 1), type,
            Bytes.U32(_payload, row + GeometryNextIdOffset), points);
    }
}
