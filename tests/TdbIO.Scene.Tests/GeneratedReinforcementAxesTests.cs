using System.Buffers.Binary;
using System.Text;
using IOScene;
using TdbIO.Tests;
using Xunit;

namespace TdbIO.Scene.Tests;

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
    [InlineData(false, false, 1)]
    [InlineData(true, false, 4)]
    [InlineData(false, true, 1)]
    [InlineData(true, true, 4)]
    public void SceneUsesTheStoredGradeAndSizeForTranslatedOrCutGroups(bool cut, bool barOffsets, int meshes)
    {
        var group = CreateGroup(285);
        var source = group.Source!;
        if (barOffsets)
        {
            var definition = source.StoredSubtype9Definition!;
            source.StoredBarOffsets = new(10, 20, 20);
            source.BarOffsetDefinition = definition with
            {
                Elements8 = [definition.Elements8[0] with { LegFacePlacement = new(1, 0, true) }],
            };
            source.StoredSubtype9Definition = null;
        }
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

        var geometry = group.ResolveBarGeometry(options.ReinforcementCatalog, options.ReinforcementModelOptions)!;
        var start = cut ? geometry.CutAxes[0].Start : geometry.TranslatedAxes!.ReferencePath.Vertices[0];
        Assert.Equal(new ModelVector3D(985, 2010, 3020), start);
        if (barOffsets)
        {
            source.ModifierIds = [1];
            Assert.Null(group.ResolveBarGeometry(options.ReinforcementCatalog, options.ReinforcementModelOptions));
            source.ModifierIds = [];
        }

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
            new(id, id, points.Select(point => new GeometryListPoint(point, 0)).ToArray()) { LegFacePlacement = new(1, 0, false) };
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolvesCountedLegFacesAtTheInsetGuideStations(bool bent)
    {
        var group = CreateGroup(385);
        var source = group.Source!;
        var original = source.StoredSubtype9Definition!;
        var guide = original.Elements12[0] with
        {
            StoredSettings = original.Elements12[0].StoredSettings! with { RequestedBarCount = 4, Values = [10, 15] },
        };
        var leg = ExtrudedFace(100, new(0, 20, 0), new(0, 20, bent ? 50 : 100), new(2, 0, false));
        var incline = ExtrudedFace(101, new(0, 20, 50), new(0, 70, 100), new(2, 0, false));
        source.StoredSubtype9Definition = original with
        {
            Elements8 = bent ? [leg, incline] : [leg],
            Elements12 = [guide],
        };
        double upperY = bent ? 70 - 5 / Math.Sqrt(2) : 25;
        double upperZ = bent ? 100 - 15 / Math.Sqrt(2) : 95;
        group.StoredBounds = new(new(10, 25, 5), new(385, upperY, upperZ));

        using var input = new MemoryStream("TEST Undefined 8 U 8 20"u8.ToArray());
        var geometry = Assert.IsType<ModelReinforcementBarGeometry>(group.ResolveLegFaceBarGeometry(ReinforcementCatalog.Read(input)));
        Assert.Equal(bent ? 1 : 0, geometry.Path.Arcs.Count);
        Assert.Equal(new ModelVector3D(975, 2010, 3005), geometry.Path.Vertices[0]);
        Assert.Equal(1000 - upperY, geometry.Path.Vertices[^1].X, 9);
        Assert.Equal(3000 + upperZ, geometry.Path.Vertices[^1].Z, 9);
        var placement = Assert.IsType<ModelReinforcementGroupPlacement>(geometry.Placement);
        Assert.Equal(4, placement.BarCount);
        Assert.Equal(new ModelVector3D(0, 125, 0), placement.GetOffset(1));
        Assert.Equal(new ModelVector3D(0, 375, 0), placement.LastOffset);
    }

    [Fact]
    public void JoinsTheOffsetPlanesOfAnExtrudedLegFaceChain()
    {
        var group = CreateGroup(285);
        var source = group.Source!;
        var original = source.StoredSubtype9Definition!;
        var guide = original.Elements12[0] with
        {
            StoredSettings = original.Elements12[0].StoredSettings! with { Field20 = 0, Values = [10, 0, 100] },
        };
        source.StoredSubtype9Definition = original with
        {
            Elements12 = [guide],
            Elements8 =
            [
                ExtrudedFace(100, new(0, 0, 0), new(0, 0, 200), new(1, 5, false)),
                ExtrudedFace(101, new(0, 0, 200), new(0, 150, 200), new(1, 7, true)),
                ExtrudedFace(102, new(0, 150, 200), new(0, 150, 0), new(1, -4, false)),
                ExtrudedFace(103, new(0, 150, 0), new(0, 340, 0), new(1, 6, false)),
                ExtrudedFace(104, new(0, 340, 0), new(0, 340, 200), new(1, 0, false)),
            ],
        };
        group.StoredBounds = new(new(10, -5, 0), new(285, 340, 200));
        using var input = new MemoryStream("TEST Undefined 8 U 8 20"u8.ToArray());
        var catalog = ReinforcementCatalog.Read(input);
        var geometry = Assert.IsType<ModelReinforcementBarGeometry>(group.ResolveLegFaceBarGeometry(catalog));
        Assert.Equal(4, geometry.Path.Arcs.Count);
        Assert.Equal(new ModelVector3D(1005, 2010, 3000), geometry.Path.Vertices[0]);
        Assert.Equal(new ModelVector3D(660, 2010, 3200), geometry.Path.Vertices[^1]);
        Assert.Equal(new ModelVector3D(979, 2010, 3167), geometry.Path.Arcs[0].Center);
        Assert.Equal(new ModelVector3D(0, 275, 0), geometry.Placement!.LastOffset);

        source.LegSurfaceIds = [1];
        Assert.Null(group.ResolveLegFaceBarGeometry(catalog));
        source.LegSurfaceIds = [];
        group.StoredBounds = new(new(10, -5, 0), new(285, 341, 200));
        Assert.Null(group.ResolveLegFaceBarGeometry(catalog));
    }

    private static ReinforcementSubtype9Element ExtrudedFace(int id, ModelVector3D first, ModelVector3D last,
        ReinforcementLegFacePlacement placement) =>
        new(id, id, [new(first, 0), new(first with { X = 400 }, 0), new(last with { X = 400 }, 0), new(last, 0)])
        {
            LegFacePlacement = placement,
        };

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
