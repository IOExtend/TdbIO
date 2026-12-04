using TdbIO.Internal;

namespace TdbIO;

public sealed partial class DrawingDocument
{
    private const int ViewObjectLinkSectionOrdinal = 43;
    private const int ViewObjectLinkRowSize = 144;
    private const int ViewObjectDetailSectionOrdinal = 44;
    private const int ViewObjectDetailRowSize = 152;

    /// <summary>Reads links from views to model objects and assemblies in drawing section 43.</summary>
    /// <returns>The stored links in file order, including the original row bodies.</returns>
    /// <exception cref="InvalidDataException">A section through the link section or one of its rows is malformed.</exception>
    public IEnumerable<DrawingViewObjectLink> ReadViewObjectLinks()
    {
        DrawingSection section = ReadSection(ViewObjectLinkSectionOrdinal, ViewObjectLinkRowSize, "view object link");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += ViewObjectLinkRowSize + 1)
        {
            long row = start + offset;
            yield return new DrawingViewObjectLink(row, Bytes.U32(_payload, row + 1), Bytes.U32(_payload, row + 5),
                Bytes.Guid(_payload, row + 9), Bytes.Guid(_payload, row + 57),
                section.Rows.Slice(offset + 1, ViewObjectLinkRowSize));
        }
    }

    /// <summary>Reads details associated with view object links in drawing section 44.</summary>
    /// <returns>The stored detail records in file order, including the original row bodies.</returns>
    /// <exception cref="InvalidDataException">A section through the detail section or one of its rows is malformed.</exception>
    public IEnumerable<DrawingViewObjectDetail> ReadViewObjectDetails()
    {
        DrawingSection section = ReadSection(ViewObjectDetailSectionOrdinal, ViewObjectDetailRowSize, "view object detail");
        long start = section.Offset + SectionHeaderLength;
        for (int offset = 0; offset < section.Rows.Length; offset += ViewObjectDetailRowSize + 1)
        {
            long row = start + offset;
            yield return new DrawingViewObjectDetail(row, Bytes.U32(_payload, row + 1), Bytes.U32(_payload, row + 5),
                Bytes.Guid(_payload, row + 9), Bytes.U32(_payload, row + 25), Bytes.U32(_payload, row + 29),
                Bytes.U32(_payload, row + 41), section.Rows.Slice(offset + 1, ViewObjectDetailRowSize));
        }
    }
}
