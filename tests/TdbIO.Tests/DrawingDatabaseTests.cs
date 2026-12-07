using System.Buffers.Binary;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingDatabaseTests
{
    private static readonly Guid FirstGuid = new("aabbccdd-1234-4321-9876-010203040506");
    private static readonly Guid SecondGuid = new("deadbeef-abcd-4321-9876-010203040506");

    [Fact]
    public void ReadsBothTrailerPairsAndKeepsTheFileOffsets()
    {
        byte[] payload = BasicPayload();
        using var input = new MemoryStream(Gzip(payload));
        Assert.Equal(TdbFileKind.DrawingDatabase, TdbFile.DetectKind(input));
        input.Position = 0;
        var drawing = Assert.IsType<DrawingDatabaseDocument>(TdbFile.Open(input));
        Assert.Equal("9.52", drawing.Version);
        Assert.Equal(76, drawing.ContentOffset);
        Assert.Equal(payload, drawing.Payload.ToArray());
        var first = drawing.Sections[0];
        Assert.Equal((0, 76, 187, 4, 2), (first.Ordinal, first.Offset, first.End, first.RowSize, first.Count));
        Assert.Equal([1u, 0u], first.Descriptors);
        var row = first.GetRow(0);
        Assert.Equal(96, row.Offset);
        Assert.Equal(4, row.Marker);
        Assert.Equal(Le32(21), row.Body.ToArray());
        Assert.Equal((17u, FirstGuid, 29u, SecondGuid),
            (row.TrailerField0, row.FirstGuid, row.TrailerField20, row.SecondGuid));
        Assert.Equal(141, first.GetRow(1).Offset);
        Assert.Throws<ArgumentOutOfRangeException>(() => first.GetRow(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => first.GetRow(2));
        var empty = drawing.Sections[1];
        Assert.Equal((1, 187, payload.Length, 7, 0), (empty.Ordinal, empty.Offset, empty.End, empty.RowSize, empty.Count));
    }

    [Fact]
    public void ReadsSizesAndViewsFromTheirDrawingDatabaseSections()
    {
        byte[][] sections = Enumerable.Range(0, 12).Select(_ => Section(1, [1])).ToArray();
        sections[6] = Section(4740, [1], Row(Concat(Le32(260), Le32(12), Le32(6), new byte[4728])));
        sections[9] = Section(52, [1], Row(SizeBody(52, 266, 16, 640, 480)));
        sections[11] = Section(6148, [1], Row(SizeBody(6148, 269, 112, 640, 480)));

        var drawing = Open(Payload(sections));
        Assert.Equal(new DrawingSize(640, 480), drawing.ReadSize());
        int offset = drawing.Sections[6].GetRow(0).Offset;
        Assert.Equal(new DrawingView(offset, 12, 6), Assert.Single(drawing.ReadViews()));

        sections[11] = Section(6148, [1], Row(SizeBody(6148, 269, 112, 640, 481)));
        drawing = Open(Payload(sections));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadSize());
        Assert.Equal((long)drawing.Sections[11].GetRow(0).Offset + 121, error.Data["Offset"]);
    }

    [Theory]
    [InlineData(16, 16)]
    [InlineData(76, 76)]
    [InlineData(80, 80)]
    [InlineData(84, 84)]
    [InlineData(88, 88)]
    [InlineData(96, 96)]
    public void RejectsInvalidHeaderAndRowFlagsAtTheSourceOffset(int changed, long expectedOffset)
    {
        byte[] payload = BasicPayload();
        payload[changed] = changed == 80 ? (byte)0 : (byte)0xFF;
        var error = Assert.Throws<InvalidDataException>(() => Open(payload));
        Assert.Equal(expectedOffset, error.Data["Offset"]);
    }

    [Theory]
    [InlineData(75, 0)]
    [InlineData(76, 76)]
    [InlineData(91, 88)]
    [InlineData(140, 96)]
    [InlineData(141, 141)]
    public void RejectsTruncatedHeaderDescriptorsTrailerAndTerminator(int length, long expectedOffset)
    {
        var error = Assert.Throws<InvalidDataException>(() => Open(BasicPayload()[..length]));
        Assert.Equal(expectedOffset, error.Data["Offset"]);
    }

    [Fact]
    public void RejectsVersionsWithoutAConfirmedSectionLayout()
    {
        byte[] payload = BasicPayload();
        payload[8] = (byte)'8';
        Assert.Throws<NotSupportedException>(() => Open(payload));
    }

    [Fact]
    public void JoinsTextChainsAcrossRowsWithGuidTrailers()
    {
        byte[][] sections = Enumerable.Range(0, 20).Select(_ => Section(1, [1])).ToArray();
        byte[] fragment = Ascii(new string('x', 27));
        sections[19] = Section(45, [1], Row(TextBody(8, 0, uint.MaxValue, Ascii("end"))),
            Row(TextBody(7, 8, 9, fragment)));
        var drawing = Open(Payload(sections));

        var text = drawing.ReadTextSection();
        Assert.Equal((long)drawing.Sections[19].Offset, text.Offset);
        Assert.Equal(2, text.RowCount);
        var chain = Assert.Single(text.Chains);
        Assert.Equal([7u, 8u], chain.RowIds);
        Assert.Equal(Concat(fragment, Ascii("end")), chain.Text.ToArray());
    }

    internal static byte[] BasicPayload() =>
        Payload(Section(4, [1, 0], Row(Le32(21)), Row(Le32(22))), Section(7, [1]));

    private static byte[] Payload(params byte[][] sections) =>
        Concat(Ascii("Xsteel# 9.52"), Le32(1), Le32(0xDBCEC0BCu), new byte[56], Concat(sections));

    private static byte[] Section(int width, uint[] descriptors, params byte[][] rows) =>
        Concat(Le32(0xDBCEC066u), Le32(width), Le32(descriptors.Length),
            Concat(descriptors.Select(value => Le32(value)).ToArray()), Concat(rows), [0]);

    private static byte[] Row(byte[] body) =>
        Concat([4], body, Le32(17), FirstGuid.ToByteArray(), Le32(29), SecondGuid.ToByteArray());

    private static byte[] TextBody(uint id, uint next, uint tag, byte[] content) =>
        Concat(Le32(id), Le32(next), Le32(tag), Le32(0), content, new byte[29 - content.Length]);

    private static byte[] SizeBody(int length, uint type, int sizeOffset, double width, double height)
    {
        var body = new byte[length];
        BinaryPrimitives.WriteUInt32LittleEndian(body, type);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(sizeOffset), width);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(sizeOffset + sizeof(double)), height);
        return body;
    }

    private static DrawingDatabaseDocument Open(byte[] payload) =>
        Assert.IsType<DrawingDatabaseDocument>(TdbFile.Open(new MemoryStream(Gzip(payload))));
}
