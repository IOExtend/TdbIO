using System.Buffers.Binary;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public class ModelBoltPointListTests
{
    [Fact]
    public void ResolvesActiveBlocksInIndexOrder()
    {
        var doc = Open(25, Block(1, 1), Block(0, 10), Block(1, 1, 12));

        var bolt = Assert.Single(doc.ReadModel().Bolts);
        var list = Assert.IsType<ModelBoltPointList>(bolt.StoredPointList);

        Assert.Equal(25, list.Id);
        var points = Assert.IsAssignableFrom<IReadOnlyList<GeometryListPoint>>(list.Points);
        Assert.Equal(11, points.Count);
        Assert.Equal(new ModelVector3D(1, 100, 0), points[0].Position);
        Assert.Equal(new ModelVector3D(11, 100, 0), points[10].Position);
        Assert.Empty(bolt.Positions);
    }

    [Fact]
    public void KeepsAnUnresolvedListId()
    {
        var list = Assert.IsType<ModelBoltPointList>(Assert.Single(Open(25).ReadModel().Bolts).StoredPointList);

        Assert.Equal(25, list.Id);
        Assert.Null(list.Points);
        Assert.Null(Assert.Single(Open(0).ReadModel().Bolts).StoredPointList);
    }

    [Fact]
    public void ReportsAnUnterminatedListAtTheBoltReference()
    {
        var doc = Open(25, Block(0, 10));
        var row = Assert.Single(doc.ReadTables().Single(section => section.Key == 107).Rows);

        var error = Assert.Throws<InvalidDataException>(() => doc.ReadModel());

        Assert.Equal(row.Offset + 1 + 20, error.Data["Offset"]);
    }

    private static Db1Document Open(int listId, params (byte, byte[], int, int)[] blocks)
    {
        var sections = new List<byte[]> { Db1Section(null, 4, [1]) };
        if (blocks.Length > 0)
            sections.Add(Db1Section(36, 456, [1], blocks));
        sections.Add(Db1Section(107, 24, [1], (4, Concat(Le32(70), new byte[16], Le32(listId)), 51, 51)));
        return Db1Document.Create(Db1TablesPayload(sections.ToArray()));
    }

    private static (byte, byte[], int, int) Block(int index, int count, byte marker = 4)
    {
        var body = new byte[456];
        Le32(25).CopyTo(body, 0);
        Le32(index).CopyTo(body, 4);
        for (int i = 0; i < count; i++)
        {
            BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(16 + i * 8), index * 10 + i + 1);
            BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(96 + i * 8), 100);
        }
        if (count < 10)
            Le32(int.MaxValue).CopyTo(body, 336 + count * 4);
        return (marker, body, 50, 50);
    }
}
