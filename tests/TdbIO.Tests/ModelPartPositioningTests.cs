using System.Text.Json;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class ModelPartPositioningTests
{
    [Theory]
    [InlineData(0, 0, 0.0, 0.0)]
    [InlineData(0, 1, 0.0, 0.5)]
    [InlineData(1, 0, 0.5, 0.0)]
    [InlineData(1, 1, 0.5, 0.5)]
    [InlineData(2, 0, -0.5, 0.0)]
    [InlineData(1, 2, 0.5, -0.5)]
    public void ResolvesTheSupportedISectionPlacement(int plane, int depth, double heightFactor, double widthFactor)
    {
        var model = Open(Positioning(plane, depth)).ReadModel();
        var part = Assert.Single(model.Parts);
        Assert.Equal(new ModelISectionPlacement(heightFactor, widthFactor), part.ISectionPlacement);
        Assert.Equal(plane == 0 && depth == 0, part.HasDefaultPositioning);

        using var json = JsonDocument.Parse(model.ToJson());
        var value = json.RootElement.GetProperty("parts")[0].GetProperty("iSectionPlacement");
        Assert.Equal(heightFactor, value.GetProperty("heightFactor").GetDouble());
        Assert.Equal(widthFactor, value.GetProperty("widthFactor").GetDouble());
    }

    [Fact]
    public void SignedZerosDoNotPreventASectionPlacement()
    {
        byte[] raw = Positioning(2, 0);
        foreach (int offset in new[] { 4, 8, 12, 16, 20, 24, 32, 40, 48 })
            Le32(0x80000000u).CopyTo(raw, offset);

        var part = Assert.Single(Open(raw).ReadModel().Parts);
        Assert.False(part.HasDefaultPositioning);
        Assert.Equal(new ModelISectionPlacement(-0.5, 0), part.ISectionPlacement);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(2, 2)]
    [InlineData(2, 1)]
    [InlineData(3, 0)]
    public void LeavesUnconfirmedCodePairsUnresolved(int plane, int depth)
    {
        var part = Assert.Single(Open(Positioning(plane, depth)).ReadModel().Parts);
        Assert.Null(part.ISectionPlacement);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(32)]
    [InlineData(36)]
    [InlineData(40)]
    [InlineData(48)]
    public void LeavesAdditionalOffsetsAndRotationUnresolved(int offset)
    {
        byte[] raw = Positioning(2, 0);
        Le32(BitConverter.SingleToUInt32Bits(5)).CopyTo(raw, offset);
        var part = Assert.Single(Open(raw).ReadModel().Parts);
        Assert.Null(part.ISectionPlacement);
    }

    [Fact]
    public void LeavesAmbiguousPositioningUnresolved()
    {
        var part = Assert.Single(Open(Positioning(1, 0), Positioning(2, 0)).ReadModel().Parts);
        Assert.Null(part.ISectionPlacement);
    }

    private static byte[] Positioning(int plane, int depth)
    {
        var body = new byte[52];
        Le32(7).CopyTo(body, 0);
        Le32(plane).CopyTo(body, 28);
        Le32(depth).CopyTo(body, 44);
        return body;
    }

    private static Db1Document Open(params byte[][] positions)
    {
        var identity = new byte[72];
        Le32(15).CopyTo(identity, 0);
        Le32(2).CopyTo(identity, 28);
        var part = new byte[64];
        Le32(15).CopyTo(part, 0);
        Le32(7).CopyTo(part, 8);
        var bytes = Db1TablesPayload(
            Db1Section(null, 4, [1]),
            Db1Section(1, 72, [1], (4, identity, 1, 2)),
            Db1Section(10, 64, [1], (4, part, 1, 2)),
            Db1Section(119, 52, [1], positions.Select(row => ((byte)4, row, 1, 2)).ToArray()));
        using var stream = new MemoryStream(Gzip(bytes));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream));
    }
}
