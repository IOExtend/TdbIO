using System.Buffers.Binary;
using System.Text;
using IOScene;
using TdbIO.Scene;
using Xunit;

namespace TdbIO.Tests;

public sealed class GeneratedReinforcementAxesTests
{
    [Theory]
    [InlineData(285)]
    [InlineData(310)]
    public void UsesSavedEndForFullOrShortFinalIntervals(double endX)
    {
        var group = CreateGroup(endX);
        var axes = Assert.IsType<ModelGeneratedReinforcementAxes>(group.ResolveStraightAxes());

        Assert.Equal([new ModelVector3D(985, 2010, 3020), new ModelVector3D(985, 2010, 3080)],
            axes.ReferencePath.Vertices);
        Assert.Empty(axes.ReferencePath.Arcs);
        Assert.Equal(4, axes.Placement.BarCount);
        Assert.Equal([0, 100, 200, endX - 10],
            Enumerable.Range(0, 4).Select(i => axes.Placement.GetOffset(i).Y));
        Assert.Equal(new ModelVector3D(0, endX - 10, 0), axes.Placement.LastOffset);
    }

    [Fact]
    public void UsesSavedExtentOnlyWhenAllSourceCutsLeaveItOnTheRetainedSide()
    {
        var group = CreateGroup(285);
        var source = group.Source!;
        source.StoredPlaneOperationCount = 1;
        source.PlaneOperations = [Cut(source, 2400)];
        Assert.NotNull(group.ResolveStraightAxes());

        source.PlaneOperations = [Cut(source, 2250)];
        Assert.Null(group.ResolveStraightAxes());

        source.PlaneOperations = [];
        Assert.Null(group.ResolveStraightAxes());
    }

