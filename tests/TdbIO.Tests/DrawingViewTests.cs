using System.Buffers.Binary;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingViewTests
{
    private const int ViewSectionOffset = 26 + 7 + 4 * 8;
    private const int ViewRowOffset = ViewSectionOffset + 8;
    private const int MarkSectionOffset = ViewRowOffset + 4741 + 8;
    private const int MarkRowOffset = MarkSectionOffset + 8;

    [Fact]
    public void ReadsTheViewAndItsStoredMarkTextLinks()
    {
        var drawing = Open(WithViewAndMark());

        DrawingView view = Assert.Single(drawing.ReadViews());
        Assert.Equal(new DrawingView(ViewRowOffset, 784, 202), view);
        DrawingMarkTextLink[] links = drawing.ReadMarkTextLinks().ToArray();
        Assert.Equal(
            [new DrawingMarkTextLink(MarkRowOffset, 409, 877, 202, 501),
             new DrawingMarkTextLink(MarkRowOffset, 413, 877, 202, 502),
             new DrawingMarkTextLink(MarkRowOffset, 417, 877, 202, 502),
             new DrawingMarkTextLink(MarkRowOffset, 429, 877, 202, 501),
             new DrawingMarkTextLink(MarkRowOffset, 433, 877, 202, 0)],
            links);
        var text = drawing.ReadTextSection().Chains.ToDictionary(chain => chain.HeadId);
        Assert.Equal(Ascii("<Mark/>"), text[links[0].TextHeadId].Text.ToArray());
        Assert.Empty(text[links[1].TextHeadId].Text.ToArray());
    }

    [Fact]
    public void EmptyViewAndMarkSectionsYieldNoRecords()
    {
        var drawing = Open(Concat(Prefix(), Le32(0), Le32(4740),
            Le32(0), Le32(7), Le32(0), Le32(584)));
        Assert.Empty(drawing.ReadViews());
        Assert.Empty(drawing.ReadMarkTextLinks());
    }

    [Theory]
    [InlineData(true, ViewRowOffset + 1)]
    [InlineData(false, MarkRowOffset + 1)]
    public void UnexpectedTypeReportsItsOffset(bool view, int offset)
    {
        byte[] payload = WithViewAndMark();
        payload[offset] = 0;
        var drawing = Open(payload);
        var error = Assert.Throws<InvalidDataException>(() =>
        {
            if (view) drawing.ReadViews().ToArray();
            else drawing.ReadMarkTextLinks().ToArray();
        });
        Assert.Equal((long)offset, error.Data["Offset"]);
    }

    [Fact]
    public void UnexpectedMarkWidthReportsTheWidthField()
    {
        byte[] payload = WithViewAndMark();
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(MarkSectionOffset + 4), 583);
        var error = Assert.Throws<InvalidDataException>(() => Open(payload).ReadMarkTextLinks().ToArray());
        Assert.Equal(MarkSectionOffset + 4L, error.Data["Offset"]);
    }

    private static DrawingDocument Open(byte[] payload) =>
        Assert.IsType<DrawingDocument>(TdbFile.Open(new MemoryStream(Gzip(payload))));

    private static byte[] Prefix() => Concat(DrawingPayload()[..26], [0, 0, 0, 0x80, 0, 0, 0],
        Concat(Enumerable.Repeat(Concat(Le32(0), Le32(7)), 4).ToArray()));

    private static byte[] WithViewAndMark()
    {
        byte[] mark = Concat([4], Le32(264), Le32(877), Le32(202), new byte[396],
            Le32(501), Le32(502), Le32(502), new byte[8], Le32(501), Le32(0), new byte[148]);
        return Concat(Prefix(), Le32(1), Le32(4740), [4], Le32(260), Le32(784), Le32(202), new byte[4728],
            Le32(0), Le32(7), Le32(1), Le32(584), mark,
            Concat(Enumerable.Repeat(Concat(Le32(0), Le32(7)), 10).ToArray()),
            Le32(2), Le32(45), TextRow(501, 0, 1, Ascii("<Mark/>"))[..46], TextRow(502, 0, 0, [])[..46]);
    }
}
