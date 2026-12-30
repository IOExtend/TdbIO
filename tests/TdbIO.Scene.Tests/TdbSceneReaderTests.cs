using System.Text;
using System.Text.Json;
using IOScene;
using TdbIO.Tests;
using Xunit;

namespace TdbIO.Scene.Tests;

public sealed partial class TdbSceneReaderTests
{
    [Fact]
    public void DrawsTheConfirmedBoltPassagesInMetresWithoutBridgingSeparatedParts()
    {
        var result = TdbSceneReader.Read(CreateModelWithBoltPassages());
        var resolved = Assert.Single(result.Document.Elements, e => e.SourceId == "bolt:201");
        var unresolved = Assert.Single(result.Document.Elements, e => e.SourceId == "bolt:202");
        var instance = Assert.Single(result.Document.Instances, i => i.ElementId == resolved.Id);
        var lines = Assert.Single(result.Document.Geometries, g => g.Id == instance.GeometryId);

        Assert.Equal(1, result.BoltPassageGroupCount);
        Assert.Equal(1, result.ProxyBoxCount);
        Assert.Equal(4, result.ElementsWithGeometry);
        Assert.DoesNotContain(result.Document.Instances, i => i.ElementId == unresolved.Id);
        Assert.Equal(SceneTopology.Lines, lines.Topology);
        Assert.Equal(new RgbaColor(0, 0, 255), instance.Color);
        Assert.Empty(lines.Indices);
        Assert.Equal(
            [new(0.2, 0.04, -0.01), new(0.2, 0.04, -0.02), new(0.2, 0.04, -0.04), new(0.2, 0.04, -0.05),
                new(0.3, 0.06, -0.01), new(0.3, 0.06, -0.02), new(0.3, 0.06, -0.04), new(0.3, 0.06, -0.05)],
            lines.Vertices);
        Assert.Empty(result.Diagnostics);
    }

    [Theory]
    [InlineData(67890, -1, 224, 42, 77)]
    [InlineData(-1, 5, -1, 42, 128)]
    [InlineData(67890, 5, 224, 224, 128)]
    public void AppliesSavedOpacityAndColorInTeklaRuleOrder(int colorCode, int visibility, int red,
        byte expectedRed, byte expectedAlpha)
    {
        var representation = ReadRepresentation(colorCode, visibility, red, 3);
        var result = TdbSceneReader.Read(CreateModelWithBoltPassages(), new() { ObjectRepresentation = representation });

        var partColor = new RgbaColor(expectedRed, 18, 128, expectedAlpha);
        Assert.All(result.Document.Materials, material => Assert.Equal(partColor, material.Color));
        var bolt = Assert.Single(result.Document.Elements, element => element.SourceId == "bolt:201");
        var instance = Assert.Single(result.Document.Instances, instance => instance.ElementId == bolt.Id);
        Assert.Equal(partColor, instance.Color);
        Assert.Empty(result.Diagnostics);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(60, true)]
    public void HiddenRepresentationKeepsElementsWithoutDrawableGeometryEvenWithTransparentParts(int color, bool warning)
    {
        var representation = ReadRepresentation(color, 0, -1, 10);
        var result = TdbSceneReader.Read(CreateModelWithBoltPassages(), new()
        {
            ObjectRepresentation = representation,
            TransparentParts = true,
        });

        Assert.Contains(result.Document.Elements, element => element.Category == "Part");
        Assert.Contains(result.Document.Elements, element => element.SourceId == "bolt:201");
        Assert.Empty(result.Document.Instances);
        Assert.Empty(result.Document.Geometries);
        Assert.Equal(0, result.ElementsWithGeometry);
        Assert.Equal(warning, result.Diagnostics.Any(d => d.Code == "representation-unsupported"));
    }

    [Theory]
    [InlineData(60, -1, null)]
    [InlineData(-1, 224, "PROPERTY")]
    public void UnsupportedColorKeepsTheDefaultColorAndAppliesTheSavedOpacity(int colorCode, int red, string? attribute)
    {
        var model = CreateModelWithBoltPassages();
        var baseline = TdbSceneReader.Read(model);
        var representation = ReadRepresentation(colorCode, 3, red, 10, attribute);
        var result = TdbSceneReader.Read(model, new() { ObjectRepresentation = representation });

        Assert.Equal(baseline.Document.Materials.Select(material => material.Color with { A = 77 }),
            result.Document.Materials.Select(material => material.Color));
        var bolt = Assert.Single(result.Document.Elements, element => element.SourceId == "bolt:201");
        var instance = Assert.Single(result.Document.Instances, item => item.ElementId == bolt.Id);
        Assert.Equal(new RgbaColor(0, 0, 255, 77), instance.Color);
        Assert.Equal("representation-unsupported", Assert.Single(result.Diagnostics).Code);
    }

    private static ObjectRepresentationDocument ReadRepresentation(int color, int visibility, int red, int lowerVisibility,
        string? attribute = null)
    {
        string text = FormattableString.Invariant($$"""
            REPRESENTATIONS
            {
            Version= 1.04
            Count= 2
            {{Row(color, visibility, red, attribute)}}
            {{Row(12345, lowerVisibility, 42)}}
            }
            """);
        return ObjectRepresentationDocument.Create(Encoding.ASCII.GetBytes(text), null);

        static string Row(int color, int visibility, int red, string? attribute = null) => FormattableString.Invariant($$"""
            SECTION_UTILITY_LIMITS
            {
            0
            0
            0
            0
            }
            SECTION_OBJECT_REP
            {
            All
            {{color}}
            {{visibility}}
            }
            SECTION_OBJECT_REP_BY_ATTRIBUTE
            {
            {{attribute ?? "(SETTING NOT DEFINED)"}}
            }
            SECTION_OBJECT_REP_RGB_VALUE
            {
            {{red}}
            {{(red == -1 ? -1 : 18)}}
            {{(red == -1 ? -1 : 128)}}
            }
            """);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void RespectsBoltInclusionAndSceneGeometryOptions(bool includeBolts, bool generateGeometry)
    {
        var result = TdbSceneReader.Read(CreateModelWithBoltPassages(), new()
        {
            IncludeBolts = includeBolts,
            GenerateGeometry = generateGeometry,
        });

        Assert.Equal(includeBolts ? 2 : 0, result.Document.Elements.Count(e => e.Category == "Bolt"));
        Assert.Equal(0, result.BoltPassageGroupCount);
        Assert.DoesNotContain(result.Document.Geometries, g => g.Topology == SceneTopology.Lines);
    }

    [Theory]
    [InlineData(false, 4)]
    [InlineData(true, 2)]
    public void DrawsBlueRoundHoleRimsAtBothConfirmedFaces(bool upperSlotted, int rimsPerEnd)
    {
        const int axisVertices = 8;
        const int rimVertices = 48;
        var result = TdbSceneReader.Read(CreateModelWithBoltPassages(includeRoundDiameter: true, upperSlotted));
        var element = Assert.Single(result.Document.Elements, e => e.SourceId == "bolt:201");
        var instance = Assert.Single(result.Document.Instances, i => i.ElementId == element.Id);
        var geometry = Assert.Single(result.Document.Geometries, g => g.Id == instance.GeometryId);
        int firstPassage = upperSlotted ? 2 : 0;

        Assert.Equal(SceneTopology.Lines, geometry.Topology);
        Assert.Equal(new RgbaColor(0, 0, 255), instance.Color);
        Assert.Equal(axisVertices + 2 * rimsPerEnd * rimVertices, geometry.Vertices.Count);
        CheckRim(firstPassage, axisVertices);
        CheckRim(firstPassage + 1, axisVertices + rimsPerEnd * rimVertices);

        void CheckRim(int endpoint, int firstVertex)
        {
            var center = geometry.Vertices[endpoint];
            var first = geometry.Vertices[firstVertex];
            Assert.Equal(center.X + 0.009, first.X, 12);
            Assert.Equal(center.Y, first.Y, 12);
            Assert.All(geometry.Vertices.Skip(firstVertex).Take(rimVertices), point => Assert.Equal(center.Z, point.Z, 12));
            Assert.Equal(first, geometry.Vertices[firstVertex + rimVertices - 1]);
        }
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(false, false, true)]
    public void SubtractsConfirmedRoundBoltHolesFromEachPart(bool includeBolts, bool upperSlotted, bool lowerMember)
    {
        var options = new TdbSceneOptions { IncludeBolts = includeBolts };
        var model = CreateModelWithBoltPassages(includeRoundDiameter: true, upperSlotted, lowerMember);
        var result = TdbSceneReader.Read(model, options);
        const double stockVolume = 400 * 200 * 10 / 1e9;
        double twoRoundHoles = 2 * 12 * 9 * 9 * Math.Sin(Math.Tau / 24) * 10 / 1e9;
        Assert.Equal(stockVolume - (upperSlotted ? 0 : twoRoundHoles), PartVolume("part:101"), 11);
        string lowerSource = lowerMember ? model.FindPart(102)!.Guid.ToString("D") : "part:102";
        Assert.Equal(stockVolume - twoRoundHoles, PartVolume(lowerSource), 11);
        Assert.Equal(includeBolts ? 1 : 0, result.BoltPassageGroupCount);

        double PartVolume(string sourceId)
        {
            var element = Assert.Single(result.Document.Elements, item => item.SourceId == sourceId);
            var instance = Assert.Single(result.Document.Instances, item => item.ElementId == element.Id);
            return ClosedVolume(Assert.Single(result.Document.Geometries, item => item.Id == instance.GeometryId));
        }
    }

    [Theory]
    [InlineData(-75, false, -25, 250, 0)]
    [InlineData(-75, false, -75, 250, 0)]
    [InlineData(-75, false, -75, 64, 0)]
    [InlineData(-71, true, -25, 250, 0)]
    [InlineData(-75, false, -75, 250, 0.226)]
    public void CutsBothFlangesAlongTheSameBoltAxis(double lateralPosition, bool intersectsFillet,
        double thirdLateralPosition, double thirdStation, double rotation)
    {
        const string name = "SECTION";
        using var stream = new MemoryStream(Synthetic.Gzip(Synthetic.ProfileCatalogPayload(
            [Synthetic.CatalogName(7, Synthetic.Ascii(name))],
            [Synthetic.CatalogProperty(7, 2, 200), Synthetic.CatalogProperty(7, 3, 100), Synthetic.CatalogProperty(7, 4, 6),
             Synthetic.CatalogProperty(7, 5, 10), Synthetic.CatalogProperty(7, 6, 10), Synthetic.CatalogProperty(7, 7, 3166)],
            [Synthetic.CatalogDefinition(name)])));
        var options = new TdbSceneOptions { ProfileCatalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream)) };
        var (sin, cos) = Math.SinCos(rotation);
        var frame = new ModelPartFrame(new(1, 0, 0), new(3, new(1, 0, 0), new(0, cos, sin)));
        var stock = SinglePartModel(name, new(1, 1, 0, 0), new(2, 401, 0, 0), type: 2, frame: frame, placement: new(0, 0.5));
        var part = Assert.Single(stock.Parts);
        if (rotation != 0)
        {
            // The nearby finite cut snaps the rotated flange vertices to the clipping grid.
            var member = Assert.IsType<ModelISectionMemberGeometry>(part.ResolveISectionMemberGeometry(options.ProfileCatalog));
            const double toolStation = 269;
            var start = ToolPoint(80);
            var end = ToolPoint(120);
            var toolFrame = new ModelPartFrame(start, new(4, member.HeightAxis, member.Axis));
            var tool = SinglePartModel("D14", new(3, start.X, start.Y, start.Z), new(4, end.X, end.Y, end.Z),
                type: 11, frame: toolFrame, roundSection: new(14, 0), defaultPosition: true).Parts[0];
            double uncut = ClosedVolume(Assert.Single(TdbSceneReader.Read(stock, options).Document.Geometries), Vector3d.UnitX);
            part.GeometryOperations = [new(new(20, 11, 0, 0, "", 0), tool)];
            double trimmed = ClosedVolume(Assert.Single(TdbSceneReader.Read(stock, options).Document.Geometries), Vector3d.UnitX);
            Assert.InRange(uncut - trimmed, 1.5e-6, 1.6e-6);

            ModelVector3D ToolPoint(double height) => new(
                member.StartCenter.X + toolStation * member.Axis.X + 25 * member.WidthAxis.X + height * member.HeightAxis.X,
                member.StartCenter.Y + toolStation * member.Axis.Y + 25 * member.WidthAxis.Y + height * member.HeightAxis.Y,
                member.StartCenter.Z + toolStation * member.Axis.Z + 25 * member.WidthAxis.Z + height * member.HeightAxis.Z);
        }
        const double firstStation = 50;
        const double boreRadius = 9;
        var first = Bolt(201, firstStation, lateralPosition);
        var second = Bolt(202, 150, lateralPosition);
        var third = Bolt(203, thirdStation, thirdLateralPosition);
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var model = new TeklaModel(doc, Guid.Empty, [], [part], [first, second, third], [], [part, first, second, third]);
        Assert.Equal(2, first.ResolveHoleGeometry(options.ProfileCatalog).RoundHoleRims.Count);
        Assert.Equal(2, second.ResolveHoleGeometry(options.ProfileCatalog).RoundHoleRims.Count);
        Assert.Equal(2, third.ResolveHoleGeometry(options.ProfileCatalog).RoundHoleRims.Count);

        double original = ClosedVolume(Assert.Single(TdbSceneReader.Read(stock, options).Document.Geometries), Vector3d.UnitX);
        var meshes = TdbSceneReader.Read(model, options).Document.Geometries;
        double openings = 6 * 12 * boreRadius * boreRadius * Math.Sin(Math.Tau / 24) * 10 / 1e9;
        double midpoint = (thirdStation - firstStation) / 2;
        if (midpoint < boreRadius)
        {
            // Integrate the polygonal lens from the symmetry line to the rightmost vertex.
            double x = boreRadius, y = 0, overlap = 0;
            for (int i = 1; x > midpoint; i++)
            {
                var (vertexSin, vertexCos) = Math.SinCos(i * Math.Tau / 24);
                double nextX = boreRadius * vertexCos, nextY = boreRadius * vertexSin;
                double width = x - Math.Max(midpoint, nextX);
                double clippedY = y + (nextY - y) * width / (x - nextX);
                overlap += 4 * (y + clippedY) * width / 2;
                (x, y) = (nextX, nextY);
            }
            openings -= 2 * overlap * 10 / 1e9;
        }
        var actual = Assert.Single(meshes, mesh => mesh.Topology == SceneTopology.Triangles);
        double removed = original - ClosedVolume(actual, Vector3d.UnitX);
        if (intersectsFillet)
            Assert.InRange(removed, openings + 1e-11, openings * 1.01);
        else
            Assert.InRange(removed, openings - 5e-12, openings + 5e-12);

