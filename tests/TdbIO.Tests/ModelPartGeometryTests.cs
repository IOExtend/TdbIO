using System.Buffers.Binary;
using System.Text.Json;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class ModelPartGeometryTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void ResolvesActiveGeometryAndPreservesThePointOrder(int kind)
    {
        byte[] list = PointList(2);
        BinaryPrimitives.WriteDoubleLittleEndian(list.AsSpan(24), 40);
        BinaryPrimitives.WriteDoubleLittleEndian(list.AsSpan(104), -12);
        BinaryPrimitives.WriteDoubleLittleEndian(list.AsSpan(184), 5);
        BinaryPrimitives.WriteInt32LittleEndian(list.AsSpan(340), 20);
        BinaryPrimitives.WriteDoubleLittleEndian(list.AsSpan(32), double.NaN);
        var document = Open(600, Nodes(Row(Node(kind)), Row(Node(kind), 0x0C)), Lists(Row(list)));
        var model = document.ReadModel();
        var geometry = Assert.IsType<ModelPartGeometry>(Assert.Single(model.Parts).StoredGeometry);
        Assert.Equal(600, geometry.Root.Id);
        Assert.Equal(725, geometry.Root.PointListId);
        Assert.Equal([new(default, 0), new(new(40, -12, 5), 20)], geometry.Points);

        using var json = JsonDocument.Parse(model.ToJson());
        var stored = json.RootElement.GetProperty("parts")[0].GetProperty("storedGeometry");
        Assert.Equal(kind, stored.GetProperty("kindCode").GetInt32());
        Assert.Equal(-12, stored.GetProperty("points")[1].GetProperty("position").GetProperty("y").GetDouble());
        Assert.Equal(20, stored.GetProperty("points")[1].GetProperty("code").GetInt32());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public void DecodesBothEmptyAndFullPointLists(int count)
    {
        var document = Open(0, Lists(Row(PointList(count))));
        var section = document.ReadTables().Single(table => table.Key == 36);
        var block = Assert.Single(section.AsGeometryPointLists());
        Assert.Equal(count, block.Points.Count);
        Assert.Equal(count < 10, block.HasEndMarker);
        Assert.Null(Assert.Single(document.ReadModel().Parts).StoredGeometry);
    }

    [Fact]
    public void PreservesUnknownNodesAndIncompleteLinks()
    {
        var known = Open(600, Nodes(Row(Node(1)))).ReadModel().Parts[0].StoredGeometry;
        Assert.Equal(725, known?.Root.PointListId);
        Assert.Null(known?.Points);

        var unknown = Open(600, Nodes(Row(Node(9))), Lists(Row(PointList(2)))).ReadModel().Parts[0].StoredGeometry;
        Assert.Equal(725, unknown?.Root.Field16);
        Assert.Null(unknown?.Root.PointListId);
        Assert.Null(unknown?.Points);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void ReadsPointListBlocksInIndexOrder(int lastCount)
    {
        byte[] first = PointList(10);
        BinaryPrimitives.WriteDoubleLittleEndian(first.AsSpan(16), 10);
        byte[] last = PointList(lastCount, index: 1);
        BinaryPrimitives.WriteDoubleLittleEndian(last.AsSpan(16), 20);

        var document = Open(600, Nodes(Row(Node(1))), Lists(Row(last), Row(first)));
        var points = Assert.IsAssignableFrom<IReadOnlyList<GeometryListPoint>>(document.ReadModel().Parts[0].StoredGeometry?.Points);
        Assert.Equal(10 + lastCount, points.Count);
        Assert.Equal(10, points[0].Position.X);
        if (lastCount > 0)
            Assert.Equal(20, points[10].Position.X);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void ReportsDuplicateOrMissingBlockIndices(int secondIndex)
    {
        var document = Open(600, Nodes(Row(Node(1))), Lists(Row(PointList(10)), Row(PointList(1, secondIndex))));
        long second = document.ReadTables().Single(table => table.Key == 36).Rows[1].Offset;
        var error = Assert.Throws<InvalidDataException>(() => document.ReadModel());
        Assert.Equal(second + 1 + 4, error.Data["Offset"]);
    }

    [Fact]
    public void RejectsAListWithNoEndMarker()
    {
        var document = Open(600, Nodes(Row(Node(1))), Lists(Row(PointList(10))));
        long root = Assert.Single(document.ReadTables().Single(table => table.Key == 127).Rows).Offset;
        var error = Assert.Throws<InvalidDataException>(() => document.ReadModel());
        Assert.Equal(root + 1 + 16, error.Data["Offset"]);
    }

    [Fact]
    public void RejectsAnEndMarkerBeforeTheFinalBlock()
    {
        var document = Open(600, Nodes(Row(Node(1))), Lists(Row(PointList(2)), Row(PointList(2, index: 1))));
        long first = document.ReadTables().Single(table => table.Key == 36).Rows[0].Offset;
        var error = Assert.Throws<InvalidDataException>(() => document.ReadModel());
        Assert.Equal(first + 1 + 344, error.Data["Offset"]);
    }

    [Fact]
    public void ReportsANonfinitePointAtTheCoordinate()
    {
        byte[] list = PointList(2);
        BinaryPrimitives.WriteDoubleLittleEndian(list.AsSpan(184), double.PositiveInfinity);
        var document = Open(600, Nodes(Row(Node(3))), Lists(Row(list)));
        long row = Assert.Single(document.ReadTables().Single(table => table.Key == 36).Rows).Offset;
        var error = Assert.Throws<InvalidDataException>(() => document.ReadModel());
        Assert.Equal(row + 1 + 184, error.Data["Offset"]);
    }

    [Theory]
    [InlineData(10, false)]
    [InlineData(20, true)]
    [InlineData(30, true)]
    [InlineData(40, false)]
    public void ExposesStoredParametersAndOnlyTheConfirmedRadius(int code, bool hasRadius)
    {
        byte[] list = PointList(2);
        BinaryPrimitives.WriteInt32LittleEndian(list.AsSpan(340), code);
        BinaryPrimitives.WriteSingleLittleEndian(list.AsSpan(260), 12.5f);
        BinaryPrimitives.WriteSingleLittleEndian(list.AsSpan(300), 8.25f);
        BinaryPrimitives.WriteSingleLittleEndian(list.AsSpan(380), -3.5f);
        BinaryPrimitives.WriteSingleLittleEndian(list.AsSpan(420), 1.75f);
        BinaryPrimitives.WriteSingleLittleEndian(list.AsSpan(264), float.PositiveInfinity);

        var model = Open(600, Nodes(Row(Node(1))), Lists(Row(list))).ReadModel();
        var point = model.Parts[0].StoredGeometry!.Value.Points![1];
        Assert.Equal(new GeometryListPointParameters(12.5f, 8.25f, -3.5f, 1.75f), point.Parameters);
        Assert.Equal(hasRadius ? 12.5f : (float?)null, point.CornerRadius);

        using var output = JsonDocument.Parse(model.ToJson());
        var jsonPoint = output.RootElement.GetProperty("parts")[0].GetProperty("storedGeometry").GetProperty("points")[1];
        Assert.Equal(-3.5f, jsonPoint.GetProperty("parameters").GetProperty("field376").GetSingle());
        Assert.Equal(hasRadius, jsonPoint.TryGetProperty("cornerRadius", out var radius));
        if (hasRadius)
            Assert.Equal(12.5f, radius.GetSingle());
    }

    [Fact]
    public void ReportsNonfinitePointParametersAtTheirStoredOffset()
    {
        byte[] list = PointList(2);
        BinaryPrimitives.WriteSingleLittleEndian(list.AsSpan(420), float.NaN);
        var document = Open(600, Nodes(Row(Node(1))), Lists(Row(list)));
        long row = Assert.Single(document.ReadTables().Single(table => table.Key == 36).Rows).Offset;
        var error = Assert.Throws<InvalidDataException>(() => document.ReadModel());
        Assert.Equal(row + 1 + 420, error.Data["Offset"]);
    }

    private static Db1Document Open(int root, params byte[][] sections)
    {
        byte[] part = Concat(Le32(15), new byte[16], Le32(root), new byte[40]);
        byte[] payload = Db1TablesPayload([Db1Section(null, 4, [1]), Db1Section(10, 64, [1], Row(part)), .. sections]);
        using var stream = new MemoryStream(Gzip(payload));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream));
    }

    private static byte[] Node(int kind) => Concat(Le32(600), Le32(0), Le32(kind), Le32(0), Le32(725), Le32(0));

    private static byte[] PointList(int count, int index = 0)
    {
        var body = new byte[456];
        BinaryPrimitives.WriteInt32LittleEndian(body, 725);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(4), index);
        if (count < 10)
            BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(336 + count * 4), int.MaxValue);
        return body;
    }

    private static byte[] Nodes(params (byte Marker, byte[] Body, int A, int B)[] rows) => Db1Section(127, 24, [1], rows);

    private static byte[] Lists(params (byte Marker, byte[] Body, int A, int B)[] rows) => Db1Section(36, 456, [1], rows);

    private static (byte Marker, byte[] Body, int A, int B) Row(byte[] body, byte marker = 4) => (marker, body, 1, 2);
}
