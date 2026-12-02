using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int ObjectIndexSectionOrdinal = 25;
    private const int ObjectIndexRowSize = 24;

    /// <summary>Reads the drawing's stored object index in file order.</summary>
    /// <returns>Object IDs, type codes, view numbers and related object IDs as stored in the index.</returns>
    /// <exception cref="InvalidDataException">A section through the object index or one of its rows is malformed.</exception>
    public IEnumerable<DrawingObjectIndexEntry> ReadObjectIndex()
    {
        DrawingSection section = ReadSection(ObjectIndexSectionOrdinal, ObjectIndexRowSize, "object index");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += ObjectIndexRowSize + 1)
        {
            long row = start + offset;
            yield return new DrawingObjectIndexEntry(row, Bytes.U32(_payload, row + 1), Bytes.U32(_payload, row + 5),
                Bytes.U32(_payload, row + 9), Bytes.U32(_payload, row + 13));
        }
    }
}