        ModelBolt Bolt(int id, double station, double offset)
        {
            var upper = new ModelBoltHole(1, part.Id, part, 100, 0, 0, 0, 0);
            var lower = new ModelBoltHole(2, part.Id, part, 90, -10, 0, 0, 0);
            return new(id, Guid.Empty, 9, 0, 1, null, null, new(1, 0, 0, 0), new(2, 100, 0, 0), [upper, lower], [])
            {
                StoredAttributes = new BoltAttrRow(id, 1, "", "", "", 16) { HoleTolerance = 2 },
                StoredPositioning = default(PositioningRow),
                StoredPointList = new ModelBoltPointList(id, [new(new(station, offset, 0), 0)]),
                Penetrations = [new(upper, lower)
                {
                    FirstLocalPoint = new(station, offset, 100),
                    SecondLocalPoint = new(station, offset, 90),
                }],
            };
        }
    }

    [Theory]
    [InlineData(12, 0, 0, true)]
    [InlineData(0, 12, 0, true)]
    [InlineData(12, 0, 1, false)]
    [InlineData(5, 12, 0, false)]
    public void CutsSupportedCenteredSlotsOnTheSelectedPart(float x, float y, int offset, bool supported)
    {
        var model = CreateModelWithBoltPassages(includeRoundDiameter: true,
            slotSettings: [new(true, 1, new(1, 0, x, y, offset, 0, 0)), new(false, 0, null)]);
        var holeGeometry = model.Bolts[0].ResolveHoleGeometry();
        var result = TdbSceneReader.Read(model, new() { IncludeBolts = false });
        const double stockVolume = 400 * 200 * 10 / 1e9;
        const double radius = 9;
        double roundArea = 12 * radius * radius * Math.Sin(Math.Tau / 24);
        double slotArea = roundArea + 2 * radius * 12;

        Assert.Equal(supported ? 2 : 0, holeGeometry.SlotRims.Count);
        Assert.Equal(supported ? 2 : 0, holeGeometry.SlotExitRims.Count);
        Assert.All(holeGeometry.SlotRims, rim =>
        {
            Assert.Equal(x > 0 ? 6 : 0, Math.Abs(rim.HalfExtension.X), 12);
            Assert.Equal(y > 0 ? 6 : 0, Math.Abs(rim.HalfExtension.Y), 12);
        });
        Assert.Equal(stockVolume - (supported ? 2 * slotArea * 10 / 1e9 : 0), Volume("part:101"), 11);
        Assert.Equal(stockVolume - 2 * roundArea * 10 / 1e9, Volume("part:102"), 11);

        double Volume(string id)
        {
            var element = Assert.Single(result.Document.Elements, part => part.SourceId == id);
            var instance = Assert.Single(result.Document.Instances, item => item.ElementId == element.Id);
            return ClosedVolume(Assert.Single(result.Document.Geometries, item => item.Id == instance.GeometryId));
        }
    }

    private static TeklaModel CreateModelWithBoltPassages(bool includeRoundDiameter = false, bool upperSlotted = false,
        bool lowerMember = false, IReadOnlyList<ModelBoltHoleSetting>? slotSettings = null)
    {
        var upper = Plate(101, -20, -10);
        var lower = lowerMember
            ? SinglePartModel("10*200", new(1, 100, 0, -45), new(2, 500, 0, -45), type: 2, id: 102,
                frame: new(new(100, 0, -45), new(1, new(1, 0, 0), new(0, 0, 1))),
                rectangularSection: new(10, 200), rectangularPlacement: new(0, 0, 0, 0)).Parts[0]
            : Plate(102, -50, -40);
        var proxy = Part(103);
        var holes = new[]
        {
            new ModelBoltHole(1, upper.Id, upper, -10, 0, 0, 0, 0) { LongHoleType = upperSlotted ? 1 : 0 },
            new ModelBoltHole(2, upper.Id, upper, -20, -10, 0, 0, 0),
            new ModelBoltHole(3, lower.Id, lower, -40, 0, 0, 0, 0),
            new ModelBoltHole(4, lower.Id, lower, -50, -10, 0, 0, 0),
        };
        var bolt = new ModelBolt(201, Guid.Empty, 9, 0, 1, null, null, new(1, 0, 0, 0), new(2, 1000, 0, 0), holes, [])
        {
            StoredAttributes = includeRoundDiameter ? new BoltAttrRow(201, 3, "", "", "", 16) { HoleTolerance = 2 } : null,
            HoleSettings = slotSettings ?? [],
            StoredPositioning = default(PositioningRow),
            StoredPointList = new ModelBoltPointList(31, [new(new(200, 40, 0), 0), new(new(300, 60, 0), 0), new(new(700, 0, 0), 0)]),
            Penetrations =
            [
                new(holes[0], holes[1]) { FirstLocalPoint = new(200, 40, -10), SecondLocalPoint = new(200, 40, -20) },
                new(holes[2], holes[3]) { FirstLocalPoint = new(200, 40, -40), SecondLocalPoint = new(200, 40, -50) },
            ],
        };
        var unresolved = new ModelBolt(202, Guid.Empty, 9, 0, 1, null, null, null, null, [], []);
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        return new TeklaModel(doc, Guid.Empty, [], [upper, lower, proxy], [bolt, unresolved], [], [upper, lower, proxy, bolt, unresolved]);

        static ModelPart Part(int id) => new(id, Guid.Empty, 2, 0, 1, null, null, "", "PL10X40", "", "", 0, 0, 0, "",
            new(1, 0, 0, 0), new(2, 1000, 0, 0), 1000, null);

        static ModelPart Plate(int id, double low, double high) =>
            new(id, Guid.Empty, 2, 1, 1, null, null, "", "PL10", "", "", 0, 0, 0, "", null, null, 0, null)
            {
                CenteredPlateGeometry = new(high - low, new(0, 0, 1), Face(low), Face(high)),
            };

        static ModelVector3D[] Face(double z) => [new(100, -100, z), new(500, -100, z), new(500, 100, z), new(100, 100, z)];
    }

    [Fact]
    public void ResolvesSolidOperationsAndOmitsLinkedCutOperandsFromScene()
    {
        var model = CreateModelWithSolidOperations();
        var host = Assert.IsType<ModelPart>(model.FindPart(101));
        var operand = Assert.IsType<ModelPart>(model.FindPart(102));

        Assert.Equal([110, 111], host.GeometryOperations.Select(op => op.Relation.Id));
        Assert.False(host.GeometryOperations[0].IsCut);
        Assert.True(host.GeometryOperations[1].IsCut);
        Assert.Same(operand, host.GeometryOperations[1].Operand);
        Assert.True(operand.IsCuttingOperand);
        Assert.False(model.FindPart(104)!.IsCuttingOperand);
        using var json = JsonDocument.Parse(model.ToJson());
        var parts = json.RootElement.GetProperty("parts");
        Assert.Equal(4, parts.GetArrayLength());
        var operations = parts.EnumerateArray().Single(p => p.GetProperty("id").GetInt32() == 101)
            .GetProperty("geometryOperations");
        Assert.Equal(102, operations[1].GetProperty("operandId").GetInt32());
        Assert.True(parts.EnumerateArray().Single(p => p.GetProperty("id").GetInt32() == 102)
            .GetProperty("isCuttingOperand").GetBoolean());

        var result = TdbSceneReader.Read(model);
        Assert.Equal(3, result.PartCount);
        Assert.Equal(3, result.ProxyBoxCount);
        Assert.DoesNotContain(result.Document.Elements, e => e.SourceId == "part:102");
        Assert.Contains(result.Document.Elements, e => e.SourceId == "part:101");
    }

    private static TeklaModel CreateModelWithSolidOperations()
    {
        var sections = new[]
        {
            Synthetic.Db1Section(null, 4, [1]),
            Synthetic.Db1Section(1, 72, [1],
                (4, Identity(101, 2), 1, 2), (4, Identity(102, 11), 1, 2),
                (4, Identity(103, 38), 1, 2), (4, Identity(104, 11), 1, 2)),
            Synthetic.Db1Section(10, 64, [1],
                (4, Part(101), 1, 2), (4, Part(102), 1, 2), (4, Part(103), 1, 2), (4, Part(104), 1, 2)),
            Synthetic.Db1Section(13, 32, [1], (4, Point(1, 0), 1, 2), (4, Point(2, 4000), 1, 2)),
            Synthetic.Db1Section(16, 60, [1],
                (4, Relation(110, 38, 101, 103), 1, 2),
                (4, Relation(111, 11, 101, 102), 1, 2),
                (12, Relation(112, 11, 101, 104), 1, 2),
                (4, Relation(113, 11, 105, 104), 1, 2),
                (4, Relation(114, 39, 101, 104), 1, 2)),
        };
        using var stream = new MemoryStream(Synthetic.Gzip(Synthetic.Db1TablesPayload(sections)));
        return Assert.IsType<Db1Document>(TdbFile.Open(stream)).ReadModel();

        static byte[] Identity(int id, int type)
        {
            var row = new byte[72];
            Synthetic.Le32(id).CopyTo(row, 0);
            Synthetic.Le32(type).CopyTo(row, 28);
            return row;
        }

        static byte[] Part(int id)
        {
            var row = new byte[64];
            Synthetic.Le32(id).CopyTo(row, 0);
            Synthetic.Le32(1).CopyTo(row, 12);
            Synthetic.Le32(2).CopyTo(row, 16);
            return row;
        }

        static byte[] Point(int id, double x)
        {
            var row = new byte[32];
            Synthetic.Le32(id).CopyTo(row, 0);
            Synthetic.Le64(BitConverter.DoubleToUInt64Bits(x)).CopyTo(row, 8);
            return row;
        }

        static byte[] Relation(int id, int kind, int target, int operand)
        {
            var row = new byte[60];
            Synthetic.Le32(id).CopyTo(row, 0);
            Synthetic.Le32(kind).CopyTo(row, 4);
            Synthetic.Le32(target).CopyTo(row, 8);
            Synthetic.Le32(operand).CopyTo(row, 12);
            return row;
        }
    }

    [Fact]
    public void Read_ConvertsTeklaModelToValidSceneDocument()
    {
        var model = CreateSyntheticModel();
        var result = TdbSceneReader.Read(model, new TdbSceneOptions { ModelKey = "test_model.db1" });

        // Contract validation: MUST have 0 errors and 0 warnings
        var diagnostics = result.Document.Validate();
        Assert.Empty(diagnostics);

        // Verify Model metadata
        var sceneModel = Assert.Single(result.Document.Models);
        Assert.Equal("test_model.db1", sceneModel.Key);
        Assert.Equal("test_model.db1", sceneModel.Name);
        Assert.Equal("db1", sceneModel.SourceFormat);
        Assert.Equal("mm", sceneModel.SourceLengthUnit);
        Assert.Equal("Tekla Structures", sceneModel.Application);
        Assert.StartsWith("TdbIO.Scene", sceneModel.Producer);
        Assert.Equal(0.001, result.MetresPerUnit);

        // Verify Element counts
        Assert.Equal(5, result.ElementCount); // 1 assembly + 2 parts + 1 bolt + 1 weld
        Assert.True(result.ElementsWithGeometry >= 2);

        // Verify Root model element
        var rootElem = Assert.Single(result.Document.Elements, e => e.Kind == SceneNodeKind.Model);
        Assert.Equal(1L, rootElem.Id);
        Assert.Null(rootElem.ParentId);

        // Verify Assembly element
        var asmElem = Assert.Single(result.Document.Elements, e => e.Kind == SceneNodeKind.Group);
        Assert.Equal(1L, asmElem.ParentId);
        Assert.Equal("Assembly", asmElem.Category);
        Assert.Contains("ROOF_BEAM_ASM", asmElem.Name);
        Assert.NotEmpty(asmElem.PropertySetIds);

        // Verify Parts elements
        var partElems = result.Document.Elements.Where(e => e.Category == "Part").ToList();
        Assert.Equal(2, partElems.Count);

        var beamElem = Assert.Single(partElems, p => p.TypeName == "HEA300");
        Assert.Equal(asmElem.Id, beamElem.ParentId); // Child of assembly
        Assert.NotEmpty(beamElem.PropertySetIds);

        var colElem = Assert.Single(partElems, p => p.TypeName == "HEB300");
        Assert.Equal(1L, colElem.ParentId); // Standalone part, child of root model

        // Verify PropertySets
        var partPset = Assert.Single(result.Document.PropertySets, p => p.Key == "tekla:part" && p.Properties.Any(prop => prop.Name == "Profile" && prop.Value.Text == "HEA300"));
        var lengthProp = Assert.Single(partPset.Properties, p => p.Name == "Length");
        Assert.Equal(SceneValueKind.Number, lengthProp.Value.Kind);
        Assert.Equal(6.0, lengthProp.Value.Number); // 6000 mm -> 6.0 m
        Assert.Equal("m", lengthProp.Value.Unit);

        // Verify Geometries & Instances
        Assert.NotEmpty(result.Document.Geometries);
        Assert.NotEmpty(result.Document.Instances);

        foreach (var geom in result.Document.Geometries)
        {
            Assert.Equal(SceneTopology.Triangles, geom.Topology);
            Assert.Equal(geom.Vertices.Count, geom.Normals?.Count);
            Assert.True(geom.Indices.Count % 3 == 0);
        }

        // Verify Materials & Colors
        Assert.NotEmpty(result.Document.Materials);
        var instance = Assert.Single(result.Document.Instances, i => i.ElementId == beamElem.Id);
        Assert.NotNull(instance.MaterialId);
        Assert.NotNull(instance.Color);
    }

    [Fact]
    public void Read_LeavesCreatedAtNullAndWritesStableSceneJson()
    {
        var model = CreateSyntheticModel();
        var options = new TdbSceneOptions { ModelKey = "test_model.db1" };
        var first = TdbSceneReader.Read(model, options);
        var second = TdbSceneReader.Read(model, options);

        Assert.Null(Assert.Single(first.Document.Models).CreatedAt);
        Assert.Null(Assert.Single(second.Document.Models).CreatedAt);
        using var firstJson = new MemoryStream();
        using var secondJson = new MemoryStream();
        SceneJson.Write(first.Document, firstJson);
        SceneJson.Write(second.Document, secondJson);
        Assert.Equal(firstJson.ToArray(), secondJson.ToArray());
    }

    [Fact]
    public void SceneJson_Roundtrip_SucceedsAndValidates()
    {
        var model = CreateSyntheticModel();
        var result = TdbSceneReader.Read(model, new TdbSceneOptions { ModelKey = "building.db1" });

        using var ms = new MemoryStream();
        SceneJson.Write(result.Document, ms);
        ms.Position = 0;

        var roundtripDoc = SceneJson.Read(ms);
        Assert.NotNull(roundtripDoc);
        Assert.Equal("building.db1", roundtripDoc.Title);
        Assert.Empty(roundtripDoc.Validate());
    }

    [Fact]
    public void Read_RejectsNonFiniteProfile()
    {
        var p0 = new ModelPoint(1, 0, 0, 0);
        var p1 = new ModelPoint(2, 6000, 0, 0);
        var beam = new ModelPart(
            id: 101,
            guid: Guid.NewGuid(),
            type: 1,
            subtype: 0,
            phase: 1,
            parentId: null,
            assemblyId: null,
            name: "BEAM",
            profile: "PLNaN*200",
            material: "S355J2",
            prefix: "B",
            startNumber: 1,
            positionNumber: 1,
            @class: 3,
            finish: "",
            startPoint: p0,
            endPoint: p1,
            length: 6000,
            coordinateSystem: null);

        var doc = Db1Document.Create(TdbIO.Tests.Synthetic.Db1Payload([]));
        var model = new TeklaModel(doc, Guid.NewGuid(), assemblies: [], parts: [beam], bolts: [], welds: [], objects: [beam]);

        Assert.Throws<InvalidDataException>(() => TdbSceneReader.Read(model));
    }

    [Fact]
    public void Read_AcceptsFiniteCustomProfileWithSubstrings()
    {
        var p0 = new ModelPoint(1, 0, 0, 0);
        var p1 = new ModelPoint(2, 6000, 0, 0);
        var beam = new ModelPart(
            id: 101,
            guid: Guid.NewGuid(),
            type: 1,
            subtype: 0,
            phase: 1,
            parentId: null,
            assemblyId: null,
            name: "BEAM",
            profile: "CUSTOM_NANO200",
            material: "S355J2",
            prefix: "B",
            startNumber: 1,
            positionNumber: 1,
            @class: 3,
            finish: "",
            startPoint: p0,
            endPoint: p1,
            length: 6000,
            coordinateSystem: null);

        var doc = Db1Document.Create(TdbIO.Tests.Synthetic.Db1Payload([]));
        var model = new TeklaModel(doc, Guid.NewGuid(), assemblies: [], parts: [beam], bolts: [], welds: [], objects: [beam]);

        var result = TdbSceneReader.Read(model);
        Assert.NotNull(result);
        Assert.Empty(result.Document.Validate());
    }

    [Fact]
    public void Read_ProfilesWithDimensionsReportNoGeometryFindings()
    {
        var result = TdbSceneReader.Read(CreateSyntheticModel(), new TdbSceneOptions { ModelKey = "test_model.db1" });

        // Both parts got a proxy box, counted once for all of them; neither has default dimensions.
        Assert.Equal(2, result.PartCount);
        Assert.Equal(2, result.ElementsWithGeometry);
        Assert.Empty(result.GeometryDiagnostics);
    }

    [Fact]
    public void ReportsAnOverlappingFoldWithoutCreatingAProxy()
    {
        var model = SinglePartModel("BPL", new(1, 0, 0, 0), new(2, 100, 0, 0),
            type: 2, subtypeOverride: 2, hasOverlappingBentPlateFold: true);
        var result = TdbSceneReader.Read(model);

        Assert.Equal(1, result.PartCount);
        Assert.Equal(0, result.ProxyBoxCount);
        var part = Assert.Single(result.Document.Elements, element => element.Category == "Part");
        Assert.Empty(result.Document.Instances);
        Assert.Empty(result.Document.Geometries);
        var diagnostic = Assert.Single(result.GeometryDiagnostics);
        Assert.Equal(TdbGeometryDiagnosticKind.NoGeometry, diagnostic.Kind);
        Assert.Equal(part.Id, diagnostic.ElementId);
        Assert.Equal(part.SourceId, diagnostic.SourceId);
        Assert.Contains("inner miter extends beyond the outgoing leg", diagnostic.Message);
        Assert.Empty(result.Document.Validate());
    }

    [Fact]
    public void ExplicitCatalogSuppliesDimensionsForAProxyBox()
    {
        const string profile = "CUSTOM";
        using var stream = new MemoryStream(Synthetic.Gzip(Synthetic.ProfileCatalogPayload(
            [Synthetic.CatalogName(7, Synthetic.Ascii(profile))],
            Synthetic.CatalogProperty(7, 2, 267), Synthetic.CatalogProperty(7, 3, 134))));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));
        var model = SinglePartModel(profile, new ModelPoint(1, 0, 0, 0), new ModelPoint(2, 6000, 0, 0));
        var result = TdbSceneReader.Read(model, new TdbSceneOptions { ProfileCatalog = catalog });

        var vertices = Assert.Single(result.Document.Geometries).Vertices;
        Assert.Equal(0.067, vertices.Max(vertex => vertex.Y), 12);
        Assert.Equal(0.1335, vertices.Max(vertex => vertex.Z), 12);
        Assert.Equal(1, result.ProxyBoxCount);
        Assert.Empty(result.GeometryDiagnostics);
    }

    [Fact]
    public void ProxyBoxUsesVerifiedImperialSectionExtents()
    {
        const string profile = "W14X82";
        using var stream = new MemoryStream(Synthetic.Gzip(Synthetic.ProfileCatalogPayload(
            [Synthetic.CatalogName(7, Synthetic.Ascii(profile), field12: 20)],
            [Synthetic.CatalogProperty(7, 2, 20), Synthetic.CatalogProperty(7, 3, 10),
             Synthetic.CatalogProperty(7, 4, 6), Synthetic.CatalogProperty(7, 5, 100),
             Synthetic.CatalogProperty(7, 6, 200), Synthetic.CatalogProperty(7, 14, 3400),
             Synthetic.CatalogProperty(7, 939941, 30)],
            [Synthetic.CatalogDefinition(profile)])));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));
        var model = SinglePartModel(profile, new ModelPoint(1, 0, 0, 0), new ModelPoint(2, 6000, 0, 0));
        var result = TdbSceneReader.Read(model, new TdbSceneOptions { ProfileCatalog = catalog });

        var vertices = Assert.Single(result.Document.Geometries).Vertices;
        Assert.Equal(0.1, vertices.Max(vertex => vertex.Y) - vertices.Min(vertex => vertex.Y), 12);
        Assert.Equal(0.2, vertices.Max(vertex => vertex.Z) - vertices.Min(vertex => vertex.Z), 12);
        Assert.Equal(1, result.ProxyBoxCount);
        Assert.Empty(result.GeometryDiagnostics);
    }

    [Theory]
    [InlineData(0.0, 0.0, true)]
    [InlineData(0.5, 0.0, true)]
    [InlineData(-0.5, 0.0, true)]
    [InlineData(0.5, -0.5, true)]
    [InlineData(0.0, 0.0, false)]
    public void ExtrudesAnISectionAtItsResolvedCenter(double heightFactor, double widthFactor, bool resolved)
    {
        const string name = "SECTION";
        using var stream = new MemoryStream(Synthetic.Gzip(Synthetic.ProfileCatalogPayload(
            [Synthetic.CatalogName(7, Synthetic.Ascii(name))],
            [Synthetic.CatalogProperty(7, 2, 200), Synthetic.CatalogProperty(7, 3, 100), Synthetic.CatalogProperty(7, 4, 6),
             Synthetic.CatalogProperty(7, 5, 10), Synthetic.CatalogProperty(7, 6, 10), Synthetic.CatalogProperty(7, 7, 3166)],
            [Synthetic.CatalogDefinition(name)])));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));
        var frame = new ModelPartFrame(new(0, 0, 0), new(3, new(1, 0, 0), new(0, 1, 0)));
        var model = SinglePartModel(name, new ModelPoint(1, 0, 0, 0), new ModelPoint(2, 4000, 0, 0),
            type: 2, frame: frame, placement: resolved ? new(heightFactor, widthFactor) : null);
        var result = TdbSceneReader.Read(model, new TdbSceneOptions { ProfileCatalog = catalog });
        Assert.Equal(resolved ? 1 : 0, result.CatalogISectionCount);
        Assert.Equal(resolved ? 0 : 1, result.ProxyBoxCount);

        var mesh = Assert.Single(result.Document.Geometries);
        if (resolved)
        {
            double y = heightFactor * 0.2;
            double z = widthFactor * 0.1;
            Assert.Equal(4, mesh.Vertices.Max(v => v.X), 12);
            Assert.Equal(y + 0.1, mesh.Vertices.Max(v => v.Y), 12);
            Assert.Equal(z + 0.05, mesh.Vertices.Max(v => v.Z), 12);
            Assert.Equal(332, mesh.Indices.Count / 3);
            Assert.Contains(mesh.Vertices, v => Math.Abs(v.Y - (y + 0.09)) < 1e-12 &&
                Math.Abs(v.Z - (z + 0.013)) < 1e-12);
        }
        else
        {
            Assert.Equal(36, mesh.Indices.Count);
        }
    }

    [Theory]
    [InlineData(0, null, false)]
    [InlineData(10, null, false)]
    [InlineData(10, 25d, false)]
    [InlineData(10, -2d, false)]
    [InlineData(10, 12d, false)]
    [InlineData(10, 12d, true)]
    public void RespectsTheCatalogISectionShapeAndItsFittedEnds(double rootRadius, double? endFitting, bool tilted)
    {
        const string name = "SECTION";
        double flangeArea = 2 * 100 * 10;
        double webArea = (200 - 2 * 10) * 6;
        double nominalArea = flangeArea + webArea + 4 * rootRadius * rootRadius * (1 - Math.PI / 4);
        using var stream = new MemoryStream(Synthetic.Gzip(Synthetic.ProfileCatalogPayload(
            [Synthetic.CatalogName(7, Synthetic.Ascii(name))],
            [Synthetic.CatalogProperty(7, 2, 200), Synthetic.CatalogProperty(7, 3, 100), Synthetic.CatalogProperty(7, 4, 6),
             Synthetic.CatalogProperty(7, 5, 10), Synthetic.CatalogProperty(7, 6, rootRadius),
             Synthetic.CatalogProperty(7, 7, nominalArea)],
            [Synthetic.CatalogDefinition(name)])));
        var options = new TdbSceneOptions { ProfileCatalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream)) };
        ModelVector3D[] lower = [new(0, 0, 0), new(400, 0, 0), new(400, 400, 0), new(0, 400, 0)];
        var axis = Rotate(new(0, 0, 1));
        var plate = new ModelPlateGeometry(20, axis, lower.Select(Rotate).ToArray(),
            lower.Select(point => Rotate(point with { Z = 20 })).ToArray());
        var model = SinglePartModel("PL20", null, null, type: 2, plate: plate);
        var start = Rotate(new(200, 200, -40));
        var end = Rotate(new(200, 200, 30));
        var toolModel = SinglePartModel(name, new(1, start.X, start.Y, start.Z), new(2, end.X, end.Y, end.Z),
            type: 11, frame: new(start, new(7, axis, new(1, 0, 0))), defaultPosition: true);
        if (endFitting is double height) SetPlaneOperations(toolModel, (9, Rotate(new(200, 200, height)), axis));
        var tool = Assert.Single(toolModel.Parts);
        tool.StoredPlaneOperationCount = tool.PlaneOperations.Count;
        var host = Assert.Single(model.Parts);
        var operation = new ModelPartGeometryOperation(new(100, 11, host.Id, tool.Id, "", 0), tool);
        host.GeometryOperations = [operation];

        var placed = Assert.IsType<ModelISectionMemberGeometry>(operation.ResolveISectionCutGeometry(options.ProfileCatalog));
        Assert.Equal(Rotate(new(200, 200, endFitting ?? 30)).Z, placed.EndCenter.Z, 10);
        var mesh = Assert.Single(TdbSceneReader.Read(model, options).Document.Geometries);
        double renderedRootArea = 4 * rootRadius * rootRadius * (1 - 9 * Math.Sin(Math.PI / 36));
        double cutVolume = (flangeArea + webArea + renderedRootArea) * Math.Clamp(endFitting ?? 30, 0, 20) / 1e9;
        Assert.Equal(0.0032 - cutVolume, ClosedVolume(mesh, new(axis.X, axis.Y, axis.Z)), 10);
        tool.StoredPlaneOperationCount++;
        Assert.Null(operation.ResolveISectionCutGeometry(options.ProfileCatalog));

        ModelVector3D Rotate(ModelVector3D point) => tilted
            ? new(point.X, 0.8 * point.Y - 0.6 * point.Z, 0.6 * point.Y + 0.8 * point.Z)
            : point;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AppliesAdjacentFinitePlCutsToACatalogISection(bool contour)
    {
        const string name = "SECTION";
        using var stream = new MemoryStream(Synthetic.Gzip(Synthetic.ProfileCatalogPayload(
            [Synthetic.CatalogName(7, Synthetic.Ascii(name))],
            [Synthetic.CatalogProperty(7, 2, 200), Synthetic.CatalogProperty(7, 3, 100), Synthetic.CatalogProperty(7, 4, 6),
             Synthetic.CatalogProperty(7, 5, 10), Synthetic.CatalogProperty(7, 6, 10), Synthetic.CatalogProperty(7, 7, 3166)],
            [Synthetic.CatalogDefinition(name)])));
        var options = new TdbSceneOptions { ProfileCatalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream)) };
        var frame = new ModelPartFrame(default, new(3, new(1, 0, 0), new(0, 1, 0)));
        var model = SinglePartModel(name, new(1, 0, 0, 0), new(2, 4000, 0, 0), type: 2, frame: frame, placement: new(0, 0));
        double original = ClosedVolume(Assert.Single(TdbSceneReader.Read(model, options).Document.Geometries));
        Assert.Single(model.Parts).GeometryOperations =
        [
            Tool(1, -32.5),
            Tool(2, 32.5),
        ];

        var result = TdbSceneReader.Read(model, options);
        Assert.Equal(1, result.CatalogISectionCount);
        Assert.Equal(original - 40 * 5 * 100 / 1e9, ClosedVolume(Assert.Single(result.Document.Geometries)), 10);

        ModelPartGeometryOperation Tool(int id, double z)
        {
            if (!contour)
                return StraightPlCutter(id, 800, 95, 110, 0, new(65, 40), new(0, 0, z, 20));

            ModelVector3D[] near =
            [
                new(800, 95, z - 32.5), new(840, 95, z - 32.5),
                new(840, 95, z + 32.5), new(800, 95, z + 32.5),
            ];
            var plate = new ModelPlateGeometry(15, new(0, 1, 0), near, near.Select(p => p with { Y = 110 }).ToArray());
            var tool = SinglePartModel("PL15", null, null, plate: plate, type: 11, subtypeOverride: 1);
            return new(new(id, 11, 0, 0, "", 0), Assert.Single(tool.Parts));
        }
    }

    [Theory]
    [InlineData(0.0005, 0, true)]
    [InlineData(0.002, 0, false)]
    [InlineData(0, 0.002, false)]
    public void ResolvesRectangularCutOnlyWhenTheToolReferencesAgree(double endDrift, double originDrift, bool resolved)
    {
        var model = SinglePartModel("PL70*14", new(1, 100, 0, 0), new(2, 110, endDrift, 0), type: 11,
            frame: new(new(100, 5 + originDrift, 0), new(3, new(1, 0, 0), new(0, 1, 0))),
            rectangularSection: new(70, 14), rectangularPlacement: new(0, 0, 5, 0));
        var geometry = Assert.Single(model.Parts).ResolveRectangularCutGeometry();
        if (!resolved)
        {
            Assert.Null(geometry);
            return;
        }

        Assert.Equal(new ModelRectangularMemberGeometry(new(70, 14), new(100, 5, 0), new(110, 5, 0),
            new(1, 0, 0), new(0, -1, 0), new(0, 0, 1)), geometry);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(16)]
    [InlineData(186)]
    public void ClosesStraightPlCutsThroughAnObliqueISectionCap(int orientation)
    {
        const string name = "SECTION";
        using var stream = new MemoryStream(Synthetic.Gzip(Synthetic.ProfileCatalogPayload(
            [Synthetic.CatalogName(7, Synthetic.Ascii(name))],
            [Synthetic.CatalogProperty(7, 2, 200), Synthetic.CatalogProperty(7, 3, 100), Synthetic.CatalogProperty(7, 4, 6),
             Synthetic.CatalogProperty(7, 5, 10), Synthetic.CatalogProperty(7, 6, 10), Synthetic.CatalogProperty(7, 7, 3166)],
            [Synthetic.CatalogDefinition(name)])));
        var options = new TdbSceneOptions { ProfileCatalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream)) };
        var (sin, cos) = Math.SinCos(orientation * 0.019);
        ModelVector3D origin = new(37000 + orientation * 1.3, 15000 + orientation * 0.17, -9000 + orientation * 0.89);
        ModelVector3D yAxis = new(0, cos, sin), zAxis = new(0, -sin, cos);
        var frame = new ModelPartFrame(origin, new(3, new(1, 0, 0), yAxis));
        var model = SinglePartModel(name, Point(1, origin), Point(2, At(4000, 0)), type: 2, frame: frame,
            placement: new(0, 0));
        var stock = Assert.Single(TdbSceneReader.Read(model, options).Document.Geometries);
        double before = ClosedVolume(stock, Vector3d.UnitX);
        double station = 200 + orientation * 0.37;
        ModelVector3D start = At(station, 95);
        var tool = SinglePartModel("PL", Point(1, start), Point(2, At(station, 110)), type: 11,
            frame: new(start, new(7, yAxis, zAxis)), rectangularSection: new(40, 25),
            rectangularPlacement: default(ModelRectangularSectionPlacement));
        Assert.Single(model.Parts).GeometryOperations = [new(new(1, 11, 0, 0, "", 0), Assert.Single(tool.Parts))];

        double after = ClosedVolume(Assert.Single(TdbSceneReader.Read(model, options).Document.Geometries), Vector3d.UnitX);
        // Welding can move exterior vertices by one grid step, changing the measured stock volume too.
        const double gridStepMetres = 1e-9;
        double area = 0;
        for (int i = 0; i < stock.Indices.Count; i += 3)
        {
            var a = stock.Vertices[stock.Indices[i]];
            var b = stock.Vertices[stock.Indices[i + 1]];
            var c = stock.Vertices[stock.Indices[i + 2]];
            area += Vector3d.Cross(b - a, c - a).Length / 2;
        }
        Assert.InRange(Math.Abs(before - after - 40 * 25 * 5 / 1e9), 0, area * gridStepMetres);

        ModelVector3D At(double x, double y) => new(origin.X + x, origin.Y + y * cos, origin.Z + y * sin);
        static ModelPoint Point(int id, ModelVector3D p) => new(id, p.X, p.Y, p.Z);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0.0)]
    [InlineData(0.2)]
    public void BuildsAndFitsATaperedISectionWithPerpendicularFlangeThickness(double? fittingSlope)
    {
        var frame = new ModelPartFrame(new(0, 60, 0), new(3, new(1, 0, 0), new(0, 1, 0)));
        var model = SinglePartModel("PHI", new(1, 0, 0, 0), new(2, 1000, 0, 0), type: 2, frame: frame,
            taperedISection: new(250, 160, 8, 12, 130, -20));
        var native = Assert.IsType<ModelTaperedSectionGeometry>(Assert.Single(model.Parts).ResolveTaperedISectionGeometry());
        Assert.Equal(12, native.StartContour.Count);
        Assert.Equal(12, native.EndContour.Count);
        Assert.Equal(new ModelVector3D(0, -20, -65), native.StartContour[0]);
        Assert.Equal(new ModelVector3D(1000, 140, -65), native.EndContour[5]);
        double station = 0, tilt = 0;
        if (fittingSlope is double k)
        {
            station = 200;
            tilt = k;
            double n = double.Hypot(1, k);
            SetPlaneOperations(model, (9, new(station, 0, 0), new(1 / n, 0, k / n)));
        }
        var fitted = Assert.IsType<ModelFittedTaperedSectionGeometry>(
            Assert.Single(model.Parts).ResolveFittedTaperedISectionGeometry());
        double normalLength = double.Hypot(1, tilt);
        Assert.Equal(new ModelVector3D(-1 / normalLength, 0, -tilt / normalLength), fitted.StartNormal);
        Assert.Equal(native.Axis, fitted.EndNormal);
        Assert.Equal(native.EndContour.ToArray(), fitted.EndContour.ToArray());
        for (int i = 0; i < fitted.StartContour.Count; i++)
        {
            var point = fitted.StartContour[i];
            Assert.Equal(station, point.X + tilt * point.Z, 10);
            Assert.Equal(native.StartContour[i].Z, point.Z, 10);
            Assert.Equal(native.StartContour[i].Y + (native.EndContour[i].Y - native.StartContour[i].Y) * point.X / 1000,
                point.Y, 10);
        }
        var result = TdbSceneReader.Read(model);
        var mesh = Assert.Single(result.Document.Geometries);

        double upperDepth = 12 * double.Hypot(1, 0.09);
        double meanHeight = (250 - 0.09 * station + 160) / 2;
        double volume = (1000 - station) * (122 * (12 + upperDepth) + 8 * meanHeight) +
            0.09 * tilt * tilt * 8 * 8 * 8 / 24;
        Assert.Equal(volume / 1e9, ClosedVolume(mesh), 12);
        Assert.Equal(1, result.TaperedISectionCount);
        Assert.Equal(0, result.ProxyBoxCount);
        Assert.Equal(-0.02, mesh.Vertices.Min(p => p.Y), 12);
        double firstX = (station - tilt * 65) / 1000;
        Assert.Equal(firstX, mesh.Vertices.Min(p => p.X), 12);
        Assert.Equal(0.23 - 0.09 * firstX, mesh.Vertices.Max(p => p.Y), 12);
        Assert.Equal(0.14, mesh.Vertices.Where(p => p.X == 1).Max(p => p.Y), 12);
        Assert.Contains(mesh.Normals!, n => Math.Abs(n.X / n.Y - 0.09) < 1e-12 && n.Y > 0);
    }

    [Theory]
    [InlineData(0, 0, 300, 700, true)]
    [InlineData(-4, 4, 350, 650, false)]
    [InlineData(0, 0, 500, 700, false)]
    public void ResolvesTwoTaperedFitsOnlyWhenTheEndsAreAssignedAndDoNotCross(
        double firstSlope, double lastSlope, double firstStation, double lastStation, bool resolved)
    {
        var model = SinglePartModel("PHI", new(1, 0, 0, 0), new(2, 1000, 0, 0), type: 2,
            frame: new(new(0, 60, 0), new(3, new(1, 0, 0), new(0, 1, 0))),
            taperedISection: new(250, 160, 8, 12, 130, -20));
        SetPlaneOperations(model, (9, new(firstStation, 0, 0), BackwardNormal(firstSlope)),
            (9, new(lastStation, 0, 0), BackwardNormal(lastSlope)));

        var fitted = Assert.Single(model.Parts).ResolveFittedTaperedISectionGeometry();
        Assert.Equal(resolved, fitted.HasValue);
        Assert.Equal(resolved ? 1 : 0, TdbSceneReader.Read(model).TaperedISectionCount);
        if (fitted is not { } geometry) return;
        Assert.Equal(new ModelVector3D(-1, 0, 0), geometry.StartNormal);
        Assert.Equal(new ModelVector3D(1, 0, 0), geometry.EndNormal);
        Assert.All(geometry.StartContour, point => Assert.Equal(firstStation, point.X, 10));
        Assert.All(geometry.EndContour, point => Assert.Equal(lastStation, point.X, 10));

        static ModelVector3D BackwardNormal(double slope)
        {
            double length = double.Hypot(1, slope);
            return new(-1 / length, 0, -slope / length);
        }
    }

    [Fact]
    public void RejectsATaperedFitParallelToASlopingEdge()
    {
        var model = SinglePartModel("PHI", new(1, 0, 0, 0), new(2, 1000, 0, 0), type: 2,
            frame: new(new(0, 60, 0), new(3, new(1, 0, 0), new(0, 1, 0))),
            taperedISection: new(250, 160, 8, 12, 130, -20));
        double length = double.Hypot(1, 0.09);
        SetPlaneOperations(model, (9, new(200, 0, 0), new(0.09 / length, 1 / length, 0)));

        var part = Assert.Single(model.Parts);
        Assert.NotNull(part.ResolveEndFittings()?.Start);
        Assert.Null(part.ResolveFittedTaperedISectionGeometry());
        Assert.Equal(0, TdbSceneReader.Read(model).TaperedISectionCount);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(60, false)]
    [InlineData(60, true)]
    public void BuildsAClosedCircularSectionWithTheCorrectEndArea(double inner, bool useCatalog)
    {
        var frame = new ModelPartFrame(new(0, 0, 0), new(3, new(1, 0, 0), new(0, 1, 0)));
        var model = SinglePartModel("SECTION", new(1, 0, 0, 0), new(2, 4000, 0, 0), type: 2, frame: frame,
            placement: new(0, 0), roundSection: useCatalog ? null : new(80, inner));
        var options = new TdbSceneOptions();
        if (useCatalog)
            options.ProfileCatalog = CircularProfileCatalog();
        var part = Assert.Single(model.Parts);
        if (useCatalog)
            Assert.Null(part.ResolveRoundMemberGeometry());
        Assert.Equal(new ModelRoundMemberGeometry(new(80, inner), default, new(4000, 0, 0),
            new(1, 0, 0), new(0, -1, 0), new(0, 0, 1)),
            part.ResolveRoundMemberGeometry(options.ProfileCatalog));
        var result = TdbSceneReader.Read(model, options);
        var mesh = Assert.Single(result.Document.Geometries);
        Assert.Equal(1, result.RoundSectionCount);
        Assert.Equal(0, result.ProxyBoxCount);

        double area = MeasureClosedMeshEndArea(mesh);
        Assert.Equal(36 * Math.Sin(Math.Tau / 72) * (0.04 * 0.04 - Math.Pow(inner * 0.0005, 2)), area, 12);
    }

    [Theory]
    [InlineData(400, 0, 40)]
    [InlineData(0, 0, 0)]
    [InlineData(400, 80, 0)]
    public void RejectsUnsupportedCircularSectionsAndPlacements(double length, double inner, double positionFactor)
    {
        var frame = new ModelPartFrame(default, new(3, new(1, 0, 0), new(0, 1, 0)));
        var model = SinglePartModel("SECTION", new(1, 0, 0, 0), new(2, length, 0, 0), type: 2, frame: frame,
            placement: new(0, positionFactor), roundSection: new(80, inner));
        Assert.Null(Assert.Single(model.Parts).ResolveRoundMemberGeometry());
    }

    [Theory]
    [InlineData(false, true, false, 0)]
    [InlineData(false, false, true, 0)]
    [InlineData(true, true, true, 0)]
    [InlineData(false, true, true, 1)]
    public void DrawsOnlyVerifiedStraightBarsWithAnExplicitCatalog(bool withHook, bool geometry, bool useCatalog, int count)
    {
        using var db1 = new MemoryStream(Synthetic.StraightReinforcementDb1(withHook));
        using var catalogFile = new MemoryStream("TEST GRADE SIZE U 16 20"u8.ToArray());
        var document = Assert.IsType<Db1Document>(TdbFile.Open(db1));
        var result = TdbSceneReader.Read(document.ReadModel(), new TdbSceneOptions
        {
            GenerateGeometry = geometry,
            ReinforcementCatalog = useCatalog ? ReinforcementCatalog.Read(catalogFile) : null,
        });

        Assert.Equal(0, result.ProxyBoxCount);
        Assert.Equal(count, result.StraightReinforcementCount);
        Assert.Equal(count, result.Document.Geometries.Count);
        if (count == 0) return;

        var bar = Assert.Single(result.Document.Elements, element => element.Category == "Reinforcement");
        Assert.Contains(result.Document.Elements, element => element.Id == bar.ParentId && element.Category == "Part");
        var mesh = Assert.Single(result.Document.Geometries);
        var instance = Assert.Single(result.Document.Instances);
        Assert.Equal(bar.Id, instance.ElementId);
        Assert.Equal(new IOScene.RgbaColor(231, 83, 92), instance.Color);
        Assert.Equal(0, mesh.Vertices.Min(v => v.X), 12);
        Assert.Equal(2, mesh.Vertices.Max(v => v.X), 12);
        Assert.Equal(36 * Math.Sin(Math.Tau / 72) * 0.01 * 0.01,
            AssertClosedAndMeasureCap(mesh, Vector3d.UnitX), 12);
    }

    [Fact]
    public void NestsReinforcementUnderItsSavedAssemblyWhenItHasNoHost()
    {
        using var db1 = new MemoryStream(Synthetic.StraightReinforcementDb1(inAssembly: true));
        using var catalog = new MemoryStream("TEST GRADE SIZE U 16 20"u8.ToArray());
        var model = Assert.IsType<Db1Document>(TdbFile.Open(db1)).ReadModel();
        var result = TdbSceneReader.Read(model, new TdbSceneOptions { ReinforcementCatalog = ReinforcementCatalog.Read(catalog) });

        var assembly = Assert.Single(result.Document.Elements, element => element.Category == "Assembly");
        var bar = Assert.Single(result.Document.Elements, element => element.Category == "Reinforcement");
        Assert.Equal(assembly.Id, bar.ParentId);
        Assert.Equal(bar.Id, Assert.Single(result.Document.Instances).ElementId);
        var properties = Assert.Single(result.Document.PropertySets, set => set.Id == Assert.Single(bar.PropertySetIds));
        var membership = Assert.Single(properties.Properties, property => property.Key == "tekla:reinforcement:assembly");
        Assert.Equal(SceneValue.FromText(assembly.Name), membership.Value);
    }

    [Fact]
    public void SharesOneMeshAcrossTheNativeStraightReinforcementGroupPositions()
    {
        using var db1 = new MemoryStream(Synthetic.StraightReinforcementGroupDb1(3, [250, 0, 0]));
        using var catalog = new MemoryStream("TEST GRADE SIZE U 16 20"u8.ToArray());
        var file = Assert.IsType<Db1Document>(TdbFile.Open(db1));
        var result = TdbSceneReader.Read(file.ReadModel(), new TdbSceneOptions
        {
            ReinforcementCatalog = ReinforcementCatalog.Read(catalog),
        });

        Assert.Equal(1, result.StraightReinforcementGroupCount);
        Assert.Equal(0, result.ProxyBoxCount);
        var bar = Assert.Single(result.Document.Elements, e => e.Category == "Reinforcement");
        var mesh = Assert.Single(result.Document.Geometries);
        Assert.All(result.Document.Instances, instance =>
        {
            Assert.Equal(bar.Id, instance.ElementId);
            Assert.Equal(mesh.Id, instance.GeometryId);
            Assert.Equal(new IOScene.RgbaColor(231, 83, 92), instance.Color);
        });
        var translations = result.Document.Instances.Select(i => Assert.IsType<Transform3d>(i.Transform).Translation).ToArray();
        Assert.Equal([0, -0.2, -0.4, -0.6], translations.Select(p => Math.Round(p.X, 12)));
        Assert.All(translations, p => Assert.Equal(new Vector3d(p.X, 0, 0), p));
    }

    [Fact]
    public void PlacesBothBarsOfACenteredPairAtTheirSavedStations()
    {
        using var db1 = new MemoryStream(Synthetic.StraightReinforcementGroupDb1(2, [2],
            localZStations: (37.5, -37.5)));
        using var catalog = new MemoryStream("TEST GRADE SIZE U 16 20"u8.ToArray());
        var file = Assert.IsType<Db1Document>(TdbFile.Open(db1));
        var result = TdbSceneReader.Read(file.ReadModel(), new TdbSceneOptions
        {
            ReinforcementCatalog = ReinforcementCatalog.Read(catalog),
        });

        Assert.Equal(1, result.StraightReinforcementGroupCount);
        var mesh = Assert.Single(result.Document.Geometries);
        Assert.All(result.Document.Instances, instance => Assert.Equal(mesh.Id, instance.GeometryId));
        Assert.Equal([new Vector3d(0, 0, 0.0375), new Vector3d(0, 0, -0.0375)],
            result.Document.Instances.Select(i => Assert.IsType<Transform3d>(i.Transform).Translation));
    }

    [Fact]
    public void InstancesExactSpacingAtItsNonuniformOffsetsIncludingTheFirstBar()
    {
        using var db1 = new MemoryStream(Synthetic.StraightReinforcementGroupDb1(1, [100, 250, 150], 75));
        using var catalog = new MemoryStream("TEST GRADE SIZE U 16 20"u8.ToArray());
        var file = Assert.IsType<Db1Document>(TdbFile.Open(db1));
        var result = TdbSceneReader.Read(file.ReadModel(), new TdbSceneOptions
        {
            ReinforcementCatalog = ReinforcementCatalog.Read(catalog),
        });

        var mesh = Assert.Single(result.Document.Geometries);
        Assert.Equal(1, result.StraightReinforcementGroupCount);
        Assert.All(result.Document.Instances, instance => Assert.Equal(mesh.Id, instance.GeometryId));
        var offsets = result.Document.Instances.Select(i => Assert.IsType<Transform3d>(i.Transform).Translation.Z);
        Assert.Equal([-0.075, -0.175, -0.425, -0.575], offsets.Select(value => Math.Round(value, 12)));
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    public void SweepsAndInstancesElbowsUsingTheirNativeCenterline(bool group, int mode)
    {
        using var db1 = new MemoryStream(Synthetic.ElbowReinforcementDb1(group, groupMode: mode));
        using var catalog = new MemoryStream("TEST GRADE SIZE U 16 20"u8.ToArray());
        var file = Assert.IsType<Db1Document>(TdbFile.Open(db1));
        var result = TdbSceneReader.Read(file.ReadModel(), new TdbSceneOptions
        {
            ReinforcementCatalog = ReinforcementCatalog.Read(catalog),
        });

        Assert.Equal(group ? 0 : 1, result.BentReinforcementCount);
        Assert.Equal(group ? 1 : 0, result.BentReinforcementGroupCount);
        Assert.Equal(0, result.ProxyBoxCount);
        var mesh = Assert.Single(result.Document.Geometries);
        Assert.All(result.Document.Instances, instance => Assert.Equal(mesh.Id, instance.GeometryId));
        const double radius = 0.01;
        double area = 36 * Math.Sin(Math.Tau / 72) * radius * radius;
        Assert.Equal(area, AssertClosedAndMeasureCap(mesh, group ? new(0, -1, 0) : new(-1, 0, 0)), 12);
        if (group)
        {
            var translations = result.Document.Instances.Select(i => Math.Round(i.Transform!.Value.Translation.Z, 12));
            Assert.Equal(mode == 1 ? [-0.075d, -0.175, -0.425, -0.575] : [0d, -0.6], translations);
        }
        else
        {
            Assert.Null(Assert.Single(result.Document.Instances).Transform);
        }
    }

    [Fact]
    public void PreservesTheCircularSectionThroughAThreeDimensionalTurn()
    {
        var group = new ModelReinforcement(default(ObjectRow) with { Id = 1, Type = 47, Subtype = 1 }, 0, null, null, null)
        {
            Grade = "GRADE",
            Size = "SIZE",
            Hooks = [default, default],
            BendRadii = [16],
            ReferencePath = [default, new(200, 0, 0), new(200, 200, 0), new(200, 200, 200), new(400, 200, 200), new(400, 400, 200)],
            Distribution = new(1, [100], [default, new(0, 0, 100), default, default]),
            PolylineReferenceNormal = new(0, 0, 1),
            GroupPlacementCandidate = new(2, new ModelVector3D(0, 0, 100)),
        };
        using var input = new MemoryStream(Synthetic.Gzip(Synthetic.Db1TablesPayload(Synthetic.Db1Section(null, 4, [1]))));
        var model = new TeklaModel(Assert.IsType<Db1Document>(TdbFile.Open(input)), Guid.Empty, [], [], [], [], [group])
        {
            Reinforcements = [group],
        };
        using var catalog = new MemoryStream("TEST GRADE SIZE U 8 10"u8.ToArray());
        var result = TdbSceneReader.Read(model, new TdbSceneOptions
        {
            ReinforcementCatalog = ReinforcementCatalog.Read(catalog),
        });

        var mesh = Assert.Single(result.Document.Geometries);
        var ring = Assert.Single(mesh.Vertices.Chunk(72), r => r.All(p => Math.Abs(p.Z - 0.021) < 1e-10));
        Assert.All(ring, p => Assert.Equal(0.005, double.Hypot(p.X - 0.2, p.Y - 0.2), 10));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(5, false)]
    public void UsesOneClosedMeshForAllBarsInACountedUGroup(int count, bool inline)
    {
        using var db1 = new MemoryStream(Synthetic.CountedUReinforcementGroupDb1(count, inline));
        using var catalog = new MemoryStream("TEST GRADE SIZE U 16 20"u8.ToArray());
        var file = Assert.IsType<Db1Document>(TdbFile.Open(db1));
        var result = TdbSceneReader.Read(file.ReadModel(), new TdbSceneOptions
        {
            ReinforcementCatalog = ReinforcementCatalog.Read(catalog),
        });

        Assert.Equal(1, result.BentReinforcementGroupCount);
        Assert.Equal(count, result.Document.Instances.Count);
        var mesh = Assert.Single(result.Document.Geometries);
        Assert.All(result.Document.Instances, instance => Assert.Equal(mesh.Id, instance.GeometryId));
        var last = Assert.IsType<Transform3d>(result.Document.Instances[^1].Transform).Translation;
        Assert.Equal(count == 1 ? 0 : -0.6, last.Z, 12);
        double area = 2 * 36 * Math.Sin(Math.Tau / 72) * 0.01 * 0.01;
        Assert.Equal(area, AssertClosedAndMeasureCap(mesh, new(1, 0, 0)), 12);
    }

    [Fact]
    public void SweepsACappedCircularSectionAlongTheNativeReinforcementBends()
    {
        using var db1 = new MemoryStream(Synthetic.BentReinforcementDb1());
        using var catalog = new MemoryStream("TEST GRADE SIZE U 16 20"u8.ToArray());
        var file = Assert.IsType<Db1Document>(TdbFile.Open(db1));
        var result = TdbSceneReader.Read(file.ReadModel(), new TdbSceneOptions
        {
            ReinforcementCatalog = ReinforcementCatalog.Read(catalog),
        });

        Assert.Equal(1, result.BentReinforcementCount);
        Assert.Equal(0, result.StraightReinforcementCount);
        Assert.Equal(0, result.ProxyBoxCount);
        var mesh = Assert.Single(result.Document.Geometries);
        double area = 36 * Math.Sin(Math.Tau / 72) * 0.01 * 0.01;
        Assert.Equal(2 * area, AssertClosedAndMeasureCap(mesh, new(0, 1, 0)), 12);
        Assert.Equal(-0.07, mesh.Vertices.Min(v => v.X), 12);
        Assert.Equal(0.17, mesh.Vertices.Max(v => v.X), 12);
        Assert.Equal(-0.01, mesh.Vertices.Min(v => v.Y), 12);
        Assert.Equal(0.25, mesh.Vertices.Max(v => v.Y), 12);
    }

    [Theory]
    [InlineData(16, 0, true)]
    [InlineData(16, 5, false)]
    [InlineData(22, 0, false)]
    public void JoinsAnOctagonalExtensionBeforeASolidQuarterBend(double diameter, double gap, bool joined)
    {
        var axes = new CoordsysAxesRow(3, new(1, 0, 0), new(0, 1, 0));
        var path = new ModelPolybeamPath([new(0, 0, 0), new(80, 0, 0), new(100, 20, 0), new(100, 100, 0)],
            new(1, new(80, 20, 0), new(0, 0, 1), 20, Math.PI / 2));
        var host = Assert.Single(SinglePartModel("RB20", new(1, 0, 0, 0), new(2, 100, 0, 0), type: 2,
            frame: new(default, axes), roundSection: new(20, 0), polybeamPath: path).Parts);
        var operand = Assert.Single(SinglePartModel("RB", new(3, -40, 0, 0), new(4, -gap, 0, 0), type: 38,
            frame: new(new(-40, 0, 0), axes), placement: new(0, 0), roundSection: new(diameter, 0), id: 102).Parts);
        host.GeometryOperations = [new(new(1, 38, host.Id, operand.Id, "", 0), operand)];
        var model = new TeklaModel(Db1Document.Create(Synthetic.Db1Payload([])), Guid.NewGuid(),
            [], [host, operand], [], [], [host, operand]);

        var extensions = model.ResolveRoundPolybeamExtensions();
        Assert.Equal(joined ? 1 : 0, extensions.Count);
        if (joined)
            Assert.Equal(new ModelRoundPolybeamExtension(operand.Id, new(-40, 0, 0), 8), extensions[host.Id]);

        var result = TdbSceneReader.Read(model);
        Assert.Equal(joined ? 1 : 2, result.PartCount);
        Assert.Equal(joined ? 0 : 1, result.ProxyBoxCount);
        Assert.Equal(1, result.RoundSectionCount);
        var hostMesh = result.Document.Geometries[0];
        double bodyLength = 160 + 80 * Math.Sin(Math.PI / 8);
        double volume = 2 * Math.Sqrt(2) * (100 * bodyLength + (joined ? 64 * 40 : 0));
        Assert.Equal(volume / 1e9, ClosedVolume(hostMesh, -Vector3d.UnitX), 12);
        Assert.Equal(joined ? -0.04 : 0, hostMesh.Vertices.Min(point => point.X), 12);
    }

    [Theory]
    [InlineData(16, 0, true)]
    [InlineData(16, 5, false)]
    [InlineData(22, 0, false)]
    public void JoinsAConfirmedNarrowerRoundOperandAtTheHostEnd(double diameter, double gap, bool joined)
    {
        var axes = new CoordsysAxesRow(3, new(1, 0, 0), new(0, 1, 0));
        var host = Assert.Single(SinglePartModel("D20", new(1, 0, 0, 0), new(2, 400, 0, 0), type: 2,
            frame: new(default, axes), placement: new(0, 0), roundSection: new(20, 0)).Parts);
        var operand = Assert.Single(SinglePartModel("D", new(2, 400 + gap, 0, 0), new(3, 600, 0, 0), type: 38,
            frame: new(new(400 + gap, 0, 0), axes), placement: new(0, 0), roundSection: new(diameter, 0),
            id: 102).Parts);
        host.GeometryOperations = [new(new(1, 38, host.Id, operand.Id, "", 0), operand)];
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var model = new TeklaModel(doc, Guid.NewGuid(), assemblies: [], parts: [operand, host], bolts: [], welds: [],
            objects: [operand, host]);

        var extensions = model.ResolveRoundExtensions();
        if (joined)
        {
            var extension = Assert.Single(extensions);
            Assert.Equal(host.Id, extension.Key);
            Assert.Equal(new ModelRoundExtension(operand.Id, new(0, 0, 0), new(400, 0, 0), new(600, 0, 0),
                new(1, 0, 0), new(0, 0, 1), new(0, -1, 0), 10, 8), extension.Value);

            var sharedHost = Assert.Single(SinglePartModel("D20", null, null, id: 103).Parts);
            sharedHost.GeometryOperations = [new(new(2, 38, sharedHost.Id, operand.Id, "", 0), operand)];
            var sharedModel = new TeklaModel(doc, Guid.NewGuid(), [], [host, operand, sharedHost], [], [],
                [host, operand, sharedHost]);
            Assert.Empty(sharedModel.ResolveRoundExtensions());
        }
        else
        {
            Assert.Empty(extensions);
        }

        var result = TdbSceneReader.Read(model);
        Assert.Equal(1, result.RoundSectionCount);
        Assert.Equal(joined ? 1 : 2, result.PartCount);
        Assert.Equal(joined ? 0 : 1, result.ProxyBoxCount);
        if (!joined) return;

        var mesh = Assert.Single(result.Document.Geometries);
        double factor = 36 * Math.Sin(Math.Tau / 72);
        Assert.Equal(.600, mesh.Vertices.Max(p => p.X), 12);
        Assert.Equal(factor * (100 * 400 + 64 * 200) / 1e9, ClosedVolume(mesh, Vector3d.UnitX), 12);
    }

    [Theory]
    [InlineData(27d)]
    [InlineData(-27d)]
    public void ShiftsBothRoundSectionEndsAlongLocalDepth(double offset)
    {
        var frame = new ModelPartFrame(new(100 + offset, -40, 60), new(3, new(0, 1, 0), new(0, 0, 1)));
        var model = SinglePartModel("D80", new(1, 100, -40, 60), new(2, 100, 960, 60), type: 2, frame: frame,
            roundSection: new(80, 0), roundDepthOffset: offset);
        var member = Assert.IsType<ModelRoundMemberGeometry>(Assert.Single(model.Parts).ResolveRoundMemberGeometry());
        Assert.Equal(new ModelVector3D(100 + offset, -40, 60), member.StartCenter);
        Assert.Equal(new ModelVector3D(100 + offset, 960, 60), member.EndCenter);
        var result = TdbSceneReader.Read(model);
        var mesh = Assert.Single(result.Document.Geometries);

        Assert.Equal(1, result.RoundSectionCount);
        Assert.Equal(0, result.ProxyBoxCount);
        Assert.Equal((100 + offset - 40) / 1000, mesh.Vertices.Min(point => point.X), 12);
        Assert.Equal((100 + offset + 40) / 1000, mesh.Vertices.Max(point => point.X), 12);
        Assert.Equal(-0.040, mesh.Vertices.Min(point => point.Y), 12);
        Assert.Equal(0.960, mesh.Vertices.Max(point => point.Y), 12);
        Assert.Equal(36 * Math.Sin(Math.Tau / 72) * 0.04 * 0.04,
            ClosedVolume(mesh, Vector3d.UnitY), 12);
    }

    [Fact]
    public void ExtrudesACenteredCatalogRingWithAThroughHole()
    {
        var axes = new CoordsysAxesRow(3, new(1, 0, 0), new(0, 1, 0));
        var model = SinglePartModel(Synthetic.CenteredOutlineProfileName, new(1, 0, 0, 0), new(2, 1000, 0, 0),
            type: 2, frame: new(default, axes), catalogOutlinePosition: (0, 0));
        using var stream = new MemoryStream(Synthetic.Gzip(Synthetic.CenteredOutlinePayload()));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));

        var result = TdbSceneReader.Read(model, new TdbSceneOptions { ProfileCatalog = catalog });
        var mesh = Assert.Single(result.Document.Geometries);

        Assert.Equal(1, result.CatalogOutlineCount);
        Assert.Equal(0, result.ProxyBoxCount);
        double area = 18 * (20 * 20 - 8 * 8) * Math.Sin(Math.Tau / 36) * 1e-6;
        Assert.Equal(area, ClosedVolume(mesh, Vector3d.UnitX), 12);
    }

    [Theory]
    [InlineData(0, 0d)]
    [InlineData(1, 40d)]
    public void ExtrudesAStoredCatalogOutlineWithAThroughHole(int depth, double centerDepth)
    {
        var axes = new CoordsysAxesRow(3, new(1, 0, 0), new(0, 1, 0));
        var model = SinglePartModel(Synthetic.OutlineProfileName, new(1, 0, 0, 0), new(2, 1000, 0, 0),
            type: 2, frame: new(new(0, 30, centerDepth), axes), catalogOutlinePosition: (0.5, depth / 2.0));
        using var stream = new MemoryStream(Synthetic.Gzip(Synthetic.CatalogOutlinePayload()));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));
        var result = TdbSceneReader.Read(model, new TdbSceneOptions { ProfileCatalog = catalog });
        var mesh = Assert.Single(result.Document.Geometries);

        Assert.Equal(1, result.CatalogOutlineCount);
        Assert.Equal(0, result.ProxyBoxCount);
        Assert.Equal(164, mesh.Indices.Count / 3);
        double expectedArea = (80 * 60 - .5 * 15 * 15 - 18 * 8 * 8 * Math.Sin(Math.Tau / 36)) * 1e-6;
        Assert.Equal(expectedArea, ClosedVolume(mesh, Vector3d.UnitX), 12);
        Assert.Equal(0, mesh.Vertices.Min(point => point.Y), 12);
        Assert.Equal(0.060, mesh.Vertices.Max(point => point.Y), 12);
        Assert.Contains(mesh.Vertices, point => Math.Abs(point.Y - .060) < 1e-12 &&
            Math.Abs(point.Z - (25 + centerDepth) / 1000) < 1e-12);
        Assert.DoesNotContain(mesh.Vertices, point => Math.Abs(point.Y - .060) < 1e-12 &&
            Math.Abs(point.Z - (40 + centerDepth) / 1000) < 1e-12);
    }

    [Theory]
    [InlineData(16, 2779.19, 372531, 4957719, 2604799, true)]
    [InlineData(4, 2930.27, 393133, 5472735, 2827073, true)]
    [InlineData(0, 2944, 400000, 5520725, 2848085, true)]
    [InlineData(16, 2779.19, 372531, 4957719, 2604799, false)]
    public void ExtrudesCatalogRectangularHollowSectionsWithSharpOrRoundedCorners(
        double radius, double area, double coverArea, double momentX, double momentY, bool centered)
    {
        var frame = new ModelPartFrame(new(0, 0, 0), new(3, new(1, 0, 0), new(0, 1, 0)));
        var model = SinglePartModel("SECTION", new(1, 0, 0, 0), new(2, 4000, 0, 0), type: 2, frame: frame,
            placement: new(centered ? 0 : 0.5, 0));
        using var stream = new MemoryStream(Synthetic.Gzip(Synthetic.ProfileCatalogPayload(
            [Synthetic.CatalogName(7, Synthetic.Ascii("SECTION"))],
            [Synthetic.CatalogProperty(7, 2, 120), Synthetic.CatalogProperty(7, 3, 80),
             Synthetic.CatalogProperty(7, 486, 8), Synthetic.CatalogProperty(7, 651, radius),
             Synthetic.CatalogProperty(7, 7, area), Synthetic.CatalogProperty(7, 8, coverArea),
             Synthetic.CatalogProperty(7, 10, momentX), Synthetic.CatalogProperty(7, 11, momentY)],
            [Synthetic.CatalogDefinition("SECTION", 8, 8002)])));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));
        var part = Assert.Single(model.Parts);
        Assert.Null(part.ResolveRectangularHollowMemberGeometry(null));
        ModelRectangularHollowMemberGeometry? member = new ModelRectangularHollowMemberGeometry(
            new(120, 80, 8, radius), default, new(4000, 0, 0), new(1, 0, 0), new(0, -1, 0), new(0, 0, 1));
        Assert.Equal(centered ? member : null, part.ResolveRectangularHollowMemberGeometry(catalog));
        var result = TdbSceneReader.Read(model, new TdbSceneOptions { ProfileCatalog = catalog });
        var mesh = Assert.Single(result.Document.Geometries);

        Assert.Equal(centered ? 1 : 0, result.RectangularHollowSectionCount);
        Assert.Equal(centered ? 0 : 1, result.ProxyBoxCount);
        if (!centered)
        {
            Assert.Equal(36, mesh.Indices.Count);
            return;
        }

        Assert.Equal(0.060, mesh.Vertices.Max(vertex => vertex.Y), 12);
        Assert.Equal(0.040, mesh.Vertices.Max(vertex => vertex.Z), 12);
        double inner = Math.Max(0, radius - 8);
        double expectedArea = (2944 - (4 - 36 * Math.Sin(Math.PI / 36)) * (radius * radius - inner * inner)) * 1e-6;
        Assert.Equal(expectedArea, MeasureClosedMeshEndArea(mesh), 12);

        SetPlaneOperations(model, (9, new(500, 0, 0), new(0.8, -0.6, 0)));
        var fitted = Assert.Single(TdbSceneReader.Read(model, new TdbSceneOptions { ProfileCatalog = catalog }).Document.Geometries);
        Assert.Equal(0.455, fitted.Vertices.Min(vertex => vertex.X), 12);
        Assert.Equal(expectedArea / 0.8, AssertClosedAndMeasureCap(fitted, new(-0.8, 0.6, 0)), 12);
        Assert.Equal(expectedArea * 3.5, ClosedVolume(fitted, Vector3d.UnitX), 12);
    }

    [Theory]
    [InlineData(80, 100, true)]
    [InlineData(81, 100, false)]
    [InlineData(80, 4000, false)]
    public void ExtrudesAnAngleUsingTheVerifiedPlacementAndCatalogRadii(double width, double startOffset, bool resolved)
    {
        using var stream = new MemoryStream(Synthetic.Gzip(Synthetic.ProfileCatalogPayload(
            [Synthetic.CatalogName(7, Synthetic.Ascii("ANGLE"))],
            [Synthetic.CatalogProperty(7, 2, 100), Synthetic.CatalogProperty(7, 3, 80),
             Synthetic.CatalogProperty(7, 227, 8), Synthetic.CatalogProperty(7, 228, 8),
             Synthetic.CatalogProperty(7, 6, 12), Synthetic.CatalogProperty(7, 123, 5),
             Synthetic.CatalogProperty(7, 7, 1396), Synthetic.CatalogProperty(7, 8, 350558)],
            [Synthetic.CatalogDefinition("ANGLE", 2, 2001)])));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));
        var frame = new ModelPartFrame(new(0, 0, 0), new(3, new(1, 0, 0), new(0, 1, 0)));
        var model = SinglePartModel("ANGLE", new(1, 0, 0, 0), new(2, 4000, 0, 0), type: 2, frame: frame,
            angleSection: new(100, width, 8), anglePlacement: new(startOffset, -250, -25, 7));

        var result = TdbSceneReader.Read(model, new TdbSceneOptions { ProfileCatalog = catalog });
        var mesh = Assert.Single(result.Document.Geometries);
        Assert.Equal(resolved ? 1 : 0, result.CatalogAngleSectionCount);
        Assert.Equal(0, result.ParametricAngleSectionCount);
        Assert.Equal(resolved ? 0 : 1, result.ProxyBoxCount);
        if (!resolved)
        {
            Assert.Equal(36, mesh.Indices.Count);
            return;
        }

        Assert.Equal(0.1, mesh.Vertices.Min(v => v.X), 12);
        Assert.Equal(3.75, mesh.Vertices.Max(v => v.X), 12);
        Assert.Equal(-0.025, mesh.Vertices.Min(v => v.Y), 12);
        Assert.Equal(0.075, mesh.Vertices.Max(v => v.Y), 12);
        Assert.Equal(0.007, mesh.Vertices.Min(v => v.Z), 12);
        Assert.Equal(0.087, mesh.Vertices.Max(v => v.Z), 12);
        double expectedArea = (8 * (100 + 80 - 8) + (1 - 9 * Math.Sin(Math.PI / 36)) * (12 * 12 - 2 * 5 * 5)) * 1e-6;
        Assert.Equal(expectedArea, MeasureClosedMeshEndArea(mesh, endX: 3.75), 12);
    }

    [Theory]
    [InlineData(85, true, true)]
    [InlineData(86, true, false)]
    [InlineData(85, false, false)]
    public void ExtrudesTheConfirmedParametricAngleWithSquareToes(double width, bool positioned, bool reconstructed)
    {
        var frame = new ModelPartFrame(default, new(3, new(1, 0, 0), new(0, 1, 0)));
        var model = SinglePartModel("L", new(1, 0, 0, 0), new(2, 3000, 0, 0), type: 2, frame: frame,
            angleSection: new(135, width, 10), anglePlacement: positioned ? new(20, -50, -35, 5) : null);

        var result = TdbSceneReader.Read(model);
        var mesh = Assert.Single(result.Document.Geometries);
        Assert.Equal(reconstructed ? 1 : 0, result.ParametricAngleSectionCount);
        Assert.Equal(reconstructed ? 0 : 1, result.ProxyBoxCount);
        Assert.Equal(0, result.CatalogAngleSectionCount);
        if (!reconstructed) return;

        Assert.Equal(0.02, mesh.Vertices.Min(v => v.X), 12);
        Assert.Equal(2.95, mesh.Vertices.Max(v => v.X), 12);
        Assert.Contains(mesh.Vertices, v => (v - new Vector3d(0.02, 0.1, 0.015)).Length < 1e-12);
        double area = (2100 + 225 * (1 - 9 * Math.Sin(Math.PI / 36))) * 1e-6;
        Assert.Equal(area, MeasureClosedMeshEndArea(mesh, endX: 2.95), 12);
    }

    [Theory]
    [InlineData(12, true)]
    [InlineData(-5000, false)]
    public void ExtrudesFlatBarsInTheirSavedOrientationWithShiftedEnds(double endOffset, bool resolved)
    {
        var frame = new ModelPartFrame(new(0, 0, 0), new(3, new(1, 0, 0), new(0, 0, 1)));
        var model = SinglePartModel("PL8*120", new(1, 0, 0, 0), new(2, 4000, 0, 0), type: 2, frame: frame,
            rectangularSection: new(120, 8), rectangularPlacement: new(-25, endOffset, -25, 7));

        var result = TdbSceneReader.Read(model);
        var mesh = Assert.Single(result.Document.Geometries);
        Assert.Equal(resolved ? 1 : 0, result.RectangularSectionCount);
        Assert.Equal(resolved ? 0 : 1, result.ProxyBoxCount);
        if (!resolved) return;

        Assert.Equal(-0.025, mesh.Vertices.Min(v => v.X), 12);
        Assert.Equal(4.012, mesh.Vertices.Max(v => v.X), 12);
        Assert.Equal(-0.011, mesh.Vertices.Min(v => v.Y), 12);
        Assert.Equal(-0.003, mesh.Vertices.Max(v => v.Y), 12);
        Assert.Equal(-0.085, mesh.Vertices.Min(v => v.Z), 12);
        Assert.Equal(0.035, mesh.Vertices.Max(v => v.Z), 12);
        Assert.Equal(0.120 * 0.008, MeasureClosedMeshEndArea(mesh, endX: 4.012), 12);
    }

    [Fact]
    public void FitsAnObliqueExtendedStartAndShortenedEndOfASolidSection()
    {
        var model = SectionWithFittings(shifted: true,
            (9, new(-50, 0, 0), new(0.8, -0.6, 0)),
            (9, new(920, 0, 0), new(-1, 0, 0)));

        var part = Assert.Single(model.Parts);
        var fittings = Assert.IsType<ModelEndFittings>(part.ResolveEndFittings());
        Assert.Same(part.PlaneOperations[0], fittings.Start);
        Assert.Same(part.PlaneOperations[1], fittings.End);
        var fitted = Assert.IsType<ModelFittedRectangularMemberGeometry>(part.ResolveFittedRectangularMemberGeometry());
        Assert.Equal(new ModelVector3D(-0.8, 0.6, 0), fitted.StartNormal);
        Assert.Equal(new ModelVector3D(1, 0, 0), fitted.EndNormal);
        Assert.All(fitted.StartContour, p => Assert.Equal(-50 + 0.75 * p.Y, p.X, 10));
        Assert.All(fitted.EndContour, p => Assert.Equal(920, p.X, 10));
        foreach (var (near, far) in fitted.StartContour.Zip(fitted.EndContour))
        {
            Assert.Equal(near.Y, far.Y);
            Assert.Equal(near.Z, far.Z);
        }

        var result = TdbSceneReader.Read(model);
        var mesh = Assert.Single(result.Document.Geometries);
        Assert.Equal(1, result.RectangularSectionCount);
        Assert.Equal(-0.0875, mesh.Vertices.Min(p => p.X), 12);
        Assert.Equal(0.920, mesh.Vertices.Max(p => p.X), 12);
        Assert.Equal(0.01, AssertClosedAndMeasureCap(mesh, new(-0.8, 0.6, 0)), 12);
        Assert.Equal(0.008, AssertClosedAndMeasureCap(mesh, new(1, 0, 0)), 12);
        Assert.All(mesh.Vertices, point =>
        {
            if (point.X < 0)
                Assert.Equal(-0.05 + 0.75 * point.Y, point.X, 12);
            else
                Assert.Equal(0.920, point.X, 12);
        });
    }

    [Fact]
    public void AppliesCoincidentFittingsEvenWhenTheOppositeEndHasConflictingPlanes()
    {
        var model = SectionWithFittings(shifted: false,
            (9, new(20, 0, 0), new(1, 0, 0)),
            (9, new(30, 0, 0), new(1, 0, 0)),
            (9, new(940, 10, 0), new(-1, 0, 0)),
            (9, new(940, -12, 34), new(1, 0, 0)));

        var part = Assert.Single(model.Parts);
        var fittings = Assert.IsType<ModelEndFittings>(part.ResolveEndFittings());
        Assert.Null(fittings.Start);
        Assert.Same(part.PlaneOperations[2], fittings.End);
        var fitted = Assert.IsType<ModelFittedRectangularMemberGeometry>(part.ResolveFittedRectangularMemberGeometry());
        Assert.All(fitted.StartContour, p => Assert.Equal(0, p.X));
        Assert.All(fitted.EndContour, p => Assert.Equal(940, p.X));
        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        Assert.Equal(0, mesh.Vertices.Min(p => p.X), 12);
        Assert.Equal(0.94, mesh.Vertices.Max(p => p.X), 12);
        Assert.Equal(0.008, AssertClosedAndMeasureCap(mesh, new(1, 0, 0)), 12);
    }

    [Fact]
    public void LeavesAFittingOnTheAxisMidpointUnassigned()
    {
        var model = SectionWithFittings(shifted: false,
            (9, new(500, 0, 0), new(1, 0, 0)),
            (9, new(960, 0, 0), new(1, 0, 0)));

        Assert.Null(Assert.Single(model.Parts).ResolveEndFittings());
        Assert.Null(Assert.Single(model.Parts).ResolveFittedRectangularMemberGeometry());
        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        Assert.Equal(1, mesh.Vertices.Max(p => p.X), 12);
    }

    [Fact]
    public void PreservesTheProfileIfItsFittedEndsWouldCrossWithinTheSection()
    {
        var model = SectionWithFittings(shifted: false,
            (9, new(490, 0, 0), new(0.6, -0.8, 0)),
            (9, new(510, 0, 0), new(1, 0, 0)));

        Assert.Null(Assert.Single(model.Parts).ResolveFittedRectangularMemberGeometry());
        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        Assert.Equal(0, mesh.Vertices.Min(p => p.X), 12);
        Assert.Equal(1, mesh.Vertices.Max(p => p.X), 12);
        Assert.Equal(0.008, AssertClosedAndMeasureCap(mesh, new(1, 0, 0)), 12);
    }

    [Theory]
    [InlineData(499.9998, 500.0002, false)]
    [InlineData(499.9994, 500.0006, true)]
    public void ResolvesOnlyRectangularFitsWithAMinimumRemainingLength(double start, double end, bool resolved)
    {
        var model = SectionWithFittings(shifted: false,
            (9, new(start, 0, 0), new(1, 0, 0)), (9, new(end, 0, 0), new(1, 0, 0)));
        var part = Assert.Single(model.Parts);
        Assert.NotNull(part.ResolveEndFittings()?.Start);
        Assert.NotNull(part.ResolveEndFittings()?.End);
        Assert.Equal(resolved, part.ResolveFittedRectangularMemberGeometry().HasValue);
    }

    [Fact]
    public void FitsAnUnorderedStraightSectionBoundaryInInputOrder()
    {
        var model = SectionWithFittings(shifted: false, (9, new(100, 0, 0), new(0.8, -0.6, 0)));
        var part = Assert.Single(model.Parts);
        ModelVector3D[] vertices =
        [
            new(1000, -50, -40), new(0, -50, -40), new(0, 50, 40), new(1000, 50, 40),
            new(0, -50, 40), new(0, 50, -40), new(1000, -50, 40), new(1000, 50, -40), new(0, 50, -40),
        ];

        var fit = Assert.IsType<ModelStraightSectionFit>(part.ResolveStraightSectionFit(vertices));
        Assert.Equal(new ModelVector3D(-0.8, 0.6, 0), fit.StartNormal);
        Assert.Null(fit.EndNormal);
        foreach (var (vertex, displacement) in vertices.Zip(fit.Displacements))
        {
            Assert.Equal(vertex.X == 0, displacement.IsStart);
            Assert.Equal(vertex.X == 0 ? 100 + 0.75 * vertex.Y : 0, displacement.Millimetres, 10);
        }

        Assert.Null(part.ResolveStraightSectionFit([.. vertices, new(500, 0, 0)]));
        Assert.Null(part.ResolveStraightSectionFit([.. vertices, new(double.NaN, 0, 0)]));
        SetPlaneOperations(model, (9, new(490, 0, 0), new(0.6, -0.8, 0)), (9, new(510, 0, 0), new(1, 0, 0)));
        Assert.Null(part.ResolveStraightSectionFit(vertices));
    }

    [Fact]
    public void ClipsOnlyThePositiveHalfSpaceOfAPartialCutThroughAFittedEnd()
    {
        double diagonal = Math.Sqrt(0.5);
        var model = SectionWithFittings(shifted: false,
            (9, new(-20, 0, 0), new(1, 0, 0)),
            (12, new(0, 0, 0), new(-diagonal, diagonal, 0)));
        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);

        Assert.Equal(-0.02, mesh.Vertices.Min(p => p.X), 12);
        Assert.Equal(1, mesh.Vertices.Max(p => p.X), 12);
        Assert.All(mesh.Vertices, point => Assert.True(point.Y - point.X <= 1e-12));
        Assert.Equal(0.0024, AssertClosedAndMeasureCap(mesh, new(-1, 0, 0)), 12);
        Assert.Equal(0.0056 * Math.Sqrt(2), AssertClosedAndMeasureCap(mesh, new(-diagonal, diagonal, 0)), 12);
    }

    [Fact]
    public void CapsTheCutEndOfAHollowSectionAroundItsHole()
    {
        var frame = new ModelPartFrame(new(0, 0, 0), new(3, new(1, 0, 0), new(0, 1, 0)));
        var model = SinglePartModel("PD80*10", new(1, 0, 0, 0), new(2, 1000, 0, 0), type: 2, frame: frame,
            placement: new(0, 0), roundSection: new(80, 60));
        SetPlaneOperations(model, (12, new(600, 0, 0), new(1, 0, 0)));
        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);

        double expectedArea = 36 * Math.Sin(Math.Tau / 72) * (0.04 * 0.04 - 0.03 * 0.03);
        Assert.Equal(0.6, mesh.Vertices.Max(p => p.X), 12);
        Assert.Equal(expectedArea, MeasureClosedMeshEndArea(mesh, endX: 0.6), 12);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(60, false)]
    [InlineData(60, true)]
    public void FitsRoundEndFacesAndKeepsTheSolidOrHollowSection(double inner, bool useCatalog)
    {
        var model = RoundPartWithEndFittings(useCatalog ? null : inner);
        var catalog = useCatalog ? CircularProfileCatalog() : null;
        double n = double.Hypot(1, 0.5);
        SetPlaneOperations(model, (9, new(200, 0, 0), new(1 / n, 0.5 / n, 0)),
            (9, new(900, 0, 0), new(-1, 0, 0)));

        var fitted = Assert.IsType<ModelFittedRoundMemberGeometry>(
            Assert.Single(model.Parts).ResolveFittedRoundMemberGeometry(catalog));
        var p = fitted.Start.ToModelPoint(20, 10);
        Assert.Equal(205, p.X, 12);
        Assert.Equal(-10, p.Y, 12);
        Assert.Equal(20, p.Z, 12);
        Assert.Equal(new ModelVector3D(-1 / n, -0.5 / n, 0), fitted.Start.Normal);
        Assert.Equal(new ModelVector3D(900, 0, 0), fitted.End.Center);

        var result = TdbSceneReader.Read(model, new TdbSceneOptions { ProfileCatalog = catalog });
        var mesh = Assert.Single(result.Document.Geometries);
        Assert.Equal(1, result.RoundSectionCount);
        Assert.All(mesh.Vertices, point =>
        {
            if (point.X < 0.5) Assert.Equal(0.2, point.X + 0.5 * point.Y, 12);
            else Assert.Equal(0.9, point.X, 12);
        });
        double area = 36 * Math.Sin(Math.Tau / 72) * (0.04 * 0.04 - Math.Pow(inner * 0.0005, 2));
        Assert.Equal(area * n, AssertClosedAndMeasureCap(mesh, new(-1 / n, -0.5 / n, 0)), 12);
        Assert.Equal(area * 0.7, ClosedVolume(mesh, Vector3d.UnitX), 12);
    }

    [Fact]
    public void ClosesARoundNotchAcrossAnObliqueFittedEnd()
    {
        var (pitchSin, pitchCos) = Math.SinCos(0.0324);
        var (yawSin, yawCos) = Math.SinCos(0.262);
        var (rollSin, rollCos) = Math.SinCos(0.357343);
        ModelVector3D start = Point(0, 0, 0);
        ModelVector3D end = Point(0, 0, 1800);
        var axis = Rotate(0, 0, 1);
        var model = SinglePartModel("D30", Coordinate(1, start), Coordinate(2, end),
            type: 2, frame: new ModelPartFrame(start, new(3, axis, Rotate(1, 0, 0))),
            placement: new(0, 0), roundSection: new(30, 0));
        double normalLength = double.Hypot(1, 0.35942);
        SetPlaneOperations(model, (9, end, Rotate(0, 0.35942 / normalLength, 1 / normalLength)));
        var capNormal = new Vector3d(-axis.X, -axis.Y, -axis.Z);
        double stockVolume = ClosedVolume(Assert.Single(TdbSceneReader.Read(model).Document.Geometries), capNormal);

        var toolStart = Point(-54, 8.98108, 1879.9658);
        var toolEnd = Point(54, 8.98108, 1879.9658);
        var tool = Assert.Single(SinglePartModel("D160", Coordinate(4, toolStart), Coordinate(5, toolEnd), type: 11, id: 102,
            frame: new ModelPartFrame(toolStart, new(6, Rotate(1, 0, 0), Rotate(0, -rollCos, rollSin))),
            roundSection: new(160, 0), defaultPosition: true).Parts);
        var part = Assert.Single(model.Parts);
        part.GeometryOperations = [new(new(7, 11, part.Id, tool.Id, "", 0), tool)];
        var cut = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);

        AssertClosedAndMeasureCap(cut, capNormal);
        Assert.Equal(110.684, (stockVolume - MeasureVolume(cut)) * 1e9, 2);

        ModelVector3D Rotate(double x, double y, double z)
        {
            double across = y * pitchCos - z * pitchSin;
            return new(x * yawCos - across * yawSin, x * yawSin + across * yawCos, y * pitchSin + z * pitchCos);
        }

        ModelVector3D Point(double x, double y, double z)
        {
            var rotated = Rotate(x, y, z);
            return new(rotated.X + 1200, rotated.Y - 900, rotated.Z + 8300);
        }

        static ModelPoint Coordinate(int id, ModelVector3D position) => new(id, position.X, position.Y, position.Z);
    }

    [Fact]
    public void RejectsRoundFittingsThatCrossBetweenMeshSamples()
    {
        var model = RoundPartWithEndFittings(60);
        const double radius = 40;
        const double excess = 0.01;
        double gradient = (20 + excess) / radius;
        var (sin, cos) = Math.SinCos(Math.PI / 72);
        double norm = double.Hypot(1, gradient);
        SetPlaneOperations(model, (9, new(490, 0, 0), new(1 / norm, gradient * sin / norm, -gradient * cos / norm)),
            (9, new(510, 0, 0), new(1, 0, 0)));

        Assert.True(20 - gradient * radius * cos > 0.001);
        var part = Assert.Single(model.Parts);
        Assert.NotNull(part.ResolveEndFittings()?.Start);
        Assert.NotNull(part.ResolveEndFittings()?.End);
        Assert.Null(part.ResolveFittedRoundMemberGeometry());
        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        Assert.Equal(0, mesh.Vertices.Min(v => v.X));
        Assert.Equal(1, mesh.Vertices.Max(v => v.X));
    }

    private static TeklaModel RoundPartWithEndFittings(double? inner) =>
        SinglePartModel("SECTION", new(1, 0, 0, 0), new(2, 1000, 0, 0), type: 2,
            frame: new(default, new(3, new(1, 0, 0), new(0, 1, 0))),
            placement: new(0, 0), roundSection: inner is double diameter ? new(80, diameter) : null);

    private static ProfileCatalogDocument CircularProfileCatalog()
    {
        using var stream = new MemoryStream(Synthetic.Gzip(Synthetic.ProfileCatalogPayload(
            [Synthetic.CatalogName(7, Synthetic.Ascii("SECTION"))],
            [Synthetic.CatalogProperty(7, 588, 80), Synthetic.CatalogProperty(7, 486, 10), Synthetic.CatalogProperty(7, 7, 2200)],
            [Synthetic.CatalogDefinition("SECTION", 7, 7001)])));
        return Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));
    }

    [Fact]
    public void AppliesTwoPlaneCutsToAPlateAndJoinsTheirCaps()
    {
        var plate = TestPlate([new(0, 0, 0), new(100, 0, 0), new(100, 100, 0), new(0, 100, 0)]);
        var model = SinglePartModel("PL5", null, null, plate: plate);
        SetPlaneOperations(model, (12, new(60, 0, 0), new(1, 0, 0)), (12, new(0, 80, 0), new(0, 1, 0)));
        var result = TdbSceneReader.Read(model);
        var mesh = Assert.Single(result.Document.Geometries);

        Assert.Equal(1, result.CenteredPlateCount);
        Assert.Equal(0.06, mesh.Vertices.Max(p => p.X), 12);
        Assert.Equal(0.08, mesh.Vertices.Max(p => p.Y), 12);
        Assert.Equal(0.0048, AssertClosedAndMeasureCap(mesh, new(0, 0, 1)), 12);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(-1, 0)]
    [InlineData(1, 0.2)]
    public void CutsTheCircularBoundaryAtTheStoredPlaneOnBothFaces(int sweepSign, double slope)
    {
        const double thickness = 100;
        var model = SinglePartModel("PL100", null, null, plate: SectorPlate(thickness, sweepSign));
        double length = double.Hypot(1, slope);
        SetPlaneOperations(model, (12, new(600, 0, 0), new(1 / length, 0, slope / length)));

        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);

        AssertClosedAndMeasureCap(mesh, new(0, 0, 1));
        foreach (double z in new[] { 0d, thickness * 0.001 })
        {
            double x = 0.6 - slope * z, y = Math.Sqrt(1 - x * x);
            Assert.Contains(mesh.Vertices, vertex => Math.Abs(vertex.Z - z) <= 1e-9 &&
                Math.Abs(vertex.X - x) <= 1e-9 && Math.Abs(vertex.Y - y) <= 1e-9);
        }
        Assert.All(mesh.Vertices, vertex => Assert.True(vertex.X + slope * vertex.Z <= 0.6 + 1e-9));
    }

    [Fact]
    public void ClipsAShortSecantBetweenTwoRegularArcSamples()
    {
        const double angle = Math.PI / 100, halfSpan = 0.004;
        var (sin, cos) = Math.SinCos(angle);
        double distance = 1000 * Math.Cos(halfSpan);
        var model = SinglePartModel("PL100", null, null, plate: SectorPlate(100, 1));
        SetPlaneOperations(model, (12, new(distance * cos, distance * sin, 0), new(cos, sin, 0)));

        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);

        AssertClosedAndMeasureCap(mesh, new(0, 0, 1));
        foreach (double crossing in new[] { angle - halfSpan, angle + halfSpan })
        {
            var (entryY, entryX) = Math.SinCos(crossing);
            Assert.Contains(mesh.Vertices, vertex => Math.Abs(vertex.Z - 0.1) <= 1e-9 &&
                Math.Abs(vertex.X - entryX) <= 1e-9 && Math.Abs(vertex.Y - entryY) <= 1e-9);
        }
        Assert.All(mesh.Vertices, vertex => Assert.True(vertex.X * cos + vertex.Y * sin <= distance * 0.001 + 1e-9));
    }

    private static ModelPlateGeometry SectorPlate(double thickness, int sweepSign)
    {
        ModelVector3D[] boundary = [default, new(1000, 0, 0), new(0, 1000, 0)];
        if (sweepSign < 0)
            Array.Reverse(boundary, 1, 2);
        return new(thickness, new(0, 0, 1), boundary, boundary.Select(point => point with { Z = thickness }).ToArray(),
            [new(1, new(0, 0, thickness / 2), 1000, sweepSign * Math.PI / 2)]);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(1000, 1)]
    [InlineData(1010, 1)]
    public void HandlesFullRemovalAndPlanesOutsideTheSection(double position, int geometryCount)
    {
        var model = SectionWithFittings(shifted: false, (12, new(position, 0, 0), new(1, 0, 0)));
        var result = TdbSceneReader.Read(model);

        Assert.Equal(1, result.PartCount);
        Assert.Equal(geometryCount, result.ElementsWithGeometry);
        Assert.Equal(geometryCount, result.RectangularSectionCount);
        Assert.Equal(0, result.ProxyBoxCount);
        Assert.Equal(geometryCount, result.Document.Geometries.Count);
        if (geometryCount == 1) Assert.Equal(36, result.Document.Geometries[0].Indices.Count);
    }

    private static TeklaModel SectionWithFittings(bool shifted,
        params (int Kind, ModelVector3D Origin, ModelVector3D Normal)[] fittings)
    {
        var frame = new ModelPartFrame(new(0, 0, 0), new(3, new(1, 0, 0), new(0, 1, 0)));
        var model = SinglePartModel("PL100*80", new(1, 0, 0, 0), new(2, 1000, 0, 0), type: 2, frame: frame,
            rectangularSection: new(100, 80),
            rectangularPlacement: shifted ? new(10, -20, 0, 0) : new(0, 0, 0, 0));
        SetPlaneOperations(model, fittings);
        return model;
    }

    private static void SetPlaneOperations(TeklaModel model,
        params (int Kind, ModelVector3D Origin, ModelVector3D Normal)[] operations)
    {
        var target = Assert.Single(model.Parts);
        target.PlaneOperations = operations.Select((operation, i) =>
        {
            int operandId = 200 + i;
            var plane = new ModelObject(operandId, Guid.Empty, operation.Kind, 0, 0, null, null);
            var relation = new RelationRow(300 + i, operation.Kind, target.Id, operandId, "", 0);
            var coordinates = new CoordsysRow(operandId, 400 + i, operation.Origin.X, operation.Origin.Y, operation.Origin.Z, 100);
            return new ModelPlaneOperation(relation, target, plane, coordinates, default, operation.Normal);
        }).ToArray();
    }

    [Theory]
    [InlineData(0.0, true)]
    [InlineData(0.5, true)]
    [InlineData(-0.5, true)]
    [InlineData(null, false)]
    public void ExtrudesParallelChannelsWithTheirWebAtTheReferenceLine(double? factor, bool resolved)
    {
        using var stream = new MemoryStream(Synthetic.Gzip(Synthetic.ProfileCatalogPayload(
            [Synthetic.CatalogName(7, Synthetic.Ascii("CHANNEL"))],
            [Synthetic.CatalogProperty(7, 2, 140), Synthetic.CatalogProperty(7, 3, 65),
             Synthetic.CatalogProperty(7, 4, 6), Synthetic.CatalogProperty(7, 5, 8),
             Synthetic.CatalogProperty(7, 6, 10), Synthetic.CatalogProperty(7, 7, 1827),
             Synthetic.CatalogProperty(7, 8, 519416), Synthetic.CatalogProperty(7, 10, 5642562)],
            [Synthetic.CatalogDefinition("CHANNEL", 4, 4001)])));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));
        var frame = new ModelPartFrame(new(0, 0, 0), new(3, new(1, 0, 0), new(0, 1, 0)));
        var model = SinglePartModel("CHANNEL", new(1, 0, 0, 0), new(2, 4000, 0, 0), type: 2, frame: frame,
            channelPlacement: factor is double height ? new(height) : null);
        var part = Assert.Single(model.Parts);
        Assert.Null(part.ResolveChannelMemberGeometry(null));
        var placement = part.ResolveChannelMemberGeometry(catalog);
        if (resolved)
        {
            double y = 140 * factor!.Value;
            Assert.Equal(new ModelChannelMemberGeometry(new(140, 65, 6, 8, 10), new(0, y, 0), new(4000, y, 0),
                new(1, 0, 0), new(0, -1, 0), new(0, 0, 1)), placement);
        }
        else
            Assert.Null(placement);
        var result = TdbSceneReader.Read(model, new TdbSceneOptions { ProfileCatalog = catalog });
        var mesh = Assert.Single(result.Document.Geometries);
        Assert.Equal(resolved ? 1 : 0, result.CatalogChannelSectionCount);
        Assert.Equal(resolved ? 0 : 1, result.ProxyBoxCount);
        if (!resolved) return;

        Assert.Equal(0.14 * factor!.Value - 0.07, mesh.Vertices.Min(v => v.Y), 12);
        Assert.Equal(0.14 * factor.Value + 0.07, mesh.Vertices.Max(v => v.Y), 12);
        Assert.Equal(0, mesh.Vertices.Min(v => v.Z), 12);
        Assert.Equal(0.065, mesh.Vertices.Max(v => v.Z), 12);
        double expectedArea = (2 * 65 * 8 + 124 * 6 + 2 * (1 - 9 * Math.Sin(Math.PI / 36)) * 100) * 1e-6;
        Assert.Equal(expectedArea, MeasureClosedMeshEndArea(mesh), 12);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(0.002, false)]
    public void ExtrudesSlopedChannelsOnlyWhenTheStoredFrameMatches(double originError, bool resolved)
    {
        using var stream = new MemoryStream(Synthetic.Gzip(Synthetic.ProfileCatalogPayload(
            [Synthetic.CatalogName(7, Synthetic.Ascii("MC-TEST"), field12: 23)],
            [Synthetic.CatalogProperty(7, 2, 8), Synthetic.CatalogProperty(7, 3, 12),
             Synthetic.CatalogProperty(7, 4, 10), Synthetic.CatalogProperty(7, 5, 70),
             Synthetic.CatalogProperty(7, 6, 120), Synthetic.CatalogProperty(7, 475006, 0.1),
             Synthetic.CatalogProperty(7, 939869, 20)],
            [Synthetic.CatalogDefinition("MC-TEST", 9, 9001)])));
        var catalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));
        var frame = new ModelPartFrame(new(0, 0, originError), new(3, new(1, 0, 0), new(0, 1, 0)));
        var model = SinglePartModel("MC-TEST", new(1, 0, 60, -35), new(2, 4000, 60, -35), type: 2,
            frame: frame, channelPlacement: new(-0.5));
        var part = Assert.Single(model.Parts);

        var placement = part.ResolveChannelMemberGeometry(catalog);
        var result = TdbSceneReader.Read(model, new TdbSceneOptions { ProfileCatalog = catalog });
        Assert.Equal(resolved ? 1 : 0, result.CatalogChannelSectionCount);
        Assert.Equal(resolved ? 0 : 1, result.ProxyBoxCount);
        if (!resolved)
        {
            Assert.Null(placement);
            return;
        }

        Assert.Equal(new ModelVector3D(0, 0, -35), placement!.Value.StartWebCenter);
        Assert.Equal(new ModelVector3D(4000, 0, -35), placement.Value.EndWebCenter);
        var mesh = Assert.Single(result.Document.Geometries);
        Assert.Contains(mesh.Vertices, point => Math.Abs(point.Y - 0.0515) < 1e-12 && Math.Abs(point.Z - 0.035) < 1e-12);
        Assert.Contains(mesh.Vertices, point => Math.Abs(point.Y - 0.0382600995031) < 1e-12 && Math.Abs(point.Z + 0.025) < 1e-12);
        double sweep = Math.PI / 2 - Math.Atan(0.1);
        double area = 2580 + 128 * (Math.Tan(sweep / 2) - 9 * Math.Sin(sweep / 18));
        Assert.Equal(area * 1e-6, MeasureClosedMeshEndArea(mesh), 12);
    }

    [Theory]
    [InlineData(true, false, 1)]
    [InlineData(false, false, 0)]
    [InlineData(true, true, 0)]
    public void UsesTheModelCatalogToResolveANumericSlab(bool useCatalog, bool hasCollision, int reconstructed)
    {
        var plate = new ModelPlateGeometry(20, new(1, 0, 0),
            [new(-10, 0, 0), new(-10, 80, 0), new(-10, 80, 40), new(-10, 0, 40)],
            [new(10, 0, 0), new(10, 80, 0), new(10, 80, 40), new(10, 0, 40)]);
        var model = SinglePartModel("20", new(1, 0, 0, 0), new(2, 80, 0, 0), numericPlate: plate);
        var options = new TdbSceneOptions();
        if (useCatalog)
        {
            using var stream = new MemoryStream(Synthetic.Gzip(Synthetic.ProfileCatalogPayload(
                hasCollision ? [Synthetic.CatalogName(7, Synthetic.Ascii("20"))] : [])));
            options.ProfileCatalog = Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream));
        }

        var result = TdbSceneReader.Read(model, options);
        Assert.Equal(reconstructed, result.CenteredPlateCount);
        Assert.Equal(1 - reconstructed, result.ProxyBoxCount);
        if (reconstructed != 0)
        {
            var mesh = Assert.Single(result.Document.Geometries);
            Assert.Equal(0.01, mesh.Vertices.Max(v => v.X), 12);
            Assert.Equal(-0.01, mesh.Vertices.Min(v => v.X), 12);
        }
    }

    private static double MeasureClosedMeshEndArea(SceneGeometry mesh, double endX = 4)
    {
        Assert.NotNull(mesh.Normals);
        var edges = new Dictionary<(Vector3d, Vector3d), int>();
        double area = 0;
        for (int i = 0; i < mesh.Indices.Count; i += 3)
        {
            Vector3d a = mesh.Vertices[mesh.Indices[i]];
            Vector3d b = mesh.Vertices[mesh.Indices[i + 1]];
            Vector3d c = mesh.Vertices[mesh.Indices[i + 2]];
            Vector3d normal = Vector3d.Cross(b - a, c - a);
            for (int j = i; j < i + 3; j++)
                Assert.True(Vector3d.Dot(normal, mesh.Normals[mesh.Indices[j]]) > 0);
            const double planeTolerance = 1e-12;
            if (Math.Abs(a.X - endX) <= planeTolerance && Math.Abs(b.X - endX) <= planeTolerance &&
                Math.Abs(c.X - endX) <= planeTolerance)
                area += normal.X / 2;
            AddEdge(a, b);
            AddEdge(b, c);
            AddEdge(c, a);
        }

        Assert.All(edges.Values, count => Assert.Equal(2, count));
        return area;

        void AddEdge(Vector3d a, Vector3d b)
        {
            var key = edges.ContainsKey((b, a)) ? (b, a) : (a, b);
            edges[key] = edges.GetValueOrDefault(key) + 1;
        }
    }

    [Fact]
    public void Read_UnrecognizedProfileReportsFallbackDimensions()
    {
        var model = SinglePartModel("ODD", new ModelPoint(1, 0, 0, 0), new ModelPoint(2, 6000, 0, 0));
        var result = TdbSceneReader.Read(model);

        var fallback = Assert.Single(result.GeometryDiagnostics);
        Assert.Equal(TdbGeometryDiagnosticKind.FallbackDimensions, fallback.Kind);
        var element = Assert.Single(result.Document.Elements, e => e.Category == "Part");
        Assert.Equal(element.Id, fallback.ElementId);
        Assert.Equal(element.SourceId, fallback.SourceId);
        Assert.StartsWith($"Part {element.SourceId}: ", fallback.Message);
        Assert.Equal("ODD", fallback.Profile);
        Assert.Contains("no dimensions were read from the profile name", fallback.Message);
        Assert.Contains("150x150", fallback.Message);

        // The part still got its proxy box.
        Assert.Equal(1, result.ElementsWithGeometry);
        Assert.Single(result.Document.Instances);
    }

    [Fact]
    public void Read_DegenerateAxisReportsNoGeometry()
    {
        var model = SinglePartModel("HEA300", new ModelPoint(1, 0, 0, 0), new ModelPoint(2, 0, 0, 0));
        var result = TdbSceneReader.Read(model);

        var none = Assert.Single(result.GeometryDiagnostics, d => d.Kind == TdbGeometryDiagnosticKind.NoGeometry);
        Assert.Equal(0, result.ElementsWithGeometry);
        Assert.Empty(result.Document.Instances);
        Assert.Contains("coincide", none.Message);
        Assert.Contains("degenerate", none.Message);
        Assert.Equal("HEA300", none.Profile);
    }

    [Fact]
    public void Read_MissingEndpointsReportNoGeometry()
    {
        var model = SinglePartModel("HEA300", null, null);
        var result = TdbSceneReader.Read(model);

        var none = Assert.Single(result.GeometryDiagnostics, d => d.Kind == TdbGeometryDiagnosticKind.NoGeometry);
        Assert.Equal(0, result.ElementsWithGeometry);
        Assert.Empty(result.Document.Instances);
        Assert.Contains("no start or end point", none.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RendersBothPlateFacesAndTheSideWalls(bool reverse)
    {
        ModelVector3D[] boundary = [new(40, 20, 3), new(120, 20, 3), new(120, 51, 3), new(40, 51, 3)];
        if (reverse) Array.Reverse(boundary);
        var plate = TestPlate(boundary);
        var result = TdbSceneReader.Read(SinglePartModel("PL5", null, null, plate: plate));
        var mesh = Assert.Single(result.Document.Geometries);
        Assert.Empty(result.Diagnostics);
        Assert.Equal(1, result.ElementsWithGeometry);
        Assert.Equal(1, result.CenteredPlateCount);
        Assert.Equal(0, result.ProxyBoxCount);
        Assert.Empty(result.GeometryDiagnostics);
        Assert.Equal(36, mesh.Indices.Count);
        Assert.Equal(0.005, mesh.Vertices.Max(point => point.Z) - mesh.Vertices.Min(point => point.Z), 12);

        var normals = Assert.IsAssignableFrom<IReadOnlyList<Vector3d>>(mesh.Normals);
        for (int i = 0; i < mesh.Indices.Count; i += 3)
        {
            var a = mesh.Vertices[mesh.Indices[i]];
            var b = mesh.Vertices[mesh.Indices[i + 1]];
            var c = mesh.Vertices[mesh.Indices[i + 2]];
            var normal = normals[mesh.Indices[i]];
            double dot = ((b.Y - a.Y) * (c.Z - a.Z) - (b.Z - a.Z) * (c.Y - a.Y)) * normal.X
                + ((b.Z - a.Z) * (c.X - a.X) - (b.X - a.X) * (c.Z - a.Z)) * normal.Y
                + ((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X)) * normal.Z;
            Assert.True(dot > 0);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void TriangulatesAConcavePlateWithCollinearBoundaryPoints(bool reverse, bool vertical)
    {
        ModelVector3D[] boundary = [new(0, 0, 0), new(50, 0, 0), new(100, 0, 0), new(100, 20, 0),
            new(35, 20, 0), new(35, 60, 0), new(0, 60, 0)];
        if (reverse) Array.Reverse(boundary);
        if (vertical)
            boundary = boundary.Select(point => new ModelVector3D(point.X, 0, point.Y)).ToArray();
        var normal = vertical ? new ModelVector3D(0, -1, 0) : new ModelVector3D(0, 0, 1);
        var plate = new ModelPlateGeometry(5, normal, boundary, boundary.Select(point =>
            new ModelVector3D(point.X, point.Y + 5 * normal.Y, point.Z + 5 * normal.Z)).ToArray());
        var result = TdbSceneReader.Read(SinglePartModel("PL5", null, null, plate: plate));
        var mesh = Assert.Single(result.Document.Geometries);
        Assert.Equal(1, result.CenteredPlateCount);
        Assert.Equal(4 * boundary.Length - 4, mesh.Indices.Count / 3);
        Assert.Empty(result.Diagnostics);
        Assert.Empty(result.GeometryDiagnostics);

        double positiveFaceArea = 0;
        double negativeFaceArea = 0;
        for (int i = 0; i < 2 * (boundary.Length - 2) * 3; i += 3)
        {
            var a = mesh.Vertices[mesh.Indices[i]];
            var b = mesh.Vertices[mesh.Indices[i + 1]];
            var c = mesh.Vertices[mesh.Indices[i + 2]];
            double ay = vertical ? a.Z : a.Y;
            double by = vertical ? b.Z : b.Y;
            double cy = vertical ? c.Z : c.Y;
            double area = ((b.X - a.X) * (cy - ay) - (by - ay) * (c.X - a.X)) / 2;
            if ((vertical ? -a.Y : a.Z) > 0)
            {
                Assert.True(area > 0);
                positiveFaceArea += area;
            }
            else
            {
                Assert.True(area < 0);
                negativeFaceArea -= area;
            }
        }
        Assert.Equal(0.0034, positiveFaceArea, 12);
        Assert.Equal(0.0034, negativeFaceArea, 12);
    }

    [Theory]
    [InlineData(false, false, false, false)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, false, false)]
    [InlineData(false, true, true, false)]
    [InlineData(false, true, false, true)]
    public void TriangulatesBothSignedLoopsOfACrossedChamfer(bool mirror, bool boltLink, bool penetration,
        bool stalePenetration)
    {
        int sign = mirror ? -1 : 1;
        ModelVector3D[] boundary = [new(40, 0, 0), new(80, 40 * sign, 0), new(80, 30 * sign, 0),
            new(0, 30 * sign, 0), new(0, 0, 0)];
        var plate = new ModelPlateGeometry(5, new(0, 0, 1), boundary, boundary.Select(p => p with { Z = 5 }).ToArray())
        {
            ChamferCrossing = new(2, 0.75),
        };
        var model = SinglePartModel("PL5", new ModelPoint(1, 0, 0, 0), new ModelPoint(2, 80, 0, 0), plate: plate);
        if (boltLink)
        {
            var part = Assert.Single(model.Parts);
            var first = new ModelBoltHole(1, part.Id, part, 5, 5, 0, 0, 0);
            var second = first with { No = 2, PointZ = 0 };
            var bolt = new ModelBolt(301, Guid.NewGuid(), 1, 0, 1, null, null, null, null, [first, second], [])
            {
                ConnectedParts = [part],
                Penetrations = penetration ? [new(first, second)] : [],
            };
            IReadOnlyList<ModelBolt> bolts = [bolt];
            if (stalePenetration)
            {
                // A repeated bolt ID: the earlier row carries a penetration, the last row (canonical) does not.
                var stale = new ModelBolt(301, Guid.NewGuid(), 1, 0, 1, null, null, null, null, [first, second], [])
                {
                    ConnectedParts = [part],
                    Penetrations = [new(first, second)],
                };
                bolts = [stale, bolt];
            }
            model = new TeklaModel(model.Document, model.ModelGuid, [], [part], bolts, [], [part, .. bolts]);
        }

        // The stale-only case checks the plate without bolt elements; the guard must still ignore the stale row.
        var options = new TdbSceneOptions { ModelKey = "crossed-chamfer", IncludeBolts = !stalePenetration };
        var result = TdbSceneReader.Read(model, options);
        if (penetration)
        {
            Assert.Equal(0, result.CenteredPlateCount);
            Assert.Equal(1, result.ProxyBoxCount);
            return;
        }
        var mesh = Assert.Single(result.Document.Geometries);
        Assert.Equal(1, result.CenteredPlateCount);
        Assert.Equal(0, result.ProxyBoxCount);
        Assert.Equal(20, mesh.Indices.Count / 3);
        Assert.Equal(8000 / 1e9, MeasureVolume(mesh), 12);

        Assert.Contains(mesh.Vertices, point => Math.Abs(point.X - 0.07) < 1e-12 &&
            Math.Abs(point.Y - 0.03 * sign) < 1e-12 && point.Z == 0.005);
        var normals = Assert.IsAssignableFrom<IReadOnlyList<Vector3d>>(mesh.Normals);
        Assert.Contains(Enumerable.Range(0, mesh.Vertices.Count), index =>
            Math.Abs(mesh.Vertices[index].Y - 0.04 * sign) < 1e-12 && mesh.Vertices[index].Z == 0.005 &&
            normals[index].Z == -1);
    }

    [Theory]
    [InlineData(75, 5, Math.PI / 2)]
    [InlineData(80, 0, -Math.PI / 2)]
    public void TessellatesCircularCornersOnBothFaces(double centerX, double centerY, double sweep)
    {
        ModelVector3D[] boundary = [new(0, 0, 0), new(75, 0, 0), new(80, 5, 0), new(80, 40, 0), new(0, 40, 0)];
        var plate = new ModelPlateGeometry(5, new(0, 0, 1), boundary,
            boundary.Select(point => point with { Z = 5 }).ToArray(), [new(1, new(centerX, centerY, 2.5), 5, sweep)]);

        var result = TdbSceneReader.Read(SinglePartModel("PL5", null, null, plate: plate));
        var mesh = Assert.Single(result.Document.Geometries);
        Assert.Equal(1, result.CenteredPlateCount);
        const int verticesPerFace = 22;
        Assert.Equal(4 * verticesPerFace - 4, mesh.Indices.Count / 3);
        foreach (var face in new[] { mesh.Vertices.Take(verticesPerFace), mesh.Vertices.Skip(verticesPerFace).Take(verticesPerFace) })
        {
            int onCircle = face.Count(p => Math.Abs(double.Hypot(p.X - centerX * 0.001, p.Y - centerY * 0.001)
                - 0.005) <= 1e-12);
            Assert.Equal(19, onCircle);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void RendersDisjointThroughOpeningsWithClosedWalls(bool reverse, bool vertical)
    {
        var normal = vertical ? new ModelVector3D(0, -1, 0) : new ModelVector3D(0, 0, 1);
        var host = MakePlate([(0, 0), (120, 0), (120, 40), (65, 40), (65, 90), (0, 90)], 0, 5, reverse);
        var first = MakePlate([(20, 10), (40, 10), (40, 30), (20, 30)], -4, 9, !reverse);
        var second = MakePlate([(70, 10), (100, 10), (100, 30), (90, 30), (90, 20), (70, 20)], -4, 9, reverse);
        var result = TdbSceneReader.Read(PlateWithCuts(host, first, second));
        var mesh = Assert.Single(result.Document.Geometries);
        Assert.Equal(0.00725, AssertClosedAndMeasureCap(mesh, new(normal.X, normal.Y, normal.Z)), 12);

        ModelPlateGeometry MakePlate((double X, double Y)[] loop, double bottom, double top, bool flip)
        {
            if (flip) Array.Reverse(loop);
            return new(top - bottom, normal, loop.Select(p => Map(p, bottom)).ToArray(), loop.Select(p => Map(p, top)).ToArray());
        }

        ModelVector3D Map((double X, double Y) p, double depth) =>
            vertical ? new(p.X, -depth, p.Y) : new(p.X, p.Y, depth);
    }

    [Theory]
    [InlineData(0, 20, -4, 9, false, 2900)]
    [InlineData(-5, 10, -4, 9, false, 3050)]
    [InlineData(-15, 0, -4, 9, false, 3200)]
    [InlineData(10, 20, -4, 5, false, 3200)]
    [InlineData(10, 20, -4, 9, true, 2900)]
    public void ClipsEdgeNotchesAndUnionsOverlappingThroughCuts(int left, int right, int bottom, int top,
        bool overlap, int remainingArea)
    {
        var host = TestPlate([new(0, 0, 0), new(80, 0, 0), new(80, 40, 0), new(0, 40, 0)]);
        var first = RectangularCut(left, 10, right, 25, bottom, top);
        var model = overlap ? PlateWithCuts(host, first, RectangularCut(15, 10, 30, 25, -4, 9, reverse: true))
            : PlateWithCuts(host, first);
        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        Assert.Equal(remainingArea * 1e-6, AssertClosedAndMeasureCap(mesh, new(0, 0, 1)), 12);
        if (remainingArea == 3200) Assert.Equal(36, mesh.Indices.Count);
    }

    [Fact]
    public void RendersBothClosedPiecesWhenAThroughCutSplitsAPlate()
    {
        var host = TestPlate([new(0, 0, 0), new(80, 0, 0), new(80, 40, 0), new(0, 40, 0)]);
        var cut = RectangularCut(30, -10, 50, 50, -4, 9);
        var mesh = Assert.Single(TdbSceneReader.Read(PlateWithCuts(host, cut)).Document.Geometries);
        Assert.Equal(0.0024, AssertClosedAndMeasureCap(mesh, new(0, 0, 1)), 12);
        Assert.Equal(72, mesh.Indices.Count);
        for (int i = 0; i < mesh.Indices.Count; i += 3)
        {
            double[] x = mesh.Indices.Skip(i).Take(3).Select(index => mesh.Vertices[index].X).ToArray();
            Assert.True(x.All(v => v <= 0.03 + 1e-12) || x.All(v => v >= 0.05 - 1e-12));
        }
    }

    [Fact]
    public void RendersAnIslandInsideTheUnionOfThroughCuts()
    {
        var host = TestPlate([new(0, 0, 0), new(100, 0, 0), new(100, 100, 0), new(0, 100, 0)]);
        var model = PlateWithCuts(host,
            RectangularCut(20, 20, 80, 40, -4, 9), RectangularCut(20, 60, 80, 80, -4, 9),
            RectangularCut(20, 40, 40, 60, -4, 9), RectangularCut(60, 40, 80, 60, -4, 9));
        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        Assert.Equal(0.0068, AssertClosedAndMeasureCap(mesh, new(0, 0, 1)), 12);
    }

    [Fact]
    public void PreservesThePartWithoutGeometryWhenACutRemovesItsBody()
    {
        var host = TestPlate([new(0, 0, 0), new(80, 0, 0), new(80, 40, 0), new(0, 40, 0)]);
        var cut = RectangularCut(-10, -10, 90, 50, -4, 9);
        var result = TdbSceneReader.Read(PlateWithCuts(host, cut));
        Assert.Equal(1, result.PartCount);
        Assert.Equal(0, result.ElementsWithGeometry);
        Assert.Equal(0, result.ProxyBoxCount);
        Assert.Empty(result.GeometryDiagnostics);
    }

    [Fact]
    public void JoinsTheDifferentFaceSectionsOfAnInclinedEdgeCut()
    {
        var host = TestPlate([new(0, 0, 0), new(80, 0, 0), new(80, 40, 0), new(0, 40, 0)]);
        var mesh = Assert.Single(TdbSceneReader.Read(PlateWithCuts(host, InclinedCut(-5, 15))).Document.Geometries);

        Assert.Equal(0.002975, AssertClosedAndMeasureCap(mesh, new(0, 0, 1)), 12);
        Assert.Equal(0.00303125, AssertClosedAndMeasureCap(mesh, new(0, 0, -1)), 12);
        Assert.Contains(mesh.Vertices, p => Math.Abs(p.X - 0.015) < 1e-12 && Math.Abs(p.Z - 0.005) < 1e-12);
        Assert.Contains(mesh.Vertices, p => Math.Abs(p.X - 0.01125) < 1e-12 && Math.Abs(p.Z) < 1e-12);
        Assert.Contains(mesh.Normals!, n => Math.Abs(n.X + 0.8) < 1e-12 && Math.Abs(n.Z - 0.6) < 1e-12);
    }

    [Fact]
    public void RetainsParallelCutsWhenAnInclinedCutChangesBoundaryTopology()
    {
        var host = TestPlate([new(0, 0, 0), new(80, 0, 0), new(80, 40, 0), new(0, 40, 0)]);
        var model = PlateWithCuts(host, InclinedCut(1, 15), RectangularCut(50, 10, 60, 25, -4, 9));
        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);

        Assert.Equal(0.00305, AssertClosedAndMeasureCap(mesh, new(0, 0, 1)), 12);
        Assert.Equal(0.00305, AssertClosedAndMeasureCap(mesh, new(0, 0, -1)), 12);
    }

    private static ModelPlateGeometry InclinedCut(double left, double right)
    {
        var axis = new ModelVector3D(0.6, 0, 0.8);
        (double X, double Y)[] section = [(left, 10), (right, 10), (right, 25), (left, 25)];
        return new(60, axis, section.Select(p => Face(p, -30)).ToArray(), section.Select(p => Face(p, 30)).ToArray());

        ModelVector3D Face((double X, double Y) p, double halfThickness)
        {
            double distance = halfThickness - p.X * axis.X - 2.5 * axis.Z;
            return new(p.X + axis.X * distance, p.Y, 5 + axis.Z * distance);
        }
    }

    private static ModelPlateGeometry RectangularCut(int left, int front, int right, int back, int bottom,
        int top, bool reverse = false)
    {
        ModelVector3D[] face = [new(left, front, bottom), new(right, front, bottom),
            new(right, back, bottom), new(left, back, bottom)];
        if (reverse) Array.Reverse(face);
        return new(top - bottom, new(0, 0, 1), face, face.Select(p => p with { Z = top }).ToArray());
    }

    private static double AssertClosedAndMeasureCap(SceneGeometry mesh, Vector3d normal)
    {
        var edges = new Dictionary<(Vector3d, Vector3d), int>();
        double capArea = 0;
        for (int i = 0; i < mesh.Indices.Count; i += 3)
        {
            var a = mesh.Vertices[mesh.Indices[i]];
            var b = mesh.Vertices[mesh.Indices[i + 1]];
            var c = mesh.Vertices[mesh.Indices[i + 2]];
            var face = Vector3d.Cross(b - a, c - a);
            Assert.True(Vector3d.Dot(face, mesh.Normals![mesh.Indices[i]]) > 0);
            double area = Vector3d.Dot(face, normal) / 2;
            if (area > 1e-12 && Math.Abs(Vector3d.Dot(b - a, normal)) < 1e-12 &&
                Math.Abs(Vector3d.Dot(c - a, normal)) < 1e-12)
                capArea += area;
            foreach (var edge in new[] { (a, b), (b, c), (c, a) })
                edges[edge] = edges.GetValueOrDefault(edge) + 1;
        }
        Assert.All(edges, edge =>
        {
            Assert.Equal(1, edge.Value);
            Assert.Equal(1, edges[(edge.Key.Item2, edge.Key.Item1)]);
        });

        return capArea;
    }

    private static TeklaModel PlateWithCuts(ModelPlateGeometry plate, params ModelPlateGeometry[] tools)
    {
        var model = SinglePartModel("PL5", null, null, plate: plate);
        model.Parts[0].GeometryOperations = tools.Select((tool, i) =>
        {
            var operand = SinglePartModel("PL13", null, null, type: 11, plate: tool).Parts[0];
            return new ModelPartGeometryOperation(new(i, 11, 0, 0, "", 0), operand);
        }).ToArray();
        return model;
    }

    [Fact]
    public void ASelfIntersectingPlateUsesTheExistingProxy()
    {
        var plate = TestPlate([new(0, 0, 0), new(80, 35, 0), new(0, 40, 0), new(45, 0, 0)]);
        var result = TdbSceneReader.Read(SinglePartModel("PL5", new(1, 0, 0, 0), new(2, 80, 0, 0), plate: plate));
        Assert.Equal(0, result.CenteredPlateCount);
        Assert.Equal(1, result.ProxyBoxCount);
        Assert.Equal(TdbGeometryDiagnosticKind.FallbackDimensions, Assert.Single(result.GeometryDiagnostics).Kind);
    }

    [Fact]
    public void SweepsAClosedHollowSectionAlongBothLegsAndTheBend()
    {
        var path = new ModelPolybeamPath([new(0, 0, 0), new(80, 0, 0), new(100, 20, 0), new(100, 100, 0)],
            new(1, new(80, 20, 0), new(0, 0, 1), 20, Math.PI / 2));
        var result = TdbSceneReader.Read(SinglePartModel("PIPE", new(1, 0, 0, 0), new(2, 100, 0, 0),
            type: 2, roundSection: new(20, 12), polybeamPath: path));

        Assert.Equal(1, result.RoundSectionCount);
        Assert.Equal(0, result.ProxyBoxCount);
        var mesh = Assert.Single(result.Document.Geometries);
        Assert.Equal(0.1, mesh.Vertices.Max(p => p.Y), 12);
        Assert.Equal(0.11, mesh.Vertices.Max(p => p.X), 12);
        double capArea = 36 * Math.Sin(Math.Tau / 72) * (0.01 * 0.01 - 0.006 * 0.006);
        Assert.Equal(capArea, AssertClosedAndMeasureCap(mesh, new(-1, 0, 0)), 12);
        Assert.Equal(capArea, AssertClosedAndMeasureCap(mesh, new(0, 1, 0)), 12);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SweepsAClosedRectangleAndFitsItsEndToAVerticalPlane(bool fit)
    {
        var normal = new Vector3d(-2, -1, 0).Normalized();
        var path = new ModelPolybeamPath([new(2000, 0, 0), new(0, 2000, 0)],
            new(0, default, new(0, 0, 1), 2000, Math.PI / 2));
        var model = SinglePartModel("100*200", new(1, 2000, 0, 0), new(2, 1500, 1250, 0),
            type: 2, rectangularSection: new(100, 200), polybeamPath: path, sweptPlacement: new(50, 100));
        if (fit)
            SetPlaneOperations(model, (9, new(0, 2000, 0), new(normal.X, normal.Y, normal.Z)));

        var result = TdbSceneReader.Read(model);
        Assert.Equal(1, result.RectangularSectionCount);
        Assert.Equal(0, result.ProxyBoxCount);
        var mesh = Assert.Single(result.Document.Geometries);
        Assert.Equal(0, mesh.Vertices.Min(p => p.Z), 12);
        Assert.Equal(0.1, mesh.Vertices.Max(p => p.Z), 12);
        Assert.Equal(2.2, mesh.Vertices.Max(p => double.Hypot(p.X, p.Y)), 12);
        Assert.Equal(0.02, AssertClosedAndMeasureCap(mesh, new(0, -1, 0)), 12);
        if (fit)
        {
            var onPlane = mesh.Vertices.Where(v => Math.Abs(Vector3d.Dot(v - new Vector3d(0, 2, 0), normal)) < 1e-12)
                .Distinct().ToArray();
            Assert.Equal(4, onPlane.Length);
            Assert.Contains(onPlane, p => p.X < -0.05);
            Assert.All(mesh.Vertices, v => Assert.True(Vector3d.Dot(v - new Vector3d(0, 2, 0), normal) <= 1e-12));
            Assert.True(AssertClosedAndMeasureCap(mesh, normal) > 0.02);
        }
        else
        {
            Assert.Equal(0, mesh.Vertices.Min(v => v.X), 12);
            Assert.Equal(0.02, AssertClosedAndMeasureCap(mesh, new(-1, 0, 0)), 12);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SweepsACenteredRectangularBendWithTwoTangentLegs(bool trim)
    {
        var path = new ModelPolybeamPath([new(0, 0, 0), new(0, 0, 100), new(0, 20, 120), new(0, 100, 120)],
            new(1, new(0, 20, 100), new(-1, 0, 0), 20, Math.PI / 2));
        var model = SinglePartModel("40*10", new(1, 0, 0, 0), new(2, 0, 0, 120),
            type: 2, rectangularSection: new(40, 10), polybeamPath: path);
        if (trim)
            SetPlaneOperations(model, (12, new(0, 60, 0), new(0, 1, 0)));

        var result = TdbSceneReader.Read(model);
        Assert.Equal(1, result.RectangularSectionCount);
        Assert.Equal(0, result.ProxyBoxCount);
        var mesh = Assert.Single(result.Document.Geometries);
        Assert.Equal(trim ? 0.06 : 0.1, mesh.Vertices.Max(v => v.Y), 12);
        Assert.Equal(0.125, mesh.Vertices.Max(v => v.Z), 12);
        Assert.Equal(0.04, mesh.Vertices.Max(v => v.X) - mesh.Vertices.Min(v => v.X), 12);
        double length = 100 + 18 * 20 * Math.Sin(Math.PI / 36) + (trim ? 40 : 80);
        Assert.Equal(40 * 10 * length / 1e9, ClosedVolume(mesh, -Vector3d.UnitZ), 12);
    }

    [Theory]
    [InlineData(200, 600, 0, 40, 70, 0.0376, 0.1)]
    [InlineData(-100, 1100, 300, 40, 70, 0.028, 0.1)]
    [InlineData(-100, 1100, 300, 70, 110, 0.028, 0.07)]
    [InlineData(-100, 1100, 300, 100, 120, 0.04, 0.1)]
    [InlineData(-100, 1100, 300, -10, 120, 0, 0)]
    public void AppliesHorizontalPlateCutsToAClosedRectangularPrism(
        double toolLeft, double toolRight, double toolFront, double toolBottom, double toolTop,
        double volume, double top)
    {
        var model = RectangularPrismWithCut(toolLeft, toolRight, toolFront, toolBottom, toolTop, numeric: false);
        var result = TdbSceneReader.Read(model);
        if (volume == 0)
        {
            Assert.Empty(result.Document.Geometries);
            return;
        }
        var mesh = Assert.Single(result.Document.Geometries);
        Assert.Equal(top, mesh.Vertices.Max(p => p.Z), 12);
        Assert.Equal(volume, ClosedVolume(mesh), 12);
    }

    [Theory]
    [InlineData(false, false, 0.04)]
    [InlineData(true, true, 0.04)]
    [InlineData(true, false, 0.0376)]
    public void ResolvesNumericPrismCutOnlyWithAnUnambiguousCatalog(bool useCatalog, bool collision, double volume)
    {
        var model = RectangularPrismWithCut(200, 600, 0, 40, 70, numeric: true);
        using var stream = new MemoryStream(Synthetic.Gzip(Synthetic.ProfileCatalogPayload(
            collision ? [Synthetic.CatalogName(7, Synthetic.Ascii("30"))] : [])));
        var options = new TdbSceneOptions
        {
            ProfileCatalog = useCatalog ? Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream)) : null,
        };
        var mesh = Assert.Single(TdbSceneReader.Read(model, options).Document.Geometries);
        Assert.Equal(volume, ClosedVolume(mesh), 12);
    }

    [Theory]
    [InlineData(false, false, 40, 70, 0.04)]
    [InlineData(true, true, 40, 70, 0.04)]
    [InlineData(true, false, 40, 70, 0.03808)]
    [InlineData(true, false, -10, 120, 0.0336)]
    public void AppliesANumericOpeningToAContourSlab(bool useCatalog, bool collision, double bottom, double top,
        double volume)
    {
        ModelVector3D[] lower = [new(0, -200, 0), new(1000, -200, 0), new(1000, 200, 0), new(0, 200, 0)];
        var host = new ModelPlateGeometry(100, new(0, 0, 1), lower,
            lower.Select(p => p with { Z = 100 }).ToArray());
        var slab = SinglePartModel("PL100", null, null, plate: host);
        var tool = RectangularPrismWithCut(200, 600, 80, bottom, top, numeric: true, back: -80);
        string profile = tool.Parts[0].GeometryOperations[0].Operand.Profile;
        slab.Parts[0].GeometryOperations = tool.Parts[0].GeometryOperations;
        using var stream = new MemoryStream(Synthetic.Gzip(Synthetic.ProfileCatalogPayload(
            collision ? [Synthetic.CatalogName(7, Synthetic.Ascii(profile))] : [])));
        var options = new TdbSceneOptions
        {
            ProfileCatalog = useCatalog ? Assert.IsType<ProfileCatalogDocument>(TdbFile.Open(stream)) : null,
        };

        var mesh = Assert.Single(TdbSceneReader.Read(slab, options).Document.Geometries);
        Assert.Equal(volume, ClosedVolume(mesh), 11);
    }

    [Theory]
    [InlineData(40, 70, 0.0352)]
    [InlineData(60, 90, 0.0344)]
    public void SubtractsTheUnionOfHorizontalToolsAtTheirOwnDepths(double secondBottom, double secondTop, double volume)
    {
        var model = RectangularPrismWithCut(200, 600, 0, 40, 70, numeric: false);
        var other = RectangularPrismWithCut(400, 800, 100, secondBottom, secondTop, numeric: false);
        var part = model.Parts[0];
        part.GeometryOperations = [.. part.GeometryOperations, .. other.Parts[0].GeometryOperations];

        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        Assert.Equal(volume, ClosedVolume(mesh), 12);
    }

    [Fact]
    public void ClosesALayerWithAShallowAngleAlongTheSideOfThePrism()
    {
        var model = RectangularPrismWithCut(100, 900, 350, 40, 70, numeric: false);
        ModelVector3D[] lower = [new(100, 199.999, 40), new(900, 199.998, 40),
            new(900, 350, 40), new(100, 350, 40)];
        var tool = new ModelPlateGeometry(30, new(0, 0, 1), lower,
            lower.Select(p => p with { Z = 70 }).ToArray());
        var operand = SinglePartModel("BL30", null, null, type: 11, plate: tool).Parts[0];
        var part = Assert.Single(model.Parts);
        part.GeometryOperations = [part.GeometryOperations[0] with { Operand = operand }];

        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        Assert.Equal(0.04 - 800 * 0.0015 * 30 / 1e9, ClosedVolume(mesh), 12);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    [InlineData(5, false)]
    [InlineData(6, false)]
    [InlineData(7, false)]
    [InlineData(8, false)]
    [InlineData(9, false)]
    [InlineData(10, false)]
    [InlineData(11, false)]
    [InlineData(12, false)]
    [InlineData(13, false)]
    [InlineData(14, false)]
    [InlineData(15, false)]
    [InlineData(16, false)]
    [InlineData(17, false)]
    [InlineData(18, false)]
    [InlineData(19, false)]
    [InlineData(20, false)]
    [InlineData(7, true)]
    [InlineData(18, true)]
    public void PairsCutLayerEdgesAfterRotatedIntersections(double angleDegrees, bool cutBelowInterface)
    {
        double angle = angleDegrees * Math.PI / 180;
        double cos = Math.Cos(angle), sin = Math.Sin(angle);
        var frame = new ModelPartFrame(default, new(9, new(cos, sin, 0), new(0, 0, 1)));
        var model = SinglePartModel("100*400", new(1, 0, 0, 0), new(2, 1000 * cos, 1000 * sin, 0),
            type: 2, frame: frame, rectangularSection: new(100, 400), rectangularPlacement: new(0, 0, 50, 0));
        var through = Operation(1, -10, 110, [(800, -250), (900, -250), (900, -150), (800, -150)]);
        var partial = Operation(2, cutBelowInterface ? -10 : 60, cutBelowInterface ? 40 : 110,
            [(-40, 100), (200, 100), (237, 248), (-40, 248)]);
        var part = Assert.Single(model.Parts);
        part.GeometryOperations = [through, partial];

        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        Assert.Equal(0.04 - (100 * 50 * 100 + 21250 * 40) / 1e9, ClosedVolume(mesh), 8);

        ModelPartGeometryOperation Operation(int id, double bottom, double top, (double X, double Y)[] loop)
        {
            ModelVector3D[] points = loop.Select(p =>
                new ModelVector3D(p.X * cos - p.Y * sin, p.X * sin + p.Y * cos, bottom)).ToArray();
            var tool = new ModelPlateGeometry(top - bottom, new(0, 0, 1), points,
                points.Select(p => p with { Z = top }).ToArray());
            var operand = SinglePartModel("BL", null, null, type: 11, plate: tool).Parts[0];
            return new(new(id, 11, 0, 0, "", 0), operand);
        }
    }

    [Theory]
    [InlineData(0, 0, true, 1)]
    [InlineData(40, 0, true, 1)]
    [InlineData(0, 140, false, 1)]
    [InlineData(0, -50, true, 2)]
    public void CutsABentRoundChannelThroughTheSideAndRespectsTheOtherEnd(
        double bottom, double offset, bool applies, int count)
    {
        ModelVector3D[] outline = [new(-150, -150, 0), new(150, -150, 0), new(150, 150, 0), new(-150, 150, 0)];
        var panel = new ModelPlateGeometry(600, new(0, 0, 1), outline,
            outline.Select(point => point with { Z = 600 }).ToArray());
        var model = SinglePartModel("PL600", null, null, type: 2, plate: panel);
        var part = Assert.Single(model.Parts);
        part.GeometryOperations = Enumerable.Range(0, count).Select(i => Cutter(102 + i, offset + i * 100)).ToArray();

        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        double area = 8 * 20 * 20 * Math.Sin(Math.Tau / 16);
        double cutVolume = area * (200 - bottom + 150 + 8 * 100 * Math.Sin(Math.PI / 16)) / 1e9;

        Assert.Equal(0.054 - (applies ? count * cutVolume : 0), ClosedVolume(mesh), 10);

        ModelPartGeometryOperation Cutter(int id, double y)
        {
            var path = new ModelPolybeamPath([new(-100, y, bottom), new(-100, y, 200),
                new(0, y, 300), new(250, y, 300)], new(1, new(0, y, 200), new(0, 1, 0), 100, Math.PI / 2));
            var cutter = SinglePartModel("O40-3", null, null, type: 11, roundSection: new(40, 34), polybeamPath: path,
                id: id).Parts[0];
            var plane = new ModelObject(id + 10, Guid.Empty, 12, 0, 1, null, null);
            cutter.PlaneOperations = [new(new(2, 12, cutter.Id, plane.Id, "", 0), cutter, plane,
                new(plane.Id, 1, 150, 0, 0, 0), default, new(1, 0, 0))];
            cutter.StoredPlaneOperationCount = 1;
            return new(new(id, 11, part.Id, cutter.Id, "", 0), cutter);
        }
    }

    [Theory]
    [InlineData(200, 50, 20, 650, true, 2)]
    [InlineData(-200, 50, 20, 650, true, 2)]
    [InlineData(200.00005, 50, 20, 650, true, 2)]
    [InlineData(195, 50, 20, 650, true, 0)]
    [InlineData(200, 5, 20, 650, true, 0)]
    [InlineData(200, 50, 430, 650, true, 0)]
    [InlineData(200, 50, 20, 306, true, 0)]
    [InlineData(200, 50, 20, 650, false, 0)]
    public void SubtractsOnlyDisjointTaperedPocketsOpeningOnOneFace(
        double endY, double centerZ, double depth, double secondX, bool defaultPosition, int applied)
    {
        var frame = new ModelPartFrame(default, new(9, new(1, 0, 0), new(0, 0, 1)));
        var model = SinglePartModel("100*400", new(1, 0, 0, 0), new(2, 1000, 0, 0),
            type: 2, frame: frame, rectangularSection: new(100, 400), rectangularPlacement: new(0, 0, 50, 0));
        var part = Assert.Single(model.Parts);
        part.GeometryOperations = [Tool(300, 1), Tool(secondX, 2)];
        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);

        double contactDepth = depth + 200 - Math.Abs(endY);
        double cavityVolume = contactDepth * (2 * 12 * 18 + 12 * 30 + 20 * 18 + 2 * 20 * 30) / 6 / 1e9;
        Assert.Equal(0.04 - applied * cavityVolume, ClosedVolume(mesh), 12);

        ModelPartGeometryOperation Tool(double x, int id)
        {
            int sign = Math.Sign(endY);
            double startY = endY - sign * depth;
            var toolFrame = new ModelPartFrame(new(x, startY, centerZ), new(7, new(0, sign, 0), new(0, 0, 1)));
            var operand = SinglePartModel("PRMD12*18-20*30", new(1, x, startY, centerZ), new(2, x, endY, centerZ),
                type: 11, frame: toolFrame, taperedSection: new(new(12, 18), new(20, 30)),
                defaultPosition: defaultPosition).Parts[0];
            var geometry = operand.ResolveTaperedRectangularCutGeometry();
            if (defaultPosition)
            {
                var cut = Assert.IsType<ModelTaperedSectionGeometry>(geometry);
                Assert.Equal(new ModelVector3D(0, sign, 0), cut.Axis);
                Assert.Equal(new ModelVector3D(x - sign * 9, startY, centerZ + 6), cut.StartContour[0]);
                Assert.Equal(new ModelVector3D(x + sign * 15, endY, centerZ - 10), cut.EndContour[2]);
            }
            else
                Assert.Null(geometry);
            return new(new(id, 11, 0, 0, "", 0), operand);
        }
    }

    [Fact]
    public void PreservesDisjointTaperedPocketsOnAClippedFace()
    {
        var frame = new ModelPartFrame(default, new(9, new(1, 0, 0), new(0, 0, 1)));
        var model = SinglePartModel("120*300", new(1, 0, 0, 0), new(2, 3400, 0, 0),
            type: 2, frame: frame, rectangularSection: new(120, 300), rectangularPlacement: new(0, 0, 60, 0));
        SetPlaneOperations(model, (12, new(26, 0, 0), new(-0.8, 0, 0.6)),
            (12, new(3290, 0, 0), new(0.6, 0, 0.8)));
        double solidVolume = ClosedVolume(Assert.Single(TdbSceneReader.Read(model).Document.Geometries));
        var part = Assert.Single(model.Parts);
        const int pockets = 17;
        part.GeometryOperations = Enumerable.Range(0, pockets).Select(index =>
        {
            double x = 200 + 160 * index;
            var toolFrame = new ModelPartFrame(new(x, 130, 54), new(7, new(0, 1, 0), new(0, 0, 1)));
            var tool = SinglePartModel("PRMD16*22-26*30", new(1, x, 130, 54), new(2, x, 150, 54),
                type: 11, frame: toolFrame, taperedSection: new(new(16, 22), new(26, 30)),
                defaultPosition: true).Parts[0];
            return new ModelPartGeometryOperation(new(index + 1, 11, 0, 0, "", 0), tool);
        }).ToArray();

        double pocketVolume = 20d * (2 * 16 * 22 + 16 * 30 + 26 * 22 + 2 * 26 * 30) / 6 / 1e9;
        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        Assert.Equal(solidVolume - pockets * pocketVolume, ClosedVolume(mesh), 12);
    }

    [Theory]
    [InlineData(70, 120, false, false, 0.0364)]
    [InlineData(-20, 30, false, false, 0.0364)]
    [InlineData(70, 120, true, false, 0.0296)]
    [InlineData(70, 120, true, true, 0.0296)]
    public void AppliesAShallowContourCutOnAPlate(int bottom, int top, bool throughCut, bool polygonal, double volume)
    {
        ModelVector3D[] lower = [new(0, -200, 0), new(1000, -200, 0), new(1000, 200, 0), new(0, 200, 0)];
        var plate = new ModelPlateGeometry(100, new(0, 0, 1), lower,
            lower.Select(p => p with { Z = 100 }).ToArray());
        var first = RectangularPrismWithCut(200, 600, 0, -10, 110, numeric: false);
        var second = RectangularPrismWithCut(400, 800, 100, bottom, top, numeric: false);
        var shallowGeometry = second.Parts[0].GeometryOperations[0].Operand.CenteredPlateGeometry!;
        var model = throughCut
            ? PlateWithCuts(plate, first.Parts[0].GeometryOperations[0].Operand.CenteredPlateGeometry!, shallowGeometry)
            : PlateWithCuts(plate, shallowGeometry);
        var part = model.Parts[0];
        if (polygonal)
        {
            var shallow = part.GeometryOperations[1];
            var operand = SinglePartModel("BL50", null, null, type: 11, plate: shallowGeometry).Parts[0];
            part.GeometryOperations = [part.GeometryOperations[0], shallow with { Operand = operand }];
        }
        var result = TdbSceneReader.Read(model);
        Assert.Equal(1, result.CenteredPlateCount);
        Assert.Equal(volume, ClosedVolume(Assert.Single(result.Document.Geometries)), 12);
    }

    [Fact]
    public void ClosesAnEntirelyInternalHorizontalCut()
    {
        var model = RectangularPrismWithCut(200, 600, 80, 40, 70, numeric: false, back: -80);
        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        Assert.Equal(0.03808, ClosedVolume(mesh), 12);
    }

    [Theory]
    [InlineData(0.00005, 400)]
    [InlineData(0.002, 1000)]
    public void RemovesOnlyTheNearCoincidentFragmentInTheCutLayers(double gap, double bottomEnd)
    {
        var model = RectangularPrismWithCut(400, 1000 - gap, 300, -10, 40, numeric: false);

        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        double bottom = mesh.Vertices.Min(point => point.Z);
        Assert.Equal(bottomEnd * 0.001, mesh.Vertices.Where(point => point.Z == bottom).Max(point => point.X), 10);
        Assert.Equal(1, mesh.Vertices.Max(point => point.X), 10);
        double remainingLength = bottomEnd == 400 ? 400 : 400 + gap;
        Assert.Equal(0.024 + remainingLength * 400 * 40 / 1e9, ClosedVolume(mesh), 12);
    }

    [Theory]
    [InlineData(0.00005, false)]
    [InlineData(0.002, true)]
    public void ClosesAContourCutAlongTheStockSide(double gap, bool retainsTip)
    {
        var model = RectangularPrismWithCut(400, 1100, 300, -10, 40, numeric: false);
        ModelVector3D[] lower = [new(400, -200.00001, -10), new(1100, -200 + gap, -10),
            new(1100, 300, -10), new(400, 300, -10)];
        var cutter = new ModelPlateGeometry(50, new(0, 0, 1), lower,
            lower.Select(point => point with { Z = 40 }).ToArray());
        var operand = SinglePartModel("BL50", null, null, type: 11, plate: cutter).Parts[0];
        model.Parts[0].GeometryOperations = [new(new(1, 11, 0, 0, "", 0), operand)];

        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        Assert.True(ClosedVolume(mesh) >= 0.0304 - 1e-9);
        Assert.Equal(retainsTip, mesh.Vertices.Any(point => point.Z == 0 && point.X == 1));
    }

    [Theory]
    [InlineData(40, 70, 250, false, 0.0352)]
    [InlineData(-10, 50, 250, false, 0.032)]
    [InlineData(0, 50, 250, false, 0.032)]
    [InlineData(40, 70, 150, false, 0.04)]
    [InlineData(40, 70, 250, true, 0.0337)]
    public void CutsThroughTheSideOfARectangularSectionAfterHorizontalCuts(
        double low, double high, double depth, bool horizontal, double volume)
    {
        var model = RectangularPrismWithCut(300, 750, 0, 50, 80, numeric: false);
        var part = model.Parts[0];
        var cut = VerticalCut(2, 200, 600, low, high, depth);
        part.GeometryOperations = horizontal ? [.. part.GeometryOperations, cut] : [cut];

        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        Assert.Equal(volume, ClosedVolume(mesh), 10);
    }

    [Fact]
    public void SubtractsOverlappingSideAndLayerCutsFromTheSamePanel()
    {
        var model = RectangularPrismWithCut(825, 1100, 75, 10, 80, numeric: false);
        var part = model.Parts[0];
        part.GeometryOperations = [.. part.GeometryOperations,
            VerticalCut(2, 510, 980, -2, 52, 250),
            VerticalCut(3, 510.004, 980.004, 0, 52, 250)];

        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        double verticalVolume = 470.004 * 52 * 400;
        double horizontalVolume = 175 * 275 * 70;
        double overlapVolume = 155.004 * 275 * 42;
        Assert.Equal((1000 * 400 * 100 - verticalVolume - horizontalVolume + overlapVolume) / 1e9,
            ClosedVolume(mesh), 10);
    }

    [Fact]
    public void IncludesTheNarrowRemainderOfAnOverlappingVerticalCut()
    {
        var model = RectangularPrismWithCut(300, 750, 0, 50, 80, numeric: false);
        model.Parts[0].GeometryOperations = [
            VerticalCut(1, 200, 600, 40, 70, 250),
            VerticalCut(2, 200.004, 600.004, 40, 70, 250),
        ];
        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        Assert.Equal(0.035199952, ClosedVolume(mesh), 10);
    }

    [Theory]
    [InlineData(0.00012, 0.4)]
    [InlineData(0.002, 1.0)]
    public void ClipsDetachedNearCoincidentPlateEdgesWithoutDiscardingWiderPieces(double edgeShift, double maxX)
    {
        var host = TestPlate([new(0, 0, 0), new(1000, 0, 0), new(1000, 100, 0), new(0, 100, 0)]);
        var model = SinglePartModel("PL5", null, null, plate: host);
        ModelVector3D[] bottom =
        [
            new(400, -edgeShift, -2), new(1200, edgeShift, -2), new(1200, 120, -2), new(400, 120, -2),
        ];
        var tool = new ModelPlateGeometry(10, new(0, 0, 1), bottom, bottom.Select(p => p with { Z = 8 }).ToArray());
        var operand = SinglePartModel("BL10", null, null, type: 11, plate: tool).Parts[0];
        model.Parts[0].GeometryOperations = [new(new(1, 11, 0, 0, "", 0), operand)];

        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        Assert.Equal(maxX, mesh.Vertices.Max(p => p.X), 10);
        Assert.True(AssertClosedAndMeasureCap(mesh, Vector3d.UnitZ) >= 0.04);
    }

    private static ModelPartGeometryOperation VerticalCut(int id, double left, double right, double low, double high,
        double depth)
    {
        ModelVector3D[] negative = [new(left, -depth, low), new(right, -depth, low),
            new(right, -depth, high), new(left, -depth, high)];
        var tool = new ModelPlateGeometry(2 * depth, new(0, 1, 0), negative,
            negative.Select(p => p with { Y = depth }).ToArray());
        var operand = SinglePartModel("BL", null, null, type: 11, plate: tool).Parts[0];
        return new(new(id, 11, 0, 0, "", 0), operand);
    }

    private static TeklaModel RectangularPrismWithCut(double left, double right, double front, double bottom, double top,
        bool numeric, double back = -300)
    {
        var frame = new ModelPartFrame(default, new(9, new(1, 0, 0), new(0, 0, 1)));
        var model = SinglePartModel("100*400", new(1, 0, 0, 0), new(2, 1000, 0, 0),
            type: 2, frame: frame, rectangularSection: new(100, 400), rectangularPlacement: new(0, 0, 50, 0));
        ModelVector3D[] lower = [new(left, back, bottom), new(right, back, bottom),
            new(right, front, bottom), new(left, front, bottom)];
        if (numeric)
            lower = [lower[0], lower[0] with { X = left + 0.000001 }, .. lower[1..]];
        var cutter = new ModelPlateGeometry(top - bottom, new(0, 0, 1), lower,
            lower.Select(p => p with { Z = top }).ToArray());
        var operand = SinglePartModel("30", null, null, type: 11,
            plate: numeric ? null : cutter, numericPlate: numeric ? cutter : null).Parts[0];
        model.Parts[0].GeometryOperations = [new(new(1, 11, 0, 0, "", 0), operand)];
        return model;
    }

    [Fact]
    public void SubtractsOnlyTheSavedDepthOfAFiniteRoundTool()
    {
        var frame = new ModelPartFrame(default, new(1, new(1, 0, 0), new(0, 0, 1)));
        var model = SinglePartModel("100*400", new(1, 0, 0, 0), new(2, 1000, 0, 0),
            type: 2, frame: frame, rectangularSection: new(100, 400), rectangularPlacement: new(0, 0, 50, 0));
        double stockVolume = ClosedVolume(Assert.Single(TdbSceneReader.Read(model).Document.Geometries));
        var toolFrame = new ModelPartFrame(new(500, 0, 30), new(2, new(0, 0, 1), new(0, 1, 0)));
        var operand = SinglePartModel("D30", new(3, 500, 0, 30), new(4, 500, 0, 120),
            type: 11, frame: toolFrame, roundSection: new(30, 0), defaultPosition: true).Parts[0];
        model.Parts[0].GeometryOperations = [new(new(20, 11, 0, 0, "", 0), operand)];

        var cut = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        double removedVolume = 24 * 15 * 15 * Math.Sin(Math.Tau / 24) / 2 * 70 / 1e9;
        Assert.Equal(stockVolume - removedVolume, ClosedVolume(cut), 10);
    }

    private static double ClosedVolume(SceneGeometry mesh, Vector3d? capNormal = null)
    {
        Assert.True(AssertClosedAndMeasureCap(mesh, capNormal ?? Vector3d.UnitZ) > 0);
        return MeasureVolume(mesh);
    }

    private static double MeasureVolume(SceneGeometry mesh)
    {
        double volume = 0;
        Vector3d origin = mesh.Vertices[0];
        for (int i = 0; i < mesh.Indices.Count; i += 3)
        {
            Vector3d a = mesh.Vertices[mesh.Indices[i]] - origin, b = mesh.Vertices[mesh.Indices[i + 1]] - origin,
                c = mesh.Vertices[mesh.Indices[i + 2]] - origin;
            volume += Vector3d.Dot(a, Vector3d.Cross(b, c)) / 6;
        }
        return volume;
    }

    [Theory]
    [InlineData(false, 91, false)]
    [InlineData(true, 89.5, false)]
    [InlineData(false, 91, true)]
    public void PlacesACatalogFaceWithAHoleAtTheStoredOrigin(bool touching, double remainingArea, bool legacy)
    {
        var folder = Directory.CreateTempSubdirectory("tdbio-catalog-");
        try
        {
            const string shapeId = "437b03fa-ebe9-4463-98e0-c119f31e2cad";
            const string geometryId = "ccdeb7ca-82d2-44b9-ab8f-a62b9c823a02";
            string definitions = Directory.CreateDirectory(Path.Combine(folder.FullName, "Shapes")).FullName;
            string geometries = legacy
                ? definitions : Directory.CreateDirectory(Path.Combine(folder.FullName, "ShapeGeometries")).FullName;
            string version = legacy ? "" : """ version="1.0" """;
            string type = legacy ? "<IsSolid>False</IsSolid>" : "<BrepGeomType>2</BrepGeomType><Fingerprint />";
            File.WriteAllText(Path.Combine(definitions, "test.xml"), $"""
                <ImportPart{version}><Info>
                <Name>Shape</Name><BrepStorageId>{geometryId}</BrepStorageId><Guid>{shapeId}</Guid>
                <Extrema><MinPoint X="0" Y="0" Z="0"/><MaxPoint X="10" Y="10" Z="0"/></Extrema>
                {type}
                </Info></ImportPart>
                """);
            (int X, int Y)[] outline = [(0, 0), (10, 0), (10, 10), (0, 10)];
            (int X, int Y)[] hole = touching ? [(2, 5), (5, 2)] : [(3, 3), (3, 6), (6, 6), (6, 3)];
            string nodes = string.Concat(outline.Concat(hole).Select(p => $"<Point><X>{p.X}</X><Y>{p.Y}</Y><Z>0</Z></Point>"));
            string outer = touching ? Loop(0, 1, 2, 3, 0, 4, 5) : Loop(0, 1, 2, 3);
            string inner = touching ? "" : $"<Loop>{Loop(4, 5, 6, 7)}</Loop>";
            string points = legacy ? nodes : $"<Points>{nodes}</Points>";
            File.WriteAllText(Path.Combine(geometries, legacy ? "mesh.xml" : geometryId + ".xml"), $"""
                <Polymesh Guid="{geometryId}">{points}<Faces><Face>
                <OuterLoop>{outer}</OuterLoop><InnerLoops>{inner}</InnerLoops>
                </Face></Faces><Edges /></Polymesh>
                """);

            var frame = new ModelPartFrame(new(900, 1000, 200), new(17, new(0, 1, 0), new(0, 0, 1)));
            var model = SinglePartModel(shapeId, new(1, 100, 200, 300), new(2, 200, 200, 300),
                catalogShape: (Guid.Parse(shapeId), frame));
            var result = TdbSceneReader.Read(model, new TdbSceneOptions { ShapeCatalog = ShapeCatalog.Open(folder.FullName) });
            var mesh = Assert.Single(result.Document.Geometries);
            Assert.Equal(1, result.CatalogShapeCount);
            Assert.Equal(0, result.ProxyBoxCount);
            Assert.All(mesh.Vertices, p => Assert.Equal(0.9, p.X, 12));
            Assert.Equal(1, mesh.Vertices.Min(p => p.Y), 12);
            Assert.Equal(1.01, mesh.Vertices.Max(p => p.Y), 12);
            Assert.Equal(0.2, mesh.Vertices.Min(p => p.Z), 12);
            Assert.Equal(0.21, mesh.Vertices.Max(p => p.Z), 12);
            double area = 0;
            for (int i = 0; i < mesh.Indices.Count; i += 3)
            {
                var a = mesh.Vertices[mesh.Indices[i]];
                var b = mesh.Vertices[mesh.Indices[i + 1]];
                var c = mesh.Vertices[mesh.Indices[i + 2]];
                double triangleArea = Vector3d.Cross(b - a, c - a).X / 2;
                Assert.True(triangleArea > 0);
                area += triangleArea;
            }
            Assert.Equal(remainingArea * 1e-6, area, 12);
        }
        finally
        {
            folder.Delete(recursive: true);
        }

        static string Loop(params int[] indices) => string.Concat(indices.Select(i => $"<Index>{i}</Index>"));
    }

    [Theory]
    [InlineData(190, 210, 10, 0)]
    [InlineData(-10, 10, 20, 0)]
    [InlineData(-300, 300, 400, 0)]
    [InlineData(-310, -290, 0, 0)]
    [InlineData(-10, 10, 20, 0.0005)]
    [InlineData(-10, 10, 0, 0.0015)]
    public void ClipsTheFiniteExtentOfStraightPlTools(double startY, double endY, double removedWidth, double endHeightOffset)
    {
        var frame = new ModelPartFrame(default, new(9, new(1, 0, 0), new(0, 0, 1)));
        var model = SinglePartModel("100*400", new(1, 0, 0, 0), new(2, 1000, 0, 0),
            type: 2, frame: frame, rectangularSection: new(100, 400), rectangularPlacement: new(0, 0, 50, 0));
        Assert.Single(model.Parts).GeometryOperations =
            [StraightPlCutter(1, 500, startY, endY, 50, new(40, 20), default, endHeightOffset)];

        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        Assert.Equal(0.04 - 20 * 40 * removedWidth / 1e9, ClosedVolume(mesh), 12);
    }

    [Theory]
    [InlineData(0.139, 0.000005)]
    [InlineData(0.139, -0.000005)]
    [InlineData(0.140, 0.000006)]
    [InlineData(0.14, -0.000004)]
    [InlineData(0.18, 0.00001)]
    [InlineData(0.18, -0.00001)]
    [InlineData(0.358, 0.00001)]
    [InlineData(0.358, -0.00001)]
    [InlineData(0.0, 0.000006)]
    [InlineData(0.0, -0.000006)]
    public void KeepsANearParallelRectangularCutClosed(double angle, double tilt)
    {
        var (sin, cos) = Math.SinCos(angle);
        var origin = new ModelVector3D(1000, 20000, 12000);
        var direction = new ModelVector3D(cos, sin, 0);
        var up = new ModelVector3D(0, 0, 1);
        var frame = new ModelPartFrame(origin, new(3, direction, up));
        var model = SinglePartModel("5700*200", Point(1, origin), Point(2, At(4300, 0, 0)), type: 2, frame: frame,
            rectangularSection: new(5700, 200), rectangularPlacement: new(0, 0, 2850, 0));
        const double length = 3900;
        var toolOrigin = At(180, 90, 5600);
        var (toolSin, toolCos) = Math.SinCos(angle + tilt);
        var toolAxis = new ModelVector3D(toolCos, toolSin, 0);
        var toolEnd = new ModelVector3D(toolOrigin.X + length * toolAxis.X, toolOrigin.Y + length * toolAxis.Y, toolOrigin.Z);
        var toolFrame = new ModelPartFrame(toolOrigin, new(6, toolAxis, up));
        var tool = SinglePartModel("75*20", Point(4, toolOrigin), Point(5, toolEnd), type: 11, frame: toolFrame,
            rectangularSection: new(75, 20), rectangularPlacement: default(ModelRectangularSectionPlacement));
        model.Parts[0].GeometryOperations = [new(new(1, 11, 0, 0, "", 0), tool.Parts[0])];

        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        // A positive tilt sends a triangular portion of the tool outside the panel's side.
        double outsideArea = 0;
        if (tilt > 0)
        {
            double outsideLength = length - 10 * (1 - Math.Cos(tilt)) / Math.Sin(tilt);
            outsideArea = outsideLength * outsideLength * Math.Tan(tilt) / 2;
        }
        double expected = (4300d * 5700 * 200 - (length * 20 - outsideArea) * 75) / 1e9;
        Assert.InRange(ClosedVolume(mesh), expected - 2e-8, expected + 2e-8);

        ModelVector3D At(double x, double y, double z) =>
            new(origin.X + x * cos - y * sin, origin.Y + x * sin + y * cos, origin.Z + z);
        static ModelPoint Point(int id, ModelVector3D v) => new(id, v.X, v.Y, v.Z);
    }

    [Theory]
    [InlineData(30, 20)]
    [InlineData(10, 10)]
    public void SubtractsATriangularBevelAcrossTheStoredDepth(double endY, double removedLength)
    {
        ModelVector3D[] outline = [new(0, 0, 0), new(80, 0, 0), new(80, 20, 0), new(0, 20, 0)];
        var stock = new ModelPlateGeometry(20, new(0, 0, 1), outline,
            outline.Select(p => p with { Z = 20 }).ToArray());
        var host = Assert.Single(SinglePartModel("PL20", null, null, plate: stock).Parts);
        ModelVector3D[] side = [new(-5, -10, 25), new(15, -10, 25), new(-5, -10, 5)];
        var bevel = new ModelPlateGeometry(endY + 10, new(0, 1, 0), side,
            side.Select(p => p with { Y = endY }).ToArray());
        var operand = Assert.Single(SinglePartModel("PL", null, null, type: 39, plate: bevel, id: 102,
            subtypeOverride: 1).Parts);
        var operation = new ModelPartGeometryOperation(new(1, 39, host.Id, operand.Id, "", 0), operand);
        Assert.True(operation.IsBevelCut);
        operand.IsCuttingOperand = true;
        host.GeometryOperations = [operation];
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var model = new TeklaModel(doc, Guid.NewGuid(), assemblies: [], parts: [operand, host], bolts: [], welds: [],
            objects: [operand, host]);

        var scene = TdbSceneReader.Read(model);
        Assert.Equal(1, scene.PartCount);
        Assert.Equal(0, scene.ProxyBoxCount);
        var mesh = Assert.Single(scene.Document.Geometries);
        Assert.Equal((80 * 20 * 20 - 50 * removedLength) / 1e9, ClosedVolume(mesh), 12);
    }

    [Theory]
    [InlineData(25)]
    [InlineData(10000)]
    public void BoundsTheChordErrorOfACircularPlateBoundary(double radius)
    {
        ModelVector3D[] lower = [default, new(radius, 0, 0), new(0, radius, 0)];
        var plate = new ModelPlateGeometry(200, new(0, 0, 1), lower,
            lower.Select(p => p with { Z = 200 }).ToArray(), [new(1, new(0, 0, 100), radius, Math.PI / 2)]);
        var model = SinglePartModel("PL200", null, null, plate: plate);

        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        double radiusMetres = radius / 1000;
        Vector3d[] arc = mesh.Vertices.Where(p => p.Z == 0 && p != Vector3d.Zero)
            .Distinct().OrderBy(p => Math.Atan2(p.Y, p.X)).ToArray();
        Assert.True(arc.Length >= 19);
        Assert.All(arc, point => Assert.Equal(radiusMetres, double.Hypot(point.X, point.Y), 11));
        for (int i = 1; i < arc.Length; i++)
        {
            var midpoint = (arc[i - 1] + arc[i]) / 2;
            Assert.InRange(radiusMetres - double.Hypot(midpoint.X, midpoint.Y), 0, 0.0005);
        }
        double step = Math.PI / (2 * (arc.Length - 1));
        Assert.Equal(0.1 * radiusMetres * radiusMetres * (arc.Length - 1) * Math.Sin(step), ClosedVolume(mesh), 10);
    }

    [Theory]
    [InlineData(1e-8)]
    [InlineData(0.002)]
    public void CutsAPlateWithANearlyCollinearCapCorner(double deviation)
    {
        const double thickness = 12;
        ModelVector3D[] face = [new(0, 0, 0), new(50, 0, 50 - deviation), new(100, 0, 100), new(0, 0, 100)];
        var plate = new ModelPlateGeometry(thickness, new(0, -1, 0),
            face.Select(p => p with { Y = thickness }).ToArray(), face);
        var model = SinglePartModel("PL", null, null, plate: plate);
        Assert.Single(model.Parts).GeometryOperations =
            [StraightPlCutter(1, 20, 6, 18, 80, new(10, 10), default)];

        var mesh = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        double area = 5000 + 50 * deviation;
        Assert.Equal((area * thickness - 10 * 10 * 6) / 1e9, ClosedVolume(mesh, Vector3d.UnitY), 12);
    }

    private static ModelPartGeometryOperation StraightPlCutter(int id, double x, double startY, double endY, double z,
        ModelRectangularSection section, ModelRectangularSectionPlacement placement, double endHeightOffset = 0)
    {
        var frame = new ModelPartFrame(new(x + placement.WidthOffset, startY, z + placement.HeightOffset),
            new(7, new(0, 1, 0), new(0, 0, 1)));
        var model = SinglePartModel("PL", new(1, x, startY, z), new(2, x, endY, z + endHeightOffset), type: 11,
            frame: frame, rectangularSection: section, rectangularPlacement: placement);
        return new(new(id, 11, 0, 0, "", 0), Assert.Single(model.Parts));
    }

    private static ModelPlateGeometry TestPlate(ModelVector3D[] boundary) =>
        new(5, new(0, 0, 1), boundary, boundary.Select(point => point with { Z = point.Z + 5 }).ToArray());

    [Theory]
    [InlineData(-1, 144, 202, 249)]
    [InlineData(0, 0, 0, 0)]
    [InlineData(4, 30, 67, 131)]
    [InlineData(5, 32, 202, 157)]
    [InlineData(6, 255, 229, 0)]
    [InlineData(14, 61, 0, 163)]
    [InlineData(15, 157, 157, 169)]
    [InlineData(16, 231, 83, 92)]
    [InlineData(28, 61, 0, 163)]
    [InlineData(104, 255, 229, 0)]
    public void Read_ColorsPartsByTeklaClass(int partClass, byte red, byte green, byte blue)
    {
        var model = SinglePartModel("IPE200", new ModelPoint(1, 0, 0, 0), new ModelPoint(2, 6000, 0, 0),
            partClass: partClass);
        var document = TdbSceneReader.Read(model).Document;
        var expected = new IOScene.RgbaColor(red, green, blue);

        Assert.Equal(expected, Assert.Single(document.Materials).Color);
        Assert.Equal(expected, Assert.Single(document.Instances).Color);

        var transparent = TdbSceneReader.Read(model, new TdbSceneOptions { TransparentParts = true }).Document;
        Assert.Equal(expected with { A = 128 }, Assert.Single(transparent.Materials).Color);
        Assert.Equal(expected with { A = 128 }, Assert.Single(transparent.Instances).Color);
    }

    private static TeklaModel SinglePartModel(string profile, ModelPoint? p0, ModelPoint? p1, string name = "TEST_PART",
        ModelPlateGeometry? plate = null, int type = 1, ModelPartFrame? frame = null,
        ModelISectionPlacement? placement = null, ModelRoundSection? roundSection = null,
        ModelAngleSection? angleSection = null, ModelAngleSectionPlacement? anglePlacement = null,
        ModelRectangularSection? rectangularSection = null, ModelRectangularSectionPlacement? rectangularPlacement = null,
        ModelChannelSectionPlacement? channelPlacement = null, ModelPlateGeometry? numericPlate = null,
        ModelPolybeamPath? polybeamPath = null, ModelPolybeamRectangularPlacement? sweptPlacement = null,
        ModelTaperedRectangularSection? taperedSection = null, bool defaultPosition = false,
        ModelTaperedISection? taperedISection = null, (Guid Id, ModelPartFrame Frame)? catalogShape = null, int id = 101,
        int? subtypeOverride = null, double? roundDepthOffset = null, (double HeightFactor, double WidthFactor)? catalogOutlinePosition = null,
        int partClass = 3, bool hasOverlappingBentPlateFold = false)
    {
        var part = new ModelPart(
            id: id,
            guid: Guid.NewGuid(),
            type: type,
            subtype: subtypeOverride ?? (polybeamPath is null ? 0 : 2),
            phase: 1,
            parentId: null,
            assemblyId: null,
            name: name,
            profile: profile,
            material: "S355J2",
            prefix: "B",
            startNumber: 1,
            positionNumber: 1,
            @class: partClass,
            finish: "",
            startPoint: p0,
            endPoint: p1,
            length: p0 != null && p1 != null ? 6000 : 0,
            coordinateSystem: null)
        {
            CenteredPlateGeometry = plate,
            HasOverlappingBentPlateFold = hasOverlappingBentPlateFold,
            HasDefaultPositioning = defaultPosition,
            NumericPlateGeometry = numericPlate,
            LocalFrame = frame,
            CatalogShapeId = catalogShape?.Id,
            CatalogShapeFrame = catalogShape?.Frame,
            CatalogOutlinePosition = catalogOutlinePosition,
            ISectionPlacement = placement,
            TaperedISection = taperedISection,
            RoundSection = roundSection,
            RoundSectionDepthOffset = roundDepthOffset,
            PolybeamPath = polybeamPath,
            PolybeamRectangularPlacement = sweptPlacement,
            AngleSection = angleSection,
            AngleSectionPlacement = anglePlacement,
            RectangularSection = rectangularSection,
            TaperedRectangularSection = taperedSection,
            RectangularSectionPlacement = rectangularPlacement,
            ChannelSectionPlacement = channelPlacement,
        };

        var doc = Db1Document.Create(TdbIO.Tests.Synthetic.Db1Payload([]));
        return new TeklaModel(doc, Guid.NewGuid(), assemblies: [], parts: [part], bolts: [], welds: [], objects: [part]);
    }

    private static TeklaModel CreateSyntheticModel()
    {
        var p0 = new ModelPoint(1, 0, 0, 0);
        var p1 = new ModelPoint(2, 6000, 0, 0);
        var p2 = new ModelPoint(3, 0, 0, 3000);

        var beam = new ModelPart(
            id: 101,
            guid: Guid.NewGuid(),
            type: 1,
            subtype: 0,
            phase: 1,
            parentId: 201,
            assemblyId: 201,
            name: "STEEL_BEAM",
            profile: "HEA300",
            material: "S355J2",
            prefix: "B",
            startNumber: 1,
            positionNumber: 1,
            @class: 3,
            finish: "PAINT",
            startPoint: p0,
            endPoint: p1,
            length: 6000,
            coordinateSystem: null,
            stringAttributes: new Dictionary<string, string> { ["COMMENT"] = "Roof beam" },
            numericAttributes: new Dictionary<string, double> { ["WEIGHT"] = 530.4 });

        var column = new ModelPart(
            id: 102,
            guid: Guid.NewGuid(),
            type: 1,
            subtype: 0,
            phase: 1,
            parentId: null,
            assemblyId: null,
            name: "COLUMN",
            profile: "HEB300",
            material: "S355J2",
            prefix: "C",
            startNumber: 1,
            positionNumber: 1,
            @class: 4,
            finish: "",
            startPoint: p0,
            endPoint: p2,
            length: 3000,
            coordinateSystem: null);

        var assembly = new ModelAssembly(
            id: 201,
            guid: Guid.NewGuid(),
            type: 2,
            subtype: 0,
            phase: 1,
            parentId: null,
            name: "ROOF_BEAM_ASM",
            prefix: "A",
            startNumber: 1,
            positionNumber: 1,
            assemblyType: 0,
            @class: 3);

        beam.Assembly = assembly;
        assembly.MainPart = beam;
        assembly.Parts = [beam];

        var bolt = new ModelBolt(
            id: 301,
            guid: Guid.NewGuid(),
            type: 9,
            subtype: 0,
            phase: 1,
            parentId: 201,
            assemblyId: 201,
            firstPoint: p0,
            secondPoint: p1,
            holes: [new ModelBoltHole(1, 101, beam, 0, 20, 0, 0, 0)],
            positions: [new ModelPoint(5, 100, 50, 0)]);
        bolt.Assembly = assembly;

        var weld = new ModelWeld(
            id: 401,
            guid: Guid.NewGuid(),
            type: 13,
            subtype: 0,
            phase: 1,
            parentId: 201,
            assemblyId: 201,
            commonAttrId: 501);
        weld.Assembly = assembly;

        assembly.Bolts = [bolt];
        assembly.Welds = [weld];

        var document = Db1Document.Create(TdbIO.Tests.Synthetic.Db1Payload([]));

        return new TeklaModel(
            document,
            Guid.NewGuid(),
            assemblies: [assembly],
            parts: [beam, column],
            bolts: [bolt],
            welds: [weld],
            objects: [beam, column, assembly, bolt, weld]);
    }
}
