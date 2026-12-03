using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Xunit;

namespace TdbIO.Tests;

public sealed class ReinforcementTests
{
    [Fact]
    public void ReadsActiveReinforcementNumberingAndHostIndependentlyOfTheParent()
    {
        Guid guid = new("dc009d33-c7fe-4b63-a3b7-ca625d556fa0");
        byte[] content = Synthetic.Db1TablesPayload(
            Synthetic.Db1Section(null, 4, [1]),
            Synthetic.Db1Section(1, 72, [1],
                (4, Identity(10, 2), 1, 2),
                (4, Identity(11, 4), 1, 2),
                (4, Identity(12, 2), 1, 2),
                (4, Identity(20, 47, 11, guid), 1, 2),
                (4, Identity(21, 47), 1, 2),
                (12, Identity(22, 47), 1, 2)),
            Synthetic.Db1Section(10, 64, [1],
                (4, Body(64, (0, 10)), 1, 2),
                (4, Body(64, (0, 12)), 1, 2)),
            Synthetic.Db1Section(16, 60, [1],
                (4, Body(60, (0, 30), (4, 47), (8, 10), (12, 20)), 1, 2),
                (12, Body(60, (0, 31), (4, 47), (8, 12), (12, 20)), 1, 2),
                (4, Body(60, (0, 32), (4, 47), (8, 10), (12, 21)), 1, 2),
                (4, Body(60, (0, 33), (4, 47), (8, 12), (12, 21)), 1, 2)),
            Synthetic.Db1Section(105, 12, [1],
                (4, Body(12, (0, 20), (4, 41), (8, 40)), 1, 2),
                (4, Body(12, (0, 21), (8, 41)), 1, 2)),
            Synthetic.Db1Section(96, 44, [1],
                (4, Numbering(40, "RÉ"), 1, 2),
                (12, Numbering(41, "DELETED"), 1, 2)));

        using var stream = new MemoryStream(Synthetic.Gzip(content));
        var doc = Assert.IsType<Db1Document>(TdbFile.Open(stream, options: new TdbReadOptions { TextEncoding = Encoding.Latin1 }));
        var model = doc.ReadModel();

        Assert.Equal(2, model.Reinforcements.Count);
        var rebar = Assert.IsType<ModelReinforcement>(model.FindObject(guid));
        Assert.Same(rebar, model.FindReinforcement(20));
        Assert.Equal(11, rebar.ParentId);
        Assert.Equal(10, rebar.HostId);
        Assert.Same(model.FindPart(10), rebar.Host);
        Assert.Equal(new ReinforcementNumberingRow(40, 2, 52, 17, "RÉ"), rebar.Numbering);

        var withoutNumbering = Assert.IsType<ModelReinforcement>(model.FindObject(21));
        Assert.Null(withoutNumbering.Numbering);
        Assert.Null(withoutNumbering.HostId);
        Assert.Null(withoutNumbering.Host);
        Assert.Equal(new ModelObject(21, Guid.Empty, 47, 0, 0, null, null).IfcGuid, withoutNumbering.IfcGuid);
        Assert.Null(model.FindReinforcement(22));

        var table = Assert.Single(doc.ReadTables(), section => section.Key == ReinforcementNumberingRow.TableKey);
        Assert.Equal(rebar.Numbering, table.AsReinforcementNumberings()[0]);

        using JsonDocument data = JsonDocument.Parse(model.ToJson());
        JsonElement items = data.RootElement.GetProperty("reinforcements");
        Assert.Equal(2, data.RootElement.GetProperty("counts").GetProperty("reinforcements").GetInt32());
        Assert.Equal(10, items[0].GetProperty("hostId").GetInt32());
        Assert.Equal(52, items[0].GetProperty("numbering").GetProperty("positionNumber").GetInt32());
        Assert.Equal(17, items[0].GetProperty("numbering").GetProperty("startNumber").GetInt32());
        Assert.Equal("RÉ", items[0].GetProperty("numbering").GetProperty("prefix").GetString());
        Assert.Equal(JsonValueKind.Null, items[1].GetProperty("numbering").ValueKind);
    }

    private static byte[] Identity(int id, int kind, int parent = 0, Guid guid = default)
    {
        byte[] row = Body(72, (0, id), (4, parent), (28, kind));
        guid.TryWriteBytes(row.AsSpan(12), bigEndian: true, out _);
        return row;
    }

    private static byte[] Numbering(int id, string prefix)
    {
        byte[] row = Body(44, (0, id), (4, 2), (8, 52), (12, 17));
        Encoding.Latin1.GetBytes(prefix).CopyTo(row, 16);
        return row;
    }

    private static byte[] Body(int size, params (int Offset, int Value)[] words)
    {
        var row = new byte[size];
        foreach (var (offset, value) in words)
            BinaryPrimitives.WriteInt32LittleEndian(row.AsSpan(offset), value);
        return row;
    }
}
