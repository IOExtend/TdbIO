using System.Text.Json;
using Xunit;
using static TdbIO.Tests.Synthetic;

namespace TdbIO.Tests;

public sealed class ModelBentPlateTests
{
    [Fact]
    public void ReadsBothSidesAndTheInnerMiterFromStoredAnchors()
    {
        var model = Open().ReadModel();
        var part = Assert.Single(model.Parts);
        Assert.False(part.HasOverlappingBentPlateFold);
        var bent = Assert.IsType<ModelBentPlateGeometry>(part.BentPlateGeometry);
        Assert.Equal(10, bent.Thickness);
        Assert.Equal(40, bent.Width);
        Assert.Equal(new(0, 1, 0), bent.WidthAxis);
        Assert.Equal([new(10, 0, 30), new(110, 0, 30), new(110, 0, -20),
            new(100, 0, -20), new(100, 0, 20), new(10, 0, 20)], bent.NegativeSide);
        Assert.Equal(bent.NegativeSide.Select(p => p with { Y = 40 }), bent.PositiveSide);

        using var json = JsonDocument.Parse(model.ToJson());
        var serializedPart = json.RootElement.GetProperty("parts")[0];
        Assert.False(serializedPart.TryGetProperty("overlappingBentPlateFold", out _));
        var serialized = serializedPart.GetProperty("bentPlateGeometry");
        Assert.Equal(40, serialized.GetProperty("width").GetDouble());
        Assert.Equal(20, serialized.GetProperty("positiveSide")[4].GetProperty("z").GetDouble());
    }

    [Theory]
    [InlineData(1, 0, 0, 50, 0)]
    [InlineData(2, 20, 0, 50, 0)]
    [InlineData(2, 0, 1, 50, 0)]
    [InlineData(2, 0, 0, 10, 0)]
    [InlineData(2, 0, 0, 9.9995, 0)]
    [InlineData(2, 0, 0, 50, 2)]
    public void LeavesOtherPlacementsAndInvalidFoldsUnresolved(int depth, int code, double anchorShift,
        double secondLegLength, double lateralShift)
    {
        var part = Assert.Single(Open(depth, code, anchorShift, secondLegLength, lateralShift).ReadModel().Parts);
        Assert.Null(part.BentPlateGeometry);
        Assert.False(part.HasOverlappingBentPlateFold);
        Assert.Equal(3, part.StoredGeometry!.Value.Points!.Count);
    }

    [Fact]
    public void ReportsAnInnerMiterBeyondTheOutgoingLeg()
    {
        var model = Open(secondLegLength: 8).ReadModel();
        var part = Assert.Single(model.Parts);
        Assert.True(part.HasOverlappingBentPlateFold);
        Assert.Null(part.BentPlateGeometry);
        Assert.Equal(3, part.StoredGeometry!.Value.Points!.Count);

        using var json = JsonDocument.Parse(model.ToJson());
        var serializedPart = json.RootElement.GetProperty("parts")[0];
        Assert.True(serializedPart.GetProperty("overlappingBentPlateFold").GetBoolean());
        Assert.False(serializedPart.TryGetProperty("bentPlateGeometry", out _));
    }

    [Theory]
    [InlineData(false, 0, 0, true)]
    [InlineData(true, 0, 0, true)]
    [InlineData(false, 0.0002, 0.0002, true)]
    [InlineData(true, -0.0002, -0.0002, true)]
    [InlineData(false, 0.0002, -0.0002, false)]
    [InlineData(true, -0.002, -0.002, false)]
    public void SelectsTheLegWhoseFacesMatchBothStoredBoltBoundaries(bool secondLeg, double lowShift,
        double highShift, bool matches)
    {
        var part = Assert.Single(Open().ReadModel().Parts);
        double nominalLow = secondLeg ? 90 : 10;
        double low = nominalLow + lowShift;
        double high = nominalLow + 10 + highShift;
        var first = new ModelBoltHole(1, part.Id, part, high, 0, 0, 0, 0);
        var second = new ModelBoltHole(2, part.Id, part, low, low - high, 0, 0, 0);
        ModelPoint start = secondLeg ? new(0, 10, 20, 0) : new(0, 0, 20, 10);
        ModelPoint end = start with { Y = 30 };
        double patternY = secondLeg ? -10 : -40;
        var bolt = new ModelBolt(20, Guid.Empty, 10, 1, 0, null, null, start, end, [first, second], [])
        {
            StoredPositioning = default(PositioningRow),
            StoredPointList = new ModelBoltPointList(30, [new(new(0, patternY, 0), 0), new(new(0, 120, 0), 0)]),
            Penetrations =
            [
                new(first, second) { FirstLocalPoint = new(0, patternY, high), SecondLocalPoint = new(0, patternY, low) }
            ]
        };
        var passages = bolt.ResolveBasePassages();
        if (!matches)
        {
            Assert.Empty(passages);
            return;
        }

        var passage = Assert.Single(passages);
        Assert.Same(part, passage.Part);
        Assert.Equal(0, passage.PatternPointIndex);
        Assert.Equal(secondLeg ? new(110, 20, -10) : new(40, 20, 30), passage.First);
        Assert.Equal(secondLeg ? new(100, 20, -10) : new(40, 20, 20), passage.Second);
    }

