using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int DimensionSectionOrdinal = 1;
    private const int DimensionRowSize = 1496;
    private const uint DimensionType = 256;
    private const int DimensionSetSectionOrdinal = 2;
    private const int DimensionSetRowSize = 144;
    private const uint DimensionSetType = 257;
    private const int DimensionModelObjectLinkSectionOrdinal = 27;
    private const int DimensionModelObjectLinkRowSize = 28;

    /// <summary>Reads the drawing's stored dimensions in file order.</summary>
    /// <returns>Dimensions with their set IDs, endpoint geometry, direction and mark text links.</returns>
    /// <exception cref="InvalidDataException">A section through the dimension section or a dimension record is malformed.</exception>
    public IEnumerable<DrawingDimension> ReadDimensions()
    {
        DrawingSection section = ReadSection(DimensionSectionOrdinal, DimensionRowSize, "dimension");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += DimensionRowSize + 1)
        {
            long row = start + offset;
            if (Bytes.U32(_payload, row + 1) != DimensionType)
                throw FormatError.At("unexpected drawing dimension type", row + 1);

            yield return new DrawingDimension(row, Bytes.U32(_payload, row + 5), Bytes.U32(_payload, row + 9),
                Bytes.U32(_payload, row + 13), ReadDimensionPoint(row + 25), ReadDimensionPoint(row + 49),
                ReadDimensionPoint(row + 169), Bytes.U32(_payload, row + 1081), Bytes.U32(_payload, row + 1085))
            {
                StoredSetReferencePoint = ReadDimensionPoint(row + 121),
                PaperLineOffset = ReadFiniteCoordinate(row + 193, "drawing dimension line offset"),
            };
        }
    }

    /// <summary>Reads the drawing's stored dimension sets in file order.</summary>
    /// <returns>The set IDs and their stored view numbers.</returns>
    /// <exception cref="InvalidDataException">A section through the dimension set section or one of its records is malformed.</exception>
    public IEnumerable<DrawingDimensionSet> ReadDimensionSets()
    {
        DrawingSection section = ReadSection(DimensionSetSectionOrdinal, DimensionSetRowSize, "dimension set");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += DimensionSetRowSize + 1)
        {
            long row = start + offset;
            if (Bytes.U32(_payload, row + 1) != DimensionSetType)
                throw FormatError.At("unexpected drawing dimension set type", row + 1);

            yield return new DrawingDimensionSet(row, Bytes.U32(_payload, row + 5), Bytes.U32(_payload, row + 9));
        }
    }

    /// <summary>Reads stored links from dimensions and their sets to model objects in file order.</summary>
    /// <returns>The stored set IDs, dimension IDs and model object GUIDs.</returns>
    /// <exception cref="InvalidDataException">A section through the model object link section or one of its rows is malformed.</exception>
    public IEnumerable<DrawingDimensionModelObjectLink> ReadDimensionModelObjectLinks()
    {
        DrawingSection section = ReadSection(DimensionModelObjectLinkSectionOrdinal, DimensionModelObjectLinkRowSize,
            "dimension model object link");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += DimensionModelObjectLinkRowSize + 1)
        {
            long row = start + offset;
            yield return new DrawingDimensionModelObjectLink(row, Bytes.U32(_payload, row + 1),
                Bytes.U32(_payload, row + 5), Bytes.U32(_payload, row + 9), Bytes.Guid(_payload, row + 13));
        }
    }

    private DrawingPoint3D ReadDimensionPoint(long offset)
    {
        const string field = "drawing dimension coordinate";
        return new DrawingPoint3D(ReadFiniteCoordinate(offset, field),
            ReadFiniteCoordinate(offset + sizeof(double), field), ReadFiniteCoordinate(offset + 2 * sizeof(double), field));
    }
}
