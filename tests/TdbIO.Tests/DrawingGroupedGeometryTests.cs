using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingGroupedGeometryTests
{
    private const int ObjectSize = 296;
    private const int GroupSize = 496;
    private const int LinkSize = 32;
    private const int FirstObjectOffset = 26 + 7 + 14 * 8;

    [Fact]
    public void ReadsObjectsWithTheirGeometryGroupAssociations()
    {
        byte[] first = Object(55);
        byte[] second = Object(49);
        byte[] group = Concat([4], Le32(200), Le32(7), new byte[GroupSize - 8]);
        var drawing = Open(Section(ObjectSize, first, second), Section(GroupSize, group),
            Section(LinkSize, Link(311, 301, 49, 600), Link(279, 302, 55, 200)));

        var frame = new DrawingViewCoordinateSystem(new(3, 9, -4), new(3, 10, -4), new(2, 9, -4));
        Assert.Equal(
            [new DrawingType278Object(FirstObjectOffset, 55, 17, 13, frame, 1.5, -4.25),
             new DrawingType278Object(FirstObjectOffset + ObjectSize + 1, 49, 17, 13, frame, 1.5, -4.25)],
            drawing.ReadType278Objects());
        long groupOffset = FirstObjectOffset + 2 * (ObjectSize + 1) + 8;
        long firstLinkOffset = groupOffset + GroupSize + 1 + 2 * 8;
        Assert.Equal(new DrawingGeometryGroup(groupOffset, 200, 7), Assert.Single(drawing.ReadGeometryGroups()));
        Assert.Equal(new DrawingGeometryGroupLink(firstLinkOffset + LinkSize + 1, 302, 55, 200),
            Assert.Single(drawing.ReadGeometryGroupLinks()));
    }

    [Fact]
    public void EmptySectionsReturnNoRecords()
    {
        var drawing = Open(Section(ObjectSize), Section(GroupSize), Section(LinkSize));
        Assert.Empty(drawing.ReadType278Objects());
        Assert.Empty(drawing.ReadGeometryGroups());
        Assert.Empty(drawing.ReadGeometryGroupLinks());
    }

    [Fact]
    public void UnexpectedObjectTypeReportsTheTypeField()
    {
        byte[] row = Object(55);
        Le32(279).CopyTo(row, 1);
        var drawing = Open(Section(ObjectSize, row), Section(GroupSize), Section(LinkSize));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadType278Objects().ToArray());
        Assert.Equal(FirstObjectOffset + 1L, error.Data["Offset"]);
    }

    [Fact]
    public void NonFiniteCoordinateReportsTheComponentOffset()
    {
        byte[] row = Object(55);
        Double(double.NaN).CopyTo(row, 81);
        var drawing = Open(Section(ObjectSize, row), Section(GroupSize), Section(LinkSize));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadType278Objects().ToArray());
        Assert.Equal(FirstObjectOffset + 81L, error.Data["Offset"]);
    }

    [Fact]
    public void UnexpectedGroupWidthReportsTheWidthField()
    {
        var drawing = Open(Section(ObjectSize), Section(GroupSize - 1), Section(LinkSize));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadGeometryGroups().ToArray());
        Assert.Equal(FirstObjectOffset + 4L, error.Data["Offset"]);
    }

    private static DrawingDocument Open(byte[] objects, byte[] groups, byte[] links)
    {
        byte[][] sections = Enumerable.Repeat(Section(7), 17).ToArray();
        sections[13] = objects;
        sections[14] = groups;
        sections[16] = links;
        byte[] payload = Concat(DrawingPayload()[..26], [0, 0, 0, 0x80, 0, 0, 0], Concat(sections));
        return Assert.IsType<DrawingDocument>(TdbFile.Open(new MemoryStream(Gzip(payload))));
    }

    private static byte[] Section(int width, params byte[][] rows) => Concat(Le32(rows.Length), Le32(width), Concat(rows));

    private static byte[] Object(uint id)
    {
        byte[] row = new byte[ObjectSize + 1];
        Concat([4], Le32(278), Le32(id), Le32(17), Le32(13)).CopyTo(row, 0);
        Concat(Double(3), Double(9), Double(-4), Double(3), Double(10), Double(-4),
            Double(2), Double(9), Double(-4), Double(1.5), Double(-4.25)).CopyTo(row, 17);
        return row;
    }

    private static byte[] Link(uint type, uint id, uint source, uint target) =>
        Concat([4], Le32(id), Le32(type), Le32(source), new byte[16], Le32(target));

    private static byte[] Double(double value) => Le64(BitConverter.DoubleToUInt64Bits(value));
}
