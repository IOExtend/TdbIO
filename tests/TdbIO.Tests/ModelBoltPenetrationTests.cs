using System.Buffers.Binary;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public class ModelBoltPenetrationTests
{
    [Fact]
    public void PairsRepeatedPassesThroughTheSamePartAndKeepsTheStoredEndpoints()
    {
        var bolt = Read(4, Hole(4, 70, -5, -2), Hole(1, 70, 0, 0),
            Hole(2, 70, -1, -1), Hole(3, 70, -3, 0));

        var span = Assert.Single(bolt.HoleSpans);
        Assert.Equal(4, span.HoleRecordCount);
        Assert.Equal(5, span.Length);
        Assert.Equal([span.First, span.Second], bolt.Positions);
        Assert.Equal([1d, 2d], bolt.Penetrations.Select(pass => pass.Length));
        Assert.Equal([1, 3], bolt.Penetrations.Select(pass => pass.First.No));
        Assert.All(bolt.Penetrations, pass => Assert.Equal(70, pass.Second.PartId));
        Assert.Equal([4, 1, 2, 3], bolt.Holes.Select(hole => hole.No));
    }

    [Theory]
    [InlineData(4, 2, 70, -5)]
    [InlineData(2, 3, 70, -5)]
    [InlineData(2, 2, 71, -5)]
    [InlineData(2, 2, 70, -4)]
    public void LeavesInconsistentBoundariesUnpaired(int count, int secondNo, int secondPart, double length)
    {
        var bolt = Read(count, Hole(1, 70, 0, 0), Hole(secondNo, secondPart, -5, length));

        Assert.Empty(bolt.Penetrations);
        Assert.Equal(2, bolt.Holes.Count);
        Assert.Equal(count, Assert.Single(bolt.HoleSpans).HoleRecordCount);
    }

    private static ModelBolt Read(int count, params (byte, byte[], int, int)[] holes)
    {
        var span = new byte[60];
        Le32(20).CopyTo(span, 0);
        BinaryPrimitives.WriteDoubleLittleEndian(span.AsSpan(48), -5);
        Le32(count).CopyTo(span, 56);
        var doc = Db1Document.Create(Db1TablesPayload(Db1Section(null, 4, [1]),
            Db1Section(107, 24, [1], (4, Concat(Le32(20), new byte[20]), 1, 1)),
            Db1Section(140, 48, [1], holes), Db1Section(142, 60, [1], (4, span, 1, 1))));
        return Assert.Single(doc.ReadModel().Bolts);
    }

    private static (byte, byte[], int, int) Hole(int no, int partId, double pointZ, double length)
    {
        var row = new byte[48];
        Le32(20).CopyTo(row, 0);
        Le32(no).CopyTo(row, 4);
        Le32(partId).CopyTo(row, 8);
        BinaryPrimitives.WriteDoubleLittleEndian(row.AsSpan(16), pointZ);
        BinaryPrimitives.WriteDoubleLittleEndian(row.AsSpan(24), length);
        return (4, row, 1, 1);
    }
}
