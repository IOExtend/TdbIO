using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int ModelObjectLabelLinkSectionOrdinal = 28;
    private const int ModelObjectLabelLinkRowSize = 72;

    /// <summary>Reads the stored model object GUIDs and label text links in drawing record order.</summary>
    /// <returns>Each row's drawing object ID and its label references in their stored positions.</returns>
    /// <exception cref="InvalidDataException">A section through the model object label link section or one of its rows is malformed.</exception>
    public IEnumerable<DrawingModelObjectLabelLink> ReadModelObjectLabelLinks()
    {
        DrawingSection section = ReadSection(ModelObjectLabelLinkSectionOrdinal, ModelObjectLabelLinkRowSize,
            "model object label link");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += ModelObjectLabelLinkRowSize + 1)
        {
            long row = start + offset;
            DrawingModelObjectLabelReference third = ReadModelObjectLabelReference(row + 53);
            yield return new DrawingModelObjectLabelLink(row, Bytes.U32(_payload, row + 1),
                Bytes.U32(_payload, row + 5), Bytes.U32(_payload, row + 9),
                ReadModelObjectLabelReference(row + 13), ReadModelObjectLabelReference(row + 33),
                third == default ? null : third);
        }
    }

    private DrawingModelObjectLabelReference ReadModelObjectLabelReference(long offset) =>
        new(Bytes.Guid(_payload, offset), Bytes.U32(_payload, offset + 16));
}
