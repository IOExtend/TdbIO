using System.Buffers.Binary;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class ModelConnectionTests
{
    [Fact]
    public void ResolvesOnlyConnectionsWithAUniqueActiveMatchingRecord()
    {
        var document = Db1Document.Create(Db1TablesPayload(
            Db1Section(null, 4, [1]),
            Db1Section(1, 72, [1],
                (4, Object(10, 3), 1, 2),
                (4, Object(11, 3), 1, 2),
                (4, Object(12, 3), 1, 2),
                (4, Object(13, 3), 1, 2),
                (4, Object(14, 4), 1, 2),
                (4, Object(15, 3), 1, 2)),
            Db1Section(6, 104, [1],
                (4, Connection(10, 101), 1, 2),
                (12, Connection(10, 102), 1, 2),
                (4, Connection(11, 102), 1, 2),
                (4, Connection(11, 103), 1, 2),
                (4, Connection(12, 104, type: 4), 1, 2),
                (12, Connection(13, 105), 1, 2),
                (4, Connection(14, 106), 1, 2),
                (4, Connection(15, -1), 1, 2))));

        var model = document.ReadModel();
        Assert.Equal([101, -1], model.Connections.Select(connection => connection.Number));
        var first = model.Connections[0];
        Assert.Same(first, model.FindConnection(10));
        Assert.Equal(new ModelObject(10, Guid.Empty, 3, 0, 0, null, null).IfcGuid, first.IfcGuid);
        Assert.All(new[] { 11, 12, 13, 14 }, id =>
        {
            Assert.Null(model.FindConnection(id));
            Assert.IsType<ModelObject>(model.FindObject(id));
        });
    }

    private static byte[] Object(int id, int type)
    {
        var body = new byte[72];
        BinaryPrimitives.WriteInt32LittleEndian(body, id);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(28), type);
        return body;
    }

    private static byte[] Connection(int id, int number, int type = 3)
    {
        var body = new byte[104];
        BinaryPrimitives.WriteInt32LittleEndian(body, id);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(4), type);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(8), number);
        return body;
    }
}
