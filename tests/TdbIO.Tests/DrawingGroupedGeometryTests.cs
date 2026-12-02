using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class DrawingGroupedGeometryTests
{
    private const int ObjectSize = 296;
    private const int GroupSize = 496;
    private const int LinkSize = 32;
    private const int PointRowSize = 144;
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
        Assert.Empty(drawing.ReadGeometryPointRecords());
        Assert.Empty(drawing.ReadGeometryChain(0));
    }

    [Fact]
    public void FollowsPointRecordsFromTheObjectUsingStoredIds()
    {
        byte[] point = PointRecord(34, 1, 0);
        byte[] triangle = PointRecord(42, 3, 34);
        byte[] quadrilateral = PointRecord(900, 4, 42);
        byte[] unknown = PointRecord(500, 9, 900);
        var drawing = Open(Section(ObjectSize, Object(55, geometryHead: 500)), Section(GroupSize), Section(LinkSize),
            Section(PointRowSize, point, triangle, quadrilateral, unknown));
        var source = Assert.Single(drawing.ReadType278Objects());

        Assert.Equal(500u, source.GeometryHeadId);
        Assert.Equal([34u, 42u, 900u, 500u], drawing.ReadGeometryPointRecords().Select(row => row.Id));
        var chain = drawing.ReadGeometryChain(source.GeometryHeadId);
        Assert.Equal([500u, 900u, 42u, 34u], chain.Select(row => row.Id));
        Assert.Equal([900u, 42u, 34u, 0u], chain.Select(row => row.NextId));
        Assert.Equal([9u, 4u, 3u, 1u], chain.Select(row => row.TypeCode));
        Assert.Equal([0, 4, 3, 1], chain.Select(row => row.Points.Length));
        Assert.Equal([default, new DrawingPoint3D(2, 3, -4), new DrawingPoint3D(5, 6, -7), new DrawingPoint3D(8, 9, -10)],
            chain[1].Points.ToArray());
        Assert.Equal(default, Assert.Single(chain[3].Points.ToArray()));
    }

    [Theory]
    [InlineData(88u, "missing")]
    [InlineData(16u, "cycle")]
    public void InvalidChainLinksReportTheirOffset(uint next, string errorText)
    {
        var drawing = Open(Section(ObjectSize), Section(GroupSize), Section(LinkSize),
            Section(PointRowSize, PointRecord(16, 1, 23), PointRecord(23, 1, next)));
        long second = drawing.ReadGeometryPointRecords().Last().Offset;
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadGeometryChain(16));
        Assert.Contains(errorText, error.Message);
        Assert.Equal(second + 141, error.Data["Offset"]);
    }

    [Fact]
    public void RepeatedPointRecordIdReportsTheIdField()
    {
        var drawing = Open(Section(ObjectSize), Section(GroupSize), Section(LinkSize),
            Section(PointRowSize, PointRecord(16, 1, 0), PointRecord(16, 4, 0)));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadGeometryChain(16));
        Assert.Equal(drawing.ReadGeometryPointRecords().Last().Offset + 1, error.Data["Offset"]);
    }

    [Fact]
    public void NonFinitePointCoordinateReportsTheComponentOffset()
    {
        byte[] row = PointRecord(16, 3, 0);
        Double(double.NegativeInfinity).CopyTo(row, 65);
        var drawing = Open(Section(ObjectSize), Section(GroupSize), Section(LinkSize), Section(PointRowSize, row));
        var error = Assert.Throws<InvalidDataException>(() => drawing.ReadGeometryChain(16));
        Assert.Equal(drawing.ReadSections().ElementAt(15).Offset + 8 + 65, error.Data["Offset"]);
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

    private static DrawingDocument Open(byte[] objects, byte[] groups, byte[] links, byte[]? points = null)
    {
        byte[][] sections = Enumerable.Repeat(Section(7), 17).ToArray();
        sections[13] = objects;
        sections[14] = groups;
        sections[15] = points ?? Section(PointRowSize);
        sections[16] = links;
        byte[] payload = Concat(DrawingPayload()[..26], [0, 0, 0, 0x80, 0, 0, 0], Concat(sections));
        return Assert.IsType<DrawingDocument>(TdbFile.Open(new MemoryStream(Gzip(payload))));
    }

    private static byte[] Section(int width, params byte[][] rows) => Concat(Le32(rows.Length), Le32(width), Concat(rows));

    private static byte[] Object(uint id, uint geometryHead = 0)
    {
        byte[] row = new byte[ObjectSize + 1];
        Concat([4], Le32(278), Le32(id), Le32(17), Le32(13)).CopyTo(row, 0);
        Concat(Double(3), Double(9), Double(-4), Double(3), Double(10), Double(-4),
            Double(2), Double(9), Double(-4), Double(1.5), Double(-4.25)).CopyTo(row, 17);
        Le32(geometryHead).CopyTo(row, 145);
        return row;
    }

    private static byte[] PointRecord(uint id, uint code, uint next)
    {
        byte[] row = new byte[PointRowSize + 1];
        Concat([4], Le32(id), Le32(code)).CopyTo(row, 0);
        Concat(Double(2), Double(3), Double(-4), Double(5), Double(6), Double(-7),
            Double(8), Double(9), Double(-10)).CopyTo(row, 33);
        Le32(next).CopyTo(row, 141);
        return row;
    }

    private static byte[] Link(uint type, uint id, uint source, uint target) =>
        Concat([4], Le32(id), Le32(type), Le32(source), new byte[16], Le32(target));

    private static byte[] Double(double value) => Le64(BitConverter.DoubleToUInt64Bits(value));
}
