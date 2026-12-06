using IOScene;
using TdbIO.Tests;
using Xunit;

namespace TdbIO.Scene.Tests;

public sealed partial class TdbSceneReaderTests
{
    [Theory]
    [InlineData(ModelViewProjection.Unknown, SceneProjection.Orthographic)]
    [InlineData(ModelViewProjection.Orthographic, SceneProjection.Orthographic)]
    [InlineData(ModelViewProjection.Perspective, SceneProjection.Perspective)]
    public void ModelViewUsesSavedProjectionAndAppliesDepth(ModelViewProjection projection, SceneProjection expectedProjection)
    {
        var model = SinglePartModel("IPE200", new(1, 0, 0, 0), new(2, 6000, 0, 0));
        var view = new ModelViewRow(27, "Section", 2000, 500, new(1, 0, 0), new(0, 0, 1),
            new(1, 0, 0), new(0, 1, 1), new(0, 0, 0), new(10000, 6000, 8000))
        {
            ViewOrigin = new(0, 3000, 0),
            Projection = projection,
        };
        var result = TdbSceneReader.Read(model, new TdbSceneOptions { ModelViews = [view, view with { Name = "" }] });
        var viewpoint = Assert.Single(result.Document.Viewpoints);

        Assert.Equal("Section", viewpoint.Name);
        Assert.Equal(expectedProjection, viewpoint.Camera.Projection);
        Assert.Equal(new Vector3d(5, 2.25, 4), viewpoint.Camera.Target);
        Assert.Equal(new Vector3d(0, 1, 1).Normalized(), viewpoint.Camera.Up);
        Assert.True(viewpoint.Camera.Position.Y < viewpoint.Camera.Target.Y);
        Assert.True(viewpoint.Camera.Position.Z > viewpoint.Camera.Target.Z);
        Assert.Equal(new BoundingBox3d(new(0, 1, 0), new(10, 3.5, 8)), result.ViewpointBounds["27"]);
        Assert.Empty(result.ViewpointHiddenElements);
    }

    [Theory]
    [InlineData(ModelViewDisplayOrientation.ViewPlane, 0, 1, 0)]
    [InlineData(ModelViewDisplayOrientation.ThreeDimensional, 0, 0, 1)]
    public void UsesTheAxesOfTheSavedDisplayOrientation(ModelViewDisplayOrientation orientation, double x, double y, double z)
    {
        var model = SinglePartModel("IPE200", new(1, 0, 0, 0), new(2, 6000, 0, 0));
        var view = new ModelViewRow(27, "Section", 2000, 500, new(1, 0, 0), new(0, 1, 0),
            new(0, 1, 0), new(0, 0, 1), new(0, 0, 0), new(10000, 6000, 8000))
        {
            DisplayOrientation = orientation,
        };

        var result = TdbSceneReader.Read(model, new TdbSceneOptions { ModelViews = [view] });
        var camera = Assert.Single(result.Document.Viewpoints).Camera;
        Assert.Equal(new Vector3d(x, y, z), camera.Up);
        var direction = (camera.Position - camera.Target).Normalized();
        Assert.Equal(orientation == ModelViewDisplayOrientation.ViewPlane ? Vector3d.UnitZ : Vector3d.UnitX, direction);
    }

