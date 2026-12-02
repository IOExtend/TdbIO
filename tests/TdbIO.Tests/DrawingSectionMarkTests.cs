using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingSectionMarkTests
{
    private const int MarkSize = 964;
    private const int FirstRowOffset = 26 + 7 + 11 * 8;

    [Fact]
    public void ReadsStoredPointsAndTextLinksInFileOrder()
    {
        byte[] xml = Ascii("<Mark/>");
        byte[][] texts = [TextRow(12, 0, 2, xml)[..46], TextRow(64, 0, 2, xml)[..46],
            TextRow(88, 0, 2, xml)[..46], TextRow(102, 0, 2, xml)[..46]];
        var drawing = Open(Section(MarkSize, Mark(24, 12, 64, 88, 102), Mark(23, 12, 0, 88, 0)), texts);

        DrawingPoint3D first = new(-14, 27.25, 3);
        DrawingPoint3D second = new(19, 22, -4);
        Assert.Equal(
            [new DrawingSectionMark(FirstRowOffset, 24, 9, 7, first, second, 12, 64, 88, 102),
             new DrawingSectionMark(FirstRowOffset + MarkSize + 1, 23, 9, 7, first, second, 12, 0, 88, 0)],
            drawing.ReadSectionMarks());
        Assert.Equal([12u, 64u, 88u, 102u], drawing.ReadTextSection().Chains.Select(chain => chain.HeadId));
    }

    [Fact]
    public void EmptySectionReturnsNoMarks()
    {
        Assert.Empty(Open(Section(MarkSize)).ReadSectionMarks());
    }

    [Fact]
    public void WrongRowWidthReportsTheWidthField()
    {
        var drawing = Open(Section(MarkSize - 1));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadSectionMarks().ToArray());
        Assert.Equal(FirstRowOffset - 4L, error.Data["Offset"]);
    }

    [Fact]
    public void WrongObjectTypeReportsTheTypeField()
    {
        byte[] row = Mark(24, 0, 0, 0, 0);
        Le32(272).CopyTo(row, 1);
        var drawing = Open(Section(MarkSize, row));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadSectionMarks().ToArray());
        Assert.Equal(FirstRowOffset + 1L, error.Data["Offset"]);
    }

    [Fact]
    public void NonFiniteCoordinateReportsTheComponentOffset()
    {
        byte[] row = Mark(24, 0, 0, 0, 0);
        Double(double.PositiveInfinity).CopyTo(row, 57);
        var drawing = Open(Section(MarkSize, row));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadSectionMarks().ToArray());
        Assert.Equal(FirstRowOffset + 57L, error.Data["Offset"]);
    }

    private static DrawingDocument Open(byte[] marks, params byte[][] text)
    {
        byte[][] sections = Enumerable.Repeat(Section(7), 18).ToArray();
        sections[10] = marks;
        sections[17] = Section(45, text);
        byte[] payload = Concat(DrawingPayload()[..26], [0, 0, 0, 0x80, 0, 0, 0], Concat(sections));
        return Assert.IsType<DrawingDocument>(TdbFile.Open(new MemoryStream(Gzip(payload))));
    }

    private static byte[] Mark(uint id, uint first, uint second, uint third, uint fourth)
    {
        byte[] row = new byte[MarkSize + 1];
        Concat([4], Le32(273), Le32(id), Le32(9), Le32(7)).CopyTo(row, 0);
        Concat(Double(-14), Double(27.25), Double(3), Double(19), Double(22), Double(-4)).CopyTo(row, 17);
        Concat(Le32(first), Le32(second)).CopyTo(row, 401);
        Concat(Le32(third), Le32(fourth)).CopyTo(row, 609);
        return row;
    }

    private static byte[] Section(int width, params byte[][] rows) => Concat(Le32(rows.Length), Le32(width), Concat(rows));

    private static byte[] Double(double value) => Le64(BitConverter.DoubleToUInt64Bits(value));
}