    [Theory]
    [InlineData(false, true, 0, true)]
    [InlineData(true, true, 0, true)]
    [InlineData(true, true, 1, false)]
    [InlineData(true, false, 0, false)]
    [InlineData(false, false, 0, false)]
    public void ResolvesASlotAtTheCreaseAndPreservesAValidatedExtraExit(bool hasExtra, bool selected,
        double trailingLength, bool resolves)
    {
        const double y = -105;
        var part = Assert.Single(Open().ReadModel().Parts);
        ModelBoltHole[] holes =
        [
            new(1, part.Id, part, 20, 0, 0, 0, 0),
            new(2, part.Id, part, 10, -10, 0, 0, 0),
        ];
        if (hasExtra)
            holes = [.. holes, new(3, part.Id, part, 8, trailingLength, 0, 0, 0)];

        var points = new ModelBoltPointList(30, [new(new(0, y, 0), 0)]);
        ModelBoltHoleSetting[] settings = [new(selected, 21, new(21, 0, 0, 6, 0, 0, 0))];
        ModelBoltHoleSpan span = new(new(0, 0, y, hasExtra ? 8 : 10), new(0, 0, y, 20), holes.Length);
        var bolt = new ModelBolt(20, Guid.Empty, 10, 1, 0, null, null,
            new(0, 0, 20, 10), new(0, 0, 30, 10), holes, [])
        {
            StoredAttributes = new BoltAttrRow(2, 1, "", "", "", 4),
            StoredPositioning = default(PositioningRow),
            StoredPointList = points,
            HoleSettings = settings,
            Penetrations = Internal.BoltPenetrationReader.Read(holes, [span], points, settings),
        };
        var geometry = bolt.ResolveHoleGeometry();
        Assert.Empty(bolt.ResolveBasePassages());
        if (!resolves)
        {
            Assert.Empty(geometry.SlotRims);
            if (hasExtra) Assert.Empty(bolt.Penetrations);
            else if (!selected) Assert.Equal(ModelBoltPassageSource.BentPlateCrease, Assert.Single(geometry.RoundHoleRims).Passage.Source);
            return;
        }

        var rim = Assert.Single(geometry.SlotRims);
        var exit = Assert.Single(geometry.SlotExitRims);
        Assert.Equal(ModelBoltPassageSource.BentPlateCrease, rim.Passage.Source);
        Assert.Equal(new(105, 20, 30), rim.Center);
        Assert.Equal(new(105, 20, 20), exit.Center);
        Assert.Equal(hasExtra ? new ModelVector3D(105, 20, 18) : null, rim.ExtendedCutEnd);
        Assert.Equal(rim.ExtendedCutEnd, exit.ExtendedCutEnd);
    }

    private static Db1Document Open(int depth = 2, int code = 0, double anchorShift = 0,
        double secondLegLength = 50, double lateralShift = 0)
    {
        var list = new byte[456];
        Le32(725).CopyTo(list, 0);
        F64(100).CopyTo(list, 24);
        F64(100).CopyTo(list, 32);
        F64(lateralShift).CopyTo(list, 112);
        F64(-secondLegLength).CopyTo(list, 192);
        Le32(code).CopyTo(list, 340);
        Le32(int.MaxValue).CopyTo(list, 348);

        var attributes = new byte[372];
        Le32(33).CopyTo(attributes, 0);
        Le32(2).CopyTo(attributes, 4);
        Le32(4).CopyTo(attributes, 8);
        Ascii("BPL").CopyTo(attributes, 116);
        Le32(51).CopyTo(attributes, 180);

        var position = new byte[52];
        Le32(52).CopyTo(position, 0);
        Le32(depth).CopyTo(position, 44);

        byte[] data = Db1TablesPayload(
            Db1Section(null, 4, [1]),
            Section(1, Concat(Le32(15), new byte[24], Le32(2), Le32(2), new byte[36])),
            Section(10, Concat(Le32(15), Le32(33), Le32(52), Le32(81), Le32(82), Le32(600),
                Le32(84), Le32(0), F64(10), F64(20), F64(25), F64(100))),
            Section(13, Point(81, 10, 20, 30), Point(82, 110 + anchorShift, 20, 30)),
            Section(36, list),
            Section(44, attributes),
            Section(47, Concat(F64(1), F64(0), F64(0), F64(0), F64(1), F64(0), Le32(84))),
            Section(50, TextRow(51, 0, 0, Ascii("10X40"))[1..46]),
            Section(119, position),
            Section(127, Concat(Le32(600), Le32(0), Le32(3), Le32(0), Le32(725), Le32(0))));
        using var stream = new MemoryStream(Gzip(data));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream));
    }

    private static byte[] Section(int key, params byte[][] bodies) =>
        Db1Section(key, bodies[0].Length, [1], bodies.Select(body => ((byte)4, body, 1, 2)).ToArray());

    private static byte[] Point(int id, double x, double y, double z) =>
        Concat(Le32(id), Le32(0), F64(x), F64(y), F64(z));

    private static byte[] F64(double value) => Le64(BitConverter.DoubleToUInt64Bits(value));
}