    [Fact]
    public void NestsAssemblyNodesEvenWhenTheParentFollowsTheChildInFileOrder()
    {
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var rootAssembly = new ModelAssembly(100, Guid.Empty, 1, 0, 1, null, "Parent", "", 0, 0, 0, 0);
        var childAssembly = new ModelAssembly(200, Guid.Empty, 1, 0, 1, null, "Child", "", 0, 0, 0, 0)
        {
            ParentAssemblyId = rootAssembly.Id,
            ParentAssembly = rootAssembly,
        };
        var missingParent = new ModelAssembly(300, Guid.Empty, 1, 0, 1, null, "Orphan", "", 0, 0, 0, 0)
        {
            ParentAssemblyId = 999,
        };
        rootAssembly.Subassemblies = [childAssembly];
        var model = new TeklaModel(doc, Guid.Empty, [childAssembly, rootAssembly, missingParent], [], [], [],
            [childAssembly, rootAssembly, missingParent]);

        var result = TdbSceneReader.Read(model);
        var groups = result.Document.Elements.Where(element => element.Category == "Assembly").ToArray();
        Assert.Equal(["asm:200", "asm:100", "asm:300"], groups.Select(element => element.SourceId));
        Assert.Equal(groups[1].Id, groups[0].ParentId);
        Assert.Equal(result.Document.Elements[0].Id, groups[1].ParentId);
        Assert.Equal(result.Document.Elements[0].Id, groups[2].ParentId);
        var properties = Assert.Single(result.Document.PropertySets, set => set.Id == groups[0].PropertySetIds[0]).Properties;
        var parentProperty = Assert.Single(properties, property => property.Key == "tekla:assembly:parent_name");
        Assert.Equal(SceneValue.FromText("0 Parent"), parentProperty.Value);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void ConvertsLabeledVerticalGridPlanesToGridLinesInMetres()
    {
        var model = SinglePartModel("IPE200", new(1, 0, 0, 0), new(2, 6000, 0, 0));
        var vertical = new GridPlaneGeometry(12, "A2", new(12, 13, 1600, -800, 9200, 5000),
            new(13, new(0.6, 0.8, 0), new(0, 0, 1))) { Extensions = new(500, 250, 800, 400) };
        var horizontal = vertical with { Label = "Level", Axes = vertical.Axes with { SecondDirection = new(0, 1, 0) } };
        var result = TdbSceneReader.Read(model, new TdbSceneOptions { GridPlanes = [vertical, horizontal] });

        var grid = Assert.Single(result.Document.Grids);
        var axis = Assert.Single(grid.Lines);
        Assert.Equal(result.Document.Models[0].Id, grid.ModelId);
        Assert.Equal("A2", axis.Name);
        Assert.Equal(new Vector3d(1.6, -0.8, 10), axis.Start);
        Assert.Equal(4.6, axis.End.X, 12);
        Assert.Equal(3.2, axis.End.Y, 12);
        Assert.Equal(10, axis.End.Z);
        Assert.Equal(10, axis.Elevation);
        Assert.Empty(TdbSceneReader.Read(model).Document.Grids);
    }

    [Fact]
    public void PreservesGridMembershipForAxesWithTheSameLabel()
    {
        var model = SinglePartModel("IPE200", new(1, 0, 0, 0), new(2, 6000, 0, 0));
        var plane = new GridPlaneGeometry(12, "A", new(12, 13, 0, 0, 0, 5000), new(13, new(1, 0, 0), new(0, 0, 1)))
        {
            GridId = 101,
            Extensions = new(0, 0, 0, 0),
        };
        var result = TdbSceneReader.Read(model, new TdbSceneOptions
        {
            GridPlanes =
            [
                plane,
                plane with { GridId = 102, CoordinateSystem = plane.CoordinateSystem with { Y = 3000 } },
                plane with { Label = "B", CoordinateSystem = plane.CoordinateSystem with { Y = 6000 } },
                plane with { GridId = null },
            ],
        });

        Assert.Collection(result.Document.Grids,
            grid =>
            {
                Assert.Equal("Grid 101", grid.Name);
                Assert.Equal(["A", "B"], grid.Lines.Select(line => line.Name));
            },
            grid =>
            {
                Assert.Equal("Grid 102", grid.Name);
                Assert.Equal(new Vector3d(0, 3, 0), Assert.Single(grid.Lines).Start);
            },
            grid =>
            {
                Assert.Equal("Grids", grid.Name);
                Assert.Single(grid.Lines);
            });
    }

    [Fact]
    public void RestoresPartAndBoltHoleVisibilityFromEachSavedView()
    {
        const ModelViewObjectTypes parts = ModelViewObjectTypes.Parts;
        const ModelViewObjectTypes holes = ModelViewObjectTypes.BoltHoles;
        const ModelViewObjectTypes bolts = ModelViewObjectTypes.Bolts;
        var model = CreateModelWithBoltPassages();
        var view = new ModelViewRow(27, "Parts only", 2000, 500, new(1, 0, 0), new(0, 0, 1),
            new(1, 0, 0), new(0, 1, 1), new(0, 0, 0), new(10000, 6000, 8000))
        {
            Visibility = new(parts | bolts, bolts),
        };
        var result = TdbSceneReader.Read(model, new TdbSceneOptions
        {
            ModelViews =
            [
                view,
                view with { Id = 28, Name = "Holes only", Visibility = new(holes, default) },
                view with { Id = 29, Name = "Component holes", Visibility = new(parts, holes) },
                view with { Id = 30, Name = "Unknown switches", Visibility = null },
            ],
        });
        var elements = result.Document.Elements;
        long[] partIds = elements.Where(element => element.Category == "Part").Select(element => element.Id).ToArray();
        long[] boltIds = elements.Where(element => element.Category == "Bolt").Select(element => element.Id).ToArray();

        Assert.Equal(3, partIds.Length);
        Assert.Equal(2, boltIds.Length);
        Assert.Equal(1, result.BoltPassageGroupCount);
        Assert.Equal(boltIds, result.ViewpointHiddenElements["27"]);
        Assert.Equal(partIds, result.ViewpointHiddenElements["28"]);
        Assert.Empty(result.ViewpointHiddenElements["29"]);
        Assert.False(result.ViewpointHiddenElements.ContainsKey("30"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DrawsTheWeldReferenceInMetresAndHonorsSavedVisibility(bool fromCoordinates)
    {
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var segment = new ModelWeldSegment(new(100, 200, 300), new(300, 400, 500));
        var weld = new ModelWeld(1, Guid.Empty, 13, 0, 1, null, null, 0)
        {
            ReferenceSegment = fromCoordinates ? null : segment,
            CoordinateSegment = fromCoordinates ? segment : null,
        };
        var model = new TeklaModel(doc, Guid.Empty, [], [], [], [weld], [weld]);
        var hidden = new ModelViewRow(27, "Welds hidden", 2000, 500, new(1, 0, 0), new(0, 0, 1),
            new(1, 0, 0), new(0, 1, 1), new(0, 0, 0), new(10000, 6000, 8000))
        {
            Visibility = new(default, default),
        };
        var shown = hidden with
        {
            Id = 28, Name = "Component welds visible", Visibility = new(default, ModelViewObjectTypes.Welds),
        };
        var result = TdbSceneReader.Read(model, new TdbSceneOptions { ModelViews = [hidden, shown] });
        var element = Assert.Single(result.Document.Elements, e => e.Category == "Weld");
        var instance = Assert.Single(result.Document.Instances);
        var geometry = Assert.Single(result.Document.Geometries);
        Assert.Equal(element.Id, instance.ElementId);
        Assert.Equal(geometry.Id, instance.GeometryId);
        Assert.Equal(1, result.ElementsWithGeometry);
        Assert.Equal(0, result.ProxyBoxCount);
        Assert.Equal(SceneTopology.Lines, geometry.Topology);
        Assert.Equal([new(0.1, 0.2, 0.3), new(0.3, 0.4, 0.5)], geometry.Vertices);
        Assert.Equal([element.Id], result.ViewpointHiddenElements["27"]);
        Assert.Empty(result.ViewpointHiddenElements["28"]);
        Assert.Empty(TdbSceneReader.Read(model, new TdbSceneOptions { GenerateGeometry = false }).Document.Instances);
        Assert.Empty(TdbSceneReader.Read(model, new TdbSceneOptions { IncludeWelds = false }).Document.Instances);
    }

    [Fact]
    public void UsesComponentVisibilityForObjectsInDecodedComponentHierarchies()
    {
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var connection = new ModelConnection(new ObjectRow(Id: 9, ParentId: 9, AssemblyId: 0,
            Guid: Guid.Empty, Type: 3, Subtype: 0, ExternalType: Guid.Empty, Mask1: 0, Mask2: 0, ObjFlag: 0,
            OwnerId: 0, PrivilegeId: 0), 1, 101, null, null) { Name = "Example connection" };
        var group = new ModelObject(8, Guid.Empty, 4, 0, 1, 9, null);
        var macro = new ModelMacroComponent(new ObjectRow(Id: 10, ParentId: 0, AssemblyId: 0,
            Guid: Guid.Empty, Type: 4, Subtype: 0, ExternalType: Guid.Empty, Mask1: 0, Mask2: 0, ObjFlag: 0,
            OwnerId: 0, PrivilegeId: 0), 1, 30_000_076, 897, null, null);
        var componentWeld = new ModelWeld(1, Guid.Empty, 13, 0, 1, 8, null, 0)
        {
            ReferenceSegment = new(new(0, 0, 0), new(1000, 0, 0)),
        };
        var otherWeld = new ModelWeld(2, Guid.Empty, 13, 0, 1, null, null, 0)
        {
            ReferenceSegment = new(new(0, 100, 0), new(1000, 100, 0)),
        };
        var macroWeld = new ModelWeld(3, Guid.Empty, 13, 0, 1, 10, null, 0)
        {
            ReferenceSegment = new(new(0, 200, 0), new(1000, 200, 0)),
        };
        var directWeld = new ModelWeld(4, Guid.Empty, 13, 0, 1, 9, null, 0)
        {
            ReferenceSegment = new(new(0, 300, 0), new(1000, 300, 0)),
        };
        var model = new TeklaModel(doc, Guid.Empty, [], [], [], [componentWeld, otherWeld, macroWeld, directWeld],
            [componentWeld, otherWeld, macroWeld, directWeld, group, connection, macro]);
        var modelOnly = new ModelViewRow(27, "Model welds", 2000, 500, new(1, 0, 0), new(0, 0, 1),
            new(1, 0, 0), new(0, 1, 1), new(0, 0, 0), new(10000, 6000, 8000))
        {
            Visibility = new(ModelViewObjectTypes.Welds, default),
        };
        var componentsOn = modelOnly with { Id = 28, Name = "Component welds on", Visibility = new(default, ModelViewObjectTypes.Welds) };
        var result = TdbSceneReader.Read(model, new TdbSceneOptions { ModelViews = [modelOnly, componentsOn] });

        var child = Assert.Single(result.Document.Elements, element => element.SourceId == "weld:1");
        var macroChild = Assert.Single(result.Document.Elements, element => element.SourceId == "weld:3");
        var directChild = Assert.Single(result.Document.Elements, element => element.SourceId == "weld:4");
        Assert.Equal([child.Id, macroChild.Id, directChild.Id], result.ViewpointHiddenElements["27"]);
        Assert.Empty(result.ViewpointHiddenElements["28"]);

        var connectionProperties = Assert.Single(result.Document.PropertySets,
            set => set.Key == "tekla:component" && child.PropertySetIds.Contains(set.Id));
        Assert.Contains(connectionProperties.Id, directChild.PropertySetIds);
        Assert.Equal(SceneValue.FromText("Example connection"),
            Assert.Single(connectionProperties.Properties, property => property.Key == "tekla:component:name").Value);
        var macroProperties = Assert.Single(result.Document.PropertySets,
            set => set.Key == "tekla:component" && macroChild.PropertySetIds.Contains(set.Id));
        Assert.Equal(SceneValue.FromInteger(30_000_076, "30000076"),
            Assert.Single(macroProperties.Properties, property => property.Key == "tekla:component:code").Value);
        var ordinary = Assert.Single(result.Document.Elements, element => element.SourceId == "weld:2");
        Assert.DoesNotContain(result.Document.PropertySets, set => set.Key == "tekla:component" && ordinary.PropertySetIds.Contains(set.Id));
    }

    [Fact]
    public void PublishesWeldSeamPropertiesAlongsideTheReferenceText()
    {
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var weld = new ModelWeld(1, Guid.Empty, 13, 0, 1, null, null, 5)
        {
            StoredSeam1Attributes = new(2, 6, 10),
            StoredSeam2Attributes = new(3, 3.5f, 4),
            ReferenceText = "EXAMPLE",
        };
        var model = new TeklaModel(doc, Guid.Empty, [], [], [], [weld], [weld]);
        var scene = TdbSceneReader.Read(model).Document;
        var weldProps = Assert.Single(scene.PropertySets, set => set.Key == "tekla:weld").Properties;
        var size = Assert.Single(weldProps, p => p.Key == "tekla:weld:seam1_size");
        Assert.Equal(SceneValue.FromNumber(0.006, "m", "6 mm"), size.Value);
        var type = Assert.Single(weldProps, p => p.Key == "tekla:weld:seam2_type");
        Assert.Equal(SceneValue.FromInteger(4, "4"), type.Value);
        var text = Assert.Single(weldProps, p => p.Key == "tekla:weld:reference_text");
        Assert.Equal(SceneValue.FromText("EXAMPLE"), text.Value);
    }

    [Fact]
    public void DrawsSeparateWeldSpansWithoutFillingTheGap()
    {
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var weld = new ModelWeld(1, Guid.Empty, 13, 0, 1, null, null, 0)
        {
            ReferenceSegment = new(new(0, 0, 0), new(4000, 0, 0)),
            SeamSegments =
            [
                new(2, 2, new(new(0, 0, 0), new(1000, 0, 0))),
                new(3, 2, new(new(3000, 0, 0), new(4000, 0, 0))),
            ],
        };
        var model = new TeklaModel(doc, Guid.Empty, [], [], [], [weld], [weld]);
        var result = TdbSceneReader.Read(model);
        var geometry = Assert.Single(result.Document.Geometries);
        Assert.Equal(SceneTopology.Lines, geometry.Topology);
        Assert.Empty(geometry.Indices);
        Assert.Equal([new(0, 0, 0), new(1, 0, 0), new(3, 0, 0), new(4, 0, 0)], geometry.Vertices);
        Assert.Equal(0, result.ProxyBoxCount);
    }

    [Fact]
    public void DrawsTheStoredMultiPointWeldPathWithoutClosingIt()
    {
        var doc = Db1Document.Create(Synthetic.Db1Payload([]));
        var weld = new ModelWeld(1, Guid.Empty, 13, 0, 1, null, null, 0)
        {
            ReferenceSegment = new(new(0, 0, 0), new(4000, 0, 0)),
            SeamPath = new(2, 1, [new(1000, 0, 0), new(1000, 1000, 0), new(2000, 1000, 0)]),
        };
        var model = new TeklaModel(doc, Guid.Empty, [], [], [], [weld], [weld]);
        var geometry = Assert.Single(TdbSceneReader.Read(model).Document.Geometries);
        Assert.Equal(SceneTopology.Lines, geometry.Topology);
        Assert.Equal([new(1, 0, 0), new(1, 1, 0), new(1, 1, 0), new(2, 1, 0)], geometry.Vertices);
    }

    [Fact]
    public void AppliesTheReinforcementObjectTypeFilterToSavedViewVisibility()
    {
        using var db1 = new MemoryStream(Synthetic.StraightReinforcementDb1());
        using var catalog = new MemoryStream("TEST GRADE SIZE U 16 20"u8.ToArray());
        var model = Assert.IsType<Db1Document>(TdbFile.Open(db1)).ReadModel();
        var group = ObjectGroupDocument.Create("""
            TITLE_OBJECT_GROUP
            {
            Version= 1.05
            Count= 1
            SECTION_OBJECT_GROUP
            {
            0
            1
            co_object
            proOBJECT_TYPE
            albl_ObjectType
            ==
            albl_Equals
            albl_Reinforcement_bar
            0
            Empty
            }
            }
            """u8.ToArray(), null);
        var view = new ModelViewRow(27, "Reinforcement only", 0, 0, new(1, 0, 0), new(0, 1, 0),
            new(1, 0, 0), new(0, 1, 0), new(0, 0, 0), new(10000, 6000, 8000))
        {
            FilterName = "reinforcement",
        };
        var result = TdbSceneReader.Read(model, new TdbSceneOptions
        {
            ReinforcementCatalog = ReinforcementCatalog.Read(catalog),
            ModelViews = [view, view with { Id = 28, Name = "Unfiltered", FilterName = "" }],
            ModelViewFilters = new Dictionary<string, ObjectGroupDocument> { ["reinforcement"] = group },
        });

        var part = Assert.Single(result.Document.Elements, element => element.Category == "Part");
        Assert.Single(result.Document.Elements, element => element.Category == "Reinforcement");
        Assert.Equal([part.Id], result.ViewpointHiddenElements["27"]);
        Assert.Empty(result.ViewpointHiddenElements["28"]);
        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Code == "view-filter-unsupported");
    }

    [Fact]
    public void OnlyHidesReinforcementWhenBothSavedSwitchesAreOff()
    {
        using var db1 = new MemoryStream(Synthetic.StraightReinforcementDb1(withHook: false));
        using var catalog = new MemoryStream("TEST GRADE SIZE U 16 20"u8.ToArray());
        var document = Assert.IsType<Db1Document>(TdbFile.Open(db1));
        var hidden = new ModelViewRow(27, "Section", 2000, 500, new(1, 0, 0), new(0, 0, 1),
            new(1, 0, 0), new(0, 1, 1), new(0, 0, 0), new(10000, 6000, 8000))
        {
            Visibility = new(ModelViewObjectTypes.Parts, ModelViewObjectTypes.Parts),
        };
        var shown = hidden with
        {
            Id = 28,
            Name = "Both on",
            Visibility = new(ModelViewObjectTypes.Parts | ModelViewObjectTypes.Reinforcement,
                ModelViewObjectTypes.Reinforcement),
        };
        var mixed = hidden with
        {
            Id = 29,
            Name = "Components on",
            Visibility = new(ModelViewObjectTypes.Parts, ModelViewObjectTypes.Reinforcement),
        };
        var result = TdbSceneReader.Read(document.ReadModel(), new TdbSceneOptions
        {
            ReinforcementCatalog = ReinforcementCatalog.Read(catalog),
            ModelViews = [hidden, shown, mixed],
        });

        var bar = Assert.Single(result.Document.Elements, element => element.Category == "Reinforcement");
        Assert.Equal([bar.Id], result.ViewpointHiddenElements["27"]);
        Assert.Empty(result.ViewpointHiddenElements["28"]);
        Assert.Empty(result.ViewpointHiddenElements["29"]);
    }
}
