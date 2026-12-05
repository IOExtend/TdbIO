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

    [Fact]
    public void ResolvesMacroComponentsAndNearestOwnersThroughUnclassifiedGroups()
    {
        var document = Db1Document.Create(Db1TablesPayload(
            Db1Section(null, 4, [1]),
            Db1Section(1, 72, [1],
                (4, Object(10, 3), 1, 2),
                (4, Object(20, 4, 10), 1, 2),
                (4, Object(21, 4), 1, 2),
                (4, Object(22, 4, 20), 1, 2),
                (4, Object(23, 11, 22), 1, 2),
                (4, Object(24, 4), 1, 2),
                (4, Object(25, 4), 1, 2),
                (4, Object(26, 4, 27), 1, 2),
                (4, Object(27, 4, 26), 1, 2),
                (4, Object(28, 4, 28), 1, 2),
                (4, Object(29, 4, 99), 1, 2)),
            Db1Section(6, 104, [1], (4, Connection(10, 101), 1, 2)),
            Db1Section(37, 36, [1],
                (4, Macro(20, 30_000_076, 896), 1, 2),
                (4, Macro(21, 30_000_075, 897), 1, 2),
                (4, Macro(22, -1, 897), 1, 2),
                (4, Macro(24, 30_000_076, 1920), 1, 2),
                (4, Macro(25, 30_000_075, 897), 1, 2),
                (4, Macro(25, 30_000_076, 897), 1, 2))));

        var model = document.ReadModel();
        Assert.Equal([30_000_076, 30_000_075], model.MacroComponents.Select(component => component.StoredComponentCode));
        var macro = Assert.IsType<ModelMacroComponent>(model.FindMacroComponent(20));
        Assert.Equal(896, macro.Field20);
        Assert.Equal(new ModelObject(20, Guid.Empty, 4, 0, 0, 10, null).IfcGuid, macro.IfcGuid);
        Assert.Same(macro, model.FindOwningComponent(22));
        Assert.Same(macro, model.FindOwningComponent(23));
        Assert.Same(model.FindConnection(10), model.FindOwningComponent(20));
        Assert.All(new[] { 22, 24, 25 }, id => Assert.Null(model.FindMacroComponent(id)));
        Assert.All(new[] { 21, 24, 25, 26, 27, 28, 29, 99 }, id => Assert.Null(model.FindOwningComponent(id)));
    }

    private static byte[] Macro(int id, int code, int field20)
    {
        var body = new byte[36];
        BinaryPrimitives.WriteInt32LittleEndian(body, id);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(4), 4);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(16), code);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(20), field20);
        return body;
    }

    private static byte[] Object(int id, int type, int parentId = 0)
    {
        var body = new byte[72];
        BinaryPrimitives.WriteInt32LittleEndian(body, id);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(4), parentId);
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