    [Theory]
    [InlineData(1, 5, true)]
    [InlineData(2, 5, false)]
    [InlineData(1, 25, false)]
    public void ProjectsTheBarRadiusAndRoundsTheLowerEndUsingModelOptions(int roundingMode, double cover, bool supported)
    {
        var group = CreateGroup(285);
        ApplyObliqueCut(group.Source!);

        var result = group.ResolvePlaneCutAxes(ModelOptions(roundingMode, cover), 20);
        if (!supported)
        {
            Assert.Null(result);
            return;
        }
        Assert.NotNull(result);
        Assert.Equal([60, 50, 40, 35], result.Select(axis => axis.End.Z - axis.Start.Z));
        Assert.Equal([2010, 2110, 2210, 2285], result.Select(axis => axis.Start.Y));
        Assert.All(result, axis => Assert.Equal(3080, axis.End.Z));
        Assert.Null(group.ResolveStraightAxes());
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 4)]
    public void SceneUsesTheStoredGradeAndSizeForTranslatedOrCutGroups(bool cut, int meshes)
    {
        var group = CreateGroup(285);
        var source = group.Source!;
        if (cut) ApplyObliqueCut(source);
        using var input = new MemoryStream(Synthetic.Gzip(Synthetic.Db1TablesPayload(Synthetic.Db1Section(null, 4, [1]))));
        var document = Assert.IsType<Db1Document>(TdbFile.Open(input));
        var model = new TeklaModel(document, Guid.Empty, [], [], [], [], [source, group])
        {
            Reinforcements = [source],
            GeneratedReinforcementGroups = [group],
        };
        using var catalog = new MemoryStream("TEST Other 8 U 8 8\nTEST Undefined 8 U 8 20"u8.ToArray());
        var options = new TdbSceneOptions { ModelKey = "test", ReinforcementCatalog = ReinforcementCatalog.Read(catalog) };
        if (cut)
        {
            Assert.Empty(TdbSceneReader.Read(model, options).Document.Instances);
            options.ReinforcementModelOptions = ModelOptions(1, 5);
        }

        var scene = TdbSceneReader.Read(model, options);
        Assert.DoesNotContain(scene.Diagnostics, issue => issue.Severity == SceneSeverity.Error);
        Assert.Equal(1, scene.StraightReinforcementGroupCount);
        Assert.Equal(meshes, scene.GeometryCount);
        Assert.Equal(4, scene.Document.Instances.Count);
        var element = Assert.Single(scene.Document.Elements, element => element.Category == "Reinforcement");
        Assert.Equal(group.IfcGuid, element.IfcGuid);
        Assert.All(scene.Document.Instances, instance => Assert.Equal(element.Id, instance.ElementId));
        Assert.Equal(20, group.ResolveBarGeometry(options.ReinforcementCatalog, options.ReinforcementModelOptions)!.ActualDiameter);

        using var conflicting = new MemoryStream("TEST Undefined 8 U 8 20\nTEST Undefined 8 U 8 10"u8.ToArray());
        options.ReinforcementCatalog = ReinforcementCatalog.Read(conflicting);
        Assert.Empty(TdbSceneReader.Read(model, options).Document.Instances);
    }

    [Theory]
    [InlineData(210)]
    [InlineData(311)]
    public void LeavesBoundsInconsistentWithTheMemberCountAndSpacingUnresolved(double endX)
    {
        Assert.Null(CreateGroup(endX).ResolveStraightAxes());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-0.1)]
    [InlineData(0.1)]
    public void ResolvesOpenUProfilesWithTheirSavedInclinationAndShortFinalInterval(double slope)
    {
        var group = CreateGroup(285);
        var source = group.Source!;
        var original = source.StoredSubtype9Definition!;
        source.StoredSubtype9Definition = original with
        {
            Elements8 =
            [
                Face(90, new(0, 5, 0), new(400, 5, 400 * slope), new(400, 5, 100 + 400 * slope), new(0, 5, 100)),
                Face(97, new(0, 5, 0), new(0, 95, 0), new(400, 95, 400 * slope), new(400, 5, 400 * slope)),
                Face(98, new(0, 95, 0), new(400, 95, 400 * slope), new(400, 95, 100 + 400 * slope), new(0, 95, 100)),
            ],
        };
        double firstTip = 100 + 10 * slope;
        double lastTip = 100 + 285 * slope;
        group.StoredBounds = new(new(10, 15, Math.Min(firstTip, lastTip) - 90), new(285, 85, Math.Max(firstTip, lastTip)));

        using var input = new MemoryStream("TEST Undefined 8 U 8 20"u8.ToArray());
        var catalog = ReinforcementCatalog.Read(input);
        var bent = Assert.IsType<ModelReinforcementBarGeometry>(group.ResolveBentBarGeometry(catalog));
        Assert.Equal(new ModelVector3D(985, 2010, 3000 + firstTip), bent.Path.Vertices[0]);
        Assert.Equal(new ModelVector3D(915, 2010, 3000 + firstTip), bent.Path.Vertices[^1]);
        Assert.Equal(2, bent.Path.Arcs.Count);
        Assert.All(bent.Path.Arcs, arc => Assert.Equal(26, arc.Radius));
        var placement = Assert.IsType<ModelReinforcementGroupPlacement>(bent.Placement);
        Assert.Equal(4, placement.BarCount);
        Assert.Equal(100 * slope, placement.GetOffset(1).Z, 9);
        Assert.Equal(275 * slope, placement.LastOffset.Z, 9);
        Assert.Equal(275, placement.LastOffset.Y);

        using var modelFile = new MemoryStream(Synthetic.Gzip(Synthetic.Db1TablesPayload(Synthetic.Db1Section(null, 4, [1]))));
        var document = Assert.IsType<Db1Document>(TdbFile.Open(modelFile));
        var model = new TeklaModel(document, Guid.Empty, [], [], [], [], [source, group])
        {
            Reinforcements = [source],
            GeneratedReinforcementGroups = [group],
        };
        var scene = TdbSceneReader.Read(model, new TdbSceneOptions { ModelKey = "test", ReinforcementCatalog = catalog });
        Assert.Equal(1, scene.BentReinforcementGroupCount);
        Assert.Equal(4, scene.Document.Instances.Count);
        Assert.Equal(group.IfcGuid, Assert.Single(scene.Document.Elements, e => e.Category == "Reinforcement").IfcGuid);

        source.StoredPlaneOperationCount = 1;
        Assert.Null(group.ResolveBentBarGeometry(catalog));

        static ReinforcementSubtype9Element Face(int id, params ModelVector3D[] points) =>
            new(id, id, points.Select(point => new GeometryListPoint(point, 0)).ToArray()) { LegFaceLayerCode = 1 };
    }

    private static ModelGeneratedReinforcementGroup CreateGroup(double endX)
    {
        var face = new ReinforcementSubtype9Element(90, 91,
            [new(new(0, 5, 0), 0), new(new(400, 5, 0), 0), new(new(400, 5, 100), 0), new(new(0, 5, 100), 0)]);
        var guide = new ReinforcementSubtype9Element(92, 93, [new(new(0, 5, 0), 0), new(new(400, 5, 0), 0)])
        {
            StoredSettings = new ReinforcementSubtype9Settings(94, 95, 96, 1, 1, [0, 0, 100]),
        };
        var source = new ModelReinforcement(default(ObjectRow) with { Id = 20, Type = 47, Subtype = 9 }, 0, null, null, null)
        {
            StoredSubtype9Definition = new(new ReinforcementSubtype9Attributes(89, "BAR", "Undefined", "8", "", 16), [face], [guide])
            {
                StoredFrame = new(new(1000, 2000, 3000), new(0, 1, 0), new(-1, 0, 0), new(0, 0, 1)),
            },
        };
        return new ModelGeneratedReinforcementGroup(default(ObjectRow) with { Id = 30, Type = 10247 }, 0, null, null)
        {
            Source = source,
            StoredBounds = new ReinforcementGroupBounds(new(10, 15, 20), new(endX, 15, 80)),
            Members = [new(1, null, null), new(2, null, null), new(3, null, null), new(4, null, null)],
        };
    }

    private static void ApplyObliqueCut(ModelReinforcement source)
    {
        var operand = new ModelObject(40, Guid.Empty, 12, 0, 0, null, null);
        var direction = new ModelVector3D(0, -Math.Sqrt(0.99), -0.1);
        source.PlaneOperations =
        [
            new ModelPlaneOperation(new(41, 12, source.Id, operand.Id, "", 0), source, operand,
                new(operand.Id, 42, 0, 2010, 3010, 0),
                new(42, new(1, 0, 0), direction), new(0, 0.1, -Math.Sqrt(0.99))),
        ];
        source.StoredPlaneOperationCount = 1;
    }

    private static ModelPlaneOperation Cut(ModelReinforcement target, double y)
    {
        var operand = new ModelObject(40, Guid.Empty, 12, 0, 0, null, null);
        return new ModelPlaneOperation(new(41, 12, target.Id, operand.Id, "", 0), target, operand,
            new(operand.Id, 42, 0, y, 0, 0), new(42, new(0, 0, 1), new(1, 0, 0)), new(0, 1, 0));
    }

    private static DbvDocument ModelOptions(int mode, double cover)
    {
        var integer = Option(98, "XS_REBARSET_ROUNDING_TYPE_SINGLE");
        BinaryPrimitives.WriteInt32LittleEndian(integer.AsSpan(72), mode);
        var descriptors = new uint[12];
        descriptors[0] = descriptors[1] = 1;
        var parts = new Synthetic.DbvParts
        {
            Name = "EnvModelOptions",
            Prologue = [1, 2, 0, 0, 0, 1],
            Sections =
            [
                Synthetic.DbvSection(98, descriptors, (1, integer, 0x415, 0x419)),
                Synthetic.DbvSection(114, descriptors,
                    (1, RealOption("XS_CONCRETE_COVER_SIDES", cover), 0x421, 0x425),
                    (1, RealOption("XS_REBARSET_ROUNDING_SINGLE", 5), 0x421, 0x425),
                    (1, RealOption("XS_REBARSET_ROUNDING_TOLERANCE", 0.5), 0x421, 0x425)),
            ],
        };
        return DbvDocument.Create(parts.Build());

        static byte[] RealOption(string name, double value)
        {
            byte[] body = Option(114, name);
            BinaryPrimitives.WriteDoubleLittleEndian(body.AsSpan(72), value);
            return body;
        }

        static byte[] Option(int size, string name)
        {
            var body = new byte[size];
            BinaryPrimitives.WriteUInt32LittleEndian(body, 0x411);
            Encoding.ASCII.GetBytes(name).CopyTo(body, 4);
            return body;
        }
    }
}
