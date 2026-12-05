using System.Buffers.Binary;
using System.Text.Json;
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
    public void ResolvesNamesFromTheStringPoolAndExportsSavedComponentAttributes()
    {
        var number = new byte[44];
        BinaryPrimitives.WriteInt32LittleEndian(number, 70);
        BinaryPrimitives.WriteDoubleLittleEndian(number.AsSpan(8), 18);
        "thickness"u8.CopyTo(number.AsSpan(16));
        var text = new byte[120];
        BinaryPrimitives.WriteInt32LittleEndian(text, 71);
        "label"u8.CopyTo(text.AsSpan(8));
        "stored value"u8.CopyTo(text.AsSpan(29));

        var document = Db1Document.Create(Db1TablesPayload(
            Db1Section(null, 4, [1]),
            Db1Section(1, 72, [1],
                (4, Object(10, 3), 1, 2), (4, Object(11, 3), 1, 2),
                (4, Object(12, 3), 1, 2), (4, Object(13, 3), 1, 2), (4, Object(20, 4), 1, 2)),
            Db1Section(6, 104, [1],
                (4, Connection(10, -1, nameId: 60), 1, 2), (4, Connection(11, -1, nameId: 62), 1, 2),
                (4, Connection(12, 101, nameId: 999), 1, 2), (4, Connection(13, 101, nameId: -1), 1, 2)),
            Db1Section(37, 36, [1], (4, Macro(20, 30_000_076, 897), 1, 2)),
            Db1Section(38, 24, [1], (4, Attribute(110, 70, 10), 1, 2), (4, Attribute(111, 70, 20), 1, 2)),
            Db1Section(39, 24, [1], (4, Attribute(112, 71, 10), 1, 2), (4, Attribute(113, 71, 20), 1, 2)),
            Db1Section(48, 44, [1], (4, number, 1, 2)),
            Db1Section(49, 120, [1], (4, text, 1, 2)),
            Db1Section(50, 45, [1],
                (4, StringPoolChunk(60, 61, "Custom example "u8), 1, 2),
                (4, StringPoolChunk(61, 0, "with a chained name"u8), 1, 2),
                (4, StringPoolChunk(62, 0, "Another custom example"u8), 1, 2))));

        var model = document.ReadModel();
        Assert.Equal("Custom example with a chained name", model.FindConnection(10)?.Name);
        Assert.Equal("Another custom example", model.FindConnection(11)?.Name);
        Assert.Equal(999, model.FindConnection(12)?.NameStringId);
        Assert.Null(model.FindConnection(12)?.Name);
        Assert.Null(model.FindConnection(13)?.NameStringId);

        using var json = JsonDocument.Parse(model.ToJson());
        var connection = json.RootElement.GetProperty("connections")[0];
        Assert.Equal(60, connection.GetProperty("nameStringId").GetInt32());
        Assert.Equal(model.FindConnection(10)?.Name, connection.GetProperty("name").GetString());
        Assert.False(json.RootElement.GetProperty("connections")[2].TryGetProperty("name", out _));
        var macro = json.RootElement.GetProperty("macroComponents")[0];
        foreach (var component in new[] { connection, macro })
        {
            Assert.Equal(18, component.GetProperty("numericAttributes").GetProperty("thickness").GetDouble());
            Assert.Equal("stored value", component.GetProperty("stringAttributes").GetProperty("label").GetString());
        }

        static byte[] Attribute(int id, int definitionId, int objectId)
        {
            var body = new byte[24];
            BinaryPrimitives.WriteInt32LittleEndian(body, id);
            BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(4), definitionId);
            BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(8), objectId);
            return body;
        }
    }

    [Fact]
    public void ReadsComponentCoordinateRecordsWithoutReconstructingMissingAxes()
    {
        var document = Db1Document.Create(Db1TablesPayload(
            Db1Section(null, 4, [1]),
            Db1Section(1, 72, [1],
                (4, Object(10, 3), 1, 2), (4, Object(11, 3), 1, 2), (4, Object(12, 3), 1, 2),
                (4, Object(13, 3), 1, 2), (4, Object(20, 4), 1, 2), (4, Object(21, 4), 1, 2)),
            Db1Section(3, 40, [1],
                (4, Origin(10, 60, 125), 1, 2), (12, Origin(10, 60, 99), 1, 2),
                (4, Origin(11, 90, -20), 1, 2), (4, Origin(12, 60, 10), 1, 2), (4, Origin(12, 60, 11), 1, 2),
                (12, Origin(13, 60, 12), 1, 2), (4, Origin(20, 60, 500), 1, 2), (4, Origin(21, 61, 600), 1, 2)),
            Db1Section(6, 104, [1],
                (4, Connection(10, 101), 1, 2), (4, Connection(11, 101), 1, 2), (4, Connection(12, 101), 1, 2),
                (4, Connection(13, 101), 1, 2)),
            Db1Section(37, 36, [1], (4, Macro(20, 30_000_076, 897), 1, 2), (4, Macro(21, 30_000_075, 897), 1, 2)),
            Db1Section(47, 52, [1],
                (4, Axes(60), 1, 2), (12, Axes(60), 1, 2), (4, Axes(61), 1, 2), (4, Axes(61), 1, 2))));

        var model = document.ReadModel();
        var connection = Assert.IsType<ModelConnection>(model.FindConnection(10));
        Assert.Equal(new CoordsysRow(10, 60, 125, -2, 30, 25.4), connection.StoredCoordinateSystem);
        Assert.Equal(new CoordsysAxesRow(60, new(0, -1, 0), new(0, 0, 1)), connection.StoredCoordinateAxes);
        Assert.Equal(-20, model.FindConnection(11)?.StoredCoordinateSystem?.X);
        Assert.Null(model.FindConnection(11)?.StoredCoordinateAxes);
        Assert.Null(model.FindConnection(12)?.StoredCoordinateSystem);
        Assert.Null(model.FindConnection(13)?.StoredCoordinateSystem);
        Assert.Equal(500, model.FindMacroComponent(20)?.StoredCoordinateSystem?.X);
        Assert.Equal(connection.StoredCoordinateAxes, model.FindMacroComponent(20)?.StoredCoordinateAxes);
        Assert.Equal(61, model.FindMacroComponent(21)?.StoredCoordinateSystem?.AttrId);
        Assert.Null(model.FindMacroComponent(21)?.StoredCoordinateAxes);

        using var json = JsonDocument.Parse(model.ToJson());
        var system = json.RootElement.GetProperty("connections")[0].GetProperty("coordinateSystem");
        Assert.Equal(25.4, system.GetProperty("length").GetDouble());
        Assert.Equal(-1, system.GetProperty("firstDirection").GetProperty("y").GetDouble());
        var macroSystem = json.RootElement.GetProperty("macroComponents")[1].GetProperty("coordinateSystem");
        Assert.Equal(61, macroSystem.GetProperty("axesId").GetInt32());
        Assert.False(macroSystem.TryGetProperty("firstDirection", out _));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReportsTheOffsetOfNonFiniteComponentCoordinates(bool invalidOrigin)
    {
        var document = Db1Document.Create(Db1TablesPayload(
            Db1Section(null, 4, [1]),
            Db1Section(1, 72, [1], (4, Object(10, 3), 1, 2)),
            Db1Section(3, 40, [1], (4, Origin(10, 60, invalidOrigin ? double.NaN : 1), 1, 2)),
            Db1Section(6, 104, [1], (4, Connection(10, 101), 1, 2)),
            Db1Section(47, 52, [1], (4, Axes(60, invalidOrigin ? -1 : double.PositiveInfinity), 1, 2))));

        var table = document.ReadTables().Single(section => section.Key == (invalidOrigin ? 3 : 47));
        long expectedOffset = table.Rows[0].Offset + 1 + 8;
        var error = Assert.Throws<InvalidDataException>(() => document.ReadModel());
        Assert.Equal(expectedOffset, error.Data["Offset"]);
    }

    [Fact]
    public void PreservesAndResolvesSavedConnectionAndMacroInputs()
    {
        var point = new byte[32];
        BinaryPrimitives.WriteInt32LittleEndian(point, 41);
        BinaryPrimitives.WriteDoubleLittleEndian(point.AsSpan(8), 123);
        var document = Db1Document.Create(Db1TablesPayload(
            Db1Section(null, 4, [1]),
            Db1Section(1, 72, [1],
                (4, Object(10, 3), 1, 2), (4, Object(11, 3), 1, 2), (4, Object(12, 3), 1, 2),
                (4, Object(20, 4), 1, 2), (4, Object(21, 4), 1, 2),
                (4, Object(41, 1), 1, 2), (4, Object(42, 2), 1, 2)),
            Db1Section(6, 104, [1],
                (4, Connection(10, 1004, primary: 42, secondary: 41), 1, 2),
                (4, Connection(11, 101, primary: 999, secondary: 42, secondaryCount: 1), 1, 2),
                (4, Connection(12, 101, primary: 12, secondary: -1), 1, 2)),
            Db1Section(13, 32, [1], (4, point, 1, 2)),
            Db1Section(16, 60, [1], (4, Relation(20, 11), 1, 2)),
            Db1Section(32, 60, [1],
                (4, Relation(20, 42), 1, 2),
                (4, Relation(20, 999), 1, 2),
                (4, Relation(20, 42), 1, 2),
                (4, Relation(20, 20), 1, 2),
                (4, Relation(20, 0), 1, 2),
                (4, Relation(20, 11, type: 1007), 1, 2),
                (12, Relation(20, 12), 1, 2),
                (4, Relation(21, 41), 1, 2)),
            Db1Section(32, 60, [1], (4, Relation(20, 41), 1, 2)),
            Db1Section(37, 36, [1],
                (4, Macro(20, 30_000_076, 897), 1, 2),
                (4, Macro(21, -1, 897), 1, 2))));

        var model = document.ReadModel();
        var first = model.Connections[0];
        Assert.Equal(42, first.PrimaryObjectId);
        Assert.Same(model.FindObject(42), first.PrimaryObject);
        Assert.Equal(41, first.FirstSecondaryObjectId);
        Assert.Same(model.FindObject(41), first.FirstSecondaryObject);
        Assert.Equal(123, first.FirstSecondaryPoint?.X);
        Assert.Equal(0, first.StoredSecondaryObjectCount);
        Assert.Empty(first.SecondaryObjectIds);
        Assert.Equal(999, model.Connections[1].PrimaryObjectId);
        Assert.Null(model.Connections[1].PrimaryObject);
        Assert.Null(model.Connections[1].FirstSecondaryPoint);
        Assert.Equal([42], model.Connections[1].SecondaryObjectIds);
        Assert.Equal(12, model.Connections[2].PrimaryObjectId);
        Assert.Null(model.Connections[2].PrimaryObject);
        Assert.Null(model.Connections[2].FirstSecondaryObjectId);
        var macro = Assert.Single(model.MacroComponents);
        Assert.Equal([42, 999, 41], macro.InputObjectIds);
        Assert.Equal([42, 41], macro.InputObjects.Select(input => input.Id));
        Assert.Null(model.FindOwningComponent(42));

        using var json = JsonDocument.Parse(model.ToJson());
        var connectionRecord = json.RootElement.GetProperty("connections")[0];
        Assert.Equal(42, connectionRecord.GetProperty("primaryObjectId").GetInt32());
        Assert.Equal(123, connectionRecord.GetProperty("firstSecondaryPoint").GetProperty("x").GetDouble());
        var macroRecord = json.RootElement.GetProperty("macroComponents")[0];
        Assert.Equal(macro.InputObjectIds, macroRecord.GetProperty("inputObjectIds").EnumerateArray().Select(id => id.GetInt32()));
    }

    [Fact]
    public void RecoversTheFullSecondaryListInRelationIdOrder()
    {
        var document = Db1Document.Create(Db1TablesPayload(
            Db1Section(null, 4, [1]),
            Db1Section(null, 12, [1, 0, 0, 0], (4, SecondaryLink(99, 10, 77), 1, 2)),
            Db1Section(null, 12, [1, 1, 1, 1],
                (4, SecondaryLink(82, 10, 50), 1, 2),
                (12, SecondaryLink(11, 10, 77), 1, 2),
                (4, SecondaryLink(20, 10, 30), 1, 2),
                (4, SecondaryLink(38, 10, 999), 1, 2)),
            Db1Section(1, 72, [1],
                (4, Object(10, 3), 1, 2), (4, Object(30, 2), 1, 2), (4, Object(50, 2), 1, 2)),
            Db1Section(6, 104, [1], (4, Connection(10, 169, secondary: 30, secondaryCount: 3), 1, 2))));

        var connection = Assert.Single(document.ReadModel().Connections);
        Assert.Equal(3, connection.StoredSecondaryObjectCount);
        Assert.Equal([30, 999, 50], connection.SecondaryObjectIds);
        Assert.Equal([30, 50], connection.SecondaryObjects.Select(secondary => secondary.Id));
        Assert.Same(connection.FirstSecondaryObject, connection.SecondaryObjects[0]);
        using var json = JsonDocument.Parse(document.ReadModel().ToJson());
        var record = json.RootElement.GetProperty("connections")[0];
        Assert.Equal(3, record.GetProperty("storedSecondaryObjectCount").GetInt32());
        Assert.Equal(connection.SecondaryObjectIds,
            record.GetProperty("secondaryObjectIds").EnumerateArray().Select(value => value.GetInt32()));
    }

    [Theory]
    [InlineData(3, 30, 40, 20)] // A row is missing.
    [InlineData(2, 40, 30, 20)] // The first row disagrees with the header.
    [InlineData(2, 30, 40, 10)] // A relation ID is duplicated.
    [InlineData(2, 30, 30, 20)] // A secondary ID is duplicated.
    [InlineData(2, 30, 10, 20)] // The target is the connection itself.
    [InlineData(2, 30, 0, 20)]  // The target ID is absent.
    public void KeepsTheInlineSecondaryWhenTheStoredListIsInconsistent(int count, int first, int second,
        int secondRelationId)
    {
        var document = Db1Document.Create(Db1TablesPayload(
            Db1Section(null, 4, [1]),
            Db1Section(null, 12, [1, 1, 1, 1],
                (4, SecondaryLink(10, 10, first), 1, 2), (4, SecondaryLink(secondRelationId, 10, second), 1, 2)),
            Db1Section(1, 72, [1], (4, Object(10, 3), 1, 2)),
            Db1Section(6, 104, [1], (4, Connection(10, 143, secondary: 30, secondaryCount: count), 1, 2))));

        var connection = Assert.Single(document.ReadModel().Connections);
        Assert.Equal(count, connection.StoredSecondaryObjectCount);
        Assert.Equal([30], connection.SecondaryObjectIds);
        Assert.Empty(connection.SecondaryObjects);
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

    private static byte[] Origin(int id, int axisId, double x)
    {
        var body = new byte[40];
        BinaryPrimitives.WriteInt32LittleEndian(body, id);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(4), axisId);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(8), x);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(16), -2);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(24), 30);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(32), 25.4);
        return body;
    }

    private static byte[] Axes(int id, double y = -1)
    {
        var body = new byte[52];
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(8), y);
        BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(40), 1);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(48), id);
        return body;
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

    private static byte[] Connection(int id, int number, int type = 3, int primary = 0, int secondary = 0,
        int secondaryCount = 0, int nameId = 0)
    {
        var body = new byte[104];
        BinaryPrimitives.WriteInt32LittleEndian(body, id);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(4), type);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(8), number);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(12), nameId);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(16), primary);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(20), secondary);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(24), secondaryCount);
        return body;
    }

    private static byte[] SecondaryLink(int relationId, int connectionId, int objectId)
    {
        var body = new byte[12];
        BinaryPrimitives.WriteInt32LittleEndian(body, relationId);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(4), connectionId);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(8), objectId);
        return body;
    }

    private static byte[] Relation(int macroId, int inputId, int type = 4)
    {
        var body = new byte[60];
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(4), type);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(8), macroId);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(12), inputId);
        return body;
    }
}
