using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingObjectIndexTests
{
    private const int SectionOffset = 26 + 7 + 25 * 8;
    private const int FirstRowOffset = SectionOffset + 8;
    private const int BodySize = 24;

    [Fact]
    public void ReadsTheIndexWithoutRequiringSeparateObjectOrViewRecords()
    {
        var drawing = Open(Concat(Prefix(), Le32(3), Le32(BodySize),
            Row(912, 4197, 19, 0), Row(256, 4196, 19, 4197), Row(305, 4195, 0, 0)));

        Assert.Equal(
            [new DrawingObjectIndexEntry(FirstRowOffset, 912, 4197, 19, 0),
             new DrawingObjectIndexEntry(FirstRowOffset + BodySize + 1, 256, 4196, 19, 4197),
             new DrawingObjectIndexEntry(FirstRowOffset + 2 * (BodySize + 1), 305, 4195, 0, 0)],
            drawing.ReadObjectIndex());
    }

    [Fact]
    public void EmptyObjectIndexYieldsNoRows()
    {
        var drawing = Open(Concat(Prefix(), Le32(0), Le32(BodySize)));
        Assert.Empty(drawing.ReadObjectIndex());
    }

    [Fact]
    public void InvalidObjectIndexWidthReportsTheWidthField()
    {
        var drawing = Open(Concat(Prefix(), Le32(0), Le32(BodySize - 1)));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadObjectIndex().ToArray());
        Assert.Equal(SectionOffset + 4L, error.Data["Offset"]);
    }

    [Fact]
    public void InvalidObjectIndexFlagReportsTheRowOffset()
    {
        byte[] row = Row(256, 4196, 19, 0);
        row[0] = 0;
        var drawing = Open(Concat(Prefix(), Le32(1), Le32(BodySize), row));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadObjectIndex().ToArray());
        Assert.Equal((long)FirstRowOffset, error.Data["Offset"]);
    }

    private static DrawingDocument Open(byte[] payload) =>
        Assert.IsType<DrawingDocument>(TdbFile.Open(new MemoryStream(Gzip(payload))));

    private static byte[] Prefix() => Concat(DrawingPayload()[..26], [0, 0, 0, 0x80, 0, 0, 0],
        Concat(Enumerable.Repeat(Concat(Le32(0), Le32(7)), 25).ToArray()));

    private static byte[] Row(uint typeCode, uint id, uint viewNumber, uint relatedObjectId) =>
        Concat([4], Le32(typeCode), Le32(id), Le32(viewNumber), Le32(relatedObjectId), new byte[8]);
}
