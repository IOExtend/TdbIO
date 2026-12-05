using System.Text.Json;
using TdbIO.Internal;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class ModelPlaneOperationTests
{
    [Fact]
    public void ResolvesFittingsAndPlaneCutsForPartsAndOtherObjectsInFileOrder()
    {
        var doc = Open(
            Section(1, Identity(1, 2), Identity(2, 47, 9), Identity(3, 9, 2), Identity(4, 12),
                Identity(5, 12), Identity(6, 12), Identity(7, 11), Identity(8, 12), Identity(11, 12)),
            Section(10, Concat(Le32(1), new byte[60])),
            Db1Section(3, 40, [1],
                (4, CoordinateSystem(3, 30), 1, 2), (4, CoordinateSystem(4, 40), 1, 2),
                (12, CoordinateSystem(5, 40), 1, 2), (4, CoordinateSystem(6, 40), 1, 2),
                (4, CoordinateSystem(6, 40), 1, 2), (4, CoordinateSystem(8, 80), 1, 2),
                (4, CoordinateSystem(11, 40), 1, 2)),
            Section(47, Axes(30, new(2, 0, 0), new(1, 3, 0)), Axes(40, new(0, 1, 0), new(0, 1, 4)),
                Axes(80, new(1, 0, 0), new(0, 1, 0)), Axes(80, new(1, 0, 0), new(0, 1, 0))),
            Db1Section(16, 60, [1],
                (4, Relation(21, 9, 1, 3), 1, 2), (4, Relation(22, 12, 2, 11), 1, 2),
                (4, Relation(23, 12, 1, 4), 1, 2), (12, Relation(24, 12, 1, 4), 1, 2),
                (4, Relation(25, 12, 1, 5), 1, 2), (4, Relation(26, 12, 1, 6), 1, 2),
                (4, Relation(27, 12, 1, 7), 1, 2), (4, Relation(28, 12, 1, 8), 1, 2),
                (4, Relation(29, 12, 99, 4), 1, 2)));
        var model = doc.ReadModel();
        Assert.Equal([21, 22, 23], model.PlaneOperations.Select(operation => operation.Relation.Id));
        var part = Assert.Single(model.Parts);
        Assert.Equal([model.PlaneOperations[0], model.PlaneOperations[2]], part.PlaneOperations);
        var reinforcement = Assert.IsType<ModelReinforcement>(model.FindObject(2));
        Assert.Same(model.PlaneOperations[1], Assert.Single(reinforcement.PlaneOperations));

        var fitting = model.PlaneOperations[0];
        Assert.True(fitting.IsFitting);
        Assert.Same(part, fitting.Target);
        Assert.Same(model.FindObject(3), fitting.Operand);
        Assert.Equal(2, fitting.Operand.Subtype);
        Assert.Equal(new ModelVector3D(17, 20, 30), fitting.Origin);
        Assert.Equal(new ModelVector3D(0, 0, 1), fitting.Normal);
        Assert.Equal(new ModelVector3D(1, 3, 0), fitting.Axes.SecondDirection);
        Assert.Equal(50, fitting.CoordinateSystem.Length);
        Assert.False(model.PlaneOperations[2].IsFitting);
        Assert.Equal(new ModelVector3D(1, 0, 0), model.PlaneOperations[2].Normal);

        using var json = JsonDocument.Parse(model.ToJson());
        JsonElement planes = json.RootElement.GetProperty("planeOperations");
        Assert.Equal(3, planes.GetArrayLength());
        Assert.Equal(12, planes[1].GetProperty("typeCode").GetInt32());
        Assert.Equal(2, planes[1].GetProperty("targetId").GetInt32());
        Assert.Equal(11, planes[1].GetProperty("operandId").GetInt32());
        Assert.Equal(1, planes[1].GetProperty("normal").GetProperty("x").GetDouble());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolvesStraightPartFittingsByRelationshipCreationTime(bool newestStoredFirst)
    {
        var earlier = ((byte)4, Relation(92, 9, 1, 2), 100, 300);
        var later = ((byte)4, Relation(91, 9, 1, 3), 200, 200);
        var end = ((byte)4, Relation(93, 9, 1, 4), 150, 150);
        var doc = Open(
            Section(1, Identity(1, 2), Identity(2, 9), Identity(3, 9), Identity(4, 9)),
            Section(10, Concat(Le32(1), new byte[8], Le32(10), Le32(11), Le32(0), Le32(71), new byte[28], Double(1000))),
            Section(13, Concat(Le32(10), new byte[28]), Concat(Le32(11), Le32(0), Double(1000), new byte[16])),
            Section(3, CoordinateSystem(2, 72, 30), CoordinateSystem(3, 72, -60), CoordinateSystem(4, 72, 940)),
            Section(47, Axes(71, new(1, 0, 0), new(0, 1, 0)), Axes(72, new(0, 1, 0), new(0, 0, 1))),
            Db1Section(16, 60, [1], newestStoredFirst ? later : earlier, end, newestStoredFirst ? earlier : later));

        var part = Assert.Single(doc.ReadModel().Parts);
        var fittings = Assert.IsType<ModelEndFittings>(part.ResolveEndFittings());
        Assert.Equal(-60, fittings.Start!.Origin.X);
        Assert.Equal(940, fittings.End!.Origin.X);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RejectsMalformedLinkedGeometryAtItsRow(bool nonFinite)
    {
        var doc = Open(
            Section(1, Identity(1, 2), Identity(2, 12)),
            Section(3, CoordinateSystem(2, 30, nonFinite ? double.NaN : 17)),
            Section(47, Axes(30, new(1, 0, 0), nonFinite ? new(0, 1, 0) : new(2, 0, 0))),
            Section(16, Relation(21, 12, 1, 2)));
        long offset = Assert.Single(doc.ReadTables().Single(section => section.Key == (nonFinite ? 3 : 47)).Rows).Offset;
        var error = Assert.Throws<InvalidDataException>(() => doc.ReadModel());
        Assert.Equal(offset + (nonFinite ? 9 : 1), error.Data[FormatError.OffsetKey]);
    }

    private static Db1Document Open(params byte[][] sections)
    {
        using var stream = new MemoryStream(Gzip(Db1TablesPayload([Db1Section(null, 4, [1]), .. sections])));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream));
    }

    private static byte[] Section(int key, params byte[][] bodies) =>
        Db1Section(key, bodies[0].Length, [1], bodies.Select(body => ((byte)4, body, 1, 2)).ToArray());

    private static byte[] Identity(int id, int type, int subtype = 0) =>
        Concat(Le32(id), new byte[24], Le32(type), Le32(subtype), new byte[36]);

    private static byte[] CoordinateSystem(int id, int axes, double x = 17) =>
        Concat(Le32(id), Le32(axes), Double(x), Double(20), Double(30), Double(50));

    private static byte[] Axes(int id, ModelVector3D first, ModelVector3D second) =>
        Concat(Double(first.X), Double(first.Y), Double(first.Z), Double(second.X), Double(second.Y), Double(second.Z), Le32(id));

    private static byte[] Relation(int id, int type, int target, int operand) =>
        Concat(Le32(id), Le32(type), Le32(target), Le32(operand), new byte[44]);

    private static byte[] Double(double value) => Le64(BitConverter.DoubleToUInt64Bits(value));
}
