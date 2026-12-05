using System.Text;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingTextSectionTests
{
    private const int SectionOffset = 26 + 7 + 17 * 8;
    private const int FirstRowOffset = SectionOffset + 8;

    [Fact]
    public void JoinsDrawingTextAndPreservesTheEmbeddedXmlBytes()
    {
        byte[] xml = Encoding.UTF8.GetBytes("<doc>" + new string('x', 21) + "é</doc>");
        var drawing = Open(DrawingText(
            TextRow(421, 0, uint.MaxValue, xml[27..]),
            TextRow(793, 0, 5, Ascii("Save: literal")),
            TextRow(422, 421, 9, xml[..27], field13: 7)));

        TextSection texts = drawing.ReadTextSection();
        Assert.Equal(SectionOffset, texts.Offset);
        Assert.Equal(3, texts.RowCount);
        Assert.Empty(texts.OrphanRowIds);
        Assert.Equal([793u, 422u], texts.Chains.Select(chain => chain.HeadId));
        Assert.Equal(Ascii("Save: literal"), texts.Chains[0].Text.ToArray());
        Assert.False(texts.Chains[0].IsSaveStamp);
        Assert.Null(texts.Chains[0].SavedAt);
        Assert.Equal([422u, 421u], texts.Chains[1].RowIds);
        Assert.Equal(9u, texts.Chains[1].HeadTag);
        Assert.Equal(7u, texts.Chains[1].HeadField13);
        Assert.Equal(xml, texts.Chains[1].Text.ToArray());
    }

    [Fact]
    public void EmptyDrawingTextSectionReturnsNoChains()
    {
        TextSection section = Open(DrawingText()).ReadTextSection();
        Assert.Equal(0, section.RowCount);
        Assert.Empty(section.Chains);
        Assert.Empty(section.OrphanRowIds);
    }

    [Fact]
    public void MissingDrawingTextSectionReportsTheEnd()
    {
        var drawing = Open(DrawingText()[..SectionOffset]);
        CheckOffset(SectionOffset, () => drawing.ReadTextSection());
    }

    [Fact]
    public void InvalidDrawingTextRowWidthReportsTheWidthField()
    {
        byte[] payload = DrawingText();
        payload[SectionOffset + 4] = 44;
        CheckOffset(SectionOffset + 4, () => Open(payload).ReadTextSection());
    }

    [Fact]
    public void MissingDrawingTextLinkReportsTheLinkField()
    {
        var drawing = Open(DrawingText(TextRow(422, 421, 9, new byte[27])));
        CheckOffset(FirstRowOffset + 5, () => drawing.ReadTextSection());
    }

    [Fact]
    public void DrawingTextCycleReportsTheRepeatedRow()
    {
        var drawing = Open(DrawingText(TextRow(422, 422, 9, new byte[27])));
        CheckOffset(FirstRowOffset, () => drawing.ReadTextSection());
    }

    private static DrawingDocument Open(byte[] payload) =>
        Assert.IsType<DrawingDocument>(TdbFile.Open(new MemoryStream(Gzip(payload))));

    private static void CheckOffset(long offset, Action read)
    {
        var error = Assert.Throws<InvalidDataException>(read);
        Assert.Equal(offset, error.Data["Offset"]);
    }

    private static byte[] DrawingText(params byte[][] rows) => Concat(
        DrawingPayload()[..26], [0, 0, 0, 0x80, 0, 0, 0],
        Concat(Enumerable.Repeat(Concat(Le32(0), Le32(7)), 17).ToArray()),
        Le32(rows.Length), Le32(45),
        Concat(rows.Select(row => row[..46]).ToArray()));
}
