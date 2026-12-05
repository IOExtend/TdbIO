using System.Text.Json;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class ModelPartFrameTests
{
    [Fact]
    public void ResolvesFrameFromTable47AndKeepsTheLegacyLookup()
    {
        var document = Open(Part(250), Axes(Row(Directions(250)), Row(Directions(250, double.NaN), 0x0C)));
        var model = document.ReadModel();
        var part = Assert.Single(model.Parts);
        Assert.Equal(new ModelPartFrame(new(3, 4, -5), new(250, new(0, 1, 0), new(0, 0, -1))), part.LocalFrame);
        Assert.Equal(10, part.CoordinateSystem?.X);

        using var output = JsonDocument.Parse(model.ToJson());
        var jsonPart = output.RootElement.GetProperty("parts")[0];
        var frame = jsonPart.GetProperty("localFrame");
        Assert.Equal(250, frame.GetProperty("axesId").GetInt32());
        Assert.Equal(-5, frame.GetProperty("origin").GetProperty("z").GetDouble());
        Assert.Equal(1, frame.GetProperty("firstDirection").GetProperty("y").GetDouble());
        Assert.Equal(-1, frame.GetProperty("secondDirection").GetProperty("z").GetDouble());
        Assert.Equal(10, jsonPart.GetProperty("coordinateSystem").GetProperty("x").GetDouble());
    }

    [Fact]
    public void MissingDirectionLeavesTheFrameAbsent()
    {
        var model = Open(Part(250), Axes(Row(Directions(251, double.NaN)))).ReadModel();
        Assert.Null(Assert.Single(model.Parts).LocalFrame);
        using var output = JsonDocument.Parse(model.ToJson());
        Assert.False(output.RootElement.GetProperty("parts")[0].TryGetProperty("localFrame", out _));
    }

    [Fact]
    public void DuplicateActiveDirectionReportsThePartReferenceOffset()
    {
        var document = Open(Part(250), Axes(Row(Directions(250))), Axes(Row(Directions(250))));
        long rowOffset = Assert.Single(document.ReadTables().Single(section => section.Key == 10).Rows).Offset;
        var error = Assert.Throws<InvalidDataException>(() => document.ReadModel());
        Assert.Equal(rowOffset + 1 + 24, error.Data["Offset"]);
    }

    [Theory]
    [InlineData(10, 40, double.PositiveInfinity, 0)]
    [InlineData(47, 0, 4, double.NaN)]
    public void NonfiniteFrameComponentReportsItsFileOffset(int table, int field, double originY, double directionX)
    {
        var document = Open(Part(250, originY), Axes(Row(Directions(250, directionX))));
        long rowOffset = Assert.Single(document.ReadTables().Single(section => section.Key == table).Rows).Offset;
        var error = Assert.Throws<InvalidDataException>(() => document.ReadModel());
        Assert.Equal(rowOffset + 1 + field, error.Data["Offset"]);
    }

    private static Db1Document Open(byte[] part, params byte[][] axes)
    {
        byte[] unkeyed = Db1Section(null, 4, [1]);
        byte[] legacy = Db1Section(3, 40, [1], Row(Concat(Le32(250), Le32(251), Double(10), Double(20), Double(30), Double(1))));
        byte[] parts = Db1Section(10, 64, [1], Row(part));
        using var stream = new MemoryStream(Gzip(Db1TablesPayload([unkeyed, legacy, parts, .. axes])));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream));
    }

    private static byte[] Part(int axes, double originY = 4) =>
        Concat(Le32(12), new byte[20], Le32(axes), new byte[4], Double(3), Double(originY), Double(-5), Double(50));

    private static byte[] Directions(int id, double firstX = 0) =>
        Concat(Double(firstX), Double(1), Double(0), Double(0), Double(0), Double(-1), Le32(id));

    private static byte[] Axes(params (byte Marker, byte[] Body, int A, int B)[] rows) => Db1Section(47, 52, [1], rows);

    private static (byte Marker, byte[] Body, int A, int B) Row(byte[] body, byte marker = 4) => (marker, body, 1, 2);

    private static byte[] Double(double value) => Le64(BitConverter.DoubleToUInt64Bits(value));
}
