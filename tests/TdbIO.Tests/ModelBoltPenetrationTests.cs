using System.Buffers.Binary;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public class ModelBoltPenetrationTests
{
    [Fact]
    public void PairsRepeatedPassesThroughTheSamePartAndKeepsTheStoredEndpoints()
    {
        var bolt = Read(4, 2, Hole(4, 70, -5, -2), Hole(1, 70, 0, 0),
            Hole(2, 70, -1, -1), Hole(3, 70, -3, 0));

        var span = Assert.Single(bolt.HoleSpans);
        Assert.Equal(4, span.HoleRecordCount);
        Assert.Equal(5, span.Length);
        Assert.Equal([span.First, span.Second], bolt.Positions);
        Assert.Equal([1d, 2d], bolt.Penetrations.Select(pass => pass.Length));
        Assert.Equal([1, 3], bolt.Penetrations.Select(pass => pass.First.No));
        Assert.All(bolt.Penetrations, pass => Assert.Equal(70, pass.Second.PartId));
        Assert.Equal([4, 1, 2, 3], bolt.Holes.Select(hole => hole.No));
        Assert.Equal(new ModelVector3D(2, 0, 0), bolt.Penetrations[0].FirstLocalPoint);
        Assert.Equal(new ModelVector3D(2, 0, -1), bolt.Penetrations[0].SecondLocalPoint);
        Assert.Equal(new ModelVector3D(2, 0, -5), bolt.Penetrations[1].SecondLocalPoint);
    }

    [Fact]
    public void NormalizesAnAscendingPairWithoutChangingItsRawRowsOrPairOrder()
    {
        var bolt = Read(4, 2, Hole(1, 70, 0, 0), Hole(2, 70, -1, -1),
            Hole(3, 71, -5, -2), Hole(4, 71, -3, 0));

        Assert.Equal([1, 2, 3, 4], bolt.Holes.Select(record => record.No));
        Assert.Equal([1, 4], bolt.Penetrations.Select(pair => pair.First.No));
        var ascending = bolt.Penetrations[1];
        Assert.Equal(3, ascending.Second.No);
        Assert.Equal(-2, ascending.Second.Length);
        Assert.Equal(new ModelVector3D(2, 0, -3), ascending.FirstLocalPoint);
        Assert.Equal(new ModelVector3D(2, 0, -5), ascending.SecondLocalPoint);
    }

    [Theory]
    [InlineData(-4, 0)]
    [InlineData(-5, -1)]
    public void RejectsAnAscendingPairWithAnInconsistentLength(double lowerLength, double upperLength)
    {
        var bolt = Read(2, 2, Hole(1, 70, -5, lowerLength), Hole(2, 70, 0, upperLength));

        Assert.Empty(bolt.Penetrations);
        Assert.Equal(2, bolt.Holes.Count);
    }

    [Theory]
    [InlineData(4, 2, 70, -5)]
    [InlineData(2, 3, 70, -5)]
    [InlineData(2, 2, 71, -5)]
    [InlineData(2, 2, 70, -4)]
    public void LeavesInconsistentBoundariesUnpaired(int count, int secondNo, int secondPart, double length)
    {
        var bolt = Read(count, 2, Hole(1, 70, 0, 0), Hole(secondNo, secondPart, -5, length));

        Assert.Empty(bolt.Penetrations);
        Assert.Equal(2, bolt.Holes.Count);
        Assert.Equal(count, Assert.Single(bolt.HoleSpans).HoleRecordCount);
    }

    [Fact]
    public void LeavesLocalBoundariesUnresolvedWhenThePatternAndSpanHaveDifferentOrigins()
    {
        var bolt = Read(2, 3, Hole(1, 70, 0, 0), Hole(2, 70, -5, -5));

        var penetration = Assert.Single(bolt.Penetrations);
        Assert.Null(penetration.FirstLocalPoint);
        Assert.Null(penetration.SecondLocalPoint);
    }

    private static ModelBolt Read(int count, double patternX, params (byte, byte[], int, int)[] holes)
    {
        var pattern = new byte[456];
        Le32(25).CopyTo(pattern, 0);
        BinaryPrimitives.WriteDoubleLittleEndian(pattern.AsSpan(16), patternX);
        Le32(int.MaxValue).CopyTo(pattern, 340);
        var span = new byte[60];
        Le32(20).CopyTo(span, 0);
        BinaryPrimitives.WriteDoubleLittleEndian(span.AsSpan(8), 2);
        BinaryPrimitives.WriteDoubleLittleEndian(span.AsSpan(24), -5);
        BinaryPrimitives.WriteDoubleLittleEndian(span.AsSpan(32), 2 + 5e-9);
        Le32(count).CopyTo(span, 56);
        var doc = Db1Document.Create(Db1TablesPayload(Db1Section(null, 4, [1]),
            Db1Section(36, 456, [1], (4, pattern, 1, 1)),
            Db1Section(107, 24, [1], (4, Concat(Le32(20), new byte[16], Le32(25)), 1, 1)),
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
