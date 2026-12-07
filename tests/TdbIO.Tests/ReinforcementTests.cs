using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using TdbIO.Internal;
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

    [Fact]
    public void ReadsSpliceOperandsFromTheUniqueActiveRowAndKeepsUnresolvedIds()
    {
        var document = OpenSplices();
        var model = document.ReadModel();
        Assert.Equal([30, 31, 32, 33], model.ReinforcementSplices.Select(splice => splice.Id));
        var first = model.FindReinforcement(20)!;
        var second = model.FindReinforcement(21)!;
        var splice = Assert.IsType<ModelReinforcementSplice>(model.FindObject(30));
        Assert.Same(splice, model.ReinforcementSplices[0]);
        Assert.Same(first, splice.FirstReinforcement);
        Assert.Same(second, splice.SecondReinforcement);
        Assert.Equal([30, 31], first.Splices.Select(item => item.Id));
        Assert.Same(splice, Assert.Single(second.Splices));
        Assert.Null(model.ReinforcementSplices[1].SecondReinforcement);
        Assert.Equal(98, model.ReinforcementSplices[1].StoredSplice?.SecondReinforcementId);
        Assert.Null(model.ReinforcementSplices[2].StoredSplice);
        Assert.Null(model.ReinforcementSplices[3].StoredSplice);
        Assert.IsType<ModelObject>(model.FindObject(34));

        var expected = new ReinforcementSpliceRow(30, 20, 21, 0, 1, 2, 325.5, -9.25, 2, 1);
        Assert.Equal(expected, splice.StoredSplice);
        Assert.Equal(expected, document.ReadTables().Single(section => section.Key == 78).AsReinforcementSplices()[0]);

        using var json = JsonDocument.Parse(model.ToJson());
        var splices = json.RootElement.GetProperty("reinforcementSplices");
        Assert.Equal(4, splices.GetArrayLength());
        Assert.Equal(325.5, splices[0].GetProperty("lapLength").GetDouble());
        Assert.Equal(98, splices[1].GetProperty("secondReinforcementId").GetInt32());
        Assert.False(splices[2].TryGetProperty("lapLength", out _));
    }

    [Fact]
    public void ReportsANonFiniteSpliceLengthAtItsStoredOffset()
    {
        var document = OpenSplices(double.NaN);
        var model = document.ReadModel();
        TableRow row = document.ReadTables().Single(section => section.Key == 78).Rows[0];
        Assert.Equal(row.Offset + 25, Assert.Throws<InvalidDataException>(model.ValidateFiniteNumbers).Offset);
        Assert.Equal(row.Offset + 25, Assert.Throws<InvalidDataException>(() => model.ToJson()).Offset);
    }

    private static Db1Document OpenSplices(double length = 325.5)
    {
        byte[] Record(int id, int first, int second)
        {
            byte[] body = Body(52, (0, id), (4, first), (8, second), (16, 1), (20, 2), (48, 1));
            BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(24), length);
            BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(32), -9.25);
            BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(40), 2);
            return body;
        }

        byte[] content = Synthetic.Db1TablesPayload(
            Synthetic.Db1Section(null, 4, [1]),
            Synthetic.Db1Section(1, 72, [1],
                (4, Identity(20, 47), 1, 2),
                (4, Identity(21, 47, subtype: 1), 1, 2),
                (4, Identity(30, 74), 1, 2),
                (4, Identity(31, 74), 1, 2),
                (4, Identity(32, 74), 1, 2),
                (4, Identity(33, 74), 1, 2),
                (4, Identity(34, 74, subtype: 1), 1, 2)),
            Synthetic.Db1Section(78, 52, [1],
                (4, Record(30, 20, 21), 1, 2),
                (4, Record(31, 20, 98), 1, 2),
                (12, Record(32, 20, 21), 1, 2),
                (4, Record(33, 20, 21), 1, 2),
                (4, Record(33, 21, 20), 1, 2)));
        using var stream = new MemoryStream(Synthetic.Gzip(content));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream));
    }

    [Fact]
    public void ReadsLegSurfaceSelectorsAndAttachmentIdsWithoutASubtype9Definition()
    {
        var model = OpenLegSurfaces().ReadModel();
        var source = model.FindReinforcement(20)!;
        Assert.Equal([31, 30, 99], source.LegSurfaceIds);
        Assert.Equal([50], source.ModifierIds);
        Assert.True(source.HasAttachedLegSurfaceOrModifier);
        Assert.Empty(model.FindReinforcement(21)!.LegSurfaceIds);
        Assert.Empty(model.FindReinforcement(21)!.ModifierIds);
        Assert.Equal([30, 31, 32, 33], model.RebarLegSurfaces.Select(surface => surface.Id));

        var surface = model.FindRebarLegSurface(30)!;
        Assert.Equal(10, surface.ParentPartId);
        Assert.Same(model.FindPart(10), surface.ParentPart);
        Assert.Equal(2, surface.LayerNumber);
        Assert.Equal(40, surface.PickId);
        Assert.Equal(new RebarLegSurfacePick(new(12.5, -5, 7), new(0, -1, 0)), surface.StoredPick);
        Assert.Equal(new RebarLegSurfacePick(new(107, 212.5, 295), new(0, 0, -1)), surface.ResolveModelPick());

        var unresolved = model.FindRebarLegSurface(31)!;
        Assert.Equal(98, unresolved.ParentPartId);
        Assert.Null(unresolved.ParentPart);
        Assert.Equal(41, unresolved.PickId);
        Assert.Null(unresolved.StoredPick);
        Assert.Null(unresolved.ResolveModelPick());
        Assert.Null(model.FindRebarLegSurface(32)!.ParentPartId);
        Assert.Null(model.FindRebarLegSurface(33)!.LayerNumber);
        Assert.Null(model.FindRebarLegSurface(34));

        using var json = JsonDocument.Parse(model.ToJson());
        var items = json.RootElement.GetProperty("rebarLegSurfaces");
        Assert.Equal(4, json.RootElement.GetProperty("counts").GetProperty("rebarLegSurfaces").GetInt32());
        Assert.Equal(12.5, items[0].GetProperty("storedPick").GetProperty("point").GetProperty("x").GetDouble());
        Assert.False(items[1].TryGetProperty("storedPick", out _));
        var reinforcement = json.RootElement.GetProperty("reinforcements")[0];
        Assert.Equal(99, reinforcement.GetProperty("legSurfaceIds")[2].GetInt32());
        Assert.Equal(50, reinforcement.GetProperty("modifierIds")[0].GetInt32());
    }

    [Fact]
    public void ReportsANonFiniteLegSurfaceSelectorAtItsStoredOffset()
    {
        var document = OpenLegSurfaces(double.PositiveInfinity);
        TableRow row = document.ReadTables().Single(section => section.Key == 126).Rows[0];
        Assert.Equal(row.Offset + 9, Assert.Throws<InvalidDataException>(() => document.ReadModel()).Offset);
    }

    private static Db1Document OpenLegSurfaces(double x = 12.5)
    {
        byte[] parent = Body(64, (0, 10), (24, 11));
        BinaryPrimitives.WriteDoubleLittleEndian(parent.AsSpan(32), 100);
        BinaryPrimitives.WriteDoubleLittleEndian(parent.AsSpan(40), 200);
        BinaryPrimitives.WriteDoubleLittleEndian(parent.AsSpan(48), 300);
        byte[] axes = Body(52, (48, 11));
        BinaryPrimitives.WriteDoubleLittleEndian(axes.AsSpan(8), 2);
        BinaryPrimitives.WriteDoubleLittleEndian(axes.AsSpan(40), 3);

        byte[] pick = Body(60, (0, 40));
        BinaryPrimitives.WriteDoubleLittleEndian(pick.AsSpan(8), x);
        BinaryPrimitives.WriteDoubleLittleEndian(pick.AsSpan(16), -5);
        BinaryPrimitives.WriteDoubleLittleEndian(pick.AsSpan(24), 7);
        BinaryPrimitives.WriteDoubleLittleEndian(pick.AsSpan(40), -1);

        byte[] content = Synthetic.Db1TablesPayload(
            Synthetic.Db1Section(null, 4, [1]),
            Synthetic.Db1Section(1, 72, [1],
                (4, Identity(10, 2), 1, 2),
                (4, Identity(20, 47, subtype: 9), 1, 2),
                (4, Identity(21, 47, subtype: 9), 1, 2),
                (4, Identity(30, 97, subtype: 1), 1, 2),
                (4, Identity(31, 97, subtype: 1), 1, 2),
                (4, Identity(32, 97, subtype: 1), 1, 2),
                (4, Identity(33, 97, subtype: 1), 1, 2),
                (4, Identity(34, 97), 1, 2)),
            Synthetic.Db1Section(10, 64, [1], (4, parent, 1, 2)),
            Synthetic.Db1Section(16, 60, [1],
                (4, Body(60, (0, 60), (4, 97), (8, 20), (12, 31)), 1, 2),
                (4, Body(60, (0, 61), (4, 96), (8, 20), (12, 50)), 1, 2),
                (4, Body(60, (0, 62), (4, 97), (8, 20), (12, 30)), 1, 2),
                (4, Body(60, (0, 63), (4, 97), (8, 20), (12, 99)), 1, 2),
                (12, Body(60, (0, 64), (4, 97), (8, 21), (12, 30)), 1, 2)),
            Synthetic.Db1Section(47, 52, [1], (4, axes, 1, 2)),
            Synthetic.Db1Section(124, 226, [1],
                (4, Body(226, (0, 30), (104, 10), (112, 40), (144, 2)), 1, 2),
                (4, Body(226, (0, 31), (104, 98), (112, 41), (144, 1)), 1, 2),
                (12, Body(226, (0, 32), (104, 10), (112, 40), (144, 2)), 1, 2),
                (4, Body(226, (0, 33), (104, 10)), 1, 2),
                (4, Body(226, (0, 33), (104, 98)), 1, 2)),
            Synthetic.Db1Section(126, 60, [1],
                (4, pick, 1, 2),
                (4, Body(60, (0, 41)), 1, 2),
                (4, Body(60, (0, 41)), 1, 2)));
        using var stream = new MemoryStream(Synthetic.Gzip(content));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream));
    }

    [Fact]
    public void ReadsModifierLinesInTheirOwnFramesAndKeepsUnresolvedReferences()
    {
        byte[] points = Body(456, (0, 40), (344, int.MaxValue));
        WriteDoubles(points, 16, 1, 2);
        WriteDoubles(points, 96, 3, 4);
        WriteDoubles(points, 176, 5, 6);
        byte[] origin = Body(40, (0, 30), (4, 50));
        WriteDoubles(origin, 8, 100, 200, 300);
        byte[] axes = Body(52, (48, 50));
        WriteDoubles(axes, 0, 0, 2, 0, 0, 0, 3);
        byte[] content = Synthetic.Db1TablesPayload(
            Synthetic.Db1Section(null, 4, [1]),
            Synthetic.Db1Section(1, 72, [1],
                (4, Identity(30, 96, subtype: 1), 1, 2),
                (4, Identity(31, 96, subtype: 3), 1, 2),
                (4, Identity(32, 96, subtype: 3), 1, 2),
                (4, Identity(33, 96, subtype: 2), 1, 2)),
            Synthetic.Db1Section(3, 40, [1], (4, origin, 1, 2)),
            Synthetic.Db1Section(36, 456, [1], (4, points, 1, 2)),
            Synthetic.Db1Section(47, 52, [1], (4, axes, 1, 2)),
            Synthetic.Db1Section(120, 72, [1], (4, Body(72, (0, 30), (4, 40)), 1, 2)),
            Synthetic.Db1Section(122, 16, [1],
                (4, Body(16, (0, 31), (4, 40)), 1, 2),
                (4, Body(16, (0, 32), (4, 41)), 1, 2)));
        using var stream = new MemoryStream(Synthetic.Gzip(content));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        Assert.Equal([30, 31, 32], model.RebarModifiers.Select(modifier => modifier.Id));
        var endDetail = model.FindRebarModifier(30)!;
        Assert.Equal(40, endDetail.PointListId);
        Assert.Equal(new ModelVector3D(1, 3, 5), endDetail.StoredPoints[0].Position);
        Assert.Equal([new(105, 201, 303), new(106, 202, 304)], endDetail.ModelLine);
        Assert.Equal(2, model.FindRebarModifier(31)!.StoredPoints.Count);
        Assert.Null(model.FindRebarModifier(31)!.StoredFrame);
        Assert.Empty(model.FindRebarModifier(31)!.ModelLine);
        Assert.Equal(41, model.FindRebarModifier(32)!.PointListId);
        Assert.Empty(model.FindRebarModifier(32)!.StoredPoints);
        Assert.Null(model.FindRebarModifier(33));

        using var json = JsonDocument.Parse(model.ToJson());
        var modifiers = json.RootElement.GetProperty("rebarModifiers");
        Assert.Equal(3, json.RootElement.GetProperty("counts").GetProperty("rebarModifiers").GetInt32());
        Assert.Equal(105, modifiers[0].GetProperty("modelLine")[0].GetProperty("x").GetDouble());
        Assert.False(modifiers[1].TryGetProperty("modelLine", out _));
    }

    [Fact]
    public void ReadsStoredSplitterSettingsWithoutALineAndPreservesUnresolvedIds()
    {
        var document = OpenSplitterSettings();
        var model = document.ReadModel();
        var splitter = model.FindRebarModifier(30)!;
        Assert.Equal(50, splitter.SplitterSettingsId);
        Assert.Equal(new RebarSplitterSettings(312.5, 2, 3, 148.25), splitter.StoredSplitterSettings);
        Assert.Empty(splitter.ModelLine);

        var disabledStagger = model.FindRebarModifier(31)!;
        Assert.Equal(new RebarSplitterSettings(250, 1, 0, 60), disabledStagger.StoredSplitterSettings);
        var endDetail = model.FindRebarModifier(32)!;
        Assert.Null(endDetail.SplitterSettingsId);
        Assert.Null(endDetail.StoredSplitterSettings);
        Assert.Equal(52, model.FindRebarModifier(33)!.SplitterSettingsId);
        Assert.Null(model.FindRebarModifier(33)!.StoredSplitterSettings);
        Assert.Equal(53, model.FindRebarModifier(34)!.SplitterSettingsId);
        Assert.Null(model.FindRebarModifier(34)!.StoredSplitterSettings);

        using var json = JsonDocument.Parse(model.ToJson());
        var items = json.RootElement.GetProperty("rebarModifiers");
        var settings = items[0].GetProperty("splitterSettings");
        Assert.Equal(50, items[0].GetProperty("splitterSettingsId").GetInt32());
        Assert.Equal(312.5, settings.GetProperty("lapLength").GetDouble());
        Assert.Equal(2, settings.GetProperty("lapSideCode").GetInt32());
        Assert.Equal(3, settings.GetProperty("staggerTypeCode").GetInt32());
        Assert.Equal(148.25, settings.GetProperty("staggerOffset").GetDouble());
        Assert.False(items[3].TryGetProperty("splitterSettings", out _));
    }

    [Theory]
    [InlineData(8)]
    [InlineData(32)]
    public void ReportsANonFiniteSplitterSettingAtItsStoredOffset(int offset)
    {
        var document = OpenSplitterSettings(offset);
        TableRow row = document.ReadTables().Single(section => section.Key == 121).Rows[0];
        Assert.Equal(row.Offset + 1 + offset, Assert.Throws<InvalidDataException>(() => document.ReadModel()).Offset);
    }

    [Fact]
    public void ReadsEndDetailHookValuesAndPreservesAnUnresolvedBlockReference()
    {
        var model = OpenEndDetailHookSettings().ReadModel();
        var detail = model.FindRebarModifier(30)!;
        Assert.Equal(50, detail.EndDetailHookSettingsId);
        Assert.True(detail.HasSupportedHookLayout);
        Assert.Equal(new RebarEndDetailHookSettings(-95.5, 18.25, 50.75, null), detail.StoredEndDetailHookSettings);
        Assert.Empty(detail.ModelLine);

        Assert.Equal(new RebarEndDetailHookSettings(null, 0, 0, 10), model.FindRebarModifier(31)!.StoredEndDetailHookSettings);
        Assert.False(model.FindRebarModifier(31)!.HasSupportedHookLayout);
        Assert.Equal(52, model.FindRebarModifier(32)!.EndDetailHookSettingsId);
        Assert.Null(model.FindRebarModifier(32)!.StoredEndDetailHookSettings);
        Assert.Equal(53, model.FindRebarModifier(33)!.EndDetailHookSettingsId);
        Assert.Null(model.FindRebarModifier(33)!.StoredEndDetailHookSettings);
        Assert.Null(model.FindRebarModifier(34)!.EndDetailHookSettingsId);

        using var json = JsonDocument.Parse(model.ToJson());
        var modifiers = json.RootElement.GetProperty("rebarModifiers");
        Assert.Equal(50, modifiers[0].GetProperty("endDetailHookSettingsId").GetInt32());
        var hook = modifiers[0].GetProperty("endDetailHookSettings");
        Assert.Equal(-95.5, hook.GetProperty("angleDegrees").GetDouble());
        Assert.Equal(18.25, hook.GetProperty("innerRadius").GetDouble());
        Assert.Equal(50.75, hook.GetProperty("straightLength").GetDouble());
        Assert.False(hook.TryGetProperty("field48", out _));
        var partial = modifiers[1].GetProperty("endDetailHookSettings");
        Assert.False(partial.TryGetProperty("angleDegrees", out _));
        Assert.Equal(0, partial.GetProperty("innerRadius").GetDouble());
        Assert.Equal(10, partial.GetProperty("field48").GetDouble());
        Assert.False(modifiers[2].TryGetProperty("endDetailHookSettings", out _));
    }

    [Theory]
    [InlineData(24)]
    [InlineData(48)]
    public void ReportsANonFiniteEndDetailHookAtItsStoredOffset(int offset)
    {
        var document = OpenEndDetailHookSettings(offset);
        var block = document.ReadTables().Single(section => section.Key == 52).Rows[0];
        Assert.Equal(block.Offset + 1 + offset, Assert.Throws<InvalidDataException>(() => document.ReadModel()).Offset);
    }

    private static Db1Document OpenEndDetailHookSettings(int? invalidOffset = null)
    {
        byte[] first = Body(120, (0, 50), (8, 4));
        WriteDoubles(first, 24, -95.5, 18.25, 50.75, int.MinValue);
        if (invalidOffset is int offset) WriteDoubles(first, offset, double.NaN);
        byte[] second = Body(120, (0, 51), (8, 4));
        WriteDoubles(second, 24, int.MinValue, 0, 0, 10);

        byte[] content = Synthetic.Db1TablesPayload(
            Synthetic.Db1Section(null, 4, [1]),
            Synthetic.Db1Section(1, 72, [1],
                (4, Identity(30, 96, subtype: 1), 1, 2),
                (4, Identity(31, 96, subtype: 1), 1, 2),
                (4, Identity(32, 96, subtype: 1), 1, 2),
                (4, Identity(33, 96, subtype: 1), 1, 2),
                (4, Identity(34, 96, subtype: 3), 1, 2)),
            Synthetic.Db1Section(52, 120, [1],
                (4, first, 1, 2),
                (4, second, 1, 2),
                (4, Body(120, (0, 53), (8, 3)), 1, 2)),
            Synthetic.Db1Section(120, 72, [1],
                (4, Body(72, (0, 30), (12, 2), (16, 50), (28, 2), (60, 1), (68, 0x3FC0F)), 1, 2),
                (4, Body(72, (0, 31), (16, 51)), 1, 2),
                (4, Body(72, (0, 32), (16, 52)), 1, 2),
                (4, Body(72, (0, 33), (16, 53)), 1, 2)),
            Synthetic.Db1Section(122, 16, [1], (4, Body(16, (0, 34), (8, 50)), 1, 2)));
        using var stream = new MemoryStream(Synthetic.Gzip(content));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream));
    }

    private static Db1Document OpenSplitterSettings(int? invalidOffset = null)
    {
        byte[] first = Body(76, (0, 50), (28, 3), (40, 2));
        WriteDoubles(first, 8, 312.5);
        WriteDoubles(first, 32, 148.25);
        if (invalidOffset is int offset) WriteDoubles(first, offset, double.NaN);

        byte[] second = Body(76, (0, 51), (40, 1));
        WriteDoubles(second, 8, 250);
        WriteDoubles(second, 32, 60);
        byte[] content = Synthetic.Db1TablesPayload(
            Synthetic.Db1Section(null, 4, [1]),
            Synthetic.Db1Section(1, 72, [1],
                (4, Identity(30, 96, subtype: 3), 1, 2),
                (4, Identity(31, 96, subtype: 3), 1, 2),
                (4, Identity(32, 96, subtype: 1), 1, 2),
                (4, Identity(33, 96, subtype: 3), 1, 2),
                (4, Identity(34, 96, subtype: 3), 1, 2)),
            Synthetic.Db1Section(120, 72, [1], (4, Body(72, (0, 32), (8, 50)), 1, 2)),
            Synthetic.Db1Section(121, 76, [1],
                (4, first, 1, 2),
                (4, second, 1, 2),
                (4, Body(76, (0, 52), (40, 1)), 1, 2),
                (4, Body(76, (0, 52), (40, 2)), 1, 2),
                (12, Body(76, (0, 53), (40, 1)), 1, 2)),
            Synthetic.Db1Section(122, 16, [1],
                (4, Body(16, (0, 30), (8, 50)), 1, 2),
                (4, Body(16, (0, 31), (8, 51)), 1, 2),
                (4, Body(16, (0, 33), (8, 52)), 1, 2),
                (4, Body(16, (0, 34), (8, 53)), 1, 2)));
        using var stream = new MemoryStream(Synthetic.Gzip(content));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream));
    }

    [Theory]
    [InlineData(false, 27)]
    [InlineData(true, null)]
    public void ReadsGeneratedReinforcementGroupsAndPreservesUnresolvedMemberIds(bool unresolvedModifier, int? expectedClass)
    {
        var model = OpenGeneratedGroups(unresolvedModifier: unresolvedModifier).ReadModel();
        Assert.Equal([30, 31, 32], model.GeneratedReinforcementGroups.Select(group => group.Id));

        var group = Assert.IsType<ModelGeneratedReinforcementGroup>(model.FindObject(30));
        Assert.Same(group, model.FindGeneratedReinforcementGroup(30));
        Assert.Same(model.FindReinforcement(20), group.Source);
        Assert.Same(group, Assert.Single(group.Source!.GeneratedGroups));
        Assert.Equal(27, group.Source.Class);
        Assert.Equal(expectedClass, group.Class);
        Assert.Empty(model.FindReinforcement(21)!.GeneratedGroups);
        Assert.Equal(new ReinforcementGroupBounds(new ModelVector3D(-3, 0, 2), new ModelVector3D(8, 10, 12)),
            group.StoredBounds);

        Assert.Equal([62, 61], group.Members.Select(member => member.Id));
        var unassigned = new ModelGeneratedReinforcementMember(62, null, null) { StoredPourObjectId = 0 };
        var assigned = new ModelGeneratedReinforcementMember(61, new Guid("d43f510e-b462-4998-8366-9222914c86c3"),
            new ReinforcementNumberingRow(80, 2, 52, 17, "R")) { StoredPourObjectId = 51 };
        Assert.Equal(unassigned, group.Members[0]);
        Assert.Equal(assigned, group.Members[1]);
        Assert.Equal(assigned, model.FindGeneratedReinforcementMember(61));
        Assert.Equal(assigned, model.FindGeneratedReinforcementMember(assigned.Guid!.Value));
        Assert.Equal(unassigned, model.FindGeneratedReinforcementMember(62));
        Assert.Null(model.FindGeneratedReinforcementMember(63));
        Assert.Null(model.FindGeneratedReinforcementMember(Guid.Empty));
        Assert.Equal(51, model.FindPourObject(assigned.StoredPourObjectId!.Value)!.Id);

        var orphan = model.FindGeneratedReinforcementGroup(31)!;
        Assert.Null(orphan.Source);
        Assert.Null(orphan.StoredBounds);
        Assert.All(orphan.Members, member => Assert.Null(member.StoredPourObjectId));
        Assert.Equal(orphan.Members[0], model.FindGeneratedReinforcementMember(64));
        Assert.Null(model.FindGeneratedReinforcementMember(orphan.Members[0].Guid!.Value));
        Assert.Null(model.FindGeneratedReinforcementGroup(32)!.Source);
        Assert.Null(model.FindGeneratedReinforcementGroup(33));
        Assert.IsType<ModelObject>(model.FindObject(34));

        using var json = JsonDocument.Parse(model.ToJson());
        var root = json.RootElement;
        Assert.Equal(3, root.GetProperty("counts").GetProperty("generatedReinforcementGroups").GetInt32());
        var groups = root.GetProperty("generatedReinforcementGroups");
        Assert.Equal(20, groups[0].GetProperty("sourceId").GetInt32());
        Assert.Equal(expectedClass, groups[0].TryGetProperty("class", out var classValue) ? classValue.GetInt32() : null);
        var exported = groups[0].GetProperty("members");
        Assert.Equal(0, exported[0].GetProperty("storedPourObjectId").GetInt32());
        Assert.Equal(51, exported[1].GetProperty("storedPourObjectId").GetInt32());
        Assert.Equal(assigned.Guid, exported[1].GetProperty("guid").GetGuid());
        Assert.Equal(52, exported[1].GetProperty("numbering").GetProperty("positionNumber").GetInt32());
        Assert.False(groups[1].GetProperty("members")[0].TryGetProperty("storedPourObjectId", out _));
    }

    [Theory]
    [InlineData(false, 27)]
    [InlineData(true, null)]
    public void ReadsRebarSetClassIndependentlyOfUnsupportedGeometry(bool unresolvedModifier, int? inheritedClass)
    {
        var model = OpenGeneratedGroups(unresolvedModifier: unresolvedModifier, unsupportedDefinition: true).ReadModel();
        var source = model.FindReinforcement(20)!;
        Assert.Equal(27, source.Class);
        Assert.Null(source.StoredSubtype9Definition);
        Assert.Equal(inheritedClass, model.FindGeneratedReinforcementGroup(30)!.Class);
    }

    [Fact]
    public void ReadsStoredBarOffsetsWithoutEnablingUnsupportedGeometry()
    {
        var model = OpenBarOffsets().ReadModel();
        var source = Assert.Single(model.Reinforcements);
        Assert.Equal(new ReinforcementBarOffsets(36.25, null, 0), source.StoredBarOffsets);
        Assert.Null(source.StoredSubtype9Definition);

        using var json = JsonDocument.Parse(model.ToJson());
        var offsets = json.RootElement.GetProperty("reinforcements")[0].GetProperty("storedBarOffsets");
        Assert.Equal(36.25, offsets.GetProperty("atDepth").GetDouble());
        Assert.False(offsets.TryGetProperty("start", out _));
        Assert.Equal(0, offsets.GetProperty("end").GetDouble());
    }

    [Theory]
    [InlineData(91, 3, 0, 0)]
    [InlineData(90, 2, 0, 0)]
    [InlineData(90, 3, 91, 0)]
    [InlineData(90, 3, 0, 2)]
    public void LeavesUnsupportedBarOffsetLayoutsUnresolved(int link, int count, int continuation, int otherField)
    {
        var model = OpenBarOffsets(link, count, continuation, otherField).ReadModel();
        Assert.Null(Assert.Single(model.Reinforcements).StoredBarOffsets);

        using var json = JsonDocument.Parse(model.ToJson());
        Assert.False(json.RootElement.GetProperty("reinforcements")[0].TryGetProperty("storedBarOffsets", out _));
    }

    [Fact]
    public void ReportsANonFiniteStoredBarOffsetAtItsByteOffset()
    {
        var document = OpenBarOffsets(depth: double.PositiveInfinity);
        TableRow row = Assert.Single(document.ReadTables().Single(section => section.Key == 52).Rows);
        var error = Assert.Throws<InvalidDataException>(() => document.ReadModel());
        Assert.Equal(row.Offset + 25, error.Offset);
    }

    [Fact]
    public void ReportsANonFiniteGeneratedReinforcementBoundAtItsStoredOffset()
    {
        var doc = OpenGeneratedGroups(double.NaN);
        TableRow bounds = Assert.Single(doc.ReadTables().Single(section => section.Key == 52).Rows);
        var error = Assert.Throws<InvalidDataException>(() => doc.ReadModel());
        Assert.Equal(bounds.Offset + 25, error.Offset);
        Assert.Contains("finite", error.Message);
    }

    [Fact]
    public void ReadsStoredSubtype9AssociationsIndependentlyOfTheGeometryDefinition()
    {
        var model = OpenSubtype9Associations().ReadModel();
        var source = model.FindReinforcement(20)!;
        Assert.Null(source.StoredSubtype9Definition);

        var links = Assert.IsType<ReinforcementSubtype9Associations>(source.StoredSubtype9Associations);
        Assert.Equal([23, 22, 98, 21], links.RelatedSetIds);
        Assert.Equal([10, 94], links.PartIds);
        Assert.Collection(source.RelatedRebarSets,
            set => Assert.Same(model.FindReinforcement(23), set),
            set => Assert.Same(model.FindReinforcement(21), set));
        Assert.Same(model.FindPart(10), Assert.Single(source.AssociatedRebarSetParts));
        Assert.Null(source.HostId);
        Assert.Null(model.FindObject(links.PartIds[1]));

        var emptySource = model.FindReinforcement(21)!;
        var empty = Assert.IsType<ReinforcementSubtype9Associations>(emptySource.StoredSubtype9Associations);
        Assert.Empty(empty.RelatedSetIds);
        Assert.Empty(empty.PartIds);
        Assert.Empty(emptySource.RelatedRebarSets);
        Assert.Empty(emptySource.AssociatedRebarSetParts);
        Assert.Null(model.FindReinforcement(22)!.StoredSubtype9Associations);
        Assert.Null(model.FindReinforcement(23)!.StoredSubtype9Associations);

        using var json = JsonDocument.Parse(model.ToJson());
        var written = json.RootElement.GetProperty("reinforcements").EnumerateArray()
            .ToDictionary(item => item.GetProperty("id").GetInt32());
        var associations = written[20].GetProperty("storedSubtype9Associations");
        Assert.Equal<int>([23, 22, 98, 21], associations.GetProperty("relatedSetIds").EnumerateArray().Select(id => id.GetInt32()));
        Assert.Equal<int>([10, 94], associations.GetProperty("partIds").EnumerateArray().Select(id => id.GetInt32()));
        var emptyAssociations = written[21].GetProperty("storedSubtype9Associations");
        Assert.Equal(0, emptyAssociations.GetProperty("relatedSetIds").GetArrayLength());
        Assert.Equal(0, emptyAssociations.GetProperty("partIds").GetArrayLength());
        Assert.False(written[22].TryGetProperty("storedSubtype9Associations", out _));
        Assert.False(written[23].TryGetProperty("storedSubtype9Associations", out _));
    }

    [Fact]
    public void ReportsMissingSubtype9AssociationBlocksAtTheirStoredLink()
    {
        var document = OpenSubtype9Associations(parts: 95);
        TableRow row = document.ReadTables().Single(section => section.Key == 145).Rows[0];
        var error = Assert.Throws<InvalidDataException>(() => document.ReadModel());
        Assert.Equal(row.Offset + 9, error.Offset);
        Assert.Contains("list block", error.Message);
    }

    [Fact]
    public void ReadsSubtype9AttributesAndPointListsInLinkOrder()
    {
        var model = OpenSubtype9().ReadModel();
        var definition = Assert.IsType<ModelReinforcementSubtype9Definition>(
            model.FindReinforcement(20)?.StoredSubtype9Definition);
        var attributes = Assert.IsType<ReinforcementSubtype9Attributes>(definition.Attributes);
        Assert.Equal(new ReinforcementSubtype9Attributes(70, "bar family", "unknown", "size label", "", 25.5) { Class = 27 },
            attributes);
        Assert.Equal([42, 41], definition.Elements8.Select(element => element.Id));
        Assert.All(definition.Elements8, element => Assert.Null(element.StoredSettings));
        Assert.Null(definition.Elements8[0].Points);
        var element = definition.Elements8[1];
        Assert.Equal(91, element.PointListId);
        Assert.Equal(new GeometryListPoint(new ModelVector3D(2, 3, 4), 0), Assert.Single(element.Points!));
        var second = Assert.Single(definition.Elements12);
        Assert.Equal(43, second.Id);
        Assert.Equal(92, second.PointListId);
        Assert.Equal(new GeometryListPoint(new ModelVector3D(5, 6, 7), 40), Assert.Single(second.Points!));
        var saved = Assert.IsType<ReinforcementSubtype9Settings>(second.StoredSettings);
        Assert.Equal(80, saved.Id);
        Assert.Equal(81, saved.SettingsId);
        Assert.Equal(82, saved.ValueListId);
        Assert.Equal(7, saved.Field20);
        Assert.Equal(11, saved.Field24);
        Assert.Equal([15.5, 0, -7.25], saved.Values);

        var withoutFirstList = Assert.IsType<ModelReinforcementSubtype9Definition>(
            model.FindReinforcement(21)?.StoredSubtype9Definition);
        Assert.Empty(withoutFirstList.Elements8);
        Assert.Equal(43, Assert.Single(withoutFirstList.Elements12).Id);
        Assert.Null(model.FindReinforcement(22)?.StoredSubtype9Definition);
        var source = model.FindReinforcement(20)!;
        Assert.Empty(source.ReferencePath);
        Assert.Equal("bar family", attributes.Name);
        Assert.Equal("unknown", source.Grade);
        Assert.Equal("size label", source.Size);
        Assert.Equal(27, source.Class);
        Assert.Equal(25.5, attributes.BendingRadius);
        Assert.Null(model.FindReinforcement(22)!.Size);

        using var json = JsonDocument.Parse(model.ToJson());
        var exported = json.RootElement.GetProperty("reinforcements").EnumerateArray()
            .Single(item => item.GetProperty("id").GetInt32() == 20);
        Assert.Equal("bar family", exported.GetProperty("name").GetString());
        Assert.Equal("unknown", exported.GetProperty("grade").GetString());
        Assert.Equal("size label", exported.GetProperty("size").GetString());
        Assert.Equal(27, exported.GetProperty("class").GetInt32());
        Assert.Equal(25.5, exported.GetProperty("bendingRadius").GetDouble());
    }

    [Fact]
    public void ReadsTheFaceAndGuideLinksFromARebarSetWithBarOffsets()
    {
        var model = OpenSubtype9(withBarOffsets: true).ReadModel();
        var set = model.FindReinforcement(21)!;
        Assert.Equal(new ReinforcementBarOffsets(6.5, null, 12), set.StoredBarOffsets);
        Assert.Null(set.StoredSubtype9Definition);
        var definition = Assert.IsType<ModelReinforcementSubtype9Definition>(set.BarOffsetDefinition);
        Assert.Equal(41, Assert.Single(definition.Elements8).Id);
        Assert.Equal(43, Assert.Single(definition.Elements12).Id);
    }

    [Fact]
    public void ResolvesSubtype9FrameWithoutChangingTheStoredPoints()
    {
        var model = OpenSubtype9().ReadModel();
        var definition = model.FindReinforcement(20)!.StoredSubtype9Definition!;
        var frame = Assert.IsType<ModelReinforcementFrame>(definition.StoredFrame);
        Assert.Equal(new ModelVector3D(100, 200, 300), frame.Origin);
        Assert.Equal(new ModelVector3D(0, 1, 0), frame.AxisX);
        Assert.Equal(new ModelVector3D(-1, 0, 0), frame.AxisY);
        Assert.Equal(new ModelVector3D(0, 0, 1), frame.AxisZ);
        var point = Assert.Single(definition.Elements8[1].Points!).Position;
        Assert.Equal(new ModelVector3D(2, 3, 4), point);
        Assert.Equal(new ModelVector3D(97, 202, 304), frame.ToModelPoint(point));
        Assert.Null(model.FindReinforcement(21)!.StoredSubtype9Definition!.StoredFrame);
    }

    [Fact]
    public void ReportsAnInvalidSubtype9OriginAtTheStoredCoordinate()
    {
        var document = OpenSubtype9(originX: double.NaN);
        TableRow origin = document.ReadTables().Single(section => section.Key == 3).Rows[0];
        var error = Assert.Throws<InvalidDataException>(() => document.ReadModel());
        Assert.Equal(origin.Offset + 9, error.Offset);
        Assert.Contains("finite", error.Message);
    }

    [Fact]
    public void ReadsSubtype9PointsWhenTheLinkedSettingsAreInactive()
    {
        var document = OpenSubtype9(settingsMarker: 12);
        var definition = document.ReadModel().FindReinforcement(20)!.StoredSubtype9Definition!;
        var element = Assert.Single(definition.Elements12);
        Assert.Null(element.StoredSettings);
        Assert.Single(element.Points!);
    }

    [Theory]
    [InlineData(82, "cycle")]
    [InlineData(90, "missing reinforcement point block")]
    public void ReportsMalformedSubtype9ValueListsAtTheContinuation(int continuation, string message)
    {
        var document = OpenSubtype9(valueContinuation: continuation);
        TableRow block = document.ReadTables().Single(section => section.Key == 52).Rows[1];
        var error = Assert.Throws<InvalidDataException>(() => document.ReadModel());
        Assert.Equal(block.Offset + 5, error.Offset);
        Assert.Contains(message, error.Message);
    }

    [Theory]
    [InlineData(51, 1, 42, 4, "cycle")]
    [InlineData(99, 1, 42, 4, "list block")]
    [InlineData(50, 11, 42, 8, "list count")]
    [InlineData(50, 1, 43, 20, "element")]
    public void ReportsMalformedSubtype9ListsAtTheStoredField(int next, int count, int elementId, int field,
        string message)
    {
        var document = OpenSubtype9(next, count, elementId);
        TableRow block = document.ReadTables().Single(section => section.Key == 102).Rows[1];
        var error = Assert.Throws<InvalidDataException>(() => document.ReadModel());
        Assert.Equal(block.Offset + 1 + field, error.Offset);
        Assert.Contains(message, error.Message);
    }

    [Fact]
    public void FollowsReferencePointBlocksInLinkOrderAndTransformsTheirCoordinates()
    {
        var model = OpenPath().ReadModel();
        var reinforcement = Assert.Single(model.Reinforcements);
        Assert.Equal(
            [new ModelVector3D(100, 200, 300), new ModelVector3D(100, 210, 300), new ModelVector3D(95, 210, 302)],
            reinforcement.ReferencePath);

        using JsonDocument data = JsonDocument.Parse(model.ToJson());
        JsonElement path = data.RootElement.GetProperty("reinforcements")[0].GetProperty("referencePath");
        Assert.Equal(3, path.GetArrayLength());
        Assert.Equal(95, path[2].GetProperty("x").GetDouble());
        Assert.Equal(302, path[2].GetProperty("z").GetDouble());
    }

    [Theory]
    [InlineData(50, 3, 10.0, 4, "cycle")]
    [InlineData(0, 4, 10.0, 8, "component count")]
    [InlineData(0, 3, double.NaN, 24, "finite")]
    public void ReportsMalformedReferenceBlocksAtTheStoredField(int next, int count, double lastX,
        int field, string errorText)
    {
        var document = OpenPath(next, count, lastX);
        TableRow second = document.ReadTables().Single(section => section.Key == 52).Rows[0];
        var error = Assert.Throws<InvalidDataException>(() => document.ReadModel());
        Assert.Equal(second.Offset + 1 + field, error.Offset);
        Assert.Contains(errorText, error.Message);
    }

    [Theory]
    [InlineData(2, 2, 2, 6)]
    [InlineData(3, 3, 3, null)]
    [InlineData(2, 3, null, null)]
    public void ReadsGroupDistributionAndInterpretsExplicitCountMode(int firstCode, int secondCode,
        int? expectedCode, int? expectedCount)
    {
        var model = OpenDistribution(firstCode, secondCode, [6]).ReadModel();
        var group = Assert.Single(model.Reinforcements);
        var distribution = Assert.IsType<ReinforcementDistribution>(group.Distribution);
        Assert.Equal(expectedCode, distribution.SpacingModeCode);
        Assert.Equal(expectedCount, distribution.RequestedBarCount);
        Assert.Equal([6d], distribution.SpacingValues);
        Assert.Equal([new ModelVector3D(-1, 0, 0), new ModelVector3D(2, 3, 0), default, default],
            distribution.PlacementPoints);

        using JsonDocument data = JsonDocument.Parse(model.ToJson());
        JsonElement json = data.RootElement.GetProperty("reinforcements")[0].GetProperty("distribution");
        Assert.Equal(4, json.GetProperty("placementPoints").GetArrayLength());
        Assert.Equal(expectedCount is not null, json.TryGetProperty("requestedBarCount", out _));
    }

    [Theory]
    [InlineData(2, new double[] { 2 }, 0, 2)]
    [InlineData(3, new double[] { 250, 0, 0 }, 0, 4)]
    [InlineData(3, new double[] { 200, 0, 0 }, 0, 4)]
    [InlineData(3, new double[] { 250, 0, 0 }, 4, null)]
    [InlineData(3, new double[] { 250, 0 }, 0, null)]
    [InlineData(3, new double[] { 250, 0, 9 }, 0, null)]
    [InlineData(2, new double[] { 1 }, 0, 1)]
    public void ResolvesOnlyConfirmedStraightReinforcementGroups(int mode, double[] spacing, double extraPlacement,
        int? expectedCount)
    {
        using var stream = new MemoryStream(Synthetic.StraightReinforcementGroupDb1(mode, spacing, extraPlacement));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        var bar = Assert.Single(model.Reinforcements);

        Assert.Equal([default(ModelVector3D), new ModelVector3D(0, 2000, 0)], bar.ReferencePath);
        Assert.Equal(expectedCount, bar.StraightGroup?.BarCount);
        using JsonDocument data = JsonDocument.Parse(model.ToJson());
        Assert.Equal(expectedCount.HasValue,
            data.RootElement.GetProperty("reinforcements")[0].TryGetProperty("straightGroup", out var saved));
        if (bar.StraightGroup is not { } group) return;

        Assert.Equal(default, group.GetOffset(0));
        if (group.BarCount > 1)
            Assert.Equal(-600d / (group.BarCount - 1), group.GetOffset(1).X);
        Assert.Equal(group.BarCount > 1 ? new ModelVector3D(-600, 0, 0) : default, group.LastOffset);
        Assert.Equal(group.LastOffset, group.GetOffset(group.BarCount - 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => group.GetOffset(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => group.GetOffset(group.BarCount));
        Assert.Equal(group.BarCount, saved.GetProperty("barCount").GetInt32());
        Assert.Equal(group.LastOffset.X, saved.GetProperty("lastOffset").GetProperty("x").GetDouble());
    }

    [Theory]
    [InlineData(37.5, -37.5, 37.5, -37.5)]
    [InlineData(37.5, -40, 0, -77.5)]
    [InlineData(0, -75, 0, -75)]
    public void ResolvesBothStationsOfACenteredStraightPair(double first, double last, double expectedFirst, double expectedLast)
    {
        using var stream = new MemoryStream(Synthetic.StraightReinforcementGroupDb1(2, [2],
            localZStations: (first, last)));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        var bar = Assert.Single(model.Reinforcements);
        var group = Assert.IsType<ModelStraightReinforcementGroup>(bar.StraightGroup);

        Assert.Equal([default(ModelVector3D), new ModelVector3D(0, 2000, 0)], bar.ReferencePath);
        Assert.Equal(2, group.BarCount);
        Assert.Equal(new ModelVector3D(0, 0, expectedFirst), group.GetOffset(0));
        Assert.Equal(new ModelVector3D(0, 0, expectedLast), group.GetOffset(1));

        using var json = JsonDocument.Parse(model.ToJson());
        var placement = json.RootElement.GetProperty("reinforcements")[0].GetProperty("straightGroup");
        Assert.Equal(expectedLast, placement.GetProperty("lastOffset").GetProperty("z").GetDouble());
        Assert.Equal(expectedFirst != 0, placement.TryGetProperty("firstOffset", out var firstOffset));
        if (expectedFirst != 0)
            Assert.Equal(expectedFirst, firstOffset.GetProperty("z").GetDouble());
    }

    [Theory]
    [InlineData(12.4, 0, 125, 1)]
    [InlineData(12.5, 0, 125, 2)]
    [InlineData(619.99, 0, 200, 4)]
    [InlineData(620, 0, 200, 5)]
    [InlineData(600, 160, 200, 5)]
    public void UsesTheFullTranslationAndTargetRemainderForStraightGroups(double across, double axial, double target, int count)
    {
        using var stream = new MemoryStream(Synthetic.StraightReinforcementGroupDb1(3, [target, 0, 0, 0],
            uniformSpan: across, axialShift: axial));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        var group = Assert.IsType<ModelStraightReinforcementGroup>(Assert.Single(model.Reinforcements).StraightGroup);
        Assert.Equal(count, group.BarCount);
        Assert.Equal(default, group.GetOffset(0));
        var last = group.GetOffset(count - 1);
        Assert.Equal(count == 1 ? 0 : -across, last.X, 9);
        Assert.Equal(count == 1 ? 0 : axial, last.Y, 9);
        Assert.Equal(0, last.Z);
    }

    [Fact]
    public void ResolvesNonuniformExactIntervalsFromAnAxiallyOffsetStart()
    {
        using var stream = new MemoryStream(Synthetic.StraightReinforcementGroupDb1(1, [100, 250, 150], 75));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        var bar = Assert.Single(model.Reinforcements);

        var offsets = bar.ExactSpacingOffsets;
        Assert.Equal([-75d, -175, -425, -575], offsets.Select(p => p.Z));
        Assert.All(offsets, p => Assert.Equal(new ModelVector3D(0, 0, p.Z), p));
        var group = Assert.IsType<ModelStraightReinforcementGroup>(bar.StraightGroup);
        Assert.Equal(offsets, Enumerable.Range(0, group.BarCount).Select(group.GetOffset));
        Assert.Equal(offsets[^1], group.LastOffset);

        using JsonDocument data = JsonDocument.Parse(model.ToJson());
        var record = data.RootElement.GetProperty("reinforcements")[0];
        Assert.Equal([-75d, -175, -425, -575],
            record.GetProperty("exactSpacingOffsets").EnumerateArray().Select(p => p.GetProperty("z").GetDouble()));
        Assert.Equal(-575d, record.GetProperty("straightGroup").GetProperty("lastOffset").GetProperty("z").GetDouble());
    }

    [Theory]
    [InlineData(new double[] { 100, 0, 300 }, 75, 75)]
    [InlineData(new double[] { 100, -1, 300 }, 75, 75)]
    [InlineData(new double[] { 100, 200, 300 }, 75, 80)]
    public void LeavesUnconfirmedExactSpacingOffsetsUnresolved(double[] gaps, double first, double last)
    {
        using var stream = new MemoryStream(Synthetic.StraightReinforcementGroupDb1(1, gaps, first, last));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        var bar = Assert.Single(model.Reinforcements);
        Assert.Empty(bar.ExactSpacingOffsets);
        Assert.Null(bar.StraightGroup);
    }

    [Fact]
    public void PreservesSpacingValuesAndZeroEntriesAcrossBlocks()
    {
        var model = OpenDistribution(1, 1, [150, 0, 200]).ReadModel();
        var distribution = Assert.IsType<ReinforcementDistribution>(Assert.Single(model.Reinforcements).Distribution);
        Assert.Equal([150d, 0d, 200d], distribution.SpacingValues);
        Assert.Null(distribution.RequestedBarCount);
    }

    [Fact]
    public void ReportsNonFiniteSpacingAtTheStoredValue()
    {
        var document = OpenDistribution(3, 3, [double.PositiveInfinity]);
        TableRow spacing = document.ReadTables().Single(section => section.Key == 52).Rows[1];
        var error = Assert.Throws<InvalidDataException>(() => document.ReadModel());
        Assert.Equal(spacing.Offset + 1 + 24, error.Offset);
        Assert.Contains("finite", error.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolvesGradeAndSizeAndRequiresNeutralEndsForAStraightBar(bool withHook)
    {
        using var stream = new MemoryStream(Synthetic.StraightReinforcementDb1(withHook));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        var bar = Assert.Single(model.Reinforcements);
        Assert.Equal("GRADE", bar.Grade);
        Assert.Equal("SIZE", bar.Size);
        Assert.Equal(16, bar.Class);
        Assert.Equal(!withHook, bar.IsStraightBar);
        Assert.Equal([12d], bar.BendRadii);
        ReinforcementHook expectedHook = withHook ? new(-90, 15, 28) : default;
        Assert.Equal([expectedHook, default], bar.Hooks);
        Assert.Equal([default(ModelVector3D), new ModelVector3D(2000, 0, 0)], bar.ReferencePath);

        using JsonDocument data = JsonDocument.Parse(model.ToJson());
        var json = data.RootElement.GetProperty("reinforcements")[0];
        Assert.Equal("GRADE", json.GetProperty("grade").GetString());
        Assert.Equal("SIZE", json.GetProperty("size").GetString());
        Assert.Equal(16, json.GetProperty("class").GetInt32());
        Assert.Equal(!withHook, json.TryGetProperty("isStraightBar", out _));
        Assert.Equal(12, json.GetProperty("bendRadii")[0].GetDouble());
        JsonElement hook = json.GetProperty("hooks")[0];
        Assert.Equal(expectedHook.AngleDegrees, hook.GetProperty("angleDegrees").GetDouble());
        Assert.Equal(expectedHook.InnerRadius, hook.GetProperty("innerRadius").GetDouble());
        Assert.Equal(expectedHook.StraightLength, hook.GetProperty("straightLength").GetDouble());
        Assert.Equal(0, json.GetProperty("hooks")[1].GetProperty("angleDegrees").GetDouble());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolvesOneNativeBarShapeWithItsCatalogDiameterAndTranslations(bool group)
    {
        using var stream = new MemoryStream(group ? Synthetic.ElbowReinforcementDb1(true) : Synthetic.StraightReinforcementDb1());
        var bar = Assert.Single(Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel().Reinforcements);
        using var source = new MemoryStream("TEST GRADE SIZE U 16 20"u8.ToArray());
        var catalog = ReinforcementCatalog.Read(source);

        Assert.Null(bar.ResolveBarGeometry(null));
        var shape = Assert.IsType<ModelReinforcementBarGeometry>(bar.ResolveBarGeometry(catalog));
        Assert.Equal("GRADE", shape.Grade);
        Assert.Equal("SIZE", shape.Size);
        Assert.Equal(20, shape.ActualDiameter);
        Assert.Equal(bar.ReferencePath[0], shape.Path.Vertices[0]);
        Assert.Equal(bar.ReferencePath[^1], shape.Path.Vertices[^1]);
        if (group)
        {
            Assert.Equal(25, Assert.Single(shape.Path.Arcs).Radius);
            Assert.Same(bar.GroupPlacement, shape.Placement);
            Assert.Equal(4, shape.Placement!.BarCount);
        }
        else
        {
            Assert.Empty(shape.Path.Arcs);
            Assert.Null(shape.Placement);
            Assert.Equal(bar.ReferencePath, shape.Path.Vertices);
        }

        using var conflict = new MemoryStream("TEST GRADE SIZE U 16 20\nTEST GRADE SIZE V 16 21"u8.ToArray());
        Assert.Null(bar.ResolveBarGeometry(ReinforcementCatalog.Read(conflict)));
        bar.PlaneOperations = [new(new(1, 12, bar.Id, bar.Id, "", 0), bar, bar, default, default, new(1, 0, 0))];
        Assert.Null(bar.ResolveBarGeometry(catalog));
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    public void ReconstructsAnElbowFromItsInternalRadiusAndReferenceLegs(bool group, int mode)
    {
        using var stream = new MemoryStream(Synthetic.ElbowReinforcementDb1(group, groupMode: mode));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        var reinforcement = Assert.Single(model.Reinforcements);
        var path = Assert.IsType<ModelReinforcementPath>(reinforcement.GetBentPath(20));

        Assert.Equal(reinforcement.ReferencePath[0], path.Vertices[0]);
        Assert.Equal(reinforcement.ReferencePath[^1], path.Vertices[^1]);
        var bend = Assert.Single(path.Arcs);
        Assert.Equal(25, bend.Radius);
        Assert.Equal(Math.PI / 2, bend.SweepRadians);
        Assert.Equal(group ? new(-25, 215, 0) : new(215, 25, 0), bend.Center);
        Assert.Equal(group ? new(0, 215, 0) : new(215, 0, 0), path.Vertices[1]);
        Assert.Equal(group ? new(-25, 240, 0) : new(240, 25, 0), path.Vertices[2]);
        Assert.Equal(group && mode == 1 ? 4 : 0, reinforcement.ExactSpacingOffsets.Count);
        Assert.Null(reinforcement.StraightGroup);
        if (!group)
        {
            Assert.Null(reinforcement.GroupPlacement);
            return;
        }

        var layout = Assert.IsType<ModelReinforcementGroupPlacement>(reinforcement.GroupPlacement);
        Assert.Equal(mode == 1 ? 4 : 2, layout.BarCount);
        Assert.Equal(mode == 1 ? -575 : -600, layout.LastOffset.Z);

        using JsonDocument data = JsonDocument.Parse(model.ToJson());
        var record = data.RootElement.GetProperty("reinforcements")[0];
        Assert.Equal(mode == 2, record.TryGetProperty("groupPlacement", out var placement));
        if (mode == 2)
        {
            Assert.Equal(2, placement.GetProperty("barCount").GetInt32());
            Assert.Equal(-600, placement.GetProperty("lastOffset").GetProperty("z").GetDouble());
        }
    }

    [Theory]
    [InlineData(20, 6)]
    [InlineData(45, 5)]
    [InlineData(295, 1)]
    [InlineData(300, 0)]
    public void ReconstructsCoveredElbowsAndDistributesThemAcrossTheInsetSpan(double sideCover, int count)
    {
        using var stream = new MemoryStream(Synthetic.CoveredElbowReinforcementGroupDb1(sideCover));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        var reinforcement = Assert.Single(model.Reinforcements);
        var path = reinforcement.GetBentPath(20);
        if (count == 0)
        {
            Assert.Null(reinforcement.GroupPlacement);
            Assert.Null(path);
            return;
        }

        var placement = Assert.IsType<ModelReinforcementGroupPlacement>(reinforcement.GroupPlacement);
        Assert.Equal(count, placement.BarCount);
        Assert.Equal(new ModelVector3D(0, 0, -sideCover), placement.GetOffset(0));
        Assert.Equal(new ModelVector3D(0, 0, count == 1 ? -sideCover : -600 + sideCover), placement.LastOffset);
        if (count > 2)
            Assert.Equal(-sideCover - (600 - 2 * sideCover) / (count - 1), placement.GetOffset(1).Z, 9);

        var covered = Assert.IsType<ModelReinforcementPath>(path);
        Assert.Equal([new(-25, 10, 0), new(-25, 180, 0), new(-50, 205, 0), new(-155, 205, 0)], covered.Vertices);
        var arc = Assert.Single(covered.Arcs);
        Assert.Equal(new ModelVector3D(-50, 180, 0), arc.Center);
        Assert.Equal(25, arc.Radius);
        Assert.Equal(default, reinforcement.ReferencePath[0]);

        using JsonDocument data = JsonDocument.Parse(model.ToJson());
        var json = data.RootElement.GetProperty("reinforcements")[0].GetProperty("groupPlacement");
        Assert.Equal(-sideCover, json.GetProperty("firstOffset").GetProperty("z").GetDouble());
        if (count > 2)
        {
            var firstInterior = json.GetProperty("firstInteriorOffset").GetProperty("z").GetDouble();
            Assert.Equal(placement.GetOffset(1).Z, firstInterior);
        }
    }

    [Fact]
    public void ResolvesCoveredElbowWithNonuniformExplicitIntervals()
    {
        using var stream = new MemoryStream(Synthetic.CoveredElbowReinforcementGroupDb1(25, [100, 180, 270]));
        var bar = Assert.Single(Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel().Reinforcements);
        Assert.Equal([new(0, 0, -25), new(0, 0, -125), new(0, 0, -305), new(0, 0, -575)], bar.ExactSpacingOffsets);
        var geometry = Assert.IsType<ModelReinforcementPath>(bar.GetBentPath(20));
        Assert.Equal([new(-25, 10, 0), new(-25, 180, 0), new(-50, 205, 0), new(-155, 205, 0)], geometry.Vertices);
        Assert.Equal(bar.ExactSpacingOffsets[^1], bar.GroupPlacement!.LastOffset);
    }

    [Fact]
    public void ResolvesASingleElbowWithCoverOnItsLegsEndsAndPlane()
    {
        using var stream = new MemoryStream(Synthetic.CoveredSingleElbowReinforcementDb1());
        var bar = Assert.Single(Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel().Reinforcements);
        var path = Assert.IsType<ModelReinforcementPath>(bar.GetBentPath(20));
        Assert.Equal([new(10, 25, -20), new(180, 25, -20), new(205, 50, -20), new(205, 155, -20)], path.Vertices);
        Assert.Null(bar.GroupPlacement);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DevelopsTheBentMeshAndUsesBothCatalogDiameters(bool below)
    {
        using var stream = new MemoryStream(Synthetic.BentMeshReinforcementDb1(below));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        var bar = Assert.Single(model.Reinforcements);
        using var input = new MemoryStream(Synthetic.Ascii("CAT GRADE SIZE TIE 18 20\nCAT GRADE SECOND TIE 8 10"));
        var geometry = Assert.IsType<ModelReinforcementMeshGeometry>(bar.ResolveMeshGeometry(ReinforcementCatalog.Read(input)));
        Assert.Equal("SECOND", geometry.LongitudinalSize);
        Assert.Equal(10, geometry.LongitudinalDiameter);
        Assert.Equal(20, geometry.CrossBars.ActualDiameter);
        Assert.Equal(25, Assert.Single(geometry.CrossBars.Path.Arcs).Radius);
        var placement = Assert.IsType<ModelReinforcementGroupPlacement>(geometry.CrossBars.Placement);
        Assert.Equal(5, placement.BarCount);
        Assert.Equal(new(0, 0, 100), placement.GetOffset(0));
        Assert.Equal(new(0, 0, 500), placement.LastOffset);
        Assert.Equal(3, geometry.LongitudinalCount);
        double side = below ? 15 : -15;
        Assert.Equal(new ModelStraightReinforcementAxis(new(40, side, 0), new(40, side, 600)), geometry.GetLongitudinalAxis(0));
        Assert.Equal(240 - side, geometry.GetLongitudinalAxis(2).Start.X, 10);
        Assert.Equal(150 - Math.PI * 25 / 2, geometry.GetLongitudinalAxis(2).Start.Y, 10);
        Assert.Throws<ArgumentOutOfRangeException>(() => geometry.GetLongitudinalAxis(3));
        using var incomplete = new MemoryStream(Synthetic.Ascii("CAT GRADE SIZE TIE 18 20"));
        Assert.Null(bar.ResolveMeshGeometry(ReinforcementCatalog.Read(incomplete)));
        using var json = JsonDocument.Parse(model.ToJson());
        var mesh = json.RootElement.GetProperty("reinforcements")[0].GetProperty("meshDefinition");
        Assert.Equal(below, mesh.GetProperty("crossBarsBelow").GetBoolean());
        Assert.Equal(150, mesh.GetProperty("longitudinalSpacing").GetDouble());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OmitsTheFirstExactStation(bool empty)
    {
        using var stream = new MemoryStream(Synthetic.StraightReinforcementGroupDb1(1, empty ? [] : [70, 200], omitFirst: true));
        var bar = Assert.Single(Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel().Reinforcements);
        if (empty)
        {
            Assert.Empty(bar.ExactSpacingOffsets);
            Assert.Null(bar.GroupPlacement);
            return;
        }
        var placement = Assert.IsType<ModelReinforcementGroupPlacement>(bar.GroupPlacement);
        Assert.Equal([new(0, 0, -70), new(0, 0, -270)], bar.ExactSpacingOffsets);
        Assert.Equal(2, placement.BarCount);
        Assert.Equal(bar.ExactSpacingOffsets[0], placement.GetOffset(0));
    }

    [Fact]
    public void KeepsTheFullTranslationForASkewedCountedGroup()
    {
        using var stream = new MemoryStream(Synthetic.StraightReinforcementGroupDb1(2, [3], axialShift: 30));
        var bar = Assert.Single(Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel().Reinforcements);
        var placement = Assert.IsType<ModelReinforcementGroupPlacement>(bar.GroupPlacement);
        Assert.Equal(new ModelVector3D(-300, 15, 0), placement.GetOffset(1));
        Assert.Equal(new ModelVector3D(-600, 30, 0), placement.LastOffset);
    }

    [Fact]
    public void ReconstructsNonRightAngleBendsInACountedGroup()
    {
        using var stream = new MemoryStream(Synthetic.CountedUReinforcementGroupDb1(2, true, lastLegShift: 120));
        var bar = Assert.Single(Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel().Reinforcements);
        var path = Assert.IsType<ModelReinforcementPath>(bar.GetBentPath(20));
        Assert.Equal(2, path.Arcs.Count);
        Assert.Equal(Math.PI / 2, path.Arcs[0].SweepRadians, 12);
        Assert.Equal(Math.Acos(1 / Math.Sqrt(5)), path.Arcs[1].SweepRadians, 12);
        Assert.Equal(bar.ReferencePath[^1], path.Vertices[^1]);
    }

    [Theory]
    [InlineData(90, false)]
    [InlineData(90, true)]
    [InlineData(135, false)]
    public void ResolvesRectangularStirrupsAtExactOffsets(int angle, bool hasCover)
    {
        List<ModelVector3D> points = [new(0, 0, 35), new(0, 0, -415)];
        if (hasCover)
            points.AddRange([new(30, 30, 0), new(30, 30, 0), new(30, 30, 0), new(30, 30, 0), new(25, 25, 0)]);
        else
            points.AddRange([default, default]);
        var bar = new ModelReinforcement(default(ObjectRow) with { Id = 1, Type = 47, Subtype = 1 }, 0, null, null, null)
        {
            BendRadii = [16],
            Hooks = [new(angle, 16, 40), new(angle, 16, 40)],
            ReferencePath = [default, new(0, -420, 0), new(600, -420, 0), new(600, 0, 0), default],
            Distribution = new(1, [60, 130, 80], points),
        };
        var frame = new ModelReinforcementFrame(default, new(1, 0, 0), new(0, 1, 0), new(0, 0, 1));
        byte[] axes = new byte[52];
        BinaryPrimitives.WriteDoubleLittleEndian(axes, 1);
        BinaryPrimitives.WriteDoubleLittleEndian(axes.AsSpan(32), 1);
        var basis = new TableRow(0, 4, axes, 1, 1);
        bar.Stirrup = Assert.IsType<ReinforcementStirrup>(ReinforcementStirrup.Read(bar, frame, 1));
        bar.ExactSpacingCandidates = ReinforcementExactSpacing.Resolve(bar, basis);
        Assert.Equal([0d, -60, -190, -270], bar.ExactSpacingOffsets.Select(offset => offset.Z));
        bar.GroupPlacementCandidate = new ModelReinforcementGroupPlacement(bar.ExactSpacingCandidates);
        var path = Assert.IsType<ModelReinforcementPath>(bar.GetBentPath(10));
        Assert.Equal(angle == 90 ? 5 : 7, path.Arcs.Count);
        Assert.Equal(0, path.Vertices[0].Z);
        Assert.Equal(-11, path.Vertices[^1].Z);
        if (angle == 135)
        {
            Assert.Equal(path.Arcs[0].StartVertexIndex + 1, path.Arcs[1].StartVertexIndex);
            Assert.Equal(path.Arcs[^2].StartVertexIndex + 1, path.Arcs[^1].StartVertexIndex);
        }
        else
        {
            double cover = hasCover ? 30 : 0;
            Assert.Equal(new ModelVector3D(61 + cover, -cover, 0), path.Vertices[0]);
            Assert.Equal(new ModelVector3D(cover, -61 - cover, -11), path.Vertices[^1]);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolvesAnExactPolylineWithItsStoredElevationAndTerminalGeometry(bool spatial)
    {
        double rise = spatial ? 10 : 0;
        var first = spatial ? new ModelVector3D(0, 0, 15) : default;
        var last = spatial ? new ModelVector3D(0, 60, 95) : new(0, 0, 300);
        var bar = new ModelReinforcement(default(ObjectRow) with { Id = 1, Type = 47, Subtype = 1 }, 0, null, null, null)
        {
            BendRadii = [16],
            Hooks = [default, default],
            ReferencePath =
            [
                default, new(-300, 0, 0), new(-300, 130, 0), new(-450, 130, rise), new(-450, 0, rise), new(-100, 0, rise),
            ],
            Distribution = new(1, [100, 150], [first, last, new(0, 0, 20), new(0, 0, 20)]),
        };
        byte[] axes = new byte[52];
        BinaryPrimitives.WriteDoubleLittleEndian(axes, 1);
        BinaryPrimitives.WriteDoubleLittleEndian(axes.AsSpan(32), 1);
        bar.ExactSpacingCandidates = ReinforcementExactSpacing.Resolve(bar, new(0, 4, axes, 1, 1));
        Assert.Equal(3, bar.ExactSpacingOffsets.Count);
        Assert.Equal(spatial ? new(0, 12, 31) : new(0, 0, 20), bar.ExactSpacingOffsets[0]);
        Assert.Equal(spatial ? new(0, 162, 231) : new(0, 0, 270), bar.ExactSpacingOffsets[^1]);
        bar.PolylineReferenceNormal = new(0, 0, 1);
        bar.GroupPlacementCandidate = new ModelReinforcementGroupPlacement(bar.ExactSpacingCandidates);
        var path = Assert.IsType<ModelReinforcementPath>(bar.GetBentPath(10));
        Assert.Equal(4, path.Arcs.Count);
        Assert.Equal(default, path.Vertices[0]);
        Assert.Equal(new(-100, 0, spatial ? 10 : -11), path.Vertices[^1]);
        Assert.Equal(rise, bar.ReferencePath[^1].Z);
    }

    [Theory]
    [InlineData(false, 20, false)]
    [InlineData(false, 170, true)]
    [InlineData(true, 170, true)]
    public void LeavesElbowsWithOverlappingTangenciesOrHooksUnresolved(bool group, double armLength, bool withHook)
    {
        using var stream = new MemoryStream(Synthetic.ElbowReinforcementDb1(group, armLength, withHook));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        Assert.Null(Assert.Single(model.Reinforcements).GetBentPath(20));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(5, false)]
    public void ReconstructsPlainUFromEitherCountRepresentation(int count, bool inline)
    {
        using var stream = new MemoryStream(Synthetic.CountedUReinforcementGroupDb1(count, inline));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        var group = Assert.Single(model.Reinforcements);
        var distribution = Assert.IsType<ReinforcementDistribution>(group.Distribution);
        var placement = Assert.IsType<ModelReinforcementGroupPlacement>(group.GroupPlacement);

        Assert.Equal(inline ? [] : new double[] { count }, distribution.SpacingValues);
        Assert.Equal(count, distribution.RequestedBarCount);
        Assert.Equal(count, placement.BarCount);
        Assert.Equal(default, placement.GetOffset(0));
        Assert.Equal(count == 1 ? default : new(0, 0, -600), placement.GetOffset(count - 1));
        Assert.Null(group.StraightGroup);

        var path = Assert.IsType<ModelReinforcementPath>(group.GetBentPath(20));
        Assert.Equal(group.ReferencePath[0], path.Vertices[0]);
        Assert.Equal(group.ReferencePath[^1], path.Vertices[^1]);
        Assert.Equal([1, 3], path.Arcs.Select(a => a.StartVertexIndex));
        Assert.All(path.Arcs, a => Assert.Equal(25d, a.Radius));
    }

    [Fact]
    public void LeavesPlainUWithoutRoomForItsTwoBendsUnresolved()
    {
        using var stream = new MemoryStream(Synthetic.CountedUReinforcementGroupDb1(2, true, web: 40));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        Assert.Null(Assert.Single(model.Reinforcements).GetBentPath(20));
    }

    [Fact]
    public void ReconstructsTheNativeCenterlineOfAnOutwardHookedU()
    {
        using var stream = new MemoryStream(Synthetic.BentReinforcementDb1());
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        var bar = Assert.Single(model.Reinforcements);
        var path = Assert.IsType<ModelReinforcementPath>(bar.GetBentPath(20));

        Assert.False(bar.IsStraightBar);
        Assert.Equal(new ModelVector3D(-60, 75, 0), path.Vertices[0]);
        Assert.Equal(new ModelVector3D(160, 75, 0), path.Vertices[^1]);
        Assert.Equal([1, 3, 5, 7], path.Arcs.Select(arc => arc.StartVertexIndex));
        Assert.Equal([30d, 25, 25, 30], path.Arcs.Select(arc => arc.Radius));
        Assert.Equal([Math.PI, Math.PI / 2, Math.PI / 2, Math.PI], path.Arcs.Select(arc => arc.SweepRadians));
        Assert.Equal(new ModelVector3D(25, 215, 0), path.Arcs[1].Center);
        Assert.Null(bar.GetBentPath(double.NaN));
        Assert.Null(bar.GetBentPath(70));
    }

    [Theory]
    [InlineData(40, -180)]
    [InlineData(100, 180)]
    [InlineData(100, -90)]
    public void SkipsOverlappingBendsAndUnverifiedHookLayouts(double width, double angle)
    {
        using var stream = new MemoryStream(Synthetic.BentReinforcementDb1(width, angle));
        var model = Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();
        Assert.Null(Assert.Single(model.Reinforcements).GetBentPath(20));
    }

    [Theory]
    [InlineData(-1, 90, 6, 54, 24, "bend radius must be nonnegative")]
    [InlineData(double.PositiveInfinity, 90, 6, 54, 24, "finite")]
    [InlineData(0, 181, 6, 53, 24, "hook angle")]
    [InlineData(0, 90, 3, 53, 8, "hook block component count")]
    public void ReportsInvalidBendInputsAtTheirStoredFields(double radius, double angle, int components,
        int rowId, int field, string reason)
    {
        using var stream = new MemoryStream(Synthetic.StraightReinforcementDb1(true, radius, angle, components));
        var document = Assert.IsType<Db1Document>(TdbFile.Open(stream));
        var row = document.ReadTables().Single(section => section.Key == 52).Rows
            .Single(row => BinaryPrimitives.ReadInt32LittleEndian(row.Body.Span) == rowId);

        var error = Assert.Throws<InvalidDataException>(() => document.ReadModel());

        Assert.Equal(row.Offset + 1 + field, error.Offset);
        Assert.Contains(reason, error.Message);
    }

    [Fact]
    public void ReadsCatalogDiametersAndRequiresAgreementAcrossMatchingRows()
    {
        using var stream = new MemoryStream("""
            // synthetic catalog
            /* Catalog headings */
            /* Dimensions in millimetres
            TEST GRADE SIZE U 16 99 1
            */ TEST GRADE SIZE U 16 20.5 1
            TEST GRADE SIZE V 17 20.5 2
            TEST GRADE OTHER U 25 24 3
            TEST GRADE OTHER V 25 26 4
            """u8.ToArray());
        var catalog = ReinforcementCatalog.Read(stream);
        Assert.True(stream.CanRead);
        Assert.Equal(new ReinforcementCatalogEntry("GRADE", "SIZE", 16, 20.5), catalog.Entries[0]);
        Assert.Equal(4, catalog.Entries.Count);
        Assert.True(catalog.TryGetActualDiameter("GRADE", "SIZE", out double diameter));
        Assert.Equal(20.5, diameter);
        Assert.False(catalog.TryGetActualDiameter("GRADE", "OTHER", out _));
        Assert.False(catalog.TryGetActualDiameter("grade", "SIZE", out _));
        Assert.False(catalog.TryGetActualDiameter("GRADE", "MISSING", out _));
    }

    [Fact]
    public void ReportsAnUnterminatedCatalogComment()
    {
        using var stream = new MemoryStream("TEST GRADE SIZE U 16 20\n/* heading\n"u8.ToArray());
        var error = Assert.Throws<InvalidDataException>(() => ReinforcementCatalog.Read(stream));
        Assert.Contains("comment at line 2", error.Message);
    }

    [Theory]
    [InlineData("TEST GRADE SIZE U 16")]
    [InlineData("TEST GRADE SIZE U NaN 20")]
    [InlineData("TEST GRADE SIZE U 16 -20")]
    [InlineData("TEST GRADE SIZE U 16 1e500")]
    public void ReportsInvalidCatalogDiameterAtTheLine(string row)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("# synthetic catalog\n\n" + row));
        var error = Assert.Throws<InvalidDataException>(() => ReinforcementCatalog.Read(stream));
        Assert.Contains("line 3", error.Message);
    }

    private static Db1Document OpenGeneratedGroups(double minimumX = -3, bool unresolvedModifier = false,
        bool unsupportedDefinition = false)
    {
        Guid groupGuid = new("ae29f753-7d48-451f-8985-537c52defc76");
        Guid memberGuid = new("d43f510e-b462-4998-8366-9222914c86c3");
        byte[] member = Body(20, (0, 61));
        memberGuid.TryWriteBytes(member.AsSpan(4), bigEndian: true, out _);
        byte[] duplicateGuid1 = Body(20, (0, 64));
        Guid.Parse("46d53250-8c0d-4135-8721-13b88aa2aedb").TryWriteBytes(duplicateGuid1.AsSpan(4),
            bigEndian: true, out _);
        byte[] duplicateGuid2 = (byte[])duplicateGuid1.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(duplicateGuid2, 65);
        byte[] points = Body(120, (0, 90), (8, 6));
        WriteDoubles(points, 24, minimumX, 0, 2, 8, 10, 12);
        byte[] bounds = Body(48, (0, 30), (44, 90));
        Encoding.ASCII.GetBytes(groupGuid.ToString("D")).CopyTo(bounds, 4);
        byte[] mismatchedBounds = (byte[])bounds.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(mismatchedBounds, 31);

        byte[] data = Synthetic.Db1TablesPayload(
            Synthetic.Db1Section(null, 4, [1]),
            Synthetic.Db1Section(1, 72, [1],
                (4, Identity(20, 47, subtype: 9), 1, 2),
                (4, Identity(21, 47, subtype: 9), 1, 2),
                (4, Identity(22, 47), 1, 2),
                (4, Identity(30, 10247, parent: 22, guid: groupGuid), 1, 2),
                (4, Identity(31, 10247, guid: memberGuid), 1, 2),
                (4, Identity(32, 10247), 1, 2),
                (12, Identity(33, 10247), 1, 2),
                (4, Identity(34, 10247, subtype: 1), 1, 2),
                (4, Identity(51, 90), 1, 2),
                (4, Identity(76, 96, subtype: 2), 1, 2)),
            Synthetic.Db1Section(16, 60, [1],
                (4, Relation(100, 60005, 20, 30), 1, 2),
                (4, Relation(101, 60005, 20, 30), 1, 2),
                (12, Relation(102, 60005, 21, 30), 1, 2),
                (4, Relation(103, 60005, 22, 30), 1, 2),
                (4, Relation(104, 60005, 20, 32), 1, 2),
                (4, Relation(105, 60005, 21, 32), 1, 2),
                (4, Relation(106, 60003, 30, 62), 1, 2),
                (12, Relation(107, 60003, 30, 63), 1, 2),
                (4, Relation(108, 60003, 30, 61), 1, 2),
                (4, Relation(109, 60003, 30, 62), 1, 2),
                (4, Relation(110, 60003, 31, 64), 1, 2),
                (4, Relation(111, 60003, 31, 65), 1, 2),
                (4, Relation(112, 99, 61, 51), 1, 2),
                (4, Relation(113, 99, 61, 51), 1, 2),
                (12, Relation(114, 99, 61, 52), 1, 2),
                (4, Relation(115, 99, 62, 0), 1, 2),
                (4, Relation(116, 99, 65, 0), 1, 2),
                (4, Relation(117, 99, 65, 51), 1, 2),
                (unresolvedModifier ? (byte)4 : (byte)12, Relation(118, 96, 20, 76), 1, 2)),
            Synthetic.Db1Section(52, 120, [1], (4, points, 1, 2)),
            Synthetic.Db1Section(96, 44, [1], (4, Numbering(80, "R"), 1, 2)),
            Synthetic.Db1Section(105, 12, [1], (4, Body(12, (0, 61), (4, 77), (8, 80)), 1, 2)),
            Synthetic.Db1Section(113, 36, [1],
                (4, Body(36, (0, 20), (4, 70), (16, unsupportedDefinition ? 17 : 0)), 1, 2)),
            Synthetic.Db1Section(114, 58, [1], (4, Body(58, (0, 70), (4, 27)), 1, 2)),
            Synthetic.Db1Section(131, 20, [1],
                (4, member, 1, 2), (4, duplicateGuid1, 1, 2), (4, duplicateGuid2, 1, 2)),
            Synthetic.Db1Section(136, 48, [1], (4, bounds, 1, 2), (4, mismatchedBounds, 1, 2)));
        using var stream = new MemoryStream(Synthetic.Gzip(data));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream));

        static byte[] Relation(int id, int kind, int first, int second) =>
            Body(60, (0, id), (4, kind), (8, first), (12, second));
    }

    private static Db1Document OpenBarOffsets(int link = 90, int count = 3, int continuation = 0,
        int otherField = 0, double depth = 36.25)
    {
        byte[] values = Body(120, (0, 90), (4, continuation), (8, count));
        WriteDoubles(values, 24, depth, int.MinValue, 0);
        byte[] data = Synthetic.Db1TablesPayload(
            Synthetic.Db1Section(null, 4, [1]),
            Synthetic.Db1Section(1, 72, [1], (4, Identity(20, 47, subtype: 9), 1, 2)),
            Synthetic.Db1Section(52, 120, [1], (4, values, 1, 2)),
            Synthetic.Db1Section(113, 36, [1],
                (4, Body(36, (0, 20), (24, link), (32, otherField)), 1, 2)));
        using var stream = new MemoryStream(Synthetic.Gzip(data));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream));
    }

    private static Db1Document OpenSubtype9Associations(int parts = 54)
    {
        byte[] data = Synthetic.Db1TablesPayload(
            Synthetic.Db1Section(null, 4, [1]),
            Synthetic.Db1Section(1, 72, [1],
                (4, Identity(10, 2), 1, 2),
                (4, Identity(20, 47, subtype: 9), 1, 2),
                (4, Identity(21, 47, subtype: 9), 1, 2),
                (4, Identity(22, 47), 1, 2),
                (4, Identity(23, 47, subtype: 9), 1, 2)),
            Synthetic.Db1Section(10, 64, [1], (4, Body(64, (0, 10)), 1, 2)),
            Synthetic.Db1Section(102, 60, [1],
                (4, Body(60, (0, 53), (8, 1), (20, 21)), 1, 2),
                (4, Body(60, (0, 52), (4, 53), (8, 3), (20, 23), (24, 22), (28, 98)), 1, 2),
                (4, Body(60, (0, 54), (8, 2), (20, 10), (24, 94)), 1, 2)),
            Synthetic.Db1Section(145, 12, [1],
                (4, Body(12, (0, 20), (4, 52), (8, parts)), 1, 2),
                (4, Body(12, (0, 21)), 1, 2),
                (4, Body(12, (0, 22), (4, 95)), 1, 2),
                (12, Body(12, (0, 23), (8, 95)), 1, 2)));
        using var stream = new MemoryStream(Synthetic.Gzip(data));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream));
    }

    private static Db1Document OpenSubtype9(int next = 50, int count = 1, int elementId = 42,
        int valueContinuation = 83, byte settingsMarker = 4, double originX = 100, bool withBarOffsets = false)
    {
        byte[] frame = Body(40, (0, 20), (4, 60));
        WriteDoubles(frame, 8, originX, 200, 300);
        byte[] axes = Body(52, (48, 60));
        WriteDoubles(axes, 0, 0, 2, 0, -4, 0, 0);
        byte[] attributes = Body(58, (0, 70), (4, 27), (8, 71), (12, 72), (16, 73), (20, 74));
        WriteDoubles(attributes, 24, 25.5);
        byte[] firstValues = Body(120, (0, 82), (4, valueContinuation), (8, 2));
        WriteDoubles(firstValues, 24, 15.5, 0);
        byte[] lastValues = Body(120, (0, 83), (8, 1));
        WriteDoubles(lastValues, 24, -7.25);
        byte[] offsets = Body(120, (0, 84), (8, 3));
        WriteDoubles(offsets, 24, 6.5, int.MinValue, 12);
        byte[] data = Synthetic.Db1TablesPayload(
            Synthetic.Db1Section(null, 4, [1]),
            Synthetic.Db1Section(1, 72, [1],
                (4, Identity(20, 47, subtype: 9), 1, 2),
                (4, Identity(21, 47, subtype: 9), 1, 2),
                (4, Identity(22, 47), 1, 2)),
            Synthetic.Db1Section(3, 40, [1], (4, frame, 1, 2)),
            Synthetic.Db1Section(36, 456, [1],
                (4, PointList(91, 0, 2, 3, 4), 1, 2),
                (4, PointList(92, 40, 5, 6, 7), 1, 2)),
            Synthetic.Db1Section(47, 52, [1], (4, axes, 1, 2)),
            Synthetic.Db1Section(50, 45, [1],
                (4, Synthetic.StringPoolChunk(71, 0, "bar family"u8), 1, 2),
                (4, Synthetic.StringPoolChunk(72, 0, "unknown"u8), 1, 2),
                (4, Synthetic.StringPoolChunk(73, 0, "size label"u8), 1, 2),
                (4, Synthetic.StringPoolChunk(74, 0, ""u8), 1, 2)),
            Synthetic.Db1Section(51, 60, [1], (4, Body(60, (0, 81), (20, 7), (24, 11)), 1, 2)),
            Synthetic.Db1Section(52, 120, [1], (4, lastValues, 1, 2), (4, firstValues, 1, 2), (4, offsets, 1, 2)),
            Synthetic.Db1Section(102, 60, [1],
                (4, Body(60, (0, 50), (8, 1), (20, 41)), 1, 2),
                (4, Body(60, (0, 51), (4, next), (8, count), (20, elementId)), 1, 2),
                (4, Body(60, (0, 52), (8, 1), (20, 43)), 1, 2)),
            Synthetic.Db1Section(113, 28, [1], (4, Body(28, (0, 20), (4, 70), (8, 51), (12, 52)), 1, 2)),
            Synthetic.Db1Section(113, 36, [1],
                (4, Body(36, (0, 21), (4, 70), (8, withBarOffsets ? 50 : 0), (12, 52),
                    (24, withBarOffsets ? 84 : 0)), 1, 2),
                (4, Body(36, (0, 22), (12, 99)), 1, 2)),
            Synthetic.Db1Section(114, 58, [1], (4, attributes, 1, 2)),
            Synthetic.Db1Section(115, 28, [1], (4, Body(28, (0, 41), (4, 91)), 1, 2)),
            Synthetic.Db1Section(115, 32, [1],
                (4, Body(32, (0, 42), (4, 99)), 1, 2),
                (12, Body(32, (0, 42), (4, 91)), 1, 2)),
            Synthetic.Db1Section(117, 32, [1], (4, Body(32, (0, 43), (4, 92), (28, 80)), 1, 2)),
            Synthetic.Db1Section(150, 12, [1], (settingsMarker, Body(12, (0, 80), (4, 81), (8, 82)), 1, 2)));
        using var stream = new MemoryStream(Synthetic.Gzip(data));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream));

        static byte[] PointList(int id, int code, double x, double y, double z)
        {
            byte[] row = Body(456, (0, id), (336, code), (340, int.MaxValue));
            WriteDoubles(row, 16, x);
            WriteDoubles(row, 96, y);
            WriteDoubles(row, 176, z);
            return row;
        }
    }

    private static Db1Document OpenDistribution(int firstCode, int secondCode, double[] values)
    {
        byte[] firstSpacing = Body(120, (0, 50), (4, values.Length > 1 ? 51 : 0), (8, 1));
        WriteDoubles(firstSpacing, 24, values[0]);
        byte[] secondSpacing = Body(120, (0, 51), (8, values.Length - 1));
        WriteDoubles(secondSpacing, 24, values[1..]);
        byte[] placement = Body(120, (0, 52), (8, 12));
        WriteDoubles(placement, 24, -1, 0, 0, 2, 3, 0);
        byte[] group = Identity(20, 47);
        BinaryPrimitives.WriteInt32LittleEndian(group.AsSpan(32), 1);

        byte[] data = Synthetic.Db1TablesPayload(
            Synthetic.Db1Section(null, 4, [1]),
            Synthetic.Db1Section(1, 72, [1], (4, group, 1, 2)),
            Synthetic.Db1Section(51, 60, [1], (4, Body(60, (0, 80), (20, firstCode), (24, secondCode)), 1, 2)),
            Synthetic.Db1Section(52, 120, [1], (4, placement, 1, 2), (4, firstSpacing, 1, 2), (4, secondSpacing, 1, 2)),
            Synthetic.Db1Section(53, 56, [1], (4, Body(56, (0, 20), (4, 70), (24, 50), (28, 52)), 1, 2)),
            Synthetic.Db1Section(54, 32, [1], (4, Body(32, (0, 70), (4, 80)), 1, 2)));
        using var stream = new MemoryStream(Synthetic.Gzip(data));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream));
    }

    private static Db1Document OpenPath(int next = 0, int count = 3, double lastX = 10)
    {
        byte[] coordinates = Body(40, (0, 20), (4, 60));
        WriteDoubles(coordinates, 8, 100, 200, 300);
        byte[] axes = Body(52, (48, 60));
        WriteDoubles(axes, 0, 0, 2, 0, -4, 0, 0);
        byte[] first = Body(120, (0, 50), (4, 51), (8, 6));
        WriteDoubles(first, 24, 0, 0, 0, 10, 0, 0);
        byte[] second = Body(120, (0, 51), (4, next), (8, count));
        WriteDoubles(second, 24, lastX, 5, 2);
        byte[] data = Synthetic.Db1TablesPayload(
            Synthetic.Db1Section(null, 4, [1]),
            Synthetic.Db1Section(1, 72, [1], (4, Identity(20, 47), 1, 2)),
            Synthetic.Db1Section(3, 40, [1], (4, coordinates, 1, 2)),
            Synthetic.Db1Section(47, 52, [1], (4, axes, 1, 2)),
            Synthetic.Db1Section(52, 120, [1], (4, second, 1, 2), (4, first, 1, 2)),
            Synthetic.Db1Section(53, 56, [1], (4, Body(56, (0, 20), (16, 50)), 1, 2)));
        using var stream = new MemoryStream(Synthetic.Gzip(data));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream));
    }

    private static void WriteDoubles(byte[] body, int offset, params double[] values)
    {
        foreach (double value in values)
        {
            BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(offset), value);
            offset += sizeof(double);
        }
    }

    private static byte[] Identity(int id, int kind, int parent = 0, Guid guid = default, int subtype = 0)
    {
        byte[] row = Body(72, (0, id), (4, parent), (28, kind), (32, subtype));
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
